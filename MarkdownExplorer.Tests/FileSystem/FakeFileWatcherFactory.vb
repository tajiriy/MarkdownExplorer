Imports System.IO
Imports MarkdownExplorer.Core.FileSystem

''' <summary>
''' テスト用の偽の変更監視（M1-51）。<see cref="Watch"/> で作った監視に、テストから変更を起こす（Raise〜）。監視できないフォルダ
''' （<see cref="FailFor"/>）を指定できる。作った監視は <see cref="Watchers"/> に残る（破棄したかを確かめられる）。
''' </summary>
Friend NotInheritable Class FakeFileWatcherFactory
    Implements IFileWatcherFactory

    ''' <summary>監視を始めようとしたら、この例外を投げるパス（大文字小文字は区別しない）。</summary>
    Public ReadOnly FailFor As New Dictionary(Of String, Exception)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>作った監視（作った順）。</summary>
    Public ReadOnly Watchers As New List(Of FakeFileWatcher)()

    ''' <summary>True なら、作った監視を返す前に止める（作ってから登録するまでに切断した場合の再現）。</summary>
    Public Property StopOnCreate As Boolean

    ''' <summary>監視を作るときに呼ぶ（監視を始めている間に起きることを、テストで差し込む）。</summary>
    Public Property OnWatch As Action(Of String)

    Public Function Watch(path As String, queue As FileChangeQueue) As IFileWatcher Implements IFileWatcherFactory.Watch
        Dim onWatchHook As Action(Of String) = OnWatch
        If onWatchHook IsNot Nothing Then onWatchHook(path)
        Dim failure As Exception = Nothing
        If FailFor.TryGetValue(path, failure) Then Throw failure
        Dim watcher As New FakeFileWatcher(path, queue)
        SyncLock Watchers
            Watchers.Add(watcher)
        End SyncLock
        If StopOnCreate Then watcher.RaiseFailure(New IOException("作った直後に切断"))
        Return watcher
    End Function

    ''' <summary>path を監視している、破棄していない監視（なければ Nothing）。</summary>
    Public Function Find(path As String) As FakeFileWatcher
        SyncLock Watchers
            Return Watchers.LastOrDefault(Function(watcher) Not watcher.IsDisposed AndAlso String.Equals(watcher.Path, path, StringComparison.OrdinalIgnoreCase))
        End SyncLock
    End Function

End Class

''' <summary>テスト用の偽の監視。本物と同じく、止まった・破棄した後の変更はキューに入れない。</summary>
Friend NotInheritable Class FakeFileWatcher
    Implements IFileWatcher

    Private ReadOnly _queue As FileChangeQueue
    Private _stopped As Boolean

    Public Sub New(path As String, queue As FileChangeQueue)
        Me.Path = path
        _queue = queue
    End Sub

    Public ReadOnly Property Path As String Implements IFileWatcher.Path

    Public ReadOnly Property IsActive As Boolean Implements IFileWatcher.IsActive
        Get
            Return Not IsDisposed AndAlso Not _stopped
        End Get
    End Property

    Public Property IsDisposed As Boolean

    Public Sub RaiseCreated(fullPath As String)
        Post(New FileChange(Me, FileChangeKind.Created, fullPath))
    End Sub

    Public Sub RaiseDeleted(fullPath As String)
        Post(New FileChange(Me, FileChangeKind.Deleted, fullPath))
    End Sub

    Public Sub RaiseChanged(fullPath As String)
        Post(New FileChange(Me, FileChangeKind.Changed, fullPath))
    End Sub

    Public Sub RaiseRenamed(oldFullPath As String, fullPath As String)
        Post(New FileChange(Me, FileChangeKind.Renamed, fullPath, oldFullPath))
    End Sub

    ''' <summary>バッファあふれ（監視は続く）。</summary>
    Public Sub RaiseOverflow()
        Post(New FileChange(Me, FileChangeKind.Error, Path, failure:=New InternalBufferOverflowException()))
    End Sub

    ''' <summary>切断などのエラー（監視は止まる）。</summary>
    Public Sub RaiseFailure(failure As Exception)
        _stopped = True
        Post(New FileChange(Me, FileChangeKind.Error, Path, failure:=failure))
    End Sub

    Private Sub Post(change As FileChange)
        If IsDisposed OrElse (_stopped AndAlso change.Kind <> FileChangeKind.Error) Then Return
        _queue.Post(change)
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        IsDisposed = True
    End Sub

End Class
