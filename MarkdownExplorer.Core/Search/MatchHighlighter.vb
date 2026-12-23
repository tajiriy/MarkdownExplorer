Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess
Imports System.Text.RegularExpressions

Namespace Search

    ''' <summary>
    ''' 一致箇所の強調（02 §3.8、03 §1.2、M1-85。07 §1 #73）。名前に当てる語（除外でない名前の語。OR の中のものも）の現れる所をすべてと、
    ''' <c>ext:</c> の拡張子（ファイルの名前の末尾の「. + 拡張子」）と、正規表現の語（除外でないもの）が名前に一致した所を強調する。パスを含む語・
    ''' ワイルドカード・除外の語は強調しない（一致した場所が名前の中にあるとは限らないため）。名前の語は、照合と同じ正規化をかけて探し、元の表記の位置に戻す
    ''' （<see cref="TextNormalizer.NormalizeWithMap"/>）。正規表現は、照合と同じく元の表記に当てる（M3-32）。
    ''' 作った後は状態を変えないので、複数のスレッドから使ってよい。
    ''' </summary>
    Public NotInheritable Class MatchHighlighter

        Private ReadOnly _normalizer As TextNormalizer
        Private ReadOnly _terms As String()
        Private ReadOnly _extensions As String()

        ''' <summary>名前の語ごとの、あいまい一致（<see cref="_terms"/> と同じ並び。短い語は Nothing）。</summary>
        Private ReadOnly _fuzzy As FuzzyMatcher()

        ''' <summary>正規表現の語（除外でないもの。正しくないパターンは除く）。</summary>
        Private ReadOnly _regexes As Regex()

        Public Sub New(query As SearchQuery, normalizer As TextNormalizer)
            If query Is Nothing Then Throw New ArgumentNullException(NameOf(query))
            If normalizer Is Nothing Then Throw New ArgumentNullException(NameOf(normalizer))
            _normalizer = normalizer
            Dim terms As New List(Of String)()
            Dim extensions As New List(Of String)()
            Dim regexes As New List(Of Regex)()
            For Each term As QueryTerm In query.Terms
                If term.Negated Then Continue For
                Select Case term.Kind
                    Case TermKind.Name
                        Dim normalized As String = normalizer.Normalize(term.Argument)
                        If normalized.Length > 0 AndAlso Not terms.Contains(normalized) Then terms.Add(normalized)
                    Case TermKind.Regex
                        Try
                            regexes.Add(RegexPattern.Create(term.Argument))
                        Catch ex As SearchPatternException
                            ' 検索で知らせている（強調しないだけ）
                        End Try
                    Case TermKind.Extension
                        For Each extension As String In term.Extensions
                            Dim normalized As String = normalizer.Normalize(extension).TrimStart("."c)
                            If normalized.Length > 0 AndAlso Not extensions.Contains(normalized) Then extensions.Add(normalized)
                        Next
                End Select
            Next
            _terms = terms.ToArray()
            _extensions = extensions.ToArray()
            _regexes = regexes.ToArray()
            _fuzzy = _terms.Select(Function(term) If(term.Length >= FuzzyMatcher.MinimumLength, New FuzzyMatcher(term), Nothing)).ToArray()
        End Sub

        ''' <summary>名前に当てる語があるか（なければ、別名を添えることもない）。</summary>
        Public ReadOnly Property HasNameTerms As Boolean
            Get
                Return _terms.Length > 0
            End Get
        End Property

        ''' <summary>名前の中の強調する範囲（名前の語と、ファイルなら <c>ext:</c> の拡張子）。</summary>
        Public Function Highlight(name As String, isFile As Boolean) As IReadOnlyList(Of TextRange)
            Dim ranges As IReadOnlyList(Of TextRange) = Find(name, If(isFile, _extensions, Array.Empty(Of String)()))
            If _regexes.Length = 0 OrElse String.IsNullOrEmpty(name) Then Return ranges
            ' 正規表現が名前に一致した所（M3-32。空の一致は強調しない。時間の上限を超えたら、その正規表現は強調しない）
            Dim all As New List(Of TextRange)(ranges)
            For Each regex As Regex In _regexes
                Try
                    For Each found As Match In regex.Matches(name)
                        If found.Length > 0 Then all.Add(New TextRange(found.Index, found.Length))
                    Next
                Catch ex As RegexMatchTimeoutException
                    ' 強調しないだけ
                End Try
            Next
            Return Merge(all)
        End Function

        ''' <summary>
        ''' あいまい一致の項目の名前の強調する範囲（M3-31）。ふつうの強調（<see cref="Highlight"/>）に、名前に部分一致しない名前の語（3 文字以上）の、あいまい一致した
        ''' 文字を加える（02 §3.6 の例: <c>mdexp</c> → <b>M</b>ark<b>d</b>own<b>Exp</b>lorer）。alias（行に添えるピンの別名）に部分一致する語は、別名で満たしたので加えない。
        ''' </summary>
        Public Function HighlightFuzzy(name As String, isFile As Boolean, Optional [alias] As String = Nothing) As IReadOnlyList(Of TextRange)
            Dim ranges As New List(Of TextRange)(Highlight(name, isFile))
            If String.IsNullOrEmpty(name) Then Return ranges
            Dim normalized As NormalizedText = _normalizer.NormalizeWithMap(name)
            Dim chars As Char() = normalized.Text.ToCharArray()
            ' 別名に部分一致した語は、別名で満たしたので、名前のあいまい一致は強調しない
            Dim aliasText As String = If(String.IsNullOrEmpty([alias]), Nothing, _normalizer.Normalize([alias]))
            For i As Integer = 0 To _terms.Length - 1
                If _fuzzy(i) Is Nothing OrElse normalized.Text.IndexOf(_terms(i), StringComparison.Ordinal) >= 0 Then Continue For
                If aliasText IsNot Nothing AndAlso aliasText.IndexOf(_terms(i), StringComparison.Ordinal) >= 0 Then Continue For
                Dim positions As Integer() = _fuzzy(i).Positions(chars, 0, chars.Length)
                If positions Is Nothing Then Continue For
                For Each position As Integer In positions
                    ranges.Add(normalized.ToOriginalRange(position, 1))
                Next
            Next
            Return Merge(ranges)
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
