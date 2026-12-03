Namespace Index

    ''' <summary>
    ''' エントリの列の塊 1 つ分（検索の走査用。04 §4.1・§5、M1-65）。<see cref="NameIndex.GetEntryChunk"/> が返す。1 件ずつの <c>NameIndex.Get…</c> を
    ''' 呼ばずに、列の配列を直接読むためのもの。番号 <see cref="Start"/> + j の項目は、各配列の j 番目（j は 0 から <see cref="Count"/> - 1）。
    '''
    ''' - 配列は索引の中身そのもの。書き換えないこと。
    ''' - 読み取りのロックの中で使い、ロックの外へ持ち越さない（書き込みや詰め直しで中身が変わる。<see cref="IndexStore.Read"/>）。
    ''' - 削除済みの項目（<see cref="EntryFlags.Deleted"/>）も詰め直すまで残るので、走査する側で飛ばす。
    ''' - 名前の位置は名前プール（<see cref="NameIndex.Names"/>・<see cref="NameIndex.NormalizedNames"/>）の中の位置。1 つの名前は名前プールの塊をまたがない。
    ''' </summary>
    Public Structure EntryChunk

        Friend Sub New(start As Integer, count As Integer, parents As Integer(), flags As EntryFlags(), nameOffsets As Integer(), nameLengths As Short(),
                       normalizedOffsets As Integer(), normalizedLengths As Short())
            Me.Start = start
            Me.Count = count
            Me.Parents = parents
            Me.Flags = flags
            Me.NameOffsets = nameOffsets
            Me.NameLengths = nameLengths
            Me.NormalizedOffsets = normalizedOffsets
            Me.NormalizedLengths = normalizedLengths
        End Sub

        ''' <summary>塊の先頭の項目の番号。</summary>
        Public ReadOnly Property Start As Integer

        ''' <summary>塊の中の項目の数（最後の塊では、塊の大きさより少ない）。</summary>
        Public ReadOnly Property Count As Integer

        ''' <summary>親の番号（ルートは -1）。</summary>
        Public ReadOnly Property Parents As Integer()

        ''' <summary>属性。</summary>
        Public ReadOnly Property Flags As EntryFlags()

        ''' <summary>表示用の名前（元の表記）の位置と長さ（<see cref="NameIndex.Names"/> の中）。</summary>
        Public ReadOnly Property NameOffsets As Integer()

        Public ReadOnly Property NameLengths As Short()

        ''' <summary>検索用の名前（正規化したもの）の位置と長さ（<see cref="NameIndex.NormalizedNames"/> の中）。</summary>
        Public ReadOnly Property NormalizedOffsets As Integer()

        Public ReadOnly Property NormalizedLengths As Short()

    End Structure

End Namespace
