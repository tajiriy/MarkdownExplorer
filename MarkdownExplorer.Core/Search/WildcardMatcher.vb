Namespace Search

    ''' <summary>
    ''' ワイルドカード（<c>*</c> は 0 文字以上、<c>?</c> は 1 文字。04 §5、M1-67）の照合。検索用の名前・パス（正規化したもの）に、同じ正規化をかけた
    ''' パターンを当てる。文字列を作らず、名前プールの文字の配列を直接読む。状態を持たないので、複数のスレッドから同時に使ってよい。
    '''
    ''' - 区切り文字を含まないパターンは、名前全体に当てる（<see cref="IsMatch"/>）。<c>*</c>・<c>?</c> は、名前の中の <c>\</c>（全角の <c>／</c> が
    '''   正規化でなったもの）にも一致する。
    ''' - 区切り文字を含むパターンは、フルパスの末尾の部分に当てる（<see cref="IsPathMatch"/>。07 §1 #49）。<c>*</c>・<c>?</c> は区切り文字に一致しない。
    ''' </summary>
    Public NotInheritable Class WildcardMatcher

        Private ReadOnly _pattern As Char()

        ''' <summary>パスのパターンの区切り文字の数。</summary>
        Private ReadOnly _separatorCount As Integer

        ''' <summary>パスのパターンの最後の区切り文字の次の位置（区切り文字がなければ 0）。</summary>
        Private ReadOnly _lastComponentStart As Integer

        ''' <param name="normalizedPattern">索引と同じ正規化をかけたパターン（<see cref="TextNormalizer.Normalize"/>）。</param>
        Public Sub New(normalizedPattern As String)
            If normalizedPattern Is Nothing Then Throw New ArgumentNullException(NameOf(normalizedPattern))
            _pattern = normalizedPattern.ToCharArray()
            For i As Integer = 0 To _pattern.Length - 1
                If _pattern(i) = "\"c Then
                    _separatorCount += 1
                    _lastComponentStart = i + 1
                End If
            Next
        End Sub

        ''' <summary>パターン（正規化したもの）。</summary>
        Public ReadOnly Property Pattern As String
            Get
                Return New String(_pattern)
            End Get
        End Property

        ''' <summary>パターンが区切り文字を含む（フルパスに当てる）。</summary>
        Public ReadOnly Property HasSeparator As Boolean
            Get
                Return _separatorCount > 0
            End Get
        End Property

        ''' <summary>パスのパターンの、最後の区切り文字より前（頭）。区切り文字がなければ Nothing。</summary>
        Public ReadOnly Property Head As String
            Get
                If _separatorCount = 0 Then Return Nothing
                Return New String(_pattern, 0, _lastComponentStart - 1)
            End Get
        End Property

        ''' <summary>パターンの、最後の区切り文字より後ろ（最後の部分。区切り文字がなければ全体）。</summary>
        Public ReadOnly Property LastComponent As String
            Get
                Return New String(_pattern, _lastComponentStart, _pattern.Length - _lastComponentStart)
            End Get
        End Property

        ''' <summary>chars の start から length 文字の全体が、パターン全体に一致するか（名前に当てる。区切り文字も普通の文字として扱う）。</summary>
        Public Function IsMatch(chars As Char(), start As Integer, length As Integer) As Boolean
            Return MatchSegment(chars, start, length, _pattern, 0, _pattern.Length)
        End Function

        ''' <summary>
        ''' 名前の最後の部分（名前に <c>\</c> があれば、最後の <c>\</c> の後ろ）が、パターンの最後の部分（最後の区切り文字の後ろ）に一致するか。
        ''' <see cref="IsPathMatch"/> の前の、速い絞り込みに使う（フルパスの最後の部分は、名前の最後の部分と同じ）。
        ''' </summary>
        Public Function IsLastComponentMatch(chars As Char(), start As Integer, length As Integer) As Boolean
            Dim componentStart As Integer = start
            For i As Integer = start + length - 1 To start Step -1
                If chars(i) = "\"c Then
                    componentStart = i + 1
                    Exit For
                End If
            Next
            Return MatchSegment(chars, componentStart, start + length - componentStart, _pattern, _lastComponentStart, _pattern.Length - _lastComponentStart)
        End Function

        ''' <summary>
        ''' フルパス（chars の start から length 文字）の末尾の部分が、パターン全体に一致するか（07 §1 #49）。当てる部分は、区切り文字の直後から
        ''' 始まる末尾の部分かフルパス全体（パターンが区切り文字で始まるなら、区切り文字から始まる末尾の部分）。<c>*</c>・<c>?</c> は区切り文字に
        ''' 一致しないので、当てる部分はパターンと同じ数の区切り文字を含むもの 1 つに決まる（<c>docs\*.md</c> は <c>D:\proj\docs\a.md</c> の
        ''' <c>docs\a.md</c> に当たり、<c>D:\proj\docs\sub\a.md</c> には当たらない）。
        ''' </summary>
        Public Function IsPathMatch(chars As Char(), start As Integer, length As Integer) As Boolean
            Dim startsWithSeparator As Boolean = _pattern.Length > 0 AndAlso _pattern(0) = "\"c
            ' 末尾から区切り文字を数え、当てる部分の先頭を決める
            Dim needed As Integer = If(startsWithSeparator, _separatorCount, _separatorCount + 1)
            Dim candidate As Integer = -1
            Dim count As Integer = 0
            For i As Integer = start + length - 1 To start Step -1
                If chars(i) = "\"c Then
                    count += 1
                    If count = needed Then
                        candidate = If(startsWithSeparator, i, i + 1)
                        Exit For
                    End If
                End If
            Next
            If candidate < 0 Then
                ' フルパス全体に当てるのは、区切り文字の数がパターンと同じときだけ（区切り文字で始まるパターンは、区切り文字から始まる部分にだけ当てる）
                If startsWithSeparator OrElse count <> _separatorCount Then Return False
                candidate = start
            End If
            ' 区切り文字で分けた部分ごとに当てる（数は同じ）
            Dim textPosition As Integer = candidate
            Dim textEnd As Integer = start + length
            Dim patternPosition As Integer = 0
            While True
                Dim textComponentEnd As Integer = textPosition
                While textComponentEnd < textEnd AndAlso chars(textComponentEnd) <> "\"c
                    textComponentEnd += 1
                End While
                Dim patternComponentEnd As Integer = patternPosition
                While patternComponentEnd < _pattern.Length AndAlso _pattern(patternComponentEnd) <> "\"c
                    patternComponentEnd += 1
                End While
                If Not MatchSegment(chars, textPosition, textComponentEnd - textPosition, _pattern, patternPosition, patternComponentEnd - patternPosition) Then Return False
                If patternComponentEnd >= _pattern.Length Then Return textComponentEnd >= textEnd
                If textComponentEnd >= textEnd Then Return False
                textPosition = textComponentEnd + 1
                patternPosition = patternComponentEnd + 1
            End While
            ' ここには来ない（ループの中で必ず返す）
            Return False
        End Function

        ''' <summary>
        ''' フルパス照合（02 §3.4 の「フルパス」ボタン。07 §1 #49。M3-32a）の、区切り文字を含まないパターン: フルパス（chars の start から length 文字）の、
        ''' 区切り文字の直後から末尾までの部分のどれか（またはフルパス全体）が、パターン全体に一致するか。<c>*</c>・<c>?</c> は区切り文字にも一致する
        ''' （<c>readme*</c> は、名前が readme で始まる項目と、readme で始まるフォルダの中のすべてに一致する）。パターンが <c>*</c> で始まるなら、どこかの部分に
        ''' 一致すればフルパス全体にも一致するので、全体だけに当てる。
        ''' </summary>
        Public Function IsAnySuffixMatch(chars As Char(), start As Integer, length As Integer) As Boolean
            If _pattern.Length > 0 AndAlso _pattern(0) = "*"c Then Return MatchSegment(chars, start, length, _pattern, 0, _pattern.Length)
            Dim first As Char = If(_pattern.Length > 0, _pattern(0), ChrW(0))
            Dim textEnd As Integer = start + length
            Dim position As Integer = start
            While position <= textEnd
                If _pattern.Length = 0 OrElse first = "?"c OrElse (position < textEnd AndAlso chars(position) = first) Then
                    If MatchSegment(chars, position, textEnd - position, _pattern, 0, _pattern.Length) Then Return True
                End If
                ' 次の区切り文字の直後へ
                Dim separator As Integer = Array.IndexOf(chars, "\"c, position, textEnd - position)
                If separator < 0 Then Exit While
                position = separator + 1
            End While
            Return False
        End Function

        ''' <summary>
        ''' text の textStart から textLength 文字の全体が、pattern の patternStart から patternLength 文字に一致するか。<c>*</c> の後戻りは最後の 1 か所だけ
        ''' 覚える方法（技術検証 T2 の M0-13。<c>*</c> と <c>?</c> だけなら、これで漏れなく判定できる）。
        ''' </summary>
        Private Shared Function MatchSegment(text As Char(), textStart As Integer, textLength As Integer,
                                             pattern As Char(), patternStart As Integer, patternLength As Integer) As Boolean
            Dim t As Integer = 0
            Dim p As Integer = 0
            Dim starPattern As Integer = -1
            Dim starText As Integer = 0
            While t < textLength
                If p < patternLength Then
                    Dim c As Char = pattern(patternStart + p)
                    If c = "*"c Then
                        starPattern = p
                        starText = t
                        p += 1
                        Continue While
                    End If
                    If c = "?"c OrElse c = text(textStart + t) Then
                        t += 1
                        p += 1
                        Continue While
                    End If
                End If
                If starPattern < 0 Then Return False
                ' 最後の * に 1 文字多く当てて、やり直す
                starText += 1
                t = starText
                p = starPattern + 1
            End While
            While p < patternLength AndAlso pattern(patternStart + p) = "*"c
                p += 1
            End While
            Return p = patternLength
        End Function

    End Class

End Namespace
