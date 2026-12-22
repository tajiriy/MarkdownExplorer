Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class RootRescanTests

    Private Const RootFolder As String = "C:\data"

    Private Shared Function CreateTree() As FakeDirectoryEnumerator
        Return New FakeDirectoryEnumerator().
            AddFile("C:\data\docs\readme.md", 10).
            AddFile("C:\data\docs\sub\a.md", 20).
            AddFile("C:\data\docs\sub\b.md", 21).
            AddFile("C:\data\node_modules\pkg\index.js", 30).
            AddFile("C:\data\notes.txt", 40).
            AddFile("C:\data\thing", 50)
    End Function

    Private Shared Function CreateRules(ParamArray extra As ExclusionRule()) As RuleSet
        Dim rules As New List(Of ExclusionRule) From {New ExclusionRule(ExclusionKind.ExcludeContents, "node_modules")}
        rules.AddRange(extra)
        Return RuleSet.Compile(rules)
    End Function

    Private Shared Function Paths(store As IndexStore) As String()
        Return store.Read(Function(index) Enumerable.Range(0, index.Count).Where(Function(i) Not index.IsDeleted(i)).
            Select(Function(i) index.GetFullPath(i)).OrderBy(Function(path) path, StringComparer.Ordinal).ToArray())
    End Function

    ''' <summary>索引の今の木（削除済みを除く）を、初めからスキャンしたときと比べるため。</summary>
    Private Shared Function FreshPaths(tree As FakeDirectoryEnumerator, rules As RuleSet, root As IndexRoot) As String()
        Using fresh As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Dim scanner As New RootScanner(tree, rules)
            scanner.Scan(fresh, root, RootFolder, 0US, CancellationToken.None)
            Return Paths(fresh)
        End Using
    End Function

    ''' <summary>アクセス拒否ではないフォルダの失敗（切断など）は <see cref="RootScanResult.UnreachableFolders"/> に数える。アクセス拒否は数えない（B-IX-03）。</summary>
    <TestMethod>
    Public Sub CountsUnreachableFoldersSeparatelyFromDenied()
        Dim tree As FakeDirectoryEnumerator = CreateTree()
        Dim root As IndexRoot = IndexRoot.Create(RootFolder, RootKind.Folder)
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Dim scanner As New RootScanner(tree, CreateRules())
            tree.FailAt("C:\data\docs", 0, New UnauthorizedAccessException("拒否"))
            Dim denied As RootScanResult = scanner.Scan(store, root, RootFolder, 3US, CancellationToken.None)
            Assert.AreEqual(1, denied.SkippedFolders)
            Assert.AreEqual(0, denied.UnreachableFolders)
            tree.FailAt("C:\data\docs", 0, New IOException("切断"))
            Dim lost As RootScanResult = scanner.Rescan(store, root, RootFolder, 3US, CancellationToken.None)
            Assert.AreEqual(1, lost.SkippedFolders)
            Assert.AreEqual(1, lost.UnreachableFolders)
        End Using
    End Sub

    ''' <summary>ルートの直下が 0 件で返ったのに、前はたくさんあったなら、再スキャンは何も消さずに失敗として返す。少なければ、そのまま消す（B-IX-16）。</summary>
    <TestMethod>
    Public Sub KeepsEntriesWhenRootComesBackEmpty()
        Dim tree As New FakeDirectoryEnumerator()
        For i As Integer = 0 To RootScanner.EmptyRootGuardEntries + 4
            tree.AddFile("C:\data\f" & i.ToString(Globalization.CultureInfo.InvariantCulture) & ".md", 1)
        Next
        Dim root As IndexRoot = IndexRoot.Create(RootFolder, RootKind.Folder)
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Dim scanner As New RootScanner(tree, CreateRules())
            scanner.Scan(store, root, RootFolder, 3US, CancellationToken.None)
            Dim before As String() = Paths(store)
            Dim emptied As FakeDirectoryEnumerator = New FakeDirectoryEnumerator().AddFolder(RootFolder)
            Dim result As RootScanResult = New RootScanner(emptied, CreateRules()).Rescan(store, root, RootFolder, 3US, CancellationToken.None)
            Assert.IsNotNull(result.BatchError, "失敗として返す")
            Assert.AreEqual(0, result.RemovedCount)
            CollectionAssert.AreEqual(before, Paths(store), "消さない")
        End Using
        ' 前の項目が少ないなら、本当に空にしたのかもしれないので消す
        Dim small As FakeDirectoryEnumerator = New FakeDirectoryEnumerator().AddFile("C:\data\a.md", 1).AddFile("C:\data\b.md", 1)
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Dim scanner As New RootScanner(small, CreateRules())
            scanner.Scan(store, root, RootFolder, 3US, CancellationToken.None)
            Dim result As RootScanResult = New RootScanner(New FakeDirectoryEnumerator().AddFolder(RootFolder), CreateRules()).Rescan(store, root, RootFolder, 3US, CancellationToken.None)
            Assert.IsNull(result.BatchError)
            Assert.AreEqual(2, result.RemovedCount)
        End Using
    End Sub

    ''' <summary>
    ''' 再スキャンは、足された・消えた・変わった項目を当て、初めからスキャンしたときと同じ木にする（04 §4.3、M1-45）。
    ''' 変わらない項目の番号はそのまま（書き換えだけ）。大文字小文字だけの変更・ファイルとフォルダの入れ替わりも当てる。
    ''' </summary>
    <TestMethod>
    Public Sub AppliesDifferences()
        Dim tree As FakeDirectoryEnumerator = CreateTree()
        Dim root As IndexRoot = IndexRoot.Create(RootFolder, RootKind.Folder)
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Dim scanner As New RootScanner(tree, CreateRules())
            scanner.Scan(store, root, RootFolder, 3US, CancellationToken.None)
            Dim readmeBefore As Integer = store.Read(Function(index) index.FindPath("C:\data\docs\readme.md"))

            tree.AddFile("C:\data\docs\new.md", 1).
                AddFile("C:\data\added\deep\x.md", 2).
                Remove("C:\data\docs\sub").
                Remove("C:\data\notes.txt").
                SetFile("C:\data\docs\readme.md", 99).
                Remove("C:\data\thing").
                AddFile("C:\data\thing\inside.md", 3)
            tree.Remove("C:\data\node_modules")
            tree.AddFile("C:\data\NODE_MODULES\pkg\index.js", 30)

            Dim result As RootScanResult = scanner.Rescan(store, root, RootFolder, 3US, CancellationToken.None)
            Assert.IsTrue(result.RootAvailable)
            Assert.IsNull(result.BatchError)
            CollectionAssert.AreEqual(FreshPaths(tree, CreateRules(), root), Paths(store))
            Assert.AreEqual(readmeBefore, store.Read(Function(index) index.FindPath("C:\data\docs\readme.md")), "変わらない項目の番号はそのまま（詰め直しの前）")
            store.Read(
                Function(index)
                    Dim readme As Integer = index.FindPath("C:\data\docs\readme.md")
                    Assert.AreEqual(99L, index.GetSize(readme))
                    Assert.AreEqual(New DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc(), index.GetLastWriteTime(readme))
                    Assert.IsTrue(index.IsDirectory(index.FindPath("C:\data\thing")), "ファイルがフォルダに変わった")
                    Assert.AreEqual("NODE_MODULES", index.GetName(index.FindPath("C:\data\node_modules")), "大文字小文字だけの変更")
                    Assert.IsTrue(Enumerable.Range(0, index.Count).Where(Function(i) Not index.IsDeleted(i)).All(Function(i) index.GetRootId(i) = 3US))
                    Return 0
                End Function)
            Assert.IsTrue(result.UpdatedCount >= 1)
            Assert.AreEqual(5, result.RemovedCount, "sub・a.md・b.md・notes.txt・thing（ファイル）。大文字小文字だけの変更（node_modules）は名前の書き換えで、消さない")
        End Using
    End Sub

    ''' <summary>列挙できなかったフォルダの配下は消さない（切断・アクセス拒否で索引を壊さない）。ほかの所の削除は当てる。</summary>
    <TestMethod>
    Public Sub KeepsEntriesUnderFailedFolders()
        Dim tree As FakeDirectoryEnumerator = CreateTree()
        Dim root As IndexRoot = IndexRoot.Create(RootFolder, RootKind.Folder)
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Dim scanner As New RootScanner(tree, CreateRules())
            scanner.Scan(store, root, RootFolder, 0US, CancellationToken.None)
            tree.Remove("C:\data\docs\sub\a.md").Remove("C:\data\notes.txt").AddFile("C:\data\docs\late.md", 5).FailAt("C:\data\docs", 1, New IOException("切断"))
            Dim result As RootScanResult = scanner.Rescan(store, root, RootFolder, 0US, CancellationToken.None)
            Assert.AreEqual(1, result.SkippedFolders)
            Dim all As String() = Paths(store)
            CollectionAssert.Contains(all, "C:\data\docs\sub\a.md", "列挙できなかったフォルダの配下は残す")
            CollectionAssert.Contains(all, "C:\data\docs\readme.md")
            CollectionAssert.DoesNotContain(all, "C:\data\docs\late.md", "途中まで列挙できても、その直下は足さない")
            CollectionAssert.DoesNotContain(all, "C:\data\notes.txt", "ほかの所の削除は当てる")
        End Using
    End Sub

    ''' <summary>ルールが変わって範囲から外れた項目は消え、入った項目は足す。ルートが列挙できなければ何も変えない。</summary>
    <TestMethod>
    Public Sub FollowsRuleChangesAndKeepsIndexWhenRootUnavailable()
        Dim tree As FakeDirectoryEnumerator = CreateTree()
        Dim root As IndexRoot = IndexRoot.Create(RootFolder, RootKind.Folder)
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Dim first As New RootScanner(tree, CreateRules())
            first.Scan(store, root, RootFolder, 0US, CancellationToken.None)
            Dim stricter As RuleSet = RuleSet.Compile({New ExclusionRule(ExclusionKind.Exclude, "node_modules"), New ExclusionRule(ExclusionKind.ExcludeContents, "docs")})
            Dim second As New RootScanner(tree, stricter)
            second.Rescan(store, root, RootFolder, 0US, CancellationToken.None)
            CollectionAssert.AreEqual(FreshPaths(tree, stricter, root), Paths(store))
            CollectionAssert.DoesNotContain(Paths(store), "C:\data\node_modules")
            CollectionAssert.DoesNotContain(Paths(store), "C:\data\docs\readme.md")
            Dim looser As RuleSet = RuleSet.Compile(New ExclusionRule() {})
            Dim third As New RootScanner(tree, looser)
            third.Rescan(store, root, RootFolder, 0US, CancellationToken.None)
            CollectionAssert.Contains(Paths(store), "C:\data\node_modules\pkg\index.js")

            Dim before As String() = Paths(store)
            Dim gone As New FakeDirectoryEnumerator()
            Dim fourth As New RootScanner(gone, looser)
            Dim unavailable As RootScanResult = fourth.Rescan(store, root, RootFolder, 0US, CancellationToken.None)
            Assert.IsFalse(unavailable.RootAvailable)
            CollectionAssert.AreEqual(before, Paths(store), "ルートを列挙できなければ消さない")
        End Using
    End Sub

    ''' <summary>外側のルートの再スキャンは、内側のルートの項目（番号が違う）を消さない。</summary>
    <TestMethod>
    Public Sub LeavesOtherRootsAlone()
        Dim tree As FakeDirectoryEnumerator = CreateTree()
        Dim outer As IndexRoot = IndexRoot.Create(RootFolder, RootKind.Folder)
        Dim docs As IndexRoot = IndexRoot.Create("C:\data\docs", RootKind.Folder)
        Dim layout As RootLayout = RootLayout.Create({outer, docs})
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Dim scanner As New RootScanner(tree, CreateRules(), layout)
            scanner.Scan(store, outer, RootFolder, 0US, CancellationToken.None)
            scanner.Scan(store, docs, "C:\data\docs", 1US, CancellationToken.None)
            Dim before As String() = Paths(store)
            Dim result As RootScanResult = scanner.Rescan(store, outer, RootFolder, 0US, CancellationToken.None)
            Assert.AreEqual(0, result.RemovedCount)
            CollectionAssert.AreEqual(before, Paths(store))
        End Using
    End Sub

    ''' <summary>
    ''' 再スキャンの途中で詰め直しが起きても（ほかのルートの削除）、見た印を付け直して正しく当てる。
    ''' 索引にないルートの再スキャンは、初回スキャンと同じ。
    ''' </summary>
    <TestMethod>
    Public Sub SurvivesCompactionAndScansMissingRoot()
        Dim tree As FakeDirectoryEnumerator = CreateTree()
        Dim root As IndexRoot = IndexRoot.Create(RootFolder, RootKind.Folder)
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Dim compactions As Integer = 0
            AddHandler store.Compacted, Sub(sender, e) compactions += 1
            store.Submit(
                Sub(index)
                    Dim old As Integer = index.Add(-1, "E:\old", EntryFlags.Directory, 9US, 0, 0)
                    For i As Integer = 0 To 7999
                        index.Add(old, "f" & i.ToString(Globalization.CultureInfo.InvariantCulture), EntryFlags.None, 9US, 0, 0)
                    Next
                End Sub).Wait()
            Dim scanner As New RootScanner(tree, CreateRules())
            Dim initial As RootScanResult = scanner.Rescan(store, root, RootFolder, 0US, CancellationToken.None)
            Assert.IsTrue(initial.EntryCount > 0, "索引になければ初回スキャン")
            tree.Remove("C:\data\notes.txt").AddFile("C:\data\docs\sub\c.md", 1)
            tree.OnEnumerate =
                Sub(path)
                    If path = "C:\data\docs" Then store.Submit(Sub(index) index.Delete(index.Find(-1, "E:\old"))).Wait()
                End Sub
            Dim result As RootScanResult = scanner.Rescan(store, root, RootFolder, 0US, CancellationToken.None)
            Assert.AreEqual(1, compactions)
            Assert.IsNull(result.BatchError)
            CollectionAssert.AreEqual(FreshPaths(CreateTree().Remove("C:\data\notes.txt").AddFile("C:\data\docs\sub\c.md", 1), CreateRules(), root), Paths(store))
        End Using
    End Sub

    ''' <summary>
    ''' 大文字小文字を区別するフォルダで、大文字小文字だけが違う兄弟は両方残る。大文字小文字だけを変えたフォルダは、名前を書き換えて配下を保つ
    ''' （そのフォルダを列挙できなくても、配下は消えない）。
    ''' </summary>
    <TestMethod>
    Public Sub HandlesCaseOnlyDifferences()
        Dim tree As FakeDirectoryEnumerator = New FakeDirectoryEnumerator().
            AddFile("C:\data\cs\a.txt", 1).
            AddFile("C:\data\cs\A.txt", 2).
            AddFile("C:\data\Docs\x.md", 3)
        Dim root As IndexRoot = IndexRoot.Create(RootFolder, RootKind.Folder)
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Dim scanner As New RootScanner(tree, CreateRules())
            scanner.Scan(store, root, RootFolder, 0US, CancellationToken.None)
            CollectionAssert.IsSubsetOf({"C:\data\cs\a.txt", "C:\data\cs\A.txt"}, Paths(store))
            Dim again As RootScanResult = scanner.Rescan(store, root, RootFolder, 0US, CancellationToken.None)
            Assert.AreEqual(0, again.RemovedCount)
            Assert.AreEqual(0, again.EntryCount)
            CollectionAssert.IsSubsetOf({"C:\data\cs\a.txt", "C:\data\cs\A.txt"}, Paths(store))

            Dim docsBefore As Integer = store.Read(Function(index) index.FindPath("C:\data\Docs"))
            tree.Remove("C:\data\Docs").AddFile("C:\data\DOCS\x.md", 3).FailAt("C:\data\DOCS", 0, New IOException("切断"))
            Dim renamed As RootScanResult = scanner.Rescan(store, root, RootFolder, 0US, CancellationToken.None)
            Assert.AreEqual(0, renamed.RemovedCount)
            store.Read(
                Function(index)
                    Assert.AreEqual(docsBefore, index.FindExact(index.Find(-1, RootFolder), "DOCS"), "同じ項目の名前を書き換えた")
                    Assert.IsTrue(index.FindPath("C:\DATA\DOCS\x.md") >= 0, "列挙できなくても配下は残る")
                    Return 0
                End Function)
            CollectionAssert.Contains(Paths(store), "C:\data\DOCS\x.md")
        End Using
    End Sub

    ''' <summary>途中のまとまりが失敗したら、最後の削除はしない（見た印が欠けているかもしれないため）。</summary>
    <TestMethod>
    Public Sub BatchFailureDeletesNothing()
        Dim tree As FakeDirectoryEnumerator = CreateTree()
        Dim root As IndexRoot = IndexRoot.Create(RootFolder, RootKind.Folder)
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Dim scanner As New RootScanner(tree, CreateRules())
            scanner.Scan(store, root, RootFolder, 0US, CancellationToken.None)
            tree.Remove("C:\data\notes.txt").Remove("C:\data\docs\readme.md")
            scanner.BeforeApply =
                Sub(path)
                    If path = "C:\data\docs" Then Throw New InvalidOperationException("まとまりの失敗")
                End Sub
            Dim result As RootScanResult = scanner.Rescan(store, root, RootFolder, 0US, CancellationToken.None)
            Assert.IsInstanceOfType(Of InvalidOperationException)(result.BatchError)
            Assert.AreEqual(0, result.RemovedCount)
            CollectionAssert.Contains(Paths(store), "C:\data\notes.txt")
            CollectionAssert.Contains(Paths(store), "C:\data\docs\readme.md")
        End Using
    End Sub

    ''' <summary>まとまりの上限より多い項目のフォルダも再スキャンでき、消えたものだけを消す。</summary>
    <TestMethod>
    Public Sub RescansLargeFolders()
        Dim tree As New FakeDirectoryEnumerator()
        For i As Integer = 0 To RootScanner.MaxBatchSize + 99
            tree.AddFile("C:\data\big\f" & i.ToString(Globalization.CultureInfo.InvariantCulture) & ".md", i)
        Next
        Dim root As IndexRoot = IndexRoot.Create(RootFolder, RootKind.Folder)
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Dim scanner As New RootScanner(tree, CreateRules())
            scanner.Scan(store, root, RootFolder, 0US, CancellationToken.None)
            For i As Integer = 0 To 9
                tree.Remove("C:\data\big\f" & (i * 400).ToString(Globalization.CultureInfo.InvariantCulture) & ".md")
            Next
            Dim result As RootScanResult = scanner.Rescan(store, root, RootFolder, 0US, CancellationToken.None)
            Assert.AreEqual(10, result.RemovedCount)
            Assert.AreEqual(0, result.EntryCount)
            Assert.AreEqual(RootScanner.MaxBatchSize + 100 - 10 + 2, Paths(store).Length)
        End Using
    End Sub

    ''' <summary>
    ''' フォルダの列挙を始めた後に、ほかの経路（変更監視など）が作成・削除・書き換えした項目は、遅れて届いた列挙の結果で巻き戻さない（04 §4.3、M1-46）。
    ''' ここでは docs の列挙が始まった所で、列挙の結果（古い）とは違う変更を索引に当てる。
    ''' </summary>
    <TestMethod>
    Public Sub DoesNotRollBackChangesFromOtherPaths()
        Dim tree As FakeDirectoryEnumerator = CreateTree().AddFile("C:\data\docs\keep.md", 1)
        Dim root As IndexRoot = IndexRoot.Create(RootFolder, RootKind.Folder)
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Dim scanner As New RootScanner(tree, CreateRules())
            scanner.Scan(store, root, RootFolder, 0US, CancellationToken.None)
            tree.OnEnumerate =
                Sub(path)
                    If path <> "C:\data\docs" Then Return
                    ' 変更監視が当てたことにする（列挙の結果には、まだ反映されていない）
                    store.Submit(
                        Sub(index)
                            index.Delete(index.FindPath("C:\data\docs\readme.md"))
                            store.Journal.Touch("C:\data\docs\readme.md")
                            index.Add(index.FindPath("C:\data\docs"), "created.md", EntryFlags.None, 0US, 5, 0)
                            store.Journal.Touch("C:\data\docs\created.md")
                            Dim keep As Integer = index.FindPath("C:\data\docs\keep.md")
                            index.Update(keep, EntryFlags.None, 777, index.GetLastWriteTime(keep))
                            store.Journal.Touch("\\?\C:\DATA\docs\keep.md")
                            ' 列挙を終えたルートの直下に、フォルダごと作られた（配下も記録する）
                            Dim made As Integer = index.Add(index.Find(-1, "C:\data"), "made", EntryFlags.Directory, 0US, 0, 0)
                            index.Add(made, "inner.md", EntryFlags.None, 0US, 1, 0)
                            store.Journal.Touch("C:\data\made")
                            store.Journal.Touch("C:\data\made\inner.md")
                        End Sub).Wait()
                End Sub
            Dim result As RootScanResult = scanner.Rescan(store, root, RootFolder, 0US, CancellationToken.None)
            Assert.IsNull(result.BatchError)
            Dim all As String() = Paths(store)
            CollectionAssert.DoesNotContain(all, "C:\data\docs\readme.md", "消された項目を、古い列挙の結果で足し直さない")
            CollectionAssert.Contains(all, "C:\data\docs\created.md", "作られた項目を、古い列挙の結果にないからと消さない")
            Assert.AreEqual(777L, store.Read(Function(index) index.GetSize(index.FindPath("C:\data\docs\keep.md"))), "書き換えを古い値に戻さない")
            CollectionAssert.Contains(all, "C:\data\made\inner.md", "列挙の後に作られたフォルダは、配下ごと残す")
            Assert.AreEqual(0, store.Journal.Count, "スキャンが終わったら記録を捨てる")

            ' スキャンをしていない間の変更は記録しないので、次の再スキャンは列挙の結果どおりに当てる
            tree.OnEnumerate = Nothing
            store.Journal.Touch("C:\data\docs\readme.md")
            scanner.Rescan(store, root, RootFolder, 0US, CancellationToken.None)
            CollectionAssert.Contains(Paths(store), "C:\data\docs\readme.md")
            CollectionAssert.DoesNotContain(Paths(store), "C:\data\docs\created.md")
            Assert.AreEqual(1L, store.Read(Function(index) index.GetSize(index.FindPath("C:\data\docs\keep.md"))))
        End Using
    End Sub

    ''' <summary>初回スキャンでも、列挙を始めた後にほかの経路が変えた項目（ここでは消された項目）は足さない。</summary>
    <TestMethod>
    Public Sub InitialScanRespectsChangesFromOtherPaths()
        Dim tree As FakeDirectoryEnumerator = CreateTree()
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            tree.OnEnumerate =
                Sub(path)
                    If path = "C:\data\docs" Then store.Submit(Sub(index) store.Journal.Touch("C:\data\docs\readme.md")).Wait()
                End Sub
            Dim scanner As New RootScanner(tree, CreateRules())
            scanner.Scan(store, IndexRoot.Create(RootFolder, RootKind.Folder), RootFolder, 0US, CancellationToken.None)
            CollectionAssert.DoesNotContain(Paths(store), "C:\data\docs\readme.md")
            CollectionAssert.Contains(Paths(store), "C:\data\docs\sub\a.md")
        End Using
    End Sub

    ''' <summary>
    ''' 取り消して抜けるときも、入れたまとまりが当たり終わるまで待ってから戻る（片付けた後に残りが当たって、ほかの経路の変更を巻き戻さないように）。
    ''' ここでは書き込みのスレッドを止めておき、ルートの直下のまとまりが列で待っている間に取り消す。
    ''' </summary>
    <TestMethod>
    Public Sub CancelWaitsForQueuedBatches()
        Dim tree As FakeDirectoryEnumerator = CreateTree()
        Dim root As IndexRoot = IndexRoot.Create(RootFolder, RootKind.Folder)
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Dim scanner As New RootScanner(tree, CreateRules())
            scanner.Scan(store, root, RootFolder, 0US, CancellationToken.None)
            tree.AddFile("C:\data\new.md", 1)
            Using gate As New ManualResetEventSlim(False)
                Using cancel As New CancellationTokenSource()
                    tree.OnEnumerate =
                        Sub(path)
                            If path = RootFolder Then
                                ' 書き込みのスレッドを止める（少し後で放す）
                                store.Submit(Sub(index) gate.Wait())
                                Threading.Tasks.Task.Delay(300).ContinueWith(Sub(t) gate.Set())
                            ElseIf path = "C:\data\docs" Then
                                cancel.Cancel()
                            End If
                        End Sub
                    Assert.ThrowsExactly(Of OperationCanceledException)(Sub() scanner.Rescan(store, root, RootFolder, 0US, cancel.Token))
                End Using
                CollectionAssert.Contains(Paths(store), "C:\data\new.md", "戻った時には、列で待っていたまとまりも当たっている")
                Assert.AreEqual(0, store.Journal.Count)
            End Using
        End Using
    End Sub

    ''' <summary>取り消したら、見なかった項目は消さない（それまでの書き換え・追加は残る）。</summary>
    <TestMethod>
    Public Sub CancelledRescanDeletesNothing()
        Dim tree As FakeDirectoryEnumerator = CreateTree()
        Dim root As IndexRoot = IndexRoot.Create(RootFolder, RootKind.Folder)
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Dim scanner As New RootScanner(tree, CreateRules())
            scanner.Scan(store, root, RootFolder, 0US, CancellationToken.None)
            Dim before As String() = Paths(store)
            tree.Remove("C:\data\notes.txt")
            Using cancel As New CancellationTokenSource()
                tree.OnEnumerate =
                    Sub(path)
                        If path = "C:\data\docs" Then cancel.Cancel()
                    End Sub
                Assert.ThrowsExactly(Of OperationCanceledException)(Sub() scanner.Rescan(store, root, RootFolder, 0US, cancel.Token))
            End Using
            ' 入れたまとまりが適用されるのを待つ
            store.Submit(Sub(index) index.Count.ToString()).Wait()
            CollectionAssert.AreEqual(before, Paths(store))
        End Using
    End Sub

End Class
