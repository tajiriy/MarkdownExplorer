Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Search

Namespace Index

    ''' <summary>
    ''' 索引の範囲の判定（閲覧時補正と、検索の範囲〔このフォルダ以下〕の状況で共通。ルートから判定をつなぎ、途中のフォルダの属性は索引から引く）。
    ''' M2-00b で IndexService から分けた。索引の読み取りのロックの中で呼ぶ。
    ''' </summary>
    Friend NotInheritable Class IndexScope

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 検索の範囲にしたフォルダ（そろえた形）の、索引の対象としての状況（<see cref="IndexService.GetScopeCoverage"/>）。usable は使えるルート
        ''' （有効で、今の並びにあるもの）のパス。
        ''' </summary>
        Friend Shared Function CoverageOf(index As NameIndex, layout As RootLayout, rules As RuleSet, usable As ICollection(Of String), normalized As String) As ScopeCoverage
            Dim owner As IndexRoot = layout.OwnerOf(normalized)
            If owner IsNot Nothing AndAlso layout.Roots.Contains(owner) AndAlso owner.Enabled AndAlso usable.Contains(layout.PathOf(owner)) AndAlso
               PolicyOf(index, layout, rules, owner, layout.PathOf(owner), normalized).HasValue Then
                Return ScopeCoverage.Indexed
            End If
            For Each root As IndexRoot In layout.Roots
                If Not root.Enabled OrElse Not usable.Contains(layout.PathOf(root)) Then Continue For
                Dim rootFolder As String = layout.PathOf(root)
                If RootPath.IsSameOrInside(rootFolder, normalized) AndAlso Not String.Equals(rootFolder, normalized, StringComparison.OrdinalIgnoreCase) Then
                    Return ScopeCoverage.Partial
                End If
            Next
            Return ScopeCoverage.NotIndexed
        End Function

        ''' <summary>フォルダ folder の子の扱い（ルートから判定をつなぐ。途中のフォルダの属性は索引から引く）。索引の外なら Nothing。</summary>
        Friend Shared Function PolicyOf(index As NameIndex, layout As RootLayout, rules As RuleSet, root As IndexRoot, rootFolder As String, folder As String) As ChildPolicy?
            Dim policy As ChildPolicy = root.TopPolicy()
            If String.Equals(folder, rootFolder, StringComparison.OrdinalIgnoreCase) Then Return policy
            Dim relative As String = folder.Substring(rootFolder.Length).TrimStart("\"c)
            Dim current As String = rootFolder
            For Each part As String In relative.Split("\"c)
                current = CombinePath(current, part)
                If layout.IsOtherRoot(root, current) Then Return Nothing
                Dim entry As Integer = index.FindPath(current)
                If entry < 0 OrElse Not index.IsDirectory(entry) Then Return Nothing
                Dim flags As EntryFlags = index.GetFlags(entry)
                If (flags And EntryFlags.ReparsePoint) <> 0 Then Return Nothing
                Dim hidden As Boolean = (flags And (EntryFlags.Hidden Or EntryFlags.System)) <> 0 AndAlso Not root.IncludeHidden
                Dim decision As RuleDecision = rules.Evaluate(policy, current, part, hidden)
                If Not decision.Included OrElse Not decision.Descend Then Return Nothing
                policy = decision.Children
            Next
            Return policy
        End Function

        Friend Shared Function CombinePath(folder As String, name As String) As String
            Return If(folder.EndsWith("\", StringComparison.Ordinal), folder & name, folder & "\" & name)
        End Function

    End Class

End Namespace
