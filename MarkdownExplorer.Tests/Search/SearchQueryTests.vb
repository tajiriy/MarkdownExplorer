Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class SearchQueryTests

    Private Shared Function Texts(query As SearchQuery) As String()
        Return query.Terms.Select(Function(term) term.ToString()).ToArray()
    End Function

    ''' <summary>空白（全角の空白・タブを含む）で区切った語の AND（02 §3.4、M1-62）。空のクエリ。</summary>
    <TestMethod>
    Public Sub SplitsTermsOnWhitespace()
        CollectionAssert.AreEqual({"見積", "2026"}, Texts(SearchQuery.Parse("見積 2026")))
        CollectionAssert.AreEqual({"a", "b", "c"}, Texts(SearchQuery.Parse("  a　b" & vbTab & "c  ")))
        Assert.IsTrue(SearchQuery.Parse("").IsEmpty)
        Assert.IsTrue(SearchQuery.Parse("   　 ").IsEmpty)
        Assert.IsTrue(SearchQuery.Parse(Nothing).IsEmpty)
    End Sub

    ''' <summary>
    ''' 引用符の中の空白（全角も）は語の一部。閉じる引用符がなければ最後まで。空の引用は捨てる。隣り合った断片（引用の前後の文字・続けた引用）は
    ''' つないで 1 つの語にする（07 §1 #44）。
    ''' </summary>
    <TestMethod>
    Public Sub KeepsQuotedPhrases()
        Dim query As SearchQuery = SearchQuery.Parse("""meeting notes"" 2026")
        CollectionAssert.AreEqual({"""meeting notes""", "2026"}, Texts(query))
        Assert.AreEqual("meeting notes", query.Terms(0).Text)
        Assert.IsTrue(query.Terms(0).Quoted)
        Assert.IsFalse(query.Terms(1).Quoted)
        CollectionAssert.AreEqual({"a", """b c"""}, Texts(SearchQuery.Parse("a ""b c")))
        CollectionAssert.AreEqual({"a"}, Texts(SearchQuery.Parse("a """"")))
        Assert.IsTrue(SearchQuery.Parse("""").IsEmpty)
        Assert.AreEqual("a　b", SearchQuery.Parse("""a　b""").Terms.Single().Text)
        Assert.AreEqual("abc de", SearchQuery.Parse("ab""c d""e").Terms.Single().Text)
        Assert.AreEqual("ab", SearchQuery.Parse("""a""""b""").Terms.Single().Text)
        Assert.AreEqual("ab", SearchQuery.Parse("""a""b").Terms.Single().Text)
    End Sub

End Class
