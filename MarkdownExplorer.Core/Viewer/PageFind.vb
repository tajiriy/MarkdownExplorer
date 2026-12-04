Imports System.Globalization
Imports MarkdownExplorer.Core.Search

Namespace Viewer

    ''' <summary>
    ''' ページ内検索（02 §7.4。M2-47）の照合。ページが渡した本文の文字（ブロックの境目に改行を入れたもの）を、名前検索と同じ正規化（§3.5。大文字小文字・
    ''' 全角半角・かな）にかけて、検索語の一致の範囲（元の文字の位置）を求める。正規化は 1 つの本文につき 1 回だけ行う（作るときに、UI スレッドの外で）。
    ''' </summary>
    Public NotInheritable Class PageFind

        ''' <summary>強調する一致の数の上限（それより多いときは、先頭からこの数まで）。</summary>
        Public Const MaxMatches As Integer = 5000

        Private ReadOnly _normalizer As TextNormalizer
        Private ReadOnly _normalized As NormalizedText

        ''' <summary>text は本文の文字、sequence はその本文の番号（ページの本文と突き合わせる）。</summary>
        Public Sub New(text As String, sequence As Integer, normalizer As TextNormalizer)
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If normalizer Is Nothing Then Throw New ArgumentNullException(NameOf(normalizer))
            _normalizer = normalizer
            _normalized = normalizer.NormalizeWithMap(text)
            Me.Sequence = sequence
            TextLength = text.Length
        End Sub

        ''' <summary>本文の番号。</summary>
        Public ReadOnly Property Sequence As Integer

        ''' <summary>本文の文字の長さ（ページが集め直した文字と同じかを、ページで確かめる）。</summary>
        Public ReadOnly Property TextLength As Integer

        ''' <summary>
        ''' query の一致の範囲（元の文字の位置。重ならない。前から順に、<see cref="MaxMatches"/> まで）。query が空・空白だけなら空。
        ''' </summary>
        Public Function Find(query As String) As List(Of TextRange)
            Dim matches As New List(Of TextRange)()
            If String.IsNullOrWhiteSpace(query) Then Return matches
            Dim key As String = _normalizer.Normalize(query)
            If key.Length = 0 Then Return matches
            Dim text As String = _normalized.Text
            Dim position As Integer = text.IndexOf(key, StringComparison.Ordinal)
            While position >= 0 AndAlso matches.Count < MaxMatches
                Dim range As TextRange = _normalized.ToOriginalRange(position, key.Length)
                ' 正規化で 1 文字が 2 文字以上になったところでは、前の一致と同じ元の文字にかかることがあるので、重ねない
                If matches.Count = 0 OrElse range.Start >= matches(matches.Count - 1).Start + matches(matches.Count - 1).Length Then matches.Add(range)
                position = text.IndexOf(key, position + key.Length, StringComparison.Ordinal)
            End While
            Return matches
        End Function

        ''' <summary>
        ''' 本文検索の語（02 §3.9 の「開いたとき」。M3-09）のどれかに一致する範囲（元の文字の位置）。語ごとの一致を位置の順に並べ、重なる・接する範囲を
        ''' 1 つにまとめる（<c>仕様</c> と <c>仕様書</c> など。<c>&lt;mark&gt;</c> を入れ子にしないため）。件数はまとめた後に数え、<see cref="MaxMatches"/> まで。
        ''' </summary>
        Public Function FindAll(terms As IEnumerable(Of String)) As List(Of TextRange)
            If terms Is Nothing Then Throw New ArgumentNullException(NameOf(terms))
            Dim ranges As New List(Of TextRange)()
            For Each term As String In terms.Distinct(StringComparer.Ordinal)
                ranges.AddRange(Find(term))
            Next
            Return TermHighlighter.Merge(ranges, MaxMatches)
        End Function

        ''' <summary>件数の表示（「3 / 12」。一致がなければ「見つかりません」。上限に達したら「3 / 5000+」）。index は 0 から。</summary>
        Public Shared Function Describe(index As Integer, count As Integer) As String
            If count <= 0 Then Return "見つかりません"
            Dim total As String = count.ToString(CultureInfo.InvariantCulture) & If(count >= MaxMatches, "+", "")
            Return (Math.Max(0, Math.Min(index, count - 1)) + 1).ToString(CultureInfo.InvariantCulture) & " / " & total
        End Function

    End Class

End Namespace
