Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>クエリの先頭の ./（範囲を「このフォルダ直下」にする印。02 §3.4、M4-05）。</summary>
<TestClass>
Public Class ScopePrefixTests

    Private Shared Function Strip(text As String) As String
        Dim rest As String = Nothing
        Return If(ScopePrefix.TryStrip(text, rest), "印: " & rest, "なし: " & rest)
    End Function

    ''' <summary>./ と .\、全角の組み合わせ。前の空白（全角も）と印の後の空白は無視する。</summary>
    <TestMethod>
    Public Sub StripsLeadingPrefix()
        Assert.AreEqual("印: spec", Strip("./spec"))
        Assert.AreEqual("印: spec md", Strip(".\spec md"))
        Assert.AreEqual("印: 仕様", Strip("．／仕様"))
        Assert.AreEqual("印: 仕様", Strip("．＼仕様"))
        Assert.AreEqual("印: spec", Strip(".／spec"))
        Assert.AreEqual("印: spec", Strip("  ./ spec"))
        Assert.AreEqual("印: spec", Strip("　./　spec"))
        Assert.AreEqual("印: *.md", Strip("./*.md"))
        Assert.AreEqual("印: re:^a", Strip("./re:^a"))
        Assert.AreEqual("印: ", Strip("./"), "語がない（語が残らないときと同じに扱うのは呼び出し側）")
        Assert.AreEqual("印: /x", Strip(".//x"))
        Assert.AreEqual("印: ", Strip("./   "), "印の後が空白だけ")
        Assert.AreEqual("印: a", Strip(ChrW(9) & "./" & ChrW(9) & "a"), "タブも空白として扱う")
        Assert.IsTrue(ScopePrefix.HasPrefix(" .\a"))
    End Sub

    ''' <summary>先頭でないもの・引用符の中・! の後・.. は印ではない（文字はそのまま）。</summary>
    <TestMethod>
    Public Sub IgnoresOtherForms()
        Assert.AreEqual("なし: spec ./x", Strip("spec ./x"))
        Assert.AreEqual("なし: ""./x""", Strip("""./x"""))
        Assert.AreEqual("なし: !./x", Strip("!./x"))
        Assert.AreEqual("なし: ../x", Strip("../x"))
        Assert.AreEqual("なし: .md", Strip(".md"))
        Assert.AreEqual("なし: .", Strip("."))
        Assert.AreEqual("なし: ・spec", Strip("・spec"), "日本語入力の「・」は記号として扱わない")
        Assert.AreEqual("なし: ", Strip(""))
        Assert.AreEqual("なし: ", Strip(Nothing))
        Assert.IsFalse(ScopePrefix.HasPrefix("a"))
    End Sub

    ''' <summary>正規表現のボタンが ON なら、/ の形だけを印にし、.\ で始まる入力は正規表現のまま残す（M4-23）。</summary>
    <TestMethod>
    Public Sub KeepsBackslashFormForRegex()
        Dim rest As String = Nothing
        Assert.IsTrue(ScopePrefix.TryStrip("./spec", rest, slashOnly:=True))
        Assert.AreEqual("spec", rest)
        Assert.IsTrue(ScopePrefix.TryStrip("．／spec", rest, slashOnly:=True))
        Assert.AreEqual("spec", rest)
        Assert.IsFalse(ScopePrefix.TryStrip(".\d+", rest, slashOnly:=True))
        Assert.AreEqual(".\d+", rest)
        Assert.IsFalse(ScopePrefix.HasPrefix("．＼w", slashOnly:=True))
        Assert.IsTrue(ScopePrefix.HasPrefix(".\d+"), "ボタンが OFF なら \ の形も印")
    End Sub

End Class
