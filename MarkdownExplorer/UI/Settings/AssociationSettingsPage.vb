Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Core.Startup
Imports MarkdownExplorer.Platform

''' <summary>
''' 設定ウィンドウの「関連付け」ページ（02 §9・§10、M2-60）。<c>.md</c>・<c>.markdown</c> の関連付けの状態を出し、登録・解除と、Windows の「既定のアプリ」の
''' 設定画面を開く。登録・解除はボタンを押したときにすぐ行う（設定ファイルには書かないので、OK・適用を待たない）。レジストリの読み書きは UI スレッドの外で行う。
''' 状態は、ページが見えたとき・設定ウィンドウがアクティブになったとき・書いた後に読み直す（新しい読み直しの結果だけを出す。書いている間の読み直しは、
''' 書き終えてから 1 回行う）。起動のときに確かめない exe（「この exe では今後確認しない」。M2-61）の一覧も出し、外せるようにする（これだけは設定の値なので、
''' OK・適用で書く。M3-00g）。配置と表示文字列はデザイナにあり、ここには状態の表示と操作のロジックだけを書く（状態の文と登録の中身は Core の
''' <see cref="FileAssociation"/>）。
''' </summary>
Public Class AssociationSettingsPage
    Implements ISettingsPage

    ''' <summary>デザイナの「このアプリ:」の文（実行中の exe のパスを後ろに足す）。</summary>
    Private _exeCaption As String

    ''' <summary>登録・解除をしている途中（ボタンを押せない。読み直しは書き終えてから）。</summary>
    Private _writing As Boolean

    ''' <summary>読み直しの番号（新しい読み直しを始めたら進める。古い読み直しの結果は出さない）。</summary>
    Private _refreshVersion As Integer

    ''' <summary>最後に読んだ状態（読めなかったら Nothing）。</summary>
    Private _state As AssociationState

    ''' <summary>Activated を受けている設定ウィンドウ（一度だけ受け、ページを破棄したら外す）。</summary>
    Private _activatedForm As Form

    ''' <summary>実行中の exe（登録するもの）。</summary>
    Private Shared ReadOnly Property ExePath As String
        Get
            Return Application.ExecutablePath
        End Get
    End Property

    ''' <summary>起動のときに確かめない exe から外したもの（まだ適用していない。大文字と小文字は区別しない）。</summary>
    Private ReadOnly _removedIgnored As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>起動のときに確かめない exe から、外したものがある（まだ適用していない）。</summary>
    Public ReadOnly Property IsDirty As Boolean Implements ISettingsPage.IsDirty
        Get
            Return _removedIgnored.Count > 0
        End Get
    End Property

    ''' <summary>確かめない exe を外した・適用して読み直した。</summary>
    Public Event DirtyChanged As EventHandler Implements ISettingsPage.DirtyChanged

    ''' <summary>
    ''' 開いたとき（適用した後も）に呼ばれる。確かめない exe の一覧を入れ直し、見えていれば、関連付けの状態を読み直す（見えていなければ、見えたときに読む）。
    ''' </summary>
    Public Sub LoadFrom(settings As AppSettings) Implements ISettingsPage.LoadFrom
        If _exeCaption Is Nothing Then _exeCaption = ExeLabel.Text
        ExeLabel.Text = _exeCaption & " " & ExePath
        _removedIgnored.Clear()
        IgnoredList.BeginUpdate()
        Try
            IgnoredList.Items.Clear()
            For Each path As String In settings.Association.IgnoredExePaths
                IgnoredList.Items.Add(path)
            Next
        Finally
            IgnoredList.EndUpdate()
        End Try
        RemoveIgnoredButton.Enabled = False
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
        If Visible Then RefreshState()
    End Sub

    Public Function ValidateChanges() As Boolean Implements ISettingsPage.ValidateChanges
        Return True
    End Function

    ''' <summary>
    ''' 外した exe を、設定の一覧から除く（外したものだけを除き、開いている間に足されたものは残す。戻したものは、次の起動から確かめる）。
    ''' </summary>
    Public Sub ApplyTo(settings As AppSettings) Implements ISettingsPage.ApplyTo
        settings.Association.IgnoredExePaths.RemoveAll(Function(path) _removedIgnored.Contains(path))
    End Sub

    Private Sub IgnoredList_SelectedIndexChanged(sender As Object, e As EventArgs) Handles IgnoredList.SelectedIndexChanged
        RemoveIgnoredButton.Enabled = IgnoredList.SelectedIndex >= 0
    End Sub

    ''' <summary>選んだ exe を、確かめない一覧から外す（OK・適用で書く。M3-00g）。</summary>
    Private Sub RemoveIgnoredButton_Click(sender As Object, e As EventArgs) Handles RemoveIgnoredButton.Click
        Dim index As Integer = IgnoredList.SelectedIndex
        If index < 0 Then Return
        _removedIgnored.Add(CStr(IgnoredList.Items(index)))
        IgnoredList.Items.RemoveAt(index)
        If IgnoredList.Items.Count > 0 Then IgnoredList.SelectedIndex = Math.Min(index, IgnoredList.Items.Count - 1)
        RemoveIgnoredButton.Enabled = IgnoredList.SelectedIndex >= 0
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>取り込んだ設定の値を、変更として入れる（設定のインポート。M3-45）。起動のときに確かめない exe は端末ごとの値なので、何もしない。</summary>
    Friend Sub ImportFrom(settings As AppSettings) Implements ISettingsPage.ImportFrom
    End Sub

    Public Sub AfterApplied() Implements ISettingsPage.AfterApplied
    End Sub

    ''' <summary>設定ウィンドウがアクティブになったら読み直す（Windows の「既定のアプリ」の設定で選んで戻ってきたときに、今の状態を出す）。</summary>
    Private Sub AssociationSettingsPage_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        If _activatedForm IsNot Nothing Then Return
        _activatedForm = FindForm()
        If _activatedForm IsNot Nothing Then AddHandler _activatedForm.Activated, AddressOf Form_Activated
    End Sub

    Private Sub AssociationSettingsPage_Disposed(sender As Object, e As EventArgs) Handles MyBase.Disposed
        If _activatedForm IsNot Nothing Then RemoveHandler _activatedForm.Activated, AddressOf Form_Activated
        _activatedForm = Nothing
    End Sub

    Private Sub Form_Activated(sender As Object, e As EventArgs)
        If Visible AndAlso _exeCaption IsNot Nothing Then RefreshState()
    End Sub

    ''' <summary>ページを選んだら読み直す。</summary>
    Private Sub AssociationSettingsPage_VisibleChanged(sender As Object, e As EventArgs) Handles MyBase.VisibleChanged
        If Visible AndAlso _exeCaption IsNot Nothing Then RefreshState()
    End Sub

    ''' <summary>関連付けの状態を、UI スレッドの外で読んで出す。登録・解除の途中なら、書き終えてから読む。</summary>
    Private Async Sub RefreshState()
        If IsDisposed Then Return
        ' 書いている途中なら、書き終えたとき（EndWrite）に読み直す
        If _writing Then Return
        _refreshVersion += 1
        Dim version As Integer = _refreshVersion
        Dim state As AssociationState = Nothing
        Dim failure As String = Nothing
        Try
            state = Await Task.Run(Function() FileAssociation.GetState(New UserRegistry()))
        Catch ex As Exception When IsRegistryFailure(ex)
            AppServices.Log.Write(LogLevel.Warning, "関連付けの状態を読めなかった", ex)
            failure = ex.Message
        Catch ex As Exception
            ' 想定外（記録して、その旨を出す。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "関連付けの状態を読む途中で想定外のエラー", ex)
            failure = ex.Message
        End Try
        ' 閉じた・新しい読み直しを始めた・書き始めた（書き終えたら読み直す）
        If IsDisposed OrElse version <> _refreshVersion OrElse _writing Then Return
        _state = state
        If state Is Nothing Then
            StateLabel.Text = "関連付けの状態を読めませんでした（" & failure & "）"
        Else
            Dim problem As String = FileAssociation.CheckExePath(ExePath)
            Dim text As String = FileAssociation.Describe(state, ExePath)
            StateLabel.Text = If(problem Is Nothing, text, text & vbCrLf & problem)
        End If
        UpdateButtons()
    End Sub

    ''' <summary>状態と、書いている途中かに合わせて、ボタンを押せるようにする。</summary>
    Private Sub UpdateButtons()
        Dim registered As Boolean = _state IsNot Nothing AndAlso _state.IsRegistered
        RegisterButton.Enabled = Not _writing AndAlso FileAssociation.CheckExePath(ExePath) Is Nothing
        UnregisterButton.Enabled = Not _writing AndAlso registered
        DefaultAppsButton.Enabled = Not _writing AndAlso registered
    End Sub

    ''' <summary>レジストリの読み書きの想定内の失敗（権限など。<see cref="IUserRegistry"/> の取り決め）。</summary>
    Private Shared Function IsRegistryFailure(ex As Exception) As Boolean
        Return TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is Security.SecurityException OrElse TypeOf ex Is IO.IOException
    End Function

    ''' <summary>登録・解除を始める（押せないようにする）。もう始めていれば False。</summary>
    Private Function BeginWrite() As Boolean
        If _writing OrElse IsDisposed Then Return False
        _writing = True
        UpdateButtons()
        Return True
    End Function

    ''' <summary>登録・解除を終えた。状態を読み直す（書いている間に頼まれた読み直しも、これで済む）。</summary>
    Private Sub EndWrite()
        _writing = False
        If IsDisposed Then Return
        UpdateButtons()
        RefreshState()
    End Sub

    ''' <summary>
    ''' 登録する（02 §9）。登録したら、既定のアプリは利用者が選ぶので、Windows の「既定のアプリ」の設定画面を開く。
    ''' </summary>
    Private Async Sub RegisterButton_Click(sender As Object, e As EventArgs) Handles RegisterButton.Click
        If Not BeginWrite() Then Return
        Dim exe As String = ExePath
        Dim registered As Boolean = False
        Try
            Await Task.Run(
                Sub()
                    FileAssociation.Register(New UserRegistry(), exe)
                    UserRegistry.NotifyAssociationsChanged()
                End Sub)
            AppServices.Log.Write(LogLevel.Info, "関連付けを登録した: " & exe)
            registered = True
        Catch ex As ArgumentException
            ' 登録できない exe（ボタンは押せないはず）
            AppServices.Log.Write(LogLevel.Warning, "関連付けを登録できない exe: " & exe, ex)
            ShowMessage(ex.Message, MessageBoxIcon.Information)
        Catch ex As Exception When IsRegistryFailure(ex)
            AppServices.Log.Write(LogLevel.Error, "関連付けを登録できなかった: " & exe, ex)
            ShowMessage("関連付けを登録できませんでした。" & vbCrLf & vbCrLf & ex.Message, MessageBoxIcon.Error)
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "関連付けを登録する途中で想定外のエラー: " & exe, ex)
            ShowMessage("関連付けを登録できませんでした（ログを確認してください）。" & vbCrLf & vbCrLf & ex.Message, MessageBoxIcon.Error)
        Finally
            EndWrite()
        End Try
        If registered AndAlso Not IsDisposed Then OpenDefaultApps()
    End Sub

    ''' <summary>登録を解除する（確かめてから。既定は「いいえ」）。</summary>
    Private Async Sub UnregisterButton_Click(sender As Object, e As EventArgs) Handles UnregisterButton.Click
        If _writing Then Return
        If MessageBox.Show(Me, "関連付けの登録を解除しますか？" & vbCrLf & vbCrLf & ".md・.markdown を、MarkdownExplorer で開けなくなります。",
                           "関連付け", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then
            Return
        End If
        ' 確かめている間に、ほかの操作を始めた・閉じた
        If Not BeginWrite() Then Return
        Try
            Await Task.Run(
                Sub()
                    FileAssociation.Unregister(New UserRegistry())
                    UserRegistry.NotifyAssociationsChanged()
                End Sub)
            AppServices.Log.Write(LogLevel.Info, "関連付けの登録を解除した")
        Catch ex As Exception When IsRegistryFailure(ex)
            AppServices.Log.Write(LogLevel.Error, "関連付けの登録を解除できなかった", ex)
            ShowMessage("関連付けの登録を解除できませんでした。" & vbCrLf & vbCrLf & ex.Message, MessageBoxIcon.Error)
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "関連付けの登録を解除する途中で想定外のエラー", ex)
            ShowMessage("関連付けの登録を解除できませんでした（ログを確認してください）。" & vbCrLf & vbCrLf & ex.Message, MessageBoxIcon.Error)
        Finally
            EndWrite()
        End Try
    End Sub

    Private Sub DefaultAppsButton_Click(sender As Object, e As EventArgs) Handles DefaultAppsButton.Click
        OpenDefaultApps()
    End Sub

    ''' <summary>Windows の「既定のアプリ」の設定画面（このアプリのページ）を開く。開けなければ知らせる。</summary>
    Private Async Sub OpenDefaultApps()
        Try
            Await ShellLauncher.OpenSystemSettingsAsync(FileAssociation.DefaultAppsSettingsUri, Handle)
        Catch ex As ComponentModel.Win32Exception
            AppServices.Log.Write(LogLevel.Warning, "既定のアプリの設定画面を開けなかった", ex)
            ShowMessage("Windows の「既定のアプリ」の設定画面を開けませんでした。Windows の設定の「アプリ」→「既定のアプリ」から開いてください。" & vbCrLf & vbCrLf & ex.Message,
                        MessageBoxIcon.Information)
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "既定のアプリの設定画面を開く途中で想定外のエラー", ex)
            ShowMessage("Windows の「既定のアプリ」の設定画面を開けませんでした（ログを確認してください）。" & vbCrLf & vbCrLf & ex.Message, MessageBoxIcon.Error)
        End Try
    End Sub

    ''' <summary>知らせを出す（閉じた後なら出さない）。</summary>
    Private Sub ShowMessage(text As String, icon As MessageBoxIcon)
        If IsDisposed Then Return
        MessageBox.Show(Me, text, "関連付け", MessageBoxButtons.OK, icon)
    End Sub

End Class
