Namespace Index

    ''' <summary>
    ''' 名前を連結して持つ文字の配列（名前プール。04 §4.1、M1-35）。固定の大きさの塊（<see cref="ChunkSize"/> 文字 = 64KB。
    ''' 大きなオブジェクトのヒープに入らない大きさ）に分けて持ち、1 つの名前は塊をまたがない（今の塊に入りきらなければ、次の塊の先頭から入れる）。
    ''' 位置は「塊の番号 × 塊の大きさ + 塊の中の位置」。検索の走査は、塊の文字の配列を直接読む（<see cref="GetChunk"/>）。
    ''' </summary>
    Public NotInheritable Class NamePool

        ''' <summary>塊の大きさの 2 の指数（32,768 文字）。</summary>
        Public Const ChunkShift As Integer = 15

        ''' <summary>塊 1 つの文字数。1 つの名前はこれより長くできない。</summary>
        Public Const ChunkSize As Integer = 1 << ChunkShift

        Private Const ChunkMask As Integer = ChunkSize - 1

        Private _chunks As Char()() = New Char(3)() {}
        Private _chunkCount As Integer
        Private _end As Integer

        ''' <summary>次に入れる位置（使った範囲の終わり。塊の切れ目の空きを含む）。</summary>
        Public ReadOnly Property Length As Integer
            Get
                Return _end
            End Get
        End Property

        Public ReadOnly Property ChunkCount As Integer
            Get
                Return _chunkCount
            End Get
        End Property

        ''' <summary>名前を足し、その位置を返す。</summary>
        ''' <exception cref="ArgumentException">名前が <see cref="ChunkSize"/> 文字より長い。</exception>
        Public Function Append(text As String) As Integer
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            Dim offset As Integer = Reserve(text.Length)
            If text.Length > 0 Then text.CopyTo(0, _chunks(offset >> ChunkShift), offset And ChunkMask, text.Length)
            Return offset
        End Function

        ''' <summary>文字の配列の一部を名前として足し、その位置を返す（列挙のバッファから文字列を作らずに入れるため）。</summary>
        Public Function Append(chars As Char(), start As Integer, count As Integer) As Integer
            If chars Is Nothing Then Throw New ArgumentNullException(NameOf(chars))
            If start < 0 OrElse count < 0 OrElse start > chars.Length - count Then Throw New ArgumentOutOfRangeException(NameOf(start))
            Dim offset As Integer = Reserve(count)
            If count > 0 Then Array.Copy(chars, start, _chunks(offset >> ChunkShift), offset And ChunkMask, count)
            Return offset
        End Function

        ''' <summary>位置と長さから名前の文字列を作る。</summary>
        Public Function GetString(offset As Integer, count As Integer) As String
            CheckRange(offset, count)
            If count = 0 Then Return String.Empty
            Return New String(_chunks(offset >> ChunkShift), offset And ChunkMask, count)
        End Function

        ''' <summary>
        ''' 位置にある名前が text と同じか（大文字小文字だけを区別しない序数比較。OS の名前の比べ方。04 §4.1）。文字列を作らない。
        ''' 1 文字ずつ <see cref="Char.ToUpperInvariant"/> でそろえて比べる。引き当てのハッシュ（M1-36）も同じそろえ方で計算すること
        ''' （ToLowerInvariant にすると、İ・ı などでハッシュと比較が食い違う）。
        ''' </summary>
        Public Function EqualsIgnoreCase(offset As Integer, count As Integer, text As String) As Boolean
            CheckRange(offset, count)
            If text Is Nothing OrElse text.Length <> count Then Return False
            If count = 0 Then Return True
            Dim chunk As Char() = _chunks(offset >> ChunkShift)
            Dim start As Integer = offset And ChunkMask
            For i As Integer = 0 To count - 1
                Dim a As Char = chunk(start + i)
                Dim b As Char = text(i)
                If a <> b AndAlso Char.ToUpperInvariant(a) <> Char.ToUpperInvariant(b) Then Return False
            Next
            Return True
        End Function

        ''' <summary>位置にある名前が text と表記まで同じか（序数比較）。文字列を作らない。</summary>
        Public Function EqualsOrdinal(offset As Integer, count As Integer, text As String) As Boolean
            CheckRange(offset, count)
            If text Is Nothing OrElse text.Length <> count Then Return False
            If count = 0 Then Return True
            Dim chunk As Char() = _chunks(offset >> ChunkShift)
            Dim start As Integer = offset And ChunkMask
            For i As Integer = 0 To count - 1
                If chunk(start + i) <> text(i) Then Return False
            Next
            Return True
        End Function

        ''' <summary>塊の文字の配列（検索の走査用）。位置 offset の名前は、塊 offset &gt;&gt; <see cref="ChunkShift"/> の offset And (<see cref="ChunkSize"/> - 1) から。</summary>
        Public Function GetChunk(chunkIndex As Integer) As Char()
            If chunkIndex < 0 OrElse chunkIndex >= _chunkCount Then Throw New ArgumentOutOfRangeException(NameOf(chunkIndex))
            Return _chunks(chunkIndex)
        End Function

        Private Function Reserve(count As Integer) As Integer
            If count > ChunkSize Then Throw New ArgumentException("名前が長すぎます（" & count.ToString(Globalization.CultureInfo.InvariantCulture) & " 文字）。", NameOf(count))
            ' 今の塊に入りきらなければ、次の塊の先頭へ
            If (_end And ChunkMask) + count > ChunkSize Then _end = ((_end >> ChunkShift) + 1) << ChunkShift
            While _end + count > _chunkCount * ChunkSize
                If _chunkCount = _chunks.Length Then Array.Resize(_chunks, _chunks.Length * 2)
                _chunks(_chunkCount) = New Char(ChunkSize - 1) {}
                _chunkCount += 1
            End While
            Dim offset As Integer = _end
            _end += count
            Return offset
        End Function

        Private Sub CheckRange(offset As Integer, count As Integer)
            If offset < 0 OrElse count < 0 OrElse offset > _end - count OrElse (count > 0 AndAlso (offset And ChunkMask) + count > ChunkSize) Then
                Throw New ArgumentOutOfRangeException(NameOf(offset))
            End If
        End Sub

    End Class

End Namespace
