Imports System.IO

Namespace FileSystem

    ''' <summary>
    ''' フォルダの変更を見張る <c>FileSystemWatcher</c> を作る共通の部品（自動リロードの <c>DocumentReloadWatcher</c> と独自スタイルの <c>UserStyleService</c> が
    ''' 使う。RF-14。M4-359c）。<see cref="FolderWatchScope"/> で張る範囲を決め、直下の名前・大きさ・更新日時の変化を見る（属性は見ない）。知らせは
    ''' スレッドプールで起き、そのまま呼び出し側のコールバックに渡す（絞り込みと UI スレッドへの受け渡しは、呼び出し側が行う）。張る・外す時機と破棄は呼び出し側が持つ。
    ''' </summary>
    Public NotInheritable Class FolderChangeWatcher

        Private Sub New()
        End Sub

        ''' <summary>監視の内部バッファの大きさ（64KB）。</summary>
        Friend Const BufferSize As Integer = 64 * 1024

        ''' <summary>
        ''' folder を見張る監視を作って有効にする（フォルダを開く。UI スレッドから呼ばない）。長いパスのフォルダは、いちばん近い短い祖先に配下ごと張る
        ''' （04 §4.4）。張れる祖先がなければ <see cref="PathTooLongException"/>（noScopeMessage を文にする）。requireExistingFolder のとき、張る先がなければ
        ''' <see cref="DirectoryNotFoundException"/>（missingMessage を文にする）。onChanged は作成・削除・変更・名前の変更の知らせ（引数は知らせた監視・張った範囲・知らせ。
        ''' 名前の変更は <see cref="RenamedEventArgs"/>）、onError は監視が続けられなくなったとき。どちらもスレッドプールで呼ぶ。有効にできなければ、作った監視を
        ''' 捨てて例外を投げ直す。
        ''' </summary>
        Public Shared Function Create(folder As String, requireExistingFolder As Boolean, noScopeMessage As String, missingMessage As String,
                                       onChanged As Action(Of FileSystemWatcher, FolderWatchScope, FileSystemEventArgs),
                                       onError As Action(Of FileSystemWatcher, ErrorEventArgs)) As FileSystemWatcher
            If onChanged Is Nothing Then Throw New ArgumentNullException(NameOf(onChanged))
            If onError Is Nothing Then Throw New ArgumentNullException(NameOf(onError))
            Dim scope As FolderWatchScope = FolderWatchScope.Create(folder)
            If scope Is Nothing Then Throw New PathTooLongException(noScopeMessage)
            If requireExistingFolder AndAlso Not Directory.Exists(scope.WatchPath) Then Throw New DirectoryNotFoundException(missingMessage)
            Dim watcher As New FileSystemWatcher(scope.WatchPath) With {
                .IncludeSubdirectories = scope.IncludeSubdirectories,
                .NotifyFilter = NotifyFilters.FileName Or NotifyFilters.LastWrite Or NotifyFilters.Size,
                .InternalBufferSize = BufferSize}
            Try
                Dim changed As FileSystemEventHandler = Sub(sender, e) onChanged(DirectCast(sender, FileSystemWatcher), scope, e)
                AddHandler watcher.Created, changed
                AddHandler watcher.Deleted, changed
                AddHandler watcher.Changed, changed
                AddHandler watcher.Renamed, Sub(sender, e) onChanged(DirectCast(sender, FileSystemWatcher), scope, e)
                AddHandler watcher.Error, Sub(sender, e) onError(DirectCast(sender, FileSystemWatcher), e)
                watcher.EnableRaisingEvents = True
                Return watcher
            Catch
                watcher.Dispose()
                Throw
            End Try
        End Function

    End Class

End Namespace
