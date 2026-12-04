Namespace Search

    ''' <summary>
    ''' 複数の語の一致の範囲を集めて、強調する範囲にする（本文検索の抜粋の強調〔M3-07〕・開いたときの強調〔M3-09〕。02 §3.9・04 §6）。照合は名前検索と
    ''' 同じ正規化（<see cref="TextNormalizer"/>。大文字小文字・全角半角と、設定が ON ならかな）で、ページ内検索（<c>PageFind</c>）と同じ。語ごとの一致を
    ''' 位置の順に並べ、重なる・接する範囲を 1 つにまとめる（<c>仕様</c> と <c>仕様書</c> など。<c>&lt;mark&gt;</c> を入れ子にしないため）。
    ''' </summary>
    Public NotInheritable Class TermHighlighter

        Private Sub New()
        End Sub

        ''' <summary>
        ''' text の中の、terms のどれかに一致する範囲（元の文字の位置。位置の順で、重ならず、接しない）。まとめた後の範囲を、先頭から limit 件まで返す
        ''' （語ごとの一致も limit 件で打ち切る）。空・空白だけの語は使わない。
        ''' </summary>
        Public Shared Function FindAll(text As String, terms As IEnumerable(Of String), normalizer As TextNormalizer, Optional limit As Integer = 5000) As List(Of TextRange)
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If terms Is Nothing Then Throw New ArgumentNullException(NameOf(terms))
            If normalizer Is Nothing Then Throw New ArgumentNullException(NameOf(normalizer))
            Dim ranges As New List(Of TextRange)()
            If text.Length = 0 OrElse limit <= 0 Then Return ranges
            Dim normalized As NormalizedText = normalizer.NormalizeWithMap(text)
            Dim keys As New HashSet(Of String)(StringComparer.Ordinal)
            For Each term As String In terms
                If String.IsNullOrWhiteSpace(term) Then Continue For
                Dim key As String = normalizer.Normalize(term)
                If key.Length = 0 OrElse Not keys.Add(key) Then Continue For
                Dim count As Integer = 0
                Dim position As Integer = normalized.Text.IndexOf(key, StringComparison.Ordinal)
                While position >= 0 AndAlso count < limit
                    ranges.Add(normalized.ToOriginalRange(position, key.Length))
                    count += 1
                    position = normalized.Text.IndexOf(key, position + 1, StringComparison.Ordinal)
                End While
            Next
            Return Merge(ranges, limit)
        End Function

        ''' <summary>範囲を位置の順に並べ、重なる・接するものを 1 つにまとめて、先頭から limit 件まで返す。</summary>
        Public Shared Function Merge(ranges As IEnumerable(Of TextRange), Optional limit As Integer = Integer.MaxValue) As List(Of TextRange)
            If ranges Is Nothing Then Throw New ArgumentNullException(NameOf(ranges))
            Dim sorted As List(Of TextRange) = ranges.Where(Function(range) range.Length > 0).OrderBy(Function(range) range.Start).ThenBy(Function(range) range.Length).ToList()
            Dim merged As New List(Of TextRange)()
            For Each range As TextRange In sorted
                If merged.Count > 0 Then
                    Dim last As TextRange = merged(merged.Count - 1)
                    Dim lastEnd As Integer = last.Start + last.Length
                    If range.Start <= lastEnd Then
                        merged(merged.Count - 1) = New TextRange(last.Start, Math.Max(lastEnd, range.Start + range.Length) - last.Start)
                        Continue For
                    End If
                    If merged.Count >= limit Then Exit For
                End If
                merged.Add(range)
            Next
            Return merged
        End Function

    End Class

End Namespace
