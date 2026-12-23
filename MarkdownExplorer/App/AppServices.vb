Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.FullText
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Core.Startup
Imports MarkdownExplorer.Core.Storage
Imports MarkdownExplorer.Platform

''' <summary>
''' アプリ全体で 1 つずつ使うもの（保存先、ログ、設定、名前索引、クイックアクセスのデータベース）。起動時に <see cref="Initialize"/>・
''' <see cref="LoadSettings"/>・<see cref="StartIndex"/>・<see cref="StartQuickAccess"/>、終了時に <see cref="Shutdown"/> を呼ぶ。
''' </summary>
Friend NotInheritable Class AppServices

    Private Shared _paths As AppDataPaths
    Private Shared _log As FileLog
    Private Shared _settingsStore As SettingsStore
    Private Shared _settings As New AppSettings()
    Private Shared _canSaveSettings As Boolean

    ''' <summary>その起動で設定をどう保存してよいか（04 §11、M3-00c）。起動時の読み込みの結果で決める。</summary>
    Private Shared _saveMode As SettingsSaveMode = SettingsSaveMode.Always
    Private Shared _index As IndexService

    ''' <summary>名前索引の始め方（04 §10、M2-57）。UI スレッドだけが読み書きする。</summary>
    Private Enum IndexStage
        ''' <summary>作っただけ（Markdown から起動したので、読み込みを遅らせている）。</summary>
        Waiting
        ''' <summary>スナップショットを読み込むだけにした（クイックオープンを使った）。</summary>
        LoadOnly
        ''' <summary>起動の流れをすべて始めた。</summary>
        Started
    End Enum

    Private Shared _indexStage As IndexStage = IndexStage.Started

    ''' <summary>名前索引の読み込みを始めた時刻（遅らせたときに、読み込みの時間を記録する。Stopwatch の値）。</summary>
    Private Shared _indexStartedAt As Long

    ''' <summary>最初の起動の引数（02 §9。M2-56）。起動時に解釈して、ホストが最初のウィンドウを開くときに使う。</summary>
    Friend Shared Property StartupLaunch As LaunchRequest

    ''' <summary>Markdown から起動したので、最初の本文の表示までの時間を記録する（01 §7.1。M2-57）。UI スレッドだけが読み書きする。</summary>
    Private Shared _measureFirstDocument As Boolean

    ''' <summary>
    ''' 索引の更新を止めるわけ（ルートの設定が不確かなとき。04 §4.6、M1-99a）。設定ファイルを読めなかった・壊れていて既定値で起動した、設定ファイルが
    ''' なくルートが 0 件（初回セットアップの前）のとき。それ以外は Nothing。
    ''' </summary>
    Private Shared _indexHoldReason As String

    ''' <summary>初回セットアップをまだ出していない（02 §2.2。設定を読めて、終えた印がなく、ルートが 0 件の起動。M1-103）。</summary>
    Private Shared _setupPending As Boolean

    ''' <summary>設定が壊れていた・読めなかったので、既定値で起動した（ルートの設定が不確か。04 §4.6）。</summary>
    Private Shared _settingsUncertain As Boolean

    ''' <summary>場所の状態の確かめ（02 §2.7、M2-00a）。アプリで 1 つを共有する（確かめている途中の場所を、画面をまたいで重ねて確かめない）。</summary>
    Private Shared ReadOnly LocationsHolder As New Lazy(Of LocationProbe)(
        Function()
            Dim reader As New FileAttributesReader()
            Return New LocationProbe(reader, reader, Function(path) _index IsNot Nothing AndAlso _index.IsInUnavailableRoot(path), Log)
        End Function)

    ''' <summary>場所の状態の確かめ（サイドバー・候補表示・開く前の確かめ。どのスレッドから使ってもよい）。</summary>
    Friend Shared ReadOnly Property Locations As LocationProbe
        Get
            Return LocationsHolder.Value
        End Get
    End Property

    ''' <summary>
    ''' フォルダに直近にバックグラウンドで届いたかの記録（右クリックメニューで、OS 標準のメニューを出してよいか。04 §14。M3-28）。アプリで 1 つを共有する
    ''' （ほかのウィンドウで読み込んだフォルダも使う）。
    ''' </summary>
    Friend Shared ReadOnly Property Reachability As New Core.FileSystem.ReachabilityCache()

    ''' <summary>
    ''' プレビュー・ビューワの読み込みの関所（04 §14、M2-07）。場所（共有・ドライブ）ごとに 1 本ずつ、時間を区切って読む。アプリで 1 つを共有する
    ''' （止まった共有を、ウィンドウをまたいで避ける）。どのスレッドから使ってもよい。
    ''' </summary>
    Friend Shared ReadOnly Property PreviewReads As ReadGate
        Get
            Return PreviewReadsHolder.Value
        End Get
    End Property

    Private Shared ReadOnly PreviewReadsHolder As New Lazy(Of ReadGate)(Function() New ReadGate(LocationProbe.OpenTimeout))

    ''' <summary>
    ''' zip の目録の覚え（02 §5.6。04 §15。M4-106）。zip のパス・大きさ・更新日時を鍵に、アプリで 1 つを共有する（ウィンドウをまたいで、同じ zip を
    ''' 読み直さない）。どのスレッドから使ってもよい。
    ''' </summary>
    Friend Shared ReadOnly Property ZipCatalogs As Core.Archives.ZipCatalogCache
        Get
            Return ZipCatalogsHolder.Value
        End Get
    End Property

    Private Shared ReadOnly ZipCatalogsHolder As New Lazy(Of Core.Archives.ZipCatalogCache)(
        Function() New Core.Archives.ZipCatalogCache(Function(path) Core.Archives.ZipCatalog.Read(path, ZipNameEncoding)))

    ''' <summary>
    ''' サイドバーのドライブ・共有の空きの問い合わせ（02 §4.1。04 §14。M4-260）。アプリで 1 つを共有し、場所ごとに 1 本まで、専用のスレッドで問い合わせる
    ''' （止まった NAS で、ウィンドウの数だけ待つスレッドを増やさない。結果と問い合わせた時刻も全ウィンドウで分け合う）。取れなければ Nothing を返し、
    ''' そのエラー番号を記録する。どのスレッドから使ってもよい。
    ''' </summary>
    Friend Shared ReadOnly Property DriveSpaces As SingleQueryCache(Of DriveSpace)
        Get
            Return DriveSpacesHolder.Value
        End Get
    End Property

    Private Shared ReadOnly DriveSpacesHolder As New Lazy(Of SingleQueryCache(Of DriveSpace))(
        Function() New SingleQueryCache(Of DriveSpace)(AddressOf QueryDriveSpace))

    ''' <summary>ドライブ・共有 root の空きを問い合わせる（<see cref="DriveSpaces"/> の問い合わせ。専用のスレッドで呼ばれる）。</summary>
    Private Shared Function QueryDriveSpace(root As String) As DriveSpace
        Dim errorCode As Integer
        Dim space As DriveSpace = DiskSpace.SpaceOf(root, errorCode)
        ' 想定内（メディアのないドライブ・切断・アクセス拒否）。1 段のまま出す
        If errorCode <> 0 Then Log.Write(LogLevel.Info, "ドライブの空きを取れない: " & root & "（エラー " & errorCode.ToString(Globalization.CultureInfo.InvariantCulture) & "）")
        Return space
    End Function

    ''' <summary>
    ''' UTF-8 の印のない zip の名前の読み方（OS の OEM コードページ。日本語の Windows では Shift_JIS。02 §5.6。07 §1 の 346）。そのコードページを
    ''' 使えなければ、zip の決まりの IBM437 にする。
    ''' </summary>
    Friend Shared ReadOnly Property ZipNameEncoding As Text.Encoding
        Get
            Return ZipNameEncodingHolder.Value
        End Get
    End Property

    Private Shared ReadOnly ZipNameEncodingHolder As New Lazy(Of Text.Encoding)(
        Function()
            Dim codePage As Integer = CInt(NativeMethods.GetOEMCP())
            Try
                Return Text.Encoding.GetEncoding(codePage)
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException
                Log.Write(LogLevel.Warning, "OEM のコードページを使えないので、zip の名前を IBM437 で読む: " & codePage.ToString(Globalization.CultureInfo.InvariantCulture), ex)
                Return Text.Encoding.GetEncoding(437)
            End Try
        End Function)

    ''' <summary>起動ごとの一時フォルダの名前の乱数（04 §11・§15。M4-107）。</summary>
    Private Shared ReadOnly RunId As String = Core.Storage.TempFolderCleaner.NewRunId()

    ''' <summary>
    ''' 起動ごとの一時フォルダ（<c>temp\run-&lt;乱数&gt;</c>。04 §11・§15。M4-107。zip の中の項目を取り出す置き場など。初めて要ったときに作る）。保存先を用意する
    ''' 前は Nothing。
    ''' </summary>
    Friend Shared ReadOnly Property RunTempFolder As String
        Get
            Return If(_paths Is Nothing, Nothing, _paths.RunTempFolder(RunId))
        End Get
    End Property

    ''' <summary>
    ''' 前の起動の一時フォルダ（自分のもの以外の <c>temp\run-*</c>）を、UI スレッドの外で消す（04 §15。M4-107。起動で 1 回。使われているファイルは残し、
    ''' 次の起動で消す。記録だけで、知らせない）。保存データは同じ時に 1 つのプロセスしか使わない（04 §10）ので、ほかのプロセスのものは消さない。
    ''' </summary>
    Friend Shared Sub StartTempCleanup()
        Dim paths As AppDataPaths = _paths
        If paths Is Nothing Then Return
        Dim current As String = paths.RunTempFolder(RunId)
        Task.Run(
            Sub()
                Try
                    Core.Storage.TempFolderCleaner.CleanUp(paths.TempFolder, current, Log, Threading.CancellationToken.None)
                Catch ex As Exception
                    ' 片付けられなくても、次の起動でやり直す（記録して続ける）
                    Log.Write(LogLevel.Error, "前の起動の一時フォルダを片付ける途中で想定外のエラー", ex)
                End Try
            End Sub)
    End Sub

    ''' <summary>
    ''' zip のパスごとの読み書きの待ち合わせ（04 §15。M4-108。取り出しは共有、中の書き直しは排他）。アプリで 1 つを共有する（ウィンドウをまたいで）。
    ''' </summary>
    Friend Shared ReadOnly Property ZipLocks As New Core.Archives.ZipLocks()

    ''' <summary>
    ''' zip の中のファイルを取り出す窓口（02 §5.6。04 §15。M4-108）。置き場は起動ごとの一時フォルダの <c>zip\</c>（初めて取り出すときに作る）で、取り出した
    ''' ファイルには zip の「インターネットから来た」印を写す。保存先を用意する前は Nothing。どのスレッドから使ってもよい（読み書きは UI スレッドの外で）。
    ''' </summary>
    Friend Shared ReadOnly Property ZipItems As Core.Archives.ZipItemFetcher
        Get
            If _paths Is Nothing Then Return Nothing
            Return ZipItemsHolder.Value
        End Get
    End Property

    Private Shared ReadOnly ZipItemsHolder As New Lazy(Of Core.Archives.ZipItemFetcher)(
        Function()
            Dim cache As New Core.Archives.ZipCache(IO.Path.Combine(RunTempFolder, "zip"), AddressOf ZoneIdentifier.CopyMark)
            Return New Core.Archives.ZipItemFetcher(ZipCatalogs, New FileAttributesReader(), cache)
        End Function)

    ''' <summary>
    ''' Excel のプレビューの倍率（02 §6.2・04 §8。M4-249）。写せなかったわけ（大きい・時間切れ）を、アプリで 1 つ覚える（ウィンドウをまたいで写しに行かない）。
    ''' どのスレッドから使ってもよい（写すのは UI スレッドの外で）。
    ''' </summary>
    Friend Shared ReadOnly Property SheetZoom As Core.Preview.SheetZoom
        Get
            Return SheetZoomHolder.Value
        End Get
    End Property

    Private Shared ReadOnly SheetZoomHolder As New Lazy(Of Core.Preview.SheetZoom)(Function() New Core.Preview.SheetZoom(Log, ZipNameEncoding))

    ''' <summary>
    ''' Excel のプレビューの倍率を書き換えたブックの写しの置き場（起動ごとの一時フォルダの <c>sheetzoom\</c>。04 §11。写すときに作る）。保存先を用意する前は Nothing。
    ''' </summary>
    Friend Shared ReadOnly Property SheetZoomFolder As String
        Get
            Dim runTemp As String = RunTempFolder
            Return If(runTemp Is Nothing, Nothing, IO.Path.Combine(runTemp, Core.Preview.SheetZoom.FolderName))
        End Get
    End Property

    ''' <summary>
    ''' 独自スタイル（02 §7.8・04 §7。M4-74）の一覧と、選んでいる独自スタイルの中身。アプリで 1 つを共有する（ウィンドウごとには読まない）。UI スレッドで使う。
    ''' </summary>
    Friend Shared ReadOnly Property UserStyles As New UserStyleService()

    Private Shared _converterWarmedUp As Integer

    ''' <summary>
    ''' Markdown の変換を空打ちする（M2-19a。起動後の最初の変換の JIT を、最初の表示の前に済ませる。技術検証 T1 の M0-08）。アプリで 1 回だけ、作業のスレッドで行う
    ''' （待たない）。失敗しても表示には響かないので、記録だけにする。
    ''' </summary>
    Friend Shared Sub WarmUpConverter()
        If Threading.Interlocked.Exchange(_converterWarmedUp, 1) <> 0 Then Return
        Task.Run(Sub()
                     Try
                         Dim started As Long = Stopwatch.GetTimestamp()
                         Core.Documents.MarkdownConverter.WarmUp()
                         Log.Write(LogLevel.Debug, "変換を空打ちした（" & Math.Round(RenderTiming.Since(started)).ToString(Globalization.CultureInfo.InvariantCulture) & " ms）")
                     Catch ex As Exception
                         ' 想定外（見本の変換は失敗しないはず）。記録して続ける（作業のスレッドの外へ出さない）
                         Log.Write(LogLevel.Error, "変換を空打ちできなかった", ex)
                     End Try
                 End Sub)
    End Sub

    ''' <summary>名前索引のサービス（<see cref="StartIndex"/> の前は Nothing。索引は、読み込みが済むまで <see cref="IndexService.Store"/> が Nothing）。</summary>
    Friend Shared ReadOnly Property Index As IndexService
        Get
            Return _index
        End Get
    End Property

    ''' <summary>
    ''' 名前索引のサービスを始める（04 §4、M1-57）。スナップショットの読み込み・接続の確認・スキャンは、サービスの作業のスレッドで行う
    ''' （UI スレッドを待たせない）。OS に依存する部分は Platform の実装を渡す。deferLoading なら、サービスを作るだけにし、読み込みは
    ''' <see cref="EnsureIndexLoaded"/>・<see cref="EnsureIndexStarted"/> まで遅らせる（Markdown からビューワだけを開くとき。04 §10、M2-57）。
    ''' </summary>
    Friend Shared Sub StartIndex(Optional deferLoading As Boolean = False)
        Try
            Dim volumes As New StorageVolumes(Log)
            Dim reader As New FileAttributesReader()
            Dim service As New IndexService(New IndexServiceOptions With {
                .Enumerator = New Win32DirectoryEnumerator(),
                .EntryReader = reader,
                .AttributesReader = reader,
                .WatcherFactory = New FileWatcherFactory(),
                .SnapshotPath = _paths.IndexSnapshotFile,
                .VolumeOf = AddressOf volumes.VolumeOf,
                .ParallelismOf = AddressOf volumes.ParallelismOf,
                .Log = Log})
            ' 起動 → 検索可能（01 §7.1 の 2 秒。M1-83）を、プロセスの開始から測って記録する（01 §7.1 の始点はプロセスの起動なので、
            ' このプロセスの中で測り始めた時刻ではなく、OS が記録したプロセスの開始時刻を使う。Loaded は作業のスレッドから 1 回だけ起きる）
            Dim processStart As DateTime
            Using current As Process = Process.GetCurrentProcess()
                processStart = current.StartTime.ToUniversalTime()
            End Using
            AddHandler service.Loaded,
                Sub(sender, e)
                    If deferLoading Then
                        ' 遅らせて読み込んだ（起動からの時間は、01 §7.1 の「起動 → 検索可能」ではない）
                        Log.Write(LogLevel.Info, String.Format(Globalization.CultureInfo.InvariantCulture, "名前索引の読み込みを始めてから検索できるまで: {0:F0} ms",
                                                               RenderTiming.Since(Threading.Volatile.Read(_indexStartedAt))))
                    Else
                        Log.Write(LogLevel.Info, String.Format(Globalization.CultureInfo.InvariantCulture, "起動から検索できるまで: {0:F0} ms",
                                                               (DateTime.UtcNow - processStart).TotalMilliseconds))
                    End If
                    WarmUpSearch(service)
                    ' 名前索引を読み込んだら、本文索引のサービスを始める（変更の知らせを受けるのに、名前索引が要る。M3-02）
                    StartFullText(service)
                End Sub
            If deferLoading Then
                _index = service
                _indexStage = IndexStage.Waiting
                Log.Write(LogLevel.Info, "名前索引の読み込みを遅らせる（Markdown から起動した。クイックオープンかエクスプローラウィンドウを開いたときに読み込む）")
                Return
            End If
            service.Start(_settings, _indexHoldReason)
            _indexStage = IndexStage.Started
            _index = service
        Catch ex As Exception
            ' 索引がなくても、エクスプローラとビューワは使える。記録して続ける
            Log.Write(LogLevel.Error, "名前索引のサービスを始められなかった", ex)
        End Try
    End Sub

    ''' <summary>
    ''' 名前索引を検索に使えるようにする（クイックオープンを使うとき。04 §10、M2-57）。読み込みを遅らせていたら、スナップショットの読み込みだけを始める
    ''' （ルートの確認・監視・起動時の再スキャンは、エクスプローラウィンドウを開くまで待つ）。UI スレッドで呼ぶ。
    ''' </summary>
    Friend Shared Sub EnsureIndexLoaded()
        If _index Is Nothing OrElse _indexStage <> IndexStage.Waiting Then Return
        BeginIndex(loadOnly:=True)
    End Sub

    ''' <summary>
    ''' 名前索引の起動の流れをすべて行う（エクスプローラウィンドウ・設定ウィンドウを開くとき。04 §10、M2-57）。読み込みを遅らせていたら始め、
    ''' 読み込むだけにしていたら続きを始める。UI スレッドで呼ぶ。
    ''' </summary>
    Friend Shared Sub EnsureIndexStarted()
        If _index Is Nothing Then Return
        Select Case _indexStage
            Case IndexStage.Waiting
                BeginIndex(loadOnly:=False)
            Case IndexStage.LoadOnly
                _index.ContinueStartup()
                _indexStage = IndexStage.Started
        End Select
    End Sub

    ''' <summary>遅らせていた名前索引の読み込みを始める（始められなければ記録する。索引がなくても、エクスプローラとビューワは使える）。</summary>
    Private Shared Sub BeginIndex(loadOnly As Boolean)
        Try
            Threading.Volatile.Write(_indexStartedAt, Stopwatch.GetTimestamp())
            _index.Start(_settings, _indexHoldReason, loadOnly)
            _indexStage = If(loadOnly, IndexStage.LoadOnly, IndexStage.Started)
            Log.Write(LogLevel.Info, If(loadOnly, "名前索引のスナップショットの読み込みを始める（クイックオープン）", "名前索引の読み込みを始める"))
        Catch ex As Exception
            Log.Write(LogLevel.Error, "名前索引の読み込みを始められなかった", ex)
            _indexStage = IndexStage.Started
        End Try
    End Sub

    ''' <summary>Markdown から起動した。最初の本文の表示までの時間を記録する（01 §7.1 の「.md からのビューワ起動」。M2-57）。UI スレッドで呼ぶ。</summary>
    Friend Shared Sub MeasureFirstDocument()
        _measureFirstDocument = True
    End Sub

    ''' <summary>ビューワが本文を描いた（Markdown から起動したなら、最初の 1 回だけ、プロセスの開始からの時間を記録する）。UI スレッドで呼ぶ。</summary>
    Friend Shared Sub RecordDocumentShown()
        If Not _measureFirstDocument Then Return
        _measureFirstDocument = False
        Dim processStart As DateTime
        Using current As Process = Process.GetCurrentProcess()
            processStart = current.StartTime.ToUniversalTime()
        End Using
        Log.Write(LogLevel.Info, String.Format(Globalization.CultureInfo.InvariantCulture, "起動から本文の表示まで: {0:F0} ms（Markdown から起動した）",
                                               (DateTime.UtcNow - processStart).TotalMilliseconds))
    End Sub

    ''' <summary>
    ''' 索引を読み込んだ後に、検索の処理を裏で 1 回通しておく（最初の検索が JIT の分だけ遅くならないように。01 §7.1 の名前検索の応答。M1-85。
    ''' 07 §1 #73）。失敗しても、最初の検索が遅くなるだけなので、記録して続ける。
    ''' </summary>
    Private Shared Sub WarmUpSearch(service As IndexService)
        Task.Run(
            Sub()
                Try
                    Dim store As IndexStore = service.Store
                    If store Is Nothing Then Return
                    Dim query As SearchQuery = SearchQuery.Parse("a")
                    store.Read(Function(index As NameIndex) SearchResultRows.Create(index, NameSearcher.Search(index, query, New SearchOptions With {.Limit = 20}), query).Count)
                Catch ex As Exception
                    Log.Write(LogLevel.Warning, "検索の処理を前もって通せなかった（最初の検索が少し遅くなるだけ）", ex)
                End Try
            End Sub)
    End Sub

    Private Shared _fullText As FullTextService

    ''' <summary>本文索引のサービスを始められなかった（fulltext.db を開けない・作れない。この起動では本文索引を使わない。M3-08）。</summary>
    Friend Shared ReadOnly Property FullTextFailed As Boolean
        Get
            Return Threading.Volatile.Read(_fullTextFailed) <> 0
        End Get
    End Property

    Private Shared _fullTextFailed As Integer

    ''' <summary>
    ''' 本文索引のサービスを始めた・始められなかった・取り込みの進み具合が変わったかもしれない（作業のスレッドで起きる。ウィンドウは UI スレッドへ移して、
    ''' ステータスバーの進捗と、本文検索の「作成中」の知らせを直す。M3-08）。
    ''' </summary>
    Friend Shared Event FullTextProgressChanged As EventHandler

    Private Shared Sub OnFullTextProgressChanged(sender As Object, e As EventArgs)
        RaiseEvent FullTextProgressChanged(Nothing, EventArgs.Empty)
    End Sub

    ''' <summary>本文索引のサービス（始める前・始められなかったときは Nothing。M3-02）。</summary>
    Friend Shared ReadOnly Property FullText As FullTextService
        Get
            Return Threading.Volatile.Read(_fullText)
        End Get
    End Property

    ''' <summary>
    ''' 本文索引のサービスを始める（02 §3.9、04 §6。M3-02）。名前索引を読み込んだ後に 1 回だけ呼ぶ。fulltext.db を UI スレッドの外で開き（壊れている・版が違う
    ''' ときは作り直す）、開けない・作れないときは記録して、その起動では本文索引を使わない。取り込む対象は、当てるたびに今の設定（Markdown の拡張子）と
    ''' ルート（本文索引が ON のもの）で決める。
    ''' </summary>
    Private Shared Sub StartFullText(service As IndexService)
        If Threading.Interlocked.Exchange(_fullTextStarted, 1) <> 0 Then Return
        Dim store As IndexStore = service.Store
        If store Is Nothing Then Return
        Dim path As String = _paths.FullTextDatabaseFile
        Task.Run(
            Sub()
                Try
                    IO.Directory.CreateDirectory(IO.Path.GetDirectoryName(path))
                    Dim database As New FullTextDatabase(path)
                    Dim result As FullTextOpenResult = database.OpenOrRecreate()
                    Select Case result.Status
                        Case FullTextOpenStatus.Created
                            Log.Write(LogLevel.Info, "fulltext.db を作った: " & path)
                        Case FullTextOpenStatus.Opened
                            Log.Write(LogLevel.Info, "fulltext.db を開いた: " & path)
                        Case FullTextOpenStatus.Recreated
                            Log.Write(LogLevel.Warning, "fulltext.db を使えなかったので作り直した（" & result.Reason & "）: " & path)
                    End Select
                    ' 取り込みで読むのは、プレビューとは別の関所を通す（取り込みで場所の順番を取って、プレビューを待たせないように。M3-03）。未接続のルートの
                    ' 文書は、取り込みに積まない（M4-180）
                    Dim fullText As New FullTextService(database, store,
                                                        Function() NewFullTextTarget(service), Log,
                                                        New FileAttributesReader(), New ReadGate(TimeSpan.FromSeconds(5)))
                    Threading.Volatile.Write(_fullText, fullText)
                    AddHandler fullText.ProgressChanged, AddressOf OnFullTextProgressChanged
                    ' 名前索引と突き合わせる（起動時。fulltext.db を作り直したときも）。スキャンを終えたとき（スキャンで変わった項目は、変更の知らせが来ない）と、
                    ' ルートの設定を変えたとき（本文索引の ON／OFF など）にも突き合わせる（M3-03a）
                    AddHandler service.Progress, Sub(sender, e) If e.IsCompleted AndAlso e.Succeeded Then fullText.RequestReconcile()
                    AddHandler service.ConfigurationChanged, Sub(sender, e) fullText.RequestReconcile()
                    ' ルートが未接続になった（積んである文書を外す）・つながった（取り込む）ときも突き合わせる（M4-180）
                    AddHandler service.RootConnectionChanged, Sub(sender, e) fullText.RequestReconcile()
                    ' ルートを決める前（起動の途中・読み込むだけの起動・索引の更新を止めた起動）は、突き合わせない（取り込み済みの文書を消さないように）。
                    ' ルートを決めたら突き合わせる（M3-49）。決めた後に始めたときは、下の依頼で突き合わせる
                    AddHandler service.RootsConfigured, Sub(sender, e) fullText.RequestReconcile()
                    ' 現れたフォルダの配下（変更の知らせが来ない）は、スキャンし終えたら、そのフォルダを当て直す（M3-50）
                    AddHandler service.FolderScanned, Sub(folder) fullText.NotifyChanged(folder)
                    fullText.RequestReconcile()
                    ' 本文検索を待っているウィンドウに知らせる
                    OnFullTextProgressChanged(Nothing, EventArgs.Empty)
                    ' 開いている間に終わり始めていたら、ここで止める（Shutdown は、まだ書いていない _fullText を止められないため）
                    If Threading.Volatile.Read(_shuttingDown) <> 0 Then
                        Dim late As FullTextService = Threading.Interlocked.Exchange(_fullText, Nothing)
                        If late IsNot Nothing Then late.Dispose()
                    End If
                Catch ex As Exception When TypeOf ex Is Data.Common.DbException OrElse TypeOf ex Is IO.IOException OrElse
                                           TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is NotSupportedException
                    Log.Write(LogLevel.Error, "fulltext.db を開けなかった。この起動では本文索引を使わない: " & path, ex)
                    Threading.Volatile.Write(_fullTextFailed, 1)
                    OnFullTextProgressChanged(Nothing, EventArgs.Empty)
                Catch ex As Exception
                    Log.Write(LogLevel.Error, "本文索引のサービスを始める途中で想定外のエラー。この起動では本文索引を使わない: " & path, ex)
                    Threading.Volatile.Write(_fullTextFailed, 1)
                    OnFullTextProgressChanged(Nothing, EventArgs.Empty)
                End Try
            End Sub)
    End Sub

    Private Shared _fullTextStarted As Integer

    ''' <summary>終わり始めた（<see cref="Shutdown"/> を呼んだ）。</summary>
    Private Shared _shuttingDown As Integer

    ''' <summary>クイックアクセスのデータベースを開いた結果（<see cref="StartQuickAccess"/>。M1-73a）。</summary>
    Friend NotInheritable Class QuickAccessStartup

        Friend Sub New(database As AppDatabase, openResult As AppDatabaseOpenResult, Optional pins As PinStore = Nothing, Optional backups As PinBackups = Nothing,
                       Optional usage As UsageStore = Nothing, Optional recent As RecentStore = Nothing, Optional ranking As QuickAccessRanking = Nothing)
            Me.Database = database
            Me.OpenResult = openResult
            Me.Pins = pins
            Me.Backups = backups
            Me.Usage = usage
            Me.Recent = recent
            Me.Ranking = ranking
        End Sub

        ''' <summary>app.db（開けなかったときは Nothing。その起動ではクイックアクセスを使わない）。</summary>
        Friend ReadOnly Property Database As AppDatabase

        ''' <summary>
        ''' 開いた結果（開けなかったときは Nothing）。壊れていて退避して作り直したとき（Recovered）は、バックアップのピンから復元するかを確かめる（M1-77a）。
        ''' </summary>
        Friend ReadOnly Property OpenResult As AppDatabaseOpenResult

        ''' <summary>ピンとグループ（開けなかったときは Nothing）。変わるたびに、自動でバックアップする（04 §11、M1-77）。</summary>
        Friend ReadOnly Property Pins As PinStore

        ''' <summary>ピン・グループの自動バックアップ（開けなかったときは Nothing）。壊れた app.db を作り直したときの復元に使う（M1-77a）。</summary>
        Friend ReadOnly Property Backups As PinBackups

        ''' <summary>よく使う（開けなかったときは Nothing。M1-74）。</summary>
        Friend ReadOnly Property Usage As UsageStore

        ''' <summary>最近使った（開けなかったときは Nothing。M1-75）。</summary>
        Friend ReadOnly Property Recent As RecentStore

        ''' <summary>検索の並びに使う「パス → 利用実績・ピン」の辞書（開けなかったときは Nothing。M1-78）。</summary>
        Friend ReadOnly Property Ranking As QuickAccessRanking

    End Class

    Private Shared ReadOnly NotStarted As Task(Of QuickAccessStartup) = Task.FromResult(New QuickAccessStartup(Nothing, Nothing))
    Private Shared _quickAccess As Task(Of QuickAccessStartup) = NotStarted

    ''' <summary>
    ''' 起動している間の、よく使う・最近使ったの並び（02 §4.3、04 §11、M4-07）。サイドバー・候補表示・クイックオープンで共有する
    ''' （同じ場所はどの一覧でも同じ前後になる）。履歴の消去・クイックアクセスの設定の適用で捨てる。
    ''' </summary>
    Friend Shared ReadOnly Property QuickAccessOrders As New QuickAccessOrders()

    ''' <summary>
    ''' クイックアクセスのデータベースを開き終えたら、その結果を返す Task（<see cref="StartQuickAccess"/> の前は、データベースのない結果）。
    ''' データベースと、開いた結果（壊れていたかどうか）は、この Task の結果として一緒に受け取る。
    ''' </summary>
    Friend Shared ReadOnly Property QuickAccess As Task(Of QuickAccessStartup)
        Get
            Return Threading.Volatile.Read(_quickAccess)
        End Get
    End Property

    ''' <summary>
    ''' クイックアクセスのデータベース（app.db）を、UI スレッドの外で開く（04 §11、M1-73a）。なければ作り、壊れていれば退避して空で作り直す。
    ''' 開けない（使用中・権限がない・新しい版で作られた）ときは記録して、その起動ではクイックアクセスを使わない（ファイルには触らない）。
    ''' 起動時に 1 回だけ呼ぶ（2 回目以降は何もしない）。
    ''' </summary>
    Friend Shared Sub StartQuickAccess()
        If Threading.Interlocked.Exchange(_quickAccessStarted, 1) <> 0 Then
            Log.Write(LogLevel.Warning, "クイックアクセスのデータベースを 2 回開こうとした（2 回目は何もしない）")
            Return
        End If
        Dim path As String = _paths.AppDatabaseFile
        Dim backupsFolder As String = _paths.BackupsFolder
        ' 半減期は設定の値（02 §10。設定を読んだ後に呼ぶ。設定の画面で変えたら、動いている UsageStore に渡す。M3-36）
        Dim halfLife As TimeSpan = Settings.QuickAccess.HalfLife
        Threading.Volatile.Write(_quickAccess, Task.Run(Function() OpenAppDatabase(path, backupsFolder, halfLife)))
    End Sub

    Private Shared _quickAccessStarted As Integer

    ''' <summary>本文索引の取り込みの対象の判定を、今の設定・ルートの状態で作る（名前索引がそろっていないルートの印も付ける。M4-303）。</summary>
    Private Shared Function NewFullTextTarget(service As IndexService) As FullTextTarget
        Dim scanning As Boolean
        Dim unsettled As List(Of String) = FullTextTarget.UnsettledRoots(service.GetRootSummaries(), scanning)
        Return New FullTextTarget(Settings.General.MarkdownExtensions.ToArray(), service.GetFullTextRootIds(), service.GetUnavailableRootIds(), unsettled, scanning)
    End Function

    Private Shared Function OpenAppDatabase(path As String, backupsFolder As String, halfLife As TimeSpan) As QuickAccessStartup
        Try
            IO.Directory.CreateDirectory(IO.Path.GetDirectoryName(path))
            Dim database As New AppDatabase(path)
            Dim result As AppDatabaseOpenResult = database.InitializeOrRecover()
            Select Case result.Status
                Case AppDatabaseOpenStatus.Opened
                    Log.Write(LogLevel.Info, "app.db を開いた: " & path)
                Case AppDatabaseOpenStatus.Created
                    Log.Write(LogLevel.Info, "app.db を作った: " & path)
                    If result.BrokenCopyPath IsNot Nothing Then Log.Write(LogLevel.Warning, "app.db がないのに残っていた -wal・-shm を退避した: " & result.BrokenCopyPath)
                Case AppDatabaseOpenStatus.Recovered
                    Log.Write(LogLevel.Warning, "app.db が壊れていたので退避し、空で作り直した: " & result.BrokenCopyPath, result.Error)
            End Select
            ' 使わなくなった「よく使う」の行を消す（04 §11、M1-74。半減期は設定の値。短くしたら、古い記録はここで消える。02 §10）。
            ' 消せなくても、クイックアクセスは使える（記録して続ける）
            Dim usage As New UsageStore(database, halfLife)
            Try
                Dim pruned As Integer = usage.Prune()
                If pruned > 0 Then Log.Write(LogLevel.Info, "使わなくなった「よく使う」の行を消した: " & pruned.ToString(Globalization.CultureInfo.InvariantCulture) & " 件")
                If usage.PrunedBySafety Then Log.Write(LogLevel.Warning, "「よく使う」の行の大半が古いので、消さずに残した（時計が大きく進んでいる可能性がある）")
            Catch ex As Data.Common.DbException
                Log.Write(LogLevel.Warning, "使わなくなった「よく使う」の行を消せなかった", ex)
            End Try
            Dim backups As New PinBackups(backupsFolder, log:=Log)
            Dim pins As New PinStore(database)
            AddHandler pins.Changed, Sub(sender, e) BackUpPins(pins, backups)
            Return New QuickAccessStartup(database, result, pins, backups, usage, New RecentStore(database), New QuickAccessRanking(usage, pins))
        Catch ex As Exception When TypeOf ex Is NotSupportedException OrElse TypeOf ex Is Data.Common.DbException OrElse TypeOf ex Is AppDatabaseRecoveryException OrElse
                                   TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Log.Write(LogLevel.Error, "app.db を開けなかった。この起動ではクイックアクセスを使わない: " & path, ex)
            Return New QuickAccessStartup(Nothing, Nothing)
        Catch ex As Exception
            Log.Write(LogLevel.Error, "app.db を開く途中で想定外のエラー。この起動ではクイックアクセスを使わない: " & path, ex)
            Return New QuickAccessStartup(Nothing, Nothing)
        End Try
    End Function

    ''' <summary>
    ''' 利用の記録・ピン留めに使うパスの表記（07 §1 #71・#83）: 割り当てたドライブと共有のうち、索引のルートの中にある表記にそろえる（どれもルートの外なら
    ''' 共有の表記）。ネットワークを引くことがあるので、UI スレッドからは呼ばない。読み替えに失敗したら、記録してそのままの表記を返す
    ''' （読み替えは補助なので、利用者の操作は止めない）。
    ''' </summary>
    Friend Shared Function ResolveNotation(path As String) As String
        Dim service As IndexService = Index
        Dim isInsideRoot As Func(Of String, Boolean) = If(service Is Nothing, Nothing, New Func(Of String, Boolean)(AddressOf service.IsInsideRoot))
        Try
            Return UsagePolicy.ResolvePath(path, AddressOf NetworkDriveNotation.Alternatives, isInsideRoot)
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ComponentModel.Win32Exception
            Log.Write(LogLevel.Warning, "割り当てたドライブと共有の表記を読み替えられなかった（そのままの表記を使う）: " & path, ex)
            Return path
        End Try
    End Function

    ''' <summary>
    ''' クイックアクセスの表示用の表記 displayPath で移る先を決める（<see cref="UsagePolicy.ChooseOpenPath"/>。02 §4.2、07 §1 #315）。照合用の表記 path と
    ''' 違えば、UI スレッドの外で、今も同じ場所を指すかを確かめる（指さなければ path。ドライブの割り当てを変えた・外した）。同じ表記か空なら、確かめずに
    ''' すぐ返す。確かめる途中の想定外のエラーは、記録して path を返す（照合用の表記は、場所の状態を確かめた表記なので、それで開く）。
    ''' </summary>
    Friend Shared Function ChooseOpenPathAsync(displayPath As String, path As String) As Task(Of String)
        If String.IsNullOrEmpty(displayPath) Then Return Task.FromResult(path)
        If String.Equals(displayPath, path, StringComparison.Ordinal) Then Return Task.FromResult(displayPath)
        Return Task.Run(
            Function()
                Try
                    Return UsagePolicy.ChooseOpenPath(displayPath, path, AddressOf ResolveNotation)
                Catch ex As Exception
                    Log.Write(LogLevel.Error, "表示用の表記が同じ場所を指すかを確かめる途中で想定外のエラー（照合用の表記で開く）: " & displayPath & " → " & path, ex)
                    Return path
                End Try
            End Function)
    End Function

    ''' <summary>
    ''' 表示用の表記が別の場所を指すので、照合用の表記 path で開いたときの知らせ（ステータスバーに出す。02 §4.2、07 §1 #315）。照合用の表記は、索引の
    ''' ルートの表記（どちらもルートの外なら共有の表記）。
    ''' </summary>
    Friend Shared Function DisplayPathFallbackNotice(path As String) As String
        Dim notation As String = If(path IsNot Nothing AndAlso path.StartsWith("\\", StringComparison.Ordinal), "共有の表記", "索引の表記")
        Return "ドライブの割り当てが変わったので、" & notation & "で開きました: " & path
    End Function

    ''' <summary>
    ''' 本文の配色・スタイル・独自スタイルを、設定ウィンドウの外（ビューワの［配色］［スタイル］）で変えた（UI スレッドで起きる）。設定ウィンドウのビューワの
    ''' ページが、表示の値を合わせる（古い値を書き戻さない。07 §1 #152・#319。M3-39・M4-76）。購読した側は、閉じるときに外す。
    ''' </summary>
    Friend Shared Event ViewerThemeChanged As EventHandler

    ''' <summary>本文の配色を変えたことを知らせる（<see cref="ViewerThemeChanged"/>）。</summary>
    Friend Shared Sub NotifyViewerThemeChanged()
        RaiseEvent ViewerThemeChanged(Nothing, EventArgs.Empty)
    End Sub

    ''' <summary>
    ''' プレビューの位置を、設定ウィンドウの外（エクスプローラのツールバーの ▾）で替えた（UI スレッドで起きる）。設定ウィンドウのプレビューのページが、
    ''' 表示の値を合わせる（古い値を書き戻さない。07 §1 #324。M4-83）。購読した側は、閉じるときに外す。
    ''' </summary>
    Friend Shared Event PreviewPositionChanged As EventHandler

    ''' <summary>プレビューの位置を替えたことを知らせる（<see cref="PreviewPositionChanged"/>）。</summary>
    Friend Shared Sub NotifyPreviewPositionChanged()
        RaiseEvent PreviewPositionChanged(Nothing, EventArgs.Empty)
    End Sub

    ''' <summary>利用の記録を 1 本ずつ書く（データベースへの書き込みを重ねない）。</summary>
    Private Shared ReadOnly UsageGate As New Threading.SemaphoreSlim(1, 1)

    ''' <summary>
    ''' 利用（「よく使う」「最近使った」）を記録する（02 §4.3・§4.4、M1-91）。数えるかどうかは呼び出し側が決める（<see cref="UsagePolicy"/>）。
    ''' UI スレッドの外で、1 本ずつ書く（すぐ戻る）。パスの表記は、割り当てたドライブと共有のうち索引のルートの表記にそろえ（07 §1 #71）、そろえる前の
    ''' 表記（path）を表示用の表記として覚える（よく使う・最近使ったと、表示用の表記のないピン。02 §4.2、07 §1 #315）。
    ''' 記録しない場所（02 §4.5。M3-37）とその配下は記録しない（割り当てたドライブと共有の表記は同じ場所として扱う）。zip の中のパスとアプリの一時
    ''' フォルダ（zip から取り出したファイル）も記録しない（呼び出し側が zip ファイルを記録する。02 §5.6。M4-106）。
    ''' データベースを開けなかったときは記録しない。書けなかったら記録して続ける（利用者の操作は止めない）。
    ''' </summary>
    Friend Shared Sub RecordUsage(path As String, isFolder As Boolean)
        ' ドライブの一覧（印の場所。02 §5.7）は場所ではないので記録しない（呼び出し側でも止めている）
        If String.IsNullOrEmpty(path) OrElse DriveListLocation.IsPath(path) Then Return
        ' 呼んだときの記録しない場所（設定の画面はリストごと入れ替えるので、この写しは変わらない）
        Dim excluded As List(Of String) = Settings.QuickAccess.ExcludedLocations
        Dim tempFolder As String = If(_paths Is Nothing, Nothing, _paths.TempFolder)
        Task.Run(
            Async Function()
                Await UsageGate.WaitAsync().ConfigureAwait(False)
                Try
                    If UsagePolicy.IsTransientPath(path, tempFolder, AddressOf IsExistingFile) Then
                        Log.Write(LogLevel.Debug, "zip の中・一時フォルダなので、利用を記録しない: " & path)
                        Return
                    End If
                    Dim startup As QuickAccessStartup = Await QuickAccess.ConfigureAwait(False)
                    If startup.Usage Is Nothing OrElse startup.Recent Is Nothing Then Return
                    If excluded.Count > 0 Then
                        Dim exclusion As UsageExclusion = CreateExclusion(excluded)
                        If exclusion.Covers(path) Then
                            Log.Write(LogLevel.Debug, "記録しない場所なので、利用を記録しない: " & path)
                            Return
                        End If
                    End If
                    ' 照合用の表記（索引のルートの表記）で数え、使った表記を表示用に覚える（07 §1 #315）。表示用の表記のないピンも、ほかの表記で
                    ' 使ったら、その表記を覚える（ピンは変更の知らせで、サイドバーが読み直す）
                    Dim recorded As String = ResolveNotation(path)
                    startup.Usage.RecordUse(recorded, isFolder, path)
                    startup.Recent.RecordUse(recorded, isFolder, path)
                    If startup.Pins IsNot Nothing AndAlso Not String.Equals(recorded, path, StringComparison.Ordinal) Then
                        startup.Pins.SetDisplayPathIfMissing(recorded, path)
                    End If
                Catch ex As Exception
                    Log.Write(LogLevel.Warning, "利用を記録できなかった: " & path, ex)
                Finally
                    UsageGate.Release()
                End Try
            End Function)
    End Sub

    ''' <summary>path がファイルか（ない・読めないなら False。zip の中のパスかを見る。UI スレッドの外で呼ぶ）。</summary>
    Private Shared Function IsExistingFile(path As String) As Boolean
        Try
            Return IO.File.Exists(LongPath.ToExtended(path))
        Catch ex As ArgumentException
            Return False
        End Try
    End Function

    ''' <summary>
    ''' 記録しない場所の判定（02 §4.5。M3-37）を作る。割り当てたドライブと共有のほかの表記も並べる（ネットワークを引くことがあるので、UI スレッドからは
    ''' 呼ばない）。ほかの表記を引けなかったら、記録して、書いた表記だけで判定する。
    ''' </summary>
    Friend Shared Function CreateExclusion(locations As IEnumerable(Of String)) As UsageExclusion
        Return New UsageExclusion(locations, AddressOf SafeAlternatives)
    End Function

    ''' <summary>割り当てたドライブと共有のほかの表記（引けなければ、記録して空）。</summary>
    Private Shared Function SafeAlternatives(path As String) As IEnumerable(Of String)
        Try
            Return NetworkDriveNotation.Alternatives(path).ToList()
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ComponentModel.Win32Exception
            Log.Write(LogLevel.Warning, "割り当てたドライブと共有の表記を読み替えられなかった（書いた表記だけで判定する）: " & path, ex)
            Return New List(Of String)()
        End Try
    End Function

    ''' <summary>
    ''' 記録しない場所を足して適用したときに、その場所と配下の既存の記録（よく使うのスコアと「よく使うから外す」の印、最近使った）を消す（02 §4.5。M3-37）。
    ''' 利用の記録と同じ順番待ちで、UI スレッドの外で消す（消している間に記録が入り直さないように）。消せなかったら記録して続ける。
    ''' </summary>
    Friend Shared Function RemoveUsageUnderAsync(locations As IEnumerable(Of String)) As Task
        Dim added As List(Of String) = locations.ToList()
        If added.Count = 0 Then Return Task.CompletedTask
        Return Task.Run(
            Async Function()
                Await UsageGate.WaitAsync().ConfigureAwait(False)
                Try
                    Dim startup As QuickAccessStartup = Await QuickAccess.ConfigureAwait(False)
                    If startup.Usage Is Nothing OrElse startup.Recent Is Nothing Then Return
                    Dim exclusion As UsageExclusion = CreateExclusion(added)
                    Dim usage As Integer = startup.Usage.RemoveUnder(exclusion.Locations)
                    Dim recent As Integer = startup.Recent.RemoveUnder(exclusion.Locations)
                    Log.Write(LogLevel.Info, String.Format(Globalization.CultureInfo.InvariantCulture, "記録しない場所の既存の記録を消した: よく使う {0} 行、最近使った {1} 行（{2}）",
                                                           usage, recent, String.Join("、", exclusion.Locations)))
                Catch ex As Exception
                    Log.Write(LogLevel.Warning, "記録しない場所の既存の記録を消せなかった: " & String.Join("、", added), ex)
                Finally
                    UsageGate.Release()
                End Try
            End Function)
    End Function

    ''' <summary>
    ''' ピン・グループを自動でバックアップする（変わったときに、変えたスレッド〔UI スレッドの外〕で呼ぶ。04 §11、M1-77）。書けなくても、ピンの変更は
    ''' 済んでいるので、記録して続ける。
    ''' </summary>
    Private Shared Sub BackUpPins(pins As PinStore, backups As PinBackups)
        Try
            ' 書き出しもバックアップのロックの中で取る（後から変えた状態が、新しい名前で書かれるように）
            backups.Save(AddressOf pins.Export)
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is Data.Common.DbException
            Log.Write(LogLevel.Warning, "ピン・グループをバックアップできなかった: " & backups.Folder, ex)
        Catch ex As Exception
            ' ピンの変更はもう済んでいるので、変えた側へ例外を返さない（記録して続ける）
            Log.Write(LogLevel.Error, "ピン・グループをバックアップする途中で想定外のエラー: " & backups.Folder, ex)
        End Try
    End Sub

    Private Sub New()
    End Sub

    ''' <summary>保存データの置き場所（04 §11）。</summary>
    Friend Shared ReadOnly Property Paths As AppDataPaths
        Get
            Return _paths
        End Get
    End Property

    ''' <summary>ログ（04 §12）。用意する前（起動の途中で失敗した場合など）は、何も書かないログを返す。</summary>
    Friend Shared ReadOnly Property Log As ILog
        Get
            If _log Is Nothing Then Return NullLog.Instance
            Return _log
        End Get
    End Property

    ''' <summary>設定（02 §10）。読む前は既定値。</summary>
    Friend Shared ReadOnly Property Settings As AppSettings
        Get
            Return _settings
        End Get
    End Property

    ''' <summary>
    ''' 設定を保存してよいか。設定のファイルを読めなかった（使用中・権限がない）ときは False にして、
    ''' 既定値で元のファイルを上書きしないようにする。
    ''' </summary>
    Friend Shared ReadOnly Property CanSaveSettings As Boolean
        Get
            Return _canSaveSettings
        End Get
    End Property

    ''' <summary>保存先とログを用意する。古いログの削除はファイル I/O なので、UI スレッドの外で行う。</summary>
    Friend Shared Sub Initialize(paths As AppDataPaths)
        _paths = paths
        _log = New FileLog(paths.LogsFolder, LogLevel.Info)
        Platform.PlatformLog.Current = _log
        Dim log As FileLog = _log
        Task.Run(
            Sub()
                Try
                    log.DeleteOldFiles()
                Catch ex As IO.IOException
                    log.Write(LogLevel.Warning, "古いログを消せなかった: " & log.Folder, ex)
                Catch ex As UnauthorizedAccessException
                    log.Write(LogLevel.Warning, "古いログを消せなかった: " & log.Folder, ex)
                End Try
            End Sub)
    End Sub

    ''' <summary>
    ''' 起動時に設定を読む（04 §11。ローカルの小さなファイルなので、起動時のこの 1 回だけ UI を出す前に読む）。
    ''' 壊れていたら、<c>.bak</c> があれば askUseBackup で利用者に確かめ、なければ既定値で起動して notify で知らせる。
    ''' </summary>
    Friend Shared Sub LoadSettings(askUseBackup As Func(Of SettingsLoadResult, Boolean), notify As Action(Of String))
        _settingsStore = New SettingsStore(_paths.SettingsFile)
        Dim result As SettingsLoadResult
        Try
            result = _settingsStore.Load()
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Log.Write(LogLevel.Error, "設定のファイルを読めなかった: " & _settingsStore.Path, ex)
            _canSaveSettings = False
            Dim failed As SettingsReadFailedPlan = SettingsStartupDecision.OnReadFailed()
            _saveMode = failed.SaveMode
            _indexHoldReason = failed.IndexHoldReason
            _settingsUncertain = True
            notify("設定のファイルを読めませんでした。既定の設定で起動します。" & vbCrLf &
                   "元のファイルを守るため、今回の起動では設定を保存しません。" & vbCrLf & vbCrLf & _settingsStore.Path)
            Return
        End Try

        _canSaveSettings = True
        _settings = result.Settings
        Dim usedBackup As Boolean = False
        Select Case result.Status
            Case SettingsLoadStatus.Loaded
                Log.Write(LogLevel.Info, "設定を読んだ: " & _settingsStore.Path)
                If result.BackupError IsNot Nothing Then Log.Write(LogLevel.Warning, "設定の .bak を作れなかった: " & _settingsStore.BackupPath, result.BackupError)
            Case SettingsLoadStatus.NotFound
                Log.Write(LogLevel.Info, "設定のファイルがないので、既定の設定で起動する")
            Case SettingsLoadStatus.Broken
                Log.Write(LogLevel.Warning, "設定のファイルが壊れていたので退避した: " & result.BrokenCopyPath, result.Error)
                ' 既定値で起動するなら、索引の更新を止める（.bak で起動できたら、下で外す）
                Dim plan As SettingsAfterReadPlan = SettingsStartupDecision.AfterRead(result.Status, result.BackupAvailable)
                _indexHoldReason = plan.InitialHoldReason
                If plan.BrokenAction = SettingsBrokenAction.AskUseBackup AndAlso askUseBackup(result) Then
                    Try
                        _settings = _settingsStore.LoadBackup()
                        _indexHoldReason = Nothing
                        usedBackup = True
                        Log.Write(LogLevel.Info, "前回の設定（.bak）で起動する: " & _settingsStore.BackupPath)
                    Catch ex As Exception When TypeOf ex Is SettingsFormatException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                        Log.Write(LogLevel.Error, "前回の設定（.bak）で起動できなかった: " & _settingsStore.BackupPath, ex)
                        notify("前回の設定（.bak）で起動できませんでした。既定の設定で起動します。" & vbCrLf & "この回は、設定ウィンドウで適用するまで、設定を自動では保存しません（前回のよい設定を既定値で上書きしないため）。" & vbCrLf & vbCrLf & ex.Message)
                    End Try
                ElseIf plan.BrokenAction = SettingsBrokenAction.NotifyNoBackup Then
                    notify("設定のファイルが壊れていたため、既定の設定で起動します。" & vbCrLf & "この回は、設定ウィンドウで適用するまで、設定を自動では保存しません（前回のよい設定を既定値で上書きしないため）。" & vbCrLf &
                           "壊れたファイルは次の名前で残しています。" & vbCrLf & vbCrLf & result.BrokenCopyPath)
                End If
        End Select
        ' M4 までの独自 CSS のパスを独自スタイルに移せなかった（読んだときに Core が移す。02 §7.8・07 §1 の 318）
        If Not String.IsNullOrEmpty(_settings.Viewer.CustomCss) Then
            Log.Write(LogLevel.Warning, "M4 までの独自 CSS を独自スタイルに移せなかったので使わない（.css のファイルでないか、名前に使えない）: " & _settings.Viewer.CustomCss)
        End If
        ' 壊れていて既定値で起動した回は、自動では保存しない（利用者が設定ウィンドウで適用したときだけ。.bak を既定値で上書きしない。M3-00c）
        Dim outcome As SettingsStartupOutcome = SettingsStartupDecision.Finish(result.Status, usedBackup, _indexHoldReason, _settings.Indexing.NeedsSetup)
        _saveMode = outcome.SaveMode
        If _saveMode = SettingsSaveMode.OnlyByUser Then
            Log.Write(LogLevel.Warning, "設定が壊れていて既定値で起動したので、終了時などの自動の保存はしない（設定ウィンドウで適用したときだけ保存する）")
        End If
        ' 初回セットアップの前（終えた印がなく、ルートが 0 件）なら、残っている索引を消さない（設定が壊れていた起動の後に既定値を保存したときも、
        ' 次の起動でここに当たる。04 §4.6、M1-99a）
        ' 初回セットアップは、設定を読めた（ファイルがなかった）ときだけ出す（壊れていた・読めなかった起動では出さない。02 §2.2）
        _settingsUncertain = outcome.SettingsUncertain
        _indexHoldReason = outcome.IndexHoldReason
        If outcome.SetupPending Then _setupPending = True
        If _log IsNot Nothing Then _log.MinimumLevel = _settings.General.LogLevel
    End Sub

    ''' <summary>ログの詳細度（設定。02 §10）を、記録にすぐ効かせる（設定の全般のページで適用したとき。M3-41）。</summary>
    Friend Shared Sub ApplyLogLevel()
        If _log IsNot Nothing Then _log.MinimumLevel = _settings.General.LogLevel
    End Sub

    ''' <summary>
    ''' 初回セットアップを出すか（02 §2.2、M1-103）。出すなら True を返し、印を外す（最初に聞いたエクスプローラウィンドウだけが出す。UI スレッドで呼ぶ）。
    ''' </summary>
    Friend Shared Function TakeSetupPending() As Boolean
        If Not _setupPending Then Return False
        _setupPending = False
        Return True
    End Function

    ''' <summary>
    ''' 索引のルートがない（有効なルートが 0 件）ので、候補表示と検索結果に知らせる（02 §2.2）。設定が壊れていた・読めなかった起動（ルートの設定が
    ''' 不確かで、索引の更新を止めている間）は、残っている索引を使えるので知らせない。
    ''' </summary>
    Friend Shared ReadOnly Property HasNoRoots As Boolean
        Get
            If _settings Is Nothing OrElse _settings.Indexing.Roots.Any(Function(root) root IsNot Nothing AndAlso root.Enabled) Then Return False
            Return Not _settingsUncertain
        End Get
    End Property

    ''' <summary>保存を 1 本ずつにする（保存中に開いたウィンドウがすぐ閉じても、2 本が同時に書かないように）。</summary>
    Private Shared ReadOnly SaveLock As New Object()

    ''' <summary>
    ''' 設定を保存する（M1-25。最後のウィンドウが閉じたときにホストが呼ぶ。設定ウィンドウの OK・適用でも呼ぶ。M1-99）。今の設定の写しを呼んだスレッド
    ''' （UI スレッド）で取り、書き込みは UI スレッドの外で行う（書いている間に UI スレッドが設定を変えても、写しには影響しない）。
    ''' byUser は、利用者が設定ウィンドウで適用した保存か（設定が壊れていて既定値で起動した回は、これだけを保存する。M3-00c）。
    ''' 保存できたら True（保存しない起動・この保存をしない起動〔<see cref="SettingsSavePolicy"/>〕・保存できなかったときは False。失敗は記録してある）。
    ''' </summary>
    Friend Shared Function SaveSettingsAsync(Optional byUser As Boolean = False) As Task(Of Boolean)
        If Not _canSaveSettings OrElse _settingsStore Is Nothing OrElse Not AllowsSave(byUser) Then Return Task.FromResult(False)
        Dim snapshot As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(_settings))
        Dim saving As Task(Of Boolean) = Task.Run(Function() SaveSettings(snapshot))
        If byUser AndAlso _saveMode = SettingsSaveMode.OnlyByUser Then
            ' 利用者が適用した設定を書けたら、その回も通常の保存に戻す（.bak を守るという目的は、利用者が決めた設定を書いたことで果たした。M3-00c）
            Return saving.ContinueWith(
                Function(done)
                    If done.Status = TaskStatus.RanToCompletion AndAlso done.Result Then
                        _saveMode = SettingsSaveMode.Always
                        Log.Write(LogLevel.Info, "設定ウィンドウで適用した設定を保存したので、この回も通常の保存に戻す")
                    End If
                    Return done.Result
                End Function, TaskScheduler.Default)
        End If
        Return saving
    End Function

    ''' <summary>設定を、呼んだスレッドで保存する（ログオフ・シャットダウンのときなど、待たずに終えたいとき。自動の保存として扱う）。</summary>
    Friend Shared Sub SaveSettings()
        If Not AllowsSave(byUser:=False) Then Return
        SaveSettings(_settings)
    End Sub

    ''' <summary>
    ''' 設定が壊れていて既定値で起動した回で、まだ設定ウィンドウで適用していない（自動の保存をしていない。画面の知らせの出し分けに使う。M3-00c）。
    ''' </summary>
    Friend Shared ReadOnly Property AutoSaveSuppressed As Boolean
        Get
            Return _saveMode = SettingsSaveMode.OnlyByUser
        End Get
    End Property

    ''' <summary>この起動で、この保存をしてよいか（しないなら記録する。M3-00c）。</summary>
    Private Shared Function AllowsSave(byUser As Boolean) As Boolean
        If SettingsSavePolicy.Allows(_saveMode, byUser) Then Return True
        If _saveMode = SettingsSaveMode.OnlyByUser Then Log.Write(LogLevel.Info, "設定が壊れていて既定値で起動した回なので、自動では保存しない")
        Return False
    End Function

    ''' <summary>
    ''' 読めなかった設定（<see cref="CanSaveSettings"/> が False）は、元のファイルを守るため保存しない。保存できなかったら記録して False を返す
    ''' （終了の途中では知らせない。設定ウィンドウは戻り値で知らせる。想定外の例外も記録して戻る）。
    ''' </summary>
    Private Shared Function SaveSettings(settings As AppSettings) As Boolean
        If Not _canSaveSettings OrElse _settingsStore Is Nothing Then Return False
        SyncLock SaveLock
            Try
                _settingsStore.Save(settings)
                Log.Write(LogLevel.Info, "設定を保存した: " & _settingsStore.Path)
                Return True
            Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                Log.Write(LogLevel.Error, "設定を保存できなかった: " & _settingsStore.Path, ex)
            Catch ex As Exception
                Log.Write(LogLevel.Error, "設定を保存する途中で想定外のエラー: " & _settingsStore.Path, ex)
            End Try
            Return False
        End SyncLock
    End Function

    ''' <summary>
    ''' 外部エディタの実行ファイルと引数のテンプレート（02 §8。M2-53）。設定が空なら、既定（VS Code の <c>Code.exe</c>。なければメモ帳）を UI スレッドの外で探す。
    ''' VS Code が見つかったら設定に入れる（保存は、ほかの設定と同じく終了時。次からは探さない）。メモ帳は設定に入れない（後で VS Code を入れたら見つかるように）。
    ''' 返すのは設定の値のまま（起動の前に、呼び出し側が <see cref="ExternalEditor.Prepare"/> にかける）。探すときの想定外の例外は、呼び出し側へそのまま伝える。
    ''' UI スレッドで呼ぶ。
    ''' </summary>
    Friend Shared Async Function GetEditorAsync() As Task(Of EditorLaunch)
        Dim apps As ExternalAppsSettings = Settings.ExternalApps
        If Not String.IsNullOrWhiteSpace(apps.EditorPath) Then Return New EditorLaunch(apps.EditorPath, apps.EditorArguments)
        ' PATH にネットワークの場所があっても画面を止めないよう、ファイルの有無は UI スレッドの外で見る（決まった場所を先に見る）
        Dim detected As EditorLaunch = Await Task.Run(
            Function() ExternalEditor.Detect(Function(path) IO.File.Exists(path), Function(name) Environment.GetEnvironmentVariable(name),
                                             Function(text) Environment.ExpandEnvironmentVariables(text)))
        ' 探している間に設定が入ったら、そちらを使う
        If Not String.IsNullOrWhiteSpace(apps.EditorPath) Then Return New EditorLaunch(apps.EditorPath, apps.EditorArguments)
        If Not detected.IsFallback Then
            apps.EditorPath = detected.FileName
            apps.EditorArguments = detected.Arguments
            Log.Write(LogLevel.Info, "外部エディタを既定にした: " & detected.FileName & " " & detected.Arguments)
        Else
            Log.Write(LogLevel.Info, "VS Code が見つからないので、メモ帳で開く（設定には残さない）: " & detected.FileName)
        End If
        Return detected
    End Function

    ''' <summary>フォルダを VS Code で開くときに使う VS Code を探した結果（プロセスで 1 回。見つからなければ Nothing。M4-97）。UI スレッドだけで触る。</summary>
    Private Shared _vsCodeSearch As Task(Of String)

    ''' <summary>
    ''' フォルダを VS Code で開く（右クリックメニュー。02 §5.4。M4-97）ときの <c>Code.exe</c>。外部エディタの設定の実行ファイルが <c>Code.exe</c> ならそれ
    ''' （ファイルがあるかは確かめない）。そうでなければ、UI スレッドの外で VS Code を探した結果（初めて呼んだときに探し始め、アプリを終えるまで覚える。
    ''' 後で VS Code を入れたら、起動し直すと見つかる。探せなかった〔想定外の例外〕ときは、次に呼ばれたときに探し直す。設定には書かない）。見つからなければ
    ''' Nothing。UI スレッドで呼ぶ。
    ''' </summary>
    Friend Shared Function FindVsCodeAsync() As Task(Of String)
        Dim configured As String = Settings.ExternalApps.EditorPath
        If ExternalEditor.IsVsCodeExecutable(configured) Then Return Task.FromResult(ExternalEditor.NormalizeExecutablePath(configured))
        ' 探せなかった（想定外の例外）ときは、次に呼ばれたときに探し直す
        If _vsCodeSearch Is Nothing OrElse _vsCodeSearch.IsFaulted Then
            ' PATH にネットワークの場所があっても画面を止めないよう、ファイルの有無は UI スレッドの外で見る（決まった場所を先に見る）
            _vsCodeSearch = Task.Run(
                Function() ExternalEditor.FindVsCode(Function(path) IO.File.Exists(path), Function(name) Environment.GetEnvironmentVariable(name),
                                                     Function(text) Environment.ExpandEnvironmentVariables(text)))
            _vsCodeSearch.ContinueWith(
                Sub(search)
                    If search.IsFaulted Then
                        Log.Write(LogLevel.Warning, "VS Code を探せなかった", search.Exception.GetBaseException())
                    Else
                        Log.Write(LogLevel.Info, If(search.Result Is Nothing, "VS Code が見つからない（右クリックの「VS Code で開く」を出さない）", "VS Code を見つけた: " & search.Result))
                    End If
                End Sub, TaskScheduler.Default)
        End If
        Return _vsCodeSearch
    End Function

    ''' <summary>
    ''' 名前索引のスナップショットを、変わっていれば呼んだスレッドで保存する（終了時。M1-58。ログオフ・シャットダウンのときは同期で）。
    ''' 保存できなかったら記録して戻る（終了の途中なので、知らせない）。
    ''' </summary>
    Friend Shared Sub SaveIndex()
        Dim index As IndexService = _index
        If index Is Nothing Then Return
        Try
            index.SaveSnapshotIfChanged()
        Catch ex As Exception
            Log.Write(LogLevel.Error, "終了時に索引を保存する途中で想定外のエラー", ex)
        End Try
    End Sub

    ''' <summary>名前索引のスナップショットを、変わっていれば UI スレッドの外で保存する（最後のウィンドウが閉じたとき。M1-58）。</summary>
    Friend Shared Function SaveIndexAsync() As Task
        If _index Is Nothing Then Return Task.CompletedTask
        Return Task.Run(AddressOf SaveIndex)
    End Function

    ''' <summary>保存データを使っている印（04 §10、M2-00f）。持っている間は、ほかのプロセスが同じ保存データで起動しない。</summary>
    Private Shared _dataLock As Threading.Mutex

    ''' <summary>
    ''' 保存データを使う印を取る（<see cref="Initialize"/> の後、設定を読む前に UI スレッドで呼ぶ）。ほかのプロセス（版・ビルドの違う exe）が持っていれば
    ''' False。同じ exe の 2 つ目の起動は、単一インスタンスの仕組みで引数を渡して終わるので、ここには来ない。前のプロセスが異常終了して残した印は、
    ''' 取れたものとする。印そのものを作れない（同じ名前の別の種類のオブジェクト・権限など）ときは、記録して印なしで起動する（守りは付け足しの機能なので、
    ''' 起動を止めない）。
    ''' </summary>
    Friend Shared Function TryAcquireDataLock() As Boolean
        Dim mutex As Threading.Mutex
        Try
            mutex = New Threading.Mutex(False, _paths.DataLockName)
        Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is Threading.WaitHandleCannotBeOpenedException OrElse
                                   TypeOf ex Is IO.IOException OrElse TypeOf ex Is ArgumentException
            Log.Write(LogLevel.Warning, "保存データの印を作れないので、印なしで起動する", ex)
            Return True
        End Try
        Dim acquired As Boolean
        Try
            acquired = mutex.WaitOne(0)
        Catch ex As Threading.AbandonedMutexException
            Log.Write(LogLevel.Warning, "前のプロセスが保存データの印を残して終わっていた（異常終了）。印を引き継ぐ", ex)
            acquired = True
        End Try
        If Not acquired Then
            mutex.Dispose()
            Return False
        End If
        _dataLock = mutex
        Return True
    End Function

    ''' <summary>名前索引のサービスを止めてから、ログを書き終えて閉じる（スナップショットは、その前にホストが保存している）。</summary>
    Friend Shared Sub Shutdown()
        Threading.Volatile.Write(_shuttingDown, 1)
        ' 独自スタイルの見張りを止める（閉じる途中に届いた知らせで読み直さない。M4-74a）
        Try
            UserStyles.Shutdown()
        Catch ex As Exception
            Log.Write(LogLevel.Error, "独自スタイルの見張りを止める途中で想定外のエラー", ex)
        End Try
        ' 本文索引は、名前索引より先に止める（名前索引の変更の知らせを受けるのをやめる）
        Dim fullText As FullTextService = Threading.Interlocked.Exchange(_fullText, Nothing)
        If fullText IsNot Nothing Then
            Try
                fullText.Dispose()
            Catch ex As Exception
                Log.Write(LogLevel.Error, "本文索引のサービスを止める途中で想定外のエラー", ex)
            End Try
        End If
        Dim index As IndexService = Threading.Interlocked.Exchange(_index, Nothing)
        If index IsNot Nothing Then
            Try
                index.Dispose()
            Catch ex As Exception
                Log.Write(LogLevel.Error, "名前索引のサービスを止める途中で想定外のエラー", ex)
            End Try
        End If
        ' 保存データの印を放す（印を取ったスレッド〔UI スレッド〕で呼ぶ。放さずに終わっても、プロセスの終了で放される）
        Dim dataLock As Threading.Mutex = Threading.Interlocked.Exchange(_dataLock, Nothing)
        If dataLock IsNot Nothing Then
            Try
                dataLock.ReleaseMutex()
            Catch ex As ApplicationException
                ' ほかのスレッドから呼ばれた（バックグラウンドの未処理の例外での終了など）。プロセスの終了で放される
            End Try
            dataLock.Dispose()
        End If
        If _log IsNot Nothing Then _log.Dispose()
    End Sub

End Class
