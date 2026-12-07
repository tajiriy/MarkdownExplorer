Imports MarkdownExplorer.Core.QuickAccess
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ピンのエクスポート／インポート（02 §4.2。07 §1 #182・#242。M3-46）。</summary>
<TestClass>
Public Class PinTransferTests

    Private _folder As String
    Private _store As PinStore
    Private ReadOnly _now As New DateTime(2026, 12, 5, 9, 0, 0, DateTimeKind.Utc)

    <TestInitialize>
    Public Sub CreateStore()
        _folder = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(_folder)
        Dim database As New AppDatabase(IO.Path.Combine(_folder, "app.db"))
        database.Initialize()
        _store = New PinStore(database, Function() _now)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If IO.Directory.Exists(_folder) Then IO.Directory.Delete(_folder, True)
    End Sub

    ''' <summary>グループ（折りたたんでいれば「(閉)」）とピン（パス、別名があれば「=別名」）を並べた順に。</summary>
    Private Function Layout() As String()
        Return _store.GetGroups().Select(Function(group) group.Name & If(group.Collapsed, "(閉)", "") & ":" &
                                             String.Join(",", group.Pins.Select(Function(pin) pin.Path & If(pin.Alias Is Nothing, "", "=" & pin.Alias)))).ToArray()
    End Function

    Private Shared Function Group(name As String, collapsed As Boolean, ParamArray pins As PinExportItem()) As PinExportGroup
        Return New PinExportGroup With {.Name = name, .Collapsed = collapsed, .Pins = pins.ToList()}
    End Function

    Private Shared Function Item(path As String, Optional [alias] As String = Nothing) As PinExportItem
        Return New PinExportItem With {.Path = path, .Alias = [alias], .IsFolder = True}
    End Function

    ''' <summary>読めない・形式の違うファイル（設定の書き出しなど）は取り込まない。書き出したものは読める。</summary>
    <TestMethod>
    Public Sub ParsesOnlyPinFiles()
        Assert.AreEqual(PinImportProblem.Unreadable, PinTransfer.Parse("").Problem)
        Assert.AreEqual(PinImportProblem.Unreadable, PinTransfer.Parse("{ 壊れている").Problem)
        Assert.AreEqual(PinImportProblem.Unreadable, PinTransfer.Parse("[1, 2]").Problem)
        Assert.AreEqual(PinImportProblem.NotPins, PinTransfer.Parse("{""General"": {}, ""Indexing"": {}}").Problem, "設定の書き出しなど")
        Assert.AreEqual(PinImportProblem.Unreadable, PinTransfer.Parse("{""groups"": 5}").Problem, "型が違う")
        Assert.AreEqual(PinImportProblem.Unreadable, PinTransfer.Parse("{""groups"": [{""name"": "" ""}]}").Problem, "名前のないグループ")
        Assert.AreEqual(PinImportProblem.Unreadable, PinTransfer.Parse("{""groups"": [{""name"": ""a"", ""pins"": [{""alias"": ""x""}]}]}").Problem, "パスのないピン")
        Dim newer As PinImportFile = PinTransfer.Parse("{""version"": 99, ""groups"": []}")
        Assert.AreEqual(PinImportProblem.Unreadable, newer.Problem, "この版より新しい形")
        StringAssert.Contains(newer.Message, "99")
        Assert.AreEqual(PinImportProblem.None, PinTransfer.Parse("{""Groups"": []}").Problem, "大文字小文字は区別しない")
        _store.AddPin("D:\docs", True)
        Dim parsed As PinImportFile = PinTransfer.Parse(PinExportSerializer.Serialize(_store.Export()))
        Assert.AreEqual(PinImportProblem.None, parsed.Problem)
        Assert.AreEqual("D:\docs", parsed.Export.Groups.Single().Pins.Single().Path)
    End Sub

    ''' <summary>ピンにできるパスの形: ドライブか UNC の共有以下の絶対パスにそろえる。\\?\・\\.\ の形、相対パス、「.」「..」、使えない文字は拒む。</summary>
    <TestMethod>
    Public Sub NormalizesPinPaths()
        Assert.AreEqual("D:\docs", PinTransfer.NormalizePinPath(" d:\docs\ "))
        Assert.AreEqual("D:\docs\a", PinTransfer.NormalizePinPath("D:/docs/a"))
        Assert.AreEqual("D:\", PinTransfer.NormalizePinPath("D:\"))
        Assert.AreEqual("\\nas\share\a", PinTransfer.NormalizePinPath("\\nas\share\a\"))
        For Each invalid As String In {Nothing, "", "  ", "docs\a", "D:docs", "\\?\D:\docs", "//?/D:/docs", "\\.\D:", "\\?\UNC\nas\share", "\\nas",
                                       "D:\a\..\b", "D:\a\.\b", "D:\a*b", "D:\a?b", "D:\a\\b", "D:\a:b", "http://example.com/a"}
            Assert.IsNull(PinTransfer.NormalizePinPath(invalid), If(invalid, "Nothing"))
        Next
    End Sub

    ''' <summary>
    ''' 足すピンのパスをそろえる: 使えないパスのピンを除いて数え、形をそろえてから表記を読み替える（07 §1 #71）。別名の空白は除き、空なら外す。
    ''' ピンがなくなったグループも残す。元の書き出しは変えない。そろえた後なら、末尾の区切りの違う場所も、もうピン留めしている場所と分かる。
    ''' </summary>
    <TestMethod>
    Public Sub PreparesPaths()
        Dim export As New PinExport With {.Groups = New List(Of PinExportGroup) From {
            Group("仕事", True, Item("z:\docs\", " 資料 "), Item("relative"), Item("\\?\D:\x"), Item("E:\notes.md", " "), Nothing),
            Group("空", False, Item("D:\a\..\b"))}}
        Dim resolve As Func(Of String, String) = Function(path) If(path.StartsWith("Z:\", StringComparison.Ordinal), "\\nas\share" & path.Substring(2), path)
        Dim prepared As PreparedPinImport = PinTransfer.Prepare(export, resolve)
        Assert.AreEqual(4, prepared.InvalidCount, "使えないパス 3 件と、空のピン")
        CollectionAssert.AreEqual({"仕事", "空"}, prepared.Export.Groups.Select(Function(item) item.Name).ToArray(), "ピンがなくなったグループも残す")
        Dim pins As List(Of PinExportItem) = prepared.Export.Groups(0).Pins
        CollectionAssert.AreEqual({"\\nas\share\docs", "E:\notes.md"}, pins.Select(Function(pin) pin.Path).ToArray(), "そろえてから読み替える")
        CollectionAssert.AreEqual({"Z:\docs", Nothing}, pins.Select(Function(pin) pin.DisplayPath).ToArray(),
                                  "displayPath のないファイルは、読み替えた表記と違えば、そろえたファイルの表記を表示用に（07 §1 #315）")
        Assert.AreEqual("資料", pins(0).Alias)
        Assert.IsNull(pins(1).Alias)
        Assert.IsTrue(pins(0).IsFolder)
        Assert.IsTrue(prepared.Export.Groups(0).Collapsed)
        Assert.AreEqual("z:\docs\", export.Groups(0).Pins(0).Path, "元の書き出しは変えない")
        Assert.AreEqual(5, export.Groups(0).Pins.Count)

        _store.AddPin("\\NAS\share\docs", True)
        Dim plan As PinImportPlan = PinImportPlan.Create(_store.GetGroups(), prepared.Export)
        Assert.AreEqual(1, plan.AlreadyPinnedCount, "読み替えた後の表記で、もうピン留めしている")
        Assert.AreEqual(1, plan.PinCount)
    End Sub

    ''' <summary>
    ''' 表示用の表記（02 §4.2、07 §1 #315、M4-69）: ファイルの displayPath は、そろえて読み替えると照合用の表記と同じ場所になるときだけ使う（ドライブの
    ''' 割り当てが違えば使わない。使えない形も使わないが、ピンは足す）。照合用と同じなら覚えない。displayPath のないピンは、ファイルの path が
    ''' 読み替えた表記と違えば、それを表示用にする。取り込むと表示用の表記も入り、照合用の表記で照らし合わせる。
    ''' </summary>
    <TestMethod>
    Public Sub PreparesDisplayPaths()
        ' この PC では Z: が \\nas\share、Y: が \\other\share（書き出した PC では Y: が \\nas\share だった）
        Dim resolve As Func(Of String, String) =
            Function(path)
                If path.StartsWith("Z:\", StringComparison.OrdinalIgnoreCase) Then Return "\\nas\share" & path.Substring(2)
                If path.StartsWith("Y:\", StringComparison.OrdinalIgnoreCase) Then Return "\\other\share" & path.Substring(2)
                Return path
            End Function
        Dim json As String = "{""groups"": [{""name"": ""仕事"", ""pins"": [" &
            "{""path"": ""\\\\nas\\share\\a"", ""displayPath"": ""z:/a/""}," &
            "{""path"": ""\\\\nas\\share\\b"", ""displayPath"": ""Y:\\b""}," &
            "{""path"": ""\\\\nas\\share\\c"", ""displayPath"": ""relative""}," &
            "{""path"": ""\\\\nas\\share\\d"", ""displayPath"": ""\\\\nas\\share\\d""}," &
            "{""path"": ""z:\\e""}," &
            "{""path"": ""D:\\f""}," &
            "{""path"": ""\\\\nas\\share\\g"", ""displayPath"": ""Z:\\G""}," &
            "{""path"": ""relative"", ""displayPath"": ""Z:\\h""}]}]}"
        Dim parsed As PinImportFile = PinTransfer.Parse(json)
        Assert.AreEqual(PinImportProblem.None, parsed.Problem)
        Dim prepared As PreparedPinImport = PinTransfer.Prepare(parsed.Export, resolve)
        Assert.AreEqual(1, prepared.InvalidCount, "path が使えない形のピンだけ除く")
        Dim pins As List(Of PinExportItem) = prepared.Export.Groups.Single().Pins
        CollectionAssert.AreEqual({"\\nas\share\a", "\\nas\share\b", "\\nas\share\c", "\\nas\share\d", "\\nas\share\e", "D:\f", "\\nas\share\g"},
                                  pins.Select(Function(pin) pin.Path).ToArray(), "照合用の表記")
        CollectionAssert.AreEqual({"Z:\a", Nothing, Nothing, Nothing, "Z:\e", Nothing, "Z:\G"}, pins.Select(Function(pin) pin.DisplayPath).ToArray(),
                                  "同じ場所になる displayPath（そろえる）だけ。違う場所・使えない形・照合用と同じは使わない。displayPath がなければファイルの path")

        _store.AddPin("\\NAS\share\d", True)
        Dim plan As PinImportPlan = _store.Import(prepared.Export, replace:=False)
        Assert.AreEqual(6, plan.PinCount)
        Assert.AreEqual(1, plan.AlreadyPinnedCount, "照合用の表記で照らし合わせる")
        Assert.AreEqual("Z:\a", _store.FindPin("\\nas\share\a").DisplayPath)
        Assert.IsFalse(_store.FindPin("\\nas\share\b").HasDisplayPath)
        Assert.AreEqual("Z:\e", _store.FindPin("\\nas\share\e").DisplayPath)
        Assert.IsNull(_store.FindPin("Z:\a"), "表示用の表記では探さない")

        ' 読み替えがなければ、同じ表記（大文字小文字の違い）だけを同じ場所とみなす
        Dim plain As PreparedPinImport = PinTransfer.Prepare(parsed.Export)
        Assert.IsTrue(plain.Export.Groups.Single().Pins.All(Function(pin) pin.DisplayPath Is Nothing))
    End Sub

    ''' <summary>
    ''' 足し方（02 §4.2）: もうピン留めしている場所は今のピン（グループ・別名）を残し、ファイルの中の 2 度目は飛ばす（数えない）。同じ名前のグループ
    ''' （大文字小文字を区別しない。ASCII でない文字も）の最後に足す。ないグループは今のグループの後ろに、ファイルの順で作る（ピンのないグループも。
    ''' 折りたたみはファイルの最初のもの）。ファイルの同じ名前のグループは 1 つにまとめ、「未分類」は今の「未分類」へ。今のグループの折りたたみは変えない。
    ''' ピン留めした日時のないピンは、取り込んだ日時にする。もう一度取り込んでも何も足さず、変更の知らせも出さない。
    ''' </summary>
    <TestMethod>
    Public Sub PlansAndImportsByAdding()
        Dim cafe As Long = _store.AddGroup("Café")
        Dim a As Pin = _store.AddPin("D:\a", True, cafe)
        _store.SetAlias(a.Id, "今の別名")
        _store.AddPin("D:\u", True)
        Dim home As Long = _store.AddGroup("家")
        _store.SetGroupCollapsed(home, True)
        Dim export As New PinExport With {.Groups = New List(Of PinExportGroup) From {
            Group("CAFÉ", True, Item("d:\A", "ファイルの別名"), Item("D:\b", "B"), Item("d:\B")),
            Group("未分類", True, Item("D:\c")),
            Group("新", True, Item("D:\u"), Item("D:\d")),
            Group("空", False),
            Group(" 新 ", False, Item("D:\e")),
            Group("家", False)}}
        Dim plan As PinImportPlan = PinImportPlan.Create(_store.GetGroups(), export)
        Assert.AreEqual(4, plan.PinCount, "D:\b・D:\c・D:\d・D:\e")
        Assert.AreEqual(2, plan.NewGroupCount, "「新」「空」")
        Assert.AreEqual(2, plan.AlreadyPinnedCount, "d:\A・D:\u（ファイルの中の 2 度目の d:\B は数えない）")
        Assert.IsFalse(plan.IsEmpty)

        Dim done As PinImportPlan = _store.Import(export, replace:=False)
        Assert.AreEqual(4, done.PinCount)
        CollectionAssert.AreEqual({"Café:D:\a=今の別名,D:\b=B", "未分類:D:\u,D:\c", "家(閉):", "新(閉):D:\d,D:\e", "空:"}, Layout())
        Assert.AreEqual(_now, _store.FindPin("D:\b").CreatedAt, "日時のないピンは、取り込んだ日時")

        Dim changed As Integer = 0
        AddHandler _store.Changed, Sub(sender, e) changed += 1
        Dim again As PinImportPlan = _store.Import(export, replace:=False)
        Assert.IsTrue(again.IsEmpty)
        Assert.AreEqual(6, again.AlreadyPinnedCount)
        Assert.AreEqual(0, changed, "何も足さなければ、知らせない")
        CollectionAssert.AreEqual({"Café:D:\a=今の別名,D:\b=B", "未分類:D:\u,D:\c", "家(閉):", "新(閉):D:\d,D:\e", "空:"}, Layout())
    End Sub

    ''' <summary>
    ''' 今の「未分類」がなければ、足すピンがあるときだけ「未分類」を作る（空の「未分類」は表示しないので作らない）。前後の空白の違う「未分類」も同じ
    ''' グループで、「未分類」は 1 つだけ。ほかのグループの名前の照合も前後の空白を除く。
    ''' </summary>
    <TestMethod>
    Public Sub CreatesUncategorizedOnlyForNewPins()
        Dim work As Long = _store.AddGroup("仕事")
        _store.AddPin("D:\a", True, work)
        Dim onlyPinned As New PinExport With {.Groups = New List(Of PinExportGroup) From {Group("未分類", False, Item("D:\a"))}}
        Dim plan As PinImportPlan = PinImportPlan.Create(_store.GetGroups(), onlyPinned)
        Assert.IsTrue(plan.IsEmpty)
        Assert.AreEqual(1, plan.AlreadyPinnedCount)
        _store.Import(onlyPinned, replace:=False)
        CollectionAssert.AreEqual({"仕事:D:\a"}, Layout())

        Dim withNew As New PinExport With {.Groups = New List(Of PinExportGroup) From {
            Group("未分類", True, Item("D:\b")), Group(" 仕事 ", False, Item("D:\c")), Group(" 未分類 ", False, Item("D:\d"))}}
        Assert.AreEqual(1, PinImportPlan.Create(_store.GetGroups(), withNew).NewGroupCount)
        _store.Import(withNew, replace:=False)
        CollectionAssert.AreEqual({"仕事:D:\a,D:\c", "未分類(閉):D:\b,D:\d"}, Layout(), "「未分類」は 1 つだけ")
    End Sub

End Class
