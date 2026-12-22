Imports MarkdownExplorer.Core.QuickAccess
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class UsageStoreTests

    Private _folder As String
    Private _now As DateTime
    Private _store As UsageStore

    <TestInitialize>
    Public Sub CreateStore()
        _folder = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(_folder)
        Dim database As New AppDatabase(IO.Path.Combine(_folder, "app.db"))
        database.Initialize()
        _now = New DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc)
        _store = New UsageStore(database, clock:=Function() _now)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If IO.Directory.Exists(_folder) Then IO.Directory.Delete(_folder, True)
    End Sub

    Private Function ScoreOf(path As String) As Double
        Return _store.GetAll().Single(Function(entry) String.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase)).Score
    End Function

    ''' <summary>
    ''' frecency（04 §11、M1-74）: 利用のたびに、半減期で減衰させたスコアに +1 する。回数と最後に使った日時を更新する。表示用のパスは今回の表記にする
    ''' （大文字小文字だけが違うパスは同じ行）。
    ''' </summary>
    <TestMethod>
    Public Sub RecordsUseWithDecay()
        _store.RecordUse("D:\Docs", True)
        Assert.AreEqual(1.0, ScoreOf("D:\Docs"), 0.000001)
        _now = _now.AddDays(14)
        Assert.AreEqual(0.5, ScoreOf("D:\Docs"), 0.000001, "半減期で半分")
        _store.RecordUse("d:\docs", True)
        Dim entry As UsageEntry = _store.GetAll().Single()
        Assert.AreEqual(1.5, entry.Score, 0.000001)
        Assert.AreEqual(2, entry.UseCount)
        Assert.AreEqual("d:\docs", entry.Path, "表示用のパスは今回の表記")
        Assert.AreEqual(_now, entry.LastUsedAt)
        Assert.IsTrue(entry.IsFolder)
        _now = _now.AddDays(28)
        Assert.AreEqual(0.375, ScoreOf("d:\docs"), 0.000001, "最後に使った日時から減衰させる")
        ' 時刻が少し（1 日以内）戻っても、スコアは増えない（減衰させない）
        Dim lastUsed As DateTime = _now.AddDays(-28)
        _now = lastUsed.AddHours(-12)
        Assert.AreEqual(1.5, ScoreOf("d:\docs"), 0.000001)
        ' 時刻が戻ったまま使っても、最後に使った日時は戻さない（時計が直った後に余分に減衰させない）
        _store.RecordUse("d:\docs", True)
        Assert.AreEqual(lastUsed, _store.GetAll().Single().LastUsedAt)
        _now = lastUsed
        Assert.AreEqual(2.5, ScoreOf("d:\docs"), 0.000001)
        ' 今より 1 日以上先の記録（時計が進んでいた間のもの）は、時計が直った後に使ったとき、今として扱う（B-QA-02）
        _now = lastUsed.AddDays(-30)
        _store.RecordUse("d:\docs", True)
        Assert.AreEqual(_now, _store.GetAll().Single().LastUsedAt)
    End Sub

    ''' <summary>
    ''' 2 つ以上の接続から同時に記録しても、取りこぼさず、失敗もしない（読んでから書く間に、ほかの接続が書かないようにしている）。
    ''' </summary>
    <TestMethod>
    Public Sub RecordsConcurrently()
        Dim errors As New Concurrent.ConcurrentQueue(Of Exception)()
        Threading.Tasks.Parallel.For(0, 40, New Threading.Tasks.ParallelOptions With {.MaxDegreeOfParallelism = 4},
                                     Sub(i)
                                         Try
                                             _store.RecordUse(If(i Mod 2 = 0, "D:\x", "d:\X"), True)
                                         Catch ex As Exception
                                             errors.Enqueue(ex)
                                         End Try
                                     End Sub)
        Assert.AreEqual(0, errors.Count, If(errors.IsEmpty, "", errors.First().ToString()))
        Dim entry As UsageEntry = _store.GetAll().Single()
        Assert.AreEqual(40, entry.UseCount)
        Assert.AreEqual(40.0, entry.Score, 0.000001, "時刻は止めているので減衰しない")
    End Sub

    ''' <summary>同じスコアなら最後に使ったのが新しい順、次にパスの順。全消去では「よく使うから外す」の印も消える。日時の種類の扱い。</summary>
    <TestMethod>
    Public Sub OrdersTiesAndClearsHiddenMarks()
        _store.RecordUse("D:\b", True)
        _store.RecordUse("D:\a", True)
        _now = _now.AddHours(1)
        _store.RecordUse("D:\c", True)
        ' c は 1 時間後に 1 回、a と b は 1 時間前に 1 回（減衰で a・b の方が少し低い）。a と b は同点なのでパスの順
        CollectionAssert.AreEqual({"D:\c", "D:\a", "D:\b"}, _store.GetAll().Select(Function(entry) entry.Path).ToArray())
        Assert.AreEqual("D:\A", _store.GetAll()(1).PathKey)
        _store.SetHidden("d:\A", True)
        _store.Clear()
        _store.RecordUse("D:\a", True)
        Assert.IsFalse(_store.GetAll().Single().Hidden, "全消去で外した印も消える")
        ' 日時の種類: Local は UTC に直し、Unspecified は UTC とみなす
        Dim utc As New DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc)
        Assert.AreEqual(UsageStore.ToUnixMilliseconds(utc), UsageStore.ToUnixMilliseconds(utc.ToLocalTime()))
        Assert.AreEqual(UsageStore.ToUnixMilliseconds(utc), UsageStore.ToUnixMilliseconds(DateTime.SpecifyKind(utc, DateTimeKind.Unspecified)))
    End Sub

    ''' <summary>「よく使う」の上位: 現在のスコアの高い順。「よく使うから外す」とした行を除き、フォルダ・ファイルで絞れる。</summary>
    <TestMethod>
    Public Sub ListsTopEntries()
        _store.RecordUse("D:\a.md", False)
        _store.RecordUse("D:\b", True)
        _store.RecordUse("D:\b", True)
        _now = _now.AddDays(1)
        _store.RecordUse("D:\c.txt", False)
        _store.RecordUse("D:\c.txt", False)
        _store.RecordUse("D:\c.txt", False)
        CollectionAssert.AreEqual({"D:\c.txt", "D:\b", "D:\a.md"}, _store.GetTop(15).Select(Function(entry) entry.Path).ToArray())
        CollectionAssert.AreEqual({"D:\b"}, _store.GetTop(15, UsageKind.Folders).Select(Function(entry) entry.Path).ToArray())
        CollectionAssert.AreEqual({"D:\c.txt", "D:\a.md"}, _store.GetTop(15, UsageKind.Files).Select(Function(entry) entry.Path).ToArray())
        CollectionAssert.AreEqual({"D:\c.txt"}, _store.GetTop(1).Select(Function(entry) entry.Path).ToArray())
        Assert.IsTrue(_store.SetHidden("d:\C.TXT", True))
        CollectionAssert.AreEqual({"D:\b", "D:\a.md"}, _store.GetTop(15).Select(Function(entry) entry.Path).ToArray(), "外したものは出さない")
        Assert.AreEqual(3, _store.GetAll().Count, "外しても行は残る")
        _store.RecordUse("D:\c.txt", False)
        Assert.IsTrue(_store.GetAll().Single(Function(entry) entry.Path = "D:\c.txt").Hidden, "使っても外した印はそのまま")
        Assert.IsFalse(_store.SetHidden("D:\none", True), "ない行は何もしない")
        Assert.IsTrue(_store.SetHidden("D:\c.txt", False))
        Assert.AreEqual(3, _store.GetTop(15).Count)
    End Sub

    ''' <summary>
    ''' 現在のスコアが 0.05 未満の行を消す（04 §11）。1 回だけ使った項目は、半減期 14 日で約 2 か月（約 60.5 日）で消える。「よく使うから外す」とした
    ''' 行は残す。全消去。
    ''' </summary>
    <TestMethod>
    Public Sub PrunesStaleEntries()
        _store.RecordUse("D:\old", True)
        _store.RecordUse("D:\hidden", True)
        _store.SetHidden("D:\hidden", True)
        _now = _now.AddDays(5)
        _store.RecordUse("D:\recent", True)
        _now = _now.AddDays(57)
        ' D:\old と D:\hidden は 62 日（0.5 ^ (62/14) ≒ 0.046）、D:\recent は 57 日（≒ 0.059）
        Assert.AreEqual(1, _store.Prune())
        CollectionAssert.AreEquivalent({"D:\recent", "D:\hidden"}, _store.GetAll().Select(Function(entry) entry.Path).ToArray())
        Assert.AreEqual(0, _store.Prune())
        _store.Clear()
        Assert.AreEqual(0, _store.GetAll().Count)
    End Sub

    ''' <summary>半減期は設定で変えられる（02 §10）。引数の検査。</summary>
    <TestMethod>
    Public Sub UsesConfiguredHalfLife()
        Dim store As New UsageStore(New AppDatabase(IO.Path.Combine(_folder, "app.db")), TimeSpan.FromDays(7), Function() _now)
        store.RecordUse("D:\x", True)
        _now = _now.AddDays(7)
        Assert.AreEqual(0.5, store.GetAll().Single().Score, 0.000001)
        Assert.AreEqual(0.25, UsageStore.Decay(1.0, 0, CLng(TimeSpan.FromDays(28).TotalMilliseconds), TimeSpan.FromDays(14)), 0.000001)
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() New UsageStore(New AppDatabase(IO.Path.Combine(_folder, "app.db")), TimeSpan.Zero))
        Assert.ThrowsExactly(Of ArgumentException)(Sub() store.RecordUse("", True))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() store.GetTop(-1))
    End Sub

    ''' <summary>
    ''' 半減期を変えると（設定のクイックアクセスのページ。M3-36）、それまでのスコアも新しい半減期で減る。値が変わったときだけ変更を知らせる。
    ''' 短くして 0.05 を下回った行は、次の Prune で消える。
    ''' </summary>
    <TestMethod>
    Public Sub ChangesHalfLife()
        Dim changes As Integer = 0
        AddHandler _store.Changed, Sub(sender, e) changes += 1
        _store.RecordUse("D:\x", True)
        changes = 0
        _now = _now.AddDays(7)
        Assert.AreEqual(Math.Pow(0.5, 0.5), ScoreOf("D:\x"), 0.000001, "既定の 14 日で 7 日")
        _store.HalfLife = TimeSpan.FromDays(7)
        Assert.AreEqual(1, changes)
        Assert.AreEqual(TimeSpan.FromDays(7), _store.HalfLife)
        Assert.AreEqual(0.5, ScoreOf("D:\x"), 0.000001, "新しい半減期で減る")
        _store.HalfLife = TimeSpan.FromDays(7)
        Assert.AreEqual(1, changes, "同じ値なら知らせない")
        _store.RecordUse("D:\x", True)
        Assert.AreEqual(1.5, ScoreOf("D:\x"), 0.000001, "使うときも新しい半減期で減らしてから足す")
        ' 1.5 × 0.5 ^ (日数 ÷ 1) < 0.05 になるのは 5 日目（1.5 / 32 ≒ 0.047）
        _store.HalfLife = TimeSpan.FromDays(1)
        _now = _now.AddDays(5)
        Assert.AreEqual(1, _store.Prune(), "短くすると、古い記録は Prune で消える")
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Sub() _store.HalfLife = TimeSpan.Zero)
        Assert.AreEqual(TimeSpan.FromDays(1), _store.HalfLife, "誤った値では変えない")
    End Sub

    ''' <summary>「よく使うから外す」とした行の一覧（02 §4.5。M3-36）: 外した行だけを、パスの順（大文字小文字は区別しない）で返す。</summary>
    <TestMethod>
    Public Sub ListsHiddenEntries()
        _store.RecordUse("D:\b", True)
        _store.RecordUse("D:\A.md", False)
        _store.RecordUse("D:\c", True)
        Assert.AreEqual(0, _store.GetHidden().Count)
        _store.SetHidden("D:\b", True)
        _store.SetHidden("d:\a.md", True)
        CollectionAssert.AreEqual({"D:\A.md", "D:\b"}, _store.GetHidden().Select(Function(entry) entry.Path).ToArray())
        Assert.IsTrue(_store.GetHidden().All(Function(entry) entry.Hidden))
        _store.SetHidden("D:\b", False)
        CollectionAssert.AreEqual({"D:\A.md"}, _store.GetHidden().Select(Function(entry) entry.Path).ToArray(), "戻したものは出さない")
    End Sub

    ''' <summary>行の表示用の表記の列の値（NULL なら Nothing）。</summary>
    Private Function StoredDisplayPath(path As String) As String
        Using connection As Microsoft.Data.Sqlite.SqliteConnection = New AppDatabase(IO.Path.Combine(_folder, "app.db")).OpenConnection(),
              command As Microsoft.Data.Sqlite.SqliteCommand = connection.CreateCommand()
            command.CommandText = "SELECT display_path FROM usage WHERE path_key = $key;"
            command.Parameters.AddWithValue("$key", AppDatabase.PathKey(path))
            Return TryCast(command.ExecuteScalar(), String)
        End Using
    End Function

    Private Function EntryOf(path As String) As UsageEntry
        Return _store.GetAll().Single(Function(entry) entry.PathKey = AppDatabase.PathKey(path))
    End Function

    ''' <summary>
    ''' 表示用の表記（02 §4.2、07 §1 #315、M4-69）: 照合用と違う表記で使ったらその表記を覚え、照合用の表記で使っても消さない。新しいほかの表記で使えば
    ''' 替える。照合用と同じなら NULL。外す印・並びのキーは照合用の表記で効く。
    ''' </summary>
    <TestMethod>
    Public Sub KeepsDisplayPaths()
        _store.RecordUse("\\nas\share\docs", True, "J:\docs")
        Dim entry As UsageEntry = EntryOf("\\nas\share\docs")
        Assert.AreEqual("\\nas\share\docs", entry.Path, "照合用の表記")
        Assert.AreEqual("J:\docs", entry.DisplayPath, "使った表記")
        Assert.AreEqual(AppDatabase.PathKey("\\nas\share\docs"), entry.PathKey, "並びのキーは照合用")
        _now = _now.AddMinutes(1)
        _store.RecordUse("\\nas\share\docs", True)
        Assert.AreEqual("J:\docs", EntryOf("\\nas\share\docs").DisplayPath, "照合用の表記で使っても消さない")
        _store.RecordUse("\\NAS\share\docs", True, "\\NAS\share\docs")
        entry = EntryOf("\\nas\share\docs")
        Assert.AreEqual("J:\docs", entry.DisplayPath, "照合用と同じ表記を渡しても消さない")
        Assert.AreEqual("\\NAS\share\docs", entry.Path, "照合用の表記の大文字小文字は今回のもの")
        Assert.AreEqual(3, entry.UseCount, "同じ行に数える")
        _store.RecordUse("\\nas\share\docs", True, "K:\docs")
        Assert.AreEqual("K:\docs", EntryOf("\\nas\share\docs").DisplayPath, "新しいほかの表記に替える")
        Assert.AreEqual(1, _store.GetAll().Count)

        _store.RecordUse("D:\same", True, "D:\same")
        _store.RecordUse("D:\plain", True)
        Assert.IsNull(StoredDisplayPath("D:\same"), "照合用と同じなら NULL")
        Assert.IsNull(StoredDisplayPath("D:\plain"))
        Assert.AreEqual("D:\same", EntryOf("D:\same").DisplayPath, "表示用の表記がなければ照合用の表記")
        Assert.AreEqual("K:\docs", StoredDisplayPath("\\nas\share\docs"))

        ' 外す印は照合用の表記で効く。外した一覧は表示用の表記の順
        Assert.IsFalse(_store.SetHidden("K:\docs", True), "表示用の表記では効かない")
        Assert.IsTrue(_store.SetHidden("\\NAS\SHARE\DOCS", True))
        _store.SetHidden("D:\same", True)
        CollectionAssert.AreEqual({"D:\same", "K:\docs"}, _store.GetHidden().Select(Function(item) item.DisplayPath).ToArray())
        CollectionAssert.AreEqual({"D:\plain"}, _store.GetTop(15).Select(Function(item) item.Path).ToArray())
        _store.RecordUse("\\nas\share\docs", True)
        Assert.IsTrue(EntryOf("\\nas\share\docs").Hidden, "使っても外した印はそのまま")
        Assert.AreEqual("K:\docs", EntryOf("\\nas\share\docs").DisplayPath)
        Assert.AreEqual(1, _store.RemoveUnder({"\\nas\share"}), "記録しない場所も照合用の表記で消す")
        Assert.AreEqual(2, _store.GetAll().Count)
    End Sub

End Class
