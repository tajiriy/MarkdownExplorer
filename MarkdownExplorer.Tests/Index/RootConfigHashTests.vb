Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class RootConfigHashTests

    Private Shared Function Expand(text As String) As String
        Return text.Replace("%DATA%", "D:\data").Replace("%ELSEWHERE%", "E:\x")
    End Function

    Private Shared Function HashOf(root As IndexRoot, roots As IEnumerable(Of IndexRoot), ParamArray rules As ExclusionRule()) As String
        Return RootConfigHash.Compute(root, RootLayout.Create(roots), rules, AddressOf Expand)
    End Function

    ''' <summary>サブルートを足す・外すと、外側のルートが変わったと判定される（04 §4.5、M1-42 の完了条件）。</summary>
    <TestMethod>
    Public Sub SubRootChangesOuterRoot()
        Dim outer As IndexRoot = IndexRoot.Create("C:\", RootKind.Drive)
        Dim docs As IndexRoot = IndexRoot.Create("C:\Users\me\Docs", RootKind.Folder)
        Dim alone As String = HashOf(outer, {outer})
        Dim withInner As String = HashOf(outer, {outer, docs})
        Assert.AreNotEqual(alone, withInner)

        ' 足したとき: 外側は変わった、内側は新しい
        Dim snapshot As SnapshotRoot() = {New SnapshotRoot(0US, "C:\", alone, DateTime.UtcNow, TimeSpan.Zero, 10)}
        Dim added As RootChanges = RootChanges.Compare(RootLayout.Create({outer, docs}), New ExclusionRule() {}, snapshot, AddressOf Expand)
        Assert.AreEqual(RootChangeKind.Changed, added.Roots(0).Change)
        Assert.AreEqual(0US, added.Roots(0).RootId)
        Assert.AreEqual(withInner, added.Roots(0).ConfigHash)
        Assert.AreEqual(RootChangeKind.Added, added.Roots(1).Change)
        Assert.AreEqual(1US, added.Roots(1).RootId)
        Assert.IsNull(added.Roots(1).Previous)
        Assert.AreEqual(0, added.Removed.Count)

        ' 外したとき: 外側は変わった、内側はなくなった
        Dim later As SnapshotRoot() = {New SnapshotRoot(0US, "C:\", withInner, DateTime.UtcNow, TimeSpan.Zero, 10),
                                       New SnapshotRoot(1US, "c:\users\me\docs", HashOf(docs, {outer, docs}), DateTime.UtcNow, TimeSpan.Zero, 3)}
        Dim removed As RootChanges = RootChanges.Compare(RootLayout.Create({outer}), New ExclusionRule() {}, later, AddressOf Expand)
        Assert.AreEqual(1, removed.Roots.Count)
        Assert.AreEqual(RootChangeKind.Changed, removed.Roots(0).Change)
        Assert.AreEqual(1, removed.Removed.Count)
        Assert.AreEqual(1US, removed.Removed(0).RootId)

        ' 何も変えなければ変わらない（パスの大文字小文字も見ない）
        Dim same As RootChanges = RootChanges.Compare(RootLayout.Create({outer, docs}), New ExclusionRule() {}, later, AddressOf Expand)
        Assert.IsTrue(same.Roots.All(Function(state) state.Change = RootChangeKind.Unchanged))

        ' 無効にした内側のルートも外側の範囲を変える（外側のスキャンはその手前で止まる）。無効なルート自体はなくなった扱い
        docs.Enabled = False
        Dim disabled As RootChanges = RootChanges.Compare(RootLayout.Create({outer, docs}), New ExclusionRule() {}, later, AddressOf Expand)
        Assert.AreEqual(RootChangeKind.Unchanged, disabled.Roots(0).Change)
        Assert.AreEqual(1, disabled.Roots.Count)
        Assert.AreEqual(1US, disabled.Removed(0).RootId)
    End Sub

    ''' <summary>名前の索引の中身を変えない設定（変更監視・本文索引・再スキャンの方針・種類）では変わらず、最大階層・隠しでは変わる。</summary>
    <TestMethod>
    Public Sub OnlyScanSettingsChangeHash()
        Dim root As IndexRoot = IndexRoot.Create("D:\data", RootKind.Folder)
        Dim baseline As String = HashOf(root, {root})
        root.Watch = False
        root.FullText = False
        root.Rescan = RescanPolicy.Manual
        root.RescanIntervalHours = 3
        root.Kind = RootKind.Synced
        Assert.AreEqual(baseline, HashOf(root, {root}))
        root.MaxDepth = 2
        Dim limited As String = HashOf(root, {root})
        Assert.AreNotEqual(baseline, limited)
        root.IncludeHidden = True
        Assert.AreNotEqual(limited, HashOf(root, {root}))
        Assert.AreEqual(64, baseline.Length, "SHA-256 の 16 進")
    End Sub

    ''' <summary>
    ''' パスのルールはそのルートの中を指すものだけが効く（環境変数は展開した値で）。名前・ワイルドカードのルールはどのルートにも効く。
    ''' ルールの並び・重複・大文字小文字、使えないルールではハッシュは変わらない。
    ''' </summary>
    <TestMethod>
    Public Sub RulesAffectOnlyRelevantRoots()
        Dim c As IndexRoot = IndexRoot.Create("C:\Users\me", RootKind.Folder)
        Dim d As IndexRoot = IndexRoot.Create("D:\data", RootKind.Folder)
        Dim roots As IndexRoot() = {c, d}
        Dim cBase As String = HashOf(c, roots)
        Dim dBase As String = HashOf(d, roots)

        Dim insideD As New ExclusionRule(ExclusionKind.Exclude, "D:\data\big")
        Assert.AreEqual(cBase, HashOf(c, roots, insideD), "D: の中のルールは C: に効かない")
        Assert.AreNotEqual(dBase, HashOf(d, roots, insideD))
        Assert.AreEqual(HashOf(d, roots, insideD), HashOf(d, roots, New ExclusionRule(ExclusionKind.Exclude, "%DATA%\BIG\")), "環境変数は展開し、大文字小文字・末尾の区切りは見ない")
        Assert.AreEqual(cBase, HashOf(c, roots, New ExclusionRule(ExclusionKind.Exclude, "C:\")), "ルートより上（祖先）のルールは効かない")
        Assert.AreEqual(cBase, HashOf(c, roots, New ExclusionRule(ExclusionKind.Exclude, "%ELSEWHERE%\y")))
        Assert.AreEqual(dBase, HashOf(d, roots, New ExclusionRule(ExclusionKind.Exclude, "%UNDEFINED%\y")), "展開できないルールは入れない")

        Dim byName As New ExclusionRule(ExclusionKind.ExcludeContents, "node_modules")
        Assert.AreNotEqual(cBase, HashOf(c, roots, byName))
        Assert.AreNotEqual(dBase, HashOf(d, roots, byName))
        Dim depth As New ExclusionRule(ExclusionKind.DepthLimit, "D:\data\deep", 2)
        Assert.AreNotEqual(HashOf(d, roots, depth), HashOf(d, roots, New ExclusionRule(ExclusionKind.DepthLimit, "D:\data\deep", 3)), "深さも入る")

        Assert.AreEqual(HashOf(d, roots, byName, insideD), HashOf(d, roots, insideD, byName, New ExclusionRule(ExclusionKind.ExcludeContents, "NODE_MODULES")), "並び・重複・大文字小文字")
        Assert.AreEqual(dBase, HashOf(d, roots, New ExclusionRule(ExclusionKind.Exception, "node_modules")), "使えないルール（名前の例外）は入れない")

        ' 名前に % を含むフォルダのパスのルールも効く（RuleSet と同じ決まり）
        Assert.AreNotEqual(dBase, HashOf(d, roots, New ExclusionRule(ExclusionKind.Exclude, "D:\data\100%\x")))
        ' 深さは階層制限のときだけ見る
        Assert.AreEqual(HashOf(d, roots, insideD), HashOf(d, roots, New ExclusionRule(ExclusionKind.Exclude, "D:\data\big", 5)))
        ' 例外も、ルートの中を指すものだけ
        Assert.AreNotEqual(dBase, HashOf(d, roots, New ExclusionRule(ExclusionKind.Exception, "D:\data\keep")))
        Assert.AreEqual(cBase, HashOf(c, roots, New ExclusionRule(ExclusionKind.Exception, "D:\data\keep")))
        ' UNC のルート
        Dim share As IndexRoot = IndexRoot.Create("\\nas\share", RootKind.Network)
        Dim shareBase As String = HashOf(share, {share})
        Assert.AreNotEqual(shareBase, HashOf(share, {share}, New ExclusionRule(ExclusionKind.Exclude, "\\NAS\share\old\")))
        Assert.AreEqual(shareBase, HashOf(share, {share}, New ExclusionRule(ExclusionKind.Exclude, "\\nas\share2\old")))
    End Sub

    ''' <summary>ルールを足しただけでも、効くルートは「変わった」と判定される。</summary>
    <TestMethod>
    Public Sub CompareDetectsRuleChanges()
        Dim c As IndexRoot = IndexRoot.Create("C:\", RootKind.Drive)
        Dim d As IndexRoot = IndexRoot.Create("D:\", RootKind.Drive)
        Dim layout As RootLayout = RootLayout.Create({c, d})
        Dim before As RootChanges = RootChanges.Compare(layout, New ExclusionRule() {}, New SnapshotRoot() {}, AddressOf Expand)
        Dim snapshot As SnapshotRoot() = before.Roots.Select(Function(state) New SnapshotRoot(state.RootId, state.Root.Path, state.ConfigHash, DateTime.UtcNow, TimeSpan.Zero, 0)).ToArray()
        Dim after As RootChanges = RootChanges.Compare(layout, {New ExclusionRule(ExclusionKind.Exclude, "D:\tmp")}, snapshot, AddressOf Expand)
        Assert.AreEqual(RootChangeKind.Unchanged, after.Roots(0).Change)
        Assert.AreEqual(RootChangeKind.Changed, after.Roots(1).Change)
        Dim broken As SnapshotRoot() = {New SnapshotRoot(0US, "C:\", Nothing, DateTime.UtcNow, TimeSpan.Zero, 0)}
        Assert.AreEqual(RootChangeKind.Changed, RootChanges.Compare(RootLayout.Create({c}), New ExclusionRule() {}, broken, AddressOf Expand).Roots(0).Change, "ハッシュがなければ変わった扱い")
    End Sub

    ''' <summary>前の番号はそのまま使い、新しいルートには空いている番号を振る（消すルートの番号も使わない）。</summary>
    <TestMethod>
    Public Sub AssignsRootIds()
        Dim c As IndexRoot = IndexRoot.Create("C:\", RootKind.Drive)
        Dim d As IndexRoot = IndexRoot.Create("D:\", RootKind.Drive)
        Dim f As IndexRoot = IndexRoot.Create("F:\", RootKind.Drive)
        Dim g As IndexRoot = IndexRoot.Create("\\nas\share", RootKind.Network)
        d.Enabled = False
        Dim snapshot As SnapshotRoot() = {New SnapshotRoot(0US, "C:\", "x", DateTime.UtcNow, TimeSpan.Zero, 1),
                                          New SnapshotRoot(3US, "D:\", "x", DateTime.UtcNow, TimeSpan.Zero, 1),
                                          New SnapshotRoot(1US, "E:\", "x", DateTime.UtcNow, TimeSpan.Zero, 1)}
        Dim changes As RootChanges = RootChanges.Compare(RootLayout.Create({f, c, d, g}), New ExclusionRule() {}, snapshot, AddressOf Expand)
        CollectionAssert.AreEqual({"F:\", "C:\", "\\nas\share"}, changes.Roots.Select(Function(state) state.Root.Path).ToArray(), "有効なルートを設定の順に")
        CollectionAssert.AreEqual({2US, 0US, 4US}, changes.Roots.Select(Function(state) state.RootId).ToArray())
        CollectionAssert.AreEquivalent({3US, 1US}, changes.Removed.Select(Function(root) root.RootId).ToArray(), "無効にした D: と、なくなった E:")
        Assert.AreEqual(RootChangeKind.Changed, changes.Roots(1).Change, "ハッシュが違う")
        Dim empty As RootChanges = RootChanges.Compare(RootLayout.Create(New IndexRoot() {}), New ExclusionRule() {}, New SnapshotRoot() {}, AddressOf Expand)
        Assert.AreEqual(0, empty.Roots.Count)
        Assert.AreEqual(0, empty.Removed.Count)
    End Sub

End Class
