Imports System.Threading
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Update

''' <summary>
''' 更新のダイアログ（03 §3.3。02 §11.2・§11.3）。モードレスで 1 つだけ（<see cref="UpdateCoordinator"/> が出す）。持ち主を持たず、タスクバーに出る。
''' 起動時の確認で出すときはアクティブにせず、既定のボタンを置かない（打っている Enter で更新を始めないため）。[更新する] で同じダイアログのまま
''' 準備（ダウンロード・配布フォルダからの読み込み・確かめ・展開）を進め、進み具合と取り消しを出す。GitHub から更新するときは、配布フォルダへ写すかを
''' 選べる（02 §11.5）。判断には、確かめたときの取得元と配布フォルダを使う。配置と表示文字列はデザイナにあり、ここには表示の切り替えと操作だけを書く。
''' </summary>
Public Class UpdateForm

    Private _release As ReleaseInfo
    Private _quiet As Boolean
    Private _prepared As PreparedUpdate
    Private _cancellation As CancellationTokenSource

    ''' <summary>準備（ダウンロード・展開）をしている間は True。</summary>
    Private _preparing As Boolean

    ''' <summary>再起動して更新するために閉じる（展開したものを消さない）。</summary>
    Private _restarting As Boolean

    Public Sub New()
        InitializeComponent()
        Icon = AppIcons.Application
    End Sub

    ''' <summary>窓を最初から拡大率の違うモニターに作ったときの手当て（子のハンドルを作る前に、システムの DPI のモニターへ置く。M4-371）。</summary>
    Private Sub UpdateForm_HandleCreated(sender As Object, e As EventArgs) Handles MyBase.HandleCreated
        DpiHandles.MoveToSystemDpiMonitor(Me)
    End Sub

    ''' <summary>隠した部品（開いていないページ・タブなど）にも、DPI の変化の知らせが届くように、ハンドルを作っておく（M4-371）。</summary>
    Private Sub UpdateForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        DpiHandles.EnsureCreated(Me)
    End Sub

    ''' <summary>GitHub から更新するときに zip を写す配布フォルダ（なければ Nothing。確かめたときの値。02 §11.5）。</summary>
    Private _copyFolder As String

    ''' <summary>配布フォルダへ写している間は True。</summary>
    Private _copying As Boolean

    ''' <summary>配布フォルダへ写すのを取り消す（写している間だけ）。</summary>
    Private _copyCancellation As CancellationTokenSource

    ''' <summary>配布フォルダへ写し終えた（もう一度 [再起動して更新] を押しても写し直さない）。</summary>
    Private _copied As Boolean

    ''' <summary>
    ''' 出す前に呼ぶ。quiet なら、アクティブにせず既定のボタンを置かない（起動時の確認）。copyFolder は、GitHub から更新するときに zip を写す配布フォルダ
    ''' （なければ Nothing）。
    ''' </summary>
    Friend Sub Setup(release As ReleaseInfo, current As Version, quiet As Boolean, copyFolder As String)
        _release = release
        _quiet = quiet
        _copyFolder = copyFolder
        HeadlineLabel.Text = String.Format("MarkdownExplorer {0} があります（今の版は {1}）", UpdateCheck.VersionText(release.Version), UpdateCheck.VersionText(current))
        Dim notes As String = If(release.Notes, "").Replace(vbCrLf, vbLf).Replace(vbCr, vbLf).Replace(vbLf, vbCrLf).Trim()
        NotesTextBox.Text = If(notes.Length = 0, "（リリースノートはありません）", notes)
        ' カーソルは先頭（03 §3.3）。TextBox は、Text を入れた後に選択を決めないと、最初にフォーカスが来たときに全体を選ぶ
        NotesTextBox.Select(0, 0)
        OpenPageButton.Enabled = UpdateCheck.IsAllowedPageUrl(release.PageUrl)
        ShowNotice(Nothing)
    End Sub

    ''' <summary>起動時の確認では、出してもアクティブにしない（前のウィンドウのフォーカスを奪わない。技術検証 T10）。</summary>
    Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
        Get
            Return _quiet
        End Get
    End Property

    ''' <summary>知らせの表示（[更新する]・[後で]・[この版を飛ばす]・[リリースのページを開く]〔ページのあるリリースだけ〕）。</summary>
    Private Sub ShowNotice(status As String)
        SetButtons(update:=True, restart:=False, later:=True, stopping:=False, closing:=False, skip:=True, openPage:=OpenPageButton.Enabled)
        DownloadProgressBar.Visible = False
        CopyToFolderCheckBox.Visible = False
        SetStatus(status, problem:=False)
        AcceptButton = If(_quiet, Nothing, UpdateButton)
        CancelButton = LaterButton
    End Sub

    Private Sub ShowPreparing()
        SetButtons(update:=False, restart:=False, later:=False, stopping:=True, closing:=False, skip:=False, openPage:=False)
        DownloadProgressBar.Style = ProgressBarStyle.Continuous
        DownloadProgressBar.Value = 0
        DownloadProgressBar.Visible = True
        CopyToFolderCheckBox.Visible = False
        SetStatus(If(_release IsNot Nothing AndAlso _release.IsFromFolder, "配布フォルダから読み込んでいます…", "ダウンロードしています…"), problem:=False)
        AcceptButton = Nothing
        CancelButton = StopButton
    End Sub

    ''' <summary>
    ''' 準備ができた表示（[再起動して更新]・[やめる]）。GitHub から確かめたリリースで写す先があり、zip を残していれば、「配布フォルダにもコピーする」を出す
    ''' （写し終えていれば、写し終えた表示で押せなくする。02 §11.5）。
    ''' </summary>
    Private Sub ShowReady()
        SetButtons(update:=False, restart:=True, later:=False, stopping:=True, closing:=False, skip:=False, openPage:=False)
        DownloadProgressBar.Visible = False
        CopyToFolderCheckBox.Visible = CanCopyToFolder()
        CopyToFolderCheckBox.Enabled = Not _copied
        If _copyFolder IsNot Nothing Then CopyToFolderCheckBox.Text = If(_copied, "配布フォルダにコピーしました: ", "配布フォルダにもコピーする: ") & _copyFolder
        SetStatus("更新の準備ができました。MarkdownExplorer を終了して更新し、もう一度起動します。", problem:=False)
        AcceptButton = RestartButton
        CancelButton = StopButton
    End Sub

    ''' <summary>配布フォルダへ写している表示（[やめる] と Esc は取り消して、準備ができた表示へ戻る）。</summary>
    Private Sub ShowCopying()
        SetButtons(update:=False, restart:=False, later:=False, stopping:=True, closing:=False, skip:=False, openPage:=False)
        DownloadProgressBar.Style = ProgressBarStyle.Continuous
        DownloadProgressBar.Value = 0
        DownloadProgressBar.Visible = True
        CopyToFolderCheckBox.Enabled = False
        SetStatus("配布フォルダにコピーしています…", problem:=False)
        AcceptButton = Nothing
        CancelButton = StopButton
    End Sub

    Private Sub ShowFailed(message As String)
        SetButtons(update:=False, restart:=False, later:=False, stopping:=False, closing:=True, skip:=False, openPage:=OpenPageButton.Enabled)
        DownloadProgressBar.Visible = False
        CopyToFolderCheckBox.Visible = False
        SetStatus(message, problem:=True)
        AcceptButton = Nothing
        CancelButton = CloseButton
    End Sub

    Private Sub SetButtons(update As Boolean, restart As Boolean, later As Boolean, stopping As Boolean, closing As Boolean, skip As Boolean, openPage As Boolean)
        UpdateButton.Visible = update
        RestartButton.Visible = restart
        LaterButton.Visible = later
        StopButton.Visible = stopping
        CloseButton.Visible = closing
        SkipButton.Visible = skip
        OpenPageButton.Visible = openPage
    End Sub

    Private Sub SetStatus(message As String, problem As Boolean)
        StatusLabel.Text = If(message, "")
        StatusLabel.ForeColor = If(problem, Color.Firebrick, SystemColors.ControlText)
    End Sub

    ''' <summary>[更新する]: 準備を進める（02 §11.3 の 1〜5）。</summary>
    Private Async Sub UpdateButton_Click(sender As Object, e As EventArgs) Handles UpdateButton.Click
        If _preparing OrElse _release Is Nothing Then Return
        _preparing = True
        _cancellation = New CancellationTokenSource()
        ShowPreparing()
        Try
            _prepared = Await UpdateCoordinator.PrepareAsync(_release, _copyFolder IsNot Nothing, New Progress(Of UpdateProgress)(AddressOf OnProgress), _cancellation.Token)
            If IsDisposed Then
                ' 準備の間に閉じた（取り消しが間に合わなかった）。展開したものを残さない
                UpdateCoordinator.Discard()
                Return
            End If
            ShowReady()
        Catch ex As OperationCanceledException
            AppServices.Log.Write(LogLevel.Info, "更新のダウンロードを取り消した")
            If Not IsDisposed Then ShowNotice("ダウンロードをやめました。")
        Catch ex As UpdatePrepareException
            AppServices.Log.Write(LogLevel.Warning, "更新の準備ができなかった: " & ex.Message, ex.InnerException)
            If Not IsDisposed Then ShowFailed(ex.Message)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "更新の準備の途中で想定外のエラー", ex)
            If Not IsDisposed Then ShowFailed("更新の準備の途中で、想定外のエラーが起きました（" & ex.Message & "）。ログを確認してください。")
        Finally
            _preparing = False
            _cancellation.Dispose()
            _cancellation = Nothing
        End Try
    End Sub

    ''' <summary>進み具合を出す（UI スレッドで呼ばれる）。</summary>
    Private Sub OnProgress(progress As UpdateProgress)
        If IsDisposed OrElse Not _preparing Then Return
        If progress.Stage = UpdateStage.Extracting Then
            DownloadProgressBar.Style = ProgressBarStyle.Marquee
            SetStatus("確かめて、展開しています…", problem:=False)
            Return
        End If
        Dim total As Long = Math.Max(1, progress.Total)
        DownloadProgressBar.Value = CInt(Math.Min(100, progress.Received * 100 \ total))
        Dim action As String = If(progress.Stage = UpdateStage.ReadingFolder, "配布フォルダから読み込んでいます…", "ダウンロードしています…")
        SetStatus(String.Format(Globalization.CultureInfo.CurrentCulture, "{0} {1:N1} MB／{2:N1} MB", action, progress.Received / 1048576.0, total / 1048576.0), problem:=False)
    End Sub

    ''' <summary>
    ''' [やめる]: ダウンロード・読み込みの間は取り消す。配布フォルダへ写している間は、写すのを取り消して準備ができた表示へ戻る（閉じない）。準備ができた後は、
    ''' 展開したものを捨てて閉じる。
    ''' </summary>
    Private Sub StopButton_Click(sender As Object, e As EventArgs) Handles StopButton.Click
        If _preparing Then
            If _cancellation IsNot Nothing Then _cancellation.Cancel()
            Return
        End If
        If _copying Then
            If _copyCancellation IsNot Nothing Then _copyCancellation.Cancel()
            Return
        End If
        Close()
    End Sub

    Private Sub LaterButton_Click(sender As Object, e As EventArgs) Handles LaterButton.Click
        Close()
    End Sub

    Private Sub CloseButton_Click(sender As Object, e As EventArgs) Handles CloseButton.Click
        Close()
    End Sub

    ''' <summary>[この版を飛ばす]: 起動時の確認で、この版を知らせない（設定に覚える。02 §11.2）。</summary>
    Private Sub SkipButton_Click(sender As Object, e As EventArgs) Handles SkipButton.Click
        UpdateCoordinator.SkipVersion(_release.Version)
        Close()
    End Sub

    ''' <summary>[リリースのページを開く]: 利用者が押したときだけ、既定のブラウザで開く（https://github.com/ で始まるページだけ）。</summary>
    Private Sub OpenPageButton_Click(sender As Object, e As EventArgs) Handles OpenPageButton.Click
        Dim url As String = If(_release Is Nothing, Nothing, _release.PageUrl)
        If Not UpdateCheck.IsAllowedPageUrl(url) Then Return
        Try
            Using started As Process = Process.Start(New ProcessStartInfo(url) With {.UseShellExecute = True})
            End Using
        Catch ex As Exception When TypeOf ex Is ComponentModel.Win32Exception OrElse TypeOf ex Is InvalidOperationException
            AppServices.Log.Write(LogLevel.Warning, "リリースのページを開けなかった: " & url, ex)
            SetStatus("リリースのページを開けませんでした（" & ex.Message & "）。", problem:=True)
        End Try
    End Sub

    ''' <summary>
    ''' [再起動して更新]（02 §11.3 の 7・8）。終了できないわけがあれば、ダイアログに出す（片付けてからもう一度押せる）。「配布フォルダにもコピーする」が ON なら、
    ''' 先に終了してよいかを確かめ（止めるわけがあれば写さない）、写してから進む（02 §11.5）。
    ''' </summary>
    Private Async Sub RestartButton_Click(sender As Object, e As EventArgs) Handles RestartButton.Click
        If _prepared Is Nothing OrElse _copying OrElse _restarting Then Return
        Try
            If CanCopyToFolder() AndAlso Not _copied AndAlso CopyToFolderCheckBox.Checked Then
                Dim blocker As String = UpdateCoordinator.RestartBlocker()
                If blocker IsNot Nothing Then
                    SetStatus(blocker, problem:=True)
                    Return
                End If
                If Not Await CopyToFolderAsync() Then Return
            End If
            ' 再起動ではこのダイアログも閉じるので、閉じる前に印を立てる（展開したものを消さない）
            _restarting = True
            Dim problem As String = UpdateCoordinator.RestartToUpdate(Me, _prepared)
            If problem IsNot Nothing Then
                _restarting = False
                If Not IsDisposed Then SetStatus(problem, problem:=True)
            End If
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            _restarting = False
            AppServices.Log.Write(LogLevel.Error, "再起動して更新の途中で想定外のエラー", ex)
            If Not IsDisposed Then SetStatus("想定外のエラーが起きました（" & ex.Message & "）。ログを確認してください。", problem:=True)
        End Try
    End Sub

    ''' <summary>配布フォルダへ写せるか（GitHub から確かめたリリースで、写す先があり、写すための zip を残している）。</summary>
    Private Function CanCopyToFolder() As Boolean
        Return _copyFolder IsNot Nothing AndAlso _prepared IsNot Nothing AndAlso _prepared.PackageFile IsNot Nothing
    End Function

    ''' <summary>
    ''' 配布フォルダへ写す（02 §11.5）。写し終えたら True（チェックボックスを写し終えた表示にする）。写せない・取り消したら、準備ができた表示に戻して False。
    ''' </summary>
    Private Async Function CopyToFolderAsync() As Task(Of Boolean)
        _copying = True
        _copyCancellation = New CancellationTokenSource()
        ShowCopying()
        Try
            Dim problem As String = Await UpdateCoordinator.CopyToFolderAsync(_prepared, _copyFolder, New Progress(Of Long)(AddressOf OnCopyProgress), _copyCancellation.Token)
            If IsDisposed Then Return False
            If problem IsNot Nothing Then
                ShowReady()
                SetStatus("配布フォルダにコピーできませんでした（" & problem & "）。コピーせずに更新するときは、チェックを外して [再起動して更新] を押してください。", problem:=True)
                Return False
            End If
            _copied = True
            ShowReady()
            Return True
        Catch ex As OperationCanceledException
            AppServices.Log.Write(LogLevel.Info, "配布フォルダへのコピーを取り消した")
            If Not IsDisposed Then
                ShowReady()
                SetStatus("配布フォルダへのコピーをやめました。", problem:=False)
            End If
            Return False
        Finally
            _copying = False
            _copyCancellation.Dispose()
            _copyCancellation = Nothing
            ' 写している間に閉じた。写すのが止まってから、展開したもの（写し元の zip を含む）を捨てる
            If IsDisposed AndAlso Not _restarting Then UpdateCoordinator.Discard()
        End Try
    End Function

    ''' <summary>写す進み具合を出す（UI スレッドで呼ばれる）。</summary>
    Private Sub OnCopyProgress(copied As Long)
        If IsDisposed OrElse Not _copying Then Return
        Dim total As Long = Math.Max(1, _prepared.PackageFileSize)
        DownloadProgressBar.Value = CInt(Math.Min(100, copied * 100 \ total))
        SetStatus(String.Format(Globalization.CultureInfo.CurrentCulture, "配布フォルダにコピーしています… {0:N1} MB／{1:N1} MB", copied / 1048576.0, total / 1048576.0), problem:=False)
    End Sub

    ''' <summary>
    ''' ダウンロード・読み込み・配布フォルダへの写しの間に閉じたら取り消す。準備した後に（再起動せずに）閉じたら、展開したものを捨てる。
    ''' </summary>
    Private Sub UpdateForm_FormClosing(sender As Object, e As FormClosingEventArgs) Handles Me.FormClosing
        If _preparing AndAlso _cancellation IsNot Nothing Then _cancellation.Cancel()
        If _copying Then
            ' 写すのを取り消す。展開したものは、写すのが止まってから捨てる（CopyToFolderAsync。写し元の zip を取り合わない）
            If _copyCancellation IsNot Nothing Then _copyCancellation.Cancel()
            Return
        End If
        If _prepared IsNot Nothing AndAlso Not _restarting Then UpdateCoordinator.Discard()
    End Sub

    Private Sub UpdateForm_FormClosed(sender As Object, e As FormClosedEventArgs) Handles Me.FormClosed
        UpdateCoordinator.DialogClosed(Me)
    End Sub

End Class
