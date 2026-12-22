Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Rules

Namespace Index

    ''' <summary>閲覧時補正（02 §2.5）で列挙し直したフォルダの直下の差分を、索引に当てる（M2-00b で IndexService から分けた）。</summary>
    Friend NotInheritable Class CorrectionApplier

        Private Sub New()
        End Sub

        ''' <summary>書き込みのスレッドで、フォルダの直下の差分を当てる。</summary>
        Friend Shared Sub Apply(index As NameIndex, journal As ChangeJournal, since As Long, layout As RootLayout, rules As RuleSet, root As IndexRoot,
                                rootFolder As String, rootId As UShort, folder As String, entries As List(Of FileEntry), result As FolderCorrection)
            ' 補正を始めた後で、設定の差し替えがそのルートを外していたら、何もしない（外した項目を足し直さない。M1-100）
            Dim rootEntry As Integer = index.Find(-1, rootFolder)
            If rootEntry < 0 OrElse index.GetRootId(rootEntry) <> rootId Then Return
            ' フォルダの子の扱いを、ルートから判定をつないで求める（途中のフォルダが索引にない・除外されている・降りないなら、索引の外なので何もしない）
            Dim policy As ChildPolicy? = IndexScope.PolicyOf(index, layout, rules, root, rootFolder, folder)
            If Not policy.HasValue Then Return
            Dim parent As Integer = index.FindPath(folder)
            If parent < 0 OrElse Not index.IsDirectory(parent) Then Return
            ' 索引に入れる項目（名前は大文字小文字を区別せずに突き合わせる。大文字小文字だけが違う兄弟は、呼び出し側が除いている）
            Dim listed As New Dictionary(Of String, Tuple(Of FileEntry, RuleDecision))(StringComparer.OrdinalIgnoreCase)
            For Each entry As FileEntry In entries
                Dim path As String = IndexScope.CombinePath(folder, entry.Name)
                If entry.IsDirectory AndAlso layout.IsOtherRoot(root, path) Then Continue For
                Dim hidden As Boolean = (entry.IsHidden OrElse entry.IsSystem) AndAlso Not root.IncludeHidden
                Dim decision As RuleDecision = rules.Evaluate(policy.Value, path, entry.Name, hidden)
                If decision.Included AndAlso Not listed.ContainsKey(entry.Name) Then listed.Add(entry.Name, Tuple.Create(entry, decision))
            Next
            ' 列挙を始めた後にほかの経路（変更監視など）が変えた名前は、当てる前に 1 回だけ調べる（この後、自分が記録する分と混ぜないため）
            Dim children As List(Of Integer) = index.GetChildren(parent)
            Dim changedByOthers As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each name As String In children.Select(Function(child) index.GetName(child)).Concat(listed.Keys)
                If journal.TouchedAfter(IndexScope.CombinePath(folder, name), since) Then changedByOthers.Add(name)
            Next
            ' 消すもの: 索引にあって、入れる項目にないもの（フォルダとファイルが入れ替わったものも）。消したフォルダの配下も記録する（スキャンが足し直さないように）
            Dim deletions As New List(Of Integer)()
            For Each child As Integer In children
                Dim name As String = index.GetName(child)
                If changedByOthers.Contains(name) Then Continue For
                Dim wanted As Tuple(Of FileEntry, RuleDecision) = Nothing
                If Not listed.TryGetValue(name, wanted) OrElse wanted.Item1.IsDirectory <> index.IsDirectory(child) Then deletions.Add(child)
            Next
            If deletions.Count > 0 Then
                Dim paths As New List(Of String)()
                For Each item As Integer In deletions
                    paths.Add(index.GetFullPath(item))
                    If index.IsDirectory(item) Then paths.AddRange(index.GetDescendants(item).Select(Function(descendant) index.GetFullPath(descendant)))
                Next
                result.Removed += index.Delete(deletions)
                For Each path As String In paths
                    journal.Touch(path)
                Next
            End If
            ' 足す・書き換える
            For Each pair As KeyValuePair(Of String, Tuple(Of FileEntry, RuleDecision)) In listed
                Dim entry As FileEntry = pair.Value.Item1
                Dim decision As RuleDecision = pair.Value.Item2
                Dim path As String = IndexScope.CombinePath(folder, entry.Name)
                If changedByOthers.Contains(entry.Name) Then Continue For
                Dim flags As EntryFlags = RootScanner.FlagsOf(entry)
                Dim time As Long = RootScanner.FileTimeOf(entry.LastWriteTimeUtc)
                Try
                    Dim existing As Integer = index.Find(parent, entry.Name)
                    If existing >= 0 Then
                        Dim changed As Boolean = False
                        If Not String.Equals(index.GetName(existing), entry.Name, StringComparison.Ordinal) AndAlso index.ChangeCase(existing, entry.Name) Then changed = True
                        If index.Update(existing, flags, entry.Size, time) Then changed = True
                        If changed Then
                            result.Updated += 1
                            journal.Touch(path)
                        End If
                        Continue For
                    End If
                    index.Add(parent, entry.Name, flags, rootId, entry.Size, time)
                Catch ex As ArgumentException
                    ' 名前・パスが長すぎるなど（スキャンと同じく飛ばす。数は呼び出し側が記録する。B-IX-10）
                    result.Skipped += 1
                    Continue For
                End Try
                result.Added += 1
                journal.Touch(path)
                If entry.IsDirectory AndAlso Not entry.IsReparsePoint AndAlso decision.Descend Then
                    result.NewFolders.Add(New FolderToScan(root, path, decision.Children, rules))
                End If
            Next
        End Sub

    End Class

End Namespace
