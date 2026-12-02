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
            Return index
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

        Private Function Check(index As Integer) As Integer
            If index < 0 OrElse index >= _count Then Throw New ArgumentOutOfRangeException(NameOf(index))
            Return index
        End Function

    End Class

End Namespace
