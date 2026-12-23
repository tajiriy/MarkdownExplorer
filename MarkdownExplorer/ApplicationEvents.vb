Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Startup
Imports MarkdownExplorer.Core.Storage
Imports Microsoft.VisualBasic.ApplicationServices

Namespace My

    ''' <summary>
    ''' VB のアプリケーションフレームワークのイベント。
    ''' 単一インスタンス・終了の条件などの設定は Application.myapp にある（CLAUDE.md の Q14）。
    ''' </summary>
    Partial Friend Class MyApplication

        ''' <summary>
        ''' 視覚スタイルを、VB のアプリケーションフレームワークが最初のコントロールを作る前に有効にする（M4-369。07 §4 の 23。見張り: RepositoryGuardTests）。
        ''' WinForms（.NET Framework 4.8）は、最初の Control を作るときに「DPI の変化の知らせ（WM_DPICHANGED）を処理するか」の旗を決め、そのとき視覚スタイルが有効なことを条件にする。
        ''' フレームワークは、コンストラクタの中で（Application.EnableVisualStyles より前に）内部のコントロールを 1 つ作るので、何もしなければ旗は必ず落ちて、
        ''' 拡大率の違うモニターへ開いた・移した窓の中身が、元のモニターの拡大率のまま出る。この共有コンストラクタは、MyApplication のコンストラクタより前に走る。
        ''' Application.myapp の EnableVisualStyles は、フレームワークが後で呼ぶだけで、間に合わない。この呼び出しを消さないこと。
        ''' </summary>
        Shared Sub New()
            System.Windows.Forms.Application.EnableVisualStyles()
        End Sub

        ''' <summary>
        ''' 診断のコマンド（先頭の引数が <c>--diag-</c> で始まる起動）は、単一インスタンスの判定を通さない（起動中の同じ見分けのアプリへ引数を渡さず、このプロセスで測って終わる。
        ''' 04 §10。M4-378）。フレームワークが作る <c>Main</c> は <c>My.Application.Run(args)</c> を呼ぶので、同じ名前の <c>Run</c> を置いて受ける
        ''' （基底の <c>Run</c> は上書きできないので <c>Shadows</c>）。診断のコマンドかは BCL だけで見る（Core を読む前なので、ここで Core の型を使わない）。
        ''' 見張り: SingleInstanceIdentityTests。
        ''' </summary>
        Friend Shadows Sub Run(commandLine As String())
            If UpdateMark.IsDiagnosticsLaunch(commandLine) Then IsSingleInstance = False
            MyBase.Run(commandLine)
        End Sub

        ''' <summary>常に非表示のホスト（メインフォーム。04 §10）。見えるウィンドウを開くときに使う（M1-24）。</summary>
        Friend ReadOnly Property Host As HostForm
            Get
                Return TryCast(MainForm, HostForm)
            End Get
        End Property

        ''' <summary>
        ''' 単一インスタンスの判定の後（診断のコマンドの起動には判定がない。上の <c>Run</c>）・<c>Startup</c> の前（Core を読む前）。更新用の exe が置き換えている間（更新中の印が持たれている）なら、起動の引数を残して
        ''' 何も開かずに終わる（02 §11.3 の 9。04 §10.1。M4-66）。このメソッドでは Core の型を使わない（使うと、置き換えの途中の DLL を読んでしまう）。
        ''' </summary>
        Protected Overrides Function OnInitialize(commandLineArgs As ObjectModel.ReadOnlyCollection(Of String)) As Boolean
            ' 置き換えの途中で止まった後なら、最初に知らせる（新旧の混ざった本体が最初のウィンドウまで起動できなくても届くように、ほかの処理より先に。
            ' 更新中は印が持たれているので、知らせず、下の見送りになる。診断のコマンドでは出さない）。B-UP-02。M4-332
            UpdateMark.NoticeInterruptedUpdate(commandLineArgs)
            Dim deferred As Boolean = UpdateMark.ShouldDefer(commandLineArgs)
#If DEBUG Then
            ' 上の 2 つを呼んだ後に記録する（この 2 つが Core を読んでしまう変更を見つけられるように）
            RecordInitialAssemblies()
#End If
            If deferred Then Return False
            Return MyBase.OnInitialize(commandLineArgs)
        End Function

