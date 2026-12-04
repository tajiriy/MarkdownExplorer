Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>検索結果の表示用の行と、一致箇所の強調（02 §3.8、M1-85）。</summary>
<TestClass>
Public Class SearchResultRowsTests

    Private Shared ReadOnly Normalizer As New TextNormalizer(True)

    ''' <summary>強調する範囲を「始まり:長さ」で並べる。</summary>
    Private Shared Function Ranges(query As String, text As String, Optional isFile As Boolean = True) As String()
        Return New MatchHighlighter(SearchQuery.Parse(query), Normalizer).Highlight(text, isFile).
            Select(Function(range) range.Start.ToString(Globalization.CultureInfo.InvariantCulture) & ":" & range.Length.ToString(Globalization.CultureInfo.InvariantCulture)).ToArray()
    End Function

    ''' <summary>名前の語の現れる所をすべて、照合と同じ正規化で探し、元の表記の位置で返す。重なる・接する範囲はつなぐ。</summary>
    <TestMethod>
    Public Sub HighlightsNameTermsInOriginalText()
        CollectionAssert.AreEqual({"0:4"}, Ranges("spec", "Spec-old.md"), "大文字小文字を区別しない")
        CollectionAssert.AreEqual({"0:4", "5:4"}, Ranges("spec", "spec_SPEC.md"), "すべての現れる所")
        CollectionAssert.AreEqual({"0:4"}, Ranges("ｓｐｅｃ", "spec.md"), "全角の語")
        CollectionAssert.AreEqual({"0:3"}, Ranges("どきゅ", "ドキュメント.md"), "ひらがなとカタカナ")
        CollectionAssert.AreEqual({"0:4"}, Ranges("ドキュ", "ﾄﾞｷｭﾒﾝﾄ.md"), "半角カナ（濁点の分も含めて元の表記に戻す）")
        CollectionAssert.AreEqual({"0:4"}, Ranges("spe pec", "spec.md"), "重なる範囲はつなぐ")
        CollectionAssert.AreEqual({"0:4"}, Ranges("zzz|spec", "spec.md"), "OR の中の名前の語")
    End Sub

    ''' <summary>ext: の拡張子は、ファイルの名前の末尾だけを強調する（フォルダは強調しない）。除外の語・パスを含む語・ワイルドカードは強調しない。</summary>
    <TestMethod>
    Public Sub HighlightsExtensionsButNotOtherTerms()
        CollectionAssert.AreEqual({"6:3"}, Ranges("ext:md", "readme.md"))
        CollectionAssert.AreEqual({"0:9"}, Ranges("readme ext:md", "readme.md"), "接する範囲はつなぐ")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), Ranges("ext:md", "notes.md", isFile:=False), "フォルダ")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), Ranges("!spec", "spec.md"), "除外の語")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), Ranges("docs\spec", "spec.md"), "パスを含む語")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), Ranges("sp*", "spec.md"), "ワイルドカード")
        Assert.IsFalse(New MatchHighlighter(SearchQuery.Parse("*.md ext:md"), Normalizer).HasNameTerms)
    End Sub

    ''' <summary>
    ''' 行は並べた順（Top の順）。名前・場所・大きさ・更新日時を持つ。ルートのフォルダは、ルートのパスの最後の部分を名前、その前を場所にする
    ''' （ドライブの直下は場所なし）。ピンの別名に語が一致すれば、別名と、その中の一致箇所を添える。
    ''' </summary>
    <TestMethod>
    Public Sub CreatesRowsWithRootNamesAndAliases()
        Dim folder As String = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(folder)
        Try
            Dim index As New NameIndex(Normalizer)
            Dim drive As Integer = index.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
            Dim docs As Integer = index.Add(drive, "docs", EntryFlags.Directory, 0US, 0, 0)
            Dim written As New DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc)
            index.Add(docs, "Spec-old.md", EntryFlags.None, 0US, 1234, written.ToFileTimeUtc())
            Dim subRoot As Integer = index.Add(-1, "E:\proj\specs", EntryFlags.Directory, 1US, 0, 0)
            index.Add(subRoot, "readme.txt", EntryFlags.None, 1US, 1, 0)
            Dim database As New AppDatabase(IO.Path.Combine(folder, "app.db"))
            database.Initialize()
            Dim now As New DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc)
            Dim pins As New PinStore(database, Function() now)
            Dim pin As Pin = pins.AddPin("E:\proj\specs\readme.txt", False)
            pins.SetAlias(pin.Id, "仕様の入口")
            Dim snapshot As QuickAccessSnapshot = New QuickAccessRanking(New UsageStore(database, clock:=Function() now), pins, Function() now).GetSnapshot()

            Dim query As SearchQuery = SearchQuery.Parse("spec|仕様")
            Dim result As NameSearchResult = NameSearcher.Search(index, query, New SearchOptions With {.QuickAccess = snapshot})
            Dim rows As List(Of SearchResultRow) = SearchResultRows.Create(index, result, query, snapshot)
            Assert.AreEqual(result.Top.Count, rows.Count)
            Dim file As SearchResultRow = rows.Single(Function(row) row.Name = "Spec-old.md")
            Assert.AreEqual("D:\docs\Spec-old.md", file.FullPath)
            Assert.AreEqual("D:\docs", file.Location)
            Assert.AreEqual(1234L, file.Size)
            Assert.AreEqual(written, file.LastWriteTimeUtc)
            Assert.IsFalse(file.IsFolder)
            Assert.AreEqual(1, file.NameHighlights.Count)
            Assert.IsNull(file.Alias)
            Dim root As SearchResultRow = rows.Single(Function(row) row.FullPath = "E:\proj\specs")
            Assert.AreEqual("specs", root.Name)
            Assert.AreEqual("E:\proj", root.Location)
            Assert.IsTrue(root.IsFolder)
            Dim aliased As SearchResultRow = rows.Single(Function(row) row.Name = "readme.txt")
            Assert.AreEqual("仕様の入口", aliased.Alias)
            Assert.AreEqual(0, aliased.AliasHighlights(0).Start)
            Assert.AreEqual(2, aliased.AliasHighlights(0).Length)
            Assert.AreEqual(0, aliased.NameHighlights.Count)
            Assert.AreEqual("readme.txt", rows(0).Name, "ピンはグループ 1 で先頭（並べた順のまま）")

            Dim driveRow As SearchResultRow = SearchResultRows.Create(index, NameSearcher.Search(index, SearchQuery.Parse("d:")), SearchQuery.Parse("d:")).Single()
            Assert.AreEqual("D:\", driveRow.Name)
            Assert.AreEqual("", driveRow.Location)
            Dim docsRow As SearchResultRow = SearchResultRows.Create(index, NameSearcher.Search(index, SearchQuery.Parse("docs")), SearchQuery.Parse("docs")).Single()
            Assert.AreEqual("D:\", docsRow.Location)
            ' 壊れた更新日時（DateTime で表せない値）は「分からない」にする（検索全体を失敗させない）
            index.Add(docs, "broken.txt", EntryFlags.None, 0US, 1, Long.MaxValue)
            Dim brokenRow As SearchResultRow = SearchResultRows.Create(index, NameSearcher.Search(index, SearchQuery.Parse("broken")), SearchQuery.Parse("broken")).Single()
            Assert.AreEqual(DateTime.MinValue, brokenRow.LastWriteTimeUtc)
            Assert.AreEqual("D:\docs", brokenRow.Location)
        Finally
            IO.Directory.Delete(folder, True)
        End Try
    End Sub

    ''' <summary>未接続のルートの項目は RootUnavailable（グレー表示。大きさ・更新日時は索引のもの。02 §2.7、M1-90）。検索結果も候補も同じ。</summary>
    <TestMethod>
    Public Sub MarksRowsOfUnavailableRoots()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim local As Integer = index.Add(-1, "D:\work", EntryFlags.Directory, 1US, 0, 0)
        index.Add(local, "plan.md", EntryFlags.None, 1US, 10, 0)
        Dim nas As Integer = index.Add(-1, "\\nas\share", EntryFlags.Directory, 2US, 0, 0)
        index.Add(nas, "plan.txt", EntryFlags.None, 2US, 20, New DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc())
        Dim query As SearchQuery = SearchQuery.Parse("plan")
        Dim unavailable As New HashSet(Of UShort) From {2US}
        Dim rows As List(Of SearchResultRow) = SearchResultRows.Create(index, NameSearcher.Search(index, query), query, unavailableRoots:=unavailable)
        Assert.AreEqual(SearchRowStatus.Normal, rows.Single(Function(row) row.Name = "plan.md").Status)
        Dim offline As SearchResultRow = rows.Single(Function(row) row.Name = "plan.txt")
        Assert.AreEqual(SearchRowStatus.RootUnavailable, offline.Status)
        Assert.AreEqual(20L, offline.Size)
        Assert.AreEqual(New DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc), offline.LastWriteTimeUtc)
        Assert.IsTrue(SearchResultRows.Create(index, NameSearcher.Search(index, query), query).All(Function(row) row.Status = SearchRowStatus.Normal), "渡さなければ Normal")

        Dim candidates As CandidatePath() = {New CandidatePath("\\nas\share\plan.txt", False, CandidateSection.Recent),
                                             New CandidatePath("D:\work\plan.md", False, CandidateSection.Recent),
                                             New CandidatePath("E:\outside.md", False, CandidateSection.Recent)}
        ' 索引にない候補（ルートの番号は 0）は、0 番のルートが未接続でも NotIndexed のまま（有無は呼び出し側が確かめる）
        unavailable.Add(0US)
        Dim candidateRows As List(Of SearchResultRow) = SearchResultRows.FromCandidates(index, candidates, unavailable)
        Assert.AreEqual(SearchRowStatus.RootUnavailable, candidateRows(0).Status)
        Assert.AreEqual(SearchRowStatus.Normal, candidateRows(1).Status)
        Assert.AreEqual(SearchRowStatus.NotIndexed, candidateRows(2).Status)
    End Sub

    ''' <summary>
    ''' 行のアイコンのキー（M1 のレビュー。04 §9）: ファイルごとのアイコン（実行ファイル・ショートカットなど）を取るのは、確かめた行で、クラウドのみでないものだけ。
    ''' 確かめていない・見つからない・つながらない行と、クラウドのみの項目は、拡張子のアイコンにする（ファイルに触れない）。確かめた行は、読んだ属性を持つ。
    ''' </summary>
    <TestMethod>
    Public Sub ChoosesIconKeyWithoutTouchingUncheckedOrCloudOnlyFiles()
        Dim local As New FileEntry("Tool.lnk", IO.FileAttributes.Archive, 10, New DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc))
        Dim checkedRow As SearchResultRow = SearchResultRow.ForEntry("C:\work\Tool.lnk", local)
        Assert.IsNull(checkedRow.ShellIconKey, "確かめた、ローカルにあるショートカットは、ファイルごとのアイコン")
        Assert.AreEqual(10L, checkedRow.Size)
        Assert.AreEqual("C:\work", checkedRow.Location)
        Dim cloudOnly As New FileEntry("Tool.lnk", CType(&H400000 Or IO.FileAttributes.Archive, IO.FileAttributes), 10, DateTime.MinValue)
        Dim cloudRow As SearchResultRow = SearchResultRow.ForEntry("C:\OneDrive\Tool.lnk", cloudOnly)
        Assert.IsTrue((cloudRow.Flags And EntryFlags.CloudOnly) <> 0)
        Assert.AreEqual(".lnk", cloudRow.ShellIconKey)
        For Each status As SearchRowStatus In {SearchRowStatus.NotIndexed, SearchRowStatus.Missing, SearchRowStatus.Unavailable, SearchRowStatus.RootUnavailable}
            Assert.AreEqual(".lnk", SearchResultRow.ForPath("\\nas\share\Tool.lnk", False, status).ShellIconKey, status.ToString())
        Next
        Assert.AreEqual(IconKey.Folder, SearchResultRow.ForPath("D:\docs", True, SearchRowStatus.NotIndexed).ShellIconKey)
        Assert.AreEqual(".md", SearchResultRow.ForPath("D:\a.md", False, SearchRowStatus.Normal).ShellIconKey)
    End Sub

    ''' <summary>
    ''' 名前を変えた項目の行と、その配下の行を付け替える（M3-16）。名前・場所は新しいパスから作り、属性・大きさ・文書の番号は引き継ぐ。名前が前方一致する
    ''' だけの行・見出しは、同じものを残す。当てはまる行がなければ Nothing。
    ''' </summary>
    <TestMethod>
    Public Sub RelocatesRenamedRowsAndDescendants()
        Dim header As SearchResultRow = SearchResultRow.Header("よく使う")
        Dim folder As SearchResultRow = SearchResultRow.ForPath("C:\docs\old", True, SearchRowStatus.Normal)
        Dim child As SearchResultRow = SearchResultRow.ForPath("C:\docs\old\a.md", False, SearchRowStatus.Normal, 120)
        child.DocumentId = 7
        Dim similar As SearchResultRow = SearchResultRow.ForPath("C:\docs\older.md", False, SearchRowStatus.Normal)
        Dim rows As New List(Of SearchResultRow) From {header, folder, child, similar}
        Dim moved As List(Of SearchResultRow) = SearchResultRows.Relocate(rows, "c:\docs\OLD\", "C:\docs\new")
        Assert.AreEqual(4, moved.Count)
        Assert.AreSame(header, moved(0))
        Assert.AreEqual("C:\docs\new", moved(1).FullPath)
        Assert.AreEqual("new", moved(1).Name)
        Assert.AreEqual("C:\docs", moved(1).Location)
        Assert.IsTrue(moved(1).IsFolder)
        Assert.AreEqual("C:\docs\new\a.md", moved(2).FullPath)
        Assert.AreEqual("C:\docs\new", moved(2).Location)
        Assert.AreEqual(120L, moved(2).Size)
        Assert.AreEqual(7L, moved(2).DocumentId)
        Assert.AreSame(similar, moved(3))
        Assert.IsNull(SearchResultRows.Relocate(rows, "C:\docs\none", "C:\docs\x"))
        Assert.ThrowsExactly(Of InvalidOperationException)(Function() header.WithPath("C:\x"))
    End Sub

End Class
