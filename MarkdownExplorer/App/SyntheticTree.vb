Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem

''' <summary>
''' 診断用の合成のフォルダの木（メモリの測定。M1-83b）。ルート <c>E:\</c> の下に、親を既存のフォルダからランダムに選んで（深さの上限を超えるなら、
''' 上限の 1 つ手前の先祖にして）項目を足した木を、
''' 列挙（<see cref="IDirectoryEnumerator"/>）として見せる。測る側のメモリを索引と比べて小さく保つため、名前は持たずに番号から作る
''' （名前の最後の <c>_</c> の後ろが番号なので、列挙するフォルダのパスから番号が分かる）。持つのは親・種類・子の並び（1 件あたり約 13 バイト）。
''' 列挙は複数のスレッドから同時に呼んでよい（<see cref="RemoveFiles"/>・<see cref="AddFiles"/> は、列挙していない間に呼ぶ）。
''' </summary>
Friend NotInheritable Class SyntheticTree
    Implements IDirectoryEnumerator

    ''' <summary>ルートのフォルダ。</summary>
    Friend Const RootFolder As String = "E:\"

    ''' <summary>C:\ に近い構成の名前の語（平均 6.5 文字。語 2 つ + 10 進の番号 + 拡張子で、名前の平均を T2 の C:\ の 24.5 文字に合わせる）。</summary>
    Private Shared ReadOnly LongWords As String() = {"project", "settings", "report", "markdown", "readme", "meeting", "仕様書", "議事録", "estimate", "design", "summary", "documents"}
    ''' <summary>フォルダの多い構成の名前の語（6 文字。語 2 つ + 36 進の番号 + 拡張子で、名前の平均を T2 の D:\ の 21.0 文字に合わせる）。</summary>
    Private Shared ReadOnly ShortWords As String() = {"design", "source", "backup", "images", "report", "config", "assets", "public", "vendor", "module", "script", "sample"}
    Private Shared ReadOnly Extensions As String() = {".md", ".txt", ".xlsx", ".pdf", ".docx", ".png"}
    Private Shared ReadOnly Modified As New DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)

    Private ReadOnly _shortNames As Boolean
    Private ReadOnly _random As Random
    Private ReadOnly _count As Integer
    Private ReadOnly _isFolder As Boolean()
    ''' <summary>フォルダの番号ごとの、子の並びの始まり（<see cref="_children"/> の中。終わりは次の番号の始まり）。</summary>
    Private ReadOnly _childStart As Integer()
    Private ReadOnly _children As Integer()
    Private ReadOnly _removed As Boolean()
    ''' <summary>後から足したファイル（親の番号 → 足したファイルの番号）。</summary>
    Private ReadOnly _added As New Dictionary(Of Integer, List(Of Integer))()
    Private _nextId As Integer

    ''' <param name="count">ルートを含めた項目の数。</param>
    ''' <param name="folderRatio">項目のうちフォルダの割合（0.125 なら C:\ に近い構成）。</param>
    ''' <param name="shortNames">名前を短めにする（フォルダの多い構成。番号を 36 進で書く）。</param>
    ''' <param name="maxDepth">
    ''' フォルダの深さの上限（ルートの直下が 1）。フォルダのパスの平均の長さを、実際のドライブに合わせるため。端数があれば、項目ごとに
    ''' その割合で上限を 1 つ深くする（5.4 なら 40% の項目で 6、残りで 5）。
    ''' </param>
    Public Sub New(count As Integer, folderRatio As Double, shortNames As Boolean, maxDepth As Double, Optional seed As Integer = 42)
        _count = count
        _shortNames = shortNames
        _random = New Random(seed)
        _isFolder = New Boolean(count - 1) {}
        _removed = New Boolean(count - 1) {}
        Dim parents As Integer() = New Integer(count - 1) {}
        Dim depths As Byte() = New Byte(count - 1) {}
        Dim folders As New List(Of Integer) From {0}
        _isFolder(0) = True
        parents(0) = -1
        Dim wholeDepth As Integer = CInt(Math.Floor(maxDepth))
        Dim fraction As Double = maxDepth - wholeDepth
        For i As Integer = 1 To count - 1
            Dim parent As Integer = folders(_random.Next(folders.Count))
            ' 深さの上限を超えるなら、上限の 1 つ手前の先祖の下に置く
            Dim limit As Integer = wholeDepth + If(_random.NextDouble() < fraction, 1, 0)
            While depths(parent) >= limit
                parent = parents(parent)
            End While
            parents(i) = parent
            depths(i) = CByte(depths(parent) + 1)
            If _random.NextDouble() < folderRatio Then
                _isFolder(i) = True
                folders.Add(i)
            End If
        Next
        FolderCount = folders.Count
        ' 子の並び（親ごとにまとめる。番号の小さい順）
        _childStart = New Integer(count) {}
        For i As Integer = 1 To count - 1
            _childStart(parents(i) + 1) += 1
        Next
        For i As Integer = 1 To count
            _childStart(i) += _childStart(i - 1)
        Next
        _children = New Integer(Math.Max(0, count - 2)) {}
        Dim fill As Integer() = CType(_childStart.Clone(), Integer())
        For i As Integer = 1 To count - 1
            _children(fill(parents(i))) = i
            fill(parents(i)) += 1
        Next
        _nextId = count
    End Sub

    ''' <summary>ルートを含めたフォルダの数（作ったとき）。</summary>
    Public ReadOnly Property FolderCount As Integer

    ''' <summary>ルートを除いた項目の名前の平均の文字数（作ったときの項目。実際のドライブ〔T2〕と比べるため）。</summary>
    Public Function AverageNameLength() As Double
        Dim total As Long = 0
        For id As Integer = 1 To _count - 1
            total += GetName(id).Length
        Next
        Return If(_count <= 1, 0, total / (_count - 1))
    End Function

    ''' <summary>項目の名前（番号から作る）。</summary>
    Public Function GetName(id As Integer) As String
        Dim isFolder As Boolean = id < _count AndAlso _isFolder(id)
        Dim hash As UInteger = Mix(CUInt(id))
        Dim name As String
        If _shortNames Then
            name = ShortWords(CInt(hash Mod CUInt(ShortWords.Length))) & "_" & ShortWords(CInt((hash >> 8) Mod CUInt(ShortWords.Length))) & "_" & ToBase36(id)
        Else
            name = LongWords(CInt(hash Mod CUInt(LongWords.Length))) & "_" & LongWords(CInt((hash >> 8) Mod CUInt(LongWords.Length))) & "_" &
                   id.ToString(Globalization.CultureInfo.InvariantCulture)
        End If
        If Not isFolder Then name &= Extensions(CInt((hash >> 16) Mod CUInt(Extensions.Length)))
        Return name
    End Function

    Public Function Enumerate(path As String, cancellationToken As CancellationToken) As IEnumerable(Of FileEntry) Implements IDirectoryEnumerator.Enumerate
        Dim id As Integer = FolderIdOf(path)
        If id < 0 OrElse id >= _count OrElse Not _isFolder(id) Then Throw New DirectoryNotFoundException("合成の木にないフォルダ: " & path)
        Return EnumerateCore(id)
    End Function

    Private Iterator Function EnumerateCore(id As Integer) As IEnumerable(Of FileEntry)
        For k As Integer = _childStart(id) To _childStart(id + 1) - 1
            Dim child As Integer = _children(k)
            If _removed(child) Then Continue For
            Yield New FileEntry(GetName(child), If(_isFolder(child), FileAttributes.Directory, FileAttributes.Archive), If(_isFolder(child), 0L, 1L), Modified)
        Next
        Dim added As List(Of Integer) = Nothing
        If _added.TryGetValue(id, added) Then
            For Each child As Integer In added
                Yield New FileEntry(GetName(child), FileAttributes.Archive, 1L, Modified)
            Next
        End If
    End Function

    ''' <summary>フォルダのパスから番号（ルートは 0。名前の最後の <c>_</c> の後ろ）。分からなければ -1。</summary>
    Private Function FolderIdOf(path As String) As Integer
        If String.Equals(path, RootFolder, StringComparison.OrdinalIgnoreCase) Then Return 0
        Dim name As String = path.Substring(path.LastIndexOf("\"c) + 1)
        Dim digits As String = name.Substring(name.LastIndexOf("_"c) + 1)
        If _shortNames Then Return FromBase36(digits)
        Dim id As Integer
        Return If(Integer.TryParse(digits, Globalization.NumberStyles.None, Globalization.CultureInfo.InvariantCulture, id), id, -1)
    End Function

    ''' <summary>まだ消していないファイルを count 件、ランダムに消す（大きな変化の再スキャン）。</summary>
    ''' <exception cref="ArgumentOutOfRangeException">残っているファイルが count 件より少ない。</exception>
    Public Sub RemoveFiles(count As Integer)
        Dim remaining As Integer = 0
        For id As Integer = 1 To _count - 1
            If Not _isFolder(id) AndAlso Not _removed(id) Then remaining += 1
        Next
        If count > remaining Then Throw New ArgumentOutOfRangeException(NameOf(count), "残っているファイルより多くは消せません。")
        Dim removed As Integer = 0
        While removed < count
            Dim id As Integer = _random.Next(1, _count)
            If _isFolder(id) OrElse _removed(id) Then Continue While
            _removed(id) = True
            removed += 1
        End While
    End Sub

    ''' <summary>ファイルを count 件、ランダムなフォルダに足す（大きな変化の再スキャン）。</summary>
    Public Sub AddFiles(count As Integer)
        For i As Integer = 1 To count
            Dim parent As Integer
            Do
                parent = _random.Next(0, _count)
            Loop Until _isFolder(parent)
            Dim list As List(Of Integer) = Nothing
            If Not _added.TryGetValue(parent, list) Then
                list = New List(Of Integer)()
                _added(parent) = list
            End If
            list.Add(_nextId)
            _nextId += 1
        Next
    End Sub

    Private Shared Function Mix(value As UInteger) As UInteger
        Dim x As ULong = value
        x = (x Xor (x >> 16)) * &H45D9F3BUL And &HFFFFFFFFUL
        x = (x Xor (x >> 16)) * &H45D9F3BUL And &HFFFFFFFFUL
        Return CUInt((x Xor (x >> 16)) And &HFFFFFFFFUL)
    End Function

    Private Const Base36Digits As String = "0123456789abcdefghijklmnopqrstuvwxyz"

    Private Shared Function ToBase36(value As Integer) As String
        If value = 0 Then Return "0"
        Dim chars As New Text.StringBuilder()
        While value > 0
            chars.Insert(0, Base36Digits(value Mod 36))
            value \= 36
        End While
        Return chars.ToString()
    End Function

    Private Shared Function FromBase36(text As String) As Integer
        Dim value As Integer = 0
        If text.Length = 0 Then Return -1
        For Each c As Char In text
            Dim digit As Integer = Base36Digits.IndexOf(Char.ToLowerInvariant(c))
            If digit < 0 Then Return -1
            value = value * 36 + digit
        Next
        Return value
    End Function

End Class
