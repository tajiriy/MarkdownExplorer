Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>「Markdown の拡張子か」の 2 通りの決まり（M4-349。RF-02）。設定で足した拡張子が効く所・効かない所の今の違いを固定する。</summary>
<TestClass>
Public Class MarkdownExtensionRulesTests

    Private Shared ReadOnly Standard As String() = {".md", ".markdown"}

    <TestMethod>
    Public Sub EndsWithAnyMatchesTheTailIgnoringCase()
        Assert.IsTrue(MarkdownExtensionRules.EndsWithAny("a.MD", Standard))
        Assert.IsTrue(MarkdownExtensionRules.EndsWithAny("C:\x.y\a.markdown", Standard))
        Assert.IsTrue(MarkdownExtensionRules.EndsWithAny("C:\x\.md", Standard))
        Assert.IsFalse(MarkdownExtensionRules.EndsWithAny("a.md.txt", Standard))
        Assert.IsFalse(MarkdownExtensionRules.EndsWithAny("amd", Standard))
        Assert.IsFalse(MarkdownExtensionRules.EndsWithAny("a.md", Nothing))
        Assert.IsFalse(MarkdownExtensionRules.EndsWithAny(Nothing, Standard))
        Assert.IsFalse(MarkdownExtensionRules.EndsWithAny("a.md", {"", Nothing}), "空の拡張子は無視する")
    End Sub

    <TestMethod>
    Public Sub HasLastExtensionComparesTheLastExtensionOnly()
        Assert.IsTrue(MarkdownExtensionRules.HasLastExtension("a.MD", Standard))
        Assert.IsTrue(MarkdownExtensionRules.HasLastExtension("C:\x.y\a.markdown", Standard))
        Assert.IsTrue(MarkdownExtensionRules.HasLastExtension("C:\x\.md", Standard))
        Assert.IsFalse(MarkdownExtensionRules.HasLastExtension("a.md.txt", Standard))
        Assert.IsFalse(MarkdownExtensionRules.HasLastExtension("C:\x.md\a", Standard), "フォルダの名前の「.」は見ない")
        Assert.IsFalse(MarkdownExtensionRules.HasLastExtension("a.md.", Standard), "名前が「.」で終わる")
        Assert.IsFalse(MarkdownExtensionRules.HasLastExtension("", Standard))
        Assert.IsFalse(MarkdownExtensionRules.HasLastExtension("a.md", Nothing))
    End Sub

    ''' <summary>設定のファイルに手で「.」を 2 つ含む拡張子を書いたときの違い（末尾の一致は当たり、最後の拡張子の比べは当たらない）。今の動きをそのまま保つ。</summary>
    <TestMethod>
    Public Sub MultiDotExtensionDiffersBetweenTheTwoRules()
        Dim custom As String() = {".md.txt"}
        Assert.IsTrue(MarkdownExtensionRules.EndsWithAny("a.md.txt", custom))
        Assert.IsFalse(MarkdownExtensionRules.HasLastExtension("a.md.txt", custom))
    End Sub

End Class