#If DEBUG Then
        ''' <summary>
        ''' 動作確認用（Debug ビルドだけ）: 環境変数 MDEXPLORER_DEBUG_INIT_ASSEMBLIES（ファイルのパス）があれば、<c>OnInitialize</c> の時点で読んでいるアセンブリの名前を
        ''' 書く（Core を読んでいないことを確かめる。技術検証 T10 の残り。M4-66）。
        ''' </summary>
        Private Shared Sub RecordInitialAssemblies()
            Dim target As String = Environment.GetEnvironmentVariable("MDEXPLORER_DEBUG_INIT_ASSEMBLIES")
            If String.IsNullOrEmpty(target) Then Return
            Try
                IO.File.WriteAllLines(target, AppDomain.CurrentDomain.GetAssemblies().Select(Function(assembly) assembly.GetName().Name).OrderBy(Function(name) name))
            Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                ' 動作確認用。書けなければ何もしない
            End Try
        End Sub
#End If

        Private Sub MyApplication_Startup(sender As Object, e As StartupEventArgs) Handles Me.Startup
            ' 診断用のコマンド（初回フルスキャンの測定 M1-83a、名前索引のメモリの測定 M1-83b）なら、アプリの保存先を使わずに測って終わる
            If ScanDiagnostics.TryRun(e.CommandLine) OrElse MemoryDiagnostics.TryRun(e.CommandLine) Then
                e.Cancel = True
                Return
            End If
            ' 知らない診断のコマンド（先頭が --diag- で、上のどちらも受けなかった）は、何も開かずに終わる。診断のコマンドの起動は単一インスタンスの判定を外してあるので
            ' （上の Run）、ふつうのアプリとして動かさない（保存データ・ログ・保存データの印・JIT の記録に触れず、メッセージも出さない。M4-378）
            If UpdateMark.IsDiagnosticsLaunch(e.CommandLine) Then
                e.Cancel = True
                Return
            End If
            ' バックグラウンドのスレッドと Task の未処理の例外も記録する（UI スレッドの分は UnhandledException で受ける）
            AddHandler AppDomain.CurrentDomain.UnhandledException, AddressOf OnBackgroundUnhandledException
            AddHandler TaskScheduler.UnobservedTaskException, AddressOf OnUnobservedTaskException

            AppServices.Initialize(DataPaths())
            AppServices.Log.Write(LogLevel.Info, String.Format("起動: バージョン {0}、{1}、引数「{2}」",
                                                              Info.Version, If(Environment.Is64BitProcess, "64bit", "32bit"), String.Join(" ", e.CommandLine)))
            WatchGacAssemblies()
            ' 版・ビルドの違う exe が同じ保存データを使っていたら、起動しない（設定と索引を上書きし合わないように。04 §10、M2-00f）。
            ' 起動の JIT の記録（保存先の jit\）は、印を取った後で始める（止まる起動の短い記録で、使っている側の記録を上書きしない。M4-197 のレビュー）
            If Not AppServices.TryAcquireDataLock() Then
                AppServices.Log.Write(LogLevel.Warning, "別の MarkdownExplorer が同じ保存データを使っているので、起動をやめた: " & AppServices.Paths.Root)
                MessageBox.Show("別の MarkdownExplorer（版やビルドが違うもの）が起動中です。そちらを終了してから起動してください。" & vbCrLf & vbCrLf &
                                "保存データ: " & AppServices.Paths.Root, "MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Information)
                ' 起動をやめると Shutdown のイベントが起きないので、ここでログを閉じる（書きかけの行を残さない）
                AppServices.Shutdown()
                e.Cancel = True
                Return
            End If
            StartJitProfile(e.CommandLine)
            AppServices.LoadSettings(AddressOf AskUseSettingsBackup, AddressOf NotifySettings)
            ' 起動の引数（02 §9。M2-56）。相対パスは、この起動の今のフォルダで解く
            Dim launch As LaunchRequest = LaunchArguments.Parse(e.CommandLine, Environment.CurrentDirectory, AppServices.Settings.General.MarkdownExtensions)
            AppServices.StartupLaunch = launch
            ' 今のフォルダを、引数の解釈が済んだ今、exe のフォルダへ替える。関連付けで起動すると、今のフォルダは文書のフォルダで、使用中になって名前の変更・
            ' 削除・取り外しが失敗し、名前だけで読まれる DLL の探し先にもなる（S-07。2 つ目の起動の相対パスは元から開かない）
            LeaveStartupDirectory()
            ' Markdown からビューワだけを開くなら、ビューワを最速で出す。WebView2 の環境をフォームより先に作り始め、名前索引の読み込みは、クイックオープンか
            ' エクスプローラウィンドウを開くまで遅らせる（04 §10、M2-57）
            Dim viewerOnly As Boolean = launch.Kind = LaunchTargetKind.Markdown
            If viewerOnly Then
                AppServices.MeasureFirstDocument()
                WebViewEnvironment.Prepare()
            End If
            ' 名前索引は、裏で読み込み・確認・スキャンを進める（最初のウィンドウを待たせない。04 §4、M1-57）
            AppServices.StartIndex(deferLoading:=viewerOnly)
            ' クイックアクセスのデータベースも、裏で開いて整合性を確かめる（04 §11、M1-73a）
            AppServices.StartQuickAccess()
#If DEBUG Then
            StartDebugFault()
#End If
        End Sub

        ''' <summary>プロセスの今のフォルダを exe のフォルダへ替える（替えられなくても起動は続ける）。</summary>
        Private Shared Sub LeaveStartupDirectory()
            Try
                Environment.CurrentDirectory = AppDomain.CurrentDomain.BaseDirectory
            Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException OrElse TypeOf ex Is Security.SecurityException
                AppServices.Log.Write(LogLevel.Warning, "今のフォルダを exe のフォルダへ替えられなかった", ex)
            End Try
        End Sub

        ''' <summary>
        ''' 起動の JIT を、前回の同じ起動のしかたの記録をもとに、裏のスレッドで先に行う（.NET Framework の Multicore JIT。Markdown の最初の変換の JIT が、
        ''' .md からのビューワ起動の時間の多くを占めるため。04 §10、M2-57）。記録は保存データの <c>jit\</c> に、ビューワ・エクスプローラで分けて置く
        ''' （どちらで起動するかは、設定を読む前なので、既定の Markdown の拡張子で見分ける。設定で足した拡張子では、エクスプローラの記録を使う）。2 つ目の起動は、
        ''' ここに来ない。診断用のコマンド（<c>--diag-</c>）を含む起動は記録しない（短い起動の記録で、普段の起動の記録を上書きしない）。
        ''' 使えなくても起動が少し遅くなるだけなので、記録して続ける。
        ''' </summary>
        Private Shared Sub StartJitProfile(arguments As IEnumerable(Of String))
            Try
                Dim folder As String = AppServices.Paths.JitProfileFolder
                IO.Directory.CreateDirectory(folder)
                Dim launch As LaunchRequest = LaunchArguments.Parse(arguments, Environment.CurrentDirectory, New Core.Settings.AppSettings().General.MarkdownExtensions)
                If launch.IsDiagnostics Then Return
                Global.System.Runtime.ProfileOptimization.SetProfileRoot(folder)
                Global.System.Runtime.ProfileOptimization.StartProfile(If(launch.Kind = LaunchTargetKind.Markdown, "viewer.jitprofile", "explorer.jitprofile"))
            Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is NotSupportedException
                AppServices.Log.Write(LogLevel.Warning, "起動の JIT の記録を使えない（起動が少し遅くなるだけ）", ex)
            End Try
        End Sub

        ''' <summary>同梱した DLL の名前（拡張子なし。大文字小文字を区別しない）。作った後は読むだけ（別のスレッドのアセンブリの読み込みからも読む）。</summary>
        Private Shared _bundledAssemblies As HashSet(Of String)

        ''' <summary>
        ''' 同梱した DLL と同じ名前のアセンブリを GAC から読んだら記録する（07 §1 の 302）。.NET Framework は厳密な名前のアセンブリを GAC から先に探すので、
        ''' 同じバージョン番号のものが GAC にあると、同梱の DLL の代わりにそちらを使う（Newtonsoft.Json は 13.x のどれもが 13.0.0.0）。中身の版が違うと
        ''' MissingMethodException などで動かない所が出るので、そのときの手がかりにする。もう読んだものも、これから読むものも見る。
        ''' </summary>
        Private Shared Sub WatchGacAssemblies()
            Dim bundled As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            Try
                For Each path As String In IO.Directory.EnumerateFiles(AppDomain.CurrentDomain.BaseDirectory, "*.dll")
                    bundled.Add(IO.Path.GetFileNameWithoutExtension(path))
                Next
            Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                AppServices.Log.Write(LogLevel.Warning, "同梱の DLL の一覧を読めなかった（GAC から読んだものを記録しない）", ex)
                Return
            End Try
            _bundledAssemblies = bundled
            AddHandler AppDomain.CurrentDomain.AssemblyLoad, AddressOf OnAssemblyLoad
            For Each loaded As Reflection.Assembly In AppDomain.CurrentDomain.GetAssemblies()
                NoteGacAssembly(loaded)
            Next
        End Sub

        Private Shared Sub OnAssemblyLoad(sender As Object, e As AssemblyLoadEventArgs)
            NoteGacAssembly(e.LoadedAssembly)
        End Sub

        ''' <summary>
        ''' GAC から読んだ、同梱の DLL と同じ名前のアセンブリなら記録する。アセンブリの読み込み（AssemblyLoad。どのスレッドからも来る）の中で呼ばれるので、
        ''' 例外は呼び出し元に返さず、記録して続ける（診断のためだけの記録で、読み込みを失敗させない）。
        ''' </summary>
        Private Shared Sub NoteGacAssembly(loaded As Reflection.Assembly)
            Try
                If Not loaded.GlobalAssemblyCache Then Return
                Dim name As Reflection.AssemblyName = loaded.GetName()
                If Not _bundledAssemblies.Contains(name.Name) Then Return
                AppServices.Log.Write(LogLevel.Info, String.Format("同梱の {0}.dll ではなく、GAC のもの（{1}、ファイルの版 {2}）を使う: {3}",
                                                                  name.Name, name.Version, FileVersionInfo.GetVersionInfo(loaded.Location).FileVersion, loaded.Location))
            Catch ex As Exception
                AppServices.Log.Write(LogLevel.Warning, "GAC から読んだアセンブリかを確かめられなかった: " & loaded.FullName, ex)
            End Try
        End Sub

        ''' <summary>
        ''' 2 つ目の起動（M1-08b・M2-55）。2 つ目のプロセスは引数を渡してすぐに終わる。隠しのホストを前面に出そうとしないようにし、引数に従って
        ''' ホストが見えるウィンドウを開く・前面に出す（02 §1・§9）。
        ''' </summary>
        Private Sub MyApplication_StartupNextInstance(sender As Object, e As StartupNextInstanceEventArgs) Handles Me.StartupNextInstance
            e.BringToForeground = False
            AppServices.Log.Write(LogLevel.Info, "2 つ目の起動を受け取った: 引数「" & String.Join(" ", e.CommandLine) & "」")
            Dim host As HostForm = TryCast(MainForm, HostForm)
            If host Is Nothing OrElse host.IsDisposed Then
                ' ホストを作る前・閉じた後（終える途中）。受け取った引数は開けない
                AppServices.Log.Write(LogLevel.Warning, "2 つ目の起動の引数を開けなかった（ホストがない）")
                Return
            End If
            host.HandleNextInstance(e.CommandLine)
        End Sub

        Private Sub MyApplication_Shutdown(sender As Object, e As EventArgs) Handles Me.Shutdown
            AppServices.Log.Write(LogLevel.Info, "終了")
            AppServices.Shutdown()
        End Sub

        ''' <summary>
        ''' UI スレッドの未処理の例外（M1-06。04 §12）。ログに残して知らせ、アプリは続ける（作業中のウィンドウを失わないため）。
        ''' このイベントは、デバッガーが付いていないときだけ起きる。
        ''' </summary>
        Private Sub MyApplication_UnhandledException(sender As Object, e As UnhandledExceptionEventArgs) Handles Me.UnhandledException
            AppServices.Log.Write(LogLevel.Error, "UI スレッドの未処理の例外", e.Exception)
            e.ExitApplication = False
            ShowError(e.Exception, False)
        End Sub

        ''' <summary>バックグラウンドのスレッドの未処理の例外。.NET はこの後プロセスを終えるので、ログを書き終えてから知らせる。</summary>
        Private Sub OnBackgroundUnhandledException(sender As Object, e As System.UnhandledExceptionEventArgs)
            Dim exception As Exception = TryCast(e.ExceptionObject, Exception)
            ' Exception でないもの（ほかの言語からの throw）も、中身が分かるように書く
            Dim description As String = If(exception Is Nothing AndAlso e.ExceptionObject IsNot Nothing, "：" & e.ExceptionObject.ToString(), "")
            AppServices.Log.Write(LogLevel.Error, "バックグラウンドの未処理の例外（終了する: " & e.IsTerminating.ToString() & "）" & description, exception)
            If e.IsTerminating Then AppServices.Shutdown()
            If exception IsNot Nothing Then ShowError(exception, e.IsTerminating)
        End Sub

        ''' <summary>待たれなかった Task の例外。プロセスは終えずに、記録だけする（GC のときに届くので、利用者には知らせない）。</summary>
        Private Sub OnUnobservedTaskException(sender As Object, e As UnobservedTaskExceptionEventArgs)
            AppServices.Log.Write(LogLevel.Error, "待たれなかった Task の例外", e.Exception)
            e.SetObserved()
        End Sub

        ''' <summary>設定のファイルが壊れていたとき、前回正常に読めた設定（.bak）で起動するかを確かめる（04 §11）。</summary>
        Private Shared Function AskUseSettingsBackup(result As Core.Settings.SettingsLoadResult) As Boolean
            Dim answer As DialogResult = MessageBox.Show(
                "設定のファイルが壊れていました。前回正常に読めた設定で起動しますか？" & vbCrLf & vbCrLf &
                "［いいえ］を選ぶと、既定の設定で起動します。壊れたファイルは次の名前で残しています。" & vbCrLf & result.BrokenCopyPath,
                "MarkdownExplorer", MessageBoxButtons.YesNo, MessageBoxIcon.Warning)
            Return answer = DialogResult.Yes
        End Function

        Private Shared Sub NotifySettings(message As String)
            MessageBox.Show(message, "MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        End Sub

        ''' <summary>エラーのダイアログを出している間は 1（同じ例外がくり返し起きても、ダイアログを重ねて出さない。ログには毎回残す）。</summary>
        Private Shared _showingError As Integer

        Private Shared Sub ShowError(exception As Exception, willExit As Boolean)
            If Threading.Interlocked.Exchange(_showingError, 1) <> 0 Then Return
            Try
                Dim logFolder As String = If(AppServices.Paths Is Nothing, Nothing, AppServices.Paths.LogsFolder)
                MessageBox.Show(ErrorReport.UserMessage(exception, willExit, logFolder), "MarkdownExplorer",
                                MessageBoxButtons.OK, MessageBoxIcon.Error)
            Finally
                Threading.Interlocked.Exchange(_showingError, 0)
            End Try
        End Sub

#If DEBUG Then
        ''' <summary>
        ''' 動作確認用（Debug ビルドだけ）: 環境変数 MDEXPLORER_DEBUG_FAULT が ui なら UI スレッドで、thread ならバックグラウンドのスレッドで、
        ''' 起動の 1 秒後に例外を起こす（M1-06 の「例外を起こして確認」）。
        ''' </summary>
        Private Shared Sub StartDebugFault()
            Dim fault As String = Environment.GetEnvironmentVariable("MDEXPLORER_DEBUG_FAULT")
            If String.IsNullOrEmpty(fault) Then Return
            Dim timer As New Timer With {.Interval = 1000}
            AddHandler timer.Tick,
                Sub()
                    timer.Stop()
                    timer.Dispose()
                    If fault = "thread" Then
                        Dim worker As New Threading.Thread(Sub() Throw New InvalidOperationException("動作確認用の例外（バックグラウンド）"))
                        worker.Start()
                    Else
                        Throw New InvalidOperationException("動作確認用の例外（UI スレッド）")
                    End If
                End Sub
            timer.Start()
        End Sub
#End If

        ''' <summary>
        ''' 保存データの置き場所（04 §11）。動作確認用（Debug ビルドだけ）: 環境変数 MDEXPLORER_DEBUG_DATA_DIR（絶対パス）があれば、そこを根にする
        ''' （利用者が使っている %LOCALAPPDATA%\MarkdownExplorer の設定・索引・利用の記録を、動作確認で書き換えないように。M4-00）。
        ''' </summary>
        Private Shared Function DataPaths() As AppDataPaths
#If DEBUG Then
            Dim debugRoot As String = Environment.GetEnvironmentVariable("MDEXPLORER_DEBUG_DATA_DIR")
            If Not String.IsNullOrEmpty(debugRoot) Then Return New AppDataPaths(debugRoot)
#End If
            Return AppDataPaths.CreateDefault()
        End Function

    End Class

End Namespace
