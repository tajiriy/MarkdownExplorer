Imports MarkdownExplorer.Core.QuickAccess
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class PinStoreTests

    Private _folder As String
    Private _database As AppDatabase
    Private _store As PinStore

    <TestInitialize>
    Public Sub CreateStore()
        _folder = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(_folder)
        _database = New AppDatabase(IO.Path.Combine(_folder, "app.db"))
        _database.Initialize()
        _store = New PinStore(_database, Function() New DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc))
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If IO.Directory.Exists(_folder) Then IO.Directory.Delete(_folder, True)
    End Sub

    ''' <summary>グループの名前とピン（「名前:別名か、パス」）を並べた順に。</summary>
    Private Function Layout() As String()
        Return _store.GetGroups().Select(Function(group) group.Name & ":" & String.Join(",", group.Pins.Select(Function(pin) pin.ToString()))).ToArray()
    End Function

    ''' <summary>
    ''' ピン留め（02 §4.2、M1-76）: グループを指定しなければ「未分類」へ（なければ作る）。同じパス（大文字小文字だけが違うものも）は 1 つだけ。
    ''' 別名、外す、パスの付け替え。
    ''' </summary>
    <TestMethod>
    Public Sub PinsIntoGroups()
        Dim work As Long = _store.AddGroup(" 仕事 ")
        Dim a As Pin = _store.AddPin("D:\docs", True)
        Dim b As Pin = _store.AddPin("D:\spec.md", False, work)
        _store.AddPin("D:\notes", True)
        CollectionAssert.AreEqual({"仕事:D:\spec.md", "未分類:D:\docs,D:\notes"}, Layout())
        Assert.AreEqual(a.Id, _store.AddPin("d:\DOCS", True).Id, "同じパスは 1 つだけ（今のピンを返す）")
        Assert.AreEqual(a.Id, _store.FindPin("D:\Docs").Id)
        Assert.IsNull(_store.FindPin("D:\none"))
        Assert.AreEqual(New DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc), b.CreatedAt)
        Assert.IsFalse(b.IsFolder)

        Assert.IsTrue(_store.SetAlias(a.Id, "  資料  "))
        Assert.AreEqual("資料", _store.FindPin("D:\docs").Alias)
        Assert.IsTrue(_store.SetAlias(a.Id, " "))
        Assert.IsNull(_store.FindPin("D:\docs").Alias, "空なら別名を外す")
        Assert.IsTrue(_store.ChangePinPath(b.Id, "E:\spec.md", False))
        Assert.AreEqual("E:\spec.md", _store.FindPin("e:\SPEC.md").Path)
        Assert.ThrowsExactly(Of PinAlreadyExistsException)(Function() _store.ChangePinPath(b.Id, "D:\notes", True), "もうほかのピンになっているパス")
        Assert.IsTrue(_store.RemovePin(b.Id))
        Assert.IsFalse(_store.RemovePin(b.Id))
        CollectionAssert.AreEqual({"仕事:", "未分類:D:\docs,D:\notes"}, Layout())
        Assert.ThrowsExactly(Of ArgumentException)(Function() _store.AddPin("D:\x", True, 999))
        Assert.ThrowsExactly(Of ArgumentException)(Function() _store.AddGroup("  "))
    End Sub

    ''' <summary>グループの名前の変更・折りたたみ・並べ替えと、ピンの移動・並べ替え（グループの間も）。並びは 0 からの連番に振り直す。</summary>
    <TestMethod>
    Public Sub ReordersGroupsAndPins()
        Dim first As Long = _store.AddGroup("1")
        Dim second As Long = _store.AddGroup("2")
        Dim third As Long = _store.AddGroup("3")
        _store.MoveGroup(third, 0)
        CollectionAssert.AreEqual({"3:", "1:", "2:"}, Layout())
        _store.MoveGroup(third, 99)
        CollectionAssert.AreEqual({"1:", "2:", "3:"}, Layout(), "範囲の外なら端")
        Assert.IsTrue(_store.RenameGroup(second, "二"))
        Assert.IsFalse(_store.RenameGroup(999, "x"))
        Assert.IsTrue(_store.SetGroupCollapsed(first, True))
        Assert.IsTrue(_store.GetGroups()(0).Collapsed)
        Assert.ThrowsExactly(Of ArgumentException)(Sub() _store.MoveGroup(999, 0))

        Dim p1 As Pin = _store.AddPin("D:\p1", True, first)
        Dim p2 As Pin = _store.AddPin("D:\p2", True, first)
        Dim p3 As Pin = _store.AddPin("D:\p3", True, first)
        _store.MovePin(p3.Id, first, 0)
        CollectionAssert.AreEqual({"1:D:\p3,D:\p1,D:\p2", "二:", "3:"}, Layout(), "同じグループの中の並べ替え")
        _store.MovePin(p1.Id, second, 0)
        _store.MovePin(p2.Id, second, 0)
        CollectionAssert.AreEqual({"1:D:\p3", "二:D:\p2,D:\p1", "3:"}, Layout(), "グループの間の移動")
        _store.MovePin(p3.Id, second, 1)
        CollectionAssert.AreEqual({"1:", "二:D:\p2,D:\p3,D:\p1", "3:"}, Layout())
        Assert.ThrowsExactly(Of ArgumentException)(Sub() _store.MovePin(999, second, 0))
        Assert.ThrowsExactly(Of ArgumentException)(Sub() _store.MovePin(p1.Id, 999, 0))
    End Sub

    ''' <summary>
    ''' グループを消す: ピンを「未分類」の最後へ移すか（なければ作る）、一緒に消すかを選ぶ（07 §1 #58）。「未分類」は、ほかに「未分類」がなければ、
    ''' ピンを残したまま消せない。
    ''' </summary>
    <TestMethod>
    Public Sub DeletesGroupsKeepingOrDroppingPins()
        Dim work As Long = _store.AddGroup("仕事")
        Dim home As Long = _store.AddGroup("家")
        _store.AddPin("D:\a", True, work)
        _store.AddPin("D:\b", True, work)
        _store.AddPin("D:\c", True, home)
        Assert.IsTrue(_store.DeleteGroup(work, deletePins:=False))
        CollectionAssert.AreEqual({"家:D:\c", "未分類:D:\a,D:\b"}, Layout(), "ピンは「未分類」へ（なければ作る）")
        Assert.IsTrue(_store.DeleteGroup(home, deletePins:=True))
        CollectionAssert.AreEqual({"未分類:D:\a,D:\b"}, Layout(), "ピンも一緒に消す")
        Assert.IsNull(_store.FindPin("D:\c"))
        Dim uncategorized As Long = _store.GetGroups().Single().Id
        Assert.ThrowsExactly(Of InvalidOperationException)(Function() _store.DeleteGroup(uncategorized, deletePins:=False))
        CollectionAssert.AreEqual({"未分類:D:\a,D:\b"}, Layout(), "何も変えない")
        Assert.IsTrue(_store.DeleteGroup(uncategorized, deletePins:=True))
        Assert.AreEqual(0, _store.GetGroups().Count)
        Assert.IsFalse(_store.DeleteGroup(uncategorized, deletePins:=True), "ないグループ")
        Dim empty As Long = _store.AddGroup("空")
        Assert.IsTrue(_store.DeleteGroup(empty, deletePins:=False), "ピンのないグループは、そのまま消す")
        Assert.AreEqual(0, _store.GetGroups().Count, "移す先の「未分類」は作らない")
    End Sub

    ''' <summary>
    ''' 移したピンは、移す先の「未分類」の今のピンの後ろに付く。「未分類」が 2 つあれば、消すのが「未分類」でも、もう一方へ移せる。
    ''' </summary>
    <TestMethod>
    Public Sub MovesPinsIntoAnotherUncategorized()
        Dim first As Long = _store.EnsureUncategorized()
        _store.AddPin("D:\x", True)
        Dim work As Long = _store.AddGroup("仕事")
        _store.AddPin("D:\a", True, work)
        _store.AddPin("D:\b", True, work)
        _store.DeleteGroup(work, deletePins:=False)
        CollectionAssert.AreEqual({"未分類:D:\x,D:\a,D:\b"}, Layout(), "今のピンの後ろへ")
        ' 「未分類」が 2 つある（前の版で作った・手で直した app.db など。今は作れない）
        Dim second As Long = InsertGroupDirectly(PinStore.UncategorizedName)
        _store.AddPin("D:\y", True, second)
        Assert.IsTrue(_store.DeleteGroup(first, deletePins:=False))
        CollectionAssert.AreEqual({"未分類:D:\y,D:\x,D:\a,D:\b"}, Layout(), "もう一方の「未分類」へ")
    End Sub

    ''' <summary>ピンの表示用の表記の列の値（NULL なら Nothing）。</summary>
    Private Function StoredDisplayPath(pinId As Long) As String
        Using connection As Microsoft.Data.Sqlite.SqliteConnection = _database.OpenConnection(), command As Microsoft.Data.Sqlite.SqliteCommand = connection.CreateCommand()
            command.CommandText = "SELECT display_path FROM pin WHERE id = $id;"
            command.Parameters.AddWithValue("$id", pinId)
            Return TryCast(command.ExecuteScalar(), String)
        End Using
    End Function

    ''' <summary>
    ''' 表示用の表記（02 §4.2、07 §1 #315、M4-69）: ピン留めしたときの表記を覚え（照合用と同じなら NULL）、同じ場所をほかの表記でもう一度ピン留めしても
    ''' 最初の表記のまま。表示用の表記のないピンだけ、ほかの表記で使ったときに覚える。照らし合わせ（探す・外す・別名）は照合用の表記で効き、
    ''' 付け替えると表示用の表記を消す。
    ''' </summary>
    <TestMethod>
    Public Sub KeepsDisplayPaths()
        Dim changed As Integer = 0
        AddHandler _store.Changed, Sub(sender, e) changed += 1
        Dim mapped As Pin = _store.AddPin("\\nas\share\docs", True, Nothing, "J:\docs")
        Assert.AreEqual("\\nas\share\docs", mapped.Path, "照合用の表記")
        Assert.AreEqual(AppDatabase.PathKey("\\nas\share\docs"), mapped.PathKey)
        Assert.AreEqual("J:\docs", mapped.DisplayPath, "ピン留めしたときの表記")
        Assert.IsTrue(mapped.HasDisplayPath)
        Assert.AreEqual("J:\docs", mapped.ToString())
        Assert.AreEqual("J:\docs", StoredDisplayPath(mapped.Id))
        Dim same As Pin = _store.AddPin("D:\same", True, Nothing, "D:\same")
        Assert.IsNull(StoredDisplayPath(same.Id), "照合用と同じ表記なら NULL")
        Assert.AreEqual("D:\same", same.DisplayPath)
        Assert.IsFalse(same.HasDisplayPath)
        Dim plain As Pin = _store.AddPin("\\nas\share\other", True)
        Assert.IsNull(StoredDisplayPath(plain.Id), "表示用の表記を渡さなければ NULL")
        Assert.AreEqual(3, changed)

        ' 同じ場所をほかの表記でもう一度ピン留めしても、最初の表記のまま
        Assert.AreEqual(mapped.Id, _store.AddPin("\\NAS\share\docs", True, Nothing, "K:\docs").Id)
        Assert.AreEqual("J:\docs", _store.FindPin("\\nas\share\docs").DisplayPath)
        Assert.IsFalse(_store.SetDisplayPathIfMissing("\\nas\share\docs", "K:\docs"), "もう表示用の表記があれば変えない")
        Assert.AreEqual("J:\docs", _store.FindPin("\\nas\share\docs").DisplayPath)
        Assert.AreEqual(3, changed)

        ' 表示用の表記のないピンは、ほかの表記で使ったときに覚える
        Assert.IsFalse(_store.SetDisplayPathIfMissing("\\nas\share\other", "\\nas\share\other"), "照合用と同じ表記")
        Assert.IsFalse(_store.SetDisplayPathIfMissing("\\nas\share\other", Nothing))
        Assert.IsFalse(_store.SetDisplayPathIfMissing("\\nas\share\none", "J:\none"), "ピンがない")
        Assert.IsFalse(_store.SetDisplayPathIfMissing("J:\other", "J:\other"), "表示用の表記では探さない")
        Assert.AreEqual(3, changed, "変えなければ知らせない")
        Assert.IsTrue(_store.SetDisplayPathIfMissing("\\NAS\SHARE\OTHER", "J:\other"), "照合用の表記（大文字小文字は区別しない）で探す")
        Assert.AreEqual(4, changed, "変えたら知らせる（自動バックアップ）")
        Assert.AreEqual("J:\other", _store.FindPin("\\nas\share\other").DisplayPath)
        Assert.AreEqual("\\nas\share\other", _store.FindPin("\\nas\share\other").Path, "照合用の表記は変えない")
        Assert.IsFalse(_store.SetDisplayPathIfMissing("\\nas\share\other", "K:\other"), "覚えた後は変えない")
        Assert.AreEqual("J:\other", _store.FindPin("\\nas\share\other").DisplayPath)
        Assert.ThrowsExactly(Of ArgumentException)(Function() _store.SetDisplayPathIfMissing("", "J:\x"))

        ' 照らし合わせは照合用の表記で効く
        Assert.IsNull(_store.FindPin("J:\docs"), "表示用の表記では探さない")
        Assert.IsTrue(_store.SetAlias(mapped.Id, "資料"))
        Assert.AreEqual("資料", _store.FindPin("\\nas\share\docs").ToString())
        CollectionAssert.AreEqual({"未分類:資料,D:\same,J:\other"}, Layout(), "サイドバーの文字は別名か表示用の表記")

        ' 付け替えると表示用の表記を消す
        Assert.IsTrue(_store.ChangePinPath(mapped.Id, "E:\moved\docs", True))
        Dim relinked As Pin = _store.FindPin("E:\moved\docs")
        Assert.AreEqual("E:\moved\docs", relinked.DisplayPath, "付け替え先（索引の表記）で出す")
        Assert.IsFalse(relinked.HasDisplayPath)
        Assert.IsNull(StoredDisplayPath(mapped.Id))
        Assert.AreEqual("資料", relinked.Alias, "別名は残す")
        Assert.IsTrue(_store.RemovePin(_store.FindPin("\\nas\share\other").Id), "表示用の表記のあるピンも外せる")
        Assert.IsNull(_store.FindPin("\\nas\share\other"))
    End Sub

    ''' <summary>グループを、PinStore を通さずに最後に足す（PinStore では作れない状態を作る）。</summary>
    Private Function InsertGroupDirectly(name As String) As Long
        Using connection As Microsoft.Data.Sqlite.SqliteConnection = _database.OpenConnection(), command As Microsoft.Data.Sqlite.SqliteCommand = connection.CreateCommand()
            command.CommandText = "INSERT INTO pin_group (name, sort_order) VALUES ($name, (SELECT coalesce(max(sort_order), -1) + 1 FROM pin_group)); SELECT last_insert_rowid();"
            command.Parameters.AddWithValue("$name", name)
            Return Convert.ToInt64(command.ExecuteScalar(), Globalization.CultureInfo.InvariantCulture)
        End Using
    End Function

    ''' <summary>
    ''' 「未分類」はアプリが使う名前（02 §4.2、M1-98b・M3-46）: ほかのグループを作る・名前を変えるときには付けられない（前後の空白も除いて比べる）。
    ''' 「未分類」は EnsureUncategorized で作る（あれば、並びの最初のものを返す）。「未分類」を「未分類」にするのは、何も変えない。
    ''' </summary>
    <TestMethod>
    Public Sub ReservesUncategorizedName()
        Dim changed As Integer = 0
        AddHandler _store.Changed, Sub(sender, e) changed += 1
        Assert.ThrowsExactly(Of ArgumentException)(Function() _store.AddGroup(PinStore.UncategorizedName))
        Assert.ThrowsExactly(Of ArgumentException)(Function() _store.AddGroup(" " & PinStore.UncategorizedName & " "))
        Assert.AreEqual(0, _store.GetGroups().Count)
        Dim work As Long = _store.AddGroup("仕事")
        Dim uncategorized As Long = _store.EnsureUncategorized()
        Assert.AreEqual(uncategorized, _store.EnsureUncategorized(), "あれば作らない")
        Assert.AreEqual(2, changed, "作ったときだけ知らせる")
        Assert.ThrowsExactly(Of ArgumentException)(Function() _store.RenameGroup(work, PinStore.UncategorizedName))
        Assert.IsTrue(_store.RenameGroup(uncategorized, PinStore.UncategorizedName), "「未分類」を「未分類」にするのは、そのまま")
        Assert.IsFalse(_store.RenameGroup(999, PinStore.UncategorizedName), "ないグループ")
        Assert.AreEqual(2, changed)
        CollectionAssert.AreEqual({"仕事:", "未分類:"}, Layout())
        Assert.AreEqual(uncategorized, _store.AddPin("D:\x", True).GroupId, "グループを指定しないピン留めは、その「未分類」へ")
    End Sub

End Class
