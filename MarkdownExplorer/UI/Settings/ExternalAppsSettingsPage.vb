Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Settings

''' <summary>
''' 設定ウィンドウの「外部アプリ」ページ（02 §5.4・§8・§10。M3-40）。外部エディタとターミナルの、実行ファイルと引数のテンプレート。実行ファイルは絶対パス
''' だけを受け付ける（名前だけで起こさない。02 §5.4）。空なら既定（エディタは使うときに探して入れる。ターミナルは決まった場所を探す）。使うたびに設定を
''' 読むので、適用したら次に起こすときから効く。配置と表示文字列はデザイナにあり、ここには設定の読み書きと表示のロジックだけを書く。
''' </summary>
Public Class ExternalAppsSettingsPage
    Implements ISettingsPage

    ''' <summary>設定から読み込んでいる途中（変更として数えない）。</summary>
    Private _loading As Boolean

    ''' <summary>読み込んだときの値（変更があるかを比べる）。</summary>
    Private _loadedEditorPath As String = ""
    Private _loadedEditorArguments As String = ""
    Private _loadedTerminalPath As String = ""
    Private _loadedTerminalArguments As String = ""

    Public Sub New()
        InitializeComponent()
    End Sub

    Public Event DirtyChanged As EventHandler Implements ISettingsPage.DirtyChanged

    Public ReadOnly Property IsDirty As Boolean Implements ISettingsPage.IsDirty
        Get
            Return EditorPathChanged() OrElse EditorArgumentsChanged() OrElse TerminalPathChanged() OrElse TerminalArgumentsChanged()
        End Get
    End Property

    Friend Sub LoadFrom(settings As AppSettings) Implements ISettingsPage.LoadFrom
        _loading = True
        Try
            Dim apps As ExternalAppsSettings = settings.ExternalApps
            _loadedEditorPath = If(apps.EditorPath, "")
            _loadedEditorArguments = If(apps.EditorArguments, "")
            _loadedTerminalPath = If(apps.TerminalPath, "")
            _loadedTerminalArguments = If(apps.TerminalArguments, "")
            EditorPathTextBox.Text = _loadedEditorPath
            EditorArgumentsTextBox.Text = _loadedEditorArguments
            TerminalPathTextBox.Text = _loadedTerminalPath
            TerminalArgumentsTextBox.Text = _loadedTerminalArguments
        Finally
            _loading = False
        End Try
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>実行ファイルを確かめる（絶対パスでなければ、知らせて入力欄へ戻る）。</summary>
    Friend Function ValidateChanges() As Boolean Implements ISettingsPage.ValidateChanges
        ' 変えた欄だけを確かめる（設定ファイルを手で書き換えた値が、ほかの欄の適用を止めないように）
        If EditorPathChanged() AndAlso ExternalEditor.NormalizeExecutablePath(EditorPathTextBox.Text) Is Nothing Then
            ShowError("外部エディタの実行ファイルは、絶対パス（例: C:\Program Files\Microsoft VS Code\Code.exe）で指定してください。空にすると既定を使います。", EditorPathTextBox)
            Return False
        End If
        If TerminalPathChanged() AndAlso ExternalEditor.NormalizeExecutablePath(TerminalPathTextBox.Text) Is Nothing Then
            ShowError("ターミナルの実行ファイルは、絶対パス（例: C:\Program Files\PowerShell\7\pwsh.exe）で指定してください。空にすると既定を使います。", TerminalPathTextBox)
            Return False
        End If
        Return True
    End Function

    ''' <summary>
    ''' 変えた項目だけを書く（外部エディタの実行ファイルは、初めて使うときに既定を探して設定に入れるので、開いている間に入った値を、空の値で上書きしない）。
    ''' 入力は ValidateChanges で確かめた後（使えない入力なら、今の値を残す）。
    ''' </summary>
    Friend Sub ApplyTo(settings As AppSettings) Implements ISettingsPage.ApplyTo
        Dim apps As ExternalAppsSettings = settings.ExternalApps
        If EditorPathChanged() Then apps.EditorPath = ExecutableOrCurrent(EditorPathTextBox.Text, apps.EditorPath)
        If EditorArgumentsChanged() Then apps.EditorArguments = EmptyToNothing(EditorArgumentsTextBox.Text)
        If TerminalPathChanged() Then apps.TerminalPath = ExecutableOrCurrent(TerminalPathTextBox.Text, apps.TerminalPath)
        If TerminalArgumentsChanged() Then apps.TerminalArguments = EmptyToNothing(TerminalArgumentsTextBox.Text)
    End Sub

    ''' <summary>取り込んだ設定の値を、変更として入れる（設定のインポート。M3-45）。このページの項目はすべて端末ごとの値なので、何もしない。</summary>
    Friend Sub ImportFrom(settings As AppSettings) Implements ISettingsPage.ImportFrom
    End Sub

    Friend Sub AfterApplied() Implements ISettingsPage.AfterApplied
        ' 使うたびに設定を読むので、ここで渡すものはない
    End Sub

    ''' <summary>欄を変えたか（そろえた形どうしで比べる。引用符・前後の空白だけの違い、空白だけの入力は、変えたとみなさない）。</summary>
    Private Function EditorPathChanged() As Boolean
        Return ExecutableKey(EditorPathTextBox.Text) <> ExecutableKey(_loadedEditorPath)
    End Function

    Private Function EditorArgumentsChanged() As Boolean
        Return EditorArgumentsTextBox.Text.Trim() <> _loadedEditorArguments.Trim()
    End Function

    Private Function TerminalPathChanged() As Boolean
        Return ExecutableKey(TerminalPathTextBox.Text) <> ExecutableKey(_loadedTerminalPath)
    End Function

    Private Function TerminalArgumentsChanged() As Boolean
        Return TerminalArgumentsTextBox.Text.Trim() <> _loadedTerminalArguments.Trim()
    End Function

    ''' <summary>実行ファイルを比べるための形（そろえた形。使えない形なら、前後の空白を除いた入力のまま）。</summary>
    Private Shared Function ExecutableKey(text As String) As String
        Return If(ExternalEditor.NormalizeExecutablePath(text), If(text, "").Trim())
    End Function

    ''' <summary>入力した実行ファイルをそろえた形（空なら Nothing。使えない形なら current のまま）。</summary>
    Private Shared Function ExecutableOrCurrent(text As String, current As String) As String
        Dim path As String = ExternalEditor.NormalizeExecutablePath(text)
        If path Is Nothing Then Return current
        Return If(path.Length = 0, Nothing, path)
    End Function

    ''' <summary>引数のテンプレート（前後の空白を除く。空なら Nothing〔既定〕）。</summary>
    Private Shared Function EmptyToNothing(text As String) As String
        Dim trimmed As String = If(text, "").Trim()
        Return If(trimmed.Length = 0, Nothing, trimmed)
    End Function

    ''' <summary>使えない入力を知らせ、その入力欄へ戻る。</summary>
    Private Sub ShowError(message As String, target As Control)
        MessageBox.Show(FindForm(), message, "設定 - MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        If Not IsDisposed AndAlso target.CanFocus Then target.Focus()
    End Sub

    Private Sub BrowseEditorButton_Click(sender As Object, e As EventArgs) Handles BrowseEditorButton.Click
        BrowseExecutable(EditorPathTextBox, "外部エディタの実行ファイルを選ぶ")
    End Sub

    Private Sub BrowseTerminalButton_Click(sender As Object, e As EventArgs) Handles BrowseTerminalButton.Click
        BrowseExecutable(TerminalPathTextBox, "ターミナルの実行ファイルを選ぶ")
    End Sub

    ''' <summary>実行ファイルを選ぶ画面を出し、選んだら入力欄に入れる（適用したときに効く）。</summary>
    Private Sub BrowseExecutable(target As TextBox, title As String)
        Using dialog As New OpenFileDialog() With {
            .Title = title,
            .Filter = "実行ファイル (*.exe;*.com;*.cmd;*.bat)|*.exe;*.com;*.cmd;*.bat|すべてのファイル (*.*)|*.*",
            .CheckFileExists = True,
            .RestoreDirectory = True}
            If dialog.ShowDialog(FindForm()) = DialogResult.OK Then target.Text = dialog.FileName
        End Using
    End Sub

    Private Sub Changed(sender As Object, e As EventArgs) Handles EditorPathTextBox.TextChanged, EditorArgumentsTextBox.TextChanged, TerminalPathTextBox.TextChanged,
                                                                  TerminalArgumentsTextBox.TextChanged
        If _loading Then Return
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

End Class
