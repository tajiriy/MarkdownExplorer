Imports MarkdownExplorer.Core.QuickAccess
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class PinBackupTests

    Private _folder As String
    Private _now As DateTime

    <TestInitialize>
    Public Sub CreateFolder()
        _folder = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(_folder)
        _now = New DateTime(2026, 12, 3, 10, 15, 0, DateTimeKind.Utc)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If IO.Directory.Exists(_folder) Then IO.Directory.Delete(_folder, True)
    End Sub

    Private Function CreateStore(name As String) As PinStore
        Dim database As New AppDatabase(IO.Path.Combine(_folder, name))
        database.Initialize()
        Return New PinStore(database, Function() _now)
    End Function

    Private Shared Function Layout(store As PinStore) As String()
        Return store.GetGroups().Select(Function(group) group.Name & If(group.Collapsed, "(閉)", "") & ":" &
                                            String.Join(",", group.Pins.Select(Function(pin) pin.Path & If(pin.Alias Is Nothing, "", "=" & pin.Alias)))).ToArray()
    End Function

    ''' <summary>
    ''' 書き出し（02 §4.2、M1-77）: グループ・ピン（別名・日時・折りたたみ・並び）を JSON にして、別の app.db に入れ直すと同じになる（置き換え）。
    ''' </summary>
    <TestMethod>
    Public Sub ExportsAndImportsRoundTrip()
        Dim source As PinStore = CreateStore("a.db")
        Dim work As Long = source.AddGroup("仕事")
        Dim docs As Pin = source.AddPin("D:\docs", True, work)
        source.SetAlias(docs.Id, "資料")
        source.AddPin("D:\spec.md", False, work)
        source.AddPin("D:\notes", True)
        source.SetGroupCollapsed(work, True)
        Dim json As String = PinExportSerializer.Serialize(source.Export())
        StringAssert.Contains(json, """alias"": ""資料""")
        StringAssert.Contains(json, """version"": 1")

        Dim target As PinStore = CreateStore("b.db")
        target.AddPin("E:\old", True)
        _now = _now.AddDays(1)
        Assert.AreEqual(3, target.Import(PinExportSerializer.Deserialize(json), replace:=True).PinCount)
        CollectionAssert.AreEqual(Layout(source), Layout(target), "置き換えると同じになる")
        CollectionAssert.AreEqual({"仕事(閉):D:\docs=資料,D:\spec.md", "未分類:D:\notes"}, Layout(target))
        Assert.AreEqual(New DateTime(2026, 12, 3, 10, 15, 0, DateTimeKind.Utc), target.FindPin("D:\docs").CreatedAt, "ピン留めした日時も戻す")
    End Sub

    ''' <summary>
    ''' 足すとき（置き換えないとき）: 同じ名前のグループへ足し、なければ作る。もうピン留めしてある場所は飛ばす。途中で失敗したら何も変えない。
    ''' </summary>
    <TestMethod>
    Public Sub ImportsByMerging()
        Dim store As PinStore = CreateStore("a.db")
        Dim work As Long = store.AddGroup("仕事")
        store.AddPin("D:\a", True, work)
        Dim export As New PinExport With {.Groups = New List(Of PinExportGroup) From {
            New PinExportGroup With {.Name = "仕事", .Pins = New List(Of PinExportItem) From {
                New PinExportItem With {.Path = "d:\A", .IsFolder = True},
                New PinExportItem With {.Path = "D:\b", .IsFolder = True, .Alias = " B "}}},
            New PinExportGroup With {.Name = "家", .Collapsed = True, .Pins = New List(Of PinExportItem) From {
                New PinExportItem With {.Path = "D:\c", .IsFolder = False}}}}}
        Dim changed As Integer = 0
        AddHandler store.Changed, Sub(sender, e) changed += 1
        Assert.AreEqual(2, store.Import(export, replace:=False).PinCount)
        CollectionAssert.AreEqual({"仕事:D:\a,D:\b=B", "家(閉):D:\c"}, Layout(store))
        Assert.AreEqual(1, changed)

        Dim broken As New PinExport With {.Groups = New List(Of PinExportGroup) From {
            New PinExportGroup With {.Name = "新", .Pins = New List(Of PinExportItem) From {New PinExportItem With {.Path = "D:\x"}}},
            New PinExportGroup With {.Name = " "}}}
        Assert.ThrowsExactly(Of ArgumentException)(Function() store.Import(broken, replace:=True))
        CollectionAssert.AreEqual({"仕事:D:\a,D:\b=B", "家(閉):D:\c"}, Layout(store), "途中で失敗したら何も変えない")
    End Sub

    ''' <summary>変わったことを知らせるイベントは、変わったときだけ起きる（自動バックアップの合図）。</summary>
    <TestMethod>
    Public Sub RaisesChangedOnlyWhenChanged()
        Dim store As PinStore = CreateStore("a.db")
        Dim changed As Integer = 0
        AddHandler store.Changed, Sub(sender, e) changed += 1
        Dim group As Long = store.AddGroup("g")
        Dim pin As Pin = store.AddPin("D:\a", True, group)
        store.AddPin("d:\A", True)
        store.SetAlias(pin.Id, "a")
        store.RenameGroup(group, "h")
        store.SetGroupCollapsed(group, True)
        store.MoveGroup(group, 0)
        store.MovePin(pin.Id, group, 0)
        store.ChangePinPath(pin.Id, "D:\b", True)
        store.RemovePin(pin.Id)
        store.RemovePin(pin.Id)
        store.RenameGroup(999, "x")
        store.DeleteGroup(group, True)
        store.DeleteGroup(group, True)
        Assert.AreEqual(10, changed, "もう一度ピン留め・ない番号の操作では起きない")
    End Sub

    ''' <summary>
    ''' 自動バックアップ（04 §11、M1-77）: pins-&lt;日時&gt;.json に書き、新しいものから 10 世代だけ残す。読める最も新しいものを読む（壊れたものは飛ばす）。
    ''' </summary>
    <TestMethod>
    Public Sub KeepsTenGenerations()
        Dim backupsFolder As String = IO.Path.Combine(_folder, "backups")
        Dim backups As New PinBackups(backupsFolder, Function() _now)
        Dim store As PinStore = CreateStore("a.db")
        For i As Integer = 1 To 12
            store.AddPin("D:\p" & i.ToString(Globalization.CultureInfo.InvariantCulture), True)
            backups.Save(store.Export())
            If i Mod 3 <> 0 Then _now = _now.AddSeconds(1)
        Next
        Dim files As List(Of String) = backups.List()
        Assert.AreEqual(PinBackups.Generations, files.Count)
        Assert.AreEqual(PinBackups.Generations, IO.Directory.GetFiles(backupsFolder).Length, "一時ファイルも古い世代も残さない")
        Assert.AreEqual(12, backups.Load(files(0)).Groups.Single().Pins.Count, "最も新しいもの（同じ時刻のものは、後に書いたもの）が先頭")
        Assert.AreEqual(11, backups.Load(files(1)).Groups.Single().Pins.Count)
        Assert.AreEqual(12, backups.LoadLatest().PinCount)
        Assert.AreEqual(files(0), backups.LoadLatest().Path)
        IO.File.WriteAllText(files(0), "{ 壊れた")
        Assert.AreEqual(11, backups.LoadLatest().PinCount, "壊れたものは飛ばす")
        Assert.IsNull(New PinBackups(IO.Path.Combine(_folder, "none")).LoadLatest())
    End Sub

    ''' <summary>
    ''' 中身が最も新しい世代と同じなら書かない（書き出した日時は比べない）。復元では、ピンが 1 つ以上ある最も新しい世代を選べる（空の状態で
    ''' ピンを空にしない）。前に書けずに残った一時ファイルは、次に書くときに消す。
    ''' </summary>
    <TestMethod>
    Public Sub SkipsIdenticalAndEmptyGenerations()
        Dim backupsFolder As String = IO.Path.Combine(_folder, "backups")
        Dim backups As New PinBackups(backupsFolder, Function() _now)
        Dim store As PinStore = CreateStore("a.db")
        store.AddPin("D:\a", True)
        Dim first As String = backups.Save(AddressOf store.Export)
        _now = _now.AddMinutes(1)
        Assert.AreEqual(first, backups.Save(AddressOf store.Export), "同じ中身なら書かず、今の世代を返す")
        Assert.AreEqual(1, backups.List().Count)
        IO.File.WriteAllText(IO.Path.Combine(backupsFolder, "pins-20261203-000000-000.json.tmp"), "書きかけ")
        store.DeleteGroup(store.GetGroups().Single().Id, deletePins:=True)
        Dim emptied As String = backups.Save(AddressOf store.Export)
        Assert.AreNotEqual(first, emptied)
        Assert.AreEqual(0, IO.Directory.GetFiles(backupsFolder, "*.tmp").Length, "残っていた一時ファイルを消した")
        Assert.AreEqual(0, backups.LoadLatest().PinCount, "最も新しいのは空の状態")
        Dim restorable As PinBackup = backups.LoadLatest(requirePins:=True)
        Assert.AreEqual(first, restorable.Path, "ピンのある最も新しい世代")
        Assert.AreEqual(1, restorable.PinCount)
    End Sub

    ''' <summary>
    ''' グループの開閉だけが違う中身は、同じとみなして書かない（開閉を繰り返しても、誤操作の前の世代が 10 世代の枠から押し出されない。M1-98c）。
    ''' 書くときは、そのときの開閉も残す。
    ''' </summary>
    <TestMethod>
    Public Sub IgnoresCollapseOnlyChanges()
        Dim backups As New PinBackups(IO.Path.Combine(_folder, "backups"), Function() _now)
        Dim store As PinStore = CreateStore("a.db")
        Dim group As Long = store.AddGroup("仕事")
        store.AddPin("D:\a", True, group)
        Dim first As String = backups.Save(AddressOf store.Export)
        For i As Integer = 1 To 12
            _now = _now.AddSeconds(1)
            store.SetGroupCollapsed(group, i Mod 2 = 1)
            Assert.AreEqual(first, backups.Save(AddressOf store.Export), "開閉だけの違いでは書かない")
        Next
        Assert.AreEqual(1, backups.List().Count)
        _now = _now.AddSeconds(1)
        store.SetGroupCollapsed(group, True)
        store.AddPin("D:\b", True, group)
        Dim second As String = backups.Save(AddressOf store.Export)
        Assert.AreNotEqual(first, second)
        Assert.IsTrue(backups.Load(second).Groups.Single(Function(item) item.Name = "仕事").Collapsed, "書くときは開閉も残す")
    End Sub

    ''' <summary>
    ''' 表示用の表記（02 §4.2、04 §11、07 §1 #315、M4-69）: 書き出しの <c>path</c> は照合用の表記、表示用の表記が違えば <c>displayPath</c> を足す
    ''' （同じなら書かない）。形の版は 1 のまま。読み直して入れると表示用の表記も戻る。0.9.1 の書き出し（<c>displayPath</c> なし）も読める。
    ''' </summary>
    <TestMethod>
    Public Sub ExportsDisplayPaths()
        Dim source As PinStore = CreateStore("a.db")
        source.AddPin("\\nas\share\docs", True, Nothing, "J:\docs")
        source.AddPin("D:\same", True, Nothing, "D:\same")
        source.AddPin("\\nas\share\other", True)
        Dim json As String = PinExportSerializer.Serialize(source.Export())
        StringAssert.Contains(json, """path"": ""\\\\nas\\share\\docs""", "path は照合用の表記")
        StringAssert.Contains(json, """displayPath"": ""J:\\docs""")
        Assert.AreEqual(1, json.Split({"displayPath"}, StringSplitOptions.None).Length - 1, "照合用と同じなら displayPath を書かない")
        StringAssert.Contains(json, """version"": 1", "形の版は上げない")
        Dim export As PinExport = PinExportSerializer.Deserialize(json)
        CollectionAssert.AreEqual({"J:\docs", Nothing, Nothing}, export.Groups.Single().Pins.Select(Function(pin) pin.DisplayPath).ToArray())

        Dim target As PinStore = CreateStore("b.db")
        Assert.AreEqual(3, target.Import(export, replace:=True).PinCount)
        Dim restored As Pin = target.FindPin("\\nas\share\docs")
        Assert.AreEqual("\\nas\share\docs", restored.Path)
        Assert.AreEqual("J:\docs", restored.DisplayPath, "表示用の表記も戻る")
        Assert.IsFalse(target.FindPin("D:\same").HasDisplayPath)
        Assert.IsFalse(target.FindPin("\\nas\share\other").HasDisplayPath)

        ' 0.9.1 の書き出し（displayPath なし）・空の displayPath
        Dim old As PinExport = PinExportSerializer.Deserialize("{""version"": 1, ""groups"": [{""name"": ""a"", ""pins"": [{""path"": ""D:\\x"", ""displayPath"": "" ""}, {""path"": ""D:\\y""}]}]}")
        Assert.IsTrue(old.Groups.Single().Pins.All(Function(pin) pin.DisplayPath Is Nothing), "空の表示用の表記は外す")
        ' 0.9.1 の読み込みと同じく、知らない項目は無視する
        Assert.AreEqual("D:\x", PinExportSerializer.Deserialize("{""groups"": [{""name"": ""a"", ""pins"": [{""path"": ""D:\\x"", ""unknown"": 1}]}]}").Groups.Single().Pins.Single().Path)
    End Sub

    ''' <summary>
    ''' 自動バックアップの「中身が同じなら書かない」は、表示用の表記も比べる（表示用の表記を覚えただけでも、新しい世代を書く。M4-69）。
    ''' 壊れた app.db を作り直して戻すと（読み替えずに取り込む）、表示用の表記も戻る。
    ''' </summary>
    <TestMethod>
    Public Sub BacksUpAndRestoresDisplayPaths()
        Dim backups As New PinBackups(IO.Path.Combine(_folder, "backups"), Function() _now)
        Dim store As PinStore = CreateStore("a.db")
        store.AddPin("\\nas\share\docs", True)
        Dim first As String = backups.Save(AddressOf store.Export)
        _now = _now.AddSeconds(1)
        Assert.AreEqual(first, backups.Save(AddressOf store.Export))
        Assert.IsTrue(store.SetDisplayPathIfMissing("\\nas\share\docs", "J:\docs"))
        Dim second As String = backups.Save(AddressOf store.Export)
        Assert.AreNotEqual(first, second, "表示用の表記の違いも、違う中身")
        Assert.AreEqual("J:\docs", backups.Load(second).Groups.Single().Pins.Single().DisplayPath)

        Dim fresh As PinStore = CreateStore("fresh.db")
        Assert.AreEqual(1, PinRecovery.Restore(fresh, backups.LoadLatest(requirePins:=True)))
        Dim restored As Pin = fresh.FindPin("\\nas\share\docs")
        Assert.AreEqual("\\nas\share\docs", restored.Path, "照合用の表記のまま取り込む")
        Assert.AreEqual("J:\docs", restored.DisplayPath, "表示用の表記も戻る")
    End Sub

    ''' <summary>読めない JSON（壊れている、新しい形、名前のないグループ、パスのないピン）は、決まった例外にする。</summary>
    <TestMethod>
    Public Sub RejectsBrokenExports()
        For Each json As String In {"{ 壊れた", "{""version"": 2}", "{""groups"": [{""pins"": []}]}", "{""groups"": [{""name"": ""a"", ""pins"": [{""alias"": ""x""}]}]}"}
            Assert.ThrowsExactly(Of PinExportFormatException)(Function() PinExportSerializer.Deserialize(json), json)
        Next
        Dim empty As PinExport = PinExportSerializer.Deserialize("{""groups"": [{""name"": ""a"", ""pins"": [{""path"": ""D:\\x"", ""alias"": "" ""}]}]}")
        Assert.IsNull(empty.Groups.Single().Pins.Single().Alias, "空の別名は外す")
    End Sub

End Class
