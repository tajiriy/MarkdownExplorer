Imports System.Text.RegularExpressions
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' 名前検索の正規表現（02 §3.4、04 §5。M3-32）: 正規化せず、表示用の名前に大文字小文字を区別せずに当てる。パターンに必ず含まれる文字列で絞ってから当てるが、
''' 絞り込みの有無で一致は変わらない。
''' </summary>
<TestClass>
Public Class RegexSearchTests

    Private Shared ReadOnly Names As String() = {
        "README.md", "readme.txt", "カタログ.pdf", "ｶﾀﾛｸﾞ.pdf", "カ" & ChrW(&H3099) & "タ.txt", "ガタ.txt", "ＳＰＥＣ.md", "spec.md", "spec-old.md",
        "見積report-final.xlsx", "見積report_final.xlsx", "仕様_v2.docx", "設計.xlsx", "data12345.csv", "Kelvin" & ChrW(&H212A) & ".txt", "{braces}.txt", "a{,3}b.txt", ChrW(&HD801) & ChrW(&HDC00) & "abc.txt", "fbar.txt"}

    Private Shared Function CreateIndex() As NameIndex
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
        Dim docs As Integer = index.Add(root, "docs", EntryFlags.Directory, 0US, 0, 0)
        For Each name As String In Names
            index.Add(docs, name, EntryFlags.None, 0US, 1, 1)
        Next
        Return index
    End Function

    Private Shared Function Found(index As NameIndex, query As String) As String()
        Return NameSearcher.Search(index, SearchQuery.Parse(query)).Hits.Select(Function(hit) index.GetName(hit.EntryIndex) & ":" & hit.Quality.ToString()).ToArray()
    End Function

    ''' <summary>
    ''' 必ず含まれる文字列: グループ・文字クラス・エスケープ・<c>.</c> <c>^</c> <c>$</c> で切り、量指定子の付いた文字は使わない。外側の選択・インラインオプションが
    ''' あれば何も取り出さない。小文字にして返す。
    ''' </summary>
    <TestMethod>
    Public Sub ExtractsRequiredLiteralsConservatively()
        CollectionAssert.AreEqual({"readme"}, RegexPattern.ExtractLiterals("^README\."))
        CollectionAssert.AreEqual({"spec", "md"}, RegexPattern.ExtractLiterals("^spec.*\.md$"))
        CollectionAssert.AreEqual({"xlsx"}, RegexPattern.ExtractLiterals("(仕様|設計).*\.xlsx$"))
        CollectionAssert.AreEqual({"report", "final"}, RegexPattern.ExtractLiterals("report[-_]final"))
        CollectionAssert.AreEqual(Array.Empty(Of String)(), RegexPattern.ExtractLiterals("\d{5,}"))
        CollectionAssert.AreEqual(Array.Empty(Of String)(), RegexPattern.ExtractLiterals("spec|readme"), "外側の選択")
        CollectionAssert.AreEqual({"colo", "r"}, RegexPattern.ExtractLiterals("colou?r"))
        CollectionAssert.AreEqual({"a", "c"}, RegexPattern.ExtractLiterals("ab{2}c"))
        CollectionAssert.AreEqual({"x"}, RegexPattern.ExtractLiterals("xy+?"), "最小一致の量指定子")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), RegexPattern.ExtractLiterals("(?i)abc"), "インラインオプション")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), RegexPattern.ExtractLiterals("a(?x: b )c"))
        CollectionAssert.AreEqual({"bc"}, RegexPattern.ExtractLiterals("\x41BC"), "エスケープの引数は文字にしない")
        CollectionAssert.AreEqual({"x"}, RegexPattern.ExtractLiterals("\p{L}+x"))
        CollectionAssert.AreEqual({"x"}, RegexPattern.ExtractLiterals("[a-z-[aeiou]]x"), "差し引きの文字クラス")
        CollectionAssert.AreEqual({"a", "b"}, RegexPattern.ExtractLiterals("a(?:x|y)b"), "グループの中の選択は、グループごと飛ばす")
        CollectionAssert.AreEqual({"見積", "final"}, RegexPattern.ExtractLiterals("見積.*final"))
        CollectionAssert.AreEqual({"a", ",3"}, RegexPattern.ExtractLiterals("a{,3}"), "量指定子にならない { は使わない")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), RegexPattern.ExtractLiterals("fo(?#c)*bar"), "コメントの後ろの量指定子は、前の文字に掛かる")
        CollectionAssert.AreEqual({ChrW(&HD801) & ChrW(&HDC00) & "abc"}, RegexPattern.ExtractLiterals(ChrW(&HD801) & ChrW(&HDC00) & "ABC"), "1 文字ずつ小文字にする（サロゲート対は変えない）")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), RegexPattern.ExtractLiterals(""))
    End Sub

    ''' <summary>
    ''' 選択の枝ごとの文字列（M3-53）: 外側の選択は枝ごとの最も長い文字列の組 1 つ、外側のグループ（量指定子なしか + だけ）の中の選択は、グループごとに組を作る。
    ''' どれかの枝に文字列がない・なくてもよいグループ・先読みなどのグループ・インラインオプションでは作らない。
    ''' </summary>
    <TestMethod>
    Public Sub ExtractsAlternativesFromBranches()
        Dim sets As Func(Of String, String()) = Function(pattern) RegexPattern.ExtractAlternatives(pattern).Select(Function(item) String.Join("|", item)).ToArray()
        CollectionAssert.AreEqual({"notes|data"}, sets("report_(notes|data)_\d+"))
        CollectionAssert.AreEqual({"spec|readme"}, sets("^Spec|README\.md$"), "外側の選択（小文字にする）")
        CollectionAssert.AreEqual({"仕様|設計"}, sets("(仕様|設計).*\.xlsx$"))
        CollectionAssert.AreEqual({"x|y", "foo|bar"}, sets("a(?:x|y)b(foo|bar)+c"), "(?: と + のグループも")
        CollectionAssert.AreEqual({"draft_v|final"}, sets("(draft_v\d|final)"), "枝の中の最も長い文字列")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), sets("report_(notes|data)?_x"), "なくてもよいグループ")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), sets("report_(notes|data)*"))
        CollectionAssert.AreEqual(Array.Empty(Of String)(), sets("a(x|\d)b"), "文字列のない枝")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), sets("a(?=x|y)b"), "先読み")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), sets("a(?<n>x|y)b"), "名前付き")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), sets("(?i)(x|y)"), "インラインオプション")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), sets("spec|\d+"), "外側の選択で、文字列のない枝")
        CollectionAssert.AreEqual({"x|y"}, sets("[(]x|y[)]"), "文字クラスの中の括弧はグループではない（外側の選択）")
        CollectionAssert.AreEqual({"a|b"}, sets("\(a|b\)"), "エスケープした括弧はグループではない（外側の選択）")
        CollectionAssert.AreEqual({"a|b"}, sets("x(a|b)+?y"), "+? も 1 回は要る")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), sets("x(a|b){2}y"), "量指定子の付いたグループは使わない（保守的に）")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), sets("x(a|b){0,}y"))
        CollectionAssert.AreEqual(Array.Empty(Of String)(), sets("x(a|b)??y"))
        CollectionAssert.AreEqual({"a|b"}, sets("x(a|b){,3}"), "量指定子にならない { は文字")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), sets("x(a|)y"), "空の枝")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), sets("((a|b)|c)"), "入れ子（中のグループは文字列にしない）")
        CollectionAssert.AreEqual({"a|b"}, sets("(a|b)\1"), "後方参照")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), sets("(x)?(?(1)a|b)"), "条件")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), sets("a\|b"), "エスケープした | は選択ではない")
        CollectionAssert.AreEqual({"foo|bar"}, sets("(x|y)?(foo|bar)"), "なくてもよいグループだけ使わない")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), sets("abc"))
        CollectionAssert.AreEqual(Array.Empty(Of String)(), sets(""))
    End Sub

    ''' <summary>
    ''' 絞り込みの有無で一致は変わらない（06 の M3-32 の完了条件）: 索引の項目の表示用の名前に、同じ正規表現をそのまま当てた結果と、検索の結果が同じ。
    ''' カタカナ・全角、分解形の濁点（カ + U+3099）、半角の濁点（ｶﾞ）、大文字小文字（ケルビン記号を含む）を含む名前とパターンでも。
    ''' </summary>
    <TestMethod>
    Public Sub PrefilterKeepsSameMatches()
        Dim index As NameIndex = CreateIndex()
        Dim all As String() = {"D:\", "docs"}.Concat(Names).ToArray()
        Dim patterns As String() = {
            "^readme\.", "README", "ｶﾞ", "カ" & ChrW(&H3099), "ガ", "ガタ", "ＳＰＥＣ", "ｓｐｅｃ", "spec", "^spec.*\.md$", "report[-_]final", "(仕様|設計)",
            "^[a-z]+\.md$", "\d{5,}", "見積.*final", "kelvin", "KELVIN" & ChrW(&H212A), "タ\.txt$", "\{braces\}", "a\{,3\}b", "a{,3}b", "^D", "doc", ChrW(&HD801) & ChrW(&HDC00), ChrW(&HD801) & ChrW(&HDC28) & "abc", "fo(?#c)*bar",
            "readme|spec", "(readme|spec)\.", "(?:README|SPEC)", "(final|data)+", "(ｓｐｅｃ|kelvin)", "^(ガ|ｶﾞ)", "(仕様|設計)\.xlsx|readme",
            "(spec|readme)+?", "(spec|readme){2}", "(readme|x){,3}", "(final|)", "((readme|spec)|doc)", "(e)(a|o)\1", "(r)?(?(1)eadme|spec)",
            "a\|b", "(x|y)?(readme|spec)"}
        For Each pattern As String In patterns
            Dim regex As New Regex(pattern, RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant)
            Dim expected As String() = all.Where(Function(name) regex.IsMatch(name)).OrderBy(Function(name) name, StringComparer.Ordinal).ToArray()
            Dim actual As String() = NameSearcher.Search(index, SearchQuery.Parse("""re:" & pattern & """")).Hits.
                Select(Function(hit) RootAwareName(index, hit.EntryIndex)).OrderBy(Function(name) name, StringComparer.Ordinal).ToArray()
            CollectionAssert.AreEqual(expected, actual, pattern)
        Next
    End Sub

    ''' <summary>ルートのフォルダは、ルートのパスの最後の部分を名前にする（ドライブの直下はパス全体）。</summary>
    Private Shared Function RootAwareName(index As NameIndex, entry As Integer) As String
        Return index.GetName(entry)
    End Function

    ''' <summary>
    ''' 一致の質は部分一致と同じ（02 §3.7）。除外（<c>!re:</c>）は否定する。ほかの語と AND・OR で組める。正しくないパターンは <see cref="SearchPatternException"/>。
    ''' </summary>
    <TestMethod>
    Public Sub MatchesDisplayNamesWithoutNormalization()
        Dim index As NameIndex = CreateIndex()
        CollectionAssert.AreEqual({"README.md:Substring", "readme.txt:Substring"}, Found(index, "re:^readme\."))
        CollectionAssert.AreEqual({"README.md:WordStart"}, Found(index, "re:^readme\. md"), "AND（md は名前の語。質は満たした語のうち最も良いもの）")
        Assert.IsFalse(Found(index, "!re:\.md$ ext:md").Any(), "除外")
        CollectionAssert.AreEqual({"ｶﾀﾛｸﾞ.pdf:Substring"}, Found(index, "re:ｶﾀ"), "正規化しない（半角カナは半角カナに当たる）")
        CollectionAssert.AreEqual({"カタログ.pdf:Substring"}, Found(index, "re:^カタ"), "正規化しない（全角カナは全角カナに当たる）")
        Try
            NameSearcher.Search(index, SearchQuery.Parse("re:[unclosed"))
            Assert.Fail("正しくないパターン")
        Catch ex As SearchPatternException
            Assert.AreEqual("[unclosed", ex.Pattern)
        End Try
    End Sub

    ''' <summary>照合が時間の上限（1 秒）を超えたら、検索をやめる（誤った入力で固まらない）。</summary>
    <TestMethod>
    Public Sub StopsOnTimeout()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
        index.Add(root, New String("a"c, 40) & "!", EntryFlags.None, 0US, 1, 1)
        Assert.ThrowsExactly(Of RegexMatchTimeoutException)(Function() NameSearcher.Search(index, SearchQuery.Parse("re:^(a+)+$")))
        ' 塊が複数あり、複数のスレッドが同時に時間の上限を超えても、包まずに 1 つとして投げる（画面は時間の上限の知らせを出す）
        Dim many As New NameIndex(New TextNormalizer(True))
        Dim manyRoot As Integer = many.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
        For i As Integer = 0 To ChunkedArray(Of Integer).ChunkSize * 2
            many.Add(manyRoot, New String("a"c, 40) & "!" & i.ToString(Globalization.CultureInfo.InvariantCulture), EntryFlags.None, 0US, 1, 1)
        Next
        Assert.ThrowsExactly(Of RegexMatchTimeoutException)(Function() NameSearcher.Search(many, SearchQuery.Parse("re:^(a+)+$")))
    End Sub

    ''' <summary>正規表現が名前に一致した所を強調する（空の一致は強調しない。除外の正規表現・正しくないパターンは強調しない）。</summary>
    <TestMethod>
    Public Sub HighlightsRegexMatches()
        Dim normalizer As New TextNormalizer(True)
        Dim ranges As Func(Of String, String, String()) =
            Function(query, name) New MatchHighlighter(SearchQuery.Parse(query), normalizer).Highlight(name, True).
                Select(Function(range) range.Start.ToString(Globalization.CultureInfo.InvariantCulture) & ":" & range.Length.ToString(Globalization.CultureInfo.InvariantCulture)).ToArray()
        CollectionAssert.AreEqual({"0:7"}, ranges("re:^readme\.", "README.md"))
        CollectionAssert.AreEqual({"2:6", "9:5"}, ranges("re:report|final", "見積report-final.xlsx"))
        CollectionAssert.AreEqual(Array.Empty(Of String)(), ranges("re:x*", "README.md"), "空の一致")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), ranges("!re:read", "README.md"), "除外")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), ranges("re:[bad", "README.md"), "正しくないパターン")
        CollectionAssert.AreEqual({"0:4", "5:2"}, New MatchHighlighter(SearchQuery.Parse("re:^spec spcmd"), normalizer).HighlightFuzzy("spec.md", True).
            Select(Function(range) range.Start.ToString(Globalization.CultureInfo.InvariantCulture) & ":" & range.Length.ToString(Globalization.CultureInfo.InvariantCulture)).ToArray(),
            "あいまい一致の行でも、正規表現の一致箇所を強調する")
    End Sub

End Class
