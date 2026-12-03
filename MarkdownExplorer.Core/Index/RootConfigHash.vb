Imports System.Security.Cryptography
Imports System.Text
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Rules

Namespace Index

    ''' <summary>
    ''' ルートごとの設定のハッシュ（04 §4.5、M1-42）。スナップショットに持ち、起動時に今の設定と比べて、変わったルートだけを再スキャンする。
    ''' 名前の索引の中身を変えるものだけを入れる:
    ''' <list type="bullet">
    ''' <item>ルートのパス・最大階層・隠しを含めるか（変更監視・本文索引・再スキャンの方針・種類は入れない。変えても名前の索引は変わらない）</item>
    ''' <item>そのルートに効く除外ルール（名前・ワイルドカードはすべて、パスはそのルートの中を指すものだけ。環境変数は展開した値。使えないルールは入れない）</item>
    ''' <item>内側のルート（サブルート）のパスの一覧（無効なものも含む。外側のスキャンはその手前で止まるため）</item>
    ''' </list>
    ''' ルールの並び順・重複、パスの大文字小文字は、ハッシュを変えない。
    ''' </summary>
    Public NotInheritable Class RootConfigHash

        Private Sub New()
        End Sub

        ''' <summary>ハッシュの作り方の版（作り方を変えたら上げる。全ルートが変わったと判定され、再スキャンされる）。</summary>
        Private Const Version As String = "v1"

        ''' <summary>root の設定のハッシュ（SHA-256 の 16 進）。expandEnvironment は環境変数の展開（テストで差し替える）。</summary>
        Public Shared Function Compute(root As IndexRoot, layout As RootLayout, rules As IEnumerable(Of ExclusionRule), Optional expandEnvironment As Func(Of String, String) = Nothing) As String
            If root Is Nothing Then Throw New ArgumentNullException(NameOf(root))
            If layout Is Nothing Then Throw New ArgumentNullException(NameOf(layout))
            If rules Is Nothing Then Throw New ArgumentNullException(NameOf(rules))
            Dim expand As Func(Of String, String) = If(expandEnvironment, New Func(Of String, String)(AddressOf Environment.ExpandEnvironmentVariables))
            Dim rootFolder As String = layout.PathOf(root)
            Dim invariant As Globalization.CultureInfo = Globalization.CultureInfo.InvariantCulture

            Dim lines As New List(Of String) From {
                Version,
                "path=" & rootFolder.ToUpperInvariant(),
                "maxDepth=" & If(root.MaxDepth.HasValue, root.MaxDepth.Value.ToString(invariant), ""),
                "hidden=" & If(root.IncludeHidden, "1", "0")}
            For Each inner As String In layout.InnerRootsOf(root)
                lines.Add("inner=" & inner.ToUpperInvariant())
            Next

            Dim ruleLines As New SortedSet(Of String)(StringComparer.Ordinal)
            For Each rule As ExclusionRule In rules
                If rule Is Nothing OrElse Not rule.IsValid Then Continue For
                Dim target As String = rule.Target.Trim()
                ' 深さは階層制限のときだけ意味がある（ほかの種類に残っていても、判定は変わらない）
                Dim depth As String = If(rule.Kind = ExclusionKind.DepthLimit AndAlso rule.Depth.HasValue, rule.Depth.Value.ToString(invariant), "")
                Select Case rule.TargetKind
                    Case RuleTargetKind.Path, RuleTargetKind.EnvironmentPath
                        ' 展開の決まりは RuleSet と同じにする（ずれると、効くルールがハッシュに入らない）
                        Dim resolved As String = RuleSet.ResolvePath(rule, expand)
                        If resolved Is Nothing Then Continue For
                        Dim path As String = FolderPath.Normalize(resolved)
                        ' このルートの中を指すものだけ（外や祖先のパスのルールは、このルートの索引に効かない。RuleSet はルートより上を見ない）
                        If path Is Nothing OrElse Not RootPath.IsSameOrInside(path, rootFolder) Then Continue For
                        ruleLines.Add("rule=" & rule.Kind.ToString() & "|path|" & path.ToUpperInvariant() & "|" & depth)
                    Case Else
                        ruleLines.Add("rule=" & rule.Kind.ToString() & "|name|" & target.ToUpperInvariant() & "|" & depth)
                End Select
            Next
            lines.AddRange(ruleLines)

            Using sha As SHA256 = SHA256.Create()
                Dim hash As Byte() = sha.ComputeHash(Encoding.UTF8.GetBytes(String.Join(ChrW(10).ToString(), lines)))
                Return String.Concat(hash.Select(Function(b) b.ToString("x2", invariant)))
            End Using
        End Function

    End Class

    ''' <summary>今のルートとスナップショットのルートの比べ方（M1-42）。</summary>
    Public Enum RootChangeKind
        ''' <summary>設定が変わらない（スナップショットのまま使える。再スキャンは方針に従う）。</summary>
        Unchanged
        ''' <summary>設定が変わった（再スキャンする）。</summary>
        Changed
        ''' <summary>スナップショットにない（スキャンする）。</summary>
        Added
    End Enum

    ''' <summary>今の有効なルート 1 つの判定。</summary>
    Public NotInheritable Class RootState

        Friend Sub New(root As IndexRoot, rootId As UShort, configHash As String, change As RootChangeKind, previous As SnapshotRoot)
            Me.Root = root
            Me.RootId = rootId
            Me.ConfigHash = configHash
            Me.Change = change
            Me.Previous = previous
        End Sub

        Public ReadOnly Property Root As IndexRoot

        ''' <summary>エントリに付けるルートの番号（スナップショットにあったルートは前の番号のまま。新しいルートには空いている番号）。</summary>
        Public ReadOnly Property RootId As UShort

        ''' <summary>今の設定のハッシュ（次のスナップショットに書く）。</summary>
        Public ReadOnly Property ConfigHash As String

        Public ReadOnly Property Change As RootChangeKind

        ''' <summary>スナップショットにあったときの情報（<see cref="RootChangeKind.Added"/> なら Nothing）。</summary>
        Public ReadOnly Property Previous As SnapshotRoot

    End Class

    ''' <summary>
    ''' 今の設定とスナップショットのルートの比べた結果（04 §4.5、M1-42）。ルートはパスで突き合わせる（大文字小文字を区別しない）。
    ''' 無効にしたルートと、設定からなくなったルートは <see cref="Removed"/>（その番号のエントリを索引から消す）。
    ''' </summary>
    Public NotInheritable Class RootChanges

        Private Sub New(roots As List(Of RootState), removed As List(Of SnapshotRoot))
            Me.Roots = roots
            Me.Removed = removed
        End Sub

        ''' <summary>今の有効なルート（設定の順）。</summary>
        Public ReadOnly Property Roots As IReadOnlyList(Of RootState)

        ''' <summary>スナップショットにあるが、今は設定にない・無効なルート。</summary>
        Public ReadOnly Property Removed As IReadOnlyList(Of SnapshotRoot)

        ''' <summary>比べる。snapshotRoots はスナップショットのルートの情報（なければ空）。</summary>
        ''' <exception cref="InvalidOperationException">ルートの番号が足りない（65,536 個を超える）。</exception>
        Public Shared Function Compare(layout As RootLayout, rules As IEnumerable(Of ExclusionRule), snapshotRoots As IEnumerable(Of SnapshotRoot), Optional expandEnvironment As Func(Of String, String) = Nothing) As RootChanges
            If layout Is Nothing Then Throw New ArgumentNullException(NameOf(layout))
            If rules Is Nothing Then Throw New ArgumentNullException(NameOf(rules))
            If snapshotRoots Is Nothing Then Throw New ArgumentNullException(NameOf(snapshotRoots))
            Dim ruleList As List(Of ExclusionRule) = rules.ToList()
            Dim previous As New Dictionary(Of String, SnapshotRoot)(StringComparer.OrdinalIgnoreCase)
            Dim usedIds As New HashSet(Of UShort)()
            Dim allSnapshots As List(Of SnapshotRoot) = snapshotRoots.Where(Function(snapshot) snapshot IsNot Nothing).ToList()
            For Each snapshot As SnapshotRoot In allSnapshots
                ' 前の番号は、消すルートのものも含めて使わない（消し終わる前に、別のルートの項目と混ざらないように）
                usedIds.Add(snapshot.RootId)
                Dim key As String = If(RootPath.Normalize(snapshot.Path), snapshot.Path)
                If Not previous.ContainsKey(key) Then previous.Add(key, snapshot)
            Next

            Dim matched As New HashSet(Of SnapshotRoot)()
            Dim pending As New List(Of Tuple(Of IndexRoot, String))()
            Dim states As New List(Of RootState)()
            For Each root As IndexRoot In layout.Roots
                If Not root.Enabled Then Continue For
                Dim hash As String = RootConfigHash.Compute(root, layout, ruleList, expandEnvironment)
                Dim found As SnapshotRoot = Nothing
                If previous.TryGetValue(layout.PathOf(root), found) Then
                    matched.Add(found)
                    states.Add(New RootState(root, found.RootId, hash, If(String.Equals(found.ConfigHash, hash, StringComparison.Ordinal), RootChangeKind.Unchanged, RootChangeKind.Changed), found))
                Else
                    ' 番号は後で振る（並びは設定の順のまま）
                    states.Add(Nothing)
                    pending.Add(Tuple.Create(root, hash))
                End If
            Next
            Dim nextId As Integer = 0
            Dim pendingIndex As Integer = 0
            For i As Integer = 0 To states.Count - 1
                If states(i) IsNot Nothing Then Continue For
                While nextId <= UShort.MaxValue AndAlso usedIds.Contains(CUShort(nextId))
                    nextId += 1
                End While
                If nextId > UShort.MaxValue Then Throw New InvalidOperationException("ルートの番号が足りません。")
                Dim added As Tuple(Of IndexRoot, String) = pending(pendingIndex)
                pendingIndex += 1
                usedIds.Add(CUShort(nextId))
                states(i) = New RootState(added.Item1, CUShort(nextId), added.Item2, RootChangeKind.Added, Nothing)
            Next
            Dim removed As List(Of SnapshotRoot) = allSnapshots.Where(Function(snapshot) Not matched.Contains(snapshot)).ToList()
            Return New RootChanges(states, removed)
        End Function

    End Class

End Namespace
