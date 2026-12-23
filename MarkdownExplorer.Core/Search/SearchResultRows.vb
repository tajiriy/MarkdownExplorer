Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess
Imports System.Text.RegularExpressions

Namespace Search

    ''' <summary>検索結果を表示用の行にする（02 §3.8、M1-85）。</summary>
    Public NotInheritable Class SearchResultRows

        Private Sub New()
        End Sub

        ''' <summary>DateTime で表せる最後の FILETIME（これより後の値は、壊れた更新日時として「分からない」にする）。</summary>
        Private Shared ReadOnly MaxFileTime As Long = DateTime.MaxValue.ToFileTimeUtc()

        ''' <summary>
        ''' rows のうち、oldPath の行と（フォルダなら）その配下の行を、newPath の下へ付け替えた新しい一覧（名前の変更の後。M3-16）。ほかの行・見出しはそのまま
        ''' （同じものを使う）。当てはまる行がなければ Nothing。比べるときは、末尾の区切りと大文字小文字を区別しない。
        ''' </summary>
        Public Shared Function Relocate(rows As IEnumerable(Of SearchResultRow), oldPath As String, newPath As String) As List(Of SearchResultRow)
            If rows Is Nothing Then Throw New ArgumentNullException(NameOf(rows))
            If String.IsNullOrEmpty(oldPath) Then Throw New ArgumentException("元のパスが空です。", NameOf(oldPath))
            If String.IsNullOrEmpty(newPath) Then Throw New ArgumentException("新しいパスが空です。", NameOf(newPath))
            Dim source As String = TrimSeparator(oldPath)
            Dim prefix As String = If(source.EndsWith("\", StringComparison.Ordinal), source, source & "\")
            Dim target As String = TrimSeparator(newPath)
            Dim result As New List(Of SearchResultRow)()
            Dim changed As Boolean = False
            For Each row As SearchResultRow In rows
                If row.Kind = SearchRowKind.Item Then
                    Dim fullPath As String = TrimSeparator(row.FullPath)
                    If String.Equals(fullPath, source, StringComparison.OrdinalIgnoreCase) Then
                        result.Add(row.WithPath(target))
                        changed = True
                        Continue For
                    End If
                    If fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) Then
                        result.Add(row.WithPath(If(target.EndsWith("\", StringComparison.Ordinal), target, target & "\") & fullPath.Substring(prefix.Length)))
                        changed = True
                        Continue For
                    End If
                End If
                result.Add(row)
            Next
            Return If(changed, result, Nothing)
        End Function

        ''' <summary>末尾の区切りを除く（ドライブの直下 <c>C:\</c> はそのまま）。</summary>
        Private Shared Function TrimSeparator(path As String) As String
            Return If(path.Length > 3, path.TrimEnd("\"c), path)
        End Function

        ''' <summary>
        ''' result の上位（<see cref="NameSearchResult.Top"/>。並べた順）を、表示用の行にする。検索したのと同じ読み取りのロックの中で呼ぶ。
        ''' 一致箇所の強調は <see cref="MatchHighlighter"/>（あいまい一致の項目は、一致した文字も）。quickAccess（検索に使った利用実績・ピンの写し）があれば、
        ''' ピンの別名に語が一致した行に別名を添える。あいまい一致の項目（並びの最後にまとまる）の上には、区切りの見出し（<see cref="SearchResultRow.FuzzyDivider"/>）を置く。
        ''' unavailableRoots（未接続のルートの番号。<see cref="IndexService.GetUnavailableRootIds"/>）のルートの項目は <see cref="SearchRowStatus.RootUnavailable"/>（M1-90）。
        ''' fullPathMode（フルパス照合で検索した。M3-33a）なら、ピンの別名は照合に使っていないので、別名を添えない。
        ''' </summary>
        Public Shared Function Create(index As NameIndex, result As NameSearchResult, query As SearchQuery, Optional quickAccess As QuickAccessSnapshot = Nothing,
                                      Optional cancellationToken As CancellationToken = Nothing,
                                      Optional unavailableRoots As ICollection(Of UShort) = Nothing,
                                      Optional fullPathMode As Boolean = False) As List(Of SearchResultRow)
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            If result Is Nothing Then Throw New ArgumentNullException(NameOf(result))
            If query Is Nothing Then Throw New ArgumentNullException(NameOf(query))
            Dim highlighter As New MatchHighlighter(query, index.Normalizer)
            Dim aliases As Dictionary(Of Integer, List(Of String)) = If(highlighter.HasNameTerms AndAlso Not fullPathMode, AliasesOf(index, quickAccess), Nothing)
            Dim rows As New List(Of SearchResultRow)(result.Top.Count)
            For i As Integer = 0 To result.Top.Count - 1
                If (i And 255) = 0 Then cancellationToken.ThrowIfCancellationRequested()
                Dim hit As SearchHit = result.Top(i)
                If hit.Quality = MatchQuality.Fuzzy AndAlso (i = 0 OrElse result.Top(i - 1).Quality <> MatchQuality.Fuzzy) Then rows.Add(SearchResultRow.FuzzyDivider())
                Dim entry As Integer = hit.EntryIndex
                Dim fullPath As String = index.GetFullPath(entry)
                Dim name As String = Nothing
                Dim location As String = Nothing
                ' ルートは、索引の名前（ルートのパス）の最後の部分を名前、その前を場所にする。ほかは、フルパスから名前（と区切り）を除いたものが場所
                SplitName(index, entry, fullPath, name, location)
                Dim flags As EntryFlags = index.GetFlags(entry)
                Dim isFile As Boolean = (flags And EntryFlags.Directory) = 0
                Dim lastWrite As Long = index.GetLastWriteTime(entry)
                Dim [alias] As String = Nothing
                Dim aliasHighlights As IReadOnlyList(Of TextRange) = Array.Empty(Of TextRange)()
                Dim candidates As List(Of String) = Nothing
                If aliases IsNot Nothing AndAlso aliases.TryGetValue(entry, candidates) Then
                    For Each candidate As String In candidates
                        Dim found As IReadOnlyList(Of TextRange) = highlighter.HighlightTerms(candidate)
                        If found.Count > 0 Then
                            [alias] = candidate
                            aliasHighlights = found
                            Exit For
                        End If
                    Next
                End If
                Dim rootId As UShort = index.GetRootId(entry)
                rows.Add(New SearchResultRow(fullPath, name, location, flags, rootId, index.GetSize(entry),
                                             If(lastWrite > 0 AndAlso lastWrite <= MaxFileTime, DateTime.FromFileTimeUtc(lastWrite), DateTime.MinValue), hit.Quality,
                                             If(hit.Quality = MatchQuality.Fuzzy, highlighter.HighlightFuzzy(name, isFile, [alias]), highlighter.Highlight(name, isFile)),
                                             [alias], aliasHighlights, SearchRowKind.Item, StatusOf(rootId, unavailableRoots)))
            Next
            Return rows
        End Function

        ''' <summary>
        ''' 候補表示の場所（M1-86）を、表示用の行にする（読み取りのロックの中で呼ぶ）。索引にある場所は索引の大きさ・更新日時で、ない場所は
        ''' <see cref="SearchRowStatus.NotIndexed"/> の行にする（有無は、呼び出し側が UI スレッドの外で確かめる）。並びは candidates のまま。
        ''' unavailableRoots のルートの項目は <see cref="SearchRowStatus.RootUnavailable"/>（M1-90）。索引は照合用の表記（<see cref="CandidatePath.Path"/>）で
        ''' 引き、表示用の表記（<see cref="CandidatePath.DisplayPath"/>）が照合用と違えば、行に添える（<see cref="SearchResultRow.DisplayPath"/>。07 §1 #315）。
        ''' </summary>
        Public Shared Function FromCandidates(index As NameIndex, candidates As IEnumerable(Of CandidatePath),
                                              Optional unavailableRoots As ICollection(Of UShort) = Nothing) As List(Of SearchResultRow)
            If candidates Is Nothing Then Throw New ArgumentNullException(NameOf(candidates))
            Dim rows As New List(Of SearchResultRow)()
            For Each candidate As CandidatePath In candidates
                Dim found As Integer = If(index Is Nothing, -1, index.FindPath(candidate.Path))
                Dim row As SearchResultRow = If(found < 0 OrElse index.IsDeleted(found),
                                                SearchResultRow.ForPath(candidate.Path, candidate.IsFolder, SearchRowStatus.NotIndexed),
                                                ForEntry(index, found, unavailableRoots))
                rows.Add(If(String.Equals(candidate.DisplayPath, candidate.Path, StringComparison.Ordinal), row, row.WithDisplayPath(candidate.DisplayPath)))
            Next
            Return rows
        End Function

        ''' <summary>
        ''' 索引の項目 entry の行（名前・場所・属性・大きさ・更新日時は索引のもの。強調なし）。読み取りのロックの中で呼ぶ。unavailableRoots のルートの項目は
        ''' <see cref="SearchRowStatus.RootUnavailable"/>。候補表示と本文検索の結果（M3-08）で使う。
        ''' </summary>
        Friend Shared Function ForEntry(index As NameIndex, entry As Integer, unavailableRoots As ICollection(Of UShort)) As SearchResultRow
            Dim fullPath As String = index.GetFullPath(entry)
            Dim name As String = Nothing
            Dim location As String = Nothing
            SplitName(index, entry, fullPath, name, location)
            Dim lastWrite As Long = index.GetLastWriteTime(entry)
            Dim rootId As UShort = index.GetRootId(entry)
            Return New SearchResultRow(fullPath, name, location, index.GetFlags(entry), rootId, index.GetSize(entry),
                                       If(lastWrite > 0 AndAlso lastWrite <= MaxFileTime, DateTime.FromFileTimeUtc(lastWrite), DateTime.MinValue),
                                       MatchQuality.None, Array.Empty(Of TextRange)(), Nothing, Array.Empty(Of TextRange)(), SearchRowKind.Item,
                                       StatusOf(rootId, unavailableRoots))
        End Function

        ''' <summary>索引にある項目の状態（ルートが未接続なら RootUnavailable）。</summary>
        Private Shared Function StatusOf(rootId As UShort, unavailableRoots As ICollection(Of UShort)) As SearchRowStatus
            Return If(unavailableRoots IsNot Nothing AndAlso unavailableRoots.Contains(rootId), SearchRowStatus.RootUnavailable, SearchRowStatus.Normal)
        End Function

        ''' <summary>項目の名前と場所（ルートのフォルダは、ルートのパスの最後の部分と、その前。表示と同じ規則）。</summary>
        Private Shared Sub SplitName(index As NameIndex, entry As Integer, fullPath As String, ByRef name As String, ByRef location As String)
            Dim parent As Integer = index.GetParent(entry)
            If parent < 0 Then
                Dim chars As Char() = fullPath.ToCharArray()
                Dim nameStart As Integer = RootName.NameStart(chars, 0, chars.Length)
                name = fullPath.Substring(nameStart)
                location = If(nameStart = 0, "", fullPath.Substring(0, nameStart).TrimEnd("\"c))
                If location.Length = 2 AndAlso location(1) = ":"c Then location &= "\"
            Else
                name = index.GetName(entry)
                Dim cut As Integer = fullPath.Length - name.Length - If(index.EndsWithSeparator(parent), 0, 1)
                location = If(cut > 0, fullPath.Substring(0, cut), index.GetFullPath(parent))
            End If
        End Sub

        ''' <summary>ピンの別名（表示用の元の表記）を、項目の番号ごとに引く（別名つきのピンだけ。索引にない・削除済みは除く）。</summary>
        Private Shared Function AliasesOf(index As NameIndex, quickAccess As QuickAccessSnapshot) As Dictionary(Of Integer, List(Of String))
            Dim aliases As New Dictionary(Of Integer, List(Of String))()
            If quickAccess Is Nothing Then Return aliases
            For Each pin As QuickAccessEntry In quickAccess.Entries.Values
                If Not pin.IsPinned OrElse String.IsNullOrWhiteSpace(pin.Alias) Then Continue For
                Dim found As Integer = index.FindPath(pin.Path)
                If found < 0 OrElse index.IsDeleted(found) Then Continue For
                Dim list As List(Of String) = Nothing
                If Not aliases.TryGetValue(found, list) Then
                    list = New List(Of String)()
                    aliases(found) = list
                End If
                list.Add(pin.Alias)
            Next
            Return aliases
        End Function

    End Class

End Namespace
