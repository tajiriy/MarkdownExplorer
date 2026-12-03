Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem

''' <summary>
''' テスト用の偽の列挙（メモリの中のフォルダの木）。Core の処理（一覧、スキャン、差分適用など）を、実際のファイルシステムに触れずに確かめるために使う。
''' フォルダごとに、列挙の途中で例外を起こす（アクセス拒否・切断の再現）こともできる。
''' </summary>
Public NotInheritable Class FakeDirectoryEnumerator
    Implements IDirectoryEnumerator, IFileEntryReader, IFileAttributesReader

    ''' <summary>項目の属性（<see cref="IFileAttributesReader"/>。接続確認のテスト用）。フォルダ（ドライブの直下を含む）なら Directory。</summary>
    Public Function GetAttributes(path As String) As FileAttributes Implements IFileAttributesReader.GetAttributes
        If OnGetAttributes IsNot Nothing Then OnGetAttributes.Invoke(path)
        Dim failure As Exception = Nothing
        If _entryFailures.TryGetValue(path, failure) Then Throw failure
        If _folders.ContainsKey(path) Then Return FileAttributes.Directory
        Return GetEntry(path).Attributes
    End Function

    Private ReadOnly _folders As New Dictionary(Of String, List(Of FileEntry))(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _failures As New Dictionary(Of String, Tuple(Of Integer, Exception))(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _entryFailures As New Dictionary(Of String, Exception)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>
    ''' 項目 1 つの情報（<see cref="IFileEntryReader"/>。変更監視の反映のテスト用）。親のフォルダがなければ DirectoryNotFoundException、
    ''' 項目がなければ FileNotFoundException。<see cref="FailEntry"/> で指定した例外も投げられる。
    ''' </summary>
    Public Function GetEntry(path As String) As FileEntry Implements IFileEntryReader.GetEntry
        Dim onGetEntryHook As Action(Of String) = OnGetEntry
        If onGetEntryHook IsNot Nothing Then onGetEntryHook(path)
        Dim failure As Exception = Nothing
        If _entryFailures.TryGetValue(path, failure) Then Throw failure
        Dim parent As String = IO.Path.GetDirectoryName(path)
        Dim entries As List(Of FileEntry) = Nothing
        If parent Is Nothing OrElse Not _folders.TryGetValue(parent, entries) Then Throw New DirectoryNotFoundException("フォルダがない: " & path)
        Dim name As String = IO.Path.GetFileName(path)
        Dim found As FileEntry = entries.FirstOrDefault(Function(entry) String.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase))
        If found Is Nothing Then Throw New FileNotFoundException("項目がない: " & path)
        Return found
    End Function

    ''' <summary><see cref="GetEntry"/>・<see cref="GetAttributes"/> で path を読むと failure を投げる（アクセス拒否・切断の再現）。Nothing なら解除する。</summary>
    Public Function FailEntry(path As String, failure As Exception) As FakeDirectoryEnumerator
        If failure Is Nothing Then
            _entryFailures.Remove(path)
        Else
            _entryFailures(path) = failure
        End If
        Return Me
    End Function

    ''' <summary>項目の名前を変える・移す（フォルダなら配下ごと）。属性・サイズ・更新日時は変えない。</summary>
    Public Function Rename(oldPath As String, newPath As String) As FakeDirectoryEnumerator
        Dim oldParent As String = IO.Path.GetDirectoryName(oldPath)
        Dim oldName As String = IO.Path.GetFileName(oldPath)
        Dim entry As FileEntry = _folders(oldParent).First(Function(item) String.Equals(item.Name, oldName, StringComparison.OrdinalIgnoreCase))
        _folders(oldParent).Remove(entry)
        Dim newParent As String = IO.Path.GetDirectoryName(newPath)
        AddFolder(newParent)
        _folders(newParent).Add(New FileEntry(IO.Path.GetFileName(newPath), entry.Attributes, entry.Size, entry.LastWriteTimeUtc))
        For Each key As String In _folders.Keys.Where(Function(folder) String.Equals(folder, oldPath, StringComparison.OrdinalIgnoreCase) OrElse folder.StartsWith(oldPath & "\", StringComparison.OrdinalIgnoreCase)).ToList()
            Dim children As List(Of FileEntry) = _folders(key)
            _folders.Remove(key)
            _folders(newPath & key.Substring(oldPath.Length)) = children
        Next
        Return Me
    End Function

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

    ''' <summary>path を列挙すると、afterCount 件を返した後に failure を投げる（0 なら最初に投げる）。failure が Nothing なら解除する。</summary>
    Public Function FailAt(path As String, afterCount As Integer, failure As Exception) As FakeDirectoryEnumerator
        If failure Is Nothing Then
            _failures.Remove(path)
        Else
            _failures(path) = Tuple.Create(afterCount, failure)
        End If
        Return Me
    End Function

    ''' <summary>フォルダを列挙し始めるときに呼ぶ（列挙の合間にほかの処理を差し込むテスト用）。</summary>
    Public Property OnEnumerate As Action(Of String)

    ''' <summary>属性を読むとき（<see cref="GetAttributes"/>）に呼ぶ（接続確認が止まった状態を再現するテスト用）。</summary>
    Public Property OnGetAttributes As Action(Of String)

    ''' <summary><see cref="GetEntry"/> で読むときに呼ぶ（止まった場所の再現など）。</summary>
    Public Property OnGetEntry As Action(Of String)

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
