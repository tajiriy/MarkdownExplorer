Imports System.Threading
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess

Namespace Search

    ''' <summary>
    ''' 検索結果の 1 行（表示用。02 §3.8、M1-85）。索引の読み取りのロックの中で作り、ロックの外では索引の番号を使わずにこれだけで表示する。
    ''' </summary>
    Public NotInheritable Class SearchResultRow

        Friend Sub New(fullPath As String, name As String, location As String, flags As EntryFlags, rootId As UShort, size As Long, lastWriteTimeUtc As DateTime,
                       quality As MatchQuality, nameHighlights As IReadOnlyList(Of TextRange), [alias] As String, aliasHighlights As IReadOnlyList(Of TextRange))
            Me.FullPath = fullPath
            Me.Name = name
            Me.Location = location
            Me.Flags = flags
            Me.RootId = rootId
            Me.Size = size
            Me.LastWriteTimeUtc = lastWriteTimeUtc
            Me.Quality = quality
            Me.NameHighlights = nameHighlights
            Me.Alias = [alias]
            Me.AliasHighlights = aliasHighlights
        End Sub

        ''' <summary>表示用のフルパス（開くときに使う）。</summary>
        Public ReadOnly Property FullPath As String

        ''' <summary>
        ''' 名前。ルートのフォルダは、ルートのパスの最後の部分（ドライブの直下・共有はパス全体。<see cref="RootName"/>。07 §1 #47）。
        ''' </summary>
        Public ReadOnly Property Name As String

        ''' <summary>場所（親のフォルダの表示用のフルパス。ルートのフォルダは、ルートのパスの名前より前の部分。ドライブの直下・共有は空）。</summary>
        Public ReadOnly Property Location As String

        Public ReadOnly Property Flags As EntryFlags
        Public ReadOnly Property RootId As UShort

        ''' <summary>フォルダか。</summary>
        Public ReadOnly Property IsFolder As Boolean
            Get
                Return (Flags And EntryFlags.Directory) <> 0
            End Get
        End Property

        ''' <summary>大きさ（バイト。フォルダは 0）。</summary>
        Public ReadOnly Property Size As Long

        ''' <summary>更新日時（UTC。分からなければ <see cref="DateTime.MinValue"/>）。</summary>
        Public ReadOnly Property LastWriteTimeUtc As DateTime

        ''' <summary>一致の質。</summary>
        Public ReadOnly Property Quality As MatchQuality

        ''' <summary>名前の中の、強調する範囲（<see cref="Name"/> の中の位置。始まりの順で、重ならない）。</summary>
        Public ReadOnly Property NameHighlights As IReadOnlyList(Of TextRange)

        ''' <summary>ピンの別名に一致した語があれば、その別名（名前の後ろに添える。02 §3.8。なければ Nothing）。</summary>
        Public ReadOnly Property [Alias] As String

        ''' <summary>別名の中の、強調する範囲（別名がなければ空）。</summary>
        Public ReadOnly Property AliasHighlights As IReadOnlyList(Of TextRange)

    End Class

    ''' <summary>検索結果を表示用の行にする（02 §3.8、M1-85）。</summary>
    Public NotInheritable Class SearchResultRows

        Private Sub New()
        End Sub

        ''' <summary>DateTime で表せる最後の FILETIME（これより後の値は、壊れた更新日時として「分からない」にする）。</summary>
        Private Shared ReadOnly MaxFileTime As Long = DateTime.MaxValue.ToFileTimeUtc()

        ''' <summary>
        ''' result の上位（<see cref="NameSearchResult.Top"/>。並べた順）を、表示用の行にする。検索したのと同じ読み取りのロックの中で呼ぶ。
        ''' 一致箇所の強調は <see cref="MatchHighlighter"/>。quickAccess（検索に使った利用実績・ピンの写し）があれば、ピンの別名に語が一致した行に別名を添える。
        ''' </summary>
        Public Shared Function Create(index As NameIndex, result As NameSearchResult, query As SearchQuery, Optional quickAccess As QuickAccessSnapshot = Nothing,
                                      Optional cancellationToken As CancellationToken = Nothing) As List(Of SearchResultRow)
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            If result Is Nothing Then Throw New ArgumentNullException(NameOf(result))
            If query Is Nothing Then Throw New ArgumentNullException(NameOf(query))
            Dim highlighter As New MatchHighlighter(query, index.Normalizer)
            Dim aliases As Dictionary(Of Integer, List(Of String)) = If(highlighter.HasNameTerms, AliasesOf(index, quickAccess), Nothing)
            Dim rows As New List(Of SearchResultRow)(result.Top.Count)
            For i As Integer = 0 To result.Top.Count - 1
                If (i And 255) = 0 Then cancellationToken.ThrowIfCancellationRequested()
                Dim hit As SearchHit = result.Top(i)
                Dim entry As Integer = hit.EntryIndex
                Dim fullPath As String = index.GetFullPath(entry)
                Dim parent As Integer = index.GetParent(entry)
                Dim name As String
                Dim location As String
                If parent < 0 Then
                    ' ルート: 索引の名前はルートのパス。最後の部分を名前、その前を場所にする
                    Dim chars As Char() = fullPath.ToCharArray()
                    Dim nameStart As Integer = RootName.NameStart(chars, 0, chars.Length)
                    name = fullPath.Substring(nameStart)
                    location = If(nameStart = 0, "", fullPath.Substring(0, nameStart).TrimEnd("\"c))
                    ' ドライブの直下が親（D:\docs）なら、場所は D:\ のまま
                    If location.Length = 2 AndAlso location(1) = ":"c Then location &= "\"
                Else
                    name = index.GetName(entry)
                    ' 場所はフルパスから名前（と区切り）を除いたもの（親のパスを組み立て直さない。親がドライブの直下なら区切りは残す）
                    Dim cut As Integer = fullPath.Length - name.Length - If(index.EndsWithSeparator(parent), 0, 1)
                    location = If(cut > 0, fullPath.Substring(0, cut), index.GetFullPath(parent))
                End If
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
                rows.Add(New SearchResultRow(fullPath, name, location, flags, index.GetRootId(entry), index.GetSize(entry),
                                             If(lastWrite > 0 AndAlso lastWrite <= MaxFileTime, DateTime.FromFileTimeUtc(lastWrite), DateTime.MinValue), hit.Quality,
                                             highlighter.Highlight(name, isFile), [alias], aliasHighlights))
            Next
            Return rows
        End Function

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

    ''' <summary>
    ''' 一致箇所の強調（02 §3.8、03 §1.2、M1-85。07 §1 #73）。名前に当てる語（除外でない名前の語。OR の中のものも）の現れる所をすべてと、
    ''' <c>ext:</c> の拡張子（ファイルの名前の末尾の「. + 拡張子」）を強調する。パスを含む語・ワイルドカード・除外の語は強調しない
    ''' （一致した場所が名前の中にあるとは限らないため）。照合と同じ正規化をかけて探し、元の表記の位置に戻す（<see cref="TextNormalizer.NormalizeWithMap"/>）。
    ''' 作った後は状態を変えないので、複数のスレッドから使ってよい。
    ''' </summary>
    Public NotInheritable Class MatchHighlighter

        Private ReadOnly _normalizer As TextNormalizer
        Private ReadOnly _terms As String()
        Private ReadOnly _extensions As String()

        Public Sub New(query As SearchQuery, normalizer As TextNormalizer)
            If query Is Nothing Then Throw New ArgumentNullException(NameOf(query))
            If normalizer Is Nothing Then Throw New ArgumentNullException(NameOf(normalizer))
            _normalizer = normalizer
            Dim terms As New List(Of String)()
            Dim extensions As New List(Of String)()
            For Each term As QueryTerm In query.Terms
                If term.Negated Then Continue For
                Select Case term.Kind
                    Case TermKind.Name
                        Dim normalized As String = normalizer.Normalize(term.Argument)
                        If normalized.Length > 0 AndAlso Not terms.Contains(normalized) Then terms.Add(normalized)
                    Case TermKind.Extension
                        For Each extension As String In term.Extensions
                            Dim normalized As String = normalizer.Normalize(extension).TrimStart("."c)
                            If normalized.Length > 0 AndAlso Not extensions.Contains(normalized) Then extensions.Add(normalized)
                        Next
                End Select
            Next
            _terms = terms.ToArray()
            _extensions = extensions.ToArray()
        End Sub

        ''' <summary>名前に当てる語があるか（なければ、別名を添えることもない）。</summary>
        Public ReadOnly Property HasNameTerms As Boolean
            Get
                Return _terms.Length > 0
            End Get
        End Property

        ''' <summary>名前の中の強調する範囲（名前の語と、ファイルなら <c>ext:</c> の拡張子）。</summary>
        Public Function Highlight(name As String, isFile As Boolean) As IReadOnlyList(Of TextRange)
            Return Find(name, If(isFile, _extensions, Array.Empty(Of String)()))
        End Function

        ''' <summary>text（ピンの別名など）の中の、名前の語の現れる範囲。</summary>
        Public Function HighlightTerms(text As String) As IReadOnlyList(Of TextRange)
            Return Find(text, Array.Empty(Of String)())
        End Function

        Private Function Find(text As String, extensions As String()) As IReadOnlyList(Of TextRange)
            If String.IsNullOrEmpty(text) OrElse (_terms.Length = 0 AndAlso extensions.Length = 0) Then Return Array.Empty(Of TextRange)()
            Dim normalized As NormalizedText = _normalizer.NormalizeWithMap(text)
            Dim ranges As New List(Of TextRange)()
            For Each term As String In _terms
                Dim position As Integer = normalized.Text.IndexOf(term, StringComparison.Ordinal)
                While position >= 0
                    ranges.Add(normalized.ToOriginalRange(position, term.Length))
                    position = normalized.Text.IndexOf(term, position + term.Length, StringComparison.Ordinal)
                End While
            Next
            For Each extension As String In extensions
                Dim suffix As String = "." & extension
                If normalized.Text.Length > suffix.Length AndAlso normalized.Text.EndsWith(suffix, StringComparison.Ordinal) Then
                    ranges.Add(normalized.ToOriginalRange(normalized.Text.Length - suffix.Length, suffix.Length))
                End If
            Next
            Return Merge(ranges)
        End Function

        ''' <summary>範囲を始まりの順に並べ、重なる・接するものをつなぐ。</summary>
        Private Shared Function Merge(ranges As List(Of TextRange)) As IReadOnlyList(Of TextRange)
            If ranges.Count = 0 Then Return Array.Empty(Of TextRange)()
            ranges.Sort(Function(x, y) x.Start.CompareTo(y.Start))
            Dim merged As New List(Of TextRange)()
            Dim start As Integer = ranges(0).Start
            Dim [end] As Integer = ranges(0).Start + ranges(0).Length
            For i As Integer = 1 To ranges.Count - 1
                If ranges(i).Start <= [end] Then
                    [end] = Math.Max([end], ranges(i).Start + ranges(i).Length)
                Else
                    merged.Add(New TextRange(start, [end] - start))
                    start = ranges(i).Start
                    [end] = ranges(i).Start + ranges(i).Length
                End If
            Next
            merged.Add(New TextRange(start, [end] - start))
            Return merged
        End Function

    End Class

End Namespace
