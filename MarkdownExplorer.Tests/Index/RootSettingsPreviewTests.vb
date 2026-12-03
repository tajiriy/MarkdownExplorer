Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>索引の設定を変えたときの見積もり（適用の確かめ。02 §2.3、M1-100a）。</summary>
<TestClass>
Public Class RootSettingsPreviewTests

    Private Shared Function Settings(ParamArray roots As IndexRoot()) As IndexingSettings
        Dim result As New IndexingSettings()
        result.Roots.AddRange(roots)
        Return result
    End Function

    Private Shared Function Root(path As String, Optional enabled As Boolean = True) As IndexRoot
        Dim created As IndexRoot = IndexRoot.Create(path, RootKind.Folder)
        created.Enabled = enabled
        Return created
    End Function

    ''' <summary>足した・外した・設定を変えたルートを分ける（パスは大文字小文字を区別しない。無効にしたものは外した扱い）。</summary>
    <TestMethod>
    Public Sub TellsAddedRemovedAndChangedRoots()
        Dim before As IndexingSettings = Settings(Root("D:\work"), Root("E:\old"), Root("F:\same"))
        Dim depth As IndexRoot = Root("d:\WORK")
        depth.MaxDepth = 2
        Dim after As IndexingSettings = Settings(depth, Root("E:\old", enabled:=False), Root("F:\same"), Root("G:\new"))
        Dim preview As RootSettingsPreview = RootSettingsPreview.Compare(before, after, Function(text) text)
        CollectionAssert.AreEqual({"G:\new"}, preview.Added.ToArray())
        CollectionAssert.AreEqual({"E:\old"}, preview.Removed.ToArray())
        Assert.AreEqual(1, preview.Changed.Count, "最大階層を変えた")
        Assert.IsTrue(String.Equals("D:\work", preview.Changed(0), StringComparison.OrdinalIgnoreCase), preview.Changed(0))
        Assert.IsFalse(preview.IsEmpty)
        Assert.IsTrue(RootSettingsPreview.Compare(before, Settings(Root("D:\work"), Root("E:\old"), Root("F:\same")), Function(text) text).IsEmpty)
    End Sub

    ''' <summary>サブルートを足すと、外側も設定が変わる（外側のスキャンはサブルートの手前で止まるため）。ルールを変えると、すべてのルートが変わる。</summary>
    <TestMethod>
    Public Sub CountsOuterOfSubrootAndRuleChanges()
        Dim before As IndexingSettings = Settings(Root("D:\work"), Root("E:\data"))
        Dim after As IndexingSettings = Settings(Root("D:\work"), Root("E:\data"), Root("D:\work\docs"))
        Dim preview As RootSettingsPreview = RootSettingsPreview.Compare(before, after, Function(text) text)
        CollectionAssert.AreEqual({"D:\work\docs"}, preview.Added.ToArray())
        CollectionAssert.AreEqual({"D:\work"}, preview.Changed.ToArray())
        Dim ruled As IndexingSettings = Settings(Root("D:\work"), Root("E:\data"))
        ruled.Rules.Add(New ExclusionRule(ExclusionKind.Exclude, "*.bak"))
        CollectionAssert.AreEquivalent({"D:\work", "E:\data"}, RootSettingsPreview.Compare(before, ruled, Function(text) text).Changed.ToArray())
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() RootSettingsPreview.Compare(Nothing, after))
    End Sub

End Class
