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
        Return NameSearcher.Search(index, SearchQuery.Parse(query)).Select(Function(hit) index.GetName(hit.EntryIndex) & ":" & hit.Quality.ToString()).ToArray()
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
        Dim hits As List(Of SearchHit) = NameSearcher.Search(index, SearchQuery.Parse("txt"))
        Assert.AreEqual(count, hits.Count)
        Assert.IsTrue(hits.Select(Function(hit) hit.EntryIndex).SequenceEqual(Enumerable.Range(1, count)))
        Dim last As SearchHit = NameSearcher.Search(index, SearchQuery.Parse("file_" & count.ToString("D5", Globalization.CultureInfo.InvariantCulture))).Single()
        Assert.AreEqual(count, last.EntryIndex)
        Assert.AreEqual(MatchQuality.Exact, last.Quality)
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
        Dim hits As List(Of SearchHit) = NameSearcher.Search(index, SearchQuery.Parse(query))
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
        Dim normalizer As New TextNormalizer(True)
        Dim index As New NameIndex(normalizer)
        Dim random As New Random(20261203)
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
        Dim fullPaths As New Dictionary(Of Integer, String)()
        For i As Integer = 0 To index.Count - 1
            If Not index.IsDeleted(i) Then fullPaths.Add(i, normalizer.Normalize(index.GetFullPath(i)))
        Next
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
            Dim actual As Integer() = NameSearcher.Search(index, query).Select(Function(hit) hit.EntryIndex).ToArray()
            Dim differences As String = String.Join(" / ", expected.Except(actual).Select(Function(i) "漏れ " & index.GetFullPath(i)).
                Concat(actual.Except(expected).Select(Function(i) "余分 " & index.GetFullPath(i))))
            CollectionAssert.AreEqual(expected, actual, term & ": " & differences)
        Next
    End Sub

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

    ''' <summary>まだ扱えない種類の語（ワイルドカード・ext:・re:・除外。M1-67〜M1-69）は例外。取り消し。</summary>
    <TestMethod>
    Public Sub RejectsUnsupportedTermsAndHonorsCancellation()
        Dim index As NameIndex = CreateIndex()
        For Each query As String In {"*.md", "ext:md", "re:^spec", "spec !old", "!docs\spec"}
            Assert.ThrowsExactly(Of NotSupportedException)(Function() NameSearcher.Search(index, SearchQuery.Parse(query)), query)
        Next
        Using source As New CancellationTokenSource()
            source.Cancel()
            Assert.ThrowsExactly(Of OperationCanceledException)(Function() NameSearcher.Search(index, SearchQuery.Parse("spec"), source.Token))
        End Using
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() NameSearcher.Search(Nothing, SearchQuery.Parse("a")))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() NameSearcher.Search(index, Nothing))
    End Sub

End Class
