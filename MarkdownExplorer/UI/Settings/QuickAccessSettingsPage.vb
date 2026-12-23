Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Platform
Imports System.Runtime.InteropServices

''' <summary>
''' 設定ウィンドウの「クイックアクセス」ページ（02 §4.3〜§4.5・§10。M3-36）。「よく使う」の表示件数と半減期、「最近使った」の表示件数（サイドバーと
''' 候補表示の両方に効き、適用したら開いているウィンドウと検索の並びの写しにすぐ効く。07 §1 #184）。よく使う・最近使ったのサイドバーに出す種類
''' （すべて／フォルダだけ／ファイルだけ。サイドバーの見出しの右クリックと同じ設定。M4-60）と、節をサイドバーに出すか（出さないときは種類の欄を淡くする。
''' 43 回目の要望。M4-280）。サイドバーのツリーを表示中のフォルダまで開くか（02 §4.1。
''' M4-161a。適用したら、開いているウィンドウの次のフォルダの表示から効く）。「よく使うから外す」とした場所の一覧と戻す操作、
''' 履歴の全消去（よく使う・外した印・最近使った。ピンは残す）。戻す・消去は利用の記録（app.db）の操作なので、OK・適用を待たずにすぐ行う。
''' 記録しない場所（02 §4.5。M3-37）の一覧と、足す・外す操作（こちらは設定なので、適用したときに効く。足した場所の既存の記録は、適用したときに消す）。
''' 配置と表示文字列はデザイナにあり、ここには設定の読み書きと表示のロジックだけを書く。
''' </summary>
Public Class QuickAccessSettingsPage
    Implements ISettingsPage

    ''' <summary>設定から読み込んでいる途中（変更として数えない）。</summary>
    Private _loading As Boolean

    ''' <summary>読み込んだときの値（変更があるかを比べる）。</summary>
    Private _loadedFrequentCount As Integer
    Private _loadedRecentCount As Integer
    Private _loadedHalfLifeDays As Integer
    Private _loadedFrequentKind As UsageKind
    Private _loadedRecentKind As UsageKind
    Private _loadedShowFrequent As Boolean
    Private _loadedShowRecent As Boolean
    Private _loadedExpandTree As Boolean
    Private _loadedExcluded As New List(Of String)()

    ''' <summary>編集中の記録しない場所（一覧の行と同じ順）。</summary>
    Private ReadOnly _editedExcluded As New List(Of String)()

    ''' <summary>適用したときに足した記録しない場所（適用の後で、その場所と配下の既存の記録を消す）。</summary>
    Private _excludedAddedOnApply As New List(Of String)()

    ''' <summary>適用で、件数・半減期・記録しない場所が変わったか（変わったら、起動している間の並びを捨てて並べ直す。02 §4.3、M4-07）。</summary>
    Private _orderChangedOnApply As Boolean

    ''' <summary>クイックアクセスのデータベース（開き終えるまで・開けなかったときは Nothing）。</summary>
    Private _startup As AppServices.QuickAccessStartup

    ''' <summary>変わったら一覧を読み直すために見ている、よく使うの置き場所（ページのハンドルを壊したら外す）。</summary>
    Private _watchedUsage As UsageStore

    ''' <summary>一覧に出している場所（一覧の行と同じ順）。</summary>
    Private ReadOnly _hiddenPaths As New List(Of String)()

    ''' <summary>一覧を読み直した回数（読み直している間に、また変わったら、古い結果を出さない）。</summary>
    Private _hiddenVersion As Integer

    ''' <summary>戻す・消去の途中（ボタンを触れない）。</summary>
    Private _busy As Boolean

    Public Sub New()
        InitializeComponent()
    End Sub

    Public Event DirtyChanged As EventHandler Implements ISettingsPage.DirtyChanged

    Public ReadOnly Property IsDirty As Boolean Implements ISettingsPage.IsDirty
        Get
            Return CInt(FrequentCountUpDown.Value) <> _loadedFrequentCount OrElse CInt(RecentCountUpDown.Value) <> _loadedRecentCount OrElse
                   CInt(HalfLifeUpDown.Value) <> _loadedHalfLifeDays OrElse SelectedKind(FrequentKindComboBox) <> _loadedFrequentKind OrElse
                   SelectedKind(RecentKindComboBox) <> _loadedRecentKind OrElse ExpandTreeCheckBox.Checked <> _loadedExpandTree OrElse
                   FrequentSidebarCheckBox.Checked <> _loadedShowFrequent OrElse RecentSidebarCheckBox.Checked <> _loadedShowRecent OrElse
                   Not _editedExcluded.SequenceEqual(_loadedExcluded, StringComparer.OrdinalIgnoreCase)
        End Get
    End Property

    Friend Sub LoadFrom(settings As AppSettings) Implements ISettingsPage.LoadFrom
        _loading = True
        Try
            Dim quickAccess As QuickAccessSettings = settings.QuickAccess
            _loadedFrequentCount = quickAccess.FrequentCount
            _loadedRecentCount = quickAccess.RecentCount
            _loadedHalfLifeDays = quickAccess.HalfLifeDays
            FrequentCountUpDown.Value = Clamp(FrequentCountUpDown, _loadedFrequentCount)
            RecentCountUpDown.Value = Clamp(RecentCountUpDown, _loadedRecentCount)
            HalfLifeUpDown.Value = Clamp(HalfLifeUpDown, _loadedHalfLifeDays)
            _loadedFrequentKind = settings.Explorer.FrequentKind
            _loadedRecentKind = settings.Explorer.RecentKind
            FrequentKindComboBox.SelectedIndex = KindIndex(_loadedFrequentKind)
            RecentKindComboBox.SelectedIndex = KindIndex(_loadedRecentKind)
            _loadedShowFrequent = settings.Explorer.ShowFrequentSection
            _loadedShowRecent = settings.Explorer.ShowRecentSection
            FrequentSidebarCheckBox.Checked = _loadedShowFrequent
            RecentSidebarCheckBox.Checked = _loadedShowRecent
            UpdateKindEnabled()
            _loadedExpandTree = settings.Explorer.ExpandTreeToCurrentFolder
            ExpandTreeCheckBox.Checked = _loadedExpandTree
            _loadedExcluded = New List(Of String)(quickAccess.ExcludedLocations)
            _editedExcluded.Clear()
            _editedExcluded.AddRange(_loadedExcluded)
            ShowExcluded(New String() {})
        Finally
            _loading = False
        End Try
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
        LoadHidden()
    End Sub

    ''' <summary>
    ''' ページを出したとき、開いている間にサイドバーの右クリックで替えた種類に合わせる（この設定ウィンドウで触っていない欄だけ。触った欄は、その入力を残す。B-ST-06）。
    ''' </summary>
    Private Sub QuickAccessSettingsPage_VisibleChanged(sender As Object, e As EventArgs) Handles Me.VisibleChanged
        If Not Visible OrElse _loading OrElse AppServices.Settings Is Nothing Then Return
        Dim current As ExplorerSettings = AppServices.Settings.Explorer
        _loading = True
        Try
            If SelectedKind(FrequentKindComboBox) = _loadedFrequentKind AndAlso current.FrequentKind <> _loadedFrequentKind Then
                _loadedFrequentKind = current.FrequentKind
                FrequentKindComboBox.SelectedIndex = KindIndex(_loadedFrequentKind)
            End If
            If SelectedKind(RecentKindComboBox) = _loadedRecentKind AndAlso current.RecentKind <> _loadedRecentKind Then
                _loadedRecentKind = current.RecentKind
                RecentKindComboBox.SelectedIndex = KindIndex(_loadedRecentKind)
            End If
        Finally
            _loading = False
        End Try
    End Sub

    Friend Function ValidateChanges() As Boolean Implements ISettingsPage.ValidateChanges
        ' 範囲の中の値だけなので、誤りはない
        Return True
    End Function

    Friend Sub ApplyTo(settings As AppSettings) Implements ISettingsPage.ApplyTo
        Dim quickAccess As QuickAccessSettings = settings.QuickAccess
        _orderChangedOnApply = quickAccess.FrequentCount <> CInt(FrequentCountUpDown.Value) OrElse quickAccess.RecentCount <> CInt(RecentCountUpDown.Value) OrElse
                               quickAccess.HalfLifeDays <> CInt(HalfLifeUpDown.Value)
        quickAccess.FrequentCount = CInt(FrequentCountUpDown.Value)
        quickAccess.RecentCount = CInt(RecentCountUpDown.Value)
        quickAccess.HalfLifeDays = CInt(HalfLifeUpDown.Value)
        ' サイドバーに出す種類（M4-60）。欄を変えたときだけ書く（設定ウィンドウを開いている間に、サイドバーの右クリックで変えた種類を戻さない）。
        ' 変えても並びは捨てない（種類ごとに別の並びを持つ）。開いているウィンドウは AfterApplied で出し直す
        If SelectedKind(FrequentKindComboBox) <> _loadedFrequentKind Then settings.Explorer.FrequentKind = SelectedKind(FrequentKindComboBox)
        If SelectedKind(RecentKindComboBox) <> _loadedRecentKind Then settings.Explorer.RecentKind = SelectedKind(RecentKindComboBox)
        ' 節をサイドバーに出すか（M4-280。開いているウィンドウは AfterApplied で外す・置き直す）
        settings.Explorer.ShowFrequentSection = FrequentSidebarCheckBox.Checked
        settings.Explorer.ShowRecentSection = RecentSidebarCheckBox.Checked
        ' 表示中のフォルダまで開くか（M4-161a。開いているウィンドウは、次にフォルダを表示したときに読む）
        settings.Explorer.ExpandTreeToCurrentFolder = ExpandTreeCheckBox.Checked
        ' 足した場所（今の設定にない場所）を覚えておき、適用の後で既存の記録を消す。リストは入れ替える（記録するスレッドが読んでいる写しを変えない）
        Dim before As List(Of String) = quickAccess.ExcludedLocations
        _excludedAddedOnApply = _editedExcluded.Where(Function(location) Not before.Contains(location, StringComparer.OrdinalIgnoreCase)).ToList()
        If _excludedAddedOnApply.Count > 0 Then _orderChangedOnApply = True
        quickAccess.ExcludedLocations = New List(Of String)(_editedExcluded)
    End Sub

    ''' <summary>取り込んだ設定の値を、変更として入れる（設定のインポート。M3-45）。記録しない場所は端末ごとの値なので、触らない。</summary>
    Friend Sub ImportFrom(settings As AppSettings) Implements ISettingsPage.ImportFrom
        Dim quickAccess As QuickAccessSettings = settings.QuickAccess
        FrequentCountUpDown.Value = Clamp(FrequentCountUpDown, quickAccess.FrequentCount)
        RecentCountUpDown.Value = Clamp(RecentCountUpDown, quickAccess.RecentCount)
        HalfLifeUpDown.Value = Clamp(HalfLifeUpDown, quickAccess.HalfLifeDays)
        FrequentKindComboBox.SelectedIndex = KindIndex(settings.Explorer.FrequentKind)
        RecentKindComboBox.SelectedIndex = KindIndex(settings.Explorer.RecentKind)
        FrequentSidebarCheckBox.Checked = settings.Explorer.ShowFrequentSection
        RecentSidebarCheckBox.Checked = settings.Explorer.ShowRecentSection
        UpdateKindEnabled()
        ExpandTreeCheckBox.Checked = settings.Explorer.ExpandTreeToCurrentFolder
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

    Friend Sub AfterApplied() Implements ISettingsPage.AfterApplied
        ' 件数・半減期・記録しない場所を変えたら、起動している間の並びを捨てる（利用者の操作なので、今の順で並べ直す。M4-07）
        Dim resetOrder As Boolean = _orderChangedOnApply
        _orderChangedOnApply = False
        ApplyToRunning(resetOrder)
        Dim added As List(Of String) = _excludedAddedOnApply
        _excludedAddedOnApply = New List(Of String)()
        ' 待たない（消し終えたら、変更の知らせでサイドバー・一覧を読み直す。消せなかったら記録する）
        If added.Count > 0 Then AppServices.RemoveUsageUnderAsync(added)
    End Sub

    ''' <summary>
    ''' 適用した値を、動いている部品へ渡す: 開いているエクスプローラウィンドウのサイドバー・候補表示を新しい件数で出し直し、半減期を利用の記録に渡す
    ''' （変わったら、検索の並びの写しとサイドバーを作り直す合図が出る）。データベースを開き終えていなければ、開き終えてから渡す。
    ''' resetOrder なら、半減期を渡した後で、起動している間の並びを捨ててから出し直させる（新しい半減期のスコアの順で並べ直すように。M4-07）。
    ''' </summary>
    Private Shared Async Sub ApplyToRunning(resetOrder As Boolean)
        Try
            ' 開けなかったときも、例外ではなくデータベースのない結果になる（AppServices.OpenAppDatabase）
            Dim startup As AppServices.QuickAccessStartup = Await AppServices.QuickAccess
            If startup.Usage IsNot Nothing Then startup.Usage.HalfLife = AppServices.Settings.QuickAccess.HalfLife
            If resetOrder Then AppServices.QuickAccessOrders.Reset()
            For Each window As ExplorerForm In Application.OpenForms.OfType(Of ExplorerForm)().ToList()
                window.QuickAccessSettingsChanged()
            Next
        Catch ex As Exception
            ' 想定外（変更の知らせを受けた側の失敗など）。設定は保存済みで、次の起動では効く。Async Sub の外へ出さない
            AppServices.Log.Write(LogLevel.Error, "クイックアクセスの設定を、動いているウィンドウへ渡せなかった", ex)
        End Try
    End Sub

    ''' <summary>
    ''' 「よく使うから外す」とした場所の一覧を、UI スレッドの外で読み直す（データベースを開き終えるまで待つ）。選んでいた場所は選び直す。
    ''' ページのハンドルがあれば、よく使うの変更を見始める（ハンドルを作る前〔ページを開く前〕は見ない。開いたときに読み直す）。
    ''' </summary>
    Private Async Sub LoadHidden()
        _hiddenVersion += 1
        Dim version As Integer = _hiddenVersion
        If _startup Is Nothing Then
            _startup = Await AppServices.QuickAccess
            If IsDisposed OrElse version <> _hiddenVersion Then Return
        End If
        If IsDisposed Then Return
        Dim usage As UsageStore = _startup.Usage
        If usage Is Nothing Then
            HiddenStatusLabel.Text = "読み込めませんでした（ログを確認してください）"
            UpdateButtons()
            Return
        End If
        If IsHandleCreated AndAlso Not RecreatingHandle Then WatchUsage(usage)
        Dim entries As List(Of UsageEntry)
        Try
            entries = Await Task.Run(Function() usage.GetHidden())
        Catch ex As Exception
            ' データベースを読めなかった（使用中など）。前の一覧のまま
            AppServices.Log.Write(LogLevel.Warning, "「よく使うから外す」とした場所を読めなかった", ex)
            If Not IsDisposed AndAlso version = _hiddenVersion Then HiddenStatusLabel.Text = "読み込めませんでした（" & ex.Message & "）"
            Return
        End Try
        If IsDisposed OrElse version <> _hiddenVersion Then Return
        Dim selected As New HashSet(Of String)(HiddenList.SelectedIndices.Cast(Of Integer)().Select(Function(index) _hiddenPaths(index)), StringComparer.OrdinalIgnoreCase)
        HiddenList.BeginUpdate()
        Try
            HiddenList.Items.Clear()
            _hiddenPaths.Clear()
            For Each entry As UsageEntry In entries
                ' 戻すときは照合用の表記、一覧に出すのは表示用の表記（07 §1 #315）
                _hiddenPaths.Add(entry.Path)
                HiddenList.Items.Add(DisplayText(entry.DisplayPath))
                If selected.Contains(entry.Path) Then HiddenList.SetSelected(HiddenList.Items.Count - 1, True)
            Next
        Finally
            HiddenList.EndUpdate()
        End Try
        HiddenStatusLabel.Text = If(entries.Count = 0, "ありません", entries.Count.ToString("N0", Globalization.CultureInfo.CurrentCulture) & " 件")
        UpdateButtons()
    End Sub

    ''' <summary>
    ''' 一覧の行の文字: 名前の後に、親のフォルダのパスを添える（長いパスでも、見分ける名前が右で切れないように）。ドライブ・共有の直下は、パスのまま。
    ''' </summary>
    Private Shared Function DisplayText(path As String) As String
        Dim name As String = FolderPath.GetName(path)
        Dim parent As String = FolderPath.GetParent(path)
        If String.IsNullOrEmpty(name) OrElse String.IsNullOrEmpty(parent) Then Return path
        Return name & "（" & parent & "）"
    End Function

    ''' <summary>よく使うの変更を見る（ほかのウィンドウで外したとき・履歴を消したときに、一覧を読み直す）。</summary>
    Private Sub WatchUsage(usage As UsageStore)
        If _watchedUsage Is usage Then Return
        If _watchedUsage IsNot Nothing Then RemoveHandler _watchedUsage.Changed, AddressOf Usage_Changed
        _watchedUsage = usage
        AddHandler usage.Changed, AddressOf Usage_Changed
    End Sub

    ''' <summary>よく使うが変わった（変えたスレッドから届く）。UI スレッドで一覧を読み直す。</summary>
    Private Sub Usage_Changed(sender As Object, e As EventArgs)
        Try
            If IsHandleCreated AndAlso Not IsDisposed Then BeginInvoke(New MethodInvoker(AddressOf LoadHidden))
        Catch ex As InvalidOperationException
            ' 確かめた後でハンドルを壊した（設定ウィンドウを閉じた）。読み直さなくてよい
        End Try
    End Sub

    ''' <summary>
    ''' ページのハンドルを作った（初めてページを開いた）。一覧を読み直し、よく使うの変更を見始める（ハンドルがない間の変更の知らせは受けないので、
    ''' ここで今の一覧にする）。
    ''' </summary>
    Private Sub QuickAccessSettingsPage_HandleCreated(sender As Object, e As EventArgs) Handles Me.HandleCreated
        If RecreatingHandle Then Return
        LoadHidden()
    End Sub

    ''' <summary>ページのハンドルを壊した（設定ウィンドウを閉じた）。よく使うの変更を見るのをやめる。</summary>
    Private Sub QuickAccessSettingsPage_HandleDestroyed(sender As Object, e As EventArgs) Handles Me.HandleDestroyed
        If RecreatingHandle Then Return
        StopWatchingUsage()
    End Sub

    ''' <summary>ページを破棄した（ハンドルを作らずに閉じたときも。念のため、よく使うの変更を見るのをやめる）。</summary>
    Private Sub QuickAccessSettingsPage_Disposed(sender As Object, e As EventArgs) Handles Me.Disposed
        StopWatchingUsage()
    End Sub

    ''' <summary>よく使うの変更を見るのをやめ、読み直しの途中の結果を捨てる。</summary>
    Private Sub StopWatchingUsage()
        If _watchedUsage IsNot Nothing Then RemoveHandler _watchedUsage.Changed, AddressOf Usage_Changed
        _watchedUsage = Nothing
        _hiddenVersion += 1
    End Sub

    ''' <summary>ボタンを、選んでいる行・データベースの有無・操作の途中かに合わせる。</summary>
    Private Sub UpdateButtons()
        Dim available As Boolean = _startup IsNot Nothing AndAlso _startup.Usage IsNot Nothing AndAlso _startup.Recent IsNot Nothing
        RestoreHiddenButton.Enabled = available AndAlso Not _busy AndAlso HiddenList.SelectedIndices.Count > 0
        ClearHistoryButton.Enabled = available AndAlso Not _busy
    End Sub

    Private Sub HiddenList_SelectedIndexChanged(sender As Object, e As EventArgs) Handles HiddenList.SelectedIndexChanged
        UpdateButtons()
    End Sub

    ''' <summary>選んだ場所を「よく使う」に戻す（02 §4.5。すぐに戻す。一覧は変更の知らせで読み直す）。</summary>
    Private Async Sub RestoreHiddenButton_Click(sender As Object, e As EventArgs) Handles RestoreHiddenButton.Click
        Dim usage As UsageStore = If(_startup Is Nothing, Nothing, _startup.Usage)
        If usage Is Nothing OrElse _busy OrElse HiddenList.SelectedIndices.Count = 0 Then Return
        Dim paths As List(Of String) = HiddenList.SelectedIndices.Cast(Of Integer)().Select(Function(index) _hiddenPaths(index)).ToList()
        _busy = True
        UpdateButtons()
        Try
            Await Task.Run(Sub()
                               For Each path As String In paths
                                   usage.SetHidden(path, False)
                               Next
                           End Sub)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "「よく使うから外す」とした場所を戻せなかった", ex)
            If Not IsDisposed Then
                MessageBox.Show(FindForm(), "よく使うに戻せませんでした（" & ex.Message & "）。", "設定 - MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            End If
        Finally
            _busy = False
        End Try
        If IsDisposed Then Return
        ' 戻した行を選ばないように（続けて戻す操作で、別の行を戻さない）
        HiddenList.ClearSelected()
        LoadHidden()
    End Sub

    ''' <summary>
    ''' 履歴をすべて消す（02 §4.5 の全消去。確かめてから。よく使うのスコアと「よく使うから外す」の印、最近使った。ピン留めは残す）。開いている
    ''' ウィンドウのサイドバー・検索の並びの写しは、変更の知らせで作り直す。
    ''' </summary>
    Private Async Sub ClearHistoryButton_Click(sender As Object, e As EventArgs) Handles ClearHistoryButton.Click
        If _startup Is Nothing OrElse _busy Then Return
        Dim usage As UsageStore = _startup.Usage
        Dim recent As RecentStore = _startup.Recent
        If usage Is Nothing OrElse recent Is Nothing Then Return
        If MessageBox.Show(FindForm(), "よく使う・最近使った履歴をすべて消去しますか？" & vbCrLf & "（「よく使うから外す」の印も消えます。ピン留めはそのままです。元に戻せません）",
                           "履歴の消去", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then
            Return
        End If
        If IsDisposed Then Return
        _busy = True
        UpdateButtons()
        Try
            Await Task.Run(Sub()
                               usage.Clear()
                               recent.Clear()
                           End Sub)
            ' 起動している間の並びも捨てる（M4-07）
            AppServices.QuickAccessOrders.Reset()
            AppServices.Log.Write(LogLevel.Info, "よく使う・最近使った履歴を消去した")
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "よく使う・最近使った履歴を消去できなかった", ex)
            If Not IsDisposed Then
                MessageBox.Show(FindForm(), "履歴を消去できませんでした（" & ex.Message & "）。", "設定 - MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            End If
        Finally
            _busy = False
        End Try
        If IsDisposed Then Return
        LoadHidden()
    End Sub

    ''' <summary>記録しない場所の一覧の行を出し直す（選んでいた場所は選び直す）。</summary>
    Private Sub ShowExcluded(Optional selectPaths As IEnumerable(Of String) = Nothing)
        Dim selected As New HashSet(Of String)(If(selectPaths, ExcludedList.SelectedIndices.Cast(Of Integer)().Select(Function(index) _editedExcluded(index)).ToList()),
                                               StringComparer.OrdinalIgnoreCase)
        ExcludedList.BeginUpdate()
        Try
            ExcludedList.Items.Clear()
            For Each location As String In _editedExcluded
                ExcludedList.Items.Add(DisplayText(location))
                If selected.Contains(location) Then ExcludedList.SetSelected(ExcludedList.Items.Count - 1, True)
            Next
        Finally
            ExcludedList.EndUpdate()
        End Try
        RemoveExcludedButton.Enabled = ExcludedList.SelectedIndices.Count > 0
    End Sub

    ''' <summary>
    ''' 入力したパスを記録しない場所に足す（02 §4.5。適用したときに効く）。環境変数を展開し、絶対パスでない形・<c>\\?\</c> の形と、同じ場所の 2 つ目は拒む。
    ''' 場所があるかは確かめない（つながっていない NAS の場所も足せるように。UI スレッドで待たないため）。
    ''' </summary>
    Private Sub AddExcluded(text As String)
        Dim input As String = Environment.ExpandEnvironmentVariables(If(text, "")).Trim().Trim(""""c)
        If input.Length = 0 Then Return
        Dim location As String = UsageExclusion.Normalize(input)
        If location Is Nothing Then
            ShowExcludedError("記録しない場所にできるパスではありません。ドライブ（D:\）・フォルダ（D:\work）・共有（\\server\share）の形で入力してください。")
            Return
        End If
        If _editedExcluded.Any(Function(existing) String.Equals(existing, location, StringComparison.OrdinalIgnoreCase)) Then
            ShowExcludedError("すでに足しています: " & location)
            Return
        End If
        _editedExcluded.Add(location)
        ExcludedPathTextBox.Clear()
        ShowExcluded({location})
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>選んだ記録しない場所を外す（適用したときに効く。消した記録は戻らない）。</summary>
    Private Sub RemoveSelectedExcluded()
        Dim indices As List(Of Integer) = ExcludedList.SelectedIndices.Cast(Of Integer)().OrderByDescending(Function(index) index).ToList()
        If indices.Count = 0 Then Return
        For Each index As Integer In indices
            _editedExcluded.RemoveAt(index)
        Next
        ShowExcluded(New String() {})
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>足せないわけを知らせ、入力欄へ戻る（入力を直して続けられるように）。</summary>
    Private Sub ShowExcludedError(message As String)
        MessageBox.Show(FindForm(), message, "設定 - MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        If Not IsDisposed AndAlso ExcludedPathTextBox.CanFocus Then ExcludedPathTextBox.Focus()
    End Sub

    Private Sub AddExcludedButton_Click(sender As Object, e As EventArgs) Handles AddExcludedButton.Click
        AddExcluded(ExcludedPathTextBox.Text)
    End Sub

    Private Sub RemoveExcludedButton_Click(sender As Object, e As EventArgs) Handles RemoveExcludedButton.Click
        RemoveSelectedExcluded()
    End Sub

    Private Sub ExcludedList_SelectedIndexChanged(sender As Object, e As EventArgs) Handles ExcludedList.SelectedIndexChanged
        RemoveExcludedButton.Enabled = ExcludedList.SelectedIndices.Count > 0
    End Sub

    Private Sub ExcludedList_KeyDown(sender As Object, e As KeyEventArgs) Handles ExcludedList.KeyDown
        If e.KeyCode = Keys.Delete AndAlso e.Modifiers = Keys.None Then
            e.Handled = True
            RemoveSelectedExcluded()
        End If
    End Sub

    Private Sub ExcludedPathTextBox_KeyDown(sender As Object, e As KeyEventArgs) Handles ExcludedPathTextBox.KeyDown
        ' Enter は、設定ウィンドウの OK ではなく、追加にする
        If e.KeyCode = Keys.Enter AndAlso e.Modifiers = Keys.None Then
            e.SuppressKeyPress = True
            e.Handled = True
            AddExcluded(ExcludedPathTextBox.Text)
        End If
    End Sub

    Private Sub ExcludedPathTextBox_Enter(sender As Object, e As EventArgs) Handles ExcludedPathTextBox.Enter
        ' 入力している間は、Enter で設定ウィンドウを閉じない（Enter は追加にする）
        Dim form As Form = FindForm()
        If form IsNot Nothing Then form.AcceptButton = Nothing
    End Sub

    Private Sub ExcludedPathTextBox_Leave(sender As Object, e As EventArgs) Handles ExcludedPathTextBox.Leave
        Dim form As SettingsForm = TryCast(FindForm(), SettingsForm)
        If form IsNot Nothing Then form.AcceptButton = form.OkSettingsButton
    End Sub

    ''' <summary>「参照...」: フォルダを選ぶ画面で選んだフォルダを足す。</summary>
    Private Sub BrowseExcludedButton_Click(sender As Object, e As EventArgs) Handles BrowseExcludedButton.Click
        Dim picked As String
        Try
            ' 最初に開くフォルダは渡さない（ネットワークの場所を、開く前に UI スレッドで待たないように）
            picked = FolderPicker.Pick(FindForm(), "記録しない場所を選ぶ", Nothing)
        Catch ex As Exception When TypeOf ex Is COMException OrElse TypeOf ex Is InvalidCastException
            AppServices.Log.Write(LogLevel.Warning, "フォルダを選ぶ画面を出せなかった", ex)
            ShowExcludedError("フォルダを選ぶ画面を出せませんでした。パスを入力して「追加」を押してください。")
            Return
        End Try
        If picked Is Nothing Then Return
        AddExcluded(picked)
    End Sub

    ''' <summary>value を、上下の範囲に収める（設定ファイルで範囲に収めているが、念のため）。</summary>
    Private Shared Function Clamp(upDown As NumericUpDown, value As Integer) As Decimal
        Return Math.Max(upDown.Minimum, Math.Min(upDown.Maximum, CDec(value)))
    End Function

    ''' <summary>種類の欄の行（デザイナの並び: すべて・フォルダだけ・ファイルだけ）。</summary>
    Private Shared Function KindIndex(kind As UsageKind) As Integer
        Select Case kind
            Case UsageKind.Folders
                Return 1
            Case UsageKind.Files
                Return 2
            Case Else
                Return 0
        End Select
    End Function

    ''' <summary>種類の欄で選んでいる種類（選んでいなければ、すべて）。</summary>
    Private Shared Function SelectedKind(comboBox As ComboBox) As UsageKind
        Select Case comboBox.SelectedIndex
            Case 1
                Return UsageKind.Folders
            Case 2
                Return UsageKind.Files
            Case Else
                Return UsageKind.All
        End Select
    End Function

    Private Sub Changed(sender As Object, e As EventArgs) Handles FrequentCountUpDown.ValueChanged, RecentCountUpDown.ValueChanged, HalfLifeUpDown.ValueChanged,
                                                                  FrequentKindComboBox.SelectedIndexChanged, RecentKindComboBox.SelectedIndexChanged,
                                                                  ExpandTreeCheckBox.CheckedChanged, FrequentSidebarCheckBox.CheckedChanged,
                                                                  RecentSidebarCheckBox.CheckedChanged
        If sender Is FrequentSidebarCheckBox OrElse sender Is RecentSidebarCheckBox Then UpdateKindEnabled()
        If _loading Then Return
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>サイドバーに出さない節の、種類（表示）の欄を淡くする（種類はサイドバーにだけ効くため。M4-280）。</summary>
    Private Sub UpdateKindEnabled()
        FrequentKindLabel.Enabled = FrequentSidebarCheckBox.Checked
        FrequentKindComboBox.Enabled = FrequentSidebarCheckBox.Checked
        RecentKindLabel.Enabled = RecentSidebarCheckBox.Checked
        RecentKindComboBox.Enabled = RecentSidebarCheckBox.Checked
    End Sub

End Class
