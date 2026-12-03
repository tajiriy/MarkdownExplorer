Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem

Namespace Platform

    ''' <summary>
    ''' <c>FileSystemWatcher</c> で、フォルダを配下ごと監視する（変更監視。04 §4.4、M1-51）。設定は 04 §4.4 のとおり（配下を含む、64KB のバッファ、
    ''' 名前・フォルダ名・サイズ・更新日時・属性の変更）。イベント処理では <see cref="FileChangeQueue"/> に入れるだけにする（技術検証 T7）。
    ''' パスは <c>\\?\</c> を付けずに渡す（通知のパスにそのまま付いて返るため）。監視するフォルダの中の 260 文字を超えるパスの通知も届く
    ''' （約 400 文字で確かめた。監視するフォルダ自体が 260 文字を超える場合は、確かめていない）。
    ''' </summary>
    Friend NotInheritable Class FileWatcherFactory
        Implements IFileWatcherFactory

        Private Const BufferSize As Integer = 64 * 1024

        Public Function Watch(path As String, queue As FileChangeQueue) As IFileWatcher Implements IFileWatcherFactory.Watch
            If path Is Nothing Then Throw New ArgumentNullException(NameOf(path))
            If path.Length = 0 Then Throw New ArgumentException("監視するフォルダのパスが空です。", NameOf(path))
            If queue Is Nothing Then Throw New ArgumentNullException(NameOf(queue))
            Return New Watcher(path, queue)
        End Function

        Private NotInheritable Class Watcher
            Implements IFileWatcher

            Private ReadOnly _watcher As FileSystemWatcher
            Private ReadOnly _queue As FileChangeQueue
            ' 切断などのエラーで止まった（FileSystemWatcher は、エラーを知らせた後で監視をやめる）
            Private _stopped As Integer
            Private _disposed As Integer

            Public Sub New(path As String, queue As FileChangeQueue)
                Me.Path = path
                _queue = queue
                Try
                    _watcher = New FileSystemWatcher(path)
                Catch ex As ArgumentException
                    ' フォルダがない（.NET Framework の FileSystemWatcher は、作るときに Directory.Exists で確かめ、ArgumentException を投げる。
                    ' パスに使えない文字があるときも同じ例外なので、ここに含める。原因は InnerException に残る）
                    Throw New DirectoryNotFoundException("監視するフォルダがありません: " & path, ex)
                End Try
                Try
                    _watcher.IncludeSubdirectories = True
                    _watcher.InternalBufferSize = BufferSize
                    _watcher.NotifyFilter = NotifyFilters.FileName Or NotifyFilters.DirectoryName Or NotifyFilters.Size Or NotifyFilters.LastWrite Or NotifyFilters.Attributes
                    AddHandler _watcher.Created, Sub(sender, e) Post(FileChangeKind.Created, e.FullPath, Nothing, Nothing)
                    AddHandler _watcher.Deleted, Sub(sender, e) Post(FileChangeKind.Deleted, e.FullPath, Nothing, Nothing)
                    AddHandler _watcher.Changed, Sub(sender, e) Post(FileChangeKind.Changed, e.FullPath, Nothing, Nothing)
                    AddHandler _watcher.Renamed, Sub(sender, e) Post(FileChangeKind.Renamed, e.FullPath, e.OldFullPath, Nothing)
                    AddHandler _watcher.Error, AddressOf OnError
                    _watcher.EnableRaisingEvents = True
                Catch
                    _watcher.Dispose()
                    Throw
                End Try
            End Sub

            Public ReadOnly Property Path As String Implements IFileWatcher.Path

            Public ReadOnly Property IsActive As Boolean Implements IFileWatcher.IsActive
                Get
                    Return Volatile.Read(_disposed) = 0 AndAlso Volatile.Read(_stopped) = 0 AndAlso _watcher.EnableRaisingEvents
                End Get
            End Property

            Private Sub OnError(sender As Object, e As ErrorEventArgs)
                Dim failure As Exception = e.GetException()
                ' バッファあふれでは監視は続く（T7）。それ以外（切断など）では、FileSystemWatcher はこの後で監視をやめるので、知らせる前に止まった印を付ける
                If Not TypeOf failure Is InternalBufferOverflowException Then Volatile.Write(_stopped, 1)
                Post(FileChangeKind.Error, Path, Nothing, failure)
            End Sub

            Private Sub Post(kind As FileChangeKind, fullPath As String, oldFullPath As String, failure As Exception)
                If Volatile.Read(_disposed) <> 0 Then Return
                _queue.Post(New FileChange(Me, kind, fullPath, oldFullPath, failure))
            End Sub

            Public Sub Dispose() Implements IDisposable.Dispose
                If Interlocked.Exchange(_disposed, 1) <> 0 Then Return
                _watcher.EnableRaisingEvents = False
                _watcher.Dispose()
            End Sub

        End Class

    End Class

End Namespace
