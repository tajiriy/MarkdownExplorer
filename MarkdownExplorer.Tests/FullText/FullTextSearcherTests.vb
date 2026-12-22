Imports MarkdownExplorer.Core.FullText
Imports MarkdownExplorer.Core.Search
Imports Microsoft.Data.Sqlite
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class FullTextSearcherTests

    Private _folder As String
    Private _database As FullTextDatabase

    <TestInitialize>
    Public Sub CreateDatabase()
        _folder = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(_folder)
        _database = New FullTextDatabase(IO.Path.Combine(_folder, "fulltext.db"))
        _database.OpenOrRecreate()
        Dim documents As New List(Of FullTextContent) From {
            Content("D:\docs\spec.md", "spec.md 検索の仕様書", "名前検索と本文検索の仕様書です。Markdown のプレビューも書く。"),
            Content("D:\docs\minutes.md", "minutes.md 議事録", "会議の議事録。仕様書のレビューをした。meeting notes を残す。"),
            Content("D:\docs\notes.md", "notes.md メモ", "meeting と notes は別の行に書く。" & vbLf & "notes meeting"),
            Content("D:\archive\old.md", "old.md 古い仕様書", "古い仕様書の本文。"),
            Content("D:\docs\body.md", "body.md 本文だけ", "本文の中ほどに仕様書という語がある。")}
        Using connection As SqliteConnection = _database.OpenConnection()
            FullTextIngester.Write(connection, documents, Nothing, 0)
        End Using
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If IO.Directory.Exists(_folder) Then IO.Directory.Delete(_folder, True)
    End Sub

    Private Shared Function Content(path As String, title As String, body As String) As FullTextContent
        Return New FullTextContent(path, body.Length, 0, "UTF-8", title, body)
    End Function

    Private Function Search(text As String) As List(Of FullTextHit)
        Using connection As SqliteConnection = _database.OpenConnection()
            Return FullTextSearcher.Search(connection, FullTextQuery.Parse(text, False))
        End Using
    End Function

    Private Function Paths(text As String) As String()
        Return Search(text).Select(Function(hit) hit.Path).OrderBy(Function(path) path, StringComparer.Ordinal).ToArray()
    End Function

    ''' <summary>3 文字以上の語（M3-04）: MATCH で探す。AND・OR・"語句"。英字の大文字小文字と全角半角は区別しない（NFKC）。</summary>
    <TestMethod>
    Public Sub FindsTermsWithMatch()
        CollectionAssert.AreEqual({"D:\archive\old.md", "D:\docs\body.md", "D:\docs\minutes.md", "D:\docs\spec.md"}, Paths("仕様書"))
        CollectionAssert.AreEqual({"D:\docs\minutes.md", "D:\docs\spec.md"}, Paths("仕様書 レビュー|プレビュー"), "OR は AND より強く結び付く")
        CollectionAssert.AreEqual({"D:\docs\minutes.md"}, Paths("""meeting notes"""), "語句は続けて現れるものだけ")
        CollectionAssert.AreEqual({"D:\docs\minutes.md", "D:\docs\notes.md"}, Paths("meeting notes"), "語句でなければ、どちらも含むもの")
        CollectionAssert.AreEqual({"D:\docs\spec.md"}, Paths("ＭＡＲＫＤＯＷＮ"), "全角の英字も、大文字小文字も区別しない")
    End Sub

    ''' <summary>除外（M3-04）: 本文に当てる。区切り文字を含む除外の語はパスに当てる。除外の語だけ・語が空は、検索しない。</summary>
    <TestMethod>
    Public Sub ExcludesTermsAndPaths()
        CollectionAssert.AreEqual({"D:\archive\old.md", "D:\docs\body.md", "D:\docs\spec.md"}, Paths("仕様書 !議事録"))
        CollectionAssert.AreEqual({"D:\docs\body.md", "D:\docs\minutes.md", "D:\docs\spec.md"}, Paths("仕様書 !\archive\"), "パスに当てる（区切り文字を含む）")
        CollectionAssert.AreEqual({"D:\docs\body.md", "D:\docs\minutes.md", "D:\docs\spec.md"}, Paths("仕様書 !ARCHIVE/"), "/ と大文字小文字は同じに扱う")
        Assert.IsTrue(FullTextQuery.Parse("!仕様書", False).IsVacuous, "除外の語だけ")
        Assert.IsTrue(FullTextQuery.Parse("", False).IsVacuous)
        Assert.AreEqual(0, Search("!仕様書").Count)
        Dim query As FullTextQuery = FullTextQuery.Parse("仕様書|!議事録", False)
        CollectionAssert.AreEqual({"議事録"}, query.DroppedTerms.ToArray(), "OR の中の除外は扱わない")
    End Sub

    ''' <summary>
    ''' パスの除外は、名前検索と同じ正規化（NFKC）で当てる（全角のフォルダ名でも、半角で打った除外で除ける。B-FT-06）。語の NFKC できない文字（対になっていない
    ''' サロゲート）は例外にしない（B-FT-08）。本文検索では <c>re:</c>・<c>ext:</c> も文字で、<c>|</c> で切る（B-FT-09）。
    ''' </summary>
    <TestMethod>
    Public Sub ExcludesPathsByNormalizedFormAndKeepsOddTerms()
        Using connection As SqliteConnection = _database.OpenConnection()
            FullTextIngester.Write(connection, {Content("D:\ｄｏｃｓ２\full.md", "full.md", "仕様書の全角のフォルダ")}, Nothing, 0)
        End Using
        CollectionAssert.Contains(Paths("仕様書"), "D:\ｄｏｃｓ２\full.md")
        CollectionAssert.DoesNotContain(Paths("仕様書 !docs2\"), "D:\ｄｏｃｓ２\full.md", "全角のフォルダ名も、半角で打った除外で除ける")
        CollectionAssert.Contains(Paths("仕様書 !docs3\"), "D:\ｄｏｃｓ２\full.md")

        Dim odd As FullTextQuery = FullTextQuery.Parse("abc" & ChrW(&HD800) & "def 仕様書", False)
        Assert.AreEqual(2, odd.Groups.Count, "対になっていないサロゲートがあっても、例外にならない")
        Assert.AreEqual("abc" & ChrW(&HD800) & "def", TextNormalizer.NormalizeNfkc("abc" & ChrW(&HD800) & "def"))
        Assert.AreEqual("ABC", TextNormalizer.NormalizeNfkc("ＡＢＣ"))

        Dim plain As FullTextQuery = FullTextQuery.Parse("re:abc|ext: ext:md", False)
        CollectionAssert.AreEqual({"re:abc", "ext:", "ext:md"}, plain.Groups.SelectMany(Function(group) group).ToArray(), "re:・ext: は文字。| で切る")
    End Sub

    ''' <summary>1〜2 文字の語を含むまとまり・1〜2 文字の除外は MATCH に入れない（LIKE にする）。強調する語は、除外でない語。</summary>
    <TestMethod>
    Public Sub SeparatesShortTerms()
        Dim query As FullTextQuery = FullTextQuery.Parse("仕様 markdown !古い ab|cde", False)
        CollectionAssert.AreEquivalent({"仕様", "ab", "cde"}, query.LikeGroups.SelectMany(Function(group) group).ToArray())
        Assert.AreEqual("""markdown""", query.MatchExpression(), "1〜2 文字の語を含むまとまり（OR を含む）は MATCH に入れない。2 文字の除外も入れない")
        CollectionAssert.AreEquivalent({"仕様", "markdown", "ab", "cde"}, query.HighlightTerms.ToArray())
        Assert.AreEqual(2, query.LikeGroups.Count())
        CollectionAssert.AreEqual({"古い"}, query.LikeExclusions.ToArray())
        Assert.IsNull(query.ExclusionExpression(), "3 文字以上の除外がない")
        Assert.AreEqual("%a\%b\_c\\d%", FullTextQuery.LikePattern("a%b_c\d"), "\・%・_ はエスケープする")
    End Sub

    ''' <summary>
    ''' 1〜2 文字の語（M3-05）: title か本文に LIKE で探す（関連度は 0）。3 文字以上の語と混ざれば MATCH で絞ってから照合する。1〜2 文字の語を含む OR の
    ''' まとまりは、まとまりの語をすべて LIKE にする。
    ''' </summary>
    <TestMethod>
    Public Sub FindsShortTermsWithLike()
        CollectionAssert.AreEqual({"D:\archive\old.md", "D:\docs\body.md", "D:\docs\minutes.md", "D:\docs\spec.md"}, Paths("仕様"))
        Assert.IsTrue(Search("仕様").All(Function(hit) hit.Rank = 0), "LIKE だけなら関連度は 0")
        CollectionAssert.AreEqual({"D:\docs\minutes.md"}, Paths("議事"))
        CollectionAssert.AreEqual({"D:\archive\old.md", "D:\docs\spec.md"}, Paths("仕様 検索|古い"), "1〜2 文字の語どうしの OR")
        CollectionAssert.AreEqual({"D:\archive\old.md", "D:\docs\minutes.md"}, Paths("議事録|古い"), "3 文字以上の語と 1〜2 文字の語の OR は、どちらも LIKE")
        Dim mixed As List(Of FullTextHit) = Search("仕様 レビュー")
        CollectionAssert.AreEquivalent({"D:\docs\minutes.md", "D:\docs\spec.md"}, mixed.Select(Function(hit) hit.Path).ToArray(), "MATCH で絞ってから LIKE")
        Assert.IsTrue(mixed.All(Function(hit) hit.Rank < 0), "MATCH があれば関連度（bm25）を求める")
        CollectionAssert.AreEqual({"D:\docs\minutes.md", "D:\docs\notes.md"}, Paths("ＭＥ"), "ASCII の英字は大文字小文字・全角半角を区別しない")
        CollectionAssert.AreEqual({"D:\docs\notes.md"}, Paths("メモ"), "title（ファイル名と最初の見出し）だけに当たる語")
        Assert.AreEqual(Search("仕様").Count, Search("仕様 !").Count, "空の除外（! だけ）は無視する")
    End Sub

    ''' <summary>
    ''' 1〜2 文字の除外は NOT LIKE。LIKE だけで探すときの 3 文字以上の除外は、MATCH で外す文書を探して除く（rowid NOT IN）。パスの除外も混ぜられる。
    ''' </summary>
    <TestMethod>
    Public Sub ExcludesWithLikeAndMatch()
        CollectionAssert.AreEqual({"D:\docs\body.md", "D:\docs\minutes.md", "D:\docs\spec.md"}, Paths("仕様書 !古い"), "MATCH と NOT LIKE")
        CollectionAssert.AreEqual({"D:\archive\old.md", "D:\docs\body.md", "D:\docs\spec.md"}, Paths("仕様 !議事録"), "LIKE と、MATCH で外す")
        Assert.AreEqual("""議事録"" OR ""古い仕様書""", FullTextQuery.Parse("仕様 !議事録 !古い仕様書", False).ExclusionExpression())
        CollectionAssert.AreEqual({"D:\docs\body.md", "D:\docs\spec.md"}, Paths("仕様 !議事録 !古い仕様書"))
        CollectionAssert.AreEqual({"D:\docs\spec.md"}, Paths("仕様 !議事 !\archive\ !本文だけ"), "NOT LIKE・パスの除外・MATCH で外す、を混ぜる")
    End Sub

    ''' <summary>LIKE の特別な文字（<c>%</c>・<c>_</c>・<c>\</c>）は、エスケープして文字として探す。</summary>
    <TestMethod>
    Public Sub EscapesLikeWildcards()
        Using connection As SqliteConnection = _database.OpenConnection()
            FullTextIngester.Write(connection, {Content("D:\docs\percent.md", "percent.md", "割合は 100% で、名前は x_y。場所は c\d。"),
                                                Content("D:\docs\plain.md", "plain.md", "100 と xy と cd と c-d。" & Char.ConvertFromUtf32(&H1F600))}, Nothing, 0)
        End Using
        CollectionAssert.AreEqual({"D:\docs\percent.md"}, Paths("0%"))
        CollectionAssert.AreEqual({"D:\docs\percent.md"}, Paths("x_"))
        CollectionAssert.AreEqual({"D:\docs\percent.md"}, Paths("c\"))
        CollectionAssert.AreEqual({"D:\docs\plain.md"}, Paths("100 !0%"), "除外でもエスケープする")
        CollectionAssert.AreEqual({"D:\docs\plain.md"}, Paths(Char.ConvertFromUtf32(&H1F600)), "サロゲートペアの 1 文字")
    End Sub

    ''' <summary>
    ''' 式の組み立て（M3-04）: 除外が複数なら <c>(式) NOT "語"</c> を入れ子にする。パスの除外は複数でも、本文の除外と混ざっても当てる。区切り文字だけの
    ''' 除外は扱わない（すべてを除いてしまうため）。
    ''' </summary>
    <TestMethod>
    Public Sub NestsExclusions()
        Dim query As FullTextQuery = FullTextQuery.Parse("仕様書 !議事録 !古い仕様書", False)
        Assert.AreEqual("((""仕様書"") NOT ""議事録"") NOT ""古い仕様書""", query.MatchExpression())
        CollectionAssert.AreEqual({"D:\docs\body.md", "D:\docs\spec.md"}, Paths("仕様書 !議事録 !古い仕様書"))
        CollectionAssert.AreEqual({"D:\docs\minutes.md", "D:\docs\spec.md"}, Paths("仕様書 !\archive\ !docs\body"), "パスの除外が複数")
        CollectionAssert.AreEqual({"D:\docs\spec.md"}, Paths("仕様書 !\archive\ !議事録 !docs\body"), "パスの除外と本文の除外が混ざる")
        Dim separators As FullTextQuery = FullTextQuery.Parse("仕様書 !\ !／", False)
        CollectionAssert.AreEqual({"\", "/"}, separators.DroppedTerms.ToArray(), "区切り文字だけの除外は扱わない")
        Assert.AreEqual(0, separators.ExcludedPaths.Count)
        Assert.AreEqual(4, Search("仕様書 !\").Count)
    End Sub

    ''' <summary>
    ''' FTS5 の特別な文字（<c>* ^ : ( ) "</c>・<c>AND</c>・<c>NEAR</c>）も、引用するので文字として探す（構文の誤りにしない）。<c>"</c> は全角の引用符（U+FF02）を
    ''' NFKC にかけたときにだけ語に入る（半角の <c>"</c> は語句の区切り）。VB は全角の引用符も文字列の区切りにするので、ChrW で書く。
    ''' </summary>
    <TestMethod>
    Public Sub TreatsSpecialCharactersLiterally()
        Using connection As SqliteConnection = _database.OpenConnection()
            FullTextIngester.Write(connection, {Content("D:\docs\symbols.md", "symbols.md", "記号: ab*cd ^abc a:bcd (abc) NEAR(x, y) AND OR NOT a""b""c")}, Nothing, 0)
        End Using
        Dim fullQuote As String = ChrW(&HFF02)
        For Each term As String In {"ab*cd", "^abc", "a:bcd", "(abc)", "NEAR(", "AND", "a" & fullQuote & "b" & fullQuote & "c"}
            CollectionAssert.AreEqual({"D:\docs\symbols.md"}, Paths(term), term)
        Next
        Assert.AreEqual("""a""""b""""c""", FullTextQuery.Parse("ａ" & fullQuote & "ｂ" & fullQuote & "ｃ", False).MatchExpression(), "全角の引用符は NFKC で "" になり、2 つにして引用する")
        CollectionAssert.AreEqual({"D:\docs\symbols.md"}, Paths("abc AND"), "AND は演算子でなく語")
        Assert.AreEqual(0, Search("ab*xd").Count, "* はワイルドカードでない")
    End Sub

    ''' <summary>語の長さは文字（コードポイント）で数える。サロゲートペアの絵文字 + 1 文字は 2 文字なので、MATCH に入れない（trigram では一致しないため）。</summary>
    <TestMethod>
    Public Sub CountsSurrogatePairsAsOneCharacter()
        Dim emoji As String = Char.ConvertFromUtf32(&H1F600)
        Assert.AreEqual(2, FullTextQuery.CharCount(emoji & "a"))
        Assert.IsNull(FullTextQuery.Parse(emoji & "a", False).MatchExpression())
        CollectionAssert.AreEqual({emoji & "a"}, FullTextQuery.Parse(emoji & "a", False).LikeGroups.Single().ToArray())
        Assert.AreEqual("""" & emoji & "ab""", FullTextQuery.Parse(emoji & "ab", False).MatchExpression())
    End Sub

    ''' <summary>取り消したら OperationCanceledException（始める前に取り消してあっても）。</summary>
    <TestMethod>
    Public Sub ThrowsWhenCanceled()
        Using source As New Threading.CancellationTokenSource()
            source.Cancel()
            Using connection As SqliteConnection = _database.OpenConnection()
                Assert.ThrowsExactly(Of OperationCanceledException)(Function() FullTextSearcher.Search(connection, FullTextQuery.Parse("仕様書", False), cancellation:=source.Token))
                Assert.AreEqual(4, FullTextSearcher.Search(connection, FullTextQuery.Parse("仕様書", False)).Count, "同じ接続で、続けて検索できる")
            End Using
        End Using
    End Sub

    ''' <summary>
    ''' LIKE の全件の走査は、実行中でも取り消せる（sqlite3_interrupt で SQL を止め、OperationCanceledException にする）。照合の途中で取り消すため、
    ''' この接続の like 関数を差し替える（呼ばれたら取り消して、一致なしを返す）。
    ''' </summary>
    <TestMethod>
    Public Sub InterruptsRunningScan()
        Using source As New Threading.CancellationTokenSource(), connection As SqliteConnection = _database.OpenConnection()
            Dim calls As Integer = 0
            connection.CreateFunction(Of String, String, String, Boolean)("like", Function(pattern, value, escape)
                                                                                    calls += 1
                                                                                    source.Cancel()
                                                                                    Return False
                                                                                End Function)
            Dim thrown As OperationCanceledException = Assert.ThrowsExactly(Of OperationCanceledException)(
                Function() FullTextSearcher.Search(connection, FullTextQuery.Parse("仕様", False), cancellation:=source.Token))
            Assert.IsInstanceOfType(thrown.InnerException, GetType(SqliteException), "実行中の SQL を止めた")
            Assert.IsTrue(calls <= 2, "最初の文書で走査を止めた（like を " & calls.ToString(Globalization.CultureInfo.InvariantCulture) & " 回呼んだ）")
        End Using
    End Sub

    ''' <summary>関連度（bm25）は、title での一致を本文での一致より重く見る（小さいほど関連が高い）。</summary>
    <TestMethod>
    Public Sub RanksTitleMatchesHigher()
        Dim hits As List(Of FullTextHit) = Search("仕様書")
        Dim titleHit As FullTextHit = hits.Single(Function(hit) hit.Path = "D:\docs\spec.md")
        Dim bodyHit As FullTextHit = hits.Single(Function(hit) hit.Path = "D:\docs\body.md")
        Assert.IsTrue(titleHit.Rank < bodyHit.Rank, "title で一致した文書のほうが関連が高い")
    End Sub

    ''' <summary>
    ''' 範囲「このフォルダ以下」（M3-07）: そのフォルダの中の文書だけ。照合用のキー（大文字）の範囲で比べるので、大文字小文字は区別せず、D:\doc は D:\docs に
    ''' 当たらない。ドライブの直下も範囲にできる。
    ''' </summary>
    <TestMethod>
    Public Sub LimitsToScopeFolder()
        Dim scoped As Func(Of String, String, String()) =
            Function(text, scope)
                Using connection As SqliteConnection = _database.OpenConnection()
                    Return FullTextSearcher.Search(connection, FullTextQuery.Parse(text, False), scope).Select(Function(hit) hit.Path).
                        OrderBy(Function(path) path, StringComparer.Ordinal).ToArray()
                End Using
            End Function
        CollectionAssert.AreEqual({"D:\docs\body.md", "D:\docs\minutes.md", "D:\docs\spec.md"}, scoped("仕様書", "D:\docs"))
        CollectionAssert.AreEqual({"D:\docs\body.md", "D:\docs\minutes.md", "D:\docs\spec.md"}, scoped("仕様書", "d:\DOCS\"), "大文字小文字・末尾の \ は問わない")
        Assert.AreEqual(0, scoped("仕様書", "D:\doc").Length, "D:\doc は D:\docs に当たらない")
        Assert.AreEqual(4, scoped("仕様", "D:\").Length, "ドライブの直下（LIKE でも）")
        CollectionAssert.AreEqual({"D:\archive\old.md"}, scoped("仕様", "D:\archive"))
    End Sub

    ''' <summary>
    ''' 範囲「このフォルダ直下」（M4-02）: そのフォルダの直下の文書だけ（下のフォルダの文書は含めない）。区切りの位置は SQLite の文字数で数えるので、
    ''' サロゲートペア（絵文字）のあるフォルダでもずれない。ドライブの直下も範囲にできる。
    ''' </summary>
    <TestMethod>
    Public Sub LimitsToChildrenOfScopeFolder()
        Using connection As SqliteConnection = _database.OpenConnection()
            FullTextIngester.Write(connection, {Content("D:\docs\sub\nested.md", "nested.md", "仕様書の下書き"),
                                                Content("D:\😀絵文字\top.md", "top.md", "仕様書の表"),
                                                Content("D:\😀絵文字\inner\deep.md", "deep.md", "仕様書の奥"),
                                                Content("D:\root.md", "root.md", "仕様書の根"),
                                                Content("\\nas\share\n.md", "n.md", "仕様書の共有"),
                                                Content("\\nas\share\sub\m.md", "m.md", "仕様書の共有の下")}, Nothing, 0)
        End Using
        Dim scoped As Func(Of String, String, Boolean, String()) =
            Function(text, scope, childrenOnly)
                Using connection As SqliteConnection = _database.OpenConnection()
                    Return FullTextSearcher.Search(connection, FullTextQuery.Parse(text, False), scope, scopeChildrenOnly:=childrenOnly).Select(Function(hit) hit.Path).
                        OrderBy(Function(path) path, StringComparer.Ordinal).ToArray()
                End Using
            End Function
        CollectionAssert.AreEqual({"D:\docs\body.md", "D:\docs\minutes.md", "D:\docs\spec.md"}, scoped("仕様書", "D:\docs", True))
        CollectionAssert.AreEqual({"D:\docs\body.md", "D:\docs\minutes.md", "D:\docs\spec.md"}, scoped("仕様書", "d:\DOCS\", True), "大文字小文字・末尾の \ は問わない")
        CollectionAssert.AreEqual({"\\nas\share\n.md"}, scoped("仕様書", "\\NAS\share", True), "共有の直下")
        CollectionAssert.AreEqual({"D:\docs\body.md", "D:\docs\minutes.md", "D:\docs\spec.md", "D:\docs\sub\nested.md"}, scoped("仕様書", "d:\DOCS\", False))
        CollectionAssert.AreEqual({"D:\😀絵文字\top.md"}, scoped("仕様書", "D:\😀絵文字", True))
        CollectionAssert.AreEqual({"D:\root.md"}, scoped("仕様書", "D:\", True), "ドライブの直下")
        CollectionAssert.AreEqual({"D:\docs\sub\nested.md"}, scoped("仕様", "D:\docs\sub", True), "LIKE でも")
    End Sub

    ''' <summary>かなの同一視（M3-06）を試す文書を足す。D:\カナ に カタカナの文書とひらがなの文書、D:\kana に 語の中でかなが混ざった文書。</summary>
    Private Sub AddKanaDocuments()
        Using connection As SqliteConnection = _database.OpenConnection()
            FullTextIngester.Write(connection, {Content("D:\カナ\katakana.md", "katakana.md", "ファイルを開く。スケジュールの確認。"),
                                                Content("D:\カナ\hiragana.md", "hiragana.md", "すけじゅーるを決める。めもを残す。"),
                                                Content("D:\kana\mixed.md", "mixed.md", "てすトの結果。")}, Nothing, 0)
        End Using
    End Sub

    Private Function KanaPaths(text As String) As String()
        Using connection As SqliteConnection = _database.OpenConnection()
            Return FullTextSearcher.Search(connection, FullTextQuery.Parse(text, True)).Select(Function(hit) hit.Path).
                OrderBy(Function(path) path, StringComparer.Ordinal).ToArray()
        End Using
    End Function

    ''' <summary>
    ''' かなの同一視（M3-06）: 語を、そのまま・すべてひらがな・すべてカタカナの表記に展開する（重なりは除く）。同一視しないとき・かなを含まない語は
    ''' そのまま。強調する語は展開する前の形。
    ''' </summary>
    <TestMethod>
    Public Sub ExpandsKanaForms()
        Dim query As FullTextQuery = FullTextQuery.Parse("スケジュール", True)
        CollectionAssert.AreEqual({"ファイルを", "ふぁいるを", "ファイルヲ"}, query.Forms("ファイルを").ToArray())
        CollectionAssert.AreEqual({"仕様書"}, query.Forms("仕様書").ToArray())
        CollectionAssert.AreEqual({"ゔゕゖゝゞー", "ヴヵヶヽヾー"}, query.Forms("ゔゕゖゝゞー").ToArray(), "ゔ・小さいゕゖ・踊り字も。長音符はそのまま")
        CollectionAssert.AreEqual({"ヷヺ"}, query.Forms("ヷヺ").ToArray(), "ひらがなのないカタカナはそのまま")
        Assert.AreEqual("(""スケジュール"" OR ""すけじゅーる"")", query.MatchExpression())
        CollectionAssert.AreEqual({"スケジュール"}, query.HighlightTerms.ToArray())
        CollectionAssert.AreEqual({"スケジュール"}, FullTextQuery.Parse("スケジュール", False).Forms("スケジュール").ToArray(), "同一視しない")
        Assert.AreEqual("""スケジュール""", FullTextQuery.Parse("スケジュール", False).MatchExpression())
        Dim excluded As FullTextQuery = FullTextQuery.Parse("仕様書 !テスト !メモ !\かな\", True)
        Assert.AreEqual("((""仕様書"") NOT ""テスト"") NOT ""てすと""", excluded.MatchExpression(), "除外も展開する")
        CollectionAssert.AreEqual({"メモ", "めも"}, excluded.LikeExclusions.ToArray())
        CollectionAssert.AreEqual({"\かな\", "\カナ\"}, excluded.PathExclusions.ToArray())
        Dim alternatives As FullTextQuery = FullTextQuery.Parse("スケジュール|すけじゅーる 仕様書 スケジュール|メモ", True)
        Assert.AreEqual("(""スケジュール"" OR ""すけじゅーる"") AND ""仕様書""", alternatives.MatchExpression(), "OR の中で重なる表記は 1 つにする")
        CollectionAssert.AreEqual({"スケジュール", "すけじゅーる", "メモ", "めも"}, alternatives.LikeGroups.Single().ToArray(),
                                  "1〜2 文字の語を含む OR は、まとまりの語をすべて展開して LIKE にする")
    End Sub

    ''' <summary>
    ''' かなの同一視（M3-06）で探す: ひらがなでもカタカナでも、両方の表記の文書が見つかる（MATCH・LIKE・除外・パスの除外）。語の中でかなが混ざった本文は、
    ''' 同じ混ざり方で打ったときだけ見つかる（02 §3.9 の制約）。
    ''' </summary>
    <TestMethod>
    Public Sub FindsBothKanaForms()
        AddKanaDocuments()
        CollectionAssert.AreEqual({"D:\カナ\hiragana.md", "D:\カナ\katakana.md"}, KanaPaths("スケジュール"))
        CollectionAssert.AreEqual({"D:\カナ\hiragana.md", "D:\カナ\katakana.md"}, KanaPaths("すけじゅーる"))
        CollectionAssert.AreEqual({"D:\カナ\katakana.md"}, Paths("スケジュール"), "同一視しなければ、同じ表記だけ")
        CollectionAssert.AreEqual({"D:\docs\notes.md", "D:\カナ\hiragana.md"}, KanaPaths("めも"), "1〜2 文字の語（LIKE）も展開する")
        CollectionAssert.AreEqual({"D:\docs\minutes.md"}, KanaPaths("を !すけじゅーる"), "除外も両方の表記で外す")
        CollectionAssert.AreEqual({"D:\docs\minutes.md"}, KanaPaths("を !\かな\"), "パスの除外も両方の表記で外す")
        CollectionAssert.AreEqual({"D:\カナ\katakana.md"}, KanaPaths("ファイルを"), "混ざった語は、そのままの表記で見つかる")
        Assert.AreEqual(0, KanaPaths("ふぁいるを").Length, "混ざった本文は、そろえた表記では見つからない")
        CollectionAssert.AreEqual({"D:\kana\mixed.md"}, KanaPaths("てすト"))
        Assert.AreEqual(0, KanaPaths("テスト").Length, "本文の「てすト」は、そろえた表記では見つからない")
    End Sub

End Class
