Imports MarkdownExplorer.Core.Logging

''' <summary>
''' 設定ウィンドウ（02 §10、03 §3、M1-99）。左にページの一覧、右にページ、下に OK／キャンセル／適用。1 つだけ開き、モードレスで、タスクバーに出る
''' （ホストが見えるウィンドウとして数える。04 §10）。ページの一覧はすべて出し、まだ作っていないページは選べない（07 §1 #70・#94）。
''' OK・適用で、ページの変更を確かめてから設定に書き、すぐ保存する。設定ファイルを読めなかった起動では、保存しない旨を出し、ページは変えられない。
''' 配置と表示文字列はデザイナにあり、ここにはページの切り替えと確定の流れだけを書く。
''' </summary>
Public Class SettingsForm

    ''' <summary>一覧の並びのページ（まだ作っていないページは Nothing）。</summary>
    Private _pages As Control()

    ''' <summary>今出しているページの番号。</summary>
    Private _currentIndex As Integer = -1

    ''' <summary>適用している途中（重ねて適用しない）。</summary>
    Private _applying As Boolean

    ''' <summary>確かめずに閉じてよい（OK で適用した後・キャンセル）。</summary>
    Private _closeWithoutAsking As Boolean

    ''' <summary>ページの配置が今決まっている DPI（作ったときのシステムの DPI。DPI が変わったら、ページを今の DPI へ拡大・縮小して更新する）。</summary>
    Private _pageDpi As Integer

    Public Sub New()
        InitializeComponent()
        ' 画面のフォント（02 §10、M4-12。配置が固定の画面なので、配置もフォントの比で広げる。子の Load より前に当てる）
        UiFonts.Apply(Me, scaleLayout:=True)
        ' アプリのアイコン（03 §4、M4-15）
        Icon = AppIcons.Application
        _pageDpi = DeviceDpi
    End Sub

    ''' <summary>窓を最初から拡大率の違うモニターに作ったときの手当て（子のハンドルを作る前に、システムの DPI のモニターへ置く。M4-371）。</summary>
    Private Sub SettingsForm_HandleCreated(sender As Object, e As EventArgs) Handles MyBase.HandleCreated
        DpiHandles.MoveToSystemDpiMonitor(Me)
    End Sub

    Private Sub SettingsForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        ' まだ開いていないページ・タブにも、DPI の変化の知らせが届くように、ハンドルを作っておく（M4-371）
        DpiHandles.EnsureCreated(Me)
        ' 索引の統計と設定の差し替えに使うので、名前索引の読み込みを遅らせていたら始める（04 §10、M2-57）
        AppServices.EnsureIndexStarted()
        ' 一覧の並び（デザイナの Items と同じ順）: 全般・索引・検索・クイックアクセス・プレビュー・ビューワ・外部アプリ・関連付け・ショートカット
        _pages = {GeneralPage, IndexPage, SearchPage, QuickAccessPage, PreviewPage, ViewerPage, ExternalAppsPage, AssociationPage, ShortcutsPage}
        ' 行の高さは DPI に合わせる（オーナー描画の ItemHeight は、WinForms が合わせない）
        PageList.ItemHeight = PageList.Font.Height + LogicalToDeviceUnits(10)
        For Each page As ISettingsPage In SettingsPages()
            page.LoadFrom(AppServices.Settings)
            AddHandler page.DirtyChanged, AddressOf Page_DirtyChanged
        Next
        ' 全般のページの「エクスポート...」「インポート...」（M3-45）
        HookTransferButtons()
        If Not AppServices.CanSaveSettings Then
            ' 設定ファイルを読めなかった起動。元のファイルを守るため保存しないので、設定に書く入力だけを止める。すぐ効く操作（スキャン・関連付けなど）と、
            ' 表示だけのページ（ショートカットなど）は使える（04 §11。B-ST-01）
            ReadOnlyLabel.Visible = True
            For Each page As Control In _pages
                If page IsNot Nothing Then DisableSettingInputs(page)
            Next
            ' 右クリックのメニューで除外ルールの入力欄に入れる項目も止める（コントロールの木には入っていない）。止めきれないものがあっても、
            ' 保存のときに AppServices.SaveSettingsAsync が断る（設定を保存できない起動では書かない）
            IndexPage.ExcludeTopFolderMenuItem.Enabled = False
            IndexPage.ExcludeContentsTopFolderMenuItem.Enabled = False
            IndexPage.LimitDepthTopFolderMenuItem.Enabled = False
        End If
        PageList.SelectedIndex = Array.IndexOf(_pages, IndexPage)
        UpdateApplyButton()
    End Sub

    ''' <summary>すぐ効く操作のボタン（設定に書かないので、設定を保存できない起動でも使える）。</summary>
    Private Shared ReadOnly ImmediateActionButtons As New HashSet(Of String)(StringComparer.Ordinal) From {
        "RescanRootButton", "RebuildAllButton", "RebuildFullTextButton", "RefreshStatsButton", "RegisterButton", "UnregisterButton", "DefaultAppsButton",
        "RestoreHiddenButton", "ClearHistoryButton", "OpenFolderButton", "CheckNowButton", "ExportSettingsButton"}

    ''' <summary>
    ''' ページの、設定に書く入力（入力欄・チェック・選ぶ欄・木・設定を変えるボタン）を止める。入れ物・ラベル・一覧・すぐ効く操作のボタンは、そのまま使える。
    ''' </summary>
    Private Shared Sub DisableSettingInputs(parent As Control)
        For Each child As Control In parent.Controls
            If TypeOf child Is TextBoxBase OrElse TypeOf child Is CheckBox OrElse TypeOf child Is RadioButton OrElse TypeOf child Is ComboBox OrElse
               TypeOf child Is NumericUpDown OrElse TypeOf child Is TreeView OrElse (TypeOf child Is Button AndAlso Not ImmediateActionButtons.Contains(child.Name)) Then
                child.Enabled = False
            Else
                DisableSettingInputs(child)
            End If
        Next
    End Sub

    ''' <summary>
    ''' DPI が変わった（拡大率の違うモニターへ移った）。フォントは WinForms が拡大するので、その後でページの中身の配置（WinForms が拡大しない）と、
    ''' オーナー描画の行の高さを合わせ直す（このイベントは拡大の前に来る）。
    ''' </summary>
    Private Sub SettingsForm_DpiChanged(sender As Object, e As DpiChangedEventArgs) Handles MyBase.DpiChanged
        BeginInvoke(New MethodInvoker(Sub()
                                           If IsDisposed Then Return
                                           FitPagesToDpi()
                                           PageList.ItemHeight = PageList.Font.Height + LogicalToDeviceUnits(10)
                                       End Sub))
    End Sub

    ''' <summary>
    ''' ページ（UserControl。自分で AutoScaleMode を持つ）の中身を、今の DPI に合わせて拡大・縮小する。WinForms の DPI の変化の処理は、自分で自動拡大を持つ入れ物の
    ''' 中身を拡大しないので、ページの配置は作ったときの DPI のままになる（M4-371）。ページの大きさは Dock で決まるので、中身だけを替える。
    ''' </summary>
    Private Sub FitPagesToDpi()
        If _pageDpi = DeviceDpi Then Return
        DpiHandles.ScaleLayout(PageHost, _pageDpi, DeviceDpi)
        _pageDpi = DeviceDpi
    End Sub

    ''' <summary>索引のページの「除外ルール」タブに、target を完全除外のルールとして入力した状態にする（右クリックの「索引から除外...」。M3-26b）。</summary>
    Friend Sub ShowRuleDraft(target As String)
        ' 適用している間・設定を保存できない起動（読み取りだけ）では入れない
        If String.IsNullOrEmpty(target) OrElse _applying OrElse Not AppServices.CanSaveSettings Then Return
        PageList.SelectedIndex = Array.IndexOf(_pages, IndexPage)
        If PageList.SelectedIndex <> Array.IndexOf(_pages, IndexPage) Then Return
        IndexPage.DraftRule(target, Core.Rules.ExclusionKind.Exclude)
    End Sub

    ''' <summary>作ってあるページ。</summary>
    Private Function SettingsPages() As IEnumerable(Of ISettingsPage)
        Return _pages.OfType(Of ISettingsPage)()
    End Function

    ''' <summary>ページの名前を描く（まだ作っていないページは薄く）。</summary>
    Private Sub PageList_DrawItem(sender As Object, e As DrawItemEventArgs) Handles PageList.DrawItem
        If e.Index < 0 Then Return
        Dim available As Boolean = _pages IsNot Nothing AndAlso _pages(e.Index) IsNot Nothing
        Dim selected As Boolean = (e.State And DrawItemState.Selected) <> 0 AndAlso available
        e.Graphics.FillRectangle(If(selected, SystemBrushes.Highlight, SystemBrushes.Window), e.Bounds)
        Dim color As Color = If(Not available, SystemColors.GrayText, If(selected, SystemColors.HighlightText, SystemColors.WindowText))
        Dim bounds As Rectangle = Rectangle.FromLTRB(e.Bounds.Left + LogicalToDeviceUnits(8), e.Bounds.Top, e.Bounds.Right, e.Bounds.Bottom)
        TextRenderer.DrawText(e.Graphics, CStr(PageList.Items(e.Index)), PageList.Font, bounds, color,
                              TextFormatFlags.VerticalCenter Or TextFormatFlags.Left Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix)
        If (e.State And DrawItemState.Focus) <> 0 Then e.DrawFocusRectangle()
    End Sub

    ''' <summary>ページを切り替える（まだ作っていないページは選べないので、前のページに戻す）。</summary>
    Private Sub PageList_SelectedIndexChanged(sender As Object, e As EventArgs) Handles PageList.SelectedIndexChanged
        Dim index As Integer = PageList.SelectedIndex
        If _pages Is Nothing OrElse index < 0 OrElse index = _currentIndex Then Return
        If _pages(index) Is Nothing Then
            PageList.SelectedIndex = _currentIndex
            Return
        End If
        _currentIndex = index
        For i As Integer = 0 To _pages.Length - 1
            If _pages(i) IsNot Nothing Then _pages(i).Visible = i = index
        Next
        PageTitleLabel.Text = CStr(PageList.Items(index))
    End Sub

    Private Sub Page_DirtyChanged(sender As Object, e As EventArgs)
        UpdateApplyButton()
    End Sub

    ''' <summary>[再起動して更新] で確かめなしに閉じてよいか（02 §11.3 の 7。M4-67）。適用の途中・適用していない変更があれば、わけを返す（なければ Nothing）。</summary>
    Friend Function UpdateCloseBlocker() As String
        If _applying Then Return "設定を適用している途中です。終わってから、もう一度押してください。"
        If SettingsPages().Any(Function(page) page.IsDirty) Then Return "設定ウィンドウに適用していない変更があります。適用するか閉じてから、もう一度押してください。"
        Return Nothing
    End Function

    Private Sub UpdateApplyButton()
        ApplySettingsButton.Enabled = Not _applying AndAlso AppServices.CanSaveSettings AndAlso SettingsPages().Any(Function(page) page.IsDirty)
    End Sub

    ''' <summary>
    ''' 変更を適用する（OK・適用）。変更のあるページを確かめ、誤りがあればそのページを出して止める。設定に書き、すぐ保存する（UI スレッドの外で。
    ''' 終了時の保存と同じ口で 1 本ずつ書く）。適用したら True（変更がないときも True）。
    ''' </summary>
    Private Async Function ApplyAsync() As Task(Of Boolean)
        If _applying Then Return False
        ' 確かめの順: 索引のページは最後にする（「今すぐスキャンしますか？」に答えた後で、後ろのページの入力の誤りで止まらないように。B-ST-03）
        Dim dirty As List(Of ISettingsPage) = SettingsPages().Where(Function(page) page.IsDirty).OrderBy(Function(page) If(page Is IndexPage, 1, 0)).ToList()
        If dirty.Count = 0 Then Return True
        If Not AppServices.CanSaveSettings Then
            MessageBox.Show(Me, "設定のファイルを読めなかった起動なので、変更は保存できません（元のファイルを守るため）。", Text, MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return False
        End If
        For Each page As ISettingsPage In dirty
            If Not page.ValidateChanges() Then
                PageList.SelectedIndex = Array.IndexOf(_pages, DirectCast(page, Control))
                Return False
            End If
        Next
        ' 保存している間は、ページ・一覧・OK を触れないようにする（保存の後で読み直すので、その間の編集が消えないように）
        SetApplying(True)
        Try
            For Each page As ISettingsPage In dirty
                page.ApplyTo(AppServices.Settings)
            Next
            ' 利用者が適用した保存（設定が壊れていて既定値で起動した回も、これは保存する。M3-00c）
            Dim saved As Boolean = Await AppServices.SaveSettingsAsync(byUser:=True)
            If IsDisposed Then Return saved
            If saved Then AppServices.Log.Write(LogLevel.Info, "設定を適用して保存した")
            ' 保存できなくても、実行中の設定には書いたので、動いている部品へも反映する（今回の起動の間だけ有効。ページは書いた設定で読み直す）
            For Each page As ISettingsPage In dirty
                page.AfterApplied()
                page.LoadFrom(AppServices.Settings)
            Next
            If Not saved Then
                ' ファイルに書けなかった（使用中・書き込み拒否・ディスクがいっぱいなど。記録は保存する側が残している）
                MessageBox.Show(Me, "設定をファイルに保存できませんでした。今回の起動の間だけ有効です（ログを確認してください）。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return False
            End If
            Return True
        Catch ex As Exception
            ' 想定外。記録して知らせ、ウィンドウは開いたままにする
            AppServices.Log.Write(LogLevel.Error, "設定を適用できなかった", ex)
            If Not IsDisposed Then MessageBox.Show(Me, "設定を適用できませんでした。" & vbCrLf & vbCrLf & ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error)
            Return False
        Finally
            If Not IsDisposed Then SetApplying(False)
        End Try
    End Function

    ''' <summary>適用している間は、ページ・一覧・OK・キャンセルを触れないようにする。</summary>
    Private Sub SetApplying(applying As Boolean)
        _applying = applying
        ContentPanel.Enabled = Not applying
        PageList.Enabled = Not applying
        OkSettingsButton.Enabled = Not applying
        CancelSettingsButton.Enabled = Not applying
        UpdateApplyButton()
    End Sub

    Private Async Sub OkSettingsButton_Click(sender As Object, e As EventArgs) Handles OkSettingsButton.Click
        If Not Await ApplyAsync() OrElse IsDisposed Then Return
        _closeWithoutAsking = True
        Close()
    End Sub

    ''' <summary>キャンセル（Esc も）。変更があれば、捨ててよいかを確かめる（既定は「いいえ」。Esc の押し間違いで、入力を失わないように。07 §1 #95）。</summary>
    Private Sub CancelSettingsButton_Click(sender As Object, e As EventArgs) Handles CancelSettingsButton.Click
        If _applying Then Return
        If SettingsPages().Any(Function(page) page.IsDirty) AndAlso
           MessageBox.Show(Me, "変更を適用せずに閉じますか？", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then
            Return
        End If
        _closeWithoutAsking = True
        Close()
    End Sub

    Private Async Sub ApplySettingsButton_Click(sender As Object, e As EventArgs) Handles ApplySettingsButton.Click
        Await ApplyAsync()
    End Sub

    ''' <summary>
    ''' 変更を残したまま閉じる（右上の閉じるボタンなど）ときは、適用するかを確かめる。ログオフ・アプリの終了のときは確かめない（変更は捨てる）。
    ''' </summary>
    Private Async Sub SettingsForm_FormClosing(sender As Object, e As FormClosingEventArgs) Handles MyBase.FormClosing
        ' 適用している途中は閉じない（終わってから閉じ直す。重ねて確かめない）
        If _applying AndAlso e.CloseReason = CloseReason.UserClosing Then
            e.Cancel = True
            Return
        End If
        If _closeWithoutAsking OrElse e.CloseReason <> CloseReason.UserClosing OrElse Not SettingsPages().Any(Function(page) page.IsDirty) Then Return
        Select Case MessageBox.Show(Me, "変更を適用しますか？", Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question)
            Case DialogResult.Yes
                ' 適用し終えてから閉じ直す（適用に失敗したら、開いたまま）
                e.Cancel = True
                If Await ApplyAsync() AndAlso Not IsDisposed Then
                    _closeWithoutAsking = True
                    Close()
                End If
            Case DialogResult.No
                Return
            Case Else
                e.Cancel = True
        End Select
    End Sub

End Class
