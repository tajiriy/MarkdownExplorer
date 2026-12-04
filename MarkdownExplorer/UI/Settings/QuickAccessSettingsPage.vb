Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Settings

''' <summary>
''' 設定ウィンドウの「クイックアクセス」ページ（02 §4.3〜§4.5・§10。M3-36）。「よく使う」の表示件数と半減期、「最近使った」の表示件数（サイドバーと
''' 候補表示の両方に効き、適用したら開いているウィンドウと検索の並びの写しにすぐ効く。07 §1 #184）。「よく使うから外す」とした場所の一覧と戻す操作、
''' 履歴の全消去（よく使う・外した印・最近使った。ピンは残す）。戻す・消去は利用の記録（app.db）の操作なので、OK・適用を待たずにすぐ行う。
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
                   CInt(HalfLifeUpDown.Value) <> _loadedHalfLifeDays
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
        Finally
            _loading = False
        End Try
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
        LoadHidden()
    End Sub

    Friend Function ValidateChanges() As Boolean Implements ISettingsPage.ValidateChanges
        ' 範囲の中の値だけなので、誤りはない
        Return True
    End Function

    Friend Sub ApplyTo(settings As AppSettings) Implements ISettingsPage.ApplyTo
        Dim quickAccess As QuickAccessSettings = settings.QuickAccess
        quickAccess.FrequentCount = CInt(FrequentCountUpDown.Value)
        quickAccess.RecentCount = CInt(RecentCountUpDown.Value)
        quickAccess.HalfLifeDays = CInt(HalfLifeUpDown.Value)
    End Sub

    Friend Sub AfterApplied() Implements ISettingsPage.AfterApplied
        ApplyToRunning()
    End Sub

    ''' <summary>
    ''' 適用した値を、動いている部品へ渡す: 開いているエクスプローラウィンドウのサイドバー・候補表示を新しい件数で出し直し、半減期を利用の記録に渡す
    ''' （変わったら、検索の並びの写しとサイドバーを作り直す合図が出る）。データベースを開き終えていなければ、開き終えてから渡す。
    ''' </summary>
    Private Shared Async Sub ApplyToRunning()
        Try
            For Each window As ExplorerForm In Application.OpenForms.OfType(Of ExplorerForm)().ToList()
                window.QuickAccessSettingsChanged()
            Next
            ' 開けなかったときも、例外ではなくデータベースのない結果になる（AppServices.OpenAppDatabase）
            Dim startup As AppServices.QuickAccessStartup = Await AppServices.QuickAccess
            If startup.Usage IsNot Nothing Then startup.Usage.HalfLife = AppServices.Settings.QuickAccess.HalfLife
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
                _hiddenPaths.Add(entry.Path)
                HiddenList.Items.Add(DisplayText(entry.Path))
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

    ''' <summary>value を、上下の範囲に収める（設定ファイルで範囲に収めているが、念のため）。</summary>
    Private Shared Function Clamp(upDown As NumericUpDown, value As Integer) As Decimal
        Return Math.Max(upDown.Minimum, Math.Min(upDown.Maximum, CDec(value)))
    End Function

    Private Sub Changed(sender As Object, e As EventArgs) Handles FrequentCountUpDown.ValueChanged, RecentCountUpDown.ValueChanged, HalfLifeUpDown.ValueChanged
        If _loading Then Return
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

End Class
