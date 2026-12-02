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

    Private Shared Function Groups(query As SearchQuery) As String()
        Return query.Groups.Select(Function(group) group.ToString()).ToArray()
    End Function

    ''' <summary>
    ''' OR（<c>|</c>）は AND（空白）より強く結び付く（02 §3.4、M1-63）: <c>a b|c</c> は「a、かつ（b または c）」。<c>|</c> の前後の空白、先頭・末尾・続けた
    ''' <c>|</c>、引用符の中の <c>|</c>。
    ''' </summary>
    <TestMethod>
    Public Sub BindsOrTighterThanAnd()
        Dim query As SearchQuery = SearchQuery.Parse("a b|c")
        CollectionAssert.AreEqual({"a", "b|c"}, Groups(query))
        Assert.AreEqual(2, query.Groups(1).Alternatives.Count)
        CollectionAssert.AreEqual({"xlsx|xlsm"}, Groups(SearchQuery.Parse("xlsx|xlsm")))
        CollectionAssert.AreEqual({"a|b", "c"}, Groups(SearchQuery.Parse("a | b c")))
        CollectionAssert.AreEqual({"a|b"}, Groups(SearchQuery.Parse("a |b")))
        CollectionAssert.AreEqual({"a|b"}, Groups(SearchQuery.Parse("a| b")))
        CollectionAssert.AreEqual({"a|b"}, Groups(SearchQuery.Parse("a||b")))
        CollectionAssert.AreEqual({"a"}, Groups(SearchQuery.Parse("|a|")))
        Assert.IsTrue(SearchQuery.Parse(" | ").IsEmpty)
        CollectionAssert.AreEqual({"""a|b"""}, Groups(SearchQuery.Parse("""a|b""")), "引用符の中の | は文字")
        CollectionAssert.AreEqual({"""a b""|c"}, Groups(SearchQuery.Parse("""a b""|c")))
        ' re: の語は | で切らない（正規表現の選択）。空白では切る
        CollectionAssert.AreEqual({"re:^(a|b)$", "md"}, SearchQuery.Parse("re:^(a|b)$ md").Terms.Select(Function(term) term.Text).ToArray())
        Assert.AreEqual("RE:x|y", SearchQuery.Parse("!RE:x|y").Terms.Single().Text)
        ' 全角の ｜ は演算子にしない
        Assert.AreEqual("a｜b", SearchQuery.Parse("a｜b").Terms.Single().Text)
    End Sub

    ''' <summary>
    ''' 語の頭の <c>!</c> は除外（M1-63）。引用した語句・OR の中の語にも付けられる。語の途中の <c>!</c> は文字。<c>!</c> だけの語は捨てる。
    ''' </summary>
    <TestMethod>
    Public Sub ParsesNegation()
        Dim query As SearchQuery = SearchQuery.Parse("readme !node_modules")
        CollectionAssert.AreEqual({"readme", "!node_modules"}, Groups(query))
        Assert.IsFalse(query.Terms(0).Negated)
        Assert.IsTrue(query.Terms(1).Negated)
        Assert.AreEqual("node_modules", query.Terms(1).Text)
        Dim phrase As QueryTerm = SearchQuery.Parse("!""a b""").Terms.Single()
        Assert.IsTrue(phrase.Negated)
        Assert.IsTrue(phrase.Quoted)
        Assert.AreEqual("a b", phrase.Text)
        CollectionAssert.AreEqual({"a|!b"}, Groups(SearchQuery.Parse("a|!b")))
        CollectionAssert.AreEqual({"!~$*"}, Groups(SearchQuery.Parse("!~$*")))
        Assert.AreEqual("a!b", SearchQuery.Parse("a!b").Terms.Single().Text)
        Assert.IsFalse(SearchQuery.Parse("a!b").Terms.Single().Negated)
        CollectionAssert.AreEqual({"x"}, Groups(SearchQuery.Parse("! x !")))
        Assert.AreEqual("""!a""", SearchQuery.Parse("""!a""").Terms.Single().ToString(), "引用符の中の ! は文字")
        Assert.IsFalse(SearchQuery.Parse("！重要").Terms.Single().Negated, "全角の ！ は演算子にしない")
    End Sub

    ''' <summary>
    ''' 語の種類（02 §3.4、M1-64）: 名前・パスを含む語・ワイルドカード（区切り文字も含むならフルパスに）・<c>ext:</c>（<c>;</c> 区切り、先頭の
    ''' <c>.</c> は外す）・<c>re:</c>。<c>re:</c>・<c>ext:</c> は大文字小文字を区別せず、ほかの判定より先。フルパスに当てるか（<c>MatchesFullPath</c>）。
    ''' </summary>
    <TestMethod>
    Public Sub ClassifiesTerms()
        Dim terms As IReadOnlyList(Of QueryTerm) = SearchQuery.Parse("見積 proj\docs 案件A/ *.md docs\*.md report_??.xlsx ext:.md;TXT;;md re:^README\. RE:a*b").Terms
        CollectionAssert.AreEqual(
            {TermKind.Name, TermKind.Path, TermKind.Path, TermKind.Wildcard, TermKind.Wildcard, TermKind.Wildcard, TermKind.Extension, TermKind.Regex, TermKind.Regex},
            terms.Select(Function(term) term.Kind).ToArray())
        Assert.IsFalse(terms(0).AgainstPath)
        Assert.IsTrue(terms(1).AgainstPath)
        Assert.IsFalse(terms(3).AgainstPath, "区切り文字のないワイルドカードは名前に")
        Assert.IsTrue(terms(4).AgainstPath, "区切り文字を含むワイルドカードはフルパスに")
        CollectionAssert.AreEqual({"md", "TXT"}, terms(6).Extensions.ToArray())
        Assert.AreEqual("^README\.", terms(7).Argument)
        Assert.AreEqual("a*b", terms(8).Argument, "re: は、* を含んでもワイルドカードにしない")
        Assert.AreEqual("見積", terms(0).Argument)

        ' 全角の区切り文字（正規化で \ になる）も区切り文字（07 §1 #48）
        Assert.AreEqual(TermKind.Path, SearchQuery.Parse("案件Ａ／").Terms.Single().Kind)
        Assert.AreEqual(TermKind.Path, SearchQuery.Parse("a＼b").Terms.Single().Kind)
        Assert.IsTrue(SearchQuery.Parse("docs／*.md").Terms.Single().AgainstPath)
        Assert.AreEqual(TermKind.Name, SearchQuery.Parse("a∕b").Terms.Single().Kind, "正規化で \ にならない文字（U+2215）は区切り文字にしない")
        ' 区切り文字とみなす文字は、どちらの正規化の設定でも \ になる（判定と正規化がずれないこと）
        For Each separator As Char In QueryTerm.SeparatorChars
            Assert.AreEqual("\", New TextNormalizer(True).Normalize(separator.ToString()), AscW(separator).ToString("X4"))
            Assert.AreEqual("\", New TextNormalizer(False).Normalize(separator.ToString()), AscW(separator).ToString("X4"))
        Next

        ' 除外・引用の語も同じ判定
        Dim excluded As QueryTerm = SearchQuery.Parse("!ext:tmp").Terms.Single()
        Assert.IsTrue(excluded.Negated)
        Assert.AreEqual(TermKind.Extension, excluded.Kind)
        Assert.AreEqual(TermKind.Wildcard, SearchQuery.Parse("!~$*").Terms.Single().Kind)
        Assert.AreEqual(TermKind.Name, SearchQuery.Parse("!node_modules").Terms.Single().Kind)
        Assert.AreEqual(TermKind.Regex, SearchQuery.Parse("""re:a b""").Terms.Single().Kind)

        ' フルパスに当てるか: パスを含む語・区切り文字を含むワイルドカード・除外の名前の語。除外のワイルドカードなどは、除外でないときと同じ
        Assert.IsTrue(SearchQuery.Parse("proj\docs").Terms.Single().MatchesFullPath)
        Assert.IsTrue(SearchQuery.Parse("docs\*.md").Terms.Single().MatchesFullPath)
        Assert.IsTrue(SearchQuery.Parse("!node_modules").Terms.Single().MatchesFullPath)
        Assert.IsFalse(SearchQuery.Parse("node_modules").Terms.Single().MatchesFullPath)
        Assert.IsFalse(SearchQuery.Parse("!~$*").Terms.Single().MatchesFullPath)
        Assert.IsFalse(SearchQuery.Parse("!ext:tmp").Terms.Single().MatchesFullPath)
        Assert.IsFalse(SearchQuery.Parse("!re:^a").Terms.Single().MatchesFullPath)
    End Sub

    ''' <summary>
    ''' 中身のない <c>ext:</c>・<c>re:</c>（打っている途中）は捨てる（M1-64、07 §1 #46）。除外の語でも OR の中でも、その語だけを除く。
    ''' </summary>
    <TestMethod>
    Public Sub DropsVacuousTerms()
        Assert.IsTrue(New QueryTerm("ext:", False).IsVacuous)
        Assert.IsTrue(New QueryTerm("ext:;.", False).IsVacuous)
        Assert.IsTrue(New QueryTerm("RE:", False).IsVacuous)
        Assert.IsFalse(New QueryTerm("a", False).IsVacuous)
        Assert.IsFalse(New QueryTerm("ext:md", False).IsVacuous)

        Assert.IsTrue(SearchQuery.Parse("ext:").IsEmpty)
        Assert.IsTrue(SearchQuery.Parse("ext:;.").IsEmpty)
        Assert.IsTrue(SearchQuery.Parse("re:").IsEmpty)
        Assert.IsTrue(SearchQuery.Parse("!ext:").IsEmpty)
        Assert.IsTrue(SearchQuery.Parse("""re:""").IsEmpty)
        CollectionAssert.AreEqual({"見積"}, Groups(SearchQuery.Parse("見積 ext:")))
        CollectionAssert.AreEqual({"a"}, Groups(SearchQuery.Parse("a|ext:")))
        CollectionAssert.AreEqual({"b"}, Groups(SearchQuery.Parse("ext:|b")))
        CollectionAssert.AreEqual({"a", "b"}, Groups(SearchQuery.Parse("a ext:|b")), "捨てた語の後ろの | は、前のまとまりにつながない")
        CollectionAssert.AreEqual({"a", "!c"}, Groups(SearchQuery.Parse("a !re: !c")))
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
