Imports MarkdownExplorer.Core.Search

Namespace Index

    ''' <summary>エントリの属性（04 §4.1 の Flags）。</summary>
    <Flags>
    Public Enum EntryFlags As UShort
        None = 0
        Directory = &H1US
        Hidden = &H2US
        System = &H4US
        ''' <summary>再解析ポイント（ジャンクション・シンボリックリンク）。中には降りない（04 §4.3）。</summary>
        ReparsePoint = &H8US
        ''' <summary>クラウドのみ（中身を読むとダウンロードされる。04 §9）。</summary>
        CloudOnly = &H10US
        ''' <summary>削除済み（詰め直すまで残す。M1-38）。</summary>
        Deleted = &H20US
    End Enum

    ''' <summary>
    ''' 名前索引のエントリの表（04 §4.1、M1-35）。フルパスを文字列で持たず、「親への参照 + 名前」の木構造を、列ごとの配列で持つ
    ''' （1 件あたり 36 バイト: 親 4、名前の位置 4・長さ 2、検索用の名前の位置 4・長さ 2、属性 2、ルート 2、サイズ 8、更新日時 8）。
    ''' 名前は名前プールに入れる。表示用（元の表記）と検索用（<see cref="TextNormalizer"/> で正規化したもの）の 2 本。
    '''
    ''' - 親の番号は、子の番号より小さい（親を先に足す）。ルートのエントリは親が -1 で、名前にルートのパスを入れる。
    ''' - 配列と名前プールは、固定の大きさの塊に分けて持つ（<see cref="ChunkedArray(Of T)"/>・<see cref="NamePool"/>）。
    ''' - 「(親の番号, 名前) → 番号」の引き当てのハッシュを持つ（<see cref="Find"/>。M1-36）。名前は OS と同じく大文字小文字だけを区別しない序数比較で比べ、
    '''   検索用の正規化は使わない（<c>テスト.md</c> と <c>てすと.md</c>、半角の <c>ｱ.txt</c> と全角の <c>ア.txt</c> は別の項目。04 §4.1）。
    ''' - 書き込みは 1 つのスレッドだけが行う。読み書きの排他は M1-39 で足す。
    ''' </summary>
    Public NotInheritable Class NameIndex

        Private ReadOnly _normalizer As TextNormalizer
        Private _count As Integer
        Private ReadOnly _parent As New ChunkedArray(Of Integer)()
        Private ReadOnly _nameOffset As New ChunkedArray(Of Integer)()
        Private ReadOnly _nameLength As New ChunkedArray(Of Short)()
        Private ReadOnly _normOffset As New ChunkedArray(Of Integer)()
        Private ReadOnly _normLength As New ChunkedArray(Of Short)()
        Private ReadOnly _flags As New ChunkedArray(Of EntryFlags)()
        Private ReadOnly _rootId As New ChunkedArray(Of UShort)()
        Private ReadOnly _size As New ChunkedArray(Of Long)()
        Private ReadOnly _lastWriteTime As New ChunkedArray(Of Long)()
        Private ReadOnly _names As New NamePool()
        Private ReadOnly _normalizedNames As New NamePool()

        ''' <summary>
        ''' 引き当てのハッシュ。番号 + 1 を入れ、0 は空き（文字列は持たない。名前は名前プールから読む）。開番地法（線形探索）で、
        ''' 大きさは 2 のべき乗、負荷率は 0.5 以下（超えたら倍の大きさで作り直す）。
        ''' </summary>
        Private _lookup As Integer() = New Integer(MinimumLookupSize - 1) {}

        Private Const MinimumLookupSize As Integer = 16

        ''' <param name="normalizer">検索用の名前の正規化（04 §4.2。かなの同一視の設定を含む）。</param>
        Public Sub New(normalizer As TextNormalizer)
            If normalizer Is Nothing Then Throw New ArgumentNullException(NameOf(normalizer))
            _normalizer = normalizer
        End Sub

        ''' <summary>エントリの数（削除済みを含む）。</summary>
        Public ReadOnly Property Count As Integer
            Get
                Return _count
            End Get
        End Property

        ''' <summary>
        ''' エントリを足し、その番号を返す。parent は親の番号（ルートなら -1）。lastWriteTime は更新日時の FILETIME（UTC）。
        ''' 検索用の名前は、ここで正規化して入れる。引数はすべて先に確かめる（途中で失敗して、列や名前プールが半端に書かれた状態を数に入れない）。
        ''' </summary>
        ''' <exception cref="ArgumentOutOfRangeException">parent がまだない番号。</exception>
        ''' <exception cref="ArgumentException">名前が空、または長すぎる。</exception>
        Public Function Add(parent As Integer, name As String, flags As EntryFlags, rootId As UShort, size As Long, lastWriteTime As Long) As Integer
            If parent < -1 OrElse parent >= _count Then Throw New ArgumentOutOfRangeException(NameOf(parent))
            If String.IsNullOrEmpty(name) Then Throw New ArgumentException("名前が空です。", NameOf(name))
            Dim normalized As String = _normalizer.Normalize(name)
            If name.Length > Short.MaxValue OrElse normalized.Length > Short.MaxValue Then Throw New ArgumentException("名前が長すぎます。", NameOf(name))
            Dim index As Integer = _count
            EnsureCapacity(index + 1)
            ' 引き当てのハッシュを先に広げておく（数を増やした後で失敗しないように）
            If (index + 1) * 2L > _lookup.Length Then RebuildLookup(index + 1)
            _parent(index) = parent
            _nameOffset(index) = _names.Append(name)
            _nameLength(index) = CShort(name.Length)
            _normOffset(index) = _normalizedNames.Append(normalized)
            _normLength(index) = CShort(normalized.Length)
            _flags(index) = flags
            _rootId(index) = rootId
            _size(index) = size
            _lastWriteTime(index) = lastWriteTime
            _count += 1
            InsertIntoLookup(index)
            Return index
        End Function

        ''' <summary>
        ''' (親の番号, 名前) の項目の番号。なければ -1。名前は大文字小文字だけを区別しない（OS と同じ）。大文字小文字だけが違う項目が
        ''' 同じフォルダに複数あるとき（大文字小文字を区別するフォルダ）は、表記まで同じものを返し、なければ先に足したものを返す。
        ''' </summary>
        Public Function Find(parent As Integer, name As String) As Integer
            If name Is Nothing Then Return -1
            Dim mask As Integer = _lookup.Length - 1
            Dim slot As Integer = HashOf(parent, name) And mask
            Dim fallback As Integer = -1
            While _lookup(slot) <> 0
                Dim candidate As Integer = _lookup(slot) - 1
                If _parent(candidate) = parent AndAlso _names.EqualsIgnoreCase(_nameOffset(candidate), _nameLength(candidate), name) Then
                    If _names.EqualsOrdinal(_nameOffset(candidate), _nameLength(candidate), name) Then Return candidate
                    If fallback < 0 Then fallback = candidate
                End If
                slot = (slot + 1) And mask
            End While
            Return fallback
        End Function

        ''' <summary>親の番号（ルートなら -1）。</summary>
        Public Function GetParent(index As Integer) As Integer
            Return _parent(Check(index))
        End Function

        ''' <summary>表示用の名前（元の表記）。</summary>
        Public Function GetName(index As Integer) As String
            Check(index)
            Return _names.GetString(_nameOffset(index), _nameLength(index))
        End Function

        ''' <summary>検索用の名前（正規化したもの）。</summary>
        Public Function GetNormalizedName(index As Integer) As String
            Check(index)
            Return _normalizedNames.GetString(_normOffset(index), _normLength(index))
        End Function

        Public Function GetFlags(index As Integer) As EntryFlags
            Return _flags(Check(index))
        End Function

        Public Function IsDirectory(index As Integer) As Boolean
            Return (_flags(Check(index)) And EntryFlags.Directory) <> 0
        End Function

        ''' <summary>所属するルートの番号。</summary>
        Public Function GetRootId(index As Integer) As UShort
            Return _rootId(Check(index))
        End Function

        ''' <summary>ファイルのサイズ（バイト）。</summary>
        Public Function GetSize(index As Integer) As Long
            Return _size(Check(index))
        End Function

        ''' <summary>更新日時の FILETIME（UTC）。</summary>
        Public Function GetLastWriteTime(index As Integer) As Long
            Return _lastWriteTime(Check(index))
        End Function

        ''' <summary>表示用の名前プール（引き当てで、文字列を作らずに名前を比べるため）。</summary>
        Public ReadOnly Property Names As NamePool
            Get
                Return _names
            End Get
        End Property

        ''' <summary>検索用の名前プール（検索の走査で、文字の配列を直接読むため）。</summary>
        Public ReadOnly Property NormalizedNames As NamePool
            Get
                Return _normalizedNames
            End Get
        End Property

        ''' <summary>表示用の名前の位置と長さ（<see cref="Names"/> の中）。</summary>
        Public Function GetNameOffset(index As Integer) As Integer
            Return _nameOffset(Check(index))
        End Function

        Public Function GetNameLength(index As Integer) As Integer
            Return _nameLength(Check(index))
        End Function

        ''' <summary>検索用の名前の位置と長さ（<see cref="NormalizedNames"/> の中）。</summary>
        Public Function GetNormalizedOffset(index As Integer) As Integer
            Return _normOffset(Check(index))
        End Function

        Public Function GetNormalizedLength(index As Integer) As Integer
            Return _normLength(Check(index))
        End Function

        Private Sub EnsureCapacity(count As Integer)
            If count <= _parent.Capacity Then Return
            _parent.EnsureCapacity(count)
            _nameOffset.EnsureCapacity(count)
            _nameLength.EnsureCapacity(count)
            _normOffset.EnsureCapacity(count)
            _normLength.EnsureCapacity(count)
            _flags.EnsureCapacity(count)
            _rootId.EnsureCapacity(count)
            _size.EnsureCapacity(count)
            _lastWriteTime.EnsureCapacity(count)
        End Sub

        ''' <summary>今のエントリから引き当てのハッシュを作り直す（expectedCount 件で負荷率が 0.5 以下になる大きさで）。新しい表ができてから入れ替える。</summary>
        Private Sub RebuildLookup(expectedCount As Integer)
            Dim size As Integer = MinimumLookupSize
            While size < expectedCount * 2L
                size <<= 1
            End While
            Dim previous As Integer() = _lookup
            _lookup = New Integer(size - 1) {}
            Try
                For i As Integer = 0 To _count - 1
                    InsertIntoLookup(i)
                Next
            Catch
                _lookup = previous
                Throw
            End Try
        End Sub

        Private Sub InsertIntoLookup(index As Integer)
            Dim mask As Integer = _lookup.Length - 1
            Dim offset As Integer = _nameOffset(index)
            Dim slot As Integer = HashOf(_parent(index), _names.GetChunk(offset >> NamePool.ChunkShift), offset And (NamePool.ChunkSize - 1), _nameLength(index)) And mask
            While _lookup(slot) <> 0
                slot = (slot + 1) And mask
            End While
            _lookup(slot) = index + 1
        End Sub

        ''' <summary>
        ''' (親の番号, 名前) のハッシュ（FNV-1a）。名前は 1 文字ずつ <see cref="Char.ToUpperInvariant"/> でそろえる（<see cref="NamePool.EqualsIgnoreCase"/> と同じ）。
        ''' VB は整数のあふれを例外にするので、Long で計算して 32 ビットに切り詰める（32 ビット × 25 ビットの積は Long に収まる）。
        ''' </summary>
        Private Shared Function HashOf(parent As Integer, chars As Char(), start As Integer, count As Integer) As Integer
            Dim hash As Long = (2166136261L Xor parent) And &HFFFFFFFFL
            For i As Integer = start To start + count - 1
                hash = MixChar(hash, chars(i))
            Next
            Return Finish(hash)
        End Function

        Private Shared Function HashOf(parent As Integer, name As String) As Integer
            Dim hash As Long = (2166136261L Xor parent) And &HFFFFFFFFL
            For i As Integer = 0 To name.Length - 1
                hash = MixChar(hash, name(i))
            Next
            Return Finish(hash)
        End Function

        Private Shared Function MixChar(hash As Long, c As Char) As Long
            Return ((hash Xor AscW(Char.ToUpperInvariant(c))) * 16777619L) And &HFFFFFFFFL
        End Function

        ''' <summary>
        ''' 上位のビットを下位に混ぜてから 31 ビットにする（FNV-1a の積は下位の k ビットが入力の下位 k ビットだけで決まるので、表の大きさ 2^k で
        ''' 位置を取ると、上位のバイトだけが違う文字〔漢字など〕が同じ位置に偏るため）。
        ''' </summary>
        Private Shared Function Finish(hash As Long) As Integer
            hash = hash Xor (hash >> 16)
            Return CInt(hash And &H7FFFFFFFL)
        End Function

        Private Function Check(index As Integer) As Integer
            If index < 0 OrElse index >= _count Then Throw New ArgumentOutOfRangeException(NameOf(index))
            Return index
        End Function

    End Class

End Namespace
