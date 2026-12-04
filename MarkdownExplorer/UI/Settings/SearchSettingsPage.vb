Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Settings

''' <summary>
''' 設定ウィンドウの「検索」ページ（02 §10、03 §3。M3-35）。起動時のモード（前回のモードか固定のモード。02 §3.2）、最大表示件数（名前検索と本文検索）、
''' あいまい検索（02 §3.6）、ひらがなとカタカナの同一視（02 §3.5）。同一視を変えたら、適用した後で名前の索引の検索用の名前を作り直し（M1-41a の申し送り）、
''' 作り直せなければ設定を元に戻して知らせる。配置と表示文字列はデザイナにあり、ここには設定の読み書きと表示のロジックだけを書く。
''' </summary>
Public Class SearchSettingsPage
    Implements ISettingsPage

    ''' <summary>モードの一覧の並び（デザイナの Items と同じ順。先頭は前回のモード）。</summary>
    Private Shared ReadOnly ModeChoices As SearchMode?() = {Nothing, SearchMode.All, SearchMode.Folders, SearchMode.Files, SearchMode.Markdown, SearchMode.Body}

    ''' <summary>設定から読み込んでいる途中（変更として数えない）。</summary>
    Private _loading As Boolean

    ''' <summary>読み込んだときの値（変更があるかを比べる）。</summary>
    Private _loadedMode As SearchMode?
    Private _loadedLimit As Integer
    Private _loadedFuzzy As Boolean
    Private _loadedKana As Boolean

    ''' <summary>適用したときに、同一視を切り替えた（適用の後で、索引を作り直す）。切り替える前の値。</summary>
    Private _kanaBeforeApply As Boolean?

    Public Sub New()
        InitializeComponent()
    End Sub

    Public Event DirtyChanged As EventHandler Implements ISettingsPage.DirtyChanged

    Public ReadOnly Property IsDirty As Boolean Implements ISettingsPage.IsDirty
        Get
            Return Not Nullable.Equals(SelectedMode(), _loadedMode) OrElse CInt(LimitUpDown.Value) <> _loadedLimit OrElse
                   FuzzyCheckBox.Checked <> _loadedFuzzy OrElse KanaCheckBox.Checked <> _loadedKana
        End Get
    End Property

    Friend Sub LoadFrom(settings As AppSettings) Implements ISettingsPage.LoadFrom
        _loading = True
        Try
            Dim search As SearchSettings = settings.Search
            _loadedMode = search.StartupMode
            _loadedLimit = search.ResultLimit
            _loadedFuzzy = search.FuzzySearch
            _loadedKana = search.UnifyKana
            ModeComboBox.SelectedIndex = Math.Max(0, Array.IndexOf(ModeChoices, _loadedMode))
            LimitUpDown.Value = Math.Max(LimitUpDown.Minimum, Math.Min(LimitUpDown.Maximum, _loadedLimit))
            FuzzyCheckBox.Checked = _loadedFuzzy
            KanaCheckBox.Checked = _loadedKana
        Finally
            _loading = False
        End Try
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

    Friend Function ValidateChanges() As Boolean Implements ISettingsPage.ValidateChanges
        ' 選べる値だけなので、誤りはない
        Return True
    End Function

    Friend Sub ApplyTo(settings As AppSettings) Implements ISettingsPage.ApplyTo
        Dim search As SearchSettings = settings.Search
        ' 変えていなければ書かない（設定ファイルの知らないモードの名前〔新しい版のもの〕を、ほかの項目の適用で消さないように）
        If Not Nullable.Equals(SelectedMode(), _loadedMode) Then search.StartupMode = SelectedMode()
        search.ResultLimit = CInt(LimitUpDown.Value)
        search.FuzzySearch = FuzzyCheckBox.Checked
        _kanaBeforeApply = If(search.UnifyKana <> KanaCheckBox.Checked, search.UnifyKana, CType(Nothing, Boolean?))
        search.UnifyKana = KanaCheckBox.Checked
    End Sub

    ''' <summary>取り込んだ設定の値を、変更として入れる（設定のインポート。M3-45）。</summary>
    Friend Sub ImportFrom(settings As AppSettings) Implements ISettingsPage.ImportFrom
        Dim search As SearchSettings = settings.Search
        ModeComboBox.SelectedIndex = Math.Max(0, Array.IndexOf(ModeChoices, search.StartupMode))
        LimitUpDown.Value = Math.Max(LimitUpDown.Minimum, Math.Min(LimitUpDown.Maximum, search.ResultLimit))
        FuzzyCheckBox.Checked = search.FuzzySearch
        KanaCheckBox.Checked = search.UnifyKana
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

    Friend Sub AfterApplied() Implements ISettingsPage.AfterApplied
        Dim before As Boolean? = _kanaBeforeApply
        _kanaBeforeApply = Nothing
        If before.HasValue Then RebuildForKana(Not before.Value, before.Value)
    End Sub

    ''' <summary>
    ''' 同一視を切り替えたので、名前の索引の検索用の名前を作り直す（書き込みのスレッドで。待たずに戻る）。作り直せなければ（名前・パスが長くなりすぎる）、
    ''' 索引は元の正規化のままなので、設定を元に戻して保存し、知らせる（OK で設定のウィンドウを閉じた後でも知らせる）。
    ''' </summary>
    Private Async Sub RebuildForKana(unifyKana As Boolean, previous As Boolean)
        Dim service As IndexService = AppServices.Index
        If service Is Nothing Then Return
        Try
            Await service.ChangeKanaUnificationAsync(unifyKana)
        Catch ex As ArgumentException
            AppServices.Log.Write(LogLevel.Warning, "ひらがなとカタカナの同一視を切り替えられなかったので、設定を元に戻した", ex)
            AppServices.Settings.Search.UnifyKana = previous
            ' 保存できなくても（記録は保存する側が残す）、今回の起動の間は元の設定で動く
            Dim ignored As Task(Of Boolean) = AppServices.SaveSettingsAsync(byUser:=True)
            Dim message As String = "ひらがなとカタカナの同一視を切り替えられませんでした（" & ex.Message & "）。元の設定に戻しました。"
            If IsDisposed Then
                MessageBox.Show(message, "設定 - MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If
            LoadFrom(AppServices.Settings)
            MessageBox.Show(FindForm(), message, "設定 - MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        Catch ex As Exception
            ' 想定外（索引が壊れた・終了中など。記録する。Async Sub の外へ出さない）。設定は新しい値のまま。壊れた索引は作り直すときに、終了したなら次に
            ' 読み込むときに、設定の値の正規化で作る
            AppServices.Log.Write(LogLevel.Error, "ひらがなとカタカナの同一視を切り替える途中で想定外のエラー（次に索引を作るとき・読み込むときに、設定の値で作る）", ex)
        End Try
    End Sub

    ''' <summary>一覧で選んでいるモード（前回のモードなら Nothing）。</summary>
    Private Function SelectedMode() As SearchMode?
        Dim index As Integer = ModeComboBox.SelectedIndex
        If index < 0 OrElse index >= ModeChoices.Length Then Return Nothing
        Return ModeChoices(index)
    End Function

    Private Sub Changed(sender As Object, e As EventArgs) Handles ModeComboBox.SelectedIndexChanged, LimitUpDown.ValueChanged,
                                                                  FuzzyCheckBox.CheckedChanged, KanaCheckBox.CheckedChanged
        If _loading Then Return
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

End Class
