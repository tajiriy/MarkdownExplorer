Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウのショートカット（.lnk）の作成（02 §5.4、07 §1 の 359・360。M4-113〜M4-115）: 項目の右クリックの「ショートカットの作成」と、
' 空いた所の右クリックの「新規作成 ▸ ショートカット」（OS のウィザード）と、パンくずの階層を一覧に落としたとき。作るのは Platform の ShortcutCreator（STA の作業スレッド）。XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>OS のシャットダウン・ログオフで、作っている項目を終えるのを待つ時間の上限（02 §5.4）。</summary>
    Private Shared ReadOnly ShortcutShutdownWait As TimeSpan = TimeSpan.FromSeconds(5)

    ''' <summary>ショートカットを作っている間の取り消し（ウィンドウを閉じるとき。作っていなければ Nothing）。</summary>
    Private _shortcutCancellation As CancellationTokenSource

    ''' <summary>ショートカットを作っている作業（STA の作業スレッド。シャットダウンで待つ。作っていなければ Nothing）。</summary>
    Private _shortcutWork As Task

    ''' <summary>ショートカットを作っている間に閉じようとしたので、作っている項目を終えたら閉じ直す。</summary>
    Private _closeAfterShortcuts As Boolean

    ''' <summary>
    ''' 選んでいる項目のショートカットを、項目のあるフォルダに作る（右クリックの「ショートカットの作成」。02 §5.4。M4-113）。親フォルダがすべて同じ選択だけ
    ''' （「ZIP ファイルに圧縮する」と同じ。メニューもその選択でだけ出す）。zip の中では作らない。
    ''' </summary>
    Private Sub CreateShortcutsForSelection()
        If IsDisposed Then Return
        If InZipView OrElse ZipResultsSelected Then
            MessageLabel.Text = ZipUnavailableNotice
            Return
        End If
        Dim paths As List(Of String) = SelectedItemsForOperation()
        Dim items As List(Of Tuple(Of String, Boolean)) = If(ItemList.SelectedIndices.Count = 0, New List(Of Tuple(Of String, Boolean))(), SelectedItemsForPin())
        If Not IsSameParentSelection(paths, items.Select(Function(item) item.Item1).ToList()) Then
            MessageLabel.Text = "ショートカットを作れるのは、同じフォルダの項目だけです"
            Return
        End If
        CreateShortcuts(items.Select(Function(item) New ShortcutSource(item.Item1, item.Item2)).ToList(), FolderPath.GetParent(paths(0)), offerDesktop:=True)
    End Sub

    ''' <summary>
    ''' 一覧の上をドラッグしている（02 §5.4。M4-115）。アプリのパンくずの階層のドラッグだけを、リンクとして受ける（一覧のどこでも。フォルダの行の上でも、
    ''' 表示中のフォルダに作る）。一覧の項目のドラッグ・ほかのアプリからのドラッグは受けない（今までどおり）。
    ''' </summary>
    Private Sub ItemList_ShortcutDragOver(sender As Object, e As DragEventArgs) Handles ItemList.DragEnter, ItemList.DragOver
        e.Effect = If(BreadcrumbDropFolder(e) IsNot Nothing, DragDropEffects.Link, DragDropEffects.None)
    End Sub

    ''' <summary>
    ''' 一覧にパンくずの階層を落とした（02 §5.4。M4-115）。その階層のフォルダのショートカットを、表示中のフォルダに作る（ドラッグを終えてから。項目の
    ''' 「ショートカットの作成」と同じ処理。書けなくてもデスクトップには回さない。07 §1 の 360）。
    ''' </summary>
    Private Sub ItemList_ShortcutDragDrop(sender As Object, e As DragEventArgs) Handles ItemList.DragDrop
        Dim path As String = _draggingBreadcrumbPath
        Dim folder As String = BreadcrumbDropFolder(e)
        If path Is Nothing OrElse folder Is Nothing Then Return
        ' DoDragDrop の中（ドラッグの元のボタンのイベントの中）で作り始めない
        BeginInvoke(New MethodInvoker(Sub() CreateShortcuts(New List(Of ShortcutSource) From {New ShortcutSource(path, isFolder:=True)}, folder, offerDesktop:=False)))
    End Sub

    ''' <summary>
    ''' 一覧に落とすとショートカットを作るフォルダ（表示中のフォルダ。M4-115）。アプリのパンくずの階層のドラッグでない・リンクを許さない・検索結果・候補の表示・
    ''' zip の中・名前の編集中・ファイル操作の途中・フォルダを表示していないときは Nothing（受けない。落とせない印を出す）。
    ''' </summary>
    Private Function BreadcrumbDropFolder(e As DragEventArgs) As String
        If _draggingBreadcrumbPath Is Nothing OrElse (e.AllowedEffect And DragDropEffects.Link) = 0 Then Return Nothing
        If IsDisposed OrElse Not IsHandleCreated OrElse IsShowingResults OrElse InZipView OrElse IsRenaming() OrElse FileOperationBusy() Then Return Nothing
        Return FolderPath.Normalize(CurrentFolder)
    End Function

    ''' <summary>
    ''' sources のショートカットを、フォルダ folder に作る（02 §5.4。M4-113・M4-115）。作る前に場所を確かめ（場所ごとの関所を通して UI スレッドの外で。
    ''' 未接続・見つからない・応答しないときは作らない）、作っている間はファイル操作をしている間と同じに扱う。folder に書けなければ（アクセス拒否・書き込みを
    ''' 禁じたメディア）、offerDesktop なら、デスクトップに作るかを 1 回だけ確かめる（項目のメニュー。標準エクスプローラと同じ。既定は「はい」。デスクトップにも
    ''' 場所の確かめを当てる）。offerDesktop でなければ（パンくずを一覧に落としたとき。落とした場所を利用者が選んでいる）、確かめずに知らせる。作り終えたら
    ''' 索引に反映し、知らせ、同じフォルダを表示していれば作ったショートカットを選ぶ（名前の編集は始めない。07 §1 の 359）。作っている間に閉じようとしたら、
    ''' 作っている項目を終えてから（残りは作らずに）閉じ直す。
    ''' </summary>
    Private Async Sub CreateShortcuts(sources As List(Of ShortcutSource), folder As String, offerDesktop As Boolean)
        If IsDisposed OrElse sources.Count = 0 Then Return
        If FileOperationBusy() Then
            MessageLabel.Text = "ほかのファイル操作の途中なので、ショートカットを作りませんでした"
            Return
        End If
        Dim target As String = folder
        Dim onDesktop As Boolean = False
        Dim declined As Boolean = False
        Dim closing As Boolean = False
        Dim result As ShortcutCreation = Nothing
        Dim cancellation As New CancellationTokenSource()
        _shortcutCancellation = cancellation
        _fileOperationRunning = True
        MessageLabel.Text = "ショートカットを作っています…"
        Try
            If Not Await CheckShortcutFolderAsync(folder, cancellation.Token) Then Return
            ' OS の長いパスの設定（作れない長さかの判断。01 §7.3）は、レジストリを読むので UI スレッドの外で
            Dim longPathsEnabled As Boolean = Await Task.Run(Function() LongPathSetting.IsEnabled())
            result = Await RunShortcutWorkAsync(sources, folder, longPathsEnabled, cancellation.Token)
            If result.FolderDenied AndAlso Not offerDesktop Then
                ' パンくずを一覧に落とした。デスクトップには回さずに知らせる（07 §1 の 360）
                AppServices.Log.Write(LogLevel.Info, "ショートカットを作れないフォルダに落とされた: " & folder, result.Failure)
                If Not IsDisposed AndAlso Not cancellation.IsCancellationRequested Then
                    MessageLabel.Text = "ここにはショートカットを作れません（" &
                                        If(TypeOf result.Failure Is UnauthorizedAccessException, "アクセスが拒否されました", "書き込みが禁止されています") & "）"
                End If
                result = Nothing
            ElseIf result.FolderDenied AndAlso Not cancellation.IsCancellationRequested AndAlso Not IsDisposed Then
                ' 書けないフォルダ（Program Files・ドライブの直下など）。標準エクスプローラと同じく、デスクトップに作るかを確かめる（親が同じなので 1 回だけ）
                AppServices.Log.Write(LogLevel.Info, "ショートカットを作れないフォルダなので、デスクトップに作るかを確かめる: " & folder, result.Failure)
                Dim answer As DialogResult = MessageBox.Show(Me, "ここにはショートカットを作れません。" & vbCrLf & vbCrLf & "デスクトップに作りますか？", "ショートカットの作成",
                                                             MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1)
                If answer <> DialogResult.Yes OrElse IsDisposed OrElse cancellation.IsCancellationRequested Then
                    declined = True
                Else
                    target = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
                    onDesktop = True
                    If String.IsNullOrEmpty(target) Then
                        MessageLabel.Text = "デスクトップのフォルダが見つかりません"
                        result = Nothing
                        Return
                    End If
                    MessageLabel.Text = "ショートカットを作っています…"
                    ' デスクトップも、フォルダのリダイレクトで共有にあることがあるので確かめる
                    If Not Await CheckShortcutFolderAsync(target, cancellation.Token) Then
                        result = Nothing
                        Return
                    End If
                    result = Await RunShortcutWorkAsync(sources, target, longPathsEnabled, cancellation.Token)
                End If
            End If
        Catch ex As OperationCanceledException
            ' 場所を確かめている間に閉じようとした（何も作っていない）
            AppServices.Log.Write(LogLevel.Info, "閉じるので、ショートカットを作るのをやめた: " & folder)
        Catch ex As Exception
            ' 想定外（想定内の失敗は結果に入る）。記録して知らせる（Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ショートカットを作る途中で想定外のエラー: " & folder, ex)
            If Not IsDisposed Then MessageLabel.Text = "ショートカットを作れませんでした（ログを確認してください）"
        Finally
            closing = cancellation.IsCancellationRequested
            _shortcutCancellation = Nothing
            cancellation.Dispose()
            _fileOperationRunning = False
            If _closeAfterShortcuts AndAlso Not IsDisposed Then
                _closeAfterShortcuts = False
                BeginInvoke(New MethodInvoker(AddressOf Close))
            End If
        End Try
        If result Is Nothing Then Return
        Try
            ReportShortcuts(result, target, onDesktop, declined, closing)
        Catch ex As Exception
            ' 知らせ・読み直しの失敗（作ったものはディスクにある。記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ショートカットを作った後の知らせ・読み直しで想定外のエラー: " & target, ex)
            If Not IsDisposed Then MessageLabel.Text = "ショートカットを作った後に一覧を新しくできませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>
    ''' ショートカットを作る前に、フォルダ folder に届くかを確かめる（場所ごとの関所を通して UI スレッドの外で）。届かなければ知らせて False。確かめている間に
    ''' token が取り消されたら（閉じるとき）、待たずに <see cref="OperationCanceledException"/>。
    ''' </summary>
    Private Async Function CheckShortcutFolderAsync(folder As String, token As CancellationToken) As Task(Of Boolean)
        Dim status As LocationStatus = (Await WaitOrCancelAsync(AppServices.Locations.CheckAsync(folder, LocationProbe.OpenTimeout, readInsideUnavailableRoot:=True), token)).Status
        If IsDisposed Then Return False
        If status = LocationStatus.Missing Then
            MessageLabel.Text = "フォルダが見つかりません: " & folder
            Return False
        ElseIf status <> LocationStatus.Available Then
            MessageLabel.Text = "場所にアクセスできません（未接続）: " & folder
            Return False
        End If
        Return True
    End Function

    ''' <summary>ショートカットを作る作業を始めて待つ（シャットダウンで待てるように、作業を覚えておく）。</summary>
    Private Async Function RunShortcutWorkAsync(sources As List(Of ShortcutSource), folder As String, longPathsEnabled As Boolean,
                                                token As CancellationToken) As Task(Of ShortcutCreation)
        Dim work As Task(Of ShortcutCreation) = ShortcutCreator.CreateAsync(sources, folder, longPathsEnabled, AppServices.Log, token)
        _shortcutWork = work
        Try
            Return Await work
        Finally
            _shortcutWork = Nothing
        End Try
    End Function

    ''' <summary>
    ''' ショートカットを作った結果を、索引に反映して知らせる（02 §5.4。M4-113）。target は作ったフォルダ、onDesktop はデスクトップに回したか、declined は
    ''' デスクトップに回すかで「いいえ」を選んだか、closing は閉じるので取り消したか（知らせず、選ばない）。同じフォルダを表示していれば（検索結果・候補の
    ''' 表示・デスクトップに作ったときを除く）、読み直して作ったショートカットをすべて選ぶ。
    ''' </summary>
    Private Sub ReportShortcuts(result As ShortcutCreation, target As String, onDesktop As Boolean, declined As Boolean, closing As Boolean)
        ' ウィンドウを閉じていても、作ったものは索引に反映する（監視していないルートでも。02 §2.5）
        If result.Created.Count > 0 Then
            ReflectInIndex({target})
            AppServices.Log.Write(LogLevel.Info, "ショートカットを作った: " & String.Join(", ", result.Created))
        End If
        If result.Canceled Then AppServices.Log.Write(LogLevel.Info, "閉じるので、残りのショートカットは作らなかった: " & target)
        If result.Failure IsNot Nothing AndAlso Not declined Then
            AppServices.Log.Write(LogLevel.Warning, "ショートカットを作れなかった: " & result.FailedSource.Path & " → " & target, result.Failure)
        End If
        If IsDisposed OrElse closing Then Return
        Dim place As String = If(onDesktop, "デスクトップに", "")
        If declined Then
            MessageLabel.Text = "ショートカットを作りませんでした"
            Return
        ElseIf result.Failure IsNot Nothing Then
            Dim source As String = result.FailedSource.Path
            Dim reason As String
            If TypeOf result.Failure Is ShortcutNameException Then
                reason = result.Failure.Message
            ElseIf TypeOf result.Failure Is IO.FileNotFoundException OrElse TypeOf result.Failure Is IO.DirectoryNotFoundException Then
                ' 一覧を出した後に消された項目・索引の古い行（索引は直さない。開く操作ではないので。02 §5.4）
                reason = "見つかりません"
            Else
                reason = If(ShellPathLimit.Describe(result.Failure, {source, target}), result.Failure.Message)
            End If
            Dim done As String = If(result.Created.Count = 0, "", "。" & result.Created.Count.ToString("N0", Globalization.CultureInfo.CurrentCulture) & " 個は作りました")
            MessageLabel.Text = "「" & ItemsText(New List(Of String) From {source}) & "」のショートカットを" & place & "作れませんでした（" & reason & "）" & done
        ElseIf result.Created.Count > 0 Then
            MessageLabel.Text = place & If(result.Created.Count = 1, "「" & IO.Path.GetFileName(result.Created(0)) & "」",
                                           result.Created.Count.ToString("N0", Globalization.CultureInfo.CurrentCulture) & " 個のショートカット") & "を作りました"
        End If
        ' 同じフォルダを表示していれば、読み直して選ぶ（名前の編集は始めない。監視していても、知らせを待たずに読み直す）
        If result.Created.Count = 0 OrElse onDesktop OrElse IsShowingResults OrElse InZipView OrElse
           Not String.Equals(CurrentFolder, target, StringComparison.OrdinalIgnoreCase) Then Return
        _selectAfterReload = New ReloadSelection(target, result.Created.Select(Function(path) IO.Path.GetFileName(path)).ToList(), rename:=False)
        ItemList.Focus()
        LoadFolder(target, -1, Nothing, refresh:=True)
    End Sub

    ''' <summary>
    ''' 空いた所の右クリックの「新規作成 ▸ ショートカット」（02 §5.4。M4-114）: 表示中のフォルダに置くファイル（「新しいショートカット.lnk」）を作り、OS の
    ''' 「ショートカットの作成」ウィザードを出す。置く前に場所を確かめる（置いている間は、ファイル操作をしている間と同じに扱う）。ウィザードを出している間もアプリは
    ''' 使える。ウィザードが閉じたら、置いたフォルダを索引に反映し、このウィンドウがそのフォルダを表示していて監視していなければ読み直す（ウィンドウを閉じても
    ''' 待って片付ける。作ったショートカットは選ばない）。検索結果・候補の表示・zip の中では作らない。
    ''' </summary>
    Private Async Sub CreateShortcutWithWizard()
        If IsDisposed Then Return
        If FileOperationBusy() Then
            MessageLabel.Text = "ほかのファイル操作の途中なので、ショートカットを作りませんでした"
            Return
        End If
        Dim folder As String = FolderPath.Normalize(CurrentFolder)
        If IsShowingResults OrElse InZipView OrElse folder Is Nothing Then
            MessageLabel.Text = "ここにはショートカットを作れません"
            Return
        End If
        Dim wizard As ShortcutWizard = Nothing
        _fileOperationRunning = True
        Try
            Dim status As LocationStatus = (Await AppServices.Locations.CheckAsync(folder, LocationProbe.OpenTimeout, readInsideUnavailableRoot:=True)).Status
            If IsDisposed Then Return
            If status = LocationStatus.Missing Then
                MessageLabel.Text = "フォルダが見つかりません: " & folder
                Return
            ElseIf status <> LocationStatus.Available Then
                MessageLabel.Text = "場所にアクセスできません（未接続）: " & folder
                Return
            End If
            wizard = Await ShortcutCreator.StartWizardAsync(folder, AppServices.Log)
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ComponentModel.Win32Exception OrElse
                                   TypeOf ex Is InvalidOperationException
            ' 置けない（読み取り専用・アクセス拒否・未接続・名前を決められない）・ウィザードを起こせない（デスクトップには回さない。02 §5.4）
            AppServices.Log.Write(LogLevel.Warning, "ショートカットのウィザードを出せなかった: " & folder, ex)
            If Not IsDisposed Then MessageLabel.Text = "ショートカットのウィザードを出せませんでした（" & If(ShellPathLimit.Describe(ex, {folder}), ex.Message) & "）"
            Return
        Catch ex As Exception
            ' 想定外。記録して知らせる（Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ショートカットのウィザードを出す途中で想定外のエラー: " & folder, ex)
            If Not IsDisposed Then MessageLabel.Text = "ショートカットのウィザードを出せませんでした（ログを確認してください）"
            Return
        Finally
            _fileOperationRunning = False
        End Try
        If wizard Is Nothing Then Return
        If wizard.TooLongPath IsNot Nothing Then
            AppServices.Log.Write(LogLevel.Info, "パスが長いので、ショートカットのウィザードを出さなかった: " & wizard.TooLongPath)
            If Not IsDisposed Then MessageLabel.Text = "パスが長いので、ショートカットのウィザードを使えません"
            Return
        End If
        AppServices.Log.Write(LogLevel.Info, "ショートカットのウィザードを出した: " & wizard.PlaceholderPath)
        If Not IsDisposed Then
            MessageLabel.Text = "ショートカットの作成ウィザードを出しました"
            ' 置いたファイルを一覧に出す（監視していれば、知らせで出る）
            AfterFileOperation(New List(Of String) From {wizard.PlaceholderPath})
        End If
        ' ウィザードが閉じるのを待つ（このウィンドウを閉じても待つ。アプリが終わるときは待たない。02 §5.4）
        Try
            Await ShortcutCreator.WaitWizardAsync(wizard, AppServices.Log)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "ショートカットのウィザードの終わりを待てなかった: " & wizard.PlaceholderPath, ex)
        End Try
        AppServices.Log.Write(LogLevel.Info, "ショートカットのウィザードが閉じた: " & wizard.PlaceholderPath)
        ' 待っている間にウィンドウの状態が変わっていることがある。想定外の例外は記録して、Async Sub の外へ出さない
        Try
            ReflectInIndex({folder})
            If IsDisposed OrElse IsShowingResults OrElse InZipView OrElse IsRenaming() OrElse _folderWatcher IsNot Nothing OrElse
               Not String.Equals(CurrentFolder, folder, StringComparison.OrdinalIgnoreCase) Then Return
            LoadFolder(folder, -1, Nothing, refresh:=True)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "ショートカットのウィザードの後の反映に失敗した: " & folder, ex)
        End Try
    End Sub

    ''' <summary>
    ''' ショートカットを作っている途中で閉じるとき（02 §5.4）: ふだんは閉じるのをいったんやめて取り消し、作っている項目を終えたら閉じ直す（<see cref="CreateShortcuts"/>）。
    ''' OS のシャットダウン・ログオフでは、取り消して、作っている項目を終えるのを待ってから閉じる（作業は UI スレッドを使わないので、ここで待ってよい）。
    ''' 更新の再起動は、作っている途中では始めない（ファイル操作の途中と同じ。<see cref="UpdateCloseBlocker"/>）。
    ''' </summary>
    Private Sub ExplorerForm_ShortcutFormClosing(sender As Object, e As FormClosingEventArgs) Handles MyBase.FormClosing
        Dim cancellation As CancellationTokenSource = _shortcutCancellation
        If cancellation Is Nothing OrElse e.Cancel Then Return
        cancellation.Cancel()
        If e.CloseReason = CloseReason.WindowsShutDown Then
            Dim work As Task = _shortcutWork
            If work Is Nothing Then Return
            Try
                If Not work.Wait(ShortcutShutdownWait) Then AppServices.Log.Write(LogLevel.Warning, "シャットダウンで、作っているショートカットが時間内に終わらないまま閉じる")
            Catch ex As AggregateException
                ' 作れなかった（押さえたファイルは作業が消している。記録だけ）
                AppServices.Log.Write(LogLevel.Debug, "シャットダウンで待ったショートカットの作成が失敗した", ex)
            End Try
            Return
        End If
        e.Cancel = True
        _closeAfterShortcuts = True
        AppServices.Log.Write(LogLevel.Info, "ショートカットを作っている途中で閉じようとしたので、作っている項目を終えてから閉じる")
    End Sub

End Class
