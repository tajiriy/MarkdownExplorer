Imports MarkdownExplorer.Core.QuickAccess
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class RecentStoreTests

    Private _folder As String
    Private _now As DateTime
    Private _store As RecentStore

    <TestInitialize>
    Public Sub CreateStore()
        _folder = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(_folder)
        Dim database As New AppDatabase(IO.Path.Combine(_folder, "app.db"))
        database.Initialize()
        _now = New DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc)
        _store = New RecentStore(database, Function() _now)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If IO.Directory.Exists(_folder) Then IO.Directory.Delete(_folder, True)
    End Sub

    Private Function Latest(count As Integer) As String()
        Return _store.GetLatest(count).Select(Function(entry) entry.Path).ToArray()
    End Function

    ''' <summary>
    ''' 最近使った（02 §4.4、M1-75）: 利用した順。同じパス（大文字小文字だけが違うものも）は 1 行で、使うと先頭へ上がり、表記は今回のものになる。
    ''' </summary>
    <TestMethod>
    Public Sub ListsByRecencyWithoutDuplicates()
        _store.RecordUse("D:\a.md", False)
        _now = _now.AddMinutes(1)
        _store.RecordUse("D:\b", True)
        _now = _now.AddMinutes(1)
        _store.RecordUse("D:\c.txt", False)
        CollectionAssert.AreEqual({"D:\c.txt", "D:\b", "D:\a.md"}, Latest(20))
        _now = _now.AddMinutes(1)
        _store.RecordUse("d:\A.MD", False)
        CollectionAssert.AreEqual({"d:\A.MD", "D:\c.txt", "D:\b"}, Latest(20), "使うと先頭へ。表記は今回のもの")
        CollectionAssert.AreEqual({"d:\A.MD", "D:\c.txt"}, Latest(2))
        Dim first As RecentEntry = _store.GetLatest(1).Single()
        Assert.AreEqual(_now, first.UsedAt)
        Assert.IsFalse(first.IsFolder)
        Assert.IsTrue(_store.GetLatest(3)(2).IsFolder)
        ' 同じ日時なら、後に記録したものが先（新しく足したものも、記録し直したものも）
        _store.RecordUse("D:\d", True)
        CollectionAssert.AreEqual({"D:\d", "d:\A.MD"}, Latest(2))
        _store.RecordUse("D:\c.txt", False)
        CollectionAssert.AreEqual({"D:\c.txt", "D:\d", "d:\A.MD"}, Latest(3), "同じ日時に記録し直したものも先頭")
        ' 時刻が戻っても、記録したものが先頭
        _now = _now.AddDays(-1)
        _store.RecordUse("D:\b", True)
        CollectionAssert.AreEqual({"D:\b", "D:\c.txt"}, Latest(2))
    End Sub

    ''' <summary>表に残すのは新しいものから上限の件数まで。1 件の削除と、全消去（02 §4.4）。</summary>
    <TestMethod>
    Public Sub TrimsRemovesAndClears()
        For i As Integer = 1 To RecentStore.MaxEntries + 5
            _now = _now.AddSeconds(1)
            _store.RecordUse("D:\file" & i.ToString(Globalization.CultureInfo.InvariantCulture), False)
        Next
        Dim all As String() = Latest(RecentStore.MaxEntries + 100)
        Assert.AreEqual(RecentStore.MaxEntries, all.Length)
        Assert.AreEqual("D:\file" & (RecentStore.MaxEntries + 5).ToString(Globalization.CultureInfo.InvariantCulture), all(0))
        Assert.AreEqual("D:\file6", all(all.Length - 1), "古い 5 件を消した")
        Assert.IsTrue(_store.Remove("d:\FILE6"))
        Assert.IsFalse(_store.Remove("D:\file6"))
        Assert.AreEqual(RecentStore.MaxEntries - 1, Latest(1000).Length)
        _store.Clear()
        Assert.AreEqual(0, Latest(20).Length)
        Assert.ThrowsExactly(Of ArgumentException)(Sub() _store.RecordUse("", False))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() _store.GetLatest(-1))
    End Sub

    ''' <summary>記録・1 件の削除・全消去のたびに、変更を知らせる（消すものがなかった削除では知らせない。M1-96a）。</summary>
    <TestMethod>
    Public Sub RaisesChanged()
        Dim count As Integer = 0
        AddHandler _store.Changed, Sub(sender, e) count += 1
        _store.RecordUse("D:\a.md", False)
        Assert.AreEqual(1, count)
        Assert.IsTrue(_store.Remove("D:\a.md"))
        Assert.AreEqual(2, count)
        Assert.IsFalse(_store.Remove("D:\a.md"))
        Assert.AreEqual(2, count, "消すものがなければ知らせない")
        _store.Clear()
        Assert.AreEqual(3, count)
    End Sub

    ''' <summary>行の表示用の表記の列の値（NULL なら Nothing）。</summary>
    Private Function StoredDisplayPath(path As String) As String
        Using connection As Microsoft.Data.Sqlite.SqliteConnection = New AppDatabase(IO.Path.Combine(_folder, "app.db")).OpenConnection(),
              command As Microsoft.Data.Sqlite.SqliteCommand = connection.CreateCommand()
            command.CommandText = "SELECT display_path FROM recent WHERE path_key = $key;"
            command.Parameters.AddWithValue("$key", AppDatabase.PathKey(path))
            Return TryCast(command.ExecuteScalar(), String)
        End Using
    End Function

    ''' <summary>
    ''' 表示用の表記（02 §4.2、07 §1 #315、M4-69）: 照合用と違う表記で使ったらその表記を覚え、照合用の表記で使っても（消してから足し直しても）引き継ぐ。
    ''' 新しいほかの表記で使えば替える。照合用と同じなら NULL。履歴から削除は照合用の表記で効く。
    ''' </summary>
    <TestMethod>
    Public Sub KeepsDisplayPaths()
        _store.RecordUse("\\nas\share\a.md", False, "J:\a.md")
        _now = _now.AddMinutes(1)
        _store.RecordUse("D:\b", True)
        Dim first As RecentEntry = _store.GetLatest(20).Last()
        Assert.AreEqual("\\nas\share\a.md", first.Path, "照合用の表記")
        Assert.AreEqual("J:\a.md", first.DisplayPath, "使った表記")
        Assert.AreEqual("J:\a.md", first.ToString())
        _now = _now.AddMinutes(1)
        _store.RecordUse("\\nas\share\a.md", False)
        CollectionAssert.AreEqual({"\\nas\share\a.md", "D:\b"}, Latest(20), "使うと先頭へ")
        Assert.AreEqual("J:\a.md", _store.GetLatest(1).Single().DisplayPath, "照合用の表記で使っても引き継ぐ")
        _store.RecordUse("\\nas\share\a.md", False, "\\nas\share\a.md")
        Assert.AreEqual("J:\a.md", _store.GetLatest(1).Single().DisplayPath, "照合用と同じ表記を渡しても引き継ぐ")
        _store.RecordUse("\\nas\share\a.md", False, "K:\a.md")
        Assert.AreEqual("K:\a.md", _store.GetLatest(1).Single().DisplayPath, "新しいほかの表記に替える")
        Assert.AreEqual(2, _store.GetLatest(20).Count, "同じ場所は 1 行")
        _store.RecordUse("D:\c", True, "D:\c")
        Assert.IsNull(StoredDisplayPath("D:\c"), "照合用と同じなら NULL")
        Assert.IsNull(StoredDisplayPath("D:\b"))
        Assert.AreEqual("D:\b", _store.GetLatest(20).Last().DisplayPath, "表示用の表記がなければ照合用の表記")
        Assert.AreEqual("K:\a.md", StoredDisplayPath("\\nas\share\a.md"))

        Assert.IsFalse(_store.Remove("K:\a.md"), "表示用の表記では消さない")
        Assert.IsTrue(_store.Remove("\\NAS\share\A.md"), "照合用の表記（大文字小文字は区別しない）で消す")
        CollectionAssert.AreEqual({"D:\c", "D:\b"}, Latest(20))
        _store.RecordUse("\\nas\share\a.md", False)
        Assert.AreEqual("\\nas\share\a.md", _store.GetLatest(1).Single().DisplayPath, "消した行の表記は引き継がない")
    End Sub

End Class
