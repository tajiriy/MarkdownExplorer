Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Settings

Namespace Index

    ''' <summary>
    ''' 索引の設定を変えたときに、何が起きるかの見積もり（設定ウィンドウの適用の確かめ。02 §2.3、M1-100a）。ルートはパスで突き合わせる
    ''' （大文字小文字を区別しない）。設定のハッシュ（<see cref="RootConfigHash"/>）が変わるルートは、再スキャンする。
    ''' </summary>
    Public NotInheritable Class RootSettingsPreview

        Private Sub New(added As List(Of String), removed As List(Of String), changed As List(Of String))
            Me.Added = added
            Me.Removed = removed
            Me.Changed = changed
        End Sub

        ''' <summary>新しく索引するルート（有効にしたものを含む）。</summary>
        Public ReadOnly Property Added As IReadOnlyList(Of String)

        ''' <summary>外す・無効にするルート（項目を索引から消す）。</summary>
        Public ReadOnly Property Removed As IReadOnlyList(Of String)

        ''' <summary>設定が変わって、再スキャンするルート（サブルートを足し外ししたときの外側も）。</summary>
        Public ReadOnly Property Changed As IReadOnlyList(Of String)

        ''' <summary>何も変わらない（ルートも、索引に効くルールも）。</summary>
        Public ReadOnly Property IsEmpty As Boolean
            Get
                Return Added.Count = 0 AndAlso Removed.Count = 0 AndAlso Changed.Count = 0
            End Get
        End Property

        ''' <summary>before から after へ変えたときの見積もり。</summary>
        Public Shared Function Compare(before As IndexingSettings, after As IndexingSettings, Optional expandEnvironment As Func(Of String, String) = Nothing) As RootSettingsPreview
            If before Is Nothing Then Throw New ArgumentNullException(NameOf(before))
            If after Is Nothing Then Throw New ArgumentNullException(NameOf(after))
            Dim oldHashes As Dictionary(Of String, String) = Hashes(before, expandEnvironment)
            Dim newHashes As Dictionary(Of String, String) = Hashes(after, expandEnvironment)
            Dim added As List(Of String) = newHashes.Keys.Where(Function(key) Not oldHashes.ContainsKey(key)).ToList()
            Dim removed As List(Of String) = oldHashes.Keys.Where(Function(key) Not newHashes.ContainsKey(key)).ToList()
            Dim changed As List(Of String) = newHashes.Keys.Where(Function(key) oldHashes.ContainsKey(key) AndAlso Not String.Equals(oldHashes(key), newHashes(key), StringComparison.Ordinal)).ToList()
            Return New RootSettingsPreview(added, removed, changed)
        End Function

        ''' <summary>有効なルートのパス → 設定のハッシュ（設定の順）。</summary>
        Private Shared Function Hashes(settings As IndexingSettings, expandEnvironment As Func(Of String, String)) As Dictionary(Of String, String)
            Dim layout As RootLayout = RootLayout.Create(If(settings.Roots, New List(Of IndexRoot)()).Where(Function(root) root IsNot Nothing).ToList())
            Dim rules As List(Of ExclusionRule) = RulePresets.EffectiveRules(settings)
            Dim result As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            For Each root As IndexRoot In layout.Roots
                If Not root.Enabled Then Continue For
                Dim key As String = layout.PathOf(root)
                If Not result.ContainsKey(key) Then result.Add(key, RootConfigHash.Compute(root, layout, rules, expandEnvironment))
            Next
            Return result
        End Function

    End Class

End Namespace
