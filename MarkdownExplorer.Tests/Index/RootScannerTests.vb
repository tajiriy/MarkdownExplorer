Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class RootScannerTests

    Private Const RootFolder As String = "C:\data"

    ''' <summary>ルールの効き方を見るための木（ルート C:\data）。</summary>
    Private Shared Function CreateTree() As FakeDirectoryEnumerator
        Return New FakeDirectoryEnumerator().
            AddFile("C:\data\docs\readme.md", 10).
            AddFile("C:\data\docs\sub\a.md", 20).
            AddFile("C:\data\node_modules\pkg\index.js", 30).
            AddFile("C:\data\~$temp.docx", 40).
            AddFolder("C:\data\.git", FileAttributes.Hidden).
            AddFile("C:\data\.git\HEAD", 1).
            AddFolder("C:\data\secret", FileAttributes.Hidden).
            AddFile("C:\data\secret\x.md", 1).
            AddFile("C:\data\hidden.txt", 1, FileAttributes.Hidden).
            AddFolder("C:\data\link", FileAttributes.ReparsePoint).
            AddFile("C:\data\link\inner.md", 1)
    End Function

    Private Shared Function CreateRules(ParamArray extra As ExclusionRule()) As RuleSet
        Dim rules As New List(Of ExclusionRule) From {
            New ExclusionRule(ExclusionKind.ExcludeContents, "node_modules"),
            New ExclusionRule(ExclusionKind.ExcludeContents, ".git"),
            New ExclusionRule(ExclusionKind.Exclude, "~$*")}
        rules.AddRange(extra)
        Return RuleSet.Compile(rules)
    End Function

    ''' <summary>どのフォルダを列挙しても、同じ項目を返す。</summary>
    Private NotInheritable Class FixedEnumerator
        Implements IDirectoryEnumerator

        Private ReadOnly _entries As FileEntry()

        Public Sub New(ParamArray entries As FileEntry())
            _entries = entries
        End Sub

        Public Function Enumerate(path As String, cancellationToken As CancellationToken) As IEnumerable(Of FileEntry) Implements IDirectoryEnumerator.Enumerate
            Return _entries
        End Function

    End Class

    Private Shared Function CreateStore() As IndexStore
        Return New IndexStore(New NameIndex(New TextNormalizer(True)))
    End Function

    Private Shared Function Paths(store As IndexStore) As String()
        Return store.Read(Function(index) Enumerable.Range(0, index.Count).Select(Function(i) index.GetFullPath(i)).OrderBy(Function(path) path, StringComparer.Ordinal).ToArray())
    End Function

    ''' <summary>
    ''' ルールを当てながらスキャンする（04 §4.3、M1-43）。中身を除外したフォルダ・隠しで名前のルールがあるフォルダは、フォルダ自体だけ。
    ''' ルールのない隠しの項目は入れず、再解析ポイントには降りない。
    ''' </summary>
    <TestMethod>
    Public Sub ScansTreeApplyingRules()
        Using store As IndexStore = CreateStore()
            Dim root As IndexRoot = IndexRoot.Create(RootFolder, RootKind.Folder)
            Dim result As RootScanResult = New RootScanner(CreateTree(), CreateRules()).Scan(store, root, RootFolder, 7US, CancellationToken.None)
            Assert.IsTrue(result.RootAvailable)
            CollectionAssert.AreEqual({"C:\data", "C:\data\.git", "C:\data\docs", "C:\data\docs\readme.md", "C:\data\docs\sub", "C:\data\docs\sub\a.md", "C:\data\link", "C:\data\node_modules"}, Paths(store))
            Assert.AreEqual(8, result.EntryCount)
            Assert.AreEqual(3, result.FolderCount, "ルート・docs・sub だけを列挙した")
            Assert.AreEqual(0, result.SkippedFolders)
            store.Read(
                Function(index)
                    Assert.AreEqual(EntryFlags.Directory Or EntryFlags.Hidden, index.GetFlags(index.FindPath("C:\data\.git")))
                    Assert.AreEqual(EntryFlags.Directory Or EntryFlags.ReparsePoint, index.GetFlags(index.FindPath("C:\data\link")))
                    Dim readme As Integer = index.FindPath("C:\data\docs\readme.md")
                    Assert.AreEqual(10L, index.GetSize(readme))
                    Assert.AreEqual(New DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc(), index.GetLastWriteTime(readme))
                    Assert.IsTrue(Enumerable.Range(0, index.Count).All(Function(i) index.GetRootId(i) = 7US))
                    Return 0
                End Function)
        End Using
    End Sub

    ''' <summary>隠しを含めるルートでは、隠しの項目も入れて降りる。最大階層はルートの直下を 1 と数える。</summary>
    <TestMethod>
    Public Sub HonorsIncludeHiddenAndMaxDepth()
        Using store As IndexStore = CreateStore()
            Dim root As IndexRoot = IndexRoot.Create(RootFolder, RootKind.Folder)
            root.IncludeHidden = True
            Dim scanner As New RootScanner(CreateTree(), CreateRules())
            scanner.Scan(store, root, RootFolder, 0US, CancellationToken.None)
            Dim all As String() = Paths(store)
            CollectionAssert.Contains(all, "C:\data\secret\x.md")
            CollectionAssert.Contains(all, "C:\data\hidden.txt")
        End Using
        Using store As IndexStore = CreateStore()
            Dim root As IndexRoot = IndexRoot.Create(RootFolder, RootKind.Folder)
            root.MaxDepth = 1
            Dim result As RootScanResult = New RootScanner(CreateTree(), CreateRules()).Scan(store, root, RootFolder, 0US, CancellationToken.None)
            CollectionAssert.AreEqual({"C:\data", "C:\data\.git", "C:\data\docs", "C:\data\link", "C:\data\node_modules"}, Paths(store))
            Assert.AreEqual(1, result.FolderCount)
        End Using
    End Sub

    ''' <summary>除外したフォルダの中の例外へは、経路だけ降りる（M1-32 とのつながり）。ルートそのものにはルールを当てない。</summary>
    <TestMethod>
    Public Sub FollowsExceptionPathsAndIgnoresRulesOnRoot()
        Using store As IndexStore = CreateStore()
            Dim rules As RuleSet = CreateRules(
                New ExclusionRule(ExclusionKind.Exclude, "C:\data\docs"),
                New ExclusionRule(ExclusionKind.Exception, "C:\data\docs\sub"),
                New ExclusionRule(ExclusionKind.Exclude, "C:\data"))
            Dim scanner As New RootScanner(CreateTree(), rules)
            scanner.Scan(store, IndexRoot.Create(RootFolder, RootKind.Folder), RootFolder, 0US, CancellationToken.None)
            Dim all As String() = Paths(store)
            CollectionAssert.Contains(all, "C:\data\docs")
            CollectionAssert.Contains(all, "C:\data\docs\sub\a.md")
            CollectionAssert.DoesNotContain(all, "C:\data\docs\readme.md")
            CollectionAssert.Contains(all, "C:\data\node_modules", "ルートを除外するルールは、ルートには当てない")
        End Using
    End Sub

    ''' <summary>
    ''' 列挙できないフォルダは記録して飛ばす（途中まで列挙できても、その直下は足さない）。ほかのフォルダは続ける。記録はスタックトレースを付けない 1 行
    ''' （フォルダ・例外の種類・メッセージ。M4-148）。
    ''' </summary>
    <TestMethod>
    Public Sub SkipsFoldersThatFail()
        Using store As IndexStore = CreateStore()
            Dim tree As FakeDirectoryEnumerator = CreateTree().
                FailAt("C:\data\docs", 0, New UnauthorizedAccessException("拒否")).
                AddFile("C:\data\other\b.md", 1).
                AddFile("C:\data\other\c.md", 1).
                FailAt("C:\data\other", 1, New IOException("切断"))
            Dim log As New MemoryLog()
            Dim result As RootScanResult = New RootScanner(tree, CreateRules(), log:=log).Scan(store, IndexRoot.Create(RootFolder, RootKind.Folder), RootFolder, 0US, CancellationToken.None)
            Assert.AreEqual(2, result.SkippedFolders)
            Dim skipped As List(Of Tuple(Of Core.Logging.LogLevel, String, Exception)) = log.Entries.Where(Function(entry) entry.Item2.StartsWith("フォルダを列挙できないので飛ばした", StringComparison.Ordinal)).ToList()
            Assert.AreEqual(2, skipped.Count)
            Assert.IsTrue(skipped.All(Function(entry) entry.Item1 = Core.Logging.LogLevel.Info AndAlso entry.Item3 Is Nothing), "スタックトレース（例外）を付けない")
            CollectionAssert.Contains(skipped.Select(Function(entry) entry.Item2).ToList(), "フォルダを列挙できないので飛ばした: C:\data\docs（UnauthorizedAccessException: 拒否）")
            CollectionAssert.Contains(skipped.Select(Function(entry) entry.Item2).ToList(), "フォルダを列挙できないので飛ばした: C:\data\other（IOException: 切断）")
            Dim all As String() = Paths(store)
            CollectionAssert.Contains(all, "C:\data\docs", "フォルダ自体は親の列挙で見つかっている")
            CollectionAssert.DoesNotContain(all, "C:\data\docs\readme.md")
            CollectionAssert.Contains(all, "C:\data\other")
            CollectionAssert.DoesNotContain(all, "C:\data\other\b.md")
            CollectionAssert.Contains(all, "C:\data\node_modules")
        End Using
    End Sub

    ''' <summary>ルートを列挙できなければ、索引には何も足さない。すでに索引にあるルートの初回スキャンは拒む。</summary>
    <TestMethod>
    Public Sub UnavailableOrDuplicateRoot()
        Using store As IndexStore = CreateStore()
            Dim scanner As New RootScanner(CreateTree(), CreateRules())
            Dim missing As RootScanResult = scanner.Scan(store, IndexRoot.Create("E:\gone", RootKind.Folder), "E:\gone", 0US, CancellationToken.None)
            Assert.IsFalse(missing.RootAvailable)
            Assert.IsInstanceOfType(Of DirectoryNotFoundException)(missing.RootError)
            Assert.AreEqual(0, store.Read(Function(index) index.Count))
            scanner.Scan(store, IndexRoot.Create(RootFolder, RootKind.Folder), RootFolder, 0US, CancellationToken.None)
            Assert.ThrowsExactly(Of ArgumentException)(Sub() scanner.Scan(store, IndexRoot.Create(RootFolder, RootKind.Folder), RootFolder, 0US, CancellationToken.None), "すでに索引にある")
            Assert.ThrowsExactly(Of ArgumentException)(Sub() scanner.Scan(store, IndexRoot.Create(RootFolder, RootKind.Folder), "c:\data\", 0US, CancellationToken.None))
        End Using
    End Sub

    ''' <summary>まとまりの間に詰め直しで番号が変わっても、親をルートのエントリからたどり直して正しく足す。</summary>
    <TestMethod>
    Public Sub SurvivesCompactionBetweenBatches()
        Using store As IndexStore = CreateStore()
            Dim compactions As Integer = 0
            AddHandler store.Compacted, Sub(sender, e) compactions += 1
            store.Submit(
                Sub(index)
                    Dim old As Integer = index.Add(-1, "E:\old", EntryFlags.Directory, 1US, 0, 0)
                    For i As Integer = 0 To 7999
                        index.Add(old, "f" & i.ToString(Globalization.CultureInfo.InvariantCulture), EntryFlags.None, 1US, 0, 0)
                    Next
                End Sub).Wait()
            Dim tree As FakeDirectoryEnumerator = CreateTree()
            ' docs を列挙し始めた所で、別のルートをまとめて消す（そのまとまりの後で詰め直しが起き、番号が前に詰まる）
            tree.OnEnumerate =
                Sub(path)
                    If path = "C:\data\docs" Then store.Submit(Sub(index) index.Delete(index.Find(-1, "E:\old"))).Wait()
                End Sub
            Dim scanner As New RootScanner(tree, CreateRules())
            Dim result As RootScanResult = scanner.Scan(store, IndexRoot.Create(RootFolder, RootKind.Folder), RootFolder, 0US, CancellationToken.None)
            Assert.AreEqual(1, compactions)
            Assert.IsNull(result.BatchError)
            CollectionAssert.AreEqual({"C:\data", "C:\data\.git", "C:\data\docs", "C:\data\docs\readme.md", "C:\data\docs\sub", "C:\data\docs\sub\a.md", "C:\data\link", "C:\data\node_modules"}, Paths(store))
            Assert.AreEqual(8, result.EntryCount)
        End Using
    End Sub

    ''' <summary>同じ名前のフォルダを持つ 2 つのルートを、取り違えない（親はそのルートのエントリからたどる）。</summary>
    <TestMethod>
    Public Sub KeepsRootsApart()
        Dim tree As FakeDirectoryEnumerator = New FakeDirectoryEnumerator().AddFile("C:\a\x\y.md", 1).AddFile("D:\a\x\y.md", 2)
        Using store As IndexStore = CreateStore()
            Dim scanner As New RootScanner(tree, CreateRules())
            scanner.Scan(store, IndexRoot.Create("C:\a", RootKind.Folder), "C:\a", 1US, CancellationToken.None)
            scanner.Scan(store, IndexRoot.Create("D:\a", RootKind.Folder), "D:\a", 2US, CancellationToken.None)
            CollectionAssert.AreEqual({"C:\a", "C:\a\x", "C:\a\x\y.md", "D:\a", "D:\a\x", "D:\a\x\y.md"}, Paths(store))
            store.Read(
                Function(index)
                    Assert.AreEqual(1US, index.GetRootId(index.FindPath("C:\a\x\y.md")))
                    Assert.AreEqual(2US, index.GetRootId(index.FindPath("D:\a\x\y.md")))
                    Assert.AreEqual(2L, index.GetSize(index.FindPath("D:\a\x\y.md")))
                    Return 0
                End Function)
        End Using
    End Sub

    ''' <summary>まとまりが失敗したら（ここではルートの名前が長すぎて足せない）、結果で知らせる。足せた数は実際の数。</summary>
    <TestMethod>
    Public Sub ReportsBatchFailures()
        Dim segments As IEnumerable(Of String) = Enumerable.Range(0, 140).Select(Function(i) New String(ChrW(AscW("a"c) + i Mod 26), 240))
        Dim longRoot As String = "C:\" & String.Join("\", segments)
        ' テストのプロセスでは Path の API が長いパスを扱えないので、どのフォルダにも同じ項目を返す列挙を使う
        Dim tree As New FixedEnumerator(New FileEntry("f.md", FileAttributes.Archive, 1, New DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc)))
        Using store As IndexStore = CreateStore()
            Dim scanner As New RootScanner(tree, CreateRules())
            Dim result As RootScanResult = scanner.Scan(store, IndexRoot.Create(longRoot, RootKind.Folder), longRoot, 0US, CancellationToken.None)
            Assert.IsTrue(result.RootAvailable)
            Assert.IsInstanceOfType(Of ArgumentException)(result.BatchError)
            Assert.AreEqual(0, result.EntryCount)
            Assert.AreEqual(0, store.Read(Function(index) index.Count))
        End Using
    End Sub

    ''' <summary>スキャンの途中で索引が使えなくなったら、スキャンをやめる（InvalidOperationException）。</summary>
    <TestMethod>
    Public Sub StopsWhenIndexBecomesUnusable()
        Using store As IndexStore = CreateStore()
            Dim tree As FakeDirectoryEnumerator = CreateTree()
            tree.OnEnumerate =
                Sub(path)
                    If path = "C:\data\docs" Then store.Submit(Sub(index) index.MarkCorrupted()).Wait()
                End Sub
            Dim scanner As New RootScanner(tree, CreateRules())
            Assert.ThrowsExactly(Of InvalidOperationException)(Sub() scanner.Scan(store, IndexRoot.Create(RootFolder, RootKind.Folder), RootFolder, 0US, CancellationToken.None))
            Assert.IsTrue(store.IsCorrupted)
        End Using
    End Sub

    ''' <summary>
    ''' 外側のルートのスキャンは、内側のルート（サブルート）の手前で止まる。内側は内側のスキャンが受け持ち、項目は二重に持たない（02 §2.2、M1-44）。
    ''' 無効にした内側のルートでも止まる。
    ''' </summary>
    <TestMethod>
    Public Sub StopsAtInnerRoots()
        Dim outer As IndexRoot = IndexRoot.Create(RootFolder, RootKind.Folder)
        Dim docs As IndexRoot = IndexRoot.Create("C:\data\docs", RootKind.Folder)
        Dim deep As IndexRoot = IndexRoot.Create("C:\data\node_modules\pkg", RootKind.Folder)
        Dim layout As RootLayout = RootLayout.Create({outer, docs, deep})
        Using store As IndexStore = CreateStore()
            Dim scanner As New RootScanner(CreateTree(), CreateRules(), layout)
            scanner.Scan(store, outer, layout.PathOf(outer), 0US, CancellationToken.None)
            Dim outerOnly As String() = Paths(store)
            CollectionAssert.DoesNotContain(outerOnly, "C:\data\docs", "内側のルートのフォルダは入れない")
            CollectionAssert.DoesNotContain(outerOnly, "C:\data\docs\readme.md")
            CollectionAssert.Contains(outerOnly, "C:\data\node_modules", "中身を除外したフォルダの中にある内側のルートには、どのみち降りない")

            scanner.Scan(store, docs, layout.PathOf(docs), 1US, CancellationToken.None)
            CollectionAssert.AreEqual(outerOnly.Concat({"C:\data\docs", "C:\data\docs\readme.md", "C:\data\docs\sub", "C:\data\docs\sub\a.md"}).OrderBy(Function(path) path, StringComparer.Ordinal).ToArray(), Paths(store), "二重に持たない")
            store.Read(
                Function(index)
                    Dim readme As Integer = index.FindPath("C:\data\docs\readme.md")
                    Assert.AreEqual(1US, index.GetRootId(readme), "内側のルートのエントリが受け持つ")
                    Assert.AreEqual(-1, index.GetParent(index.FindPath("C:\data\docs")))
                    Return 0
                End Function)
        End Using

        ' 無効にした内側のルートの手前でも止まる（その範囲は、外側の設定で索引しない。07 §1 の 22）
        docs.Enabled = False
        Using store As IndexStore = CreateStore()
            Dim scanner As New RootScanner(CreateTree(), CreateRules(), layout)
            scanner.Scan(store, outer, layout.PathOf(outer), 0US, CancellationToken.None)
            CollectionAssert.DoesNotContain(Paths(store), "C:\data\docs\readme.md")
        End Using

        ' 内側のルートの判定は、除外ルールより先（.git は名前の「中身を除外」で入るはずのフォルダだが、内側のルートなら外側に入れない）。
        ' ファイルには見ない（内側のルートと同じパスのファイルは、外側に入る）
        Dim git As IndexRoot = IndexRoot.Create("C:\data\.git", RootKind.Folder)
        Dim notFolder As IndexRoot = IndexRoot.Create("C:\data\hidden.txt", RootKind.Folder)
        Using store As IndexStore = CreateStore()
            Dim hiddenRoot As IndexRoot = IndexRoot.Create(RootFolder, RootKind.Folder)
            Dim includeLayout As RootLayout = RootLayout.Create({hiddenRoot, git, notFolder})
            hiddenRoot.IncludeHidden = True
            Dim scanner As New RootScanner(CreateTree(), CreateRules(), includeLayout)
            scanner.Scan(store, hiddenRoot, includeLayout.PathOf(hiddenRoot), 0US, CancellationToken.None)
            Dim all As String() = Paths(store)
            CollectionAssert.DoesNotContain(all, "C:\data\.git")
            CollectionAssert.Contains(all, "C:\data\hidden.txt")
            ' 並びにないルート・並びと違うパスは拒む
            Assert.ThrowsExactly(Of ArgumentException)(Sub() scanner.Scan(store, IndexRoot.Create("C:\other", RootKind.Folder), "C:\other", 0US, CancellationToken.None))
            Assert.ThrowsExactly(Of ArgumentException)(Sub() scanner.Scan(store, git, "C:\data\docs", 0US, CancellationToken.None))
        End Using

        ' 深い所にある内側のルート: 外側は、その手前のフォルダまで入れる
        Dim sub1 As IndexRoot = IndexRoot.Create("C:\data\docs\sub", RootKind.Folder)
        Dim subLayout As RootLayout = RootLayout.Create({outer, sub1})
        Using store As IndexStore = CreateStore()
            Dim scanner As New RootScanner(CreateTree(), CreateRules(), subLayout)
            scanner.Scan(store, outer, subLayout.PathOf(outer), 0US, CancellationToken.None)
            Dim all As String() = Paths(store)
            CollectionAssert.Contains(all, "C:\data\docs\readme.md")
            CollectionAssert.DoesNotContain(all, "C:\data\docs\sub")
        End Using
    End Sub

    ''' <summary>まとまりの上限より多い項目のフォルダも、分けて全部入れる。取り消したら OperationCanceledException。</summary>
    <TestMethod>
    Public Sub SplitsLargeFoldersAndHonorsCancellation()
        Dim tree As New FakeDirectoryEnumerator()
        For i As Integer = 0 To RootScanner.MaxBatchSize + 99
            tree.AddFile("C:\data\big\f" & i.ToString(Globalization.CultureInfo.InvariantCulture) & ".md", i)
        Next
        Using store As IndexStore = CreateStore()
            Dim result As RootScanResult = New RootScanner(tree, CreateRules()).Scan(store, IndexRoot.Create(RootFolder, RootKind.Folder), RootFolder, 0US, CancellationToken.None)
            Assert.AreEqual(RootScanner.MaxBatchSize + 102, store.Read(Function(index) index.Count))
            Assert.AreEqual(store.Read(Function(index) index.Count), result.EntryCount)
        End Using
        Using store As IndexStore = CreateStore()
            Using cancel As New CancellationTokenSource()
                cancel.Cancel()
                Dim scanner As New RootScanner(tree, CreateRules())
                Assert.ThrowsExactly(Of OperationCanceledException)(Sub() scanner.Scan(store, IndexRoot.Create(RootFolder, RootKind.Folder), RootFolder, 0US, cancel.Token))
            End Using
        End Using
    End Sub

End Class
