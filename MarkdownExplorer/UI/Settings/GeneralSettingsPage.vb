Imports System.Runtime.InteropServices
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Platform

''' <summary>
''' 設定ウィンドウの「全般」ページ（02 §1・§7.3・§10。M3-41）。起動時のフォルダ（前回のフォルダか固定のフォルダ）、ビューワのウィンドウの使い回し、
''' Markdown の拡張子（変えたら本文索引を突き合わせ直す。M3-03a）、ログの詳細度（適用したらすぐ記録に効く。07 §1 #184）。配置と表示文字列はデザイナにあり、
''' ここには設定の読み書きと表示のロジックだけを書く。
''' </summary>
Public Class GeneralSettingsPage
    Implements ISettingsPage

    ''' <summary>ログの詳細度の一覧の並び（デザイナの Items と同じ順）。</summary>
    Private Shared ReadOnly LogLevelChoices As LogLevel() = {LogLevel.Info, LogLevel.Debug}

    ''' <summary>設定から読み込んでいる途中（変更として数えない）。</summary>
    Private _loading As Boolean

    ''' <summary>読み込んだときの値（変更があるかを比べる。起動時のフォルダは、前回のフォルダなら空）。</summary>
    Private _loadedStartupFolder As String = ""
    Private _loadedReuse As Boolean
    Private _loadedExtensions As New List(Of String)()
    Private _loadedLogLevel As LogLevel
    Private _loadedUiFontFamily As String = UiFont.DefaultFamily
    Private _loadedUiFontSize As Single = UiFont.DefaultSize
    Private _loadedCheckForUpdates As Boolean
    Private _loadedUpdateFromFolder As Boolean
    Private _loadedUpdateFolder As String = ""

    ''' <summary>適用したときに変わったもの（適用の後で、動いている部品に効かせる）。</summary>
    Private _extensionsChanged As Boolean
    Private _logLevelChanged As Boolean
    Private _uiFontChanged As Boolean

    ''' <summary>画面のフォントの見本に作ったフォント（替えたら・閉じたら解放する）。</summary>
    Private _uiFontSample As Font

    Public Sub New()
        InitializeComponent()
    End Sub

    Public Event DirtyChanged As EventHandler Implements ISettingsPage.DirtyChanged

    ''' <summary>「エクスポート...」を押した（設定ウィンドウが、適用していない変更を確かめてから書き出す。M3-45）。</summary>
    Friend Event ExportRequested As EventHandler

    ''' <summary>「インポート...」を押した（設定ウィンドウが、ファイルを読んで各ページに入れる。M3-45）。</summary>
    Friend Event ImportRequested As EventHandler

    Public ReadOnly Property IsDirty As Boolean Implements ISettingsPage.IsDirty
        Get
            Return StartupFolderKey() <> _loadedStartupFolder OrElse ReuseViewerCheckBox.Checked <> _loadedReuse OrElse ExtensionsChanged() OrElse
                   SelectedLogLevel() <> _loadedLogLevel OrElse
                   Not String.Equals(UiFont.NormalizeFamily(UiFontComboBox.Text), _loadedUiFontFamily, StringComparison.Ordinal) OrElse
                   CSng(UiFontSizeUpDown.Value) <> _loadedUiFontSize OrElse CheckForUpdatesCheckBox.Checked <> _loadedCheckForUpdates OrElse
                   FolderSourceRadioButton.Checked <> _loadedUpdateFromFolder OrElse UpdateFolderKey() <> _loadedUpdateFolder
        End Get
    End Property

    ''' <summary>配布フォルダを比べるための形（そろえた形。使えない形なら入力のまま。02 §11.5）。</summary>
    Private Function UpdateFolderKey() As String
        Return If(GeneralSettings.NormalizeUpdateFolder(UpdateFolderTextBox.Text), UpdateFolderTextBox.Text.Trim())
    End Function

    ''' <summary>起動時のフォルダを比べるための形（前回のフォルダなら空。固定のフォルダは、そろえた形。使えない形なら入力のまま）。</summary>
    Private Function StartupFolderKey() As String
        If Not FixedFolderRadioButton.Checked Then Return ""
        Return If(GeneralSettings.NormalizeStartupFolder(StartupFolderTextBox.Text), StartupFolderTextBox.Text.Trim())
    End Function

    ''' <summary>拡張子の入力が、読み込んだときと違う（拡張子にできない語があれば、違うとみなす）。</summary>
    Private Function ExtensionsChanged() As Boolean
        Dim invalid As New List(Of String)()
        Dim parsed As List(Of String) = ExtensionLists.Parse(ExtensionsTextBox.Text, invalid)
        Return invalid.Count > 0 OrElse Not parsed.SequenceEqual(_loadedExtensions, StringComparer.Ordinal)
    End Function

    Friend Sub LoadFrom(settings As AppSettings) Implements ISettingsPage.LoadFrom
        _loading = True
        Try
            Dim general As GeneralSettings = settings.General
            ' 手で書き換えた設定（末尾の区切り・引用符など）でも、開いただけで変更ありにならないよう、比べる形にそろえる
            Dim startup As String = If(general.StartupFolder, "")
            _loadedStartupFolder = If(GeneralSettings.NormalizeStartupFolder(startup), startup.Trim())
            _loadedReuse = general.ReuseViewerWindow
            _loadedExtensions = New List(Of String)(general.MarkdownExtensions)
            _loadedLogLevel = general.LogLevel
            _loadedUiFontFamily = UiFont.NormalizeFamily(general.UiFontFamily)
            _loadedUiFontSize = UiFont.ClampSize(general.UiFontSize)
            _loadedCheckForUpdates = general.CheckForUpdates
            _loadedUpdateFromFolder = general.UpdateFromFolder
            Dim updateFolder As String = If(general.UpdateFolder, "")
            _loadedUpdateFolder = If(GeneralSettings.NormalizeUpdateFolder(updateFolder), updateFolder.Trim())
            FixedFolderRadioButton.Checked = _loadedStartupFolder.Length > 0
            LastFolderRadioButton.Checked = _loadedStartupFolder.Length = 0
            StartupFolderTextBox.Text = _loadedStartupFolder
            UpdateStartupControls()
            ReuseViewerCheckBox.Checked = _loadedReuse
            ExtensionsTextBox.Text = String.Join(" ", _loadedExtensions)
            LogLevelComboBox.SelectedIndex = Math.Max(0, Array.IndexOf(LogLevelChoices, _loadedLogLevel))
            UiFontComboBox.Text = _loadedUiFontFamily
            UiFontSizeUpDown.Value = CDec(_loadedUiFontSize)
            CheckForUpdatesCheckBox.Checked = _loadedCheckForUpdates
            FolderSourceRadioButton.Checked = _loadedUpdateFromFolder
            GitHubSourceRadioButton.Checked = Not _loadedUpdateFromFolder
            UpdateFolderTextBox.Text = _loadedUpdateFolder
            CurrentVersionLabel.Text = "今の版: " & Core.Update.UpdateCheck.VersionText(UpdateCoordinator.CurrentVersion)
        Finally
            _loading = False
        End Try
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>起動時のフォルダと拡張子の入力を確かめる（使えなければ、知らせて入力欄へ戻る）。</summary>
    Friend Function ValidateChanges() As Boolean Implements ISettingsPage.ValidateChanges
        If FixedFolderRadioButton.Checked Then
            Dim folder As String = GeneralSettings.NormalizeStartupFolder(StartupFolderTextBox.Text)
            If String.IsNullOrEmpty(folder) Then
                ShowError("起動時のフォルダは、絶対パス（例: D:\work・\\server\share\docs）で指定してください。", StartupFolderTextBox)
                Return False
            End If
        End If
        Dim invalid As New List(Of String)()
        Dim parsed As List(Of String) = ExtensionLists.Parse(ExtensionsTextBox.Text, invalid)
        If invalid.Count > 0 Then
            ShowError("拡張子にできない語があります: " & String.Join("、", invalid) & vbCrLf & "（「.md」や「markdown」のように、空白で区切って入力してください）", ExtensionsTextBox)
            Return False
        End If
        If parsed.Count = 0 Then
            ShowError("Markdown の拡張子を 1 つ以上入力してください（「既定に戻す」で既定の一覧に戻せます）。", ExtensionsTextBox)
            Return False
        End If
        ' 配布フォルダ（02 §11.5）: 使えない形は取得元によらず止める（GitHub のときは写す先になるため）。空は、取得元が配布フォルダのときだけ止める
        Dim problem As String = UpdateFolderProblem()
        If problem IsNot Nothing Then
            ShowError(problem, UpdateFolderTextBox)
            Return False
        End If
        If FolderSourceRadioButton.Checked AndAlso UpdateFolderKey().Length = 0 Then
            ShowError("取得元を配布フォルダにするときは、配布フォルダを指定してください。", UpdateFolderTextBox)
            Return False
        End If
        Return True
    End Function

    ''' <summary>配布フォルダの欄が使えない形なら、そのわけ（使える・空なら Nothing）。</summary>
    Private Function UpdateFolderProblem() As String
        If GeneralSettings.NormalizeUpdateFolder(UpdateFolderTextBox.Text) IsNot Nothing Then Return Nothing
        Return "配布フォルダは、ドライブか UNC の絶対パス（例: \\server\share\MarkdownExplorer）で指定してください。"
    End Function

    Friend Sub ApplyTo(settings As AppSettings) Implements ISettingsPage.ApplyTo
        Dim general As GeneralSettings = settings.General
        ' 入力は ValidateChanges で確かめた後（使えない入力なら、今の値を残す）
        If StartupFolderKey() <> _loadedStartupFolder Then
            Dim folder As String = If(FixedFolderRadioButton.Checked, GeneralSettings.NormalizeStartupFolder(StartupFolderTextBox.Text), "")
            If folder IsNot Nothing Then general.StartupFolder = If(folder.Length = 0, Nothing, folder)
        End If
        general.ReuseViewerWindow = ReuseViewerCheckBox.Checked
        _extensionsChanged = ExtensionsChanged()
        If _extensionsChanged Then
            Dim parsed As List(Of String) = ExtensionLists.Parse(ExtensionsTextBox.Text, New List(Of String)())
            ' リストは入れ替える（ほかのスレッドが読んでいる間に、中身を変えない）
            If parsed.Count > 0 Then general.MarkdownExtensions = parsed
        End If
        Dim level As LogLevel = SelectedLogLevel()
        _logLevelChanged = level <> general.LogLevel
        general.LogLevel = level
        Dim family As String = UiFont.NormalizeFamily(UiFontComboBox.Text)
        Dim size As Single = UiFont.ClampSize(CSng(UiFontSizeUpDown.Value))
        _uiFontChanged = Not String.Equals(family, general.UiFontFamily, StringComparison.Ordinal) OrElse size <> general.UiFontSize
        general.UiFontFamily = family
        general.UiFontSize = size
        ' 更新の確認（02 §11.1。M4-65）。欄を変えたときだけ書く。飛ばした版（SkippedUpdateVersion）は、更新のダイアログだけが書く
        If CheckForUpdatesCheckBox.Checked <> _loadedCheckForUpdates Then general.CheckForUpdates = CheckForUpdatesCheckBox.Checked
        ' 取得元と配布フォルダ（02 §11.5。M4-93）。欄を変えたときだけ書く（入力は ValidateChanges で確かめた後）
        If FolderSourceRadioButton.Checked <> _loadedUpdateFromFolder Then general.UpdateFromFolder = FolderSourceRadioButton.Checked
        If UpdateFolderKey() <> _loadedUpdateFolder Then
            Dim folder As String = GeneralSettings.NormalizeUpdateFolder(UpdateFolderTextBox.Text)
            If folder IsNot Nothing Then general.UpdateFolder = If(folder.Length = 0, Nothing, folder)
        End If
    End Sub

    ''' <summary>
    ''' 取り込んだ設定の値を、変更として入れる（設定のインポート。M3-45）。起動時のフォルダと更新の設定（確かめるか・取得元・配布フォルダ）は端末ごとの値なので、
    ''' 触らない（02 §10・§11.5）。
    ''' </summary>
    Friend Sub ImportFrom(settings As AppSettings) Implements ISettingsPage.ImportFrom
        Dim general As GeneralSettings = settings.General
        ReuseViewerCheckBox.Checked = general.ReuseViewerWindow
        ExtensionsTextBox.Text = String.Join(" ", general.MarkdownExtensions)
        LogLevelComboBox.SelectedIndex = Math.Max(0, Array.IndexOf(LogLevelChoices, general.LogLevel))
        UiFontComboBox.Text = UiFont.NormalizeFamily(general.UiFontFamily)
        UiFontSizeUpDown.Value = CDec(UiFont.ClampSize(general.UiFontSize))
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>
    ''' 動いている部品に効かせる: ログの詳細度はすぐ記録に、Markdown の拡張子は本文索引の突き合わせ（足した拡張子のファイルを取り込み、外した拡張子のファイルを
    ''' 除く。M3-03a）と、開いているプレビューの出し直しに。起動時のフォルダ・ビューワの使い回しは、次に開くときに設定を読む。
    ''' </summary>
    Friend Sub AfterApplied() Implements ISettingsPage.AfterApplied
        Dim extensions As Boolean = _extensionsChanged
        Dim levelChanged As Boolean = _logLevelChanged
        Dim fontChanged As Boolean = _uiFontChanged
        _extensionsChanged = False
        _logLevelChanged = False
        _uiFontChanged = False
        If fontChanged Then ApplyUiFontToWindows()
        If levelChanged Then
            AppServices.ApplyLogLevel()
            AppServices.Log.Write(LogLevel.Info, "ログの詳細度を変えた: " & AppServices.Settings.General.LogLevel.ToString())
        End If
        If Not extensions Then Return
        AppServices.Log.Write(LogLevel.Info, "Markdown の拡張子を変えた: " & String.Join(" ", AppServices.Settings.General.MarkdownExtensions))
        If AppServices.FullText IsNot Nothing Then AppServices.FullText.RequestReconcile()
        For Each window As ExplorerForm In Application.OpenForms.OfType(Of ExplorerForm)().ToList()
            Try
                window.PreviewSettingsChanged()
            Catch ex As Exception
                ' 想定外（記録して、ほかのウィンドウには効かせる）
                AppServices.Log.Write(LogLevel.Error, "Markdown の拡張子を、開いているウィンドウへ渡せなかった", ex)
            End Try
        Next
    End Sub

    ''' <summary>
    ''' 画面のフォントを、開いているエクスプローラ・ビューワ・クイックオープンに当てる（02 §10、M4-12）。設定ウィンドウは、適用の途中で配置が変わらない
    ''' ように、次に開いたときから。
    ''' </summary>
    Private Shared Sub ApplyUiFontToWindows()
        AppServices.Log.Write(LogLevel.Info, String.Format(Globalization.CultureInfo.InvariantCulture, "画面のフォントを変えた: {0} {1}pt",
                                                           AppServices.Settings.General.UiFontFamily, AppServices.Settings.General.UiFontSize))
        For Each window As Form In Application.OpenForms.Cast(Of Form)().ToList()
            If Not (TypeOf window Is ExplorerForm OrElse TypeOf window Is ViewerForm OrElse TypeOf window Is QuickOpenForm) Then Continue For
            Try
                UiFonts.Apply(window, scaleLayout:=TypeOf window Is QuickOpenForm)
            Catch ex As Exception
                ' 想定外（記録して、ほかのウィンドウには効かせる）
                AppServices.Log.Write(LogLevel.Error, "画面のフォントを、開いているウィンドウへ当てられなかった", ex)
            End Try
        Next
    End Sub

    ''' <summary>一覧で選んでいるログの詳細度。</summary>
    Private Function SelectedLogLevel() As LogLevel
        Dim index As Integer = LogLevelComboBox.SelectedIndex
        Return If(index >= 0 AndAlso index < LogLevelChoices.Length, LogLevelChoices(index), LogLevel.Info)
    End Function

    ''' <summary>固定のフォルダを選んでいるときだけ、入力欄と「参照...」を使えるようにする。</summary>
    Private Sub UpdateStartupControls()
        StartupFolderTextBox.Enabled = FixedFolderRadioButton.Checked
        BrowseStartupButton.Enabled = FixedFolderRadioButton.Checked
    End Sub

    ''' <summary>使えない入力を知らせ、その入力欄へ戻る。</summary>
    Private Sub ShowError(message As String, target As Control)
        MessageBox.Show(FindForm(), message, "設定 - MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        If Not IsDisposed AndAlso target.CanFocus Then target.Focus()
    End Sub

    ''' <summary>2 つの選択肢は別の入れ物にあるので、片方を選んだら、もう片方を外す。</summary>
    Private Sub LastFolderRadioButton_CheckedChanged(sender As Object, e As EventArgs) Handles LastFolderRadioButton.CheckedChanged
        If LastFolderRadioButton.Checked Then FixedFolderRadioButton.Checked = False
        UpdateStartupControls()
        Changed(sender, e)
    End Sub

    Private Sub FixedFolderRadioButton_CheckedChanged(sender As Object, e As EventArgs) Handles FixedFolderRadioButton.CheckedChanged
        If FixedFolderRadioButton.Checked Then LastFolderRadioButton.Checked = False
        UpdateStartupControls()
        Changed(sender, e)
    End Sub

    ''' <summary>「参照...」: フォルダを選ぶ画面で選んだフォルダを入れる（適用したときに効く）。</summary>
    Private Sub BrowseStartupButton_Click(sender As Object, e As EventArgs) Handles BrowseStartupButton.Click
        Dim picked As String
        Try
            ' 最初に開くフォルダは渡さない（ネットワークの場所を、開く前に UI スレッドで待たないように）
            picked = FolderPicker.Pick(FindForm(), "起動時のフォルダを選ぶ", Nothing)
        Catch ex As Exception When TypeOf ex Is COMException OrElse TypeOf ex Is InvalidCastException
            AppServices.Log.Write(LogLevel.Warning, "フォルダを選ぶ画面を出せなかった", ex)
            ShowError("フォルダを選ぶ画面を出せませんでした。パスを入力してください。", StartupFolderTextBox)
            Return
        End Try
        If picked IsNot Nothing Then StartupFolderTextBox.Text = picked
    End Sub

    Private Sub ExportSettingsButton_Click(sender As Object, e As EventArgs) Handles ExportSettingsButton.Click
        RaiseEvent ExportRequested(Me, EventArgs.Empty)
    End Sub

    Private Sub ImportSettingsButton_Click(sender As Object, e As EventArgs) Handles ImportSettingsButton.Click
        RaiseEvent ImportRequested(Me, EventArgs.Empty)
    End Sub

    ''' <summary>フォントの一覧を作業のスレッドで作り（アプリで 1 度だけ）、欄に並べる（02 §10、M4-13）。</summary>
    Private Async Sub GeneralSettingsPage_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        ShowUiFontSample()
        Dim names As IReadOnlyList(Of String) = Nothing
        Try
            names = Await FontChoice.NamesAsync()
        Catch ex As Exception
            ' 想定外（記録して、一覧なしで続ける。欄に打って入れることはできる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "フォントの一覧を作れなかった", ex)
            Return
        End Try
        If IsDisposed Then Return
        Dim loading As Boolean = _loading
        _loading = True
        Try
            FontChoice.Fill(UiFontComboBox, names)
        Finally
            _loading = loading
        End Try
    End Sub

    Private Sub UiFontSample_Changed(sender As Object, e As EventArgs) Handles UiFontComboBox.TextChanged, UiFontSizeUpDown.ValueChanged,
                                                                            Me.DpiChangedAfterParent
        ShowUiFontSample()
    End Sub

    ''' <summary>画面のフォントの見本を、欄のフォントと大きさで出す（使えないフォントは、当てるときと同じ代わりの書体〔Meiryo UI など。M4-26〕で出す）。</summary>
    Private Sub ShowUiFontSample()
        FontChoice.ShowSample(UiFontSampleLabel, UiFont.NormalizeFamily(UiFontComboBox.Text), UiFonts.Resolve(Nothing), CSng(UiFontSizeUpDown.Value), _uiFontSample)
    End Sub

    Private Sub GeneralSettingsPage_Disposed(sender As Object, e As EventArgs) Handles Me.Disposed
        If _uiFontSample IsNot Nothing Then _uiFontSample.Dispose()
        _uiFontSample = Nothing
    End Sub

    ''' <summary>Markdown の拡張子を、既定の一覧に戻す（適用したときに効く）。</summary>
    Private Sub ResetExtensionsButton_Click(sender As Object, e As EventArgs) Handles ResetExtensionsButton.Click
        ExtensionsTextBox.Text = String.Join(" ", New GeneralSettings().MarkdownExtensions)
    End Sub

    ''' <summary>
    ''' 「今すぐ確かめる」（02 §11.1・§11.5）: OK・適用を待たずに、ページに今入っている取得元・配布フォルダで、すぐ確かめる（チェックボックスの ON/OFF によらない）。
    ''' 配布フォルダの欄が使えない形なら、わけを出して確かめない。
    ''' </summary>
    Private Async Sub CheckNowButton_Click(sender As Object, e As EventArgs) Handles CheckNowButton.Click
        Dim problem As String = UpdateFolderProblem()
        If problem IsNot Nothing Then
            ShowError(problem, UpdateFolderTextBox)
            Return
        End If
        CheckNowButton.Enabled = False
        Try
            Await UpdateCoordinator.CheckNowAsync(FindForm(), New UpdateSource(FolderSourceRadioButton.Checked, UpdateFolderTextBox.Text))
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "更新の確認の途中で想定外のエラー", ex)
            If Not IsDisposed Then MessageBox.Show(FindForm(), "新しい版を確かめられませんでした（" & ex.Message & "）。", "MarkdownExplorer の更新", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        Finally
            If Not IsDisposed Then CheckNowButton.Enabled = True
        End Try
    End Sub

    ''' <summary>「参照...」（配布フォルダ）: フォルダを選ぶ画面で選んだフォルダを入れる（適用したときに効く）。</summary>
    Private Sub BrowseUpdateFolderButton_Click(sender As Object, e As EventArgs) Handles BrowseUpdateFolderButton.Click
        Dim picked As String
        Try
            ' 最初に開くフォルダは渡さない（ネットワークの場所を、開く前に UI スレッドで待たないように）
            picked = FolderPicker.Pick(FindForm(), "配布フォルダを選ぶ", Nothing)
        Catch ex As Exception When TypeOf ex Is COMException OrElse TypeOf ex Is InvalidCastException
            AppServices.Log.Write(LogLevel.Warning, "フォルダを選ぶ画面を出せなかった", ex)
            ShowError("フォルダを選ぶ画面を出せませんでした。パスを入力してください。", UpdateFolderTextBox)
            Return
        End Try
        If picked IsNot Nothing Then UpdateFolderTextBox.Text = picked
    End Sub

    Private Sub Changed(sender As Object, e As EventArgs) Handles StartupFolderTextBox.TextChanged, ReuseViewerCheckBox.CheckedChanged, ExtensionsTextBox.TextChanged,
                                                                  LogLevelComboBox.SelectedIndexChanged, UiFontComboBox.TextChanged, UiFontSizeUpDown.ValueChanged,
                                                                  CheckForUpdatesCheckBox.CheckedChanged, GitHubSourceRadioButton.CheckedChanged,
                                                                  FolderSourceRadioButton.CheckedChanged, UpdateFolderTextBox.TextChanged
        If _loading Then Return
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

End Class
