Imports MarkdownExplorer.Core.QuickAccess
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>利用者の操作でまとめてピン留め・解除する（Ctrl+Shift+P・サイドバーへのドラッグ。02 §4.2、M1-93）。</summary>
<TestClass>
Public Class PinActionsTests

    Private _folder As String
    Private _pins As PinStore

    <TestInitialize>
    Public Sub CreateStore()
        _folder = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(_folder)
        Dim database As New AppDatabase(IO.Path.Combine(_folder, "app.db"))
        database.Initialize()
        _pins = New PinStore(database)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools()
        If IO.Directory.Exists(_folder) Then IO.Directory.Delete(_folder, True)
    End Sub

    Private Shared Function Items(ParamArray paths As String()) As List(Of Tuple(Of String, Boolean))
        Return paths.Select(Function(path) Tuple.Create(path, Not path.EndsWith(".md", StringComparison.Ordinal))).ToList()
    End Function

    Private Function Pinned() As String()
        Return _pins.GetGroups().SelectMany(Function(group) group.Pins.Select(Function(pin) group.Name & ":" & pin.Path)).ToArray()
    End Function

    ''' <summary>まだのものがあればピン留めし（済みのものはそのまま）、すべて済みなら外す。同じ場所は 1 つにする。</summary>
    <TestMethod>
    Public Sub TogglesPins()
        Dim work As Long = _pins.AddGroup("Work")
        Dim result As PinActionResult = PinActions.Toggle(_pins, Items("C:\a", "C:\b.md"), Nothing)
        Assert.AreEqual(2, result.Pinned)
        CollectionAssert.AreEqual({"未分類:C:\a", "未分類:C:\b.md"}, Pinned())
        Assert.IsFalse(_pins.FindPin("C:\b.md").IsFolder)

        result = PinActions.Toggle(_pins, Items("c:\A", "C:\c", "C:\c"), work)
        Assert.AreEqual(1, result.Pinned, "済みの C:\a はそのまま、C:\c は 1 つだけ")
        CollectionAssert.AreEqual({"Work:C:\c", "未分類:C:\a", "未分類:C:\b.md"}.OrderBy(Function(text) text).ToArray(), Pinned().OrderBy(Function(text) text).ToArray())

        result = PinActions.Toggle(_pins, Items("C:\a", "C:\c"), Nothing)
        Assert.AreEqual(2, result.Unpinned, "すべて済みなら外す")
        CollectionAssert.AreEqual({"未分類:C:\b.md"}, Pinned())
        Assert.AreEqual(0, PinActions.Toggle(_pins, New List(Of Tuple(Of String, Boolean))(), Nothing).Pinned)
    End Sub

    ''' <summary>外す前に確かめる、別名のあるピン（M1-98b）。すべてピン留め済みで外すときだけ、別名のあるものを返す。</summary>
    <TestMethod>
    Public Sub ListsAliasedPinsBeforeUnpinning()
        Dim a As Pin = _pins.AddPin("C:\a", True)
        _pins.AddPin("C:\b", True)
        _pins.SetAlias(a.Id, "資料")
        CollectionAssert.AreEqual({"資料"}, PinActions.AliasedPinsToRemove(_pins, Items("C:\a", "c:\A", "C:\b")).Select(Function(pin) pin.Alias).ToArray(), "同じピンは 1 つ")
        Assert.AreEqual(0, PinActions.AliasedPinsToRemove(_pins, Items("C:\b")).Count, "別名がない")
        Assert.AreEqual(0, PinActions.AliasedPinsToRemove(_pins, Items("C:\a", "C:\new")).Count, "まだのものがあればピン留めするので、外さない")
        Assert.AreEqual(0, PinActions.AliasedPinsToRemove(_pins, Items()).Count)
    End Sub

    ''' <summary>外すだけ（M1-98b。確かめた後に、状態が変わっていてもピン留めには回らない）。</summary>
    <TestMethod>
    Public Sub UnpinsOnly()
        _pins.AddPin("C:\a", True)
        Dim result As PinActionResult = PinActions.Unpin(_pins, Items("c:\A", "C:\new", "C:\a"))
        Assert.AreEqual(1, result.Unpinned)
        Assert.AreEqual(0, result.Pinned, "ピン留めしていない場所は足さない")
        Assert.AreEqual(0, Pinned().Length)
    End Sub

    ''' <summary>グループへ移動（M1-98b）: 指定したグループの最後へ。グループがない・指定しないなら「未分類」へ（なければ作る）。ピンがなければ False。</summary>
    <TestMethod>
    Public Sub MovesPinToGroup()
        Dim work As Long = _pins.AddGroup("Work")
        Dim a As Pin = _pins.AddPin("C:\a", True, work)
        _pins.AddPin("C:\b", True, work)
        Assert.IsTrue(PinActions.MoveToGroup(_pins, a.Id, Nothing))
        CollectionAssert.AreEqual({"Work:C:\b", "未分類:C:\a"}, Pinned(), "未分類がなければ作る")
        Assert.IsTrue(PinActions.MoveToGroup(_pins, a.Id, work))
        CollectionAssert.AreEqual({"Work:C:\b", "Work:C:\a"}, Pinned(), "グループの最後へ")
        Assert.IsTrue(PinActions.MoveToGroup(_pins, a.Id, 9999))
        CollectionAssert.AreEqual({"Work:C:\b", "未分類:C:\a"}, Pinned(), "ないグループなら未分類へ")
        Assert.AreEqual(1, _pins.GetGroups().Where(Function(group) group.Name = PinStore.UncategorizedName).Count(), "未分類は 1 つのまま")
        Assert.IsFalse(PinActions.MoveToGroup(_pins, 9999, work))
    End Sub

    ''' <summary>
    ''' 表記をそろえてから照らし合わせる（割り当てたドライブと共有を同じ場所にする。07 §1 #71）。そろえる前の表記は表示用に覚える（07 §1 #315）。
    ''' </summary>
    <TestMethod>
    Public Sub ResolvesNotationBeforeMatching()
        Dim resolve As Func(Of String, String) = Function(path) If(path.StartsWith("Z:", StringComparison.OrdinalIgnoreCase), "\\nas\share" & path.Substring(2), path)
        PinActions.Toggle(_pins, Items("Z:\docs"), Nothing, resolve)
        CollectionAssert.AreEqual({"未分類:\\nas\share\docs"}, Pinned())
        Assert.AreEqual("Z:\docs", _pins.FindPin("\\nas\share\docs").DisplayPath, "ピン留めに使った表記を表示用に")
        Dim result As PinActionResult = PinActions.Toggle(_pins, Items("\\nas\share\docs"), Nothing, resolve)
        Assert.AreEqual(1, result.Unpinned, "もう一方の表記で外せる")
        Assert.AreEqual(0, Pinned().Length)
    End Sub

    ''' <summary>
    ''' 表示用の表記（07 §1 #315、M4-69）: 新しいピンは、そろえる前の表記を覚える（照合用と同じなら覚えない）。ピン留め済みの場所は、ほかの表記で
    ''' もう一度ピン留め・ドラッグしても最初の表記のまま。表示用の表記のあるピンも、どちらの表記でも外せ、別名の確かめにも出る。
    ''' </summary>
    <TestMethod>
    Public Sub KeepsDisplayPathOfFirstNotation()
        Dim resolve As Func(Of String, String) = Function(path) If(path.StartsWith("Z:", StringComparison.OrdinalIgnoreCase), "\\nas\share" & path.Substring(2), path)
        PinActions.Toggle(_pins, Items("\\nas\share\plain", "C:\local"), Nothing, resolve)
        Assert.IsFalse(_pins.FindPin("\\nas\share\plain").HasDisplayPath, "照合用と同じ表記なら覚えない")
        Assert.IsFalse(_pins.FindPin("C:\local").HasDisplayPath)
        Dim result As PinActionResult = PinActions.Toggle(_pins, Items("Z:\plain", "Z:\new"), Nothing, resolve)
        Assert.AreEqual(1, result.Pinned)
        Assert.AreEqual("\\nas\share\plain", _pins.FindPin("\\nas\share\plain").DisplayPath, "ピン留め済みの場所は最初の表記のまま")
        Assert.AreEqual("Z:\new", _pins.FindPin("\\nas\share\new").DisplayPath)
        Dim work As Long = _pins.AddGroup("Work")
        result = PinActions.Add(_pins, Items("Z:\dropped", "z:\NEW"), work, resolve)
        Assert.AreEqual(1, result.Pinned)
        Assert.AreEqual(1, result.Moved)
        Assert.AreEqual("Z:\dropped", _pins.FindPin("\\nas\share\dropped").DisplayPath, "ドラッグでも、そろえる前の表記")
        Assert.AreEqual("Z:\new", _pins.FindPin("\\nas\share\new").DisplayPath, "動かしても表記は最初のまま")
        result = PinActions.Add(_pins, Items("Z:\dup", "\\nas\share\dup"), Nothing, resolve)
        Assert.AreEqual(1, result.Pinned, "同じ場所は 1 つ")
        Assert.AreEqual("Z:\dup", _pins.FindPin("\\nas\share\dup").DisplayPath, "最初の項目の表記")

        _pins.SetAlias(_pins.FindPin("\\nas\share\new").Id, "新")
        CollectionAssert.AreEqual({"新"}, PinActions.AliasedPinsToRemove(_pins, Items("\\nas\share\new"), resolve).Select(Function(pin) pin.Alias).ToArray(),
                                  "照合用の表記で、別名のあるピンを探す")
        Assert.AreEqual(1, PinActions.Unpin(_pins, Items("\\NAS\share\new"), resolve).Unpinned, "照合用の表記で外せる")
        Assert.AreEqual(1, PinActions.Toggle(_pins, Items("Z:\dropped"), Nothing, resolve).Unpinned, "表示用の表記（そろえると同じ場所）でも外せる")
        Assert.IsNull(_pins.FindPin("\\nas\share\new"))
        Assert.IsNull(_pins.FindPin("\\nas\share\dropped"))
    End Sub

    ''' <summary>ドラッグ: まだのものを指定のグループに足し、別のグループにあるものはそこへ動かす。グループの指定がなければ動かさない。</summary>
    <TestMethod>
    Public Sub AddsAndMovesOnDrop()
        Dim work As Long = _pins.AddGroup("Work")
        PinActions.Toggle(_pins, Items("C:\a"), Nothing)
        Dim result As PinActionResult = PinActions.Add(_pins, Items("C:\a", "C:\new"), work)
        Assert.AreEqual(1, result.Pinned)
        Assert.AreEqual(1, result.Moved)
        CollectionAssert.AreEqual({"Work:C:\a", "Work:C:\new"}, Pinned())
        result = PinActions.Add(_pins, Items("C:\a"), Nothing)
        Assert.AreEqual(0, result.Pinned + result.Moved, "グループの指定がなければ、済みのものは動かさない")
        result = PinActions.Add(_pins, Items("C:\dup", "c:\DUP"), work)
        Assert.AreEqual(1, result.Pinned, "表記違いの同じ場所は 1 つ")
    End Sub

    ''' <summary>指定のグループがなければ（ほかのウィンドウで消したなど）「未分類」に入れる。空のパスは飛ばし、items が Nothing なら例外。</summary>
    <TestMethod>
    Public Sub FallsBackToUncategorizedAndSkipsEmpty()
        Dim gone As Long = _pins.AddGroup("Gone")
        Assert.IsTrue(_pins.DeleteGroup(gone, deletePins:=True))
        Assert.AreEqual(1, PinActions.Toggle(_pins, Items("C:\a"), gone).Pinned)
        Assert.AreEqual(1, PinActions.Add(_pins, Items("C:\b"), gone).Pinned)
        CollectionAssert.AreEqual({"未分類:C:\a", "未分類:C:\b"}, Pinned())
        Dim withEmpty As New List(Of Tuple(Of String, Boolean)) From {Tuple.Create("", True), Nothing, Tuple.Create("C:\c", True)}
        Assert.AreEqual(1, PinActions.Toggle(_pins, withEmpty, Nothing).Pinned)
        Assert.ThrowsExactly(Of ArgumentNullException)(Sub() PinActions.Toggle(_pins, Nothing, Nothing))
        Assert.ThrowsExactly(Of ArgumentNullException)(Sub() PinActions.Add(Nothing, Items("C:\d"), Nothing))
    End Sub

    ''' <summary>表記違いの 2 つがどちらも同じピンを指すときは、1 回だけ外す。</summary>
    <TestMethod>
    Public Sub UnpinsSamePinOnce()
        Dim resolve As Func(Of String, String) = Function(path) If(path.StartsWith("Z:", StringComparison.OrdinalIgnoreCase), "\\nas\share" & path.Substring(2), path)
        PinActions.Toggle(_pins, Items("\\nas\share\docs"), Nothing, resolve)
        Dim result As PinActionResult = PinActions.Toggle(_pins, Items("Z:\docs", "\\nas\share\docs"), Nothing, resolve)
        Assert.AreEqual(1, result.Unpinned)
        Assert.AreEqual(0, Pinned().Length)
    End Sub

    ''' <summary>まとめてピン留め・外すは、変更の知らせが 1 回（バックアップの世代も 1 つ。B-QA-03）。</summary>
    <TestMethod>
    Public Sub BulkPinAndUnpinRaiseChangedOnce()
        Dim changes As Integer = 0
        AddHandler _pins.Changed, Sub(sender, e) changes += 1
        Dim list As String() = Enumerable.Range(0, 12).Select(Function(index) "C:\f" & index.ToString()).ToArray()
        Assert.AreEqual(12, PinActions.Toggle(_pins, Items(list), Nothing).Pinned)
        Assert.AreEqual(1, changes)
        changes = 0
        Assert.AreEqual(12, PinActions.Unpin(_pins, Items(list)).Unpinned)
        Assert.AreEqual(1, changes)
        changes = 0
        Assert.AreEqual(0, PinActions.Unpin(_pins, Items(list)).Unpinned)
        Assert.AreEqual(0, changes, "何も変わらなければ知らせない")
        Assert.AreEqual(12, PinActions.Add(_pins, Items(list), Nothing).Pinned)
        Assert.AreEqual(1, changes)
    End Sub

End Class
