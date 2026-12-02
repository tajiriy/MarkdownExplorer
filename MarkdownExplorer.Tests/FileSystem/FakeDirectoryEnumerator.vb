Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem

''' <summary>
''' テスト用の偽の列挙（メモリの中のフォルダの木）。Core の処理（一覧、スキャン、差分適用など）を、実際のファイルシステムに触れずに確かめるために使う。
''' フォルダごとに、列挙の途中で例外を起こす（アクセス拒否・切断の再現）こともできる。
''' </summary>
Public NotInheritable Class FakeDirectoryEnumerator
    Implements IDirectoryEnumerator

    Private ReadOnly _folders As New Dictionary(Of String, List(Of FileEntry))(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _failures As New Dictionary(Of String, Tuple(Of Integer, Exception))(StringComparer.OrdinalIgnoreCase)

    ''' <summary>
    ''' フォルダを足す（親のフォルダには、このフォルダの項目も足す）。attributes は親に見せる属性（隠し・再解析ポイントなど。Directory は自動で付ける）。
    ''' すでにあるフォルダなら何もしない。
    ''' </summary>
    Public Function AddFolder(path As String, Optional attributes As FileAttributes = FileAttributes.Directory) As FakeDirectoryEnumerator
        If Not _folders.ContainsKey(path) Then
            _folders(path) = New List(Of FileEntry)()
            Dim parent As String = IO.Path.GetDirectoryName(path)
            If parent IsNot Nothing Then
                AddFolder(parent)
                _folders(parent).Add(New FileEntry(IO.Path.GetFileName(path), attributes Or FileAttributes.Directory, 0, New DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)))
            End If
        End If
        Return Me
    End Function

    ''' <summary>ファイルを足す（フォルダがなければ作る）。</summary>
    Public Function AddFile(path As String, size As Long, Optional attributes As FileAttributes = FileAttributes.Archive) As FakeDirectoryEnumerator
        Dim parent As String = IO.Path.GetDirectoryName(path)
        AddFolder(parent)
        _folders(parent).Add(New FileEntry(IO.Path.GetFileName(path), attributes, size, New DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc)))
        Return Me
    End Function

    ''' <summary>項目を消す（フォルダなら配下も）。名前は大文字小文字を区別しない。</summary>
    Public Function Remove(path As String) As FakeDirectoryEnumerator
        Dim parent As String = IO.Path.GetDirectoryName(path)
        Dim name As String = IO.Path.GetFileName(path)
        _folders(parent).RemoveAll(Function(entry) String.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase))
        For Each key As String In _folders.Keys.Where(Function(folder) String.Equals(folder, path, StringComparison.OrdinalIgnoreCase) OrElse folder.StartsWith(path & "\", StringComparison.OrdinalIgnoreCase)).ToList()
            _folders.Remove(key)
        Next
        Return Me
    End Function

    ''' <summary>ファイルを置き換える（なければ足す）。サイズ・属性・更新日時を変えたことにする。</summary>
    Public Function SetFile(path As String, size As Long, Optional attributes As FileAttributes = FileAttributes.Archive, Optional lastWriteTimeUtc As DateTime? = Nothing) As FakeDirectoryEnumerator
        Dim parent As String = IO.Path.GetDirectoryName(path)
        If _folders.ContainsKey(parent) Then Remove(path)
        AddFolder(parent)
        _folders(parent).Add(New FileEntry(IO.Path.GetFileName(path), attributes, size, If(lastWriteTimeUtc, New DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc))))
        Return Me
    End Function

    ''' <summary>path を列挙すると、afterCount 件を返した後に failure を投げる（0 なら最初に投げる）。</summary>
    Public Function FailAt(path As String, afterCount As Integer, failure As Exception) As FakeDirectoryEnumerator
        _failures(path) = Tuple.Create(afterCount, failure)
        Return Me
    End Function

    ''' <summary>フォルダを列挙し始めるときに呼ぶ（列挙の合間にほかの処理を差し込むテスト用）。</summary>
    Public Property OnEnumerate As Action(Of String)

    Public Iterator Function Enumerate(path As String, cancellationToken As CancellationToken) As IEnumerable(Of FileEntry) Implements IDirectoryEnumerator.Enumerate
        If OnEnumerate IsNot Nothing Then OnEnumerate.Invoke(path)
        Dim entries As List(Of FileEntry) = Nothing
        If Not _folders.TryGetValue(path, entries) Then Throw New DirectoryNotFoundException("フォルダがない: " & path)
        Dim failure As Tuple(Of Integer, Exception) = Nothing
        _failures.TryGetValue(path, failure)
        Dim index As Integer = 0
        For Each entry As FileEntry In entries.ToArray()
            cancellationToken.ThrowIfCancellationRequested()
            If failure IsNot Nothing AndAlso index = failure.Item1 Then Throw failure.Item2
            Yield entry
            index += 1
        Next
        If failure IsNot Nothing AndAlso index = failure.Item1 Then Throw failure.Item2
    End Function

End Class
