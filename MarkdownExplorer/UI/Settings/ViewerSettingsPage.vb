Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Core.Viewer

''' <summary>
''' 設定ウィンドウの「ビューワ」ページ（02 §7.4・§7.5・§10。M3-39）。スタイル（M4-14）・配色・独自 CSS・改行の扱いはプレビューとビューワの両方に、フォント・文字サイズ・外部の
''' 画像（ビューワ）はビューワだけに効く（07 §1 #117・#119・#150・#151）。適用したら、開いているプレビュー・ビューワにすぐ効かせる。設定ウィンドウを開いている
''' 間にビューワの［配色］で配色を変えたら、ページの値を合わせ、古い配色を書き戻さない（07 §1 #152）。配置と表示文字列はデザイナにあり、ここには設定の
''' 読み書きと表示のロジックだけを書く。
''' </summary>
Public Class ViewerSettingsPage
    Implements ISettingsPage

    ''' <summary>スタイルの一覧の並び（デザイナの Items と同じ順）。</summary>
    Private Shared ReadOnly StyleChoices As MarkdownStyle() = {MarkdownStyle.Readable, MarkdownStyle.GitHub}

    ''' <summary>配色の一覧の並び（デザイナの Items と同じ順）。</summary>
    Private Shared ReadOnly ThemeChoices As ViewerTheme() = {ViewerTheme.System, ViewerTheme.Light, ViewerTheme.Dark}

    ''' <summary>設定から読み込んでいる途中（変更として数えない）。</summary>
    Private _loading As Boolean

    ''' <summary>読み込んだときの値（変更があるかを比べる）。</summary>
    Private _loadedStyle As MarkdownStyle
    Private _loadedTheme As ViewerTheme
    Private _loadedCss As String = ""
    Private _loadedFont As String = ""
    Private _loadedSize As Integer?
    Private _loadedLineBreaks As Boolean
    Private _loadedImages As Boolean

    ''' <summary>適用したときに変わったもの（適用の後で、開いているウィンドウに効かせる）。</summary>
    Private _themeChanged As Boolean
    Private _cssChanged As Boolean
    Private _fontChanged As Boolean
    Private _lineBreaksChanged As Boolean
    Private _imagesChanged As Boolean

    ''' <summary>ビューワの［配色］の変更を見ている（ページのハンドルを作ってから、壊すまで）。</summary>
    Private _watchingTheme As Boolean

    ''' <summary>ビューワのフォントの見本に作ったフォント（替えたら・閉じたら解放する）。</summary>
    Private _fontSample As Font

    Public Sub New()
        InitializeComponent()
    End Sub

    Public Event DirtyChanged As EventHandler Implements ISettingsPage.DirtyChanged

    Public ReadOnly Property IsDirty As Boolean Implements ISettingsPage.IsDirty
        Get
            Return SelectedStyle() <> _loadedStyle OrElse SelectedTheme() <> _loadedTheme OrElse CssPathTextBox.Text.Trim() <> _loadedCss OrElse FontComboBox.Text.Trim() <> _loadedFont OrElse
                   Not Nullable.Equals(SelectedSize(), _loadedSize) OrElse LineBreaksCheckBox.Checked <> _loadedLineBreaks OrElse ImagesCheckBox.Checked <> _loadedImages
        End Get
    End Property

    Friend Sub LoadFrom(settings As AppSettings) Implements ISettingsPage.LoadFrom
        _loading = True
        Try
            Dim viewer As ViewerSettings = settings.Viewer
            _loadedStyle = viewer.Style
            _loadedTheme = viewer.Theme
            _loadedCss = StylePathOf(viewer)
            _loadedFont = If(viewer.FontFamily, "").Trim()
            _loadedSize = If(viewer.FontSize.HasValue, Math.Max(ViewerFont.MinSize, Math.Min(ViewerFont.MaxSize, viewer.FontSize.Value)), CType(Nothing, Integer?))
            _loadedLineBreaks = viewer.HardLineBreaks
            _loadedImages = viewer.LoadExternalImages
            StyleComboBox.SelectedIndex = Math.Max(0, Array.IndexOf(StyleChoices, _loadedStyle))
            ThemeComboBox.SelectedIndex = Math.Max(0, Array.IndexOf(ThemeChoices, _loadedTheme))
            CssPathTextBox.Text = _loadedCss
            FontComboBox.Text = _loadedFont
            SizeCheckBox.Checked = _loadedSize.HasValue
            SizeUpDown.Value = If(_loadedSize, ViewerFont.DefaultSize)
            SizeUpDown.Enabled = _loadedSize.HasValue
            LineBreaksCheckBox.Checked = _loadedLineBreaks
            ImagesCheckBox.Checked = _loadedImages
        Finally
            _loading = False
        End Try
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>独自 CSS のパスとフォントの名前を確かめる（使えなければ、知らせて入力欄へ戻る）。</summary>
    Friend Function ValidateChanges() As Boolean Implements ISettingsPage.ValidateChanges
        Dim css As String = UserStyleSheet.NormalizeSettingPath(CssPathTextBox.Text)
        If css Is Nothing OrElse (css.Length > 0 AndAlso UserStyleCatalog.SplitLegacyPath(css) Is Nothing) Then
            ShowError("独自 CSS のファイルは、絶対パスの .css のファイル（例: C:\styles\my.css）で指定してください。", CssPathTextBox)
            Return False
        End If
        Dim problem As String = Nothing
        If ViewerFont.ValidateFamily(FontComboBox.Text, problem) Is Nothing Then
            ShowError(problem, FontComboBox)
            Return False
        End If
        Return True
    End Function

    Friend Sub ApplyTo(settings As AppSettings) Implements ISettingsPage.ApplyTo
        Dim viewer As ViewerSettings = settings.Viewer
        ' スタイルは、このページで変えたときだけ書く（設定ファイルの知らない名前を、ほかの項目の適用で書き換えない）
        Dim style As MarkdownStyle = SelectedStyle()
        If style <> _loadedStyle Then viewer.Style = style
        ' 配色は、このページで変えたときだけ書く（開いている間にビューワの［配色］で変えた値を、古い値で上書きしない。07 §1 #152）
        Dim theme As ViewerTheme = SelectedTheme()
        _themeChanged = theme <> _loadedTheme AndAlso theme <> viewer.Theme
        If theme <> _loadedTheme Then viewer.Theme = theme
        ' 入力は ValidateChanges で確かめた後（使えない入力なら、今の値を残す）
        ' 独自 CSS の欄のパスを、スタイルのフォルダと独自スタイルの名前にして書く（02 §7.8。画面は M4-75a で独自スタイルの一覧にする）。欄を変えていなければ
        ' 書かない（既定のフォルダを絶対パスで残さない）。変えたら、移せなかった M4 までの独自 CSS のパスは消す（次の起動で移し直して、選んだ値を戻さない）
        Dim before As String = StylePathOf(viewer)
        Dim css As String = UserStyleSheet.NormalizeSettingPath(CssPathTextBox.Text)
        If css IsNot Nothing AndAlso Not String.Equals(css, _loadedCss, StringComparison.OrdinalIgnoreCase) Then
            If css.Length = 0 Then
                viewer.UserStyle = Nothing
                viewer.CustomCss = Nothing
            Else
                Dim location As UserStyleLocation = UserStyleCatalog.SplitLegacyPath(css)
                If location IsNot Nothing Then
                    ' 既定のフォルダなら空（既定）として書く（02 §7.8）
                    viewer.StylesFolder = If(String.Equals(location.Folder, AppServices.Paths.StylesFolder, StringComparison.OrdinalIgnoreCase), Nothing, location.Folder)
                    viewer.UserStyle = location.Name
                    viewer.CustomCss = Nothing
                End If
            End If
        End If
        _cssChanged = Not String.Equals(StylePathOf(viewer), before, StringComparison.OrdinalIgnoreCase)
        Dim problem As String = Nothing
        Dim font As String = If(ViewerFont.ValidateFamily(FontComboBox.Text, problem), If(viewer.FontFamily, "").Trim())
        Dim size As Integer? = SelectedSize()
        _fontChanged = font <> If(viewer.FontFamily, "").Trim() OrElse Not Nullable.Equals(size, viewer.FontSize)
        viewer.FontFamily = If(font.Length = 0, Nothing, font)
        viewer.FontSize = size
        _lineBreaksChanged = LineBreaksCheckBox.Checked <> viewer.HardLineBreaks
        viewer.HardLineBreaks = LineBreaksCheckBox.Checked
        _imagesChanged = ImagesCheckBox.Checked <> viewer.LoadExternalImages
        viewer.LoadExternalImages = ImagesCheckBox.Checked
    End Sub

    ''' <summary>取り込んだ設定の値を、変更として入れる（設定のインポート。M3-45）。独自 CSS のパスは端末ごとの値なので、触らない。</summary>
    Friend Sub ImportFrom(settings As AppSettings) Implements ISettingsPage.ImportFrom
        Dim viewer As ViewerSettings = settings.Viewer
        StyleComboBox.SelectedIndex = Math.Max(0, Array.IndexOf(StyleChoices, viewer.Style))
        ThemeComboBox.SelectedIndex = Math.Max(0, Array.IndexOf(ThemeChoices, viewer.Theme))
        FontComboBox.Text = If(viewer.FontFamily, "").Trim()
        SizeCheckBox.Checked = viewer.FontSize.HasValue
        If viewer.FontSize.HasValue Then SizeUpDown.Value = Math.Max(ViewerFont.MinSize, Math.Min(ViewerFont.MaxSize, viewer.FontSize.Value))
        LineBreaksCheckBox.Checked = viewer.HardLineBreaks
        ImagesCheckBox.Checked = viewer.LoadExternalImages
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>
    ''' 開いているプレビュー・ビューワに、変わった設定を効かせる。独自スタイルを替えたら、読み直させ（替わったら <see cref="UserStyleService"/> が開いている
    ''' ウィンドウへ配る。M4-74）、読めなければ知らせる。
    ''' </summary>
    Friend Sub AfterApplied() Implements ISettingsPage.AfterApplied
        Dim theme As Boolean = _themeChanged
        Dim css As Boolean = _cssChanged
        Dim font As Boolean = _fontChanged
        Dim lineBreaks As Boolean = _lineBreaksChanged
        Dim images As Boolean = _imagesChanged
        _themeChanged = False
        _cssChanged = False
        _fontChanged = False
        _lineBreaksChanged = False
        _imagesChanged = False
        For Each window As Form In Application.OpenForms.Cast(Of Form)().ToList()
            Try
                Dim explorer As ExplorerForm = TryCast(window, ExplorerForm)
                If explorer IsNot Nothing Then explorer.ViewerSettingsChanged(theme, lineBreaks)
                Dim viewerWindow As ViewerForm = TryCast(window, ViewerForm)
                If viewerWindow IsNot Nothing Then viewerWindow.ViewerSettingsChanged(theme, font, lineBreaks, images)
            Catch ex As Exception
                ' 想定外（記録して、ほかのウィンドウには効かせる。設定は保存済みで、ウィンドウを開き直せば効く）
                AppServices.Log.Write(LogLevel.Error, "ビューワの設定を、開いているウィンドウへ渡せなかった", ex)
            End Try
        Next
        If css Then CheckUserStyle()
    End Sub

    ''' <summary>
    ''' 独自スタイルを読み直させ（替わったら、開いているウィンドウへ配られる）、選んでいるものを読めなければ知らせる（UI スレッドの外で読む。設定ウィンドウを
    ''' 閉じた後でも知らせる）。
    ''' </summary>
    Private Async Sub CheckUserStyle()
        Try
            Dim snapshot As UserStyleService.Snapshot = Await AppServices.UserStyles.RefreshAsync(rewatch:=True)
            Dim notice As String = snapshot.Notice
            If notice Is Nothing Then Return
            Dim message As String = notice & "。" & vbCrLf & UserStyleCatalog.PathFor(snapshot.Folder, snapshot.Name)
            If IsDisposed Then
                MessageBox.Show(message, "設定 - MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Else
                MessageBox.Show(FindForm(), message, "設定 - MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            End If
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "独自スタイルを確かめられなかった", ex)
        End Try
    End Sub

    ''' <summary>設定の独自スタイルのファイルのパス（選んでいなければ空。独自 CSS の欄に出す。M4-75 までのつなぎ）。</summary>
    Private Shared Function StylePathOf(viewer As ViewerSettings) As String
        Dim name As String = If(viewer.UserStyle, "").Trim()
        If UserStyleCatalog.CheckName(name) <> UserStyleNameProblem.None Then Return ""
        Return UserStyleCatalog.PathFor(UserStyleCatalog.ResolveFolder(viewer.StylesFolder, AppServices.Paths.StylesFolder), name)
    End Function

    ''' <summary>一覧で選んでいるスタイル。</summary>
    Private Function SelectedStyle() As MarkdownStyle
        Dim index As Integer = StyleComboBox.SelectedIndex
        Return If(index >= 0 AndAlso index < StyleChoices.Length, StyleChoices(index), MarkdownStyle.Readable)
    End Function

    ''' <summary>一覧で選んでいる配色。</summary>
    Private Function SelectedTheme() As ViewerTheme
        Dim index As Integer = ThemeComboBox.SelectedIndex
        Return If(index >= 0 AndAlso index < ThemeChoices.Length, ThemeChoices(index), ViewerTheme.System)
    End Function

    ''' <summary>指定した文字サイズ（指定しないなら Nothing）。</summary>
    Private Function SelectedSize() As Integer?
        Return If(SizeCheckBox.Checked, CInt(SizeUpDown.Value), CType(Nothing, Integer?))
    End Function

    ''' <summary>使えない入力を知らせ、その入力欄へ戻る。</summary>
    Private Sub ShowError(message As String, target As Control)
        MessageBox.Show(FindForm(), message, "設定 - MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        If Not IsDisposed AndAlso target.CanFocus Then target.Focus()
    End Sub

    ''' <summary>「参照...」: CSS のファイルを選ぶ。</summary>
    Private Sub BrowseCssButton_Click(sender As Object, e As EventArgs) Handles BrowseCssButton.Click
        Using dialog As New OpenFileDialog() With {
            .Title = "独自 CSS のファイルを選ぶ",
            .Filter = "CSS ファイル (*.css)|*.css|すべてのファイル (*.*)|*.*",
            .CheckFileExists = True,
            .RestoreDirectory = True}
            If dialog.ShowDialog(FindForm()) = DialogResult.OK Then CssPathTextBox.Text = dialog.FileName
        End Using
    End Sub

    Private Sub SizeCheckBox_CheckedChanged(sender As Object, e As EventArgs) Handles SizeCheckBox.CheckedChanged
        SizeUpDown.Enabled = SizeCheckBox.Checked
    End Sub

    ''' <summary>フォントの一覧を作業のスレッドで作り（アプリで 1 度だけ）、欄に並べる（02 §10、M4-13）。</summary>
    Private Async Sub ViewerSettingsPage_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        ShowFontSample()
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
            FontChoice.Fill(FontComboBox, names)
        Finally
            _loading = loading
        End Try
    End Sub

    Private Sub FontSample_Changed(sender As Object, e As EventArgs) Handles FontComboBox.TextChanged, SizeCheckBox.CheckedChanged, SizeUpDown.ValueChanged,
                                                                          StyleComboBox.SelectedIndexChanged, Me.DpiChangedAfterParent
        ShowFontSample()
    End Sub

    ''' <summary>
    ''' ビューワのフォントの見本を、欄のフォントと文字サイズ（px を pt にする）で出す。空・入っていないフォント（CSS の総称名など）は、選んでいるスタイルの
    ''' 既定のフォントで出す（ラベルで出すので、ページの描き方とはわずかに違う）。
    ''' </summary>
    Private Sub ShowFontSample()
        Dim pixels As Integer = If(SizeCheckBox.Checked, CInt(SizeUpDown.Value), ViewerFont.DefaultSize)
        FontChoice.ShowSample(FontSampleLabel, FontComboBox.Text, DefaultSampleFamily(SelectedStyle()), pixels * 0.75F, _fontSample)
    End Sub

    ''' <summary>スタイルの既定のフォントのうち、入っている最初のもの（見本に使う。どれもなければ最後のもの）。</summary>
    Private Shared Function DefaultSampleFamily(style As MarkdownStyle) As String
        Dim families As IReadOnlyList(Of String) = ViewerFont.DefaultFamilies(style)
        For Each family As String In families
            If FontChoice.Find(family) IsNot Nothing Then Return family
        Next
        Return families(families.Count - 1)
    End Function

    ''' <summary>ページのハンドルを作った（初めてページを開いた）。ビューワの［配色］の変更を見始める。</summary>
    Private Sub ViewerSettingsPage_HandleCreated(sender As Object, e As EventArgs) Handles Me.HandleCreated
        If RecreatingHandle OrElse _watchingTheme Then Return
        AddHandler AppServices.ViewerThemeChanged, AddressOf AppServices_ViewerThemeChanged
        _watchingTheme = True
        ' ハンドルがない間に変わっていたら、ここで合わせる
        SyncTheme()
    End Sub

    Private Sub ViewerSettingsPage_HandleDestroyed(sender As Object, e As EventArgs) Handles Me.HandleDestroyed
        If RecreatingHandle Then Return
        StopWatchingTheme()
    End Sub

    Private Sub ViewerSettingsPage_Disposed(sender As Object, e As EventArgs) Handles Me.Disposed
        StopWatchingTheme()
        If _fontSample IsNot Nothing Then _fontSample.Dispose()
        _fontSample = Nothing
    End Sub

    Private Sub StopWatchingTheme()
        If Not _watchingTheme Then Return
        RemoveHandler AppServices.ViewerThemeChanged, AddressOf AppServices_ViewerThemeChanged
        _watchingTheme = False
    End Sub

    Private Sub AppServices_ViewerThemeChanged(sender As Object, e As EventArgs)
        If IsDisposed Then Return
        SyncTheme()
    End Sub

    ''' <summary>
    ''' 設定の配色（ビューワの［配色］で変えたもの）に合わせる。このページで配色を変えていなければ、一覧も合わせる。変えていれば、その選択を残す（適用すれば、
    ''' その配色にする）。
    ''' </summary>
    Private Sub SyncTheme()
        Dim current As ViewerTheme = AppServices.Settings.Viewer.Theme
        If current = _loadedTheme Then Return
        Dim edited As Boolean = SelectedTheme() <> _loadedTheme
        _loadedTheme = current
        If Not edited Then
            _loading = True
            Try
                ThemeComboBox.SelectedIndex = Math.Max(0, Array.IndexOf(ThemeChoices, current))
            Finally
                _loading = False
            End Try
        End If
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

    Private Sub Changed(sender As Object, e As EventArgs) Handles StyleComboBox.SelectedIndexChanged, ThemeComboBox.SelectedIndexChanged, CssPathTextBox.TextChanged, FontComboBox.TextChanged,
                                                                  SizeCheckBox.CheckedChanged, SizeUpDown.ValueChanged, LineBreaksCheckBox.CheckedChanged,
                                                                  ImagesCheckBox.CheckedChanged
        If _loading Then Return
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

End Class
