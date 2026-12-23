Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>「選んだ行 → 対象のパス」の決め方（M4-353a。RF-07）。操作の種類ごとの違い（見出し・未接続・ドライブの一覧・何も選んでいないとき）を、今の動きのまま確かめる。</summary>
<TestClass>
Public Class SelectionTargetsTests

    Private Shared Function Entry(path As String, Optional isDirectory As Boolean = False) As SelectionRow
        Return SelectionRow.ForEntry(path, isDirectory)
    End Function

    Private Shared Function Result(path As String, status As SearchRowStatus, Optional isFolder As Boolean = False) As SelectionRow
        Return SelectionRow.ForResult(SearchResultRow.ForPath(path, isFolder, status))
    End Function

    Private Shared Function Header() As SelectionRow
        Return SelectionRow.ForResult(SearchResultRow.Header("名前"))
    End Function

    ''' <summary>操作の対象: ドライブの一覧は空、見出しと Normal でない結果の行は外し、範囲の外（Nothing）は飛ばし、入れ子は外側だけ。</summary>
    <TestMethod>
    Public Sub OperationPathsDropsHeadersAndUnavailableRows()
        Dim rows As SelectionRow() = {
            Header(), Entry("C:\a\b.md"), Nothing,
            Result("C:\a\c.md", SearchRowStatus.Normal), Result("D:\x\d.md", SearchRowStatus.RootUnavailable),
            Result("D:\x\e.md", SearchRowStatus.Unavailable), Result("D:\x\f.md", SearchRowStatus.Missing)}
        CollectionAssert.AreEqual({"C:\a\b.md", "C:\a\c.md"}, SelectionTargets.OperationPaths(False, rows))
        Assert.AreEqual(0, SelectionTargets.OperationPaths(True, rows).Count, "ドライブの一覧の行は対象にしない")
        Assert.AreEqual(0, SelectionTargets.OperationPaths(False, New SelectionRow() {}).Count, "何も選んでいなければ空（表示中のフォルダには戻らない）")
    End Sub

    <TestMethod>
    Public Sub OperationPathsKeepsOnlyOuterFolder()
        Dim rows As SelectionRow() = {Result("C:\a\b", SearchRowStatus.Normal, True), Result("C:\a\b\c.md", SearchRowStatus.Normal)}
        CollectionAssert.AreEqual({"C:\a\b"}, SelectionTargets.OperationPaths(False, rows))
    End Sub

    ''' <summary>ピン留めなどの対象: 見出しだけを外す（状態は見ない）。何も選んでいなければ表示中のフォルダ（Nothing なら空）。ドライブの一覧は選んだ行のドライブ。</summary>
    <TestMethod>
    Public Sub PinItemsKeepsUnavailableRowsAndFallsBackToFolder()
        Dim rows As SelectionRow() = {Header(), Entry("C:\a\b.md"), Result("D:\x\d", SearchRowStatus.RootUnavailable, True), Nothing}
        Dim items As List(Of Tuple(Of String, Boolean)) = SelectionTargets.PinItems(False, Nothing, rows, "C:\a")
        Assert.AreEqual(2, items.Count)
        Assert.AreEqual(Tuple.Create("C:\a\b.md", False), items(0))
        Assert.AreEqual(Tuple.Create("D:\x\d", True), items(1))

        Dim fallback As List(Of Tuple(Of String, Boolean)) = SelectionTargets.PinItems(False, Nothing, {Header()}, "C:\a")
        Assert.AreEqual(1, fallback.Count, "見出しだけなら、何も選んでいないのと同じ")
        Assert.AreEqual(Tuple.Create("C:\a", True), fallback(0))
        Assert.AreEqual(0, SelectionTargets.PinItems(False, Nothing, New SelectionRow() {}, Nothing).Count)
        Assert.AreEqual(0, SelectionTargets.PinItems(False, Nothing, New SelectionRow() {}, "").Count)

        Dim drives As List(Of Tuple(Of String, Boolean)) = SelectionTargets.PinItems(True, {"C:\", "\\nas\share"}, rows, "C:\a")
        Assert.AreEqual(2, drives.Count)
        Assert.AreEqual(Tuple.Create("\\nas\share", True), drives(1))
        Assert.AreEqual(0, SelectionTargets.PinItems(True, New String() {}, rows, "C:\a").Count, "ドライブの一覧で選んでいなければ空（表示中の場所に戻らない）")
    End Sub

    ''' <summary>1 行のパス: 範囲の外・見出しは Nothing、Normal でない行も返す。</summary>
    <TestMethod>
    Public Sub ItemPathReturnsPathExceptForHeaders()
        Assert.IsNull(SelectionTargets.ItemPath(Nothing))
        Assert.IsNull(SelectionTargets.ItemPath(Header()))
        Assert.AreEqual("D:\x\d.md", SelectionTargets.ItemPath(Result("D:\x\d.md", SearchRowStatus.Missing)))
        Assert.AreEqual("C:\a\b.md", SelectionTargets.ItemPath(Entry("C:\a\b.md")))
    End Sub

    ''' <summary>名前の変更の候補: 見出し・Normal でない行・検索結果の zip の中・ドライブの直下は外す。</summary>
    <TestMethod>
    Public Sub RenameCandidateExcludesUnrenamableRows()
        Dim isFolder As Boolean = True
        Assert.IsNull(SelectionTargets.RenameCandidate(Nothing, False, isFolder))
        Assert.IsFalse(isFolder)
        Assert.IsNull(SelectionTargets.RenameCandidate(Header(), False, isFolder))
        Assert.IsNull(SelectionTargets.RenameCandidate(Result("D:\x\d.md", SearchRowStatus.Unavailable), False, isFolder))
        Assert.IsNull(SelectionTargets.RenameCandidate(Result("C:\a\z.zip\b.md", SearchRowStatus.Normal), True, isFolder))
        Assert.IsFalse(isFolder, "外した結果の行では、フォルダかを返さない")
        Assert.AreEqual("C:\a\b", SelectionTargets.RenameCandidate(Result("C:\a\b", SearchRowStatus.Normal, True), False, isFolder))
        Assert.IsTrue(isFolder)
        Assert.AreEqual("C:\a\b.md", SelectionTargets.RenameCandidate(Entry("C:\a\b.md"), False, isFolder))
        Assert.IsFalse(isFolder)
        ' ドライブの直下は変えられない（フォルダかは返す）
        Assert.IsNull(SelectionTargets.RenameCandidate(Entry("C:\", True), False, isFolder))
        Assert.IsTrue(isFolder)
        ' 一覧の行は、isZipResult が True でも外さない（zip の中の一覧の行は別の守りで扱う）
        Assert.AreEqual("C:\a\b.md", SelectionTargets.RenameCandidate(Entry("C:\a\b.md"), True, isFolder))
    End Sub

End Class
