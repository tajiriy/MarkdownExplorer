Namespace Index

    ''' <summary>
    ''' 固定の大きさの塊（<see cref="ChunkSize"/> 件）に分けて持つ配列（04 §4.1、M1-35）。伸ばすときは塊を足すだけで、それまでの中身を写さない
    ''' （2 倍に伸ばすと、読み込みの後に 1 件足しただけで丸ごと倍になり、大きな配列を作り直すことになるため。技術検証 T2 の M0-11）。
    ''' 検索の走査は、塊ごとに配列を直接読む（<see cref="GetChunk"/>）。
    ''' 塊の大きさはバイト数ではなく件数でそろえる（Long の列の塊は 128KB で大きなオブジェクトのヒープに入るが、同じ大きさの塊を足すだけなので断片化しにくい）。
    ''' </summary>
    Public NotInheritable Class ChunkedArray(Of T)

        ''' <summary>塊の大きさの 2 の指数（16,384 件）。</summary>
        Public Const ChunkShift As Integer = 14

        ''' <summary>塊 1 つの件数。</summary>
        Public Const ChunkSize As Integer = 1 << ChunkShift

        Private Const ChunkMask As Integer = ChunkSize - 1

        Private _chunks As T()() = New T(3)() {}
        Private _chunkCount As Integer

        ''' <summary>入れられる件数（塊の数 × 塊の大きさ）。</summary>
        Public ReadOnly Property Capacity As Integer
            Get
                Return _chunkCount * ChunkSize
            End Get
        End Property

        Public ReadOnly Property ChunkCount As Integer
            Get
                Return _chunkCount
            End Get
        End Property

        Default Public Property Item(index As Integer) As T
            Get
                If index < 0 OrElse index >= Capacity Then Throw New ArgumentOutOfRangeException(NameOf(index))
                Return _chunks(index >> ChunkShift)(index And ChunkMask)
            End Get
            Set(value As T)
                If index < 0 OrElse index >= Capacity Then Throw New ArgumentOutOfRangeException(NameOf(index))
                _chunks(index >> ChunkShift)(index And ChunkMask) = value
            End Set
        End Property

        ''' <summary>少なくとも count 件入るように、塊を足す。</summary>
        Public Sub EnsureCapacity(count As Integer)
            While Capacity < count
                If _chunkCount = _chunks.Length Then Array.Resize(_chunks, _chunks.Length * 2)
                _chunks(_chunkCount) = New T(ChunkSize - 1) {}
                _chunkCount += 1
            End While
        End Sub

        ''' <summary>count 件を入れるのに要らない後ろの塊を手放す（詰め直しの後。M1-38）。</summary>
        Public Sub Shrink(count As Integer)
            If count < 0 Then Throw New ArgumentOutOfRangeException(NameOf(count))
            Dim needed As Integer = (count + ChunkSize - 1) >> ChunkShift
            While _chunkCount > needed
                _chunkCount -= 1
                _chunks(_chunkCount) = Nothing
            End While
        End Sub

        ''' <summary>塊そのもの（検索の走査用。番号 i の項目は、塊 i &gt;&gt; <see cref="ChunkShift"/> の i And (<see cref="ChunkSize"/> - 1) 番目）。</summary>
        Public Function GetChunk(chunkIndex As Integer) As T()
            If chunkIndex < 0 OrElse chunkIndex >= _chunkCount Then Throw New ArgumentOutOfRangeException(NameOf(chunkIndex))
            Return _chunks(chunkIndex)
        End Function

    End Class

End Namespace
