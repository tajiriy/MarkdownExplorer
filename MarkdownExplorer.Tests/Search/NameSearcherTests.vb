Imports System.Threading
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class NameSearcherTests

    ''' <summary>D:\ の下に、docs フォルダと、名前の決まったファイルを置いた索引。</summary>
    Private Shared Function CreateIndex(Optional unifyKana As Boolean = True) As NameIndex
        Dim index As New NameIndex(New TextNormalizer(unifyKana))
        Dim root As Integer = index.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
        Dim docs As Integer = index.Add(root, "docs", EntryFlags.Directory, 0US, 0, 0)
        For Each name As String In {"spec.md", "spec-old.md", "aspec.txt", "仕様書.md", "readme.md", "カタログ.pdf"}
            index.Add(docs, name, EntryFlags.None, 0US, 1, 1)
        Next
        Return index
    End Function

    ''' <summary>一致した項目の「名前:質」（番号の小さい順）。</summary>
    Private Shared Function Found(index As NameIndex, query As String) As String()
        Return NameSearcher.Search(index, SearchQuery.Parse(query)).Hits.Select(Function(hit) index.GetName(hit.EntryIndex) & ":" & hit.Quality.ToString()).ToArray()
    End Function

    ''' <summary>名前の部分一致と一致の質（M1-65）。番号の小さい順に返す。</summary>
    <TestMethod>
    Public Sub FindsNamesWithQuality()
        Dim index As NameIndex = CreateIndex()
        CollectionAssert.AreEqual({"spec.md:Exact", "spec-old.md:Prefix", "aspec.txt:Substring"}, Found(index, "spec"), "拡張子を除いた名前で完全一致")
        CollectionAssert.AreEqual({"spec.md:Exact"}, Found(index, "SPEC.MD"))
        CollectionAssert.AreEqual({"docs:Exact"}, Found(index, "docs"))
        CollectionAssert.AreEqual({"仕様書.md:Prefix"}, Found(index, "仕様"))
        CollectionAssert.AreEqual({"カタログ.pdf:Exact"}, Found(index, "かたろぐ"), "かなの同一視")
        Assert.AreEqual(0, Found(CreateIndex(unifyKana:=False), "かたろぐ").Length, "同一視しない設定では別の文字")
        Assert.AreEqual(0, Found(index, "xyzzy").Length)
        Assert.AreEqual(0, Found(index, "").Length, "空のクエリ")
    End Sub

    ''' <summary>
    ''' AND はすべての語を含むもの。一致の質は、満たした語の質のうち最も良いもの（語の順に依らない。07 §1 #47）。OR は、満たした語のうち最も良い質。
    ''' </summary>
    <TestMethod>
    Public Sub CombinesTermsWithBestQuality()
        Dim index As NameIndex = CreateIndex()
        CollectionAssert.AreEqual({"spec.md:Exact", "spec-old.md:Prefix"}, Found(index, "spec md"))
        CollectionAssert.AreEqual({"spec.md:Exact", "spec-old.md:Prefix"}, Found(index, "md spec"))
        CollectionAssert.AreEqual({"spec-old.md:WordStart"}, Found(index, "old md"))
        CollectionAssert.AreEqual({"spec.md:Exact", "readme.md:Prefix"}, Found(index, "read|spec.md"))
        CollectionAssert.AreEqual({"spec.md:Exact", "readme.md:Prefix"}, Found(index, "spec.md|read"))
        CollectionAssert.AreEqual({"spec.md:WordStart", "spec-old.md:WordStart", "仕様書.md:WordStart", "readme.md:WordStart"}, Found(index, "zz|md"))
        CollectionAssert.AreEqual({"aspec.txt:WordStart"}, Found(index, "pec txt|pdf"), "pec は部分一致、txt は単語の先頭")
        CollectionAssert.AreEqual({"spec.md:Substring", "spec-old.md:Substring", "aspec.txt:Substring"}, Found(index, "pec"))
    End Sub

    ''' <summary>削除済みの項目（詰め直すまで残る）は飛ばす。</summary>
    <TestMethod>
    Public Sub SkipsDeletedEntries()
        Dim index As NameIndex = CreateIndex()
        index.Delete(index.FindPath("D:\docs\spec.md"))
        CollectionAssert.AreEqual({"spec-old.md:Prefix", "aspec.txt:Substring"}, Found(index, "spec"))
        index.Delete(index.FindPath("D:\docs"))
        Assert.AreEqual(0, Found(index, "md").Length, "フォルダを消すと配下も削除済み")
    End Sub

    ''' <summary>塊の切れ目をまたいで走査する（エントリの列の塊を直接読む）。</summary>
    <TestMethod>
    Public Sub ScansAcrossChunks()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "E:\", EntryFlags.Directory, 0US, 0, 0)
        Dim count As Integer = ChunkedArray(Of Integer).ChunkSize + 500
        For i As Integer = 1 To count
            index.Add(root, "file_" & i.ToString("D5", Globalization.CultureInfo.InvariantCulture) & ".txt", EntryFlags.None, 0US, 0, 0)
        Next
        Dim hits As IReadOnlyList(Of SearchHit) = NameSearcher.Search(index, SearchQuery.Parse("txt")).Hits
        Assert.AreEqual(count, hits.Count)
        Assert.IsTrue(hits.Select(Function(hit) hit.EntryIndex).SequenceEqual(Enumerable.Range(1, count)))
        Dim last As SearchHit = NameSearcher.Search(index, SearchQuery.Parse("file_" & count.ToString("D5", Globalization.CultureInfo.InvariantCulture))).Hits.Single()
        Assert.AreEqual(count, last.EntryIndex)
        Assert.AreEqual(MatchQuality.Exact, last.Quality)

        ' 範囲を付けると、範囲のフォルダより後の番号から走査する（2 つ目の塊にあるフォルダ。範囲がルートなら全件）
        Dim late As Integer = index.Add(root, "late", EntryFlags.Directory, 0US, 0, 0)
        Dim inside As Integer = index.Add(late, "file_00001.txt", EntryFlags.None, 0US, 0, 0)
        Assert.IsTrue(late >= ChunkedArray(Of Integer).ChunkSize)
        CollectionAssert.AreEqual({inside}, NameSearcher.Search(index, SearchQuery.Parse("txt"), New SearchOptions With {.ScopePath = "E:\late"}).Hits.Select(Function(hit) hit.EntryIndex).ToArray())
        Assert.AreEqual(count + 1, NameSearcher.Search(index, SearchQuery.Parse("txt"), New SearchOptions With {.ScopePath = "E:\"}).Hits.Count)
    End Sub

    ''' <summary>フォルダとファイルを入れた索引（パスを含む語の検索用）。項目は「表示用のフルパス」で引く。</summary>
    Private Shared Function CreateTree() As NameIndex
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim d As Integer = index.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
        Dim proj As Integer = index.Add(d, "proj", EntryFlags.Directory, 0US, 0, 0)
        Dim docs As Integer = index.Add(proj, "docs", EntryFlags.Directory, 0US, 0, 0)
        index.Add(docs, "spec.md", EntryFlags.None, 0US, 0, 0)
        Dim subFolder As Integer = index.Add(docs, "sub", EntryFlags.Directory, 0US, 0, 0)
        index.Add(subFolder, "deep.md", EntryFlags.None, 0US, 0, 0)
        Dim docs2 As Integer = index.Add(proj, "docs2", EntryFlags.Directory, 0US, 0, 0)
        index.Add(docs2, "a.md", EntryFlags.None, 0US, 0, 0)
        index.Add(docs2, "x／y.txt", EntryFlags.None, 0US, 0, 0)
        Dim anken As Integer = index.Add(d, "案件A", EntryFlags.Directory, 0US, 0, 0)
        index.Add(anken, "b.txt", EntryFlags.None, 0US, 0, 0)
        Dim sales As Integer = index.Add(d, "営業／経理", EntryFlags.Directory, 0US, 0, 0)
        index.Add(sales, "e.txt", EntryFlags.None, 0US, 0, 0)
        Dim monthly As Integer = index.Add(sales, "月次", EntryFlags.Directory, 0US, 0, 0)
        index.Add(monthly, "r.txt", EntryFlags.None, 0US, 0, 0)
        index.Add(d, "top.md", EntryFlags.None, 0US, 0, 0)
        Dim nas As Integer = index.Add(-1, "\\nas\share", EntryFlags.Directory, 1US, 0, 0)
        Dim nasDocs As Integer = index.Add(nas, "docs", EntryFlags.Directory, 1US, 0, 0)
        index.Add(nasDocs, "f.md", EntryFlags.None, 1US, 0, 0)
        Return index
    End Function

    ''' <summary>一致した項目の表示用のフルパス（番号の小さい順）。一致の質はすべて部分一致であることも確かめる。</summary>
    Private Shared Function FoundPaths(index As NameIndex, query As String) As String()
        Dim hits As IReadOnlyList(Of SearchHit) = NameSearcher.Search(index, SearchQuery.Parse(query)).Hits
        Return hits.Select(Function(hit) index.GetFullPath(hit.EntryIndex) & If(hit.Quality = MatchQuality.Substring, "", ":" & hit.Quality.ToString())).ToArray()
    End Function

    ''' <summary>
    ''' パスを含む語（02 §3.4、M1-66）: 検索用のフルパスへの部分一致。フォルダ自身は自分のパスで、ファイルは親のパス + 名前で調べる。
    ''' 質は部分一致。/ と \、全角の区切り文字を同じに扱う。名前に全角の ／ を含む項目、ドライブの直下、UNC のルートも。
    ''' </summary>
    <TestMethod>
    Public Sub MatchesTermsAgainstFullPath()
        Dim index As NameIndex = CreateTree()
        CollectionAssert.AreEqual(
            {"D:\proj\docs", "D:\proj\docs\spec.md", "D:\proj\docs\sub", "D:\proj\docs\sub\deep.md", "D:\proj\docs2", "D:\proj\docs2\a.md", "D:\proj\docs2\x／y.txt"},
            FoundPaths(index, "proj\docs"))
        CollectionAssert.AreEqual(FoundPaths(index, "proj\docs"), FoundPaths(index, "PROJ/DOCS"))
        CollectionAssert.AreEqual(FoundPaths(index, "proj\docs"), FoundPaths(index, "ｐｒｏｊ＼ｄｏｃｓ"), "全角の区切り文字")
        CollectionAssert.AreEqual({"D:\proj\docs\spec.md", "D:\proj\docs\sub", "D:\proj\docs\sub\deep.md", "\\nas\share\docs\f.md"}, FoundPaths(index, "\docs\"))
        CollectionAssert.AreEqual({"D:\案件A\b.txt"}, FoundPaths(index, "案件a/"), "フォルダ自身のパスは \ で終わらない")
        CollectionAssert.AreEqual({"D:\proj\docs\sub\deep.md"}, FoundPaths(index, "proj\docs\sub\deep"), "親のパスの末尾から名前にまたがる")
        CollectionAssert.AreEqual({"D:\top.md"}, FoundPaths(index, ":\top"), "ドライブの直下（親のパスが \ で終わるので、\ を足さない）")
        CollectionAssert.AreEqual({"D:\案件A", "D:\案件A\b.txt"}, FoundPaths(index, "d:\案"))
        CollectionAssert.AreEqual({"\\nas\share", "\\nas\share\docs", "\\nas\share\docs\f.md"}, FoundPaths(index, "\\nas"))
        ' 名前に全角の ／ を含む項目（正規化で \ になる）。名前の中だけ、フォルダの名前から子の名前へまたがる場合
        CollectionAssert.AreEqual({"D:\proj\docs2\x／y.txt"}, FoundPaths(index, "x/y"))
        CollectionAssert.AreEqual({"D:\営業／経理", "D:\営業／経理\e.txt", "D:\営業／経理\月次", "D:\営業／経理\月次\r.txt"}, FoundPaths(index, "営業／経理"))
        CollectionAssert.AreEqual({"D:\営業／経理\e.txt"}, FoundPaths(index, "経理\e"))
        CollectionAssert.AreEqual({"D:\営業／経理\月次\r.txt"}, FoundPaths(index, "経理\月次\r"), "頭が複数の名前にまたがる")
        CollectionAssert.AreEqual({"D:\営業／経理", "D:\営業／経理\e.txt", "D:\営業／経理\月次", "D:\営業／経理\月次\r.txt"}, FoundPaths(index, "d:\営業"),
                                  "名前に区切り文字があるフォルダは、キャッシュのパスで調べ、配下は親の結果を使う")
        ' 名前の語と組み合わせると、質は名前の語の質
        CollectionAssert.AreEqual({"D:\proj\docs\spec.md:Exact", "D:\proj\docs\sub\deep.md:Exact"}, FoundPaths(index, "\docs\ md spec|deep"))
        CollectionAssert.AreEqual({"D:\proj\docs\sub\deep.md:Prefix"}, FoundPaths(index, "sub\ de"))
        Assert.AreEqual(0, FoundPaths(index, "docs\zz").Length)
    End Sub

    ''' <summary>
    ''' パスを含む語の結果が、「正規化したフルパスに語を含む項目」をそのまま数えたものと同じ（乱数で作った木。名前に全角の ／ を含むもの、
    ''' ドライブの直下と UNC のルート、削除済みの項目を含む）。語は、実在するフルパスの一部と、決まった語。
    ''' </summary>
    <TestMethod>
    Public Sub PathTermsAgreeWithNaiveScan()
        Dim random As New Random(20261203)
        Dim fullPaths As Dictionary(Of Integer, String) = Nothing
        Dim index As NameIndex = CreateRandomTree(random, fullPaths)
        Dim terms As New List(Of String) From {"\", "\a", "a\", "b\あ", "\\srv", "c:\a", "\\", "a\b\", "あ\あ\あ", "x\x\x\x"}
        Dim samples As List(Of String) = fullPaths.Values.ToList()
        For i As Integer = 1 To 300
            Dim path As String = samples(random.Next(samples.Count))
            Dim start As Integer = random.Next(path.Length)
            Dim term As String = path.Substring(start, random.Next(1, Math.Min(12, path.Length - start) + 1))
            If term.Contains("\") Then terms.Add(term)
        Next
        Assert.IsTrue(terms.Count > 100)
        For Each term As String In terms
            ' 引用して、語全体を 1 つのパスを含む語にする（"!" や "|" で始まらない語だけを作っている）
            Dim query As SearchQuery = SearchQuery.Parse("""" & term & """")
            Assert.AreEqual(TermKind.Path, query.Terms.Single().Kind, term)
            Dim expected As Integer() = fullPaths.Where(Function(pair) pair.Value.Contains(term)).Select(Function(pair) pair.Key).OrderBy(Function(key) key).ToArray()
            AssertSameEntries(index, expected, query, term)
        Next
    End Sub

    ''' <summary>
    ''' 乱数で作った木（C:\ と \\srv\share の 2 つのルートの下に 600 項目。名前は a・b・ア・あ・全角の ／ などをつないだもの。フォルダをいくつか
    ''' 削除済みにする）。fullPaths には、削除済みでない項目の、表示用のフルパスを正規化したものを入れる。
    ''' </summary>
    Private Shared Function CreateRandomTree(random As Random, ByRef fullPaths As Dictionary(Of Integer, String)) As NameIndex
        Dim normalizer As New TextNormalizer(True)
        Dim index As New NameIndex(normalizer)
        Dim pieces As String() = {"a", "b", "ab", "ア", "あ", "／", "x"}
        Dim folders As New List(Of Integer) From {index.Add(-1, "C:\", EntryFlags.Directory, 0US, 0, 0), index.Add(-1, "\\srv\share", EntryFlags.Directory, 1US, 0, 0)}
        For i As Integer = 1 To 600
            Dim name As String = ""
            For k As Integer = 0 To random.Next(1, 4)
                name &= pieces(random.Next(pieces.Length))
            Next
            Dim parent As Integer = folders(random.Next(folders.Count))
            Dim isFolder As Boolean = random.Next(3) = 0
            Dim added As Integer = index.Add(parent, name, If(isFolder, EntryFlags.Directory, EntryFlags.None), 0US, 0, 0)
            If isFolder Then folders.Add(added)
        Next
        For i As Integer = 0 To 5
            index.Delete(folders(random.Next(2, folders.Count)))
        Next
        fullPaths = New Dictionary(Of Integer, String)()
        For i As Integer = 0 To index.Count - 1
            If Not index.IsDeleted(i) Then fullPaths.Add(i, normalizer.Normalize(index.GetFullPath(i)))
        Next
        Return index
    End Function

    ''' <summary>検索の結果（番号）が expected と同じか。違えば、漏れと余分のフルパスをメッセージに出す。</summary>
    Private Shared Sub AssertSameEntries(index As NameIndex, expected As Integer(), query As SearchQuery, label As String)
        Dim actual As Integer() = NameSearcher.Search(index, query).Hits.Select(Function(hit) hit.EntryIndex).ToArray()
        Dim differences As String = String.Join(" / ", expected.Except(actual).Select(Function(i) "漏れ " & index.GetFullPath(i)).
            Concat(actual.Except(expected).Select(Function(i) "余分 " & index.GetFullPath(i))))
        CollectionAssert.AreEqual(expected, actual, label & ": " & differences)
    End Sub

    ''' <summary>
    ''' ワイルドカード（02 §3.4、M1-67）: 区切り文字を含まないパターンは名前全体に、含むパターンはフルパスの末尾の部分に当てる。* と ? は、パスでは区切り
    ''' 文字に一致しない（docs\*.md は docs の直下だけ）。名前では、全角の ／ がなった \ にも一致する。質は部分一致。
    ''' </summary>
    <TestMethod>
    Public Sub MatchesWildcards()
        Dim index As NameIndex = CreateTree()
        CollectionAssert.AreEqual({"D:\proj\docs\spec.md", "D:\proj\docs\sub\deep.md", "D:\proj\docs2\a.md", "D:\top.md", "\\nas\share\docs\f.md"}, FoundPaths(index, "*.md"))
        CollectionAssert.AreEqual({"D:\proj\docs2\x／y.txt", "D:\案件A\b.txt", "D:\営業／経理\e.txt", "D:\営業／経理\月次\r.txt"}, FoundPaths(index, "*.txt"))
        CollectionAssert.AreEqual({"D:\proj\docs\spec.md", "\\nas\share\docs\f.md"}, FoundPaths(index, "docs\*.md"), "docs の直下だけ")
        CollectionAssert.AreEqual({"D:\proj\docs\spec.md", "D:\proj\docs\sub\deep.md", "\\nas\share\docs\f.md"}, FoundPaths(index, "\docs\ *.md"), "配下すべては、パスを含む語と組み合わせる")
        CollectionAssert.AreEqual({"D:\top.md"}, FoundPaths(index, "?:\*.md"), "フルパス全体（ドライブの直下）")
        CollectionAssert.AreEqual({"D:\proj\docs", "D:\proj\docs2"}, FoundPaths(index, "proj\doc*"), "フォルダはキャッシュのパスで")
        CollectionAssert.AreEqual({"\\nas\share\docs\f.md"}, FoundPaths(index, "\\nas\*\*\*"), "区切り文字で始まるパターン（UNC）")
        CollectionAssert.AreEqual({"D:\proj\docs2\x／y.txt"}, FoundPaths(index, "docs2\x\*.txt"), "名前の中の全角の ／ も、パスでは区切り文字")
        Assert.AreEqual(0, FoundPaths(index, "docs2\*.txt").Length)
        CollectionAssert.AreEqual({"D:\proj\docs\spec.md:Exact"}, FoundPaths(index, "*.md spec"), "名前の語と組み合わせると、質は名前の語の質")
        CollectionAssert.AreEqual({"D:\proj\docs2\a.md", "D:\top.md", "\\nas\share\docs\f.md"}, FoundPaths(index, "?.md|t*.md"))
    End Sub

    ''' <summary>
    ''' ワイルドカードの結果が、正規表現で書いた素朴な判定と同じ（乱数の木）。名前のパターンは「名前全体」、パスのパターンは「区切り文字の直後
    ''' （パターンが区切り文字で始まるなら区切り文字）から始まる末尾の部分全体」で、* と ? は区切り文字に一致しない（07 §1 #49）。
    ''' </summary>
    <TestMethod>
    Public Sub WildcardsAgreeWithNaiveScan()
        Dim random As New Random(20261204)
        Dim fullPaths As Dictionary(Of Integer, String) = Nothing
        Dim index As NameIndex = CreateRandomTree(random, fullPaths)
        Dim names As New Dictionary(Of Integer, String)()
        For Each key As Integer In fullPaths.Keys
            names.Add(key, index.GetNormalizedName(key))
        Next
        Dim patterns As New List(Of String) From {"*", "?", "*\*", "\*", "*\", "?:\*", "\\*", "\\srv\*\*", "a*", "*b", "*あ*", "??", "*\*\*", "a*\*b", "*\\*"}
        Dim samples As List(Of String) = fullPaths.Values.ToList()
        For i As Integer = 1 To 300
            ' 実在するパスの末尾の部分か名前から作り、文字をいくつか ? と * に替える
            Dim path As String = samples(random.Next(samples.Count))
            Dim separators As Integer() = Enumerable.Range(0, path.Length).Where(Function(position) path(position) = "\"c).ToArray()
            Dim text As String = If(separators.Length = 0 OrElse random.Next(3) = 0, path.Substring(path.LastIndexOf("\"c) + 1),
                                    path.Substring(separators(random.Next(separators.Length)) + If(random.Next(4) = 0, 0, 1)))
            Dim builder As New Text.StringBuilder()
            Dim j As Integer = 0
            While j < text.Length
                Dim roll As Integer = random.Next(10)
                If roll = 0 AndAlso text(j) <> "\"c Then
                    builder.Append("?"c)
                    j += 1
                ElseIf roll = 1 Then
                    builder.Append("*"c)
                    j += random.Next(0, 3)
                Else
                    builder.Append(text(j))
                    j += 1
                End If
            End While
            Dim pattern As String = builder.ToString()
            If pattern.Contains("*") OrElse pattern.Contains("?") Then patterns.Add(pattern)
        Next
        Assert.IsTrue(patterns.Count > 150)
        For Each pattern As String In patterns
            Dim query As SearchQuery = SearchQuery.Parse("""" & pattern & """")
            Assert.AreEqual(TermKind.Wildcard, query.Terms.Single().Kind, pattern)
            Dim expected As Integer()
            If pattern.Contains("\") Then
                Dim body As String = Text.RegularExpressions.Regex.Escape(pattern).Replace("\*", "[^\\]*").Replace("\?", "[^\\]")
                Dim regex As New Text.RegularExpressions.Regex("^" & body & "$")
                Dim startsWithSeparator As Boolean = pattern.StartsWith("\", StringComparison.Ordinal)
                expected = fullPaths.Where(Function(pair) WildcardPathMatches(regex, pair.Value, startsWithSeparator)).Select(Function(pair) pair.Key).OrderBy(Function(key) key).ToArray()
            Else
                Dim body As String = Text.RegularExpressions.Regex.Escape(pattern).Replace("\*", ".*").Replace("\?", ".")
                Dim regex As New Text.RegularExpressions.Regex("^" & body & "$", Text.RegularExpressions.RegexOptions.Singleline)
                expected = names.Where(Function(pair) regex.IsMatch(pair.Value)).Select(Function(pair) pair.Key).OrderBy(Function(key) key).ToArray()
            End If
            AssertSameEntries(index, expected, query, pattern)
        Next
    End Sub

    ''' <summary>フルパスの、当ててよい位置から始まる末尾の部分のどれかが、正規表現に全体で一致するか（素朴な判定）。</summary>
    Private Shared Function WildcardPathMatches(regex As Text.RegularExpressions.Regex, path As String, startsWithSeparator As Boolean) As Boolean
        For position As Integer = 0 To path.Length - 1
            Dim allowed As Boolean = If(startsWithSeparator, path(position) = "\"c, position = 0 OrElse path(position - 1) = "\"c)
            If allowed AndAlso regex.IsMatch(path.Substring(position)) Then Return True
        Next
        Return False
    End Function

    ''' <summary>
    ''' フォルダを移した後（パスのキャッシュの作り直しを書き込みのまとまりの終わりに回す。M1-52）も、IndexStore を通した検索では新しいパスで見つかる。
    ''' </summary>
    <TestMethod>
    Public Sub PathTermsSeeDeferredFolderMoves()
        Using store As New IndexStore(CreateTree())
            store.Submit(
                Sub(index)
                    ' 新しい親は、移す項目より前の番号（親が子より前の順を保つため。M1-52）
                    Dim docs As Integer = index.FindPath("D:\proj\docs")
                    Assert.IsTrue(index.Move(docs, index.FindPath("D:\"), "資料", deferFolderPaths:=True))
                End Sub).Wait()
            CollectionAssert.AreEqual({"D:\資料", "D:\資料\spec.md", "D:\資料\sub", "D:\資料\sub\deep.md"},
                                      store.Read(Function(index) FoundPaths(index, ":\資料")))
            CollectionAssert.AreEqual({"D:\proj\docs2", "D:\proj\docs2\a.md", "D:\proj\docs2\x／y.txt"}, store.Read(Function(index) FoundPaths(index, "proj\docs")))
        End Using
    End Sub

    ''' <summary>削除済みのフォルダ（フォルダのパスのキャッシュに、詰め直すまで残る）とその配下は、パスを含む語でも見つからない。</summary>
    <TestMethod>
    Public Sub PathTermsSkipDeletedFolders()
        Dim index As NameIndex = CreateTree()
        index.Delete(index.FindPath("D:\proj\docs"))
        CollectionAssert.AreEqual({"D:\proj\docs2", "D:\proj\docs2\a.md", "D:\proj\docs2\x／y.txt"}, FoundPaths(index, "proj\docs"))
        index.Compact()
        CollectionAssert.AreEqual({"D:\proj\docs2", "D:\proj\docs2\a.md", "D:\proj\docs2\x／y.txt"}, FoundPaths(index, "proj\docs"), "詰め直した後も同じ")
    End Sub

    ''' <summary>
    ''' ext:（02 §3.4、M1-68）: ファイルの名前が「. + 拡張子」で終わるか。; 区切りで複数、先頭の . は外す、大文字小文字・全角半角を区別しない。. を含む拡張子も。
    ''' フォルダは一致しない（07 §1 #50）。質は部分一致。
    ''' </summary>
    <TestMethod>
    Public Sub FiltersByExtension()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
        For Each name As String In {"spec.md", "README.MD", "notes.txt", "a.mdx", "backup.tar.gz", ".md", "noext"}
            index.Add(root, name, EntryFlags.None, 0US, 0, 0)
        Next
        index.Add(root, "folder.md", EntryFlags.Directory, 0US, 0, 0)
        CollectionAssert.AreEqual({"D:\spec.md", "D:\README.MD", "D:\.md"}, FoundPaths(index, "ext:md"), "フォルダは一致しない")
        CollectionAssert.AreEqual({"D:\spec.md", "D:\README.MD", "D:\notes.txt", "D:\.md"}, FoundPaths(index, "EXT:.md;TXT"))
        CollectionAssert.AreEqual(FoundPaths(index, "ext:md"), FoundPaths(index, "ext:ｍｄ"), "全角")
        CollectionAssert.AreEqual(FoundPaths(index, "ext:md"), FoundPaths(index, "ext:．ｍｄ"), "全角の点も外す")
        CollectionAssert.AreEqual(FoundPaths(index, "ext:md;txt"), FoundPaths(index, """ext: md ; .txt"""), "空白は外す")
        CollectionAssert.AreEqual(FoundPaths(index, "ext:md;txt"), FoundPaths(index, "ext:md；txt"), "全角の ； も区切り")
        Assert.IsTrue(SearchQuery.Parse("ext:．").IsEmpty, "全角の点だけは中身のない ext:")
        CollectionAssert.AreEqual({"D:\backup.tar.gz"}, FoundPaths(index, "ext:tar.gz"))
        CollectionAssert.AreEqual({"D:\backup.tar.gz"}, FoundPaths(index, "ext:gz"))
        CollectionAssert.AreEqual({"D:\spec.md:Exact"}, FoundPaths(index, "ext:md spec"), "名前の語と組み合わせると、質は名前の語の質")
        CollectionAssert.AreEqual({"D:\notes.txt", "D:\a.mdx"}, FoundPaths(index, "ext:txt|ext:mdx"))
        Assert.AreEqual(0, FoundPaths(index, "ext:zip").Length)
    End Sub

    ''' <summary>
    ''' 除外（02 §3.4、M1-69）: 名前の語・パスを含む語はフルパスへの部分一致で除く（そのフォルダの配下も除く）。ワイルドカード・ext: は、除外でない
    ''' ときと同じ対象に当てて否定する。除外の語だけのクエリは、除くもの以外のすべて。OR の中の除外は「一致しない」で満たす。
    ''' </summary>
    <TestMethod>
    Public Sub ExcludesTerms()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim d As Integer = index.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
        Dim proj As Integer = index.Add(d, "proj", EntryFlags.Directory, 0US, 0, 0)
        index.Add(proj, "readme.md", EntryFlags.None, 0US, 0, 0)
        Dim modules As Integer = index.Add(proj, "node_modules", EntryFlags.Directory, 0US, 0, 0)
        index.Add(modules, "readme.txt", EntryFlags.None, 0US, 0, 0)
        Dim pkg As Integer = index.Add(modules, "pkg", EntryFlags.Directory, 0US, 0, 0)
        index.Add(pkg, "readme.md", EntryFlags.None, 0US, 0, 0)
        Dim docs As Integer = index.Add(proj, "docs", EntryFlags.Directory, 0US, 0, 0)
        index.Add(docs, "~$report.docx", EntryFlags.None, 0US, 0, 0)
        index.Add(docs, "report.docx", EntryFlags.None, 0US, 0, 0)
        index.Add(docs, "cache.tmp", EntryFlags.None, 0US, 0, 0)
        index.Add(docs, "cache.txt", EntryFlags.None, 0US, 0, 0)
        index.Add(docs, "cache.tmp", EntryFlags.Directory, 0US, 0, 0)

        ' 06 の完了条件の 3 つ
        CollectionAssert.AreEqual({"D:\proj\readme.md:Exact"}, FoundPaths(index, "readme !node_modules"), "フルパスで除く（配下も）")
        CollectionAssert.AreEqual({"D:\proj\docs\report.docx:Exact"}, FoundPaths(index, "report !~$*"), "ワイルドカードは名前に当てて否定")
        CollectionAssert.AreEqual({"D:\proj\docs\cache.txt:Exact", "D:\proj\docs\cache.tmp:Prefix"}, FoundPaths(index, "cache !ext:tmp"),
                                  "ext: はファイルだけに当たるので、フォルダの cache.tmp は除かれない")

        CollectionAssert.AreEqual({"D:\", "D:\proj", "D:\proj\readme.md", "D:\proj\docs", "D:\proj\docs\~$report.docx", "D:\proj\docs\report.docx",
                                   "D:\proj\docs\cache.tmp", "D:\proj\docs\cache.txt", "D:\proj\docs\cache.tmp"}, FoundPaths(index, "!node"),
                                  "除外の語だけ。名前の一部でもフルパスで除く")
        CollectionAssert.AreEqual({"D:\proj\readme.md:Exact", "D:\proj\node_modules\pkg\readme.md:Exact"}, FoundPaths(index, "readme !proj\node_modules\readme"),
                                  "パスを含む語の除外")
        CollectionAssert.AreEqual({"D:\proj\readme.md:Exact", "D:\proj\node_modules\pkg\readme.md:Exact"}, FoundPaths(index, "readme !node_modules\*.txt"),
                                  "パスのワイルドカードの除外（直下だけ）")
        CollectionAssert.AreEqual({"D:\proj\readme.md:Exact", "D:\proj\node_modules\readme.txt:Exact"}, FoundPaths(index, "readme !pkg|txt"),
                                  "OR の中の除外は「一致しない」で満たす")
        CollectionAssert.AreEqual({"D:\proj\readme.md:Exact"}, FoundPaths(index, "readme !""node modules"" !node_"), "引用した語の除外")
    End Sub

    ''' <summary>
    ''' 除外の名前の語は「正規化したフルパスに語を含まない」項目と、除外のワイルドカードは「除外でないときの結果」の残りと同じ（乱数の木。
    ''' 区切り文字のない語のフルパスへの部分一致を、素朴な走査と突き合わせる）。
    ''' </summary>
    <TestMethod>
    Public Sub NegationsAgreeWithNaiveScan()
        Dim random As New Random(20261205)
        Dim fullPaths As Dictionary(Of Integer, String) = Nothing
        Dim index As NameIndex = CreateRandomTree(random, fullPaths)
        Dim all As Integer() = fullPaths.Keys.OrderBy(Function(key) key).ToArray()
        Dim terms As New List(Of String) From {"a", "あ", "ab", "srv", "c:", "x", "share"}
        Dim samples As List(Of String) = fullPaths.Values.ToList()
        For i As Integer = 1 To 200
            Dim path As String = samples(random.Next(samples.Count))
            Dim start As Integer = random.Next(path.Length)
            Dim term As String = path.Substring(start, random.Next(1, Math.Min(8, path.Length - start) + 1))
            If Not term.Contains("\") AndAlso Not term.Contains(":") Then terms.Add(term)
        Next
        For Each term As String In terms
            Dim query As SearchQuery = SearchQuery.Parse("!""" & term & """")
            Assert.AreEqual(TermKind.Name, query.Terms.Single().Kind, term)
            Dim expected As Integer() = fullPaths.Where(Function(pair) Not pair.Value.Contains(term)).Select(Function(pair) pair.Key).OrderBy(Function(key) key).ToArray()
            AssertSameEntries(index, expected, query, "!" & term)
        Next
        For Each pattern As String In {"a*", "*b", "?", "*\*", "\*", "*あ*\a*"}
            Dim positive As Integer() = NameSearcher.Search(index, SearchQuery.Parse("""" & pattern & """")).Hits.Select(Function(hit) hit.EntryIndex).ToArray()
            AssertSameEntries(index, all.Except(positive).ToArray(), SearchQuery.Parse("!""" & pattern & """"), "!" & pattern)
        Next
    End Sub

    ''' <summary>options を付けて検索し、一致した項目の表示用のフルパス（番号の小さい順）。</summary>
    Private Shared Function FoundWith(index As NameIndex, query As String, options As SearchOptions) As String()
        Return NameSearcher.Search(index, SearchQuery.Parse(query), options).Hits.Select(Function(hit) index.GetFullPath(hit.EntryIndex)).ToArray()
    End Function

    ''' <summary>
    ''' 検索モード（02 §3.2、M1-70）: すべて／フォルダ／ファイル／Markdown（設定の Markdown の拡張子。ext: と同じ当て方で、フォルダは当たらない）。
    ''' </summary>
    <TestMethod>
    Public Sub FiltersByMode()
        Dim index As NameIndex = CreateTree()
        CollectionAssert.AreEqual({"D:\", "D:\proj", "D:\proj\docs", "D:\proj\docs\sub", "D:\proj\docs2", "D:\案件A", "D:\営業／経理", "D:\営業／経理\月次",
                                   "\\nas\share", "\\nas\share\docs"}, FoundWith(index, "!zzz", New SearchOptions With {.Mode = SearchMode.Folders}))
        CollectionAssert.AreEqual({"D:\proj\docs\spec.md", "D:\proj\docs\sub\deep.md", "D:\proj\docs2\a.md", "D:\proj\docs2\x／y.txt", "D:\案件A\b.txt",
                                   "D:\営業／経理\e.txt", "D:\営業／経理\月次\r.txt", "D:\top.md", "\\nas\share\docs\f.md"},
                                  FoundWith(index, "!zzz", New SearchOptions With {.Mode = SearchMode.Files}))
        CollectionAssert.AreEqual({"D:\proj\docs\spec.md", "D:\proj\docs\sub\deep.md", "D:\proj\docs2\a.md", "D:\top.md", "\\nas\share\docs\f.md"},
                                  FoundWith(index, "!zzz", New SearchOptions With {.Mode = SearchMode.Markdown}), "既定の Markdown の拡張子")
        CollectionAssert.AreEqual({"D:\proj\docs2\x／y.txt", "D:\案件A\b.txt", "D:\営業／経理\e.txt", "D:\営業／経理\月次\r.txt"},
                                  FoundWith(index, "!zzz", New SearchOptions With {.Mode = SearchMode.Markdown, .MarkdownExtensions = {" TXT "}}), "設定の拡張子（. なし・大文字も）")
        CollectionAssert.AreEqual({"D:\proj\docs", "D:\proj\docs2", "\\nas\share\docs"}, FoundWith(index, "docs", New SearchOptions With {.Mode = SearchMode.Folders}))
        CollectionAssert.AreEqual({"D:\proj\docs\spec.md", "D:\proj\docs\sub\deep.md", "\\nas\share\docs\f.md"},
                                  FoundWith(index, "\docs\", New SearchOptions With {.Mode = SearchMode.Markdown}))
        Assert.AreEqual(0, FoundWith(index, "!zzz", New SearchOptions With {.Mode = SearchMode.Markdown, .MarkdownExtensions = {}}).Length)
    End Sub

    ''' <summary>
    ''' 範囲「このフォルダ以下」（02 §3.3、M1-70）: フォルダの配下だけ（フォルダ自身は含めない。07 §1 #51）。パスは大文字小文字・末尾の区切りを問わない。
    ''' 索引にないフォルダ（ルートの外、ファイル、削除済み）なら、結果は空で ScopeNotIndexed。
    ''' </summary>
    <TestMethod>
    Public Sub FiltersByScope()
        Dim index As NameIndex = CreateTree()
        CollectionAssert.AreEqual({"D:\proj\docs", "D:\proj\docs\spec.md", "D:\proj\docs\sub", "D:\proj\docs\sub\deep.md", "D:\proj\docs2", "D:\proj\docs2\a.md",
                                   "D:\proj\docs2\x／y.txt"}, FoundWith(index, "!zzz", New SearchOptions With {.ScopePath = "D:\proj"}))
        CollectionAssert.AreEqual(FoundWith(index, "!zzz", New SearchOptions With {.ScopePath = "D:\proj"}),
                                  FoundWith(index, "!zzz", New SearchOptions With {.ScopePath = "d:\PROJ\"}))
        CollectionAssert.AreEqual({"D:\proj\docs\spec.md", "D:\proj\docs\sub\deep.md"},
                                  FoundWith(index, "!zzz", New SearchOptions With {.ScopePath = "D:\proj\docs", .Mode = SearchMode.Files}))
        CollectionAssert.AreEqual({"\\nas\share\docs", "\\nas\share\docs\f.md"}, FoundWith(index, "!zzz", New SearchOptions With {.ScopePath = "\\nas\share"}))
        CollectionAssert.AreEqual({"D:\proj\docs\spec.md"}, FoundWith(index, "spec", New SearchOptions With {.ScopePath = "D:\"}))
        Assert.AreEqual(0, FoundWith(index, "spec", New SearchOptions With {.ScopePath = "\\nas\share"}).Length)
        Assert.IsFalse(NameSearcher.Search(index, SearchQuery.Parse("spec"), New SearchOptions With {.ScopePath = "\\nas\share"}).ScopeNotIndexed, "該当なし")

        For Each outside As String In {"E:\other", "D:\top.md", "D:\proj\missing"}
            Dim result As NameSearchResult = NameSearcher.Search(index, SearchQuery.Parse("spec"), New SearchOptions With {.ScopePath = outside})
            Assert.IsTrue(result.ScopeNotIndexed, outside)
            Assert.AreEqual(0, result.Hits.Count, outside)
        Next
        index.Delete(index.FindPath("D:\proj\docs"))
        Assert.IsTrue(NameSearcher.Search(index, SearchQuery.Parse("spec"), New SearchOptions With {.ScopePath = "D:\proj\docs"}).ScopeNotIndexed, "削除済み")
    End Sub

    ''' <summary>
    ''' 範囲の中にサブルート（外側のルートの中にある別のルート。親が -1 の別の木）があれば、その木も範囲の配下。サブルートが範囲より前の番号でもよい。
    ''' </summary>
    <TestMethod>
    Public Sub ScopeIncludesSubRoots()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim proj As Integer = index.Add(-1, "D:\proj", EntryFlags.Directory, 0US, 0, 0)
        index.Add(proj, "a.md", EntryFlags.None, 0US, 0, 0)
        Dim subFolder As Integer = index.Add(proj, "sub", EntryFlags.Directory, 0US, 0, 0)
        index.Add(subFolder, "b.md", EntryFlags.None, 0US, 0, 0)
        Dim docs As Integer = index.Add(-1, "D:\proj\docs", EntryFlags.Directory, 1US, 0, 0)
        index.Add(docs, "c.md", EntryFlags.None, 1US, 0, 0)
        Dim other As Integer = index.Add(-1, "D:\other", EntryFlags.Directory, 2US, 0, 0)
        index.Add(other, "d.md", EntryFlags.None, 2US, 0, 0)
        Dim drive As Integer = index.Add(-1, "D:\", EntryFlags.Directory, 3US, 0, 0)
        index.Add(drive, "e.md", EntryFlags.None, 3US, 0, 0)

        CollectionAssert.AreEqual({"D:\proj\a.md", "D:\proj\sub", "D:\proj\sub\b.md", "D:\proj\docs", "D:\proj\docs\c.md"},
                                  FoundWith(index, "!zzz", New SearchOptions With {.ScopePath = "D:\proj"}))
        CollectionAssert.AreEqual({"D:\proj", "D:\proj\a.md", "D:\proj\sub", "D:\proj\sub\b.md", "D:\proj\docs", "D:\proj\docs\c.md", "D:\other", "D:\other\d.md",
                                   "D:\e.md"}, FoundWith(index, "!zzz", New SearchOptions With {.ScopePath = "D:\"}), "サブルートが範囲より前の番号")
        CollectionAssert.AreEqual({"D:\proj\docs\c.md"}, FoundWith(index, "!zzz", New SearchOptions With {.ScopePath = "d:\PROJ\docs"}), "いちばん内側のルートで引く")
        CollectionAssert.AreEqual({"D:\proj\sub\b.md"}, FoundWith(index, "md", New SearchOptions With {.ScopePath = "D:\proj\sub"}))
        index.Delete(docs)
        CollectionAssert.AreEqual({"D:\proj\a.md", "D:\proj\sub", "D:\proj\sub\b.md"}, FoundWith(index, "!zzz", New SearchOptions With {.ScopePath = "D:\proj"}),
                                  "削除済みのサブルートは入れない")
    End Sub

    ''' <summary>
    ''' 範囲のフォルダが索引にない（ルートの外）ときも、その中にある別のルートの木は探す（「一部だけが索引の対象」。M1-88、07 §1 #77）。ScopeNotIndexed は True。
    ''' 中にルートがなければ空。前回のヒットからは絞り込まない（範囲が索引にない結果は覚えない）。
    ''' </summary>
    <TestMethod>
    Public Sub ScopeOutsideIndexSearchesInnerRoots()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim other As Integer = index.Add(-1, "E:\x", EntryFlags.Directory, 0US, 0, 0)
        index.Add(other, "e.md", EntryFlags.None, 0US, 0, 0)
        Dim first As Integer = index.Add(-1, "D:\work\a", EntryFlags.Directory, 1US, 0, 0)
        index.Add(first, "a.md", EntryFlags.None, 1US, 0, 0)
        Dim second As Integer = index.Add(-1, "D:\work\b\c", EntryFlags.Directory, 2US, 0, 0)
        Dim deep As Integer = index.Add(second, "deep", EntryFlags.Directory, 2US, 0, 0)
        index.Add(deep, "c.md", EntryFlags.None, 2US, 0, 0)

        Dim result As NameSearchResult = NameSearcher.Search(index, SearchQuery.Parse("!zzz"), New SearchOptions With {.ScopePath = "d:\WORK\"})
        Assert.IsTrue(result.ScopeNotIndexed)
        CollectionAssert.AreEqual({"D:\work\a", "D:\work\a\a.md", "D:\work\b\c", "D:\work\b\c\deep", "D:\work\b\c\deep\c.md"},
                                  FoundWith(index, "!zzz", New SearchOptions With {.ScopePath = "d:\WORK\"}), "中のルートは、ルート自身も配下")
        CollectionAssert.AreEqual({"D:\work\b\c\deep\c.md"}, FoundWith(index, "md", New SearchOptions With {.ScopePath = "D:\work\b"}))
        For Each outside As String In {"F:\", "D:\work\a\a.md", "D:\elsewhere"}
            result = NameSearcher.Search(index, SearchQuery.Parse("!zzz"), New SearchOptions With {.ScopePath = outside})
            Assert.IsTrue(result.ScopeNotIndexed, outside)
            Assert.AreEqual(0, result.Hits.Count, outside)
        Next
        Assert.AreEqual(0, FoundWith(index, "md", New SearchOptions With {.ScopePath = "D:\work\b\c\deep\c.md"}).Length, "ファイルは範囲にならない")
    End Sub

    ''' <summary>
    ''' 範囲「このフォルダ直下」（02 §3.3、M4-02）: フォルダの直下の項目だけ（フォルダ自身と、孫より下は含めない）。直下にあるサブルートは、
    ''' フォルダ自身だけを出し、中身は出さない。範囲のフォルダが索引になければ、直下のサブルートだけ（ScopeNotIndexed は True）。
    ''' </summary>
    <TestMethod>
    Public Sub FiltersByChildrenOnly()
        Dim tree As NameIndex = CreateTree()
        Dim children As Func(Of String, SearchOptions) = Function(path) New SearchOptions With {.ScopePath = path, .ScopeChildrenOnly = True}
        CollectionAssert.AreEqual({"D:\proj\docs", "D:\proj\docs2"}, FoundWith(tree, "!zzz", children("D:\proj")))
        CollectionAssert.AreEqual({"D:\proj\docs\spec.md", "D:\proj\docs\sub"}, FoundWith(tree, "!zzz", children("d:\PROJ\docs\")))
        CollectionAssert.AreEqual({"D:\proj\docs\spec.md"}, FoundWith(tree, "md", children("D:\proj\docs")), "孫（sub\deep.md）は出さない")
        Assert.AreEqual(0, FoundWith(tree, "md", children("D:\proj")).Length)
        Dim outside As NameSearchResult = NameSearcher.Search(tree, SearchQuery.Parse("spec"), children("E:\other"))
        Assert.IsTrue(outside.ScopeNotIndexed)
        Assert.AreEqual(0, outside.Hits.Count)

        Dim index As New NameIndex(New TextNormalizer(True))
        Dim proj As Integer = index.Add(-1, "D:\proj", EntryFlags.Directory, 0US, 0, 0)
        index.Add(proj, "a.md", EntryFlags.None, 0US, 0, 0)
        Dim subFolder As Integer = index.Add(proj, "sub", EntryFlags.Directory, 0US, 0, 0)
        index.Add(subFolder, "b.md", EntryFlags.None, 0US, 0, 0)
        Dim docs As Integer = index.Add(-1, "D:\proj\docs", EntryFlags.Directory, 1US, 0, 0)
        index.Add(docs, "c.md", EntryFlags.None, 1US, 0, 0)
        Dim deep As Integer = index.Add(-1, "D:\proj\x\deep", EntryFlags.Directory, 2US, 0, 0)
        index.Add(deep, "d.md", EntryFlags.None, 2US, 0, 0)
        Dim drive As Integer = index.Add(-1, "D:\", EntryFlags.Directory, 3US, 0, 0)
        index.Add(drive, "e.md", EntryFlags.None, 3US, 0, 0)
        CollectionAssert.AreEqual({"D:\proj\a.md", "D:\proj\sub", "D:\proj\docs"}, FoundWith(index, "!zzz", children("D:\proj")),
                                  "直下のサブルートは自身だけ。孫のサブルート（x\deep）は出さない")
        CollectionAssert.AreEqual({"D:\proj", "D:\e.md"}, FoundWith(index, "!zzz", children("D:\")), "サブルートが範囲より前の番号")
        Dim notIndexed As NameSearchResult = NameSearcher.Search(index, SearchQuery.Parse("!zzz"), children("D:\proj\x"))
        Assert.IsTrue(notIndexed.ScopeNotIndexed)
        CollectionAssert.AreEqual({"D:\proj\x\deep"}, notIndexed.Hits.Select(Function(hit) index.GetFullPath(hit.EntryIndex)).ToArray(), "索引にない範囲の直下のサブルート")
        CollectionAssert.AreEqual({"D:\proj\a.md", "D:\proj\sub", "D:\proj\sub\b.md", "D:\proj\docs", "D:\proj\docs\c.md", "D:\proj\x\deep", "D:\proj\x\deep\d.md"},
                                  FoundWith(index, "!zzz", New SearchOptions With {.ScopePath = "D:\proj"}), "このフォルダ以下は今までどおり")
    End Sub

    ''' <summary>
    ''' 並列の走査（M1-71）の結果は、1 スレッドで走査したときと同じ（番号の小さい順。塊をまたぐ大きな木で、いろいろな語・範囲・モードを組み合わせる）。
    ''' </summary>
    <TestMethod>
    Public Sub ParallelScanMatchesSequential()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim random As New Random(20261206)
        Dim pieces As String() = {"a", "b", "ab", "ア", "／", "x", ".md", ".txt"}
        Dim folders As New List(Of Integer) From {index.Add(-1, "C:\", EntryFlags.Directory, 0US, 0, 0)}
        For i As Integer = 1 To ChunkedArray(Of Integer).ChunkSize * 3 + 100
            Dim name As String = pieces(random.Next(pieces.Length)) & pieces(random.Next(pieces.Length)) & i.ToString(Globalization.CultureInfo.InvariantCulture)
            Dim isFolder As Boolean = random.Next(8) = 0
            Dim added As Integer = index.Add(folders(random.Next(folders.Count)), name, If(isFolder, EntryFlags.Directory, EntryFlags.None), 0US, 0, 0)
            If isFolder Then folders.Add(added)
        Next
        Dim scope As String = index.GetFullPath(folders(folders.Count \ 3))
        Dim total As Integer = 0
        For Each query As String In {"a", "ab x", "\a", "*.md", "a\*", "!b", "ext:txt|ア", "a !x"}
            For Each options As SearchOptions In {New SearchOptions(), New SearchOptions With {.Mode = SearchMode.Markdown},
                                                  New SearchOptions With {.ScopePath = scope}, New SearchOptions With {.Mode = SearchMode.Folders, .ScopePath = "C:\"}}
                Dim parallel As String() = NameSearcher.Search(index, SearchQuery.Parse(query), options).Hits.Select(Function(hit) hit.ToString()).ToArray()
                options.MaxDegreeOfParallelism = 1
                Dim sequential As String() = NameSearcher.Search(index, SearchQuery.Parse(query), options).Hits.Select(Function(hit) hit.ToString()).ToArray()
                CollectionAssert.AreEqual(sequential, parallel, query)
                total += sequential.Length
            Next
        Next
        Assert.IsTrue(total > ChunkedArray(Of Integer).ChunkSize, "塊をまたいで一致がある")
    End Sub

    ''' <summary>正しくない正規表現（M3-32）は例外。取り消し。</summary>
    <TestMethod>
    Public Sub RejectsInvalidPatternsAndHonorsCancellation()
        Dim index As NameIndex = CreateIndex()
        For Each query As String In {"re:(spec", "spec !re:[a"}
            Assert.ThrowsExactly(Of SearchPatternException)(Function() NameSearcher.Search(index, SearchQuery.Parse(query)), query)
        Next
        Using source As New CancellationTokenSource()
            source.Cancel()
            Assert.ThrowsExactly(Of OperationCanceledException)(Function() NameSearcher.Search(index, SearchQuery.Parse("spec"), cancellationToken:=source.Token))
            ' 下ごしらえ（パスを含む語・パスのワイルドカード・範囲）を並列に行うときも、包まずに投げる
            Dim scoped As New SearchOptions With {.ScopePath = "D:\docs"}
            For Each query As String In {"\docs \spec", "docs\*.md", "spec"}
                Assert.ThrowsExactly(Of OperationCanceledException)(Function() NameSearcher.Search(index, SearchQuery.Parse(query), scoped, source.Token), query)
            Next
        End Using
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() NameSearcher.Search(Nothing, SearchQuery.Parse("a")))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() NameSearcher.Search(index, Nothing))
    End Sub

End Class
