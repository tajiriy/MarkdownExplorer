''' <summary>
''' 名前索引のデータ構造（04 §4.1）。フルパスを文字列で持たず、「親への参照 + 名前」を列ごとの配列で持つ。
''' 1 件あたり 36 バイト（ParentIndex 4、NameOffset 4、NameLength 2、NormOffset 4、NormLength 2、Flags 2、RootId 2、Size 8、LastWriteTime 8）。
''' 名前は全エントリ分を連結した Char の配列（名前プール）に入れる。表示用と検索用（正規化済み）の 2 本。
''' スパイクなので、追加だけを扱う（削除・コンパクションは本体で作る）。
''' </summary>
Friend NotInheritable Class NameIndex

    Friend Const FlagDirectory As UShort = &H1US
    Friend Const FlagHidden As UShort = &H2US
    Friend Const FlagSystem As UShort = &H4US
    Friend Const FlagReparsePoint As UShort = &H8US
    Friend Const FlagCloudOnly As UShort = &H10US
    Friend Const FlagDeleted As UShort = &H20US

    Private _count As Integer
    Private _parentIndex As Integer()
    Private _nameOffset As Integer()
    Private _nameLength As Short()
    Private _normOffset As Integer()
    Private _normLength As Short()
    Private _flags As UShort()
    Private _rootId As UShort()
    Private _size As Long()
    Private _lastWriteTime As Long()

    Private _names As Char()
    Private _namesUsed As Integer
    Private _norms As Char()
    Private _normsUsed As Integer

    ''' <summary>引き当て用のハッシュ（(親, 名前) → 番号）。番号 + 1 を入れ、0 は空き。開番地法。</summary>
    Private _lookup As Integer()

    Friend Sub New(initialCapacity As Integer)
        _parentIndex = New Integer(initialCapacity - 1) {}
        _nameOffset = New Integer(initialCapacity - 1) {}
        _nameLength = New Short(initialCapacity - 1) {}
        _normOffset = New Integer(initialCapacity - 1) {}
        _normLength = New Short(initialCapacity - 1) {}
        _flags = New UShort(initialCapacity - 1) {}
        _rootId = New UShort(initialCapacity - 1) {}
        _size = New Long(initialCapacity - 1) {}
        _lastWriteTime = New Long(initialCapacity - 1) {}
        _names = New Char(initialCapacity * 16 - 1) {}
        _norms = New Char(initialCapacity * 16 - 1) {}
    End Sub

    Friend ReadOnly Property Count As Integer
        Get
            Return _count
        End Get
    End Property

    Friend ReadOnly Property NamePoolLength As Integer
        Get
            Return _namesUsed
        End Get
    End Property

    ''' <summary>エントリを追加し、番号を返す。正規化済みの名前もあわせて入れる。</summary>
    Friend Function Add(parentIndex As Integer, name As String, normalized As String, flags As UShort, size As Long, lastWriteTime As Long) As Integer
        If _count = _parentIndex.Length Then GrowEntries()
        Dim index As Integer = _count
        _parentIndex(index) = parentIndex
        _nameOffset(index) = AppendChars(_names, _namesUsed, name)
        _nameLength(index) = CShort(name.Length)
        _normOffset(index) = AppendChars(_norms, _normsUsed, normalized)
        _normLength(index) = CShort(normalized.Length)
        _flags(index) = flags
        _size(index) = size
        _lastWriteTime(index) = lastWriteTime
        _count += 1
        Return index
    End Function

    Friend Function GetName(index As Integer) As String
        Return New String(_names, _nameOffset(index), _nameLength(index))
    End Function

    ''' <summary>検索の走査用（T3）: 検索用の名前プールと、各エントリの位置・長さ。走査中に文字列を作らないため、配列を直接渡す。</summary>
    Friend ReadOnly Property NormPool As Char()
        Get
            Return _norms
        End Get
    End Property

    Friend Function NormOffset(index As Integer) As Integer
        Return _normOffset(index)
    End Function

    Friend Function NormLength(index As Integer) As Integer
        Return _normLength(index)
    End Function

    ''' <summary>検索の走査用（T3）: フォルダの検索用のパス（案 2）の配列と、各フォルダの位置・長さ。BuildFolderNormPathPool の後に使う。</summary>
    Friend ReadOnly Property FolderPathPool As Char()
        Get
            Return _folderPathPool
        End Get
    End Property

    Friend Function FolderPathOffset(index As Integer) As Integer
        Return _folderPathOffset(index)
    End Function

    Friend Function FolderPathLength(index As Integer) As Integer
        Return _folderPathLength(index)
    End Function

    Friend Function GetParent(index As Integer) As Integer
        Return _parentIndex(index)
    End Function

    Friend Function IsDirectory(index As Integer) As Boolean
        Return (_flags(index) And FlagDirectory) <> 0
    End Function

    ''' <summary>配列の余り（伸ばしたときの空き）を切り詰める。読み込み後・スキャン後の状態にするため。</summary>
    Friend Sub TrimExcess()
        Array.Resize(_parentIndex, _count)
        Array.Resize(_nameOffset, _count)
        Array.Resize(_nameLength, _count)
        Array.Resize(_normOffset, _count)
        Array.Resize(_normLength, _count)
        Array.Resize(_flags, _count)
        Array.Resize(_rootId, _count)
        Array.Resize(_size, _count)
        Array.Resize(_lastWriteTime, _count)
        Array.Resize(_names, _namesUsed)
        Array.Resize(_norms, _normsUsed)
    End Sub

    ''' <summary>
    ''' 検索用の名前プールを、表示用の名前から作り直す（スナップショットに検索用を保存せず、読み込み時に作り直す場合の時間を測るため。04 §4.5）。
    ''' </summary>
    Friend Sub RebuildNormalizedPool(normalize As Func(Of String, String))
        Dim pool As Char() = New Char(_namesUsed + _namesUsed \ 8) {}
        Dim used As Integer = 0
        For i As Integer = 0 To _count - 1
            Dim normalized As String = normalize(GetName(i))
            _normOffset(i) = AppendChars(pool, used, normalized)
            _normLength(i) = CShort(normalized.Length)
        Next
        Array.Resize(pool, used)
        _norms = pool
        _normsUsed = used
    End Sub

    ''' <summary>
    ''' 引き当て用のハッシュを作る（負荷率 0.5）。キーは (親の番号, 名前)。名前の比較は OS と同じ
    ''' 「大文字小文字だけを区別しない序数比較」に近いもの（ここでは ToUpperInvariant）で、検索用の正規化は使わない（04 §4.1）。
    ''' </summary>
    Friend Sub BuildLookup()
        Dim capacity As Integer = 1
        While capacity < _count * 2
            capacity <<= 1
        End While
        _lookup = New Integer(capacity - 1) {}
        Dim mask As Integer = capacity - 1
        For i As Integer = 0 To _count - 1
            Dim slot As Integer = HashOf(_parentIndex(i), _names, _nameOffset(i), _nameLength(i)) And mask
            While _lookup(slot) <> 0
                slot = (slot + 1) And mask
            End While
            _lookup(slot) = i + 1
        Next
    End Sub

    ''' <summary>再スキャンで見つけた項目の属性・サイズ・更新日時を更新する。変わったら True。</summary>
    Friend Function Update(index As Integer, flags As UShort, size As Long, lastWriteTime As Long) As Boolean
        If _flags(index) = flags AndAlso _size(index) = size AndAlso _lastWriteTime(index) = lastWriteTime Then Return False
        _flags(index) = flags
        _size(index) = size
        _lastWriteTime(index) = lastWriteTime
        Return True
    End Function

    ''' <summary>削除済みの印を付ける（04 §4.1。詰め直しは本体で作る）。新たに印を付けたら True。</summary>
    Friend Function MarkDeleted(index As Integer) As Boolean
        If (_flags(index) And FlagDeleted) <> 0 Then Return False
        _flags(index) = _flags(index) Or FlagDeleted
        Return True
    End Function

    ''' <summary>追加した項目を引き当てのハッシュに入れる。負荷率が 0.5 を超えるなら作り直す。</summary>
    Friend Sub AddToLookup(index As Integer)
        If _count * 2 > _lookup.Length Then
            BuildLookup()
            Return
        End If
        Dim mask As Integer = _lookup.Length - 1
        Dim slot As Integer = HashOf(_parentIndex(index), _names, _nameOffset(index), _nameLength(index)) And mask
        While _lookup(slot) <> 0
            slot = (slot + 1) And mask
        End While
        _lookup(slot) = index + 1
    End Sub

    ''' <summary>(親, 名前) から番号を引く。なければ -1。</summary>
    Friend Function Find(parentIndex As Integer, name As String) As Integer
        Dim mask As Integer = _lookup.Length - 1
        Dim chars As Char() = name.ToCharArray()
        Dim slot As Integer = HashOf(parentIndex, chars, 0, chars.Length) And mask
        While _lookup(slot) <> 0
            Dim candidate As Integer = _lookup(slot) - 1
            If _parentIndex(candidate) = parentIndex AndAlso
               String.Compare(GetName(candidate), name, StringComparison.OrdinalIgnoreCase) = 0 Then
                Return candidate
            End If
            slot = (slot + 1) And mask
        End While
        Return -1
    End Function

    ''' <summary>フォルダのフルパス（表示用・検索用）。フォルダの分だけ持つ（ファイルは Nothing）。04 §4.1</summary>
    Private _folderPaths As String()
    Private _folderNormPaths As String()

    ''' <summary>フォルダのフルパスのキャッシュを作る。番号は「親 &lt; 子」なので、前から順に親のパスに足していける。</summary>
    Friend Sub BuildFolderPathCache()
        _folderPaths = New String(_count - 1) {}
        _folderNormPaths = New String(_count - 1) {}
        For i As Integer = 0 To _count - 1
            If Not IsDirectory(i) Then Continue For
            Dim name As String = GetName(i)
            Dim normalized As String = New String(_norms, _normOffset(i), _normLength(i))
            Dim parent As Integer = _parentIndex(i)
            If parent < 0 Then
                _folderPaths(i) = name
                _folderNormPaths(i) = normalized
            Else
                _folderPaths(i) = JoinPath(_folderPaths(parent), name)
                _folderNormPaths(i) = JoinPath(_folderNormPaths(parent), normalized)
            End If
        Next
    End Sub

    Friend Function GetFolderPath(index As Integer) As String
        Return _folderPaths(index)
    End Function

    ''' <summary>案 2: フォルダの検索用のパスだけを、1 本の文字の配列に連結して持つ（表示用のパスは必要なときに親をたどって作る）。</summary>
    Private _folderPathOffset As Integer()
    Private _folderPathLength As Integer()
    Private _folderPathPool As Char()

    ''' <summary>
    ''' 案 2 のキャッシュを作る。文字列のオブジェクトを作らないので、1 本あたりの見出し（約 26 バイト）と、
    ''' 全エントリ分の参照の配列（8 バイト × 件数）が要らない。
    ''' </summary>
    Friend Sub BuildFolderNormPathPool()
        _folderPathOffset = New Integer(_count - 1) {}
        _folderPathLength = New Integer(_count - 1) {}
        Dim pool As Char() = New Char((1 << 20) - 1) {}
        Dim used As Integer = 0
        For i As Integer = 0 To _count - 1
            If Not IsDirectory(i) Then
                _folderPathOffset(i) = -1
                Continue For
            End If
            Dim parent As Integer = _parentIndex(i)
            Dim parentLength As Integer = If(parent < 0, 0, _folderPathLength(parent))
            Dim parentOffset As Integer = If(parent < 0, 0, _folderPathOffset(parent))
            Dim separator As Boolean = parentLength > 0 AndAlso pool(parentOffset + parentLength - 1) <> "\"c
            Dim need As Integer = parentLength + If(separator, 1, 0) + _normLength(i)
            If used + need > pool.Length Then Array.Resize(pool, Math.Max(pool.Length * 2, used + need))
            _folderPathOffset(i) = used
            Array.Copy(pool, parentOffset, pool, used, parentLength)
            used += parentLength
            If separator Then
                pool(used) = "\"c
                used += 1
            End If
            Array.Copy(_norms, _normOffset(i), pool, used, _normLength(i))
            used += _normLength(i)
            _folderPathLength(i) = need
        Next
        Array.Resize(pool, used)
        _folderPathPool = pool
    End Sub

    Friend Function AverageFolderNormPathLength() As Double
        Dim total As Long = 0
        Dim n As Integer = 0
        For i As Integer = 0 To _count - 1
            If _folderPathOffset(i) >= 0 Then
                total += _folderPathLength(i)
                n += 1
            End If
        Next
        Return If(n = 0, 0.0, total / CDbl(n))
    End Function

    Friend Function GetFolderNormPath(index As Integer) As String
        Return New String(_folderPathPool, _folderPathOffset(index), _folderPathLength(index))
    End Function

    Friend Function GetFolderNormPathString(index As Integer) As String
        Return _folderNormPaths(index)
    End Function

    Friend Function FolderCount() As Integer
        Dim n As Integer = 0
        For i As Integer = 0 To _count - 1
            If IsDirectory(i) Then n += 1
        Next
        Return n
    End Function

    Friend Function AverageFolderPathLength() As Double
        Dim total As Long = 0
        Dim n As Integer = 0
        For i As Integer = 0 To _count - 1
            If _folderPaths(i) IsNot Nothing Then
                total += _folderPaths(i).Length
                n += 1
            End If
        Next
        Return If(n = 0, 0.0, total / CDbl(n))
    End Function

    Private Shared Function JoinPath(directory As String, name As String) As String
        If directory.EndsWith("\", StringComparison.Ordinal) Then Return directory & name
        Return directory & "\" & name
    End Function

    Friend ReadOnly Property LookupCapacity As Integer
        Get
            Return If(_lookup Is Nothing, 0, _lookup.Length)
        End Get
    End Property

    ''' <summary>
    ''' FNV-1a。VB は整数のあふれを例外にするので、Long で計算して 32 ビットに切り詰める
    ''' （32 ビット × 24 ビットの積は Long に収まる）。
    ''' </summary>
    Private Shared Function HashOf(parentIndex As Integer, chars As Char(), offset As Integer, length As Integer) As Integer
        Dim h As Long = (2166136261L Xor parentIndex) And &HFFFFFFFFL
        For i As Integer = offset To offset + length - 1
            h = ((h Xor AscW(Char.ToUpperInvariant(chars(i)))) * 16777619L) And &HFFFFFFFFL
        Next
        Return CInt(h And &H7FFFFFFFL)
    End Function

    ''' <summary>
    ''' 配列を伸ばすときの増え方（M0-11 の比較用）。1 なら 2 倍、8 なら 1/8 ずつ増やす。
    ''' 切り詰めた後に 1 件足すと、2 倍では列と名前プールが丸ごと倍になり、メモリが大きく増えるため。
    ''' </summary>
    Friend Shared Property GrowthDivisor As Integer = 1

    Private Shared Function AppendChars(ByRef pool As Char(), ByRef used As Integer, text As String) As Integer
        If used + text.Length > pool.Length Then
            Array.Resize(pool, Math.Max(pool.Length + Math.Max(pool.Length \ GrowthDivisor, 4096), used + text.Length))
        End If
        text.CopyTo(0, pool, used, text.Length)
        Dim offset As Integer = used
        used += text.Length
        Return offset
    End Function

    Private Sub GrowEntries()
        Dim size As Integer = _parentIndex.Length + Math.Max(_parentIndex.Length \ GrowthDivisor, 1024)
        Array.Resize(_parentIndex, size)
        Array.Resize(_nameOffset, size)
        Array.Resize(_nameLength, size)
        Array.Resize(_normOffset, size)
        Array.Resize(_normLength, size)
        Array.Resize(_flags, size)
        Array.Resize(_rootId, size)
        Array.Resize(_size, size)
        Array.Resize(_lastWriteTime, size)
    End Sub

End Class
