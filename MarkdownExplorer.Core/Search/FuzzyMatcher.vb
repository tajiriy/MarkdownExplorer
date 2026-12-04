Imports System.Globalization

Namespace Search

    ''' <summary>
    ''' 名前のあいまい一致（02 §3.6、04 §5。M3-30）。検索用の名前（正規化したもの）に、同じ正規化をかけた語の文字が「飛び飛びに、順番どおり」含まれれば一致とし、
    ''' fzf 風のスコアを付ける。文字列を作らず、名前プールの文字の配列を直接読む。状態を持たないので、複数のスレッドから同時に使ってよい。
    '''
    ''' 一致の探し方は fzf の v1（線形）にならう: 前から貪欲に語の文字を探して一致の終わりを決め、そこから後ろ向きに語の文字を探して始まりを詰める（いちばん
    ''' 短い区間に近いものを、名前の長さに比例する手間で求める）。スコアは、その区間を前から見て、語の文字が一致するたびに加点し、間の文字ごとに減点する。
    ''' 加点は、単語の先頭（名前の先頭・区切り文字〔<c>_</c> <c>-</c> <c>.</c> 空白など〕の直後）、大文字の境界（表示用の名前の小文字の後の大文字）・数字の始まり・
    ''' 英字とほかの文字（かな・漢字など）の境目、連続した一致で大きくする（02 §3.6）。語の最初の文字の加点は倍にする。
    ''' 文字は UTF-16 の 1 単位（<see cref="Char"/>）ごとに比べる（サロゲート対の文字は、高位と低位が別々に順番どおり含まれれば一致とみなす。
    ''' 別々の文字の半分どうしで一致することがあるが、あいまい一致の下位に出るだけなので許す）。
    ''' </summary>
    Public NotInheritable Class FuzzyMatcher

        ''' <summary>あいまい一致が働く語の長さ（正規化した後の文字数。02 §3.6 の「各語が 3 文字以上」）。</summary>
        Public Const MinimumLength As Integer = 3

        Private Const ScoreMatch As Integer = 16
        Private Const ScoreGapStart As Integer = -3
        Private Const ScoreGapExtension As Integer = -1
        Private Const BonusBoundary As Integer = ScoreMatch \ 2
        Private Const BonusNonWord As Integer = ScoreMatch \ 2
        Private Const BonusCamel As Integer = BonusBoundary - 1
        Private Const BonusConsecutive As Integer = -(ScoreGapStart + ScoreGapExtension)
        Private Const BonusFirstCharMultiplier As Integer = 2

        Private ReadOnly _pattern As Char()

        ''' <param name="normalizedTerm">索引と同じ正規化をかけた語（<see cref="TextNormalizer.Normalize"/>）。空にはしない。</param>
        Public Sub New(normalizedTerm As String)
            If normalizedTerm Is Nothing Then Throw New ArgumentNullException(NameOf(normalizedTerm))
            If normalizedTerm.Length = 0 Then Throw New ArgumentException("空の語では、あいまい一致を探せません。", NameOf(normalizedTerm))
            _pattern = normalizedTerm.ToCharArray()
        End Sub

        ''' <summary>
        ''' 検索用の名前（normalized の normalizedStart から normalizedLength 文字）に、語の文字が順番どおりに含まれれば True を返し、score にスコア（大きいほど良い）を
        ''' 入れる。display は表示用の名前（元の表記）で、大文字の境界を見るために使う（Nothing なら見ない。正規化で長さが変わった名前でも見ない）。
        ''' </summary>
        Public Function Match(normalized As Char(), normalizedStart As Integer, normalizedLength As Integer,
                              display As Char(), displayStart As Integer, displayLength As Integer, ByRef score As Integer) As Boolean
            score = 0
            Dim first As Integer
            Dim last As Integer
            If Not FindWindow(normalized, normalizedStart, normalizedLength, first, last) Then Return False
            Dim useDisplay As Boolean = display IsNot Nothing AndAlso displayLength = normalizedLength
            score = Calculate(normalized, normalizedStart, display, displayStart, useDisplay, first, last)
            Return True
        End Function

        ''' <summary>
        ''' 一致した文字の位置（normalizedStart からの数。スコアを付けるときと同じく、一致の区間を前から見て語の文字に当てたもの。一覧で強調する。M3-31）。
        ''' 一致しなければ Nothing。
        ''' </summary>
        Public Function Positions(normalized As Char(), normalizedStart As Integer, normalizedLength As Integer) As Integer()
            Dim first As Integer
            Dim last As Integer
            If Not FindWindow(normalized, normalizedStart, normalizedLength, first, last) Then Return Nothing
            Dim result As Integer() = New Integer(_pattern.Length - 1) {}
            Dim p As Integer = 0
            For i As Integer = first To last
                If p < _pattern.Length AndAlso normalized(normalizedStart + i) = _pattern(p) Then
                    result(p) = i
                    p += 1
                End If
            Next
            Return result
        End Function

        ''' <summary>
        ''' 一致の区間（名前の中の位置 first〜last）を探す。前から貪欲に語の文字を探して一致の終わりを決め、そこから後ろ向きに探して始まりを詰める（fzf の v1）。
        ''' 語の文字が順番どおりに含まれなければ False。
        ''' </summary>
        Private Function FindWindow(normalized As Char(), normalizedStart As Integer, normalizedLength As Integer, ByRef first As Integer, ByRef last As Integer) As Boolean
            first = 0
            last = -1
            Dim m As Integer = _pattern.Length
            If m > normalizedLength Then Return False
            ' 前から: 語の最後の文字が一致した位置（一致の終わり）
            Dim p As Integer = 0
            For i As Integer = 0 To normalizedLength - 1
                If normalized(normalizedStart + i) = _pattern(p) Then
                    p += 1
                    If p = m Then
                        last = i
                        Exit For
                    End If
                End If
            Next
            If last < 0 Then Return False
            ' 後ろから: 一致の始まりを詰める
            p = m - 1
            For i As Integer = last To 0 Step -1
                If normalized(normalizedStart + i) = _pattern(p) Then
                    p -= 1
                    If p < 0 Then
                        first = i
                        Exit For
                    End If
                End If
            Next
            Return True
        End Function

        ''' <summary>区間 first〜last（名前の中の位置）を前から見て、スコアを求める。</summary>
        Private Function Calculate(normalized As Char(), normalizedStart As Integer, display As Char(), displayStart As Integer, useDisplay As Boolean,
                                   first As Integer, last As Integer) As Integer
            Dim total As Integer = 0
            Dim p As Integer = 0
            Dim inGap As Boolean = False
            Dim consecutive As Integer = 0
            Dim firstBonus As Integer = 0
            Dim previous As CharClass = If(first = 0, CharClass.Delimiter, ClassAt(normalized, normalizedStart, display, displayStart, useDisplay, first - 1))
            For i As Integer = first To last
                Dim current As CharClass = ClassAt(normalized, normalizedStart, display, displayStart, useDisplay, i)
                If p < _pattern.Length AndAlso normalized(normalizedStart + i) = _pattern(p) Then
                    total += ScoreMatch
                    Dim bonus As Integer = BonusFor(previous, current)
                    If consecutive = 0 Then
                        firstBonus = bonus
                    Else
                        ' 連続した一致は、連続の始まりの加点（単語の先頭なら、その加点）を引き継ぐ
                        If bonus >= BonusBoundary AndAlso bonus > firstBonus Then firstBonus = bonus
                        bonus = Math.Max(Math.Max(bonus, firstBonus), BonusConsecutive)
                    End If
                    total += If(p = 0, bonus * BonusFirstCharMultiplier, bonus)
                    inGap = False
                    consecutive += 1
                    p += 1
                Else
                    total += If(inGap, ScoreGapExtension, ScoreGapStart)
                    inGap = True
                    consecutive = 0
                    firstBonus = 0
                End If
                previous = current
            Next
            Return total
        End Function

        ''' <summary>直前の文字の種類 previous の後の、current の文字の加点。</summary>
        Private Shared Function BonusFor(previous As CharClass, current As CharClass) As Integer
            If current = CharClass.Delimiter Then Return BonusNonWord
            If previous = CharClass.Delimiter Then Return BonusBoundary
            If previous = CharClass.Lower AndAlso current = CharClass.Upper Then Return BonusCamel
            If current = CharClass.Number AndAlso previous <> CharClass.Number Then Return BonusCamel
            ' 英字とほかの文字（かな・漢字など）の境目（例: 見積report の r）
            If IsAscii(previous) <> IsAscii(current) AndAlso previous <> CharClass.Number AndAlso current <> CharClass.Number Then Return BonusCamel
            Return 0
        End Function

        Private Shared Function IsAscii(value As CharClass) As Boolean
            Return value = CharClass.Lower OrElse value = CharClass.Upper
        End Function

        ''' <summary>名前の position 文字目の種類（大文字は、表示用の名前を見てよいときだけ）。</summary>
        Private Shared Function ClassAt(normalized As Char(), normalizedStart As Integer, display As Char(), displayStart As Integer, useDisplay As Boolean,
                                        position As Integer) As CharClass
            Dim c As Char = normalized(normalizedStart + position)
            If c < ChrW(128) Then
                If c >= "a"c AndAlso c <= "z"c Then
                    If useDisplay Then
                        Dim original As Char = display(displayStart + position)
                        If original >= "A"c AndAlso original <= "Z"c AndAlso Char.ToLowerInvariant(original) = c Then Return CharClass.Upper
                    End If
                    Return CharClass.Lower
                End If
                If c >= "A"c AndAlso c <= "Z"c Then Return CharClass.Upper
                If c >= "0"c AndAlso c <= "9"c Then Return CharClass.Number
                Return CharClass.Delimiter
            End If
            If Char.IsDigit(c) Then Return CharClass.Number
            If Char.IsLetter(c) OrElse Char.IsSurrogate(c) Then Return CharClass.Letter
            Select Case Char.GetUnicodeCategory(c)
                Case UnicodeCategory.NonSpacingMark, UnicodeCategory.SpacingCombiningMark, UnicodeCategory.EnclosingMark
                    Return CharClass.Letter
            End Select
            Return CharClass.Delimiter
        End Function

        ''' <summary>加点を決める文字の種類。</summary>
        Private Enum CharClass As Byte
            ''' <summary>区切り文字・記号・空白（単語の外）。</summary>
            Delimiter
            Lower
            Upper
            Number
            ''' <summary>英字・数字のほかの文字（かな・漢字など）。</summary>
            Letter
        End Enum

    End Class

End Namespace
