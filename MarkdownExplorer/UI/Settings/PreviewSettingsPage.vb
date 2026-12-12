Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Settings

''' <summary>
''' 設定ウィンドウの「プレビュー」ページ（02 §6・§10。M3-38）。プレビューの位置（右・下。M4-82）、Markdown・テキストの表示の上限、表示までの待ち時間、
''' フォルダの README のプレビュー、外部の画像の読み込み（プレビュー）、テキスト・コードとして出す拡張子、Office 等（OS のプレビューハンドラで表示するか、
''' 表示の後もアプリを残す時間。M4-147）。適用したら、開いているエクスプローラウィンドウの
''' 配置とプレビューに効かせる（外部の画像を変えたら入れ物〔テンプレート〕を替える。07 §1 #127）。プレビューの位置は PC ごとの値なので、設定のインポートでは
''' 触らない。配置と表示文字列はデザイナにあり、ここには設定の読み書きと表示のロジックだけを書く。
''' </summary>
Public Class PreviewSettingsPage
    Implements ISettingsPage

    ''' <summary>設定から読み込んでいる途中（変更として数えない）。</summary>
    Private _loading As Boolean

    ''' <summary>読み込んだときの値（変更があるかを比べる）。</summary>
    Private _loadedPosition As PreviewPosition
    Private _loadedLimit As Integer
    Private _loadedDelay As Integer
    Private _loadedReadme As Boolean
    Private _loadedImages As Boolean
    Private _loadedHandlers As Boolean
    Private _loadedKeep As Integer
    Private _loadedExtensions As New List(Of String)()

    Public Sub New()
        InitializeComponent()
    End Sub

    Public Event DirtyChanged As EventHandler Implements ISettingsPage.DirtyChanged

    Public ReadOnly Property IsDirty As Boolean Implements ISettingsPage.IsDirty
        Get
            Return SelectedPosition() <> _loadedPosition OrElse CInt(LimitUpDown.Value) <> _loadedLimit OrElse CInt(DelayUpDown.Value) <> _loadedDelay OrElse
                   ReadmeCheckBox.Checked <> _loadedReadme OrElse ImagesCheckBox.Checked <> _loadedImages OrElse HandlersCheckBox.Checked <> _loadedHandlers OrElse
                   CInt(KeepUpDown.Value) <> _loadedKeep OrElse ExtensionsChanged()
        End Get
    End Property

    ''' <summary>拡張子の入力が、読み込んだときと違う（拡張子にできない語があれば、違うとみなす）。</summary>
    Private Function ExtensionsChanged() As Boolean
        Dim invalid As New List(Of String)()
        Dim parsed As List(Of String) = ExtensionLists.Parse(ExtensionsTextBox.Text, invalid)
        Return invalid.Count > 0 OrElse Not parsed.SequenceEqual(_loadedExtensions, StringComparer.Ordinal)
    End Function

    Friend Sub LoadFrom(settings As AppSettings) Implements ISettingsPage.LoadFrom
        _loading = True
        Try
            Dim preview As PreviewSettings = settings.Preview
            _loadedPosition = settings.Explorer.PreviewPosition
            _loadedLimit = preview.DisplayLimitKilobytes
            _loadedDelay = preview.DelayMilliseconds
            _loadedReadme = preview.ShowFolderReadme
            _loadedImages = preview.LoadExternalImages
            _loadedHandlers = preview.UsePreviewHandlers
            _loadedKeep = preview.KeepHandlerMinutes
            _loadedExtensions = New List(Of String)(preview.TextExtensions)
            ShowPosition(_loadedPosition)
            LimitUpDown.Value = Clamp(LimitUpDown, _loadedLimit)
            DelayUpDown.Value = Clamp(DelayUpDown, _loadedDelay)
            ReadmeCheckBox.Checked = _loadedReadme
            ImagesCheckBox.Checked = _loadedImages
            HandlersCheckBox.Checked = _loadedHandlers
            KeepUpDown.Value = Clamp(KeepUpDown, _loadedKeep)
            ShowKeepEnabled()
            ExtensionsTextBox.Text = String.Join(" ", _loadedExtensions)
        Finally
            _loading = False
        End Try
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>拡張子の入力を確かめる（拡張子にできない語がある・1 つもないときは、知らせて入力欄へ戻る）。</summary>
    Friend Function ValidateChanges() As Boolean Implements ISettingsPage.ValidateChanges
        Dim invalid As New List(Of String)()
        Dim parsed As List(Of String) = ExtensionLists.Parse(ExtensionsTextBox.Text, invalid)
        Dim message As String = Nothing
        If invalid.Count > 0 Then
            message = "拡張子にできない語があります: " & String.Join("、", invalid) & vbCrLf & "（「.txt」や「log」のように、空白で区切って入力してください）"
        ElseIf parsed.Count = 0 Then
            message = "テキスト・コードとして出す拡張子を 1 つ以上入力してください（「既定に戻す」で既定の一覧に戻せます）。"
        End If
        If message Is Nothing Then Return True
        MessageBox.Show(FindForm(), message, "設定 - MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        If ExtensionsTextBox.CanFocus Then ExtensionsTextBox.Focus()
        Return False
    End Function

    Friend Sub ApplyTo(settings As AppSettings) Implements ISettingsPage.ApplyTo
        ' 位置は、このページで変えたときだけ書く（開いている間にツールバーで替えた値を、古い値で上書きしない。07 §1 #324）
        Dim position As PreviewPosition = SelectedPosition()
        If position <> _loadedPosition Then settings.Explorer.PreviewPosition = position
        Dim preview As PreviewSettings = settings.Preview
        preview.DisplayLimitKilobytes = CInt(LimitUpDown.Value)
        preview.DelayMilliseconds = CInt(DelayUpDown.Value)
        preview.ShowFolderReadme = ReadmeCheckBox.Checked
        preview.LoadExternalImages = ImagesCheckBox.Checked
        preview.UsePreviewHandlers = HandlersCheckBox.Checked
        preview.KeepHandlerMinutes = CInt(KeepUpDown.Value)
        ' 確かめた後なので、拡張子にできない語はない。リストは入れ替える（ほかの所が読んでいる間に、中身を変えない）
        preview.TextExtensions = ExtensionLists.Parse(ExtensionsTextBox.Text, New List(Of String)())
    End Sub

    ''' <summary>
    ''' 取り込んだ設定の値を、変更として入れる（設定のインポート。M3-45）。プレビューの位置と、OS のプレビューハンドラで表示するか（M4-135）・表示の後も
    ''' アプリを残す時間（M4-147）は PC ごとの値なので、触らない（02 §10）。
    ''' </summary>
    Friend Sub ImportFrom(settings As AppSettings) Implements ISettingsPage.ImportFrom
        Dim preview As PreviewSettings = settings.Preview
        LimitUpDown.Value = Clamp(LimitUpDown, preview.DisplayLimitKilobytes)
        DelayUpDown.Value = Clamp(DelayUpDown, preview.DelayMilliseconds)
        ReadmeCheckBox.Checked = preview.ShowFolderReadme
        ImagesCheckBox.Checked = preview.LoadExternalImages
        ExtensionsTextBox.Text = String.Join(" ", preview.TextExtensions)
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>開いているエクスプローラウィンドウの配置（プレビューの位置。替わっていなければ何もしない）とプレビューに、新しい設定を効かせる。</summary>
    Friend Sub AfterApplied() Implements ISettingsPage.AfterApplied
        For Each window As ExplorerForm In Application.OpenForms.OfType(Of ExplorerForm)().ToList()
            Try
                window.ApplyPreviewPosition()
            Catch ex As Exception
                ' 想定外（記録して、プレビューの設定とほかのウィンドウには効かせる。設定は保存済みで、ウィンドウを開き直せば効く）
                AppServices.Log.Write(LogLevel.Error, "プレビューの位置を、開いているウィンドウへ渡せなかった", ex)
            End Try
            Try
                window.PreviewSettingsChanged()
            Catch ex As Exception
                ' 想定外（記録して、ほかのウィンドウには効かせる。設定は保存済みで、ウィンドウを開き直せば効く）
                AppServices.Log.Write(LogLevel.Error, "プレビューの設定を、開いているウィンドウへ渡せなかった", ex)
            End Try
        Next
    End Sub

    ''' <summary>テキスト・コードとして出す拡張子を、既定の一覧に戻す（適用したときに効く）。</summary>
    Private Sub ResetExtensionsButton_Click(sender As Object, e As EventArgs) Handles ResetExtensionsButton.Click
        ExtensionsTextBox.Text = String.Join(" ", New PreviewSettings().TextExtensions)
    End Sub

    ''' <summary>エクスプローラのツールバーの ▾ での位置の変更を見ている（ページのハンドルを作ってから、壊すまで。M4-83）。</summary>
    Private _watchingPosition As Boolean

    ''' <summary>ページのハンドルを作った（初めてページを開いた）。ツールバーの ▾ での位置の変更を見始める。</summary>
    Private Sub PreviewSettingsPage_HandleCreated(sender As Object, e As EventArgs) Handles Me.HandleCreated
        If RecreatingHandle OrElse _watchingPosition Then Return
        AddHandler AppServices.PreviewPositionChanged, AddressOf AppServices_PreviewPositionChanged
        _watchingPosition = True
        ' ハンドルがない間に変わっていたら、ここで合わせる
        SyncPosition()
    End Sub

    Private Sub PreviewSettingsPage_HandleDestroyed(sender As Object, e As EventArgs) Handles Me.HandleDestroyed
        If RecreatingHandle Then Return
        StopWatchingPosition()
    End Sub

    Private Sub PreviewSettingsPage_Disposed(sender As Object, e As EventArgs) Handles Me.Disposed
        StopWatchingPosition()
    End Sub

    Private Sub StopWatchingPosition()
        If Not _watchingPosition Then Return
        RemoveHandler AppServices.PreviewPositionChanged, AddressOf AppServices_PreviewPositionChanged
        _watchingPosition = False
    End Sub

    Private Sub AppServices_PreviewPositionChanged(sender As Object, e As EventArgs)
        If IsDisposed Then Return
        SyncPosition()
    End Sub

    ''' <summary>
    ''' ツールバーの ▾ で替えた位置に、ページの表示を合わせる（02 §10。07 §1 #324）。ページで変えていなければ表示も替え、変えていればその選択を残す
    ''' （読み込んだときの値は新しい値にして、適用でページの選択だけを書く）。
    ''' </summary>
    Private Sub SyncPosition()
        Dim current As PreviewPosition = AppServices.Settings.Explorer.PreviewPosition
        If current = _loadedPosition Then Return
        Dim edited As Boolean = SelectedPosition() <> _loadedPosition
        _loadedPosition = current
        If Not edited Then
            _loading = True
            Try
                ShowPosition(current)
            Finally
                _loading = False
            End Try
        End If
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>選んでいるプレビューの位置。</summary>
    Private Function SelectedPosition() As PreviewPosition
        Return If(BottomRadioButton.Checked, PreviewPosition.Bottom, PreviewPosition.Right)
    End Function

    ''' <summary>プレビューの位置の選択を、position にする。</summary>
    Private Sub ShowPosition(position As PreviewPosition)
        BottomRadioButton.Checked = position = PreviewPosition.Bottom
        RightRadioButton.Checked = Not BottomRadioButton.Checked
    End Sub

    ''' <summary>value を、上下の範囲に収める（設定ファイルで範囲に収めているが、念のため）。</summary>
    Private Shared Function Clamp(upDown As NumericUpDown, value As Integer) As Decimal
        Return Math.Max(upDown.Minimum, Math.Min(upDown.Maximum, CDec(value)))
    End Function

    ''' <summary>表示の後もアプリを残す時間は、OS のプレビューハンドラで表示するときだけ選べる（02 §10）。</summary>
    Private Sub ShowKeepEnabled()
        KeepPanel.Enabled = HandlersCheckBox.Checked
    End Sub

    Private Sub HandlersCheckBox_CheckedChanged(sender As Object, e As EventArgs) Handles HandlersCheckBox.CheckedChanged
        ShowKeepEnabled()
    End Sub

    Private Sub Changed(sender As Object, e As EventArgs) Handles RightRadioButton.CheckedChanged, BottomRadioButton.CheckedChanged, LimitUpDown.ValueChanged,
                                                                  DelayUpDown.ValueChanged, ReadmeCheckBox.CheckedChanged, ImagesCheckBox.CheckedChanged, HandlersCheckBox.CheckedChanged,
                                                                  KeepUpDown.ValueChanged, ExtensionsTextBox.TextChanged
        If _loading Then Return
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

End Class
