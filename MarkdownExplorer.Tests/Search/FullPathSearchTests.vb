Imports System.Threading
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' フルパス照合（02 §3.4 の「フルパス」ボタン、07 §1 #49。M3-32a）: すべての語を、ワイルドカード・正規表現も含めてフルパスに当てる。ピンの別名とあいまい一致は
''' 使わない。
''' </summary>
<TestClass>
Public Class FullPathSearchTests

    Private _folder As String
    Private _pins As PinStore
    Private _ranking As QuickAccessRanking
    Private _store As IndexStore

    Private Shared ReadOnly Paths As String() = {
        "D:\docs\", "D:\docs\spec.md", "D:\docs\notes.txt", "D:\docs\readme-files\", "D:\docs\readme-files\a.png", "D:\docs\readme.md",
        "D:\work\Report\", "D:\work\Report\2026.xlsx", "D:\work\memo.md", "D:\archive\old-docs\b.md"}

    <TestInitialize>
    Public Sub CreateStores()
        _folder = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(_folder)
        Dim database As New AppDatabase(IO.Path.Combine(_folder, "app.db"))
        database.Initialize()
        Dim now As New DateTime(2026, 12, 4, 0, 0, 0, DateTimeKind.Utc)
        Dim usage As New UsageStore(database, clock:=Function() now)
        _pins = New PinStore(database, Function() now)
        _ranking = New QuickAccessRanking(usage, _pins, Function() now)
        Dim index As New NameIndex(New TextNormalizer(True))
        index.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
        For Each path As String In Paths
            Dim isFolder As Boolean = path.EndsWith("\", StringComparison.Ordinal)
            Dim parts As String() = path.Substring(3).TrimEnd("\"c).Split("\"c)
            Dim parent As Integer = 0
            For i As Integer = 0 To parts.Length - 1
                Dim last As Boolean = i = parts.Length - 1
                Dim found As Integer = index.Find(parent, parts(i))
                If found < 0 Then found = index.Add(parent, parts(i), If(last AndAlso Not isFolder, EntryFlags.None, EntryFlags.Directory), 0US, 0, 0)
                parent = found
            Next
        Next
        _store = New IndexStore(index)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        _store.Dispose()
        If IO.Directory.Exists(_folder) Then IO.Directory.Delete(_folder, True)
    End Sub

    Private Function Options(Optional fullPath As Boolean = True, Optional fuzzy As Boolean = False) As SearchOptions
        Return New SearchOptions With {.FullPath = fullPath, .Fuzzy = fuzzy, .QuickAccess = _ranking.GetSnapshot()}
    End Function

    ''' <summary>一致した項目のフルパス（番号の小さい順）。</summary>
    Private Function Found(query As String, Optional options As SearchOptions = Nothing) As String()
        Dim used As SearchOptions = If(options, Me.Options())
        Return _store.Read(Function(index As NameIndex) NameSearcher.Search(index, SearchQuery.Parse(query), used).Hits.
            Select(Function(hit) index.GetFullPath(hit.EntryIndex)).ToArray())
    End Function

    ''' <summary>名前の語は、フルパスへの部分一致（フォルダの中のすべてにも一致する）。OFF なら名前だけ。</summary>
    <TestMethod>
    Public Sub MatchesNameTermsAgainstFullPath()
        CollectionAssert.AreEqual({"D:\docs", "D:\docs\spec.md", "D:\docs\notes.txt", "D:\docs\readme-files", "D:\docs\readme-files\a.png", "D:\docs\readme.md",
                                   "D:\archive\old-docs", "D:\archive\old-docs\b.md"}, Found("docs"))
        CollectionAssert.AreEqual({"D:\docs", "D:\archive\old-docs"}, Found("docs", Options(fullPath:=False)), "OFF なら名前だけ")
        CollectionAssert.AreEqual({"D:\work\Report\2026.xlsx"}, Found("report 2026"), "AND の語は、どちらもフルパスに")
        CollectionAssert.AreEqual({"D:\docs\spec.md", "D:\docs\readme.md", "D:\work\memo.md"}, Found("md !archive"), "除外はふだんどおりフルパスに")
    End Sub

    ''' <summary>
    ''' 区切り文字を含まないワイルドカードは、区切り文字の直後から末尾までの部分のどれか（またはフルパス全体）に当て、<c>*</c>・<c>?</c> は区切り文字にも一致する
    ''' （07 §1 #49 の例: readme* は、名前が readme で始まる項目と、readme で始まるフォルダの中のすべて）。区切り文字を含むワイルドカードは、ふだんと同じ。
    ''' </summary>
    <TestMethod>
    Public Sub MatchesWildcardsAgainstAnySuffix()
        CollectionAssert.AreEqual({"D:\docs\readme-files", "D:\docs\readme-files\a.png", "D:\docs\readme.md"}, Found("readme*"))
        CollectionAssert.AreEqual({"D:\docs\readme-files", "D:\docs\readme.md"}, Found("readme*", Options(fullPath:=False)), "OFF なら名前全体")
        CollectionAssert.AreEqual({"D:\docs\spec.md", "D:\docs\readme.md", "D:\work\memo.md", "D:\archive\old-docs\b.md"}, Found("*.md"))
        CollectionAssert.AreEqual({"D:\work\Report", "D:\work\Report\2026.xlsx"}, Found("?eport*"), "? も区切り文字の直後から")
        CollectionAssert.AreEqual({"D:\docs\spec.md", "D:\docs\readme.md"}, Found("docs\*.md"), "区切り文字を含むパターンはふだんと同じ（* は区切り文字に一致しない）")
        CollectionAssert.AreEqual({"D:\docs\readme-files\a.png"}, Found("docs*.png"), "* は区切り文字にも一致する")
    End Sub

    ''' <summary>正規表現は、表示用のフルパス（元の表記）に当てる。必ず含まれる文字列での絞り込みの有無で、一致は変わらない。</summary>
    <TestMethod>
    Public Sub MatchesRegexAgainstDisplayFullPath()
        CollectionAssert.AreEqual({"D:\work\Report\2026.xlsx"}, Found("re:\\report\\\d+\."))
        CollectionAssert.AreEqual(Array.Empty(Of String)(), Found("re:\\report\\\d+\.", Options(fullPath:=False)), "OFF なら名前だけ（区切り文字はない）")
        CollectionAssert.AreEqual({"D:\docs\readme-files\a.png"}, Found("re:^D:\\docs\\readme.*\.png$"))
        CollectionAssert.AreEqual({"D:\docs", "D:\docs\spec.md", "D:\docs\notes.txt", "D:\docs\readme-files", "D:\docs\readme-files\a.png", "D:\docs\readme.md"},
                                  Found("re:^d:\\docs"), "大文字小文字を区別しない")
        ' 絞り込みなしで、すべての項目の表示用のフルパスに当てた結果と同じ
        For Each pattern As String In {"docs", "docs\\read", "s\\r", "report", "^d:\\[a-z]+$", "\.md$", "work\\memo", "old-docs\\b", "D:\\$"}
            Dim regex As New Text.RegularExpressions.Regex(pattern, Text.RegularExpressions.RegexOptions.IgnoreCase Or Text.RegularExpressions.RegexOptions.CultureInvariant)
            Dim expected As String() = _store.Read(Function(index As NameIndex) Enumerable.Range(0, index.Count).Select(Function(entry) index.GetFullPath(entry)).
                Where(Function(path) regex.IsMatch(path)).OrderBy(Function(path) path, StringComparer.Ordinal).ToArray())
            Dim actual As String() = Found("""re:" & pattern & """").OrderBy(Function(path) path, StringComparer.Ordinal).ToArray()
            CollectionAssert.AreEqual(expected, actual, pattern)
        Next
    End Sub

    ''' <summary>フルパス照合では、ピンの別名とあいまい一致を使わない（どちらも名前に当てるもの）。</summary>
    <TestMethod>
    Public Sub IgnoresAliasesAndFuzzy()
        Dim pin As Pin = _pins.AddPin("D:\work\memo.md", False)
        Assert.IsTrue(_pins.SetAlias(pin.Id, "xyzproject"))
        CollectionAssert.AreEqual({"D:\work\memo.md"}, Found("xyzpro", Options(fullPath:=False)), "OFF なら別名に当てる")
        Assert.AreEqual(0, Found("xyzpro").Length, "フルパス照合では別名を見ない")
        CollectionAssert.Contains(Found("spcmd", Options(fullPath:=False, fuzzy:=True)), "D:\docs\spec.md", "OFF ならあいまい一致")
        Assert.AreEqual(0, Found("spcmd", Options(fuzzy:=True)).Length, "フルパス照合では、あいまい一致を試さない")
    End Sub

    ''' <summary>インクリメンタル最適化: フルパス照合の ON／OFF が同じときだけ、前回のヒットから絞り込む。</summary>
    <TestMethod>
    Public Sub RefinesOnlyWithSameFullPathMode()
        Dim firstQuery As SearchQuery = SearchQuery.Parse("doc")
        For Each pair As Boolean() In {New Boolean() {True, True}, New Boolean() {False, True}, New Boolean() {True, False}}
            Dim first As SearchOptions = Options(fullPath:=pair(0))
            Dim second As SearchOptions = Options(fullPath:=pair(1))
            Dim previous As PreviousSearch = _store.Read(
                Function(index As NameIndex) PreviousSearch.Create(_store, _store.Version, index, firstQuery, first, NameSearcher.Search(index, firstQuery, first)))
            Dim query As SearchQuery = SearchQuery.Parse("docs")
            Dim refinable As Boolean = _store.Read(Function(index As NameIndex) previous.CanRefine(_store, _store.Version, index, query, second))
            Assert.AreEqual(pair(0) = pair(1), refinable, pair(0).ToString() & " → " & pair(1).ToString())
        Next
    End Sub

    ''' <summary>paths（末尾が \ ならフォルダ。ルートのパスで始まる）の索引。roots はルート（D:\ や \\nas\share）。</summary>
    Private Shared Function BuildIndex(roots As String(), paths As String()) As NameIndex
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim rootEntries As New Dictionary(Of String, Integer)()
        For Each root As String In roots
            rootEntries(root) = index.Add(-1, root, EntryFlags.Directory, 0US, 0, 0)
        Next
        For Each path As String In paths
            Dim root As String = roots.First(Function(candidate) path.StartsWith(candidate, StringComparison.OrdinalIgnoreCase))
            Dim isFolder As Boolean = path.EndsWith("\", StringComparison.Ordinal)
            Dim parts As String() = path.Substring(root.Length).Trim("\"c).Split("\"c)
            Dim parent As Integer = rootEntries(root)
            For i As Integer = 0 To parts.Length - 1
                Dim last As Boolean = i = parts.Length - 1
                Dim found As Integer = index.Find(parent, parts(i))
                If found < 0 Then found = index.Add(parent, parts(i), If(last AndAlso Not isFolder, EntryFlags.None, EntryFlags.Directory), 0US, 0, 0)
                parent = found
            Next
        Next
        Return index
    End Function

    Private Shared Function FoundIn(index As NameIndex, query As String, Optional scope As String = Nothing) As String()
        Return NameSearcher.Search(index, SearchQuery.Parse(query), New SearchOptions With {.FullPath = True, .ScopePath = scope}).Hits.
            Select(Function(hit) index.GetFullPath(hit.EntryIndex)).ToArray()
    End Function

    ''' <summary>
    ''' 経路ごと: OR、除外のワイルドカード・正規表現（除外でないときと同じくフルパスに当てて否定する）、<c>ext:</c>（ふだんどおり名前の末尾）、範囲、UNC のルート、
    ''' 必ず含まれる文字列が 32 個を超える正規表現（32 個までで絞り、残りは正規表現が確かめる）。
    ''' </summary>
    <TestMethod>
    Public Sub CombinesWithOtherTermsAndRoots()
        CollectionAssert.AreEqual({"D:\docs\spec.md", "D:\work\memo.md"}, Found("spec|memo"))
        CollectionAssert.AreEqual({"D:\docs\readme.md"}, Found("readme* ext:md"))
        Dim index As NameIndex = BuildIndex({"D:\", "\\nas\share"},
            {"D:\docs\~$spec.docx", "D:\docs\spec.docx", "D:\~$temp\a.txt", "\\nas\share\docs\b.md", "\\nas\share\other\c.md",
             "D:\abcdefghijklmnopqrstuvwxyz0123456789\x.txt"})
        CollectionAssert.AreEqual({"D:\docs\spec.docx"}, FoundIn(index, "docx !~$*"), "除外のワイルドカードも、フルパスの末尾の部分に当てて否定する")
        CollectionAssert.AreEqual({"\\nas\share", "\\nas\share\other", "\\nas\share\other\c.md"}, FoundIn(index, "\\nas !re:docs"), "除外の正規表現も、フルパスに当てて否定する")
        CollectionAssert.AreEqual({"\\nas\share\docs\b.md"}, FoundIn(index, "re:^\\\\nas\\share\\docs\\.+\.md$"), "UNC のルートの下の表示用のフルパス")
        CollectionAssert.AreEqual({"D:\docs\~$spec.docx", "D:\docs\spec.docx"}, FoundIn(index, "spec", "D:\docs"), "範囲")
        Dim many As String = String.Join(".*","abcdefghijklmnopqrstuvwxyz0123456789".Select(Function(c) c.ToString()))
        Assert.IsTrue(RegexPattern.ExtractLiterals(many).Length > 32)
        CollectionAssert.AreEqual({"D:\abcdefghijklmnopqrstuvwxyz0123456789", "D:\abcdefghijklmnopqrstuvwxyz0123456789\x.txt"}, FoundIn(index, """re:" & many & """"),
                                  "必ず含まれる文字列が 32 個を超えても、一致を落とさない")
        Assert.AreEqual(0, FoundIn(index, """re:" & many & "!""").Length)
    End Sub

    ''' <summary>フルパス照合の結果の行には、ピンの別名を添えない（別名は照合に使っていないため。M3-33a）。</summary>
    <TestMethod>
    Public Sub RowsDoNotShowAliasesInFullPathMode()
        Dim pin As Pin = _pins.AddPin("D:\work\memo.md", False)
        Assert.IsTrue(_pins.SetAlias(pin.Id, "memo-alias"))
        Dim query As SearchQuery = SearchQuery.Parse("memo")
        Dim options As SearchOptions = Me.Options()
        Dim aliases As String() = _store.Read(
            Function(index As NameIndex)
                Dim result As NameSearchResult = NameSearcher.Search(index, query, options)
                Dim withFlag As SearchResultRow = SearchResultRows.Create(index, result, query, options.QuickAccess, fullPathMode:=True).Single()
                Dim withoutFlag As SearchResultRow = SearchResultRows.Create(index, result, query, options.QuickAccess).Single()
                Return {withFlag.Alias, withoutFlag.Alias}
            End Function)
        Assert.IsNull(aliases(0), "フルパス照合では別名を添えない")
        Assert.AreEqual("memo-alias", aliases(1), "ふだんは、語が一致した別名を添える")
    End Sub

End Class
