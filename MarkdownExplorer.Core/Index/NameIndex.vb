Imports System.Text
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
    ''' - フォルダの検索用のフルパスは、フォルダの分だけ 1 つの名前プールに連結してキャッシュする（位置と長さもフォルダの分だけ。
    '''   パスを含む語の検索に使う。M1-37）。表示用のフルパスはキャッシュせず、親をたどって作る（<see cref="GetFullPath"/>。07 §1 の 2）。
    ''' - 書き込みは 1 つのスレッドだけが行う。読み書きの排他は M1-39 で足す。
    ''' </summary>
    Public NotInheritable Class NameIndex

        Private _normalizer As TextNormalizer
        Private _count As Integer
        Private _deletedCount As Integer
        Private _corrupted As Boolean
        Private ReadOnly _parent As New ChunkedArray(Of Integer)()
        Private ReadOnly _nameOffset As New ChunkedArray(Of Integer)()
        Private ReadOnly _nameLength As New ChunkedArray(Of Short)()
        Private _normOffset As New ChunkedArray(Of Integer)()
        Private _normLength As New ChunkedArray(Of Short)()
        Private ReadOnly _flags As New ChunkedArray(Of EntryFlags)()
        Private ReadOnly _rootId As New ChunkedArray(Of UShort)()
        Private ReadOnly _size As New ChunkedArray(Of Long)()
        Private ReadOnly _lastWriteTime As New ChunkedArray(Of Long)()
        Private ReadOnly _names As New NamePool()
        Private _normalizedNames As New NamePool()

        ''' <summary>
        ''' 引き当てのハッシュ。番号 + 1 を入れ、0 は空き（文字列は持たない。名前は名前プールから読む）。開番地法（線形探索）で、
        ''' 大きさは 2 のべき乗、負荷率は 0.5 以下（超えたら倍の大きさで作り直す）。
        ''' </summary>
        Private _lookup As Integer() = New Integer(MinimumLookupSize - 1) {}

        ''' <summary>
        ''' 引き当てのハッシュの、使われなくなった枠の数（名前の変更・移動の前の枠。線形探索の鎖を切らないよう空けずに残し、負荷率に数える。
        ''' 作り直すと 0 に戻る）。
        ''' </summary>
        Private _staleSlots As Integer

        Private Const MinimumLookupSize As Integer = 16

        ''' <summary>ルートのエントリ（親が -1）の番号。</summary>
        Private ReadOnly _roots As New List(Of Integer)()

        ''' <summary>フォルダのパスのキャッシュ（作り直すときは新しいものを作ってから入れ替える）。</summary>
        Private _folders As New FolderPathCache()

        ''' <summary>
        ''' フォルダの名前の変更で、パスのキャッシュの作り直しを後に回している（<see cref="Move"/> の deferFolderPaths）。書き込みのまとまりの終わりに
        ''' <see cref="FlushFolderPaths"/> で作り直す（<see cref="IndexStore"/> が呼ぶので、読み取りの側には見えない）。
        ''' </summary>
        Private _folderPathsStale As Boolean

        ''' <summary>後に回している間の、フォルダの検索用のフルパスの長さの上限の見積もり（作り直しが長すぎて失敗しないことを、後に回す前に確かめる）。</summary>
        Private _folderLengthBound As Integer

        ''' <summary>フォルダのパスを組み立てる作業用の配列（書き込みのスレッドだけが使う）。</summary>
        Private ReadOnly _pathBuffer As Char() = New Char(Short.MaxValue - 1) {}

        ''' <param name="normalizer">検索用の名前の正規化（04 §4.2。かなの同一視の設定を含む）。</param>
        Public Sub New(normalizer As TextNormalizer)
            If normalizer Is Nothing Then Throw New ArgumentNullException(NameOf(normalizer))
            _normalizer = normalizer
        End Sub

        ''' <summary>
        ''' 検索用の名前の正規化（04 §4.2）。検索語にも同じ正規化をかける。作り直し（<see cref="RebuildNormalizedNames"/>）で変わるので、
        ''' 読み取りのロックの中で取り、検索語の正規化も同じ読み取りの中で行う（<see cref="IndexStore.Read"/>）。
        ''' </summary>
        Public ReadOnly Property Normalizer As TextNormalizer
            Get
                Return _normalizer
            End Get
        End Property

        ''' <summary>
        ''' 検索用の名前プールとフォルダのパスのキャッシュを、新しい正規化で作り直す（ひらがな／カタカナの同一視の設定を変えたとき。04 §4.5、M1-41a）。
        ''' 新しい名前プールを作ってから入れ替える。途中で失敗したら（名前やパスが長くなりすぎるなど）、元のまま例外を投げる。
        ''' 書き込みのスレッドから呼ぶ（<see cref="IndexStore.Submit"/>）。
        ''' </summary>
        ''' <exception cref="ArgumentException">新しい正規化で、検索用の名前かフォルダのパスが長すぎる。</exception>
        Public Sub RebuildNormalizedNames(normalizer As TextNormalizer)
            If normalizer Is Nothing Then Throw New ArgumentNullException(NameOf(normalizer))
            RebuildNormalizedNames(AddressOf normalizer.Normalize, normalizer)
        End Sub

        ''' <summary>正規化の処理を差し替えて作り直す（テストで、長さが変わる正規化を使って失敗のときの戻し方を確かめるため）。</summary>
        Friend Sub RebuildNormalizedNames(normalize As Func(Of String, String), normalizer As TextNormalizer)
            ThrowIfCorrupted()
            Dim pool As New NamePool()
            Dim offsets As New ChunkedArray(Of Integer)()
            Dim lengths As New ChunkedArray(Of Short)()
            ' ほかの列と同じ大きさにしておく（足すときは、親の列の大きさを見て、全部の列を伸ばすため）
            offsets.EnsureCapacity(_parent.Capacity)
            lengths.EnsureCapacity(_parent.Capacity)
            For i As Integer = 0 To _count - 1
                Dim normalized As String = normalize(GetName(i))
                If normalized.Length > Short.MaxValue Then Throw New ArgumentException("検索用の名前が長すぎます: " & GetFullPath(i), NameOf(normalize))
                offsets(i) = pool.Append(normalized)
                lengths(i) = CShort(normalized.Length)
            Next
            Dim previousPool As NamePool = _normalizedNames
            Dim previousOffsets As ChunkedArray(Of Integer) = _normOffset
            Dim previousLengths As ChunkedArray(Of Short) = _normLength
            _normalizedNames = pool
            _normOffset = offsets
            _normLength = lengths
            Try
                RebuildFolderPaths()
            Catch
                _normalizedNames = previousPool
                _normOffset = previousOffsets
                _normLength = previousLengths
                Throw
            End Try
            _normalizer = normalizer
        End Sub

        ''' <summary>エントリの数（削除済みを含む）。</summary>
        Public ReadOnly Property Count As Integer
            Get
                Return _count
            End Get
        End Property

        ''' <summary>
        ''' 木の形と名前が変わった回数（項目の追加・削除・名前の変更・移動・詰め直しで増える。大きさ・更新日時の書き換えでは増えない）。
        ''' 木の形から求めたもの（場所の順の順位など。M1-85a）を、変わっていなければ使い回すために使う。書き込みのロックの中で変わる。
        ''' </summary>
        Friend ReadOnly Property StructureVersion As Integer
            Get
                Return _structureVersion
            End Get
        End Property

        Private _structureVersion As Integer
        Private _contentVersion As Long

        ''' <summary>
        ''' 項目の中身（足す・消す・書き換える・名前を変える）が変わった回数。詰め直しや、変わらなかった書き換え（同じ値の更新・すでに削除済みの削除）では進めない。
        ''' スナップショットを書き直すかの判定に使う（保存は、中身が変わったときだけ。B-IX-11）。書き込みのスレッドが進める。
        ''' </summary>
        Public ReadOnly Property ContentVersion As Long
            Get
                Return _contentVersion
            End Get
        End Property

        ''' <summary>
        ''' 木の形の版を進める（変える操作の最初に呼ぶ。失敗して何も変わらなくても進める〔求め直すだけで、安全側〕。上限まで行ったら折り返す）。
        ''' </summary>
        Private Sub BumpStructureVersion()
            _structureVersion = If(_structureVersion = Integer.MaxValue, Integer.MinValue, _structureVersion + 1)
        End Sub

        ''' <summary>
        ''' エントリを足し、その番号を返す。parent は親の番号（ルートなら -1）。lastWriteTime は更新日時の FILETIME（UTC）。
        ''' 検索用の名前は、ここで正規化して入れる。引数はすべて先に確かめる（途中で失敗して、列や名前プールが半端に書かれた状態を数に入れない）。
        ''' ルート（parent が -1）の名前は、<see cref="RootPath.Normalize"/> でそろえた形のルートのパスにする（<see cref="FindPath"/> がこの形で比べるため）。
        ''' </summary>
        ''' <exception cref="ArgumentOutOfRangeException">parent がまだない番号。</exception>
        ''' <exception cref="ArgumentException">
        ''' 名前が空、または長すぎる（フォルダは、検索用のフルパスが長すぎる）。親がフォルダでない。ルートの名前がそろえた形のパスでない。
        ''' </exception>
        Public Function Add(parent As Integer, name As String, flags As EntryFlags, rootId As UShort, size As Long, lastWriteTime As Long) As Integer
            ThrowIfCorrupted()
            BumpStructureVersion()
            If parent < -1 OrElse parent >= _count Then Throw New ArgumentOutOfRangeException(NameOf(parent))
            If parent >= 0 AndAlso (_flags(parent) And EntryFlags.Directory) = 0 Then Throw New ArgumentException("親がフォルダではありません。", NameOf(parent))
            If parent >= 0 AndAlso (_flags(parent) And EntryFlags.Deleted) <> 0 Then Throw New ArgumentException("親は削除済みです。", NameOf(parent))
            If (flags And EntryFlags.Deleted) <> 0 Then Throw New ArgumentException("削除済みの印は Delete で付けます。", NameOf(flags))
            If String.IsNullOrEmpty(name) Then Throw New ArgumentException("名前が空です。", NameOf(name))
            If parent = -1 AndAlso Not String.Equals(RootPath.Normalize(name), name, StringComparison.Ordinal) Then
                Throw New ArgumentException("ルートの名前は、そろえた形のパスにします: " & name, NameOf(name))
            End If
            Dim normalized As String = _normalizer.Normalize(name)
            If name.Length > Short.MaxValue OrElse normalized.Length > Short.MaxValue Then Throw New ArgumentException("名前が長すぎます。", NameOf(name))
            Dim isFolder As Boolean = (flags And EntryFlags.Directory) <> 0
            ' フォルダは親のパスのキャッシュから組み立てるので、後に回した作り直しを先に済ませる
            If isFolder Then FlushFolderPaths()
            If isFolder AndAlso FolderPathLengthOf(_folders, parent, normalized.Length) > Short.MaxValue Then
                Throw New ArgumentException("フォルダのパスが長すぎます。", NameOf(name))
            End If
            Dim index As Integer = _count
            EnsureCapacity(index + 1)
            If isFolder Then _folders.EnsureCapacity(_folders.Count + 1)
            ' 引き当てのハッシュを先に広げておく（数を増やした後で失敗しないように）
            If (index + 1L + _staleSlots) * 2L > _lookup.Length Then RebuildLookup(index + 1)
            _parent(index) = parent
            _nameOffset(index) = _names.Append(name)
            _nameLength(index) = CShort(name.Length)
            _normOffset(index) = _normalizedNames.Append(normalized)
            _normLength(index) = CShort(normalized.Length)
            _flags(index) = flags
            _rootId(index) = rootId
            _size(index) = size
            _lastWriteTime(index) = lastWriteTime
            If isFolder Then _folders.Add(index, _pathBuffer, BuildFolderPath(_folders, index))
            _count += 1
            InsertIntoLookup(index)
            If parent = -1 Then _roots.Add(index)
            _contentVersion += 1
            Return index
        End Function

        ''' <summary>削除済みのエントリの数（詰め直すまで残っている数）。</summary>
        Public ReadOnly Property DeletedCount As Integer
            Get
                Return _deletedCount
            End Get
        End Property

        ''' <summary>
        ''' 詰め直すとよいか（削除済みと、名前の変更で使われなくなった名前の数の和が <see cref="MinimumDeletedForCompaction"/> 以上で、全体の 1/4 を
        ''' 超えた。04 §4.1、M1-38・M1-52）。名前の変更を繰り返すと名前プールに前の名前がたまるので、それも詰め直しで取り除く。
        ''' </summary>
        Public ReadOnly Property ShouldCompact As Boolean
            Get
                Dim waste As Long = CLng(_deletedCount) + _staleNames
                Return waste >= MinimumDeletedForCompaction AndAlso waste * 4L > _count
            End Get
        End Property

        ''' <summary>名前の変更・移動で使われなくなった、名前プールの名前の数（詰め直しで 0 に戻る）。</summary>
        Private _staleNames As Integer

        ''' <summary>詰め直しを考える、削除済みの件数の下限（少ないうちは詰め直しの手間に見合わない）。</summary>
        Public Const MinimumDeletedForCompaction As Integer = 4096

        ''' <summary>
        ''' 項目の属性・サイズ・更新日時を書き換える（再スキャン・変更監視。M1-45）。名前と親は変えない。フォルダとファイルの入れ替わりは
        ''' 書き換えでは扱わない（削除して足し直す。フォルダのパスのキャッシュが変わるため）。変わったら True。
        ''' </summary>
        ''' <exception cref="ArgumentException">削除済みの項目、削除済みの印を付けようとした、フォルダとファイルが入れ替わる。</exception>
        Public Function Update(index As Integer, flags As EntryFlags, size As Long, lastWriteTime As Long) As Boolean
            ThrowIfCorrupted()
            Check(index)
            Dim current As EntryFlags = _flags(index)
            If (current And EntryFlags.Deleted) <> 0 Then Throw New ArgumentException("削除済みの項目は書き換えられません。", NameOf(index))
            If (flags And EntryFlags.Deleted) <> 0 Then Throw New ArgumentException("削除済みの印は Delete で付けます。", NameOf(flags))
            If (flags And EntryFlags.Directory) <> (current And EntryFlags.Directory) Then Throw New ArgumentException("フォルダとファイルの入れ替わりは、削除して足し直します。", NameOf(flags))
            If current = flags AndAlso _size(index) = size AndAlso _lastWriteTime(index) = lastWriteTime Then Return False
            _flags(index) = flags
            _size(index) = size
            _lastWriteTime(index) = lastWriteTime
            _contentVersion += 1
            Return True
        End Function

        Public Function IsDeleted(index As Integer) As Boolean
            Return (_flags(Check(index)) And EntryFlags.Deleted) <> 0
        End Function

        ''' <summary>
        ''' 項目に削除済みの印を付ける（04 §4.1）。フォルダなら、配下の項目にもまとめて付ける（04 §4.4。フォルダが消えたら配下も消す）。
        ''' 削除済みの項目は <see cref="Find"/>・<see cref="FindPath"/> で引けなくなり、詰め直し（<see cref="Compact"/>）で取り除く。
        ''' 新しく印を付けた数を返す（すでに削除済みなら 0）。
        ''' </summary>
        Public Function Delete(index As Integer) As Integer
            Return Delete({index})
        End Function

        ''' <summary>
        ''' 複数の項目にまとめて削除済みの印を付ける（フォルダの配下も）。フォルダの配下を拾うのに後ろへ 1 回なめるので、フォルダを多く消すときは
        ''' 1 件ずつではなく、まとめて渡す（再スキャンの差分・変更監視。M1-45・M1-52）。新しく印を付けた数を返す。
        ''' </summary>
        Public Function Delete(indices As IEnumerable(Of Integer)) As Integer
            If indices Is Nothing Then Throw New ArgumentNullException(NameOf(indices))
            ThrowIfCorrupted()
            BumpStructureVersion()
            Dim targets As List(Of Integer) = indices.ToList()
            For Each index As Integer In targets
                Check(index)
            Next
            Dim deleted As Integer = 0
            Dim firstFolder As Integer = Integer.MaxValue
            For Each index As Integer In targets
                If (_flags(index) And EntryFlags.Deleted) <> 0 Then Continue For
                _flags(index) = _flags(index) Or EntryFlags.Deleted
                deleted += 1
                If (_flags(index) And EntryFlags.Directory) <> 0 Then firstFolder = Math.Min(firstFolder, index)
            Next
            If firstFolder <> Integer.MaxValue Then
                ' 親の番号は子より小さいので、いちばん前のフォルダから後ろへ 1 回なめれば、親が削除済みの項目（= 配下）をすべて拾える
                For j As Integer = firstFolder + 1 To _count - 1
                    If (_flags(j) And EntryFlags.Deleted) <> 0 Then Continue For
                    Dim parent As Integer = _parent(j)
                    If parent >= firstFolder AndAlso (_flags(parent) And EntryFlags.Deleted) <> 0 Then
                        _flags(j) = _flags(j) Or EntryFlags.Deleted
                        deleted += 1
                    End If
                Next
            End If
            _deletedCount += deleted
            If deleted > 0 Then _contentVersion += 1
            Return deleted
        End Function

        ''' <summary>
        ''' 詰め直しの途中で失敗して、索引が使えなくなったか（その場で詰めるので元に戻せない）。True なら、この索引は捨てて作り直す
        ''' （スキャンし直す。書き込みのスレッドが扱う。M1-39）。以後の書き込みは InvalidOperationException になる。
        ''' </summary>
        Public ReadOnly Property IsCorrupted As Boolean
            Get
                Return _corrupted
            End Get
        End Property

        Private Sub ThrowIfCorrupted()
            If _corrupted Then Throw New InvalidOperationException("索引は詰め直しの途中で失敗したので使えません。作り直してください。")
        End Sub

        ''' <summary>
        ''' 削除済みの項目を取り除いて詰め直す（04 §4.1、M1-38）。残す項目の順（親が子より前）は変えない。新しい配列は作らずにその場で詰め、
        ''' 名前プールも前へ寄せて、要らなくなった後ろの塊を手放す。引き当てのハッシュとフォルダのパスのキャッシュは作り直す。
        ''' 元の番号から新しい番号への対応を返す（取り除いたものは -1。番号を覚えている側が付け直すため）。
        ''' 項目の番号と名前プールの位置が変わるので、読み取りのロックの外で番号や塊を持ち越さないこと（M1-39）。
        ''' 途中で失敗したら元に戻せないので、<see cref="IsCorrupted"/> を立てて例外をそのまま投げる。
        ''' </summary>
        Public Function Compact() As Integer()
            ThrowIfCorrupted()
            BumpStructureVersion()
            Try
                Return CompactCore()
            Catch
                MarkCorrupted()
                Throw
            End Try
        End Function

        ''' <summary>
        ''' 残す項目の名前を、名前プールの位置の小さい順に前へ寄せ、項目の番号（詰める前）ごとの新しい位置を返す（名前の変更の後の詰め直し）。
        ''' 並べ替えのために、残す項目の数だけの配列を 2 つ使う。
        ''' </summary>
        Private Function RepackInOffsetOrder(pool As NamePool, offsets As ChunkedArray(Of Integer), lengths As ChunkedArray(Of Short)) As Integer()
            Dim entries As New List(Of Integer)(_count - _deletedCount)
            For j As Integer = 0 To _count - 1
                If (_flags(j) And EntryFlags.Deleted) = 0 Then entries.Add(j)
            Next
            Dim order As Integer() = entries.ToArray()
            Dim keys As Integer() = New Integer(order.Length - 1) {}
            For i As Integer = 0 To order.Length - 1
                keys(i) = offsets(order(i))
            Next
            Array.Sort(keys, order)
            Dim result As Integer() = New Integer(_count - 1) {}
            pool.BeginRepack()
            For Each j As Integer In order
                result(j) = pool.Repack(offsets(j), lengths(j))
            Next
            pool.FinishRepack()
            Return result
        End Function

        ''' <summary>使えない印を付ける（詰め直しの失敗。テストでは、置き場所の扱いを確かめるために呼ぶ）。</summary>
        Friend Sub MarkCorrupted()
            _corrupted = True
        End Sub

        ''' <summary>残す項目の名前の位置が、番号の順に増えているか（詰め直しの速い道に入れるか）。配列を作らずに 1 回なめる。</summary>
        Private Function IsInOffsetOrder(offsets As ChunkedArray(Of Integer)) As Boolean
            Dim previous As Integer = -1
            For j As Integer = 0 To _count - 1
                If (_flags(j) And EntryFlags.Deleted) <> 0 Then Continue For
                Dim current As Integer = offsets(j)
                If current < previous Then Return False
                previous = current
            Next
            Return True
        End Function

        Private Function CompactCore() As Integer()
            Dim map As Integer() = New Integer(_count - 1) {}
            Dim kept As Integer = 0
            ' 名前はその場で前へ寄せるので、位置の小さい順に寄せる。名前の変更（Move）がなければ番号の順 = 位置の順なので、そのまま進めながら寄せる。
            ' 名前の変更があれば、新しい名前はプールの後ろにあって順が食い違うので、先に位置の順に寄せて、新しい位置を覚えておく
            ' （番号の順のまま寄せると、まだ寄せていない名前を上書きする）
            Dim nameOffsets As Integer() = Nothing
            Dim normOffsets As Integer() = Nothing
            ' 名前の変更の後の詰め直しは番号を変えずに名前だけを位置の順に寄せるので、_staleNames が 0 でも番号の順 = 位置の順とは限らない（B-IX-01）。
            ' 残す項目を 1 回なめて、位置が番号の順に増えているかを確かめる（増えていなければ位置の順に寄せる）
            If _staleNames > 0 OrElse Not IsInOffsetOrder(_nameOffset) OrElse Not IsInOffsetOrder(_normOffset) Then
                nameOffsets = RepackInOffsetOrder(_names, _nameOffset, _nameLength)
                normOffsets = RepackInOffsetOrder(_normalizedNames, _normOffset, _normLength)
            Else
                _names.BeginRepack()
                _normalizedNames.BeginRepack()
            End If
            For j As Integer = 0 To _count - 1
                If (_flags(j) And EntryFlags.Deleted) <> 0 Then
                    map(j) = -1
                    Continue For
                End If
                Dim k As Integer = kept
                map(j) = k
                Dim parent As Integer = _parent(j)
                _parent(k) = If(parent < 0, -1, map(parent))
                _nameOffset(k) = If(nameOffsets Is Nothing, _names.Repack(_nameOffset(j), _nameLength(j)), nameOffsets(j))
                _nameLength(k) = _nameLength(j)
                _normOffset(k) = If(normOffsets Is Nothing, _normalizedNames.Repack(_normOffset(j), _normLength(j)), normOffsets(j))
                _normLength(k) = _normLength(j)
                _flags(k) = _flags(j)
                _rootId(k) = _rootId(j)
                _size(k) = _size(j)
                _lastWriteTime(k) = _lastWriteTime(j)
                kept += 1
            Next
            If nameOffsets Is Nothing Then
                _names.FinishRepack()
                _normalizedNames.FinishRepack()
            End If
            _count = kept
            _deletedCount = 0
            _staleNames = 0
            _parent.Shrink(kept)
            _nameOffset.Shrink(kept)
            _nameLength.Shrink(kept)
            _normOffset.Shrink(kept)
            _normLength.Shrink(kept)
            _flags.Shrink(kept)
            _rootId.Shrink(kept)
            _size.Shrink(kept)
            _lastWriteTime.Shrink(kept)
            _roots.Clear()
            For i As Integer = 0 To kept - 1
                If _parent(i) = -1 Then _roots.Add(i)
            Next
            RebuildLookup(kept)
            RebuildFolderPaths()
            Return map
        End Function

        ''' <summary>
        ''' 表示用のフルパス（親をたどって作る。キャッシュしない。07 §1 の 2）。ルートのエントリの名前はルートのパスなので、
        ''' <c>C:\</c> の下は <c>C:\Users</c>、<c>\\nas\share</c> の下は <c>\\nas\share\docs</c> のようになる。
        ''' </summary>
        Public Function GetFullPath(index As Integer) As String
            Check(index)
            Dim chain As New List(Of Integer)()
            Dim current As Integer = index
            While current >= 0
                chain.Add(current)
                current = _parent(current)
            End While
            Dim builder As New StringBuilder()
            For i As Integer = chain.Count - 1 To 0 Step -1
                If builder.Length > 0 AndAlso builder(builder.Length - 1) <> "\"c Then builder.Append("\"c)
                Dim entry As Integer = chain(i)
                Dim offset As Integer = _nameOffset(entry)
                builder.Append(_names.GetChunk(offset >> NamePool.ChunkShift), offset And (NamePool.ChunkSize - 1), _nameLength(entry))
            Next
            Return builder.ToString()
        End Function

        ''' <summary>フォルダの数（フォルダのパスのキャッシュの件数。削除済みを含む）。</summary>
        Public ReadOnly Property FolderCount As Integer
            Get
                Return _folders.Count
            End Get
        End Property

        ''' <summary>エントリの番号から、フォルダの番号（フォルダのパスのキャッシュの中の位置）。フォルダでなければ -1。</summary>
        Public Function GetFolderSlot(index As Integer) As Integer
            Check(index)
            If (_flags(index) And EntryFlags.Directory) = 0 Then Return -1
            ' 作り直しを後に回しているのは、書き込みのまとまりの中だけ（読み取りのロックの中で作り直すと、ほかの読み手と取り合うので、ここでは作り直さない）
            If _folderPathsStale Then Throw New InvalidOperationException("フォルダのパスのキャッシュの作り直しが済んでいません（FlushFolderPaths を呼んでから読みます）。")
            Return _folders.SlotOf(index)
        End Function

        ''' <summary>ルートのエントリ（親が -1）の番号（削除済みを含む。範囲の検索で、範囲の中にあるサブルートを見つけるため。M1-70）。</summary>
        Public ReadOnly Property Roots As IReadOnlyList(Of Integer)
            Get
                Return _roots.AsReadOnly()
            End Get
        End Property

        ''' <summary>
        ''' フォルダのパスのキャッシュの slot 番目を、文字列を作らずに読む（検索の走査用。04 §5、M1-66）。slot はフォルダの番号の小さい順
        ''' （親が先）に並ぶ（2 分探索の前提でもある）ので、slot の順に読めば、親の結果を子より先に求められる。フォルダの番号を返し、検索用のフルパスがある
        ''' 名前プールの塊と、その中の位置・長さを chars・start・length に入れる。キャッシュには、詰め直すまで削除済みのフォルダも残る。
        ''' 読み取りのロックの中で使い、配列は書き換えないこと。
        ''' </summary>
        Public Function GetFolderPath(slot As Integer, ByRef chars As Char(), ByRef start As Integer, ByRef length As Integer) As Integer
            If slot < 0 OrElse slot >= _folders.Count Then Throw New ArgumentOutOfRangeException(NameOf(slot))
            If _folderPathsStale Then Throw New InvalidOperationException("フォルダのパスのキャッシュの作り直しが済んでいません（FlushFolderPaths を呼んでから読みます）。")
            Dim offset As Integer = _folders.Offset(slot)
            chars = _folders.Paths.GetChunk(offset >> NamePool.ChunkShift)
            start = offset And (NamePool.ChunkSize - 1)
            length = _folders.Length(slot)
            Return _folders.Entry(slot)
        End Function

        ''' <summary>フォルダの検索用のフルパス（正規化したもの。キャッシュから作る）。フォルダでなければ Nothing。</summary>
        Public Function GetFolderNormalizedPath(index As Integer) As String
            Dim slot As Integer = GetFolderSlot(index)
            If slot < 0 Then Return Nothing
            Return _folders.Paths.GetString(_folders.Offset(slot), _folders.Length(slot))
        End Function

        ''' <summary>
        ''' パスから項目の番号を引く（M1-37）。path を含むルートのうち、いちばん内側のもの（サブルート）から、名前を 1 つずつ <see cref="Find"/> でたどる。
        ''' <c>\\?\</c>・末尾の区切り・大文字小文字の違いは同じに扱う。なければ -1。
        ''' </summary>
        Public Function FindPath(path As String) As Integer
            Dim normalized As String = FileSystem.FolderPath.Normalize(path)
            If normalized Is Nothing Then Return -1
            Dim best As Integer = -1
            Dim bestLength As Integer = -1
            For Each root As Integer In _roots
                If (_flags(root) And EntryFlags.Deleted) <> 0 Then Continue For
                Dim rootName As String = GetName(root)
                If rootName.Length > bestLength AndAlso RootPath.IsSameOrInside(normalized, rootName) Then
                    best = root
                    bestLength = rootName.Length
                End If
            Next
            If best < 0 Then Return -1
            Dim rest As String = normalized.Substring(bestLength).TrimStart("\"c)
            If rest.Length = 0 Then Return best
            Dim current As Integer = best
            For Each component As String In rest.Split("\"c)
                current = Find(current, component)
                If current < 0 Then Return -1
            Next
            Return current
        End Function

        ''' <summary>
        ''' フォルダのパスのキャッシュを、今のエントリから作り直す（フォルダの名前の変更・詰め直し・検索用の名前の作り直しの後に使う。M1-38・M1-41a・M1-52）。
        ''' 新しいキャッシュを作ってから入れ替える。検索用のフルパスが長すぎるフォルダがあれば、元のキャッシュのまま ArgumentException を投げる
        ''' （名前を変える側が、変える前に長さを確かめる）。
        ''' </summary>
        Public Sub RebuildFolderPaths()
            Dim rebuilt As New FolderPathCache()
            For i As Integer = 0 To _count - 1
                If (_flags(i) And EntryFlags.Directory) = 0 Then Continue For
                Dim length As Integer = BuildFolderPath(rebuilt, i)
                rebuilt.EnsureCapacity(rebuilt.Count + 1)
                rebuilt.Add(i, _pathBuffer, length)
            Next
            _folders = rebuilt
            _folderPathsStale = False
        End Sub

        ''' <summary>
        ''' フォルダの名前の変更で後に回したパスのキャッシュの作り直しを済ませる（<see cref="IndexStore"/> が、書き込みのまとまりの終わりに呼ぶ）。
        ''' 後に回す前に長さを確かめているので、失敗しないはず（失敗したら例外。呼び出し側は索引を使えない印を付ける）。
        ''' </summary>
        Friend Sub FlushFolderPaths()
            If _folderPathsStale Then RebuildFolderPaths()
        End Sub

        ''' <summary>
        ''' 項目の表示用の名前が suffix で終わるか（大文字小文字は区別しない。文字列を作らずに名前プールを読む。本文索引の突き合わせで、Markdown の拡張子かを
        ''' すべての項目について見るため。M3-03a）。
        ''' </summary>
        Public Function NameEndsWith(index As Integer, suffix As String) As Boolean
            Check(index)
            If String.IsNullOrEmpty(suffix) Then Return True
            Dim length As Integer = _nameLength(index)
            If length < suffix.Length Then Return False
            Dim offset As Integer = _nameOffset(index) + length - suffix.Length
            For i As Integer = 0 To suffix.Length - 1
                Dim position As Integer = offset + i
                Dim c As Char = _names.GetChunk(position >> NamePool.ChunkShift)(position And (NamePool.ChunkSize - 1))
                If Char.ToUpperInvariant(c) <> Char.ToUpperInvariant(suffix(i)) Then Return False
            Next
            Return True
        End Function

        ''' <summary>
        ''' 項目の表示用の名前が「\」で終わるか（ドライブの直下 <c>C:\</c> のルート）。そうなら、子のパスとの間に「\」を足さない（<see cref="GetFullPath"/> と
        ''' 同じ規則）。名前に「\」は入らないので、ルートだけが当たる。検索用の名前では決めない（全角の <c>／</c>・<c>＼</c> が正規化で「\」になり、
        ''' <c>b／</c> というフォルダの子のパスから区切りが抜けるため。M1-66）。
        ''' </summary>
        Public Function EndsWithSeparator(index As Integer) As Boolean
            Check(index)
            Dim length As Integer = _nameLength(index)
            If length = 0 Then Return False
            Dim last As Integer = _nameOffset(index) + length - 1
            Return _names.GetChunk(last >> NamePool.ChunkShift)(last And (NamePool.ChunkSize - 1)) = "\"c
        End Function

        ''' <summary>フォルダ index の検索用のフルパスの長さを、親をたどって数える（キャッシュを使わない）。</summary>
        Private Function FolderPathLengthByWalking(index As Integer) As Integer
            Dim length As Integer = 0
            Dim current As Integer = index
            Dim childLength As Integer = -1
            While current >= 0
                Dim own As Integer = _normLength(current)
                ' 子との区切り（ドライブの直下 C:\ のように「\」で終わる名前の後には付けない）
                If childLength >= 0 AndAlso Not EndsWithSeparator(current) Then length += 1
                length += own
                childLength = own
                current = _parent(current)
            End While
            Return length
        End Function

        ''' <summary>parent の下に、検索用の名前の長さが normalizedLength のフォルダを置いたときの、検索用のフルパスの長さ。</summary>
        Private Function FolderPathLengthOf(cache As FolderPathCache, parent As Integer, normalizedLength As Integer) As Integer
            If parent < 0 Then Return normalizedLength
            Dim parentSlot As Integer = cache.SlotOf(parent)
            Dim parentLength As Integer = cache.Length(parentSlot)
            Return parentLength + If(EndsWithSeparator(parent), 0, 1) + normalizedLength
        End Function

        ''' <summary>
        ''' フォルダ index の検索用のフルパス（親のパス + 「\」+ 検索用の名前）を作業用の配列に組み立て、その長さを返す（親は cache に入っていること）。
        ''' </summary>
        ''' <exception cref="ArgumentException">長すぎる（Int16 を超える）。</exception>
        Private Function BuildFolderPath(cache As FolderPathCache, index As Integer) As Integer
            Dim parent As Integer = _parent(index)
            Dim normOffset As Integer = _normOffset(index)
            Dim normLength As Integer = _normLength(index)
            If FolderPathLengthOf(cache, parent, normLength) > Short.MaxValue Then
                Throw New ArgumentException("フォルダのパスが長すぎます: " & GetFullPath(index), NameOf(index))
            End If
            Dim length As Integer = 0
            If parent >= 0 Then
                Dim parentSlot As Integer = cache.SlotOf(parent)
                Dim parentOffset As Integer = cache.Offset(parentSlot)
                Dim parentLength As Integer = cache.Length(parentSlot)
                Array.Copy(cache.Paths.GetChunk(parentOffset >> NamePool.ChunkShift), parentOffset And (NamePool.ChunkSize - 1), _pathBuffer, 0, parentLength)
                length = parentLength
                If Not EndsWithSeparator(parent) Then
                    _pathBuffer(length) = "\"c
                    length += 1
                End If
            End If
            Array.Copy(_normalizedNames.GetChunk(normOffset >> NamePool.ChunkShift), normOffset And (NamePool.ChunkSize - 1), _pathBuffer, length, normLength)
            Return length + normLength
        End Function

        ''' <summary>
        ''' (親の番号, 名前) の項目の番号。なければ -1。名前は大文字小文字だけを区別しない（OS と同じ）。大文字小文字だけが違う項目が
        ''' 同じフォルダに複数あるとき（大文字小文字を区別するフォルダ）は、表記まで同じものを返し、なければ先に足したものを返す。
        ''' </summary>
        Public Function Find(parent As Integer, name As String) As Integer
            Return FindCore(parent, name, exactOnly:=False)
        End Function

        ''' <summary>(親の番号, 名前) の項目のうち、表記まで同じもの（序数比較）の番号。なければ -1（再スキャンで、大文字小文字だけが違う兄弟を見分けるため）。</summary>
        Public Function FindExact(parent As Integer, name As String) As Integer
            Return FindCore(parent, name, exactOnly:=True)
        End Function

        Private Function FindCore(parent As Integer, name As String, exactOnly As Boolean) As Integer
            If name Is Nothing Then Return -1
            Dim mask As Integer = _lookup.Length - 1
            Dim slot As Integer = HashOf(parent, name) And mask
            Dim fallback As Integer = -1
            While _lookup(slot) <> 0
                Dim candidate As Integer = _lookup(slot) - 1
                If _parent(candidate) = parent AndAlso (_flags(candidate) And EntryFlags.Deleted) = 0 AndAlso
                   _names.EqualsIgnoreCase(_nameOffset(candidate), _nameLength(candidate), name) Then
                    If _names.EqualsOrdinal(_nameOffset(candidate), _nameLength(candidate), name) Then Return candidate
                    If fallback < 0 Then fallback = candidate
                End If
                slot = (slot + 1) And mask
            End While
            Return If(exactOnly, -1, fallback)
        End Function

        ''' <summary>
        ''' 項目の名前の大文字小文字だけを変える（再スキャンで、大文字小文字だけを変えた項目を、消して足し直さずに直すため。フォルダの配下を保つ。M1-45）。
        ''' 大文字小文字を区別しない比較で同じ名前に限る（長さも引き当てのハッシュも変わらないので、名前をその場で書き換える）。
        ''' 検索用の名前が変わるとき（まれ）は、それも書き換え、フォルダならパスのキャッシュを作り直す。
        ''' 検索用の名前の長さが変わるときは何もせずに False を返す（呼び出し側が消して足し直す）。
        ''' </summary>
        ''' <exception cref="ArgumentException">大文字小文字を区別しない比較で違う名前・削除済みの項目。</exception>
        Public Function ChangeCase(index As Integer, newName As String) As Boolean
            ThrowIfCorrupted()
            BumpStructureVersion()
            Check(index)
            If (_flags(index) And EntryFlags.Deleted) <> 0 Then Throw New ArgumentException("削除済みの項目は書き換えられません。", NameOf(index))
            Dim offset As Integer = _nameOffset(index)
            Dim length As Integer = _nameLength(index)
            If newName Is Nothing OrElse Not _names.EqualsIgnoreCase(offset, length, newName) Then Throw New ArgumentException("大文字小文字だけが違う名前にします。", NameOf(newName))
            Dim normalized As String = _normalizer.Normalize(newName)
            Dim normalizedChanged As Boolean = Not _normalizedNames.EqualsOrdinal(_normOffset(index), _normLength(index), normalized)
            If normalizedChanged AndAlso normalized.Length <> _normLength(index) Then Return False
            _names.Overwrite(offset, newName)
            If normalizedChanged Then
                _normalizedNames.Overwrite(_normOffset(index), normalized)
                If (_flags(index) And EntryFlags.Directory) <> 0 Then RebuildFolderPaths()
            End If
            _contentVersion += 1
            Return True
        End Function

        ''' <summary>
        ''' 項目の名前を変える・別のフォルダへ移す（変更監視の名前の変更。04 §4.4、M1-52）。フォルダなら配下はそのまま付いていき、
        ''' フォルダのパスのキャッシュを作り直す。新しい名前は名前プールの後ろに足す（前の名前は詰め直しで取り除く）。
        ''' newParent が index より後の番号なら、「親は子より前」を守れないので何もせずに False を返す（呼び出し側が消して足し直す）。
        ''' 同じ名前の別の項目が newParent にあれば、呼び出し側が先に消す。
        ''' deferFolderPaths が True なら、フォルダのパスのキャッシュの作り直しを、書き込みのまとまりの終わり（<see cref="FlushFolderPaths"/>）に回す
        ''' （フォルダをまとめて移すとき、1 回ごとに作り直さない。100 万件で 1 回 30〜50 ms。長すぎるパスができうるときは、その場で作り直す）。
        ''' </summary>
        ''' <exception cref="ArgumentException">
        ''' 削除済みの項目・ルート、新しい親がフォルダでない・削除済み、名前が空・長すぎる、移した後のフォルダのパスが長すぎる（そのときは元のまま）。
        ''' </exception>
        Public Function Move(index As Integer, newParent As Integer, newName As String, Optional deferFolderPaths As Boolean = False) As Boolean
            ThrowIfCorrupted()
            BumpStructureVersion()
            Check(index)
            If newParent < 0 OrElse newParent >= _count Then Throw New ArgumentOutOfRangeException(NameOf(newParent))
            If (_flags(index) And EntryFlags.Deleted) <> 0 Then Throw New ArgumentException("削除済みの項目は動かせません。", NameOf(index))
            If _parent(index) < 0 Then Throw New ArgumentException("ルートは動かせません。", NameOf(index))
            If (_flags(newParent) And EntryFlags.Directory) = 0 Then Throw New ArgumentException("新しい親がフォルダではありません。", NameOf(newParent))
            If (_flags(newParent) And EntryFlags.Deleted) <> 0 Then Throw New ArgumentException("新しい親は削除済みです。", NameOf(newParent))
            If String.IsNullOrEmpty(newName) Then Throw New ArgumentException("名前が空です。", NameOf(newName))
            If newParent >= index Then Return False
            ' 同じフォルダの中で大文字小文字だけを変えるなら、その場で書き換える
            If newParent = _parent(index) AndAlso _names.EqualsIgnoreCase(_nameOffset(index), _nameLength(index), newName) AndAlso ChangeCase(index, newName) Then Return True
            Dim normalized As String = _normalizer.Normalize(newName)
            If newName.Length > Short.MaxValue OrElse normalized.Length > Short.MaxValue Then Throw New ArgumentException("名前が長すぎます。", NameOf(newName))
            ' 引き当てのハッシュに枠を 1 つ足すので、先に空きを確かめる（前の枠は残る）
            If (_count + 1L + _staleSlots) * 2L > _lookup.Length Then RebuildLookup(_count + 1)
            Dim isFolder As Boolean = (_flags(index) And EntryFlags.Directory) <> 0
            Dim oldParent As Integer = _parent(index)
            Dim oldNameOffset As Integer = _nameOffset(index)
            Dim oldNameLength As Short = _nameLength(index)
            Dim oldNormOffset As Integer = _normOffset(index)
            Dim oldNormLength As Short = _normLength(index)
            Dim oldPathLength As Integer = If(isFolder, FolderPathLengthByWalking(index), 0)
            _parent(index) = newParent
            _nameOffset(index) = _names.Append(newName)
            _nameLength(index) = CShort(newName.Length)
            _normOffset(index) = _normalizedNames.Append(normalized)
            _normLength(index) = CShort(normalized.Length)
            If isFolder Then
                ' 配下のパスは、このフォルダのパスが延びた分だけ延びる。いちばん長いパスにその分を足しても収まるなら、作り直しを後に回せる
                Dim bound As Long = CLng(If(_folderPathsStale, _folderLengthBound, _folders.MaxLength)) + Math.Max(0, FolderPathLengthByWalking(index) - oldPathLength)
                If deferFolderPaths AndAlso bound <= Short.MaxValue Then
                    _folderPathsStale = True
                    _folderLengthBound = CInt(bound)
                Else
                    Try
                        RebuildFolderPaths()
                    Catch
                        ' パスが長すぎる。元に戻す（足した名前は、詰め直しで取り除く）
                        _parent(index) = oldParent
                        _nameOffset(index) = oldNameOffset
                        _nameLength(index) = oldNameLength
                        _normOffset(index) = oldNormOffset
                        _normLength(index) = oldNormLength
                        Throw
                    End Try
                End If
            End If
            InsertIntoLookup(index)
            _staleSlots += 1
            _staleNames += 1
            _contentVersion += 1
            Return True
        End Function

        ''' <summary>フォルダ index の直下の項目の番号（削除済みを除く。番号の小さい順）。子は親より後ろにあるので、後ろへ 1 回なめる（閲覧時補正。M1-59）。</summary>
        Public Function GetChildren(index As Integer) As List(Of Integer)
            Check(index)
            Dim result As New List(Of Integer)()
            If (_flags(index) And EntryFlags.Directory) = 0 Then Return result
            For j As Integer = index + 1 To _count - 1
                If _parent(j) = index AndAlso (_flags(j) And EntryFlags.Deleted) = 0 Then result.Add(j)
            Next
            Return result
        End Function

        ''' <summary>
        ''' folder（フォルダの行）の直下のフォルダのうち、配下（孫以下・入れ子のルートを含む）に、名前が extensions（「.md」の形。大文字小文字は区別しない）の
        ''' どれかで終わるファイルがあるものの名前（M2-43。ビューワのファイルパネルで、Markdown を含むフォルダだけを出す）。削除済みの行は見ない。
        ''' 親は子より前にあるので、前から 1 回たどり、直下のどのフォルダの配下かを伝える。入れ子のルートは、パスで直下のどのフォルダの中かを決める。
        ''' </summary>
        Public Function ChildFoldersContaining(folder As Integer, extensions As IEnumerable(Of String)) As HashSet(Of String)
            Check(folder)
            Dim result As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            If (_flags(folder) And EntryFlags.Directory) = 0 OrElse (_flags(folder) And EntryFlags.Deleted) <> 0 OrElse extensions Is Nothing Then Return result
            Dim suffixes As String() = extensions.Where(Function(extension) Not String.IsNullOrEmpty(extension)).ToArray()
            If suffixes.Length = 0 Then Return result
            ' 行 → 直下のどのフォルダの配下か（そのフォルダの名前）
            Dim owner As New Dictionary(Of Integer, String)()
            Dim start As Integer = folder + 1
            Dim prefix As String = GetFullPath(folder).TrimEnd("\"c) & "\"
            For Each root As Integer In _roots
                If root = folder OrElse (_flags(root) And EntryFlags.Deleted) <> 0 Then Continue For
                Dim rootPath As String = GetFullPath(root)
                If Not rootPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) OrElse rootPath.Length <= prefix.Length Then Continue For
                Dim rest As String = rootPath.Substring(prefix.Length)
                Dim cut As Integer = rest.IndexOf("\"c)
                owner(root) = If(cut < 0, rest, rest.Substring(0, cut))
                start = Math.Min(start, root + 1)
            Next
            For j As Integer = start To _count - 1
                Dim flags As EntryFlags = _flags(j)
                If (flags And EntryFlags.Deleted) <> 0 Then Continue For
                Dim parent As Integer = _parent(j)
                If parent = folder Then
                    ' 直下のフォルダ（直下のファイルは見ない）
                    If (flags And EntryFlags.Directory) <> 0 Then owner(j) = GetName(j)
                    Continue For
                End If
                Dim name As String = Nothing
                If parent < 0 OrElse Not owner.TryGetValue(parent, name) OrElse result.Contains(name) Then Continue For
                If (flags And EntryFlags.Directory) <> 0 Then
                    owner(j) = name
                Else
                    Dim fileName As String = GetName(j)
                    If suffixes.Any(Function(suffix) fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) Then result.Add(name)
                End If
            Next
            Return result
        End Function

        ''' <summary>フォルダ index の配下の項目の番号（削除済みを除く。番号の小さい順）。後ろへ 1 回なめる。</summary>
        Public Function GetDescendants(index As Integer) As List(Of Integer)
            Check(index)
            Dim result As New List(Of Integer)()
            If (_flags(index) And EntryFlags.Directory) = 0 Then Return result
            ' 親は子より前なので、配下の印を前から順に伝える
            Dim inside As New HashSet(Of Integer) From {index}
            For j As Integer = index + 1 To _count - 1
                If (_flags(j) And EntryFlags.Deleted) <> 0 Then Continue For
                If inside.Contains(_parent(j)) Then
                    result.Add(j)
                    If (_flags(j) And EntryFlags.Directory) <> 0 Then inside.Add(j)
                End If
            Next
            Return result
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

        ''' <summary>エントリの列の塊の数（検索の走査用。<see cref="GetEntryChunk"/>）。</summary>
        Public ReadOnly Property EntryChunkCount As Integer
            Get
                Return (_count + ChunkedArray(Of Integer).ChunkSize - 1) >> ChunkedArray(Of Integer).ChunkShift
            End Get
        End Property

        ''' <summary>
        ''' エントリの列の塊（<see cref="ChunkedArray(Of T).ChunkSize"/> 件ずつ）を返す（検索の走査で、列の配列を直接読むため。04 §5、M1-65）。
        ''' 読み取りのロックの中で使い、ロックの外へ持ち越さない。削除済みの項目も含む（<see cref="EntryChunk"/>）。
        ''' </summary>
        Public Function GetEntryChunk(chunkIndex As Integer) As EntryChunk
            If chunkIndex < 0 OrElse chunkIndex >= EntryChunkCount Then Throw New ArgumentOutOfRangeException(NameOf(chunkIndex))
            Dim start As Integer = chunkIndex << ChunkedArray(Of Integer).ChunkShift
            Return New EntryChunk(start, Math.Min(ChunkedArray(Of Integer).ChunkSize, _count - start), _parent.GetChunk(chunkIndex), _flags.GetChunk(chunkIndex),
                                  _nameOffset.GetChunk(chunkIndex), _nameLength.GetChunk(chunkIndex), _normOffset.GetChunk(chunkIndex), _normLength.GetChunk(chunkIndex))
        End Function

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
            _staleSlots = 0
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

        ''' <summary>
        ''' フォルダのパスのキャッシュ（04 §4.1、M1-37）。フォルダの番号ごとに、エントリの番号（小さい順）と、検索用のフルパスの位置・長さを持つ
        ''' （1 フォルダ 10 バイト + パス）。パスは 1 つの名前プールに連結する。
        ''' </summary>
        Private NotInheritable Class FolderPathCache

            Public ReadOnly Entry As New ChunkedArray(Of Integer)()
            Public ReadOnly Offset As New ChunkedArray(Of Integer)()
            Public ReadOnly Length As New ChunkedArray(Of Short)()
            Public ReadOnly Paths As New NamePool()
            Public Count As Integer

            ''' <summary>いちばん長いパスの長さ（名前の変更で、作り直しを後に回してよいかの見積もりに使う）。</summary>
            Public MaxLength As Integer

            Public Sub EnsureCapacity(capacity As Integer)
                If capacity <= Entry.Capacity Then Return
                Entry.EnsureCapacity(capacity)
                Offset.EnsureCapacity(capacity)
                Length.EnsureCapacity(capacity)
            End Sub

            ''' <summary>フォルダ index の、検索用のフルパス（chars の先頭から length 文字）を最後に足す。</summary>
            Public Sub Add(index As Integer, chars As Char(), pathLength As Integer)
                Entry(Count) = index
                Offset(Count) = Paths.Append(chars, 0, pathLength)
                Length(Count) = CShort(pathLength)
                Count += 1
                If pathLength > MaxLength Then MaxLength = pathLength
            End Sub

            ''' <summary>エントリの番号から、フォルダの番号（2 分探索。番号は小さい順に並んでいる）。なければ -1。</summary>
            Public Function SlotOf(index As Integer) As Integer
                Dim low As Integer = 0
                Dim high As Integer = Count - 1
                While low <= high
                    Dim middle As Integer = low + (high - low) \ 2
                    Dim entryIndex As Integer = Entry(middle)
                    If entryIndex = index Then Return middle
                    If entryIndex < index Then
                        low = middle + 1
                    Else
                        high = middle - 1
                    End If
                End While
                Return -1
            End Function

        End Class

    End Class

End Namespace
