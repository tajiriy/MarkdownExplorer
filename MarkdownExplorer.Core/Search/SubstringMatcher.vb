Imports System.Globalization
Imports MarkdownExplorer.Core.Index

Namespace Search

    ''' <summary>
    ''' 名前の部分一致（04 §5、M1-65）。検索用の名前（正規化したもの）の中に、同じ正規化をかけた語が含まれるかを序数比較で調べ、
    ''' 一致の質（<see cref="MatchQuality"/>）を決める。文字列を作らず、名前プールの文字の配列を直接読む。状態を持たないので、
    ''' 複数のスレッドから同時に使ってよい。
    '''
    ''' 一致の質（02 §3.7、07 §1 #47）:
    ''' - 完全一致: 名前全体が語と同じ。ファイルは、最後の拡張子を除いた名前が語と同じときも（<c>readme</c> で <c>readme.md</c>）。
    ''' - 前方一致: 名前の先頭で一致。
    ''' - 単語の先頭で一致: どこかの一致箇所が単語の先頭（<see cref="IsWordStart"/>）。最初の一致箇所が単語の途中でも、後ろの一致箇所を調べる
    '''   （<c>aspec_spec</c> の <c>spec</c>）。
    ''' - 部分一致: それ以外。
    ''' </summary>
    Public NotInheritable Class SubstringMatcher

        Private ReadOnly _pattern As Char()

        ''' <param name="normalizedTerm">索引と同じ正規化をかけた語（<see cref="TextNormalizer.Normalize"/>）。空なら、どの名前にも部分一致する。</param>
        Public Sub New(normalizedTerm As String)
            If normalizedTerm Is Nothing Then Throw New ArgumentNullException(NameOf(normalizedTerm))
            _pattern = normalizedTerm.ToCharArray()
        End Sub

        ''' <summary>語（正規化したもの）。</summary>
        Public ReadOnly Property Pattern As String
            Get
                Return New String(_pattern)
            End Get
        End Property

        ''' <summary>
        ''' chars の start から length 文字の中で、from 文字目以降に語が最初に現れる位置（start からの数。なければ -1）。序数比較で、
        ''' 先頭の文字で当たりを付けてから比べる（技術検証 T2 の M0-13）。
        ''' </summary>
        Public Function IndexOf(chars As Char(), start As Integer, length As Integer, Optional from As Integer = 0) As Integer
            Dim m As Integer = _pattern.Length
            If m = 0 Then Return If(from <= length, from, -1)
            Dim first As Char = _pattern(0)
            Dim lastStart As Integer = start + length - m
            For s As Integer = start + from To lastStart
                If chars(s) <> first Then Continue For
                Dim k As Integer = 1
                While k < m AndAlso chars(s + k) = _pattern(k)
                    k += 1
                End While
                If k = m Then Return s - start
            Next
            Return -1
        End Function

        ''' <summary>
        ''' a（aStart から aLength 文字）+ <c>\</c> + b（bStart から bLength 文字）をつないだものの中で、from 文字目以降に語が最初に現れる位置
        ''' （つないだものの先頭からの数。なければ -1）。insertSeparator が False なら（親がドライブの直下 <c>C:\</c>。<see cref="NameIndex.EndsWithSeparator"/>）
        ''' <c>\</c> を足さない。つないだ文字列は作らない（親のフォルダのパス + 名前で、項目のフルパスを表すため。M1-66）。
        ''' </summary>
        Public Function IndexOfJoined(a As Char(), aStart As Integer, aLength As Integer, insertSeparator As Boolean,
                                      b As Char(), bStart As Integer, bLength As Integer, Optional from As Integer = 0) As Integer
            Dim separator As Integer = If(insertSeparator, 1, 0)
            Dim total As Integer = aLength + separator + bLength
            Dim m As Integer = _pattern.Length
            If m = 0 Then Return If(from <= total, from, -1)
            For s As Integer = from To total - m
                Dim k As Integer = 0
                While k < m
                    Dim p As Integer = s + k
                    Dim c As Char
                    If p < aLength Then
                        c = a(aStart + p)
                    ElseIf p < aLength + separator Then
                        c = "\"c
                    Else
                        c = b(bStart + p - aLength - separator)
                    End If
                    If c <> _pattern(k) Then Exit While
                    k += 1
                End While
                If k = m Then Return s
            Next
            Return -1
        End Function

        ''' <summary>
        ''' 検索用の名前（normalized の normalizedStart から normalizedLength 文字）に対する一致の質。一致しなければ <see cref="MatchQuality.None"/>。
        ''' display は表示用の名前（元の表記）で、大文字の境界（<c>MarkdownExplorer</c> の <c>E</c>）を見るために使う（Nothing なら見ない）。
        ''' isFile が True なら、最後の拡張子を除いた名前が語と同じときも完全一致にする（<c>readme</c> で <c>readme.md</c>）。
        ''' </summary>
        Public Function Match(normalized As Char(), normalizedStart As Integer, normalizedLength As Integer,
                              display As Char(), displayStart As Integer, displayLength As Integer, isFile As Boolean) As MatchQuality
            If _pattern.Length = 0 Then Return MatchQuality.Substring
            Dim position As Integer = IndexOf(normalized, normalizedStart, normalizedLength)
            If position < 0 Then Return MatchQuality.None
            If position = 0 Then
                If normalizedLength = _pattern.Length OrElse (isFile AndAlso IsExtension(normalized, normalizedStart + _pattern.Length, normalizedLength - _pattern.Length)) Then
                    Return MatchQuality.Exact
                End If
                Return MatchQuality.Prefix
            End If
            While position >= 0
                If IsWordStart(normalized, normalizedStart, normalizedLength, position, display, displayStart, displayLength) Then Return MatchQuality.WordStart
                position = IndexOf(normalized, normalizedStart, normalizedLength, position + 1)
            End While
            Return MatchQuality.Substring
        End Function

        ''' <summary>chars の start から length 文字が、最後の拡張子（<c>.</c> で始まり、ほかに <c>.</c> を含まない）か。</summary>
        Private Shared Function IsExtension(chars As Char(), start As Integer, length As Integer) As Boolean
            If length <= 0 OrElse chars(start) <> "."c Then Return False
            For i As Integer = start + 1 To start + length - 1
                If chars(i) = "."c Then Return False
            Next
            Return True
        End Function

        ''' <summary>
        ''' 検索用の名前の position 文字目が単語の先頭か（07 §1 #47）。次のどれかなら単語の先頭とする。
        ''' - 名前の先頭。
        ''' - 直前の文字が英字・数字・ほかの文字（かな・漢字など）のどれでもない（<c>_</c> <c>-</c> <c>.</c> 空白 <c>(</c> などの後）。
        ''' - 直前の文字と種類が違う（英字・数字・ほかの文字・記号の 4 種類。<c>report2026</c> の <c>2026</c>、<c>見積report</c> の <c>report</c>、
        '''   <c>spec.md</c> の <c>.md</c>）。
        ''' - 表示用の名前で、小文字の後の大文字（<c>MarkdownExplorer</c> の <c>E</c>。大文字の連続〔<c>HTMLParser</c>〕は 1 語とみなす）。
        '''   正規化で名前の長さが変わらず、その位置の 2 文字を小文字にすると検索用の名前の文字と同じとき（位置がずれていない）だけ見る。
        ''' かな・漢字の間（<c>議事録まとめ</c> の <c>まとめ</c>）は単語の境目にしない（日本語の単語の境目は文字の種類では決まらず、かなの同一視で
        ''' ひらがなとカタカナの違いも消えるため）。
        ''' </summary>
        Public Shared Function IsWordStart(normalized As Char(), normalizedStart As Integer, normalizedLength As Integer, position As Integer,
                                           display As Char(), displayStart As Integer, displayLength As Integer) As Boolean
            If position = 0 Then Return True
            Dim previous As Char = normalized(normalizedStart + position - 1)
            Dim current As Char = normalized(normalizedStart + position)
            Dim previousKind As CharKind = KindOf(previous)
            If previousKind = CharKind.Symbol OrElse previousKind <> KindOf(current) Then Return True
            If display IsNot Nothing AndAlso displayLength = normalizedLength Then
                Dim displayPrevious As Char = display(displayStart + position - 1)
                Dim displayCurrent As Char = display(displayStart + position)
                If Char.IsUpper(displayCurrent) AndAlso Char.IsLower(displayPrevious) AndAlso
                    Char.ToLowerInvariant(displayCurrent) = current AndAlso Char.ToLowerInvariant(displayPrevious) = previous Then
                    Return True
                End If
            End If
            Return False
        End Function

        ''' <summary>単語の境目を決める文字の種類。</summary>
        Private Enum CharKind As Byte
            Symbol
            Digit
            AsciiLetter
            OtherLetter
        End Enum

        Private Shared Function KindOf(c As Char) As CharKind
            If c < ChrW(128) Then
                If (c >= "a"c AndAlso c <= "z"c) OrElse (c >= "A"c AndAlso c <= "Z"c) Then Return CharKind.AsciiLetter
                If c >= "0"c AndAlso c <= "9"c Then Return CharKind.Digit
                Return CharKind.Symbol
            End If
            If Char.IsDigit(c) Then Return CharKind.Digit
            ' サロゲート（CJK 拡張 B の漢字など）は、対の 2 文字を同じ単語に入れるため、ほかの文字とみなす
            If Char.IsLetter(c) OrElse Char.IsSurrogate(c) Then Return CharKind.OtherLetter
            ' 結合文字（濁点など）は、前の文字と同じ単語に入れる
            Select Case Char.GetUnicodeCategory(c)
                Case UnicodeCategory.NonSpacingMark, UnicodeCategory.SpacingCombiningMark, UnicodeCategory.EnclosingMark
                    Return CharKind.OtherLetter
            End Select
            Return CharKind.Symbol
        End Function

    End Class

End Namespace
