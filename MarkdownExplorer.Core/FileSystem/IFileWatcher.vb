Imports System.IO

Namespace FileSystem

    ''' <summary>
    ''' フォルダを配下ごと監視する（変更監視。04 §4.4、M1-51）。実装は本体の Platform にあり（<c>FileSystemWatcher</c>）、テストでは偽の実装を使う。
    ''' </summary>
    Public Interface IFileWatcherFactory

        ''' <summary>
        ''' path（通常のパス）を配下ごと監視し始める。変更は queue に入れる（イベント処理では入れるだけで、すぐ戻る）。
        ''' フォルダを開くので、切断したネットワークでは止まることがある。UI スレッドでは呼ばない。
        ''' </summary>
        ''' <exception cref="DirectoryNotFoundException">フォルダがない。</exception>
        ''' <exception cref="IOException">
        ''' フォルダを開けない（切断・アクセス拒否・開く直前に消えたなど。.NET Framework の <c>FileSystemWatcher</c> は理由を区別せず
        ''' <see cref="FileNotFoundException"/> を投げる）。
        ''' </exception>
        Function Watch(path As String, queue As FileChangeQueue) As IFileWatcher

    End Interface

    ''' <summary>
    ''' 1 つのフォルダの監視。破棄すると監視をやめ、その後に届いた変更はキューに入れない（破棄と同時に届いたものが入ることはあるので、取り出す側は
    ''' 破棄した監視の変更を捨てる）。
    ''' </summary>
    Public Interface IFileWatcher
        Inherits IDisposable

        ''' <summary>監視しているフォルダ（<see cref="IFileWatcherFactory.Watch"/> に渡したパス）。</summary>
        ReadOnly Property Path As String

        ''' <summary>
        ''' 監視が続いている。バッファあふれのエラーでは続くが、切断などのエラーでは止まる（<see cref="FileChangeKind.Error"/> をキューに入れる前に
        ''' False になる。作り直すか、未接続として扱う。02 §2.7、M1-54）。破棄した後も False。
        ''' </summary>
        ReadOnly Property IsActive As Boolean

    End Interface

End Namespace
