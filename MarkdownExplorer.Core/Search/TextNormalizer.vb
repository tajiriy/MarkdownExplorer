Imports System.Globalization
Imports System.Text

Namespace Search

    ''' <summary>
    ''' 索引と検索で同じにかける正規化（04 §4.2、M1-27）: NFKC → 小文字化 → （設定 ON のとき）カタカナをひらがなに統一（M1-28）→ 「/」を「\」に統一。
    ''' 全角と半角（「ＡＢＣ」「ｶﾞ」）、大文字と小文字、ひらがなとカタカナ、区切りの違いを同じに扱うため。
    ''' 不正な UTF-16（対になっていないサロゲート）を含む名前では NFKC が例外を投げるので、その部分だけ NFKC を省いて続ける
    ''' （技術検証 T2。`spikes/T2-NameIndex/RESULTS.md`）。
    ''' </summary>
    Public NotInheritable Class TextNormalizer

        ''' <summary>unifyKana は、カタカナをひらがなに統一するか（02 §3.5。設定 Search.UnifyKana、既定 ON）。</summary>
        Public Sub New(unifyKana As Boolean)
            Me.UnifyKana = unifyKana
        End Sub

        ''' <summary>カタカナをひらがなに統一するか。変えたら名前の索引を作り直す（索引の文字列が変わるため）。</summary>
        Public ReadOnly Property UnifyKana As Boolean

        ''' <summary>
        ''' 正規化した文字列。索引と検索で使う（速さを優先し、元の文字位置との対応は作らない）。
        ''' 結果は <see cref="NormalizeWithMap"/> の Text と必ず同じになる。
        ''' </summary>
        Public Function Normalize(text As String) As String
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If IsAscii(text) Then Return Finish(text)
            Dim composed As String = TryNormalizeWhole(text)
            If composed Is Nothing Then Return NormalizeWithMap(text).Text
            Return Finish(composed)
        End Function

        ''' <summary>
        ''' 正規化した文字列と、元の文字位置との対応（検索結果の一致箇所の強調表示に使う）。NFKC で文字数が変わることがある
        ''' （「ｶﾞ」2 文字 → 「ガ」1 文字、「㌔」1 文字 → 「キロ」2 文字）ので、文字と後ろの結合文字をまとめた単位ごとに正規化して対応を作る。
        ''' </summary>
        Public Function NormalizeWithMap(text As String) As NormalizedText
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            Dim builder As New StringBuilder(text.Length)
            Dim starts As New List(Of Integer)(text.Length)
            Dim ends As New List(Of Integer)(text.Length)
            Dim index As Integer = 0
            While index < text.Length
                Dim unitEnd As Integer = NextUnitEnd(text, index)
                Dim unit As String = text.Substring(index, unitEnd - index)
                Dim normalized As String = If(TryNormalizeWhole(unit), unit)
                For Each c As Char In normalized
                    builder.Append(c)
                    starts.Add(index)
                    ends.Add(unitEnd)
                Next
                index = unitEnd
            End While
            Dim result As String = Finish(builder.ToString())
            ' 単位ごとの結果が、文字列全体の NFKC と違う（単位をまたいで合成される文字がある）ときは、全体の結果を正とし、対応はおおよそにする。
            ' 不正な UTF-16 を含む名前では全体の NFKC ができないので、単位をまたぐ合成（ハングルの字母など）はしない（まれなので受け入れる）
            Dim whole As String = TryNormalizeWhole(text)
            If whole IsNot Nothing Then
                Dim expected As String = Finish(whole)
                If Not String.Equals(expected, result, StringComparison.Ordinal) Then Return NormalizedText.Approximate(expected, text.Length)
            End If
            Return New NormalizedText(result, starts.ToArray(), ends.ToArray())
        End Function

        ''' <summary>
        ''' index から始まる単位の終わり（その次の位置）。単位は、1 文字（サロゲートの対は 2 つで 1 文字）と、後ろに続く結合文字
        ''' （NFKC すると結合文字になるもの。半角の濁点・半濁点を含む）。結合文字は前の文字と合成されることがあるので、まとめて正規化する。
        ''' </summary>
        Private Shared Function NextUnitEnd(text As String, index As Integer) As Integer
            Dim position As Integer = index + CharLength(text, index)
            While position < text.Length AndAlso IsCombining(text, position)
                position += CharLength(text, position)
            End While
            Return position
        End Function

        Private Shared Function CharLength(text As String, index As Integer) As Integer
            If Char.IsHighSurrogate(text(index)) AndAlso index + 1 < text.Length AndAlso Char.IsLowSurrogate(text(index + 1)) Then Return 2
            Return 1
        End Function

        Private Shared Function IsCombining(text As String, index As Integer) As Boolean
            Dim c As Char = text(index)
            ' 半角の濁点・半濁点（NFKC で結合用の濁点・半濁点になる）
            If c = ChrW(&HFF9E) OrElse c = ChrW(&HFF9F) Then Return True
            Select Case CharUnicodeInfo.GetUnicodeCategory(text, index)
                Case UnicodeCategory.NonSpacingMark, UnicodeCategory.SpacingCombiningMark, UnicodeCategory.EnclosingMark
                    Return True
                Case Else
                    Return False
            End Select
        End Function

        ''' <summary>
        ''' NFKC だけをかける（小文字化などはしない。本文索引の本文・クエリ用）。対になっていないサロゲートなどでかけられなければ、その部分だけ NFKC を省く
        ''' （<see cref="Normalize"/> と同じ。例外にしない。B-FT-08）。
        ''' </summary>
        Public Shared Function NormalizeNfkc(text As String) As String
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            Dim whole As String = TryNormalizeWhole(text)
            If whole IsNot Nothing Then Return whole
            Dim builder As New StringBuilder(text.Length)
            Dim index As Integer = 0
            While index < text.Length
                Dim unitEnd As Integer = NextUnitEnd(text, index)
                Dim unit As String = text.Substring(index, unitEnd - index)
                builder.Append(If(TryNormalizeWhole(unit), unit))
                index = unitEnd
            End While
            Return builder.ToString()
        End Function

        ''' <summary>NFKC をかける。不正な UTF-16 を含むなどで、かけられなければ Nothing。</summary>
        Private Shared Function TryNormalizeWhole(text As String) As String
            Try
                Return text.Normalize(NormalizationForm.FormKC)
            Catch ex As ArgumentException
                ' 対になっていないサロゲートなど。その部分は NFKC を省く（呼び出し側が元のままにする）
                Return Nothing
            End Try
        End Function

        ''' <summary>
        ''' 小文字化（UTF-16 の 1 単位ずつで、文字数は変わらない）、カタカナをひらがなに統一（設定 ON のとき。文字数は変わらない）、「/」を「\」に統一。
        ''' 文字数が変わらないので、NormalizeWithMap の位置の対応はそのまま使える。
        ''' </summary>
        Private Function Finish(text As String) As String
            Dim lowered As String = text.ToLowerInvariant().Replace("/"c, "\"c)
            Return If(UnifyKana, ToHiragana(lowered), lowered)
        End Function

        ''' <summary>
        ''' カタカナ（ァ〜ヶ、踊り字のヽ・ヾ）を、対応するひらがなに替える。ひらがなのないもの（ヷ〜ヺ）と長音符（ー）はそのまま。
        ''' 半角のカタカナは、NFKC で全角になってからここに来る。
        ''' </summary>
        Friend Shared Function ToHiragana(text As String) As String
            Dim chars As Char() = Nothing
            For index As Integer = 0 To text.Length - 1
                Dim code As Integer = AscW(text(index))
                If (code >= &H30A1 AndAlso code <= &H30F6) OrElse code = &H30FD OrElse code = &H30FE Then
                    If chars Is Nothing Then chars = text.ToCharArray()
                    chars(index) = ChrW(code - &H60)
                End If
            Next
            Return If(chars Is Nothing, text, New String(chars))
        End Function

        ''' <summary>
        ''' ひらがな（ぁ〜ゖ、踊り字のゝ・ゞ）を、対応するカタカナに替える（<see cref="ToHiragana"/> の逆。本文検索で、語をカタカナの表記にも展開する
        ''' のに使う。M3-06）。
        ''' </summary>
        Friend Shared Function ToKatakana(text As String) As String
            Dim chars As Char() = Nothing
            For index As Integer = 0 To text.Length - 1
                Dim code As Integer = AscW(text(index))
                If (code >= &H3041 AndAlso code <= &H3096) OrElse code = &H309D OrElse code = &H309E Then
                    If chars Is Nothing Then chars = text.ToCharArray()
                    chars(index) = ChrW(code + &H60)
                End If
            Next
            Return If(chars Is Nothing, text, New String(chars))
        End Function

        Private Shared Function IsAscii(text As String) As Boolean
            For Each c As Char In text
                If AscW(c) > &H7F Then Return False
            Next
            Return True
        End Function

    End Class

    ''' <summary>正規化した文字列と、その各文字が元の文字列のどの範囲から来たか。</summary>
    Public NotInheritable Class NormalizedText

        Private ReadOnly _starts As Integer()
        Private ReadOnly _ends As Integer()

        Friend Sub New(text As String, starts As Integer(), ends As Integer())
            Me.Text = text
            _starts = starts
            _ends = ends
        End Sub

        ''' <summary>対応を作れなかったときの、おおよその対応（文字数の比で割り振る）。</summary>
        Friend Shared Function Approximate(text As String, originalLength As Integer) As NormalizedText
            Dim starts(text.Length - 1) As Integer
            Dim ends(text.Length - 1) As Integer
            For index As Integer = 0 To text.Length - 1
                starts(index) = CInt(CLng(index) * originalLength \ Math.Max(1, text.Length))
                ends(index) = Math.Max(starts(index) + 1, CInt(CLng(index + 1) * originalLength \ Math.Max(1, text.Length)))
                ends(index) = Math.Min(ends(index), originalLength)
            Next
            Return New NormalizedText(text, starts, ends)
        End Function

        ''' <summary>正規化した文字列。</summary>
        Public ReadOnly Property Text As String

        ''' <summary>
        ''' 正規化した文字列の [start, start + length) を、元の文字列の範囲（開始位置と長さ）に写す。
        ''' 元の 1 文字が正規化で 2 文字以上になったときは、その 1 文字全体を含む範囲になる。
        ''' </summary>
        Public Function ToOriginalRange(start As Integer, length As Integer) As TextRange
            If start < 0 OrElse length < 0 OrElse start + length > Text.Length Then Throw New ArgumentOutOfRangeException(NameOf(start))
            If length = 0 Then
                Dim position As Integer = If(start < _starts.Length, _starts(start), If(_ends.Length = 0, 0, _ends(_ends.Length - 1)))
                Return New TextRange(position, 0)
            End If
            Dim originalStart As Integer = _starts(start)
            Dim originalEnd As Integer = _ends(start + length - 1)
            Return New TextRange(originalStart, originalEnd - originalStart)
        End Function

    End Class

    ''' <summary>文字列の範囲（開始位置と長さ）。</summary>
    Public Structure TextRange

        Public Sub New(start As Integer, length As Integer)
            Me.Start = start
            Me.Length = length
        End Sub

        Public ReadOnly Property Start As Integer
        Public ReadOnly Property Length As Integer

        Public Overrides Function ToString() As String
            Return String.Format(CultureInfo.InvariantCulture, "[{0}, {1})", Start, Start + Length)
        End Function

    End Structure

End Namespace
