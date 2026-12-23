Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>設定ファイルに名前で書かれた列挙の値の読み方（M4-350a2）。</summary>
<TestClass>
Public Class EnumNamesTests

    ''' <summary>名前の前後の空白と大文字小文字は無視して、列挙の値に直す。</summary>
    <TestMethod>
    Public Sub ParsesNameIgnoringCaseAndSpaces()
        Assert.AreEqual(SearchMode.Folders, EnumNames.ParseName("folders", SearchMode.All))
        Assert.AreEqual(SearchMode.Folders, EnumNames.ParseName("  FOLDERS ", SearchMode.All))
    End Sub

    ''' <summary>空・空白・Nothing・知らない名前・数字は、既定値になる。</summary>
    <TestMethod>
    Public Sub FallsBackWhenNotAName()
        Assert.AreEqual(SearchMode.All, EnumNames.ParseName(Nothing, SearchMode.All))
        Assert.AreEqual(SearchMode.All, EnumNames.ParseName("", SearchMode.All))
        Assert.AreEqual(SearchMode.All, EnumNames.ParseName("   ", SearchMode.All))
        Assert.AreEqual(SearchMode.All, EnumNames.ParseName("NoSuchMode", SearchMode.All))
        Assert.AreEqual(SearchMode.All, EnumNames.ParseName("1", SearchMode.All))
        ' [Enum].Parse なら受け付ける形（数字・負の数・定義のない数・カンマでの組み合わせ）も、名前ではないので既定値になる
        ' （既定値を 0 でない値にして、数字として読んだ値と見分ける）
        For Each text As String In {"0", "-1", "999", "0,1", "Files, Folders", "Files,Folders"}
            Assert.AreEqual(SearchMode.Folders, EnumNames.ParseName(text, SearchMode.Folders), text)
        Next
    End Sub

    ''' <summary>TryParseName は、読めたかどうかを返す。読めないときの結果は既定値。</summary>
    <TestMethod>
    Public Sub TryParseReportsSuccess()
        Dim mode As SearchMode
        Assert.IsTrue(EnumNames.TryParseName("Files", mode))
        Assert.AreEqual(SearchMode.Files, mode)
        Assert.IsFalse(EnumNames.TryParseName("???", mode))
        Assert.AreEqual(CType(0, SearchMode), mode)
        Assert.IsFalse(EnumNames.TryParseName(Nothing, mode))
    End Sub

End Class
