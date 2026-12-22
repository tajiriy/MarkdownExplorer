Imports System.Runtime.InteropServices
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Platform

''' <summary>
''' 設定ウィンドウの「索引」ページ（02 §2.2・§2.3・§10、03 §3）。「ルート」タブ（M1-100a）はルートの一覧と、追加（パスの入力・「参照...」）・外す・
''' 無効にする・ルートごとの設定の変更。「除外ルール」タブ（M1-101。IndexSettingsPage.Rules.vb）は推奨プリセットと独自のルール。
''' 変更は OK・適用のときにまとめて確かめて（再スキャンを今すぐか次の起動時か）、索引のサービスへ差し替える。再構築は M1-102。
''' 配置と表示文字列はデザイナにあり、ここには設定の読み書きと表示のロジックだけを書く。
''' </summary>
Public Class IndexSettingsPage
    Implements ISettingsPage

    ''' <summary>開いたとき（適用した後）の索引の設定（変更の見積もりと、外す・無効にするときの確かめに使う）。</summary>
    Private _before As IndexingSettings

    ''' <summary>編集している索引の設定（写し。ルート・独自のルール・プリセットの ON／OFF を書き換える）。</summary>
    Private _edited As New IndexingSettings()

    ''' <summary>編集しているルート（<see cref="_edited"/> の Roots。_edited を差し替えても、いつも今のものを指す）。</summary>
    Private ReadOnly Property EditedRoots As List(Of IndexRoot)
        Get
            Return _edited.Roots
        End Get
    End Property

    ''' <summary>開いたときの索引の設定を文字にしたもの（変更があるかを比べる）。</summary>
    Private _original As String

    Private _dirty As Boolean

    ''' <summary>画面に値を入れている間（変更として扱わない）。</summary>
    Private _loading As Boolean

    ''' <summary>適用の確かめで選んだ、再スキャンの時期（今すぐなら True）。</summary>
    Private _rescanNow As Boolean = True

    ''' <summary>索引のサービスから取ったルートの状態（パス → 状態）。</summary>
    Private _summaries As New Dictionary(Of String, RootSummary)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>状態の取り直しの番号（最後に始めたものの結果だけを使う）と、取り直している途中か。</summary>
    Private _refreshVersion As Integer
    Private _refreshing As Boolean

    ''' <summary>デザイナの列の幅（96 DPI での値。WinForms は ListView の列の幅を DPI に合わせないので、コードで合わせる。04 §1）。</summary>
    Private ReadOnly _logicalColumnWidths As New Dictionary(Of ColumnHeader, Integer)()

    Public Sub New()
        InitializeComponent()
        For Each column As ColumnHeader In RootList.Columns.Cast(Of ColumnHeader)().Concat(RuleList.Columns.Cast(Of ColumnHeader)()).Concat(StatsList.Columns.Cast(Of ColumnHeader)()).
            Concat(TopFoldersList.Columns.Cast(Of ColumnHeader)())
            _logicalColumnWidths(column) = column.Width
        Next
        RuleKindComboBox.SelectedIndex = 0
    End Sub

    Private Sub IndexSettingsPage_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        ApplyColumnWidths()
    End Sub

    ''' <summary>DPI が変わった（フォントの拡大は WinForms が済ませた後に来る）。列の幅を合わせ直す。</summary>
    Private Sub IndexSettingsPage_DpiChangedAfterParent(sender As Object, e As EventArgs) Handles MyBase.DpiChangedAfterParent
        ApplyColumnWidths()
    End Sub

    Private Sub ApplyColumnWidths()
        For Each pair As KeyValuePair(Of ColumnHeader, Integer) In _logicalColumnWidths
            pair.Key.Width = UiFonts.LayoutUnits(Me, pair.Value)
        Next
    End Sub

    Public Event DirtyChanged As EventHandler Implements ISettingsPage.DirtyChanged

    Public ReadOnly Property IsDirty As Boolean Implements ISettingsPage.IsDirty
        Get
            Return _dirty
        End Get
    End Property

    Friend Sub LoadFrom(settings As AppSettings) Implements ISettingsPage.LoadFrom
        Dim copy As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings))
        ' 適用の後に読み直すときは、選んでいたルートを選び直す
        Dim selected As IndexRoot = SelectedRoot()
        Dim selectedPath As String = If(selected Is Nothing, Nothing, RootPath.Normalize(selected.Path))
        Dim selectedRuleIndex As Integer = If(RuleList.SelectedIndices.Count = 0, -1, RuleList.SelectedIndices(0))
        _before = copy.Indexing
        _edited = CloneIndexing(_before)
        _original = IndexingText(_edited)
        ShowRoots(EditedRoots.FirstOrDefault(Function(root) selectedPath IsNot Nothing AndAlso String.Equals(RootPath.Normalize(root.Path), selectedPath, StringComparison.OrdinalIgnoreCase)))
        ShowPresets()
        ShowRules(If(selectedRuleIndex >= 0 AndAlso selectedRuleIndex < _edited.Rules.Count, _edited.Rules(selectedRuleIndex), Nothing))
        SetDirty(False)
        RefreshSummaries()
    End Sub

    ''' <summary>
    ''' 適用の前に確かめる（02 §2.3）。新しいルート・設定（除外ルールを含む）が変わったルートがあれば、スキャンするルート・外すルートと消える件数を出し、
    ''' 今すぐスキャンするか、次の起動時にするかを選ぶ（キャンセルなら適用しない）。外すだけなら、外すときに確かめているので、ここでは確かめない。
    ''' </summary>
    Friend Function ValidateChanges() As Boolean Implements ISettingsPage.ValidateChanges
        _rescanNow = True
        ' 更新を止めている間（M1-99a）は、適用で止めた状態を外し、起動の流れのとおりすぐスキャンするので、時期を聞かない（M1 のレビュー）。
        ' ただし、以前の索引にあったルートの項目を消すなら、先に確かめる（07 §4 の 5、M4-189）
        Dim service As IndexService = AppServices.Index
        If service IsNot Nothing AndAlso service.HoldReason IsNot Nothing Then
            Return HeldRootsConfirmation.Confirm(FindForm(), "索引の設定", CloneIndexing(_edited), "ルートを追加してから適用してください。") = HeldRootsAnswer.Apply
        End If
        Dim preview As RootSettingsPreview = RootSettingsPreview.Compare(_before, CloneIndexing(_edited), AddressOf Environment.ExpandEnvironmentVariables)
        If preview.Added.Count = 0 AndAlso preview.Changed.Count = 0 Then Return True
        Dim lines As New List(Of String) From {"索引の設定を変えます。"}
        If preview.Added.Count > 0 Then lines.Add("新しくスキャンする: " & String.Join("、", preview.Added))
        If preview.Changed.Count > 0 Then lines.Add("設定が変わってスキャンし直す: " & String.Join("、", preview.Changed))
        If preview.Removed.Count > 0 Then lines.Add("索引から外す: " & String.Join("、", preview.Removed.Select(Function(path) path & CountSuffix(path))))
        lines.Add("")
        lines.Add("今すぐスキャンしますか？")
        lines.Add("［はい］今すぐ（おすすめ）")
        lines.Add("［いいえ］次の起動時（再スキャンが手動のみのルートも、次の起動でスキャンします。それまでは前の設定のままです）")
        lines.Add("［キャンセル］適用しない")
        Select Case MessageBox.Show(FindForm(), String.Join(vbCrLf, lines), "索引の設定", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question)
            Case DialogResult.Yes
                _rescanNow = True
                Return True
            Case DialogResult.No
                _rescanNow = False
                Return True
            Case Else
                Return False
        End Select
    End Function

    ''' <summary>索引から消える件数（「（1,234 件）」。まだ数えていなければ空）。</summary>
    Private Function CountSuffix(path As String) As String
        Dim summary As RootSummary = Nothing
        If Not _summaries.TryGetValue(path, summary) OrElse Not summary.Scanned Then Return ""
        Return "（" & summary.EntryCount.ToString("N0", Globalization.CultureInfo.CurrentCulture) & " 件）"
    End Function

    Friend Sub ApplyTo(settings As AppSettings) Implements ISettingsPage.ApplyTo
        ' このページで変えるもの（ルート・独自のルール・プリセットの ON／OFF）だけを書く（ほかの索引の設定と、知らない項目はそのまま）
        Dim edited As IndexingSettings = CloneIndexing(_edited)
        settings.Indexing.Roots = edited.Roots
        settings.Indexing.Rules = edited.Rules
        settings.Indexing.DisabledPresetCategories = edited.DisabledPresetCategories
        settings.Indexing.DisabledPresets = edited.DisabledPresets
        ' ルートを決めたら、初回セットアップを終えたものとする（02 §2.2、M1-99a）
        If settings.Indexing.Roots.Count > 0 Then settings.Indexing.SetupCompleted = True
    End Sub

    ''' <summary>
    ''' 取り込んだ索引のルート・除外ルールを、変更として入れる（設定のインポート。M3-45）。設定ウィンドウが、索引の差分を確かめて「はい」のときだけ呼ぶ
    ''' （足すルートの検査も、そこで済ませる）。当てるのは OK・適用で、ふだんの確かめを通す。
    ''' </summary>
    Friend Sub ImportFrom(settings As AppSettings) Implements ISettingsPage.ImportFrom
        Dim copy As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings))
        _edited = CloneIndexing(copy.Indexing)
        ShowRoots(Nothing)
        ShowPresets()
        ShowRules(Nothing)
        MarkChanged()
    End Sub

    ''' <summary>索引のサービスへ差し替える（作業のスレッドで行うので、待たずに戻る。止めていれば、止めた状態を外す。04 §4.6）。</summary>
    Friend Sub AfterApplied() Implements ISettingsPage.AfterApplied
        Dim service As IndexService = AppServices.Index
        If service Is Nothing Then Return
        Try
            service.ApplySettings(AppServices.Settings, _rescanNow)
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ObjectDisposedException
            ' 索引のサービスがまだ始まっていない・終了中。設定は保存してあるので、次の起動で効く
            AppServices.Log.Write(LogLevel.Warning, "索引の設定を差し替えられなかった（次の起動で効く）", ex)
        End Try
    End Sub

    ''' <summary>ルートの一覧を出し直す（select を選ぶ。Nothing なら前に選んでいたもの）。</summary>
    Private Sub ShowRoots(selectRoot As IndexRoot)
        Dim selected As IndexRoot = If(selectRoot, SelectedRoot())
        _loading = True
        RootList.BeginUpdate()
        Try
            RootList.Items.Clear()
            For Each root As IndexRoot In EditedRoots
                Dim item As New ListViewItem(root.Path) With {.Tag = root, .Checked = root.Enabled}
                For i As Integer = 1 To RootList.Columns.Count - 1
                    item.SubItems.Add("")
                Next
                FillItem(item)
                RootList.Items.Add(item)
                If root Is selected Then item.Selected = True
            Next
        Finally
            RootList.EndUpdate()
            _loading = False
        End Try
        ShowEditor()
    End Sub

    ''' <summary>一覧の行に、ルートの設定と状態を出す。</summary>
    Private Sub FillItem(item As ListViewItem)
        Dim root As IndexRoot = DirectCast(item.Tag, IndexRoot)
        item.SubItems(KindColumn.Index).Text = KindText(root.Kind)
        item.SubItems(StatusColumn.Index).Text = StatusText(root)
        item.SubItems(DepthColumn.Index).Text = If(root.MaxDepth.HasValue, root.MaxDepth.Value.ToString(Globalization.CultureInfo.CurrentCulture), "無制限")
        item.SubItems(RescanColumn.Index).Text = RescanText(root)
        item.SubItems(WatchColumn.Index).Text = If(root.Watch, "○", "")
        item.SubItems(HiddenColumn.Index).Text = If(root.IncludeHidden, "○", "")
    End Sub

    ''' <summary>ルートの種類の表示名（初回セットアップでも使う）。</summary>
    Friend Shared Function KindText(kind As RootKind) As String
        Select Case kind
            Case RootKind.Drive
                Return "ドライブ"
            Case RootKind.Network
                Return "ネットワーク"
            Case RootKind.Synced
                Return "同期フォルダ"
            Case Else
                Return "フォルダ"
        End Select
    End Function

    Private Shared Function RescanText(root As IndexRoot) As String
        Select Case root.Rescan
            Case RescanPolicy.Interval
                Return root.RescanIntervalHours.ToString(Globalization.CultureInfo.CurrentCulture) & " 時間ごと"
            Case RescanPolicy.Manual
                Return "手動"
            Case Else
                Return "起動時"
        End Select
    End Function

    ''' <summary>状態の列（02 §2.7 の「設定画面で知らせる」）。</summary>
    Private Function StatusText(root As IndexRoot) As String
        If Not root.Enabled Then Return "無効"
        Dim service As IndexService = AppServices.Index
        If service IsNot Nothing AndAlso service.HoldReason IsNot Nothing Then Return "止めています"
        Dim summary As RootSummary = Nothing
        Dim key As String = RootPath.Normalize(root.Path)
        If key IsNot Nothing AndAlso _summaries.TryGetValue(key, summary) Then Return summary.Text
        Return "適用後に確かめます"
    End Function

    ''' <summary>
    ''' 索引のサービスからルートの状態を UI スレッドの外で取り、状態の列を直す。重ねて呼んだら、最後に呼んだものの結果だけを使う
    ''' （先に呼んだものの結果が後から届いて、新しい状態を古い状態で上書きしないように）。
    ''' </summary>
    Private Async Sub RefreshSummaries()
        Dim service As IndexService = AppServices.Index
        If service Is Nothing Then Return
        _refreshVersion += 1
        Dim version As Integer = _refreshVersion
        _refreshing = True
        Try
            Dim summaries As Dictionary(Of String, RootSummary) = Await Task.Run(Function() service.GetRootSummaries())
            If IsDisposed OrElse version <> _refreshVersion Then Return
            _summaries = summaries
            For Each item As ListViewItem In RootList.Items
                item.SubItems(StatusColumn.Index).Text = StatusText(DirectCast(item.Tag, IndexRoot))
            Next
        Catch ex As Exception
            ' 状態の列は表示だけなので、取れなければ前の表示のまま続ける（Async Sub の外へ出すと、アプリの未処理の例外になる）
            AppServices.Log.Write(LogLevel.Warning, "ルートの状態を取れなかった", ex)
        Finally
            If version = _refreshVersion Then
                _refreshing = False
                ' 止めた状態が外れた（適用した）ことなども、ボタンに映す
                If Not IsDisposed Then UpdateRootButtons()
            End If
        End Try
    End Sub

    ''' <summary>状態の列を、ときどき取り直す（スキャンの進み・接続の変化を映す）。ページが見えていて、前の取り直しが終わっているときだけ。</summary>
    Private Sub StatusTimer_Tick(sender As Object, e As EventArgs) Handles StatusTimer.Tick
        If Visible AndAlso Not _refreshing AndAlso RootList.Items.Count > 0 Then RefreshSummaries()
    End Sub

    Private Function SelectedRoot() As IndexRoot
        If RootList.SelectedItems.Count = 0 Then Return Nothing
        Return DirectCast(RootList.SelectedItems(0).Tag, IndexRoot)
    End Function

    ''' <summary>
    ''' ルートのボタンを、選んだルートと状態に合わせる（02 §2.6）。再スキャンは、索引しているルートがつながっているときだけ（未接続・フォルダがない・
    ''' まだ適用していない・無効なら押せない）。すべて再構築は、索引しているルートがあるときだけ。どちらも、更新を止めている間は押せない。
    ''' </summary>
    Private Sub UpdateRootButtons()
        Dim root As IndexRoot = SelectedRoot()
        RemoveRootButton.Enabled = root IsNot Nothing
        Dim service As IndexService = AppServices.Index
        Dim running As Boolean = service IsNot Nothing AndAlso service.HoldReason Is Nothing
        RescanRootButton.Enabled = running AndAlso root IsNot Nothing AndAlso root.Enabled AndAlso IsIndexed(root) AndAlso
                                   IsConnected(root)
        RebuildAllButton.Enabled = running AndAlso _before IsNot Nothing AndAlso _before.Roots.Any(Function(other) other.Enabled)
        ' 本文索引の再構築は、本文索引のサービスが動いているときだけ（M3-11）
        RebuildFullTextButton.Enabled = AppServices.FullText IsNot Nothing
    End Sub

    ''' <summary>索引のサービスから取った状態で、ルートがつながっているか（まだ取っていなければ False）。</summary>
    Private Function IsConnected(root As IndexRoot) As Boolean
        Dim key As String = RootPath.Normalize(root.Path)
        Dim summary As RootSummary = Nothing
        Return key IsNot Nothing AndAlso _summaries.TryGetValue(key, summary) AndAlso summary.Connection = RootConnectionState.Connected
    End Function

    ''' <summary>適用していない変更があれば、先に適用を求める（再スキャン・すべて再構築は、適用した設定で行うため。02 §2.3）。</summary>
    Private Function EnsureApplied() As Boolean
        If Not IsDirty Then Return True
        MessageBox.Show(FindForm(), "適用していない変更があります。先に「適用」を押してから、もう一度押してください。", "索引の設定",
                        MessageBoxButtons.OK, MessageBoxIcon.Information)
        Return False
    End Function

    ''' <summary>選んだルートを、すぐに再スキャンする（02 §2.6。「次の起動時」を選んだルートも）。</summary>
    Private Sub RescanRootButton_Click(sender As Object, e As EventArgs) Handles RescanRootButton.Click
        Dim root As IndexRoot = SelectedRoot()
        Dim service As IndexService = AppServices.Index
        If root Is Nothing OrElse service Is Nothing OrElse Not EnsureApplied() Then Return
        service.RescanNow(root)
        RefreshSummaries()
    End Sub

    ''' <summary>
    ''' すべて再構築（02 §2.6）。つながっているルートを空からスキャンし直すこと、終わるまで検索結果が欠けること、未接続のルートの項目は残すことを
    ''' 出して確かめる（既定は「いいえ」）。
    ''' </summary>
    Private Sub RebuildAllButton_Click(sender As Object, e As EventArgs) Handles RebuildAllButton.Click
        Dim service As IndexService = AppServices.Index
        If service Is Nothing OrElse Not EnsureApplied() Then Return
        Dim enabled As List(Of IndexRoot) = _before.Roots.Where(Function(root) root.Enabled).ToList()
        Dim connected As Integer = enabled.Where(Function(root) IsConnected(root)).Count()
        Dim lines As New List(Of String) From {
            "索引をすべて作り直しますか？",
            "つながっているルート（" & connected.ToString(Globalization.CultureInfo.CurrentCulture) & " 個）の項目を消して、空からスキャンし直します。" &
            "終わるまで、検索結果が欠けます。"}
        If enabled.Count > connected Then
            lines.Add("未接続のルート（" & (enabled.Count - connected).ToString(Globalization.CultureInfo.CurrentCulture) & " 個）の項目は残し、つながったときにスキャンします。")
        End If
        lines.Add("")
        lines.Add("索引がおかしいとき（あるはずの項目が出ないなど）の回復用です。ふつうは「選んだルートを再スキャン」で足ります。")
        If MessageBox.Show(FindForm(), String.Join(vbCrLf, lines), "すべて再構築", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                           MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then
            Return
        End If
        AppServices.Log.Write(LogLevel.Info, "すべて再構築を始めた（設定ウィンドウから）")
        service.RebuildAll()
        RefreshSummaries()
    End Sub

    ''' <summary>
    ''' 本文索引の再構築（02 §2.6。M3-11）。fulltext.db を作り直して、本文索引が ON のルートの Markdown を取り込み直すこと、終わるまで本文検索の結果が
    ''' 欠けることを出して確かめる（既定は「いいえ」）。取り込む対象は、適用した設定で決まる。
    ''' </summary>
    Private Sub RebuildFullTextButton_Click(sender As Object, e As EventArgs) Handles RebuildFullTextButton.Click
        Dim fullText As Core.FullText.FullTextService = AppServices.FullText
        If fullText Is Nothing OrElse Not EnsureApplied() Then Return
        Dim lines As New List(Of String) From {
            "本文索引を作り直しますか？",
            "本文索引（fulltext.db）を消して、本文索引が ON のルートの Markdown を取り込み直します。終わるまで、本文検索の結果が欠けます（進み具合はステータスバーに出ます）。",
            "",
            "本文検索の結果がおかしいとき（あるはずの文書が出ないなど）の回復用です。名前の索引はそのままです。"}
        If MessageBox.Show(FindForm(), String.Join(vbCrLf, lines), "本文索引の再構築", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                           MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then
            Return
        End If
        AppServices.Log.Write(LogLevel.Info, "本文索引の再構築を始めた（設定ウィンドウから）")
        fullText.RequestRebuild()
    End Sub

    Private Sub RootList_SelectedIndexChanged(sender As Object, e As EventArgs) Handles RootList.SelectedIndexChanged
        ShowEditor()
    End Sub

    ''' <summary>選んだルートの設定を、下の欄に出す（選んでいなければ使えない）。</summary>
    Private Sub ShowEditor()
        Dim root As IndexRoot = SelectedRoot()
        UpdateRootButtons()
        RootEditorGroup.Enabled = root IsNot Nothing
        If root Is Nothing Then Return
        _loading = True
        Try
            DepthCheckBox.Checked = root.MaxDepth.HasValue
            DepthUpDown.Value = Math.Max(DepthUpDown.Minimum, Math.Min(DepthUpDown.Maximum, If(root.MaxDepth, 3)))
            DepthUpDown.Enabled = root.MaxDepth.HasValue
            RescanComboBox.SelectedIndex = If(root.Rescan = RescanPolicy.Interval, 1, If(root.Rescan = RescanPolicy.Manual, 2, 0))
            IntervalUpDown.Value = Math.Max(IntervalUpDown.Minimum, Math.Min(IntervalUpDown.Maximum, root.RescanIntervalHours))
            IntervalUpDown.Enabled = root.Rescan = RescanPolicy.Interval
            WatchCheckBox.Checked = root.Watch
            HiddenCheckBox.Checked = root.IncludeHidden
            FullTextCheckBox.Checked = root.FullText
        Finally
            _loading = False
        End Try
    End Sub

    ''' <summary>下の欄の変更を、選んだルートに書く。</summary>
    Private Sub Editor_Changed(sender As Object, e As EventArgs) Handles DepthCheckBox.CheckedChanged, DepthUpDown.ValueChanged, RescanComboBox.SelectedIndexChanged,
        IntervalUpDown.ValueChanged, WatchCheckBox.CheckedChanged, HiddenCheckBox.CheckedChanged, FullTextCheckBox.CheckedChanged
        If _loading Then Return
        Dim root As IndexRoot = SelectedRoot()
        If root Is Nothing Then Return
        root.MaxDepth = If(DepthCheckBox.Checked, CInt(DepthUpDown.Value), CType(Nothing, Integer?))
        DepthUpDown.Enabled = DepthCheckBox.Checked
        root.Rescan = If(RescanComboBox.SelectedIndex = 1, RescanPolicy.Interval, If(RescanComboBox.SelectedIndex = 2, RescanPolicy.Manual, RescanPolicy.OnStartup))
        root.RescanIntervalHours = CInt(IntervalUpDown.Value)
        IntervalUpDown.Enabled = root.Rescan = RescanPolicy.Interval
        root.Watch = WatchCheckBox.Checked
        root.IncludeHidden = HiddenCheckBox.Checked
        ' 本文索引の ON／OFF（02 §2.2。適用すると、本文索引の突き合わせで取り込む・消す。名前の索引はスキャンし直さない。M3-11）
        root.FullText = FullTextCheckBox.Checked
        FillItem(RootList.SelectedItems(0))
        MarkChanged()
    End Sub

    ''' <summary>
    ''' チェックを外して無効にする（02 §2.2。無効にすると索引から消える）。今索引しているルートなら、消える件数を出して確かめる（既定は「いいえ」）。
    ''' </summary>
    Private Sub RootList_ItemCheck(sender As Object, e As ItemCheckEventArgs) Handles RootList.ItemCheck
        If _loading Then Return
        Dim root As IndexRoot = DirectCast(RootList.Items(e.Index).Tag, IndexRoot)
        Dim enable As Boolean = e.NewValue = CheckState.Checked
        If enable = root.Enabled Then Return
        If Not enable AndAlso IsIndexed(root) AndAlso Not ConfirmRemoval(root, disabling:=True) Then
            e.NewValue = e.CurrentValue
            Return
        End If
        root.Enabled = enable
        ' 印が替わるのは、この知らせの後（その間に一覧を作り直していたら、行はもうない）
        Dim item As ListViewItem = RootList.Items(e.Index)
        If Not IsHandleCreated Then Return
        BeginInvoke(New MethodInvoker(
            Sub()
                If IsDisposed Then Return
                If item.ListView Is RootList Then FillItem(item)
                MarkChanged()
            End Sub))
    End Sub

    Private Sub RemoveRootButton_Click(sender As Object, e As EventArgs) Handles RemoveRootButton.Click
        Dim root As IndexRoot = SelectedRoot()
        If root Is Nothing Then Return
        If IsIndexed(root) AndAlso Not ConfirmRemoval(root, disabling:=False) Then Return
        EditedRoots.Remove(root)
        ShowRoots(Nothing)
        MarkChanged()
    End Sub

    ''' <summary>開いたとき（適用した後）に索引していたルートか（有効で、設定にあった）。</summary>
    Private Function IsIndexed(root As IndexRoot) As Boolean
        Dim key As String = RootPath.Normalize(root.Path)
        Return _before.Roots.Any(Function(other) other.Enabled AndAlso String.Equals(RootPath.Normalize(other.Path), key, StringComparison.OrdinalIgnoreCase))
    End Function

    ''' <summary>
    ''' 外す・無効にする前に確かめる（02 §2.2、07 §1 #94。消える件数、サブルートなら外側をスキャンし直すこと、ピン・よく使うはそのままであること。既定は「いいえ」）。
    ''' </summary>
    Private Function ConfirmRemoval(root As IndexRoot, disabling As Boolean) As Boolean
        Dim key As String = RootPath.Normalize(root.Path)
        Dim lines As New List(Of String)()
        lines.Add("「" & root.Path & "」を" & If(disabling, "無効にしますか？", "外しますか？"))
        Dim summary As RootSummary = Nothing
        If key IsNot Nothing AndAlso _summaries.TryGetValue(key, summary) AndAlso summary.Scanned Then
            lines.Add("索引から " & summary.EntryCount.ToString("N0", Globalization.CultureInfo.CurrentCulture) & " 件を消します（ファイルは消しません）。")
        Else
            lines.Add("索引から、このルートの項目を消します（ファイルは消しません）。")
        End If
        If disabling Then lines.Add("有効に戻すと、スキャンし直します。")
        Dim outer As IndexRoot = EditedRoots.Where(Function(other) other IsNot root AndAlso other.Enabled AndAlso
                                                  RootPath.IsSameOrInside(key, RootPath.Normalize(other.Path)) AndAlso
                                                  Not String.Equals(RootPath.Normalize(other.Path), key, StringComparison.OrdinalIgnoreCase)).
                                     OrderByDescending(Function(other) other.Path.Length).FirstOrDefault()
        If outer IsNot Nothing Then lines.Add("外側の「" & outer.Path & "」をスキャンし直して、この範囲を入れ直します。")
        lines.Add("ピン・よく使う・最近使ったはそのままです（索引の外の場所は、別名では検索に出なくなります）。")
        Return MessageBox.Show(FindForm(), String.Join(vbCrLf, lines), "索引の設定", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                               MessageBoxDefaultButton.Button2) = DialogResult.Yes
    End Function

    Private Sub AddRootButton_Click(sender As Object, e As EventArgs) Handles AddRootButton.Click
        AddRoot(AddPathTextBox.Text)
    End Sub

    ''' <summary>入力欄が空（空白・引用符だけ・空に展開される環境変数だけ）の間は「追加」を押せなくする（欄とボタンの組を分かるようにする。M4-77）。</summary>
    Private Sub AddPathTextBox_TextChanged(sender As Object, e As EventArgs) Handles AddPathTextBox.TextChanged
        AddRootButton.Enabled = AddPathInput(AddPathTextBox.Text).Length > 0
    End Sub

    ''' <summary>入力欄の文字から、足すパスの文字を取り出す（環境変数を展開し、前後の空白と引用符を除く）。空なら何も足さない。</summary>
    Private Shared Function AddPathInput(text As String) As String
        Return Environment.ExpandEnvironmentVariables(If(text, "")).Trim().Trim(""""c).Trim()
    End Function

    Private Sub AddPathTextBox_KeyDown(sender As Object, e As KeyEventArgs) Handles AddPathTextBox.KeyDown
        ' Enter は、設定ウィンドウの OK ではなく、追加にする
        If e.KeyCode = Keys.Enter AndAlso e.Modifiers = Keys.None Then
            e.SuppressKeyPress = True
            e.Handled = True
            AddRoot(AddPathTextBox.Text)
        End If
    End Sub

    Private Sub AddTextBox_Enter(sender As Object, e As EventArgs) Handles AddPathTextBox.Enter, RuleTargetTextBox.Enter, RuleKindComboBox.Enter, RuleDepthUpDown.Enter,
        RuleDepthUnlimitedCheckBox.Enter
        ' 入力している間は、Enter で設定ウィンドウを閉じない（Enter は追加にする）
        Dim form As Form = FindForm()
        If form IsNot Nothing Then form.AcceptButton = Nothing
    End Sub

    Private Sub AddTextBox_Leave(sender As Object, e As EventArgs) Handles AddPathTextBox.Leave, RuleTargetTextBox.Leave, RuleKindComboBox.Leave, RuleDepthUpDown.Leave,
        RuleDepthUnlimitedCheckBox.Leave
        Dim form As SettingsForm = TryCast(FindForm(), SettingsForm)
        If form IsNot Nothing Then form.AcceptButton = form.OkSettingsButton
    End Sub

    ''' <summary>「参照...」: フォルダを選ぶ画面で選んだフォルダを追加する。</summary>
    Private Sub BrowseButton_Click(sender As Object, e As EventArgs) Handles BrowseButton.Click
        ' 最初に開くフォルダは、入力欄のパスがローカルの固定ドライブのときだけ渡す（ネットワークの場所は、開く前に UI スレッドで待つことがあるため）
        Dim initial As String = RootPath.Normalize(Environment.ExpandEnvironmentVariables(AddPathTextBox.Text.Trim().Trim(""""c)))
        If initial IsNot Nothing AndAlso Not RootKinds.IsLocalFixed(initial) Then initial = Nothing
        Dim picked As String
        Try
            picked = FolderPicker.Pick(FindForm(), "索引するフォルダを選ぶ", initial)
        Catch ex As Exception When TypeOf ex Is COMException OrElse TypeOf ex Is InvalidCastException
            AppServices.Log.Write(LogLevel.Warning, "フォルダを選ぶ画面を出せなかった", ex)
            ShowError("フォルダを選ぶ画面を出せませんでした。パスを入力して「追加」を押してください。")
            Return
        End Try
        If picked Is Nothing Then Return
        AddPathTextBox.Text = picked
        AddRoot(picked)
    End Sub

    ''' <summary>入力したパスをルートに足す（<see cref="AddRootAsync"/>）。想定外の例外は記録して知らせる（Async Sub の外へ出さない）。</summary>
    Private Async Sub AddRoot(text As String)
        Try
            Await AddRootAsync(text)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "ルートを追加できなかった: " & text, ex)
            If Not IsDisposed Then ShowError("ルートを追加できませんでした。" & vbCrLf & vbCrLf & ex.Message)
        End Try
    End Sub

    ''' <summary>
    ''' 入力したパスをルートに足す（02 §2.2）。環境変数を展開し、ルートにできない形・同じパスの 2 つ目は拒む。種類（リムーバブル・光学は拒む）と、あるかを
    ''' UI スレッドの外で確かめる（5 秒まで）。ローカルで見つからなければ拒み、ネットワークでつながらなければ、未接続のまま足すかを確かめる。
    ''' </summary>
    Private Async Function AddRootAsync(text As String) As Task
        Dim input As String = AddPathInput(text)
        If input.Length = 0 Then Return
        ' \\?\・\\.\ の形は受け付けない（02 §2.2。ふつうの形で入力してもらう）
        Dim path As String = If(input.StartsWith("\\?\", StringComparison.Ordinal) OrElse input.StartsWith("\\.\", StringComparison.Ordinal), Nothing, RootPath.Normalize(input))
        If path Is Nothing Then
            ShowError("ルートにできるパスではありません。ドライブ（C:\）・フォルダ（D:\work）・共有（\\server\share）の形で入力してください。")
            Return
        End If
        If EditedRoots.Any(Function(root) String.Equals(RootPath.Normalize(root.Path), path, StringComparison.OrdinalIgnoreCase)) Then
            ShowError("すでにルートにしています: " & path)
            Return
        End If
        AddPanel.Enabled = False
        Dim result As RootCandidateResult
        Try
            ' 検査は Core の 1 か所（02 §2.2）。種類とあるかの問い合わせは UI スレッドの外で、5 秒まで
            Dim check As Task(Of RootCandidateResult) = Task.Run(Function() RootCandidateCheck.Check(path, RootCandidateSource.Typed, AddressOf RootKinds.Classify, AddressOf IsFolder))
            If Await Task.WhenAny(check, Task.Delay(TimeSpan.FromSeconds(5))) Is check Then
                result = check.Result
            Else
                ' 応答しない（止まったネットワークの場所など）
                result = RootCandidateCheck.OnTimeout(path, RootCandidateSource.Typed)
            End If
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "ルートにするパスを確かめられなかった: " & path, ex)
            result = RootCandidateCheck.OnTimeout(path, RootCandidateSource.Typed)
        Finally
            If Not IsDisposed Then AddPanel.Enabled = True
        End Try
        If IsDisposed Then Return
        Select Case result.Problem
            Case RootCandidateProblem.UnsupportedKind
                ShowError("リムーバブルドライブ・光学ドライブ・種類の分からないドライブは、索引の対象外です（閲覧はできます）: " & path)
                Return
            Case RootCandidateProblem.NotFound
                ShowError("フォルダが見つかりません: " & path)
                Return
            Case RootCandidateProblem.TimedOut
                ShowError("応答がありません（5 秒待ちました）。つながる状態になってから、もう一度追加してください: " & path)
                Return
            Case RootCandidateProblem.BadForm
                ShowError("ルートにできるパスではありません: " & path)
                Return
            Case RootCandidateProblem.NetworkUnreachable
                If MessageBox.Show(FindForm(), "「" & path & "」につながりません。未接続のまま追加しますか？" & vbCrLf & "（つながったときにスキャンします）", "索引の設定",
                                   MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then
                    Return
                End If
        End Select
        ' 確かめている間に同じパスを足していたら、重ねない
        If EditedRoots.Any(Function(root) String.Equals(RootPath.Normalize(root.Path), path, StringComparison.OrdinalIgnoreCase)) Then Return
        Dim added As IndexRoot = IndexRoot.Create(path, result.Kind.Value)
        EditedRoots.Add(added)
        AddPathTextBox.Clear()
        ShowRoots(added)
        MarkChanged()
    End Function

    ''' <summary>
    ''' 設定のインポートで足すルートを確かめる（02 §2.2 の追加の検査。02 §10・M3-45）。足せれば Nothing、足せなければ理由。検査は Core の
    ''' <see cref="RootCandidateCheck"/>（取り込みの決まり: 環境変数を展開せず、<c>%</c> を含むパスは拒む。UNC は形だけで通し、接続しない。S-03）。
    ''' ローカルの確かめは UI スレッドの外で並べて行い、全体で 5 秒まで（応答しなければ、ローカルは拒む）。戻りは、paths と同じ順。
    ''' </summary>
    Friend Shared Async Function CheckImportedRootsAsync(paths As IList(Of String)) As Task(Of List(Of String))
        Dim tasks As New List(Of Task(Of RootCandidateResult))()
        For Each path As String In paths
            Dim captured As String = path
            tasks.Add(Task.Run(Function() RootCandidateCheck.Check(captured, RootCandidateSource.Imported, AddressOf RootKinds.Classify, AddressOf IsFolder)))
        Next
        Dim all As Task = Task.WhenAll(tasks)
        Dim finished As Boolean = Await Task.WhenAny(all, Task.Delay(TimeSpan.FromSeconds(5))) Is all
        Dim problems As New List(Of String)()
        For index As Integer = 0 To tasks.Count - 1
            Dim task As Task(Of RootCandidateResult) = tasks(index)
            Dim result As RootCandidateResult
            If task.IsCompleted AndAlso Not task.IsFaulted AndAlso Not task.IsCanceled Then
                result = task.Result
            ElseIf task.IsFaulted Then
                AppServices.Log.Write(LogLevel.Warning, "取り込むルートを確かめられなかった: " & paths(index), task.Exception)
                problems.Add("確かめられません")
                Continue For
            Else
                Dim shape As String = RootCandidateCheck.ShapeOf(paths(index), RootCandidateSource.Imported)
                result = If(shape Is Nothing, New RootCandidateResult(Nothing, Nothing, RootCandidateProblem.BadForm), RootCandidateCheck.OnTimeout(shape, RootCandidateSource.Imported))
            End If
            problems.Add(RootCandidateCheck.Describe(result))
        Next
        Return problems
    End Function

    ''' <summary>path がフォルダとしてあるか（属性だけを読む。UI スレッドの外で呼ぶ）。</summary>
    Private Shared Function IsFolder(path As String) As Boolean
        Try
            Return (New FileAttributesReader().GetAttributes(path) And IO.FileAttributes.Directory) <> 0
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException
            ' アクセスを拒否されたら、あるとみなす（ルートにはできる）
            Return TypeOf ex Is UnauthorizedAccessException
        End Try
    End Function

    ''' <summary>追加できないわけを知らせ、入力欄へ戻る（入力を直して続けられるように）。</summary>
    Private Sub ShowError(message As String)
        MessageBox.Show(FindForm(), message, "索引の設定", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        If Not IsDisposed AndAlso AddPathTextBox.CanFocus Then AddPathTextBox.Focus()
    End Sub

    Private Sub MarkChanged()
        SetDirty(IndexingText(_edited) <> _original)
    End Sub

    Private Sub SetDirty(dirty As Boolean)
        If _dirty = dirty Then Return
        _dirty = dirty
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>
    ''' 索引の設定を文字にする（変更があるかを比べるため）。OFF にしたプリセットの ID は並べてから比べる（ON・OFF を往復して並びだけが変わったものを、
    ''' 変更とみなさない）。
    ''' </summary>
    Private Shared Function IndexingText(indexing As IndexingSettings) As String
        Dim copy As IndexingSettings = CloneIndexing(indexing)
        copy.DisabledPresetCategories.Sort(StringComparer.Ordinal)
        copy.DisabledPresets.Sort(StringComparer.Ordinal)
        Return SettingsSerializer.Serialize(New AppSettings With {.Indexing = copy})
    End Function

    ''' <summary>索引の設定の写し（ページの編集が、設定そのものを変えないように）。</summary>
    Private Shared Function CloneIndexing(indexing As IndexingSettings) As IndexingSettings
        Dim holder As New AppSettings With {.Indexing = indexing}
        Return SettingsSerializer.Deserialize(SettingsSerializer.Serialize(holder)).Indexing
    End Function

End Class
