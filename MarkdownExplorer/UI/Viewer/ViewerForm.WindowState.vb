Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Core.Viewer
Imports MarkdownExplorer.Platform

' ビューワのウィンドウの状態の記憶（02 §7.1・03 §4。M2-51）と、DPI に合わせた分割の位置。位置・大きさ・パネルの幅と表示・倍率の復元と保存、閉じるときの後始末、
' DPI が変わったときの分割の合わせ直し。
Partial Class ViewerForm

    ' ---- ウィンドウの状態の記憶（02 §7.1・03 §4。M2-51） ----

    ''' <summary>新しいビューワを、開いていたビューワからずらす量（96 DPI での値）。</summary>
    Private Const NewWindowOffset As Integer = 30

    ''' <summary>
    ''' 最後に閉じたビューワの状態（位置・大きさ・最大化、パネルの幅と表示、倍率）を戻す（M2-51）。ほかのビューワを開いていれば、その大きさと最大化を
    ''' 引き継いで少しずらす。保存した位置が今の画面に見えないときは、OS の既定の位置のままにする（エクスプローラと同じ。M1-25）。
    ''' </summary>
    Private Function RestoreWindowState() As Boolean
        Dim settings As ViewerSettings = AppServices.Settings.Viewer
        If settings.FilePanelWidth > 0 Then _logicalFilePanelWidth = settings.FilePanelWidth
        If settings.TocWidth > 0 Then _logicalTocWidth = settings.TocWidth
        MainSplit.Panel1Collapsed = Not settings.ShowFilePanel
        ContentSplit.Panel2Collapsed = Not settings.ShowToc
        SetZoom(settings.Zoom)
        Dim placement As WindowPlacement = Nothing
        If PlacementSource IsNot Nothing AndAlso Not PlacementSource.IsDisposed Then
            ' ずらす量は、位置を引き継ぐ窓の DPI で決める（この窓は、作ったときのシステムの DPI のままのことがある。M4-370）
            Dim offset As Integer = SplitLayout.ToDevice(NewWindowOffset, PlacementSource.DeviceDpi)
            Dim source As Rectangle = If(PlacementSource.WindowState = FormWindowState.Normal, PlacementSource.Bounds, PlacementSource.RestoreBounds)
            source.Offset(offset, offset)
            placement = WindowPlacement.FromRectangle(source, PlacementSource.WindowState = FormWindowState.Maximized)
        ElseIf settings.Window IsNot Nothing Then
            placement = settings.Window
        End If
        ' 開いていたビューワは、この後は使わない（閉じた後まで参照を持ち続けない）
        PlacementSource = Nothing
        If placement Is Nothing OrElse Not placement.IsUsable(Screen.AllScreens.Select(Function(screen) screen.WorkingArea)) Then Return False
        ' 大きさを変えると分割の位置が動くが、まだ DPI に合わせる前なので、利用者が変えた幅として覚えない
        _applyingDpiLayout = True
        Try
            StartPosition = FormStartPosition.Manual
            Dim target As Rectangle = placement.ToRectangle()
            Dim dpiBefore As Integer = DeviceDpi
            Bounds = target
            ' 拡大率の違うモニターの位置なら、DPI の変化の知らせで WinForms が OS の勧める大きさへ縮めるので、保存した大きさへ戻す（M4-369。エクスプローラと同じ）
            If DeviceDpi <> dpiBefore Then Bounds = target
            If placement.Maximized Then WindowState = FormWindowState.Maximized
        Finally
            _applyingDpiLayout = False
        End Try
        Return True
    End Function

    ''' <summary>
    ''' 閉じるときに、ウィンドウの状態を設定に覚える（最後に閉じたビューワのものが残る。保存はホストが終了時に行う）。集中モードのまま閉じたら、入る前のパネルの
    ''' 表示を覚える（07 §1 #155）。
    ''' </summary>
    Private Sub SaveWindowState()
        Dim settings As ViewerSettings = AppServices.Settings.Viewer
        Dim normalBounds As Rectangle = If(WindowState = FormWindowState.Normal, Bounds, RestoreBounds)
        settings.Window = WindowPlacement.FromRectangle(normalBounds, WindowState = FormWindowState.Maximized)
        settings.FilePanelWidth = _logicalFilePanelWidth
        settings.TocWidth = _logicalTocWidth
        settings.ShowFilePanel = If(_focusMode, _filePanelBeforeFocus, Not MainSplit.Panel1Collapsed)
        settings.ShowToc = If(_focusMode, _tocPanelBeforeFocus, Not ContentSplit.Panel2Collapsed)
        settings.Zoom = _zoom
    End Sub

    ''' <summary>OS のシャットダウンの前に、閉じずに状態を設定へ書く（HostForm が保存の前に呼ぶ。確かめは出さない。編集モードの未保存の確かめは変えない。何度呼んでもよい。M4-366）。</summary>
    Friend Sub SaveStateForShutdown()
        If IsDisposed OrElse Not _layoutReady Then Return
        SaveWindowState()
    End Sub

    Private Sub ViewerForm_FormClosed(sender As Object, e As FormClosedEventArgs) Handles MyBase.FormClosed
        _panelBrowse.Cancel()
        ' 順番を待っている読み込みと、時間切れの後の読み直しをやめる（閉じた後に、クラウドのみの文書のダウンロードが始まらないように。M4-329）
        _loadVersion += 1
        If _loadCancellation IsNot Nothing Then _loadCancellation.Cancel()
        SaveWindowState()
        DiscardPrefetch(_prefetch)
        _prefetch = Nothing
        Dim service As IndexService = AppServices.Index
        If service IsNot Nothing Then RemoveHandler service.Loaded, AddressOf IndexService_Loaded
        If _reload IsNot Nothing Then _reload.Dispose()
        If _fileTips IsNot Nothing Then _fileTips.Dispose()
        If _tocTips IsNot Nothing Then _tocTips.Dispose()
    End Sub

    ''' <summary>DPI が変わった（拡大率の違うモニターへ移った）。WinForms がフォームを拡大した後で、分割の位置を合わせる。</summary>
    Private Sub ViewerForm_DpiChanged(sender As Object, e As DpiChangedEventArgs) Handles MyBase.DpiChanged
        If Not _layoutReady Then Return
        _applyingDpiLayout = True
        BeginInvoke(New MethodInvoker(AddressOf ApplyDpiLayout))
    End Sub

    ''' <summary>分割の位置を、今の DPI に合わせる。</summary>
    Private Sub ApplyDpiLayout()
        _applyingDpiLayout = True
        Try
            ' 隠しているパネルの分割は、出したときに合わせる（M2-48）
            If Not MainSplit.Panel1Collapsed Then SetSplitterDistance(MainSplit, ToDevice(_logicalFilePanelWidth))
            If Not ContentSplit.Panel2Collapsed Then SetSplitterDistance(ContentSplit, ContentSplit.Width - ContentSplit.SplitterWidth - ToDevice(_logicalTocWidth))
            ' ファイルパネルの字下げ（96 DPI で 12px。TreeView.Indent は WinForms が DPI に合わせない。03 §4、M4-09）
            FileTree.Indent = LogicalToDeviceUnits(FileTreeIndent)
        Finally
            _applyingDpiLayout = False
        End Try
        ' ツールバーのボタンの幅も DPI に合わせて変わるので、パスの欄の幅を合わせ直す（M3-00m）
        FitPathLabel()
    End Sub

    ''' <summary>最初に出した後に、ボタンの幅が決まった状態で、ツールバーのパスの欄の幅を合わせ直す（M3-00m）。</summary>
    Private Sub ViewerForm_Shown(sender As Object, e As EventArgs) Handles MyBase.Shown
        FitPathLabel()
    End Sub

    ''' <summary>分割の位置を、両側の最小の幅に収めて設定する（収まらないほど狭ければ変えない）。</summary>
    Private Shared Sub SetSplitterDistance(split As SplitContainer, distance As Integer)
        Dim maximum As Integer = split.Width - split.SplitterWidth - split.Panel2MinSize
        If maximum < split.Panel1MinSize Then Return
        split.SplitterDistance = Math.Max(split.Panel1MinSize, Math.Min(distance, maximum))
    End Sub

    Private Function ToDevice(logical As Integer) As Integer
        Return SplitLayout.ToDevice(logical, DeviceDpi)
    End Function

    Private Function ToLogical(device As Integer) As Integer
        Return SplitLayout.ToLogical(device, DeviceDpi)
    End Function

    ' 利用者が分割の位置を変えたら、96 DPI での値として覚える（DPI が変わったときと、M2-51 で保存するときに使う）
    Private Sub MainSplit_SplitterMoved(sender As Object, e As SplitterEventArgs) Handles MainSplit.SplitterMoved
        If _applyingDpiLayout OrElse Not _layoutReady Then Return
        _logicalFilePanelWidth = ToLogical(MainSplit.SplitterDistance)
    End Sub

    Private Sub ContentSplit_SplitterMoved(sender As Object, e As SplitterEventArgs) Handles ContentSplit.SplitterMoved
        If _applyingDpiLayout OrElse Not _layoutReady Then Return
        _logicalTocWidth = ToLogical(ContentSplit.Panel2.Width)
    End Sub

End Class
