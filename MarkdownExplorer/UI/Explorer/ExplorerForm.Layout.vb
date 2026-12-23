Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウのレイアウト（03 §4。04 §1）: DPI が変わったときの列の幅・分割の位置の合わせ直し（M1-01b）、利用者が変えた列の幅・分割の位置を
' 96 DPI での値で覚える、プレビューの大きさ（右なら幅、下なら高さ。M4-81）、ウィンドウの状態の復元と保存（M1-25）。規則（分割の位置を収める・
' プレビューの大きさ・DPI の換算）は Core の SplitLayout。M4-207 で ExplorerForm.vb から移した。XML コメントは ExplorerForm.vb の側にだけ書く
' （部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ' DPI に合わせる配置（M1-01b）。WinForms（.NET Framework 4.8）は分割の位置を DPI に合わせて広げないので、96 DPI での値（デザイナの値と、利用者が
    ' 変えた後の値）を持っておき、起動時と DPI が変わったときに合わせ直す（一覧の列の幅は、ペインが持つ）
    Private _logicalSidebarWidth As Integer
    Private _logicalPreviewWidth As Integer
    ' プレビューを下に出したときの高さ（M4-81。0 なら、まだ決めていない〔利用者が分割を動かすまで、領域の半分で出す〕）
    Private _logicalPreviewHeight As Integer
    Private _applyingDpiLayout As Boolean

    ''' <summary>
    ''' 列の幅と分割の位置を 96 DPI での値として覚え終えた（Load の途中で立てる）。それまでは、InitializeComponent の中や Load の前に起きる、
    ''' 分割・列の幅・DPI のイベントを無視する（タブとアクティブなペインもまだないことがある）。
    ''' </summary>
    Private _layoutReady As Boolean

    ''' <summary>
    ''' DPI が変わった（拡大率の違うモニターへ移った）。フォームの拡大は WinForms が行うので、その後で列の幅と分割の位置を合わせる。
    ''' このイベントは WinForms が拡大する前に来るので、拡大の途中の幅を利用者の変更として覚えないように、合わせ終わるまで止める。
    ''' </summary>
    Private Sub ExplorerForm_DpiChanged(sender As Object, e As DpiChangedEventArgs) Handles MyBase.DpiChanged
        If Not _layoutReady Then Return
        _applyingDpiLayout = True
        BeginInvoke(New MethodInvoker(AddressOf ApplyDpiLayout))
    End Sub

    ''' <summary>列の幅と分割の位置を、今の DPI に合わせる。</summary>
    Private Sub ApplyDpiLayout()
        _applyingDpiLayout = True
        Try
            ' 一覧に出している列の幅（列は表示によって足し外しするので、デザイナの並びでの位置で引く。ペインごと。M4-171）
            For Each pane As ExplorerPane In _panes
                For Each column As ColumnHeader In pane.List.Columns
                    Dim slot As Integer = Array.IndexOf(pane.DesignerColumns, column)
                    If slot >= 0 AndAlso slot < pane.LogicalColumnWidths.Length Then column.Width = ToDevice(pane.LogicalColumnWidths(slot))
                Next
            Next
            ' 隠しているサイドバー（M4-88）は、出すときに合わせる
            If SidebarVisible Then SetSplitterDistance(MainSplit, ToDevice(_logicalSidebarWidth))
            SetPreviewSize()
            ' サイドバーの字下げ（TreeView.Indent も WinForms が DPI に合わせない。M4-08）
            SidebarTree.Indent = LogicalToDeviceUnits(SidebarIndent)
            ' サイドバーのアイコンの大きさ（イメージリストも WinForms は DPI に合わせない。M4-370）
            FitSidebarImageSize()
            ' 行の間（M4-34。文字の高さが変わっていれば測り直す）
            TreeViewStyle.SetRowSpacing(SidebarTree, LogicalToDeviceUnits(RowSpacing))
            For Each pane As ExplorerPane In _panes
                pane.ApplyRowSpacing(LogicalToDeviceUnits(RowSpacing))
            Next
        Finally
            _applyingDpiLayout = False
        End Try
    End Sub

    ''' <summary>分割の位置を、両側の最小の大きさに収めて設定する（収まらないほど狭ければ変えない）。</summary>
    Private Shared Sub SetSplitterDistance(split As SplitContainer, distance As Integer)
        Dim clamped As Integer = SplitLayout.ClampDistance(distance, SplitLength(split), split.SplitterWidth, split.Panel1MinSize, split.Panel2MinSize)
        If clamped >= 0 Then split.SplitterDistance = clamped
    End Sub

    ''' <summary>分割する向きの長さ（左右に分けるなら幅、上下に分けるなら高さ）。</summary>
    Private Shared Function SplitLength(split As SplitContainer) As Integer
        Return If(split.Orientation = Orientation.Vertical, split.Width, split.Height)
    End Function

    ''' <summary>
    ''' プレビューの大きさを、今の位置で覚えている値（右なら幅、下なら高さ。96 DPI での値）に戻す（M4-81）。下の高さが決まっていない間は、一覧とプレビューの
    ''' 領域の半分にする（利用者が分割を動かすまで覚えない。02 §6.1）。呼ぶ側が _applyingDpiLayout を立てる（利用者が変えた大きさとして覚え直さない）。
    ''' </summary>
    Private Sub SetPreviewSize()
        Dim available As Integer = SplitLength(ContentSplit) - ContentSplit.SplitterWidth
        SetSplitterDistance(ContentSplit, available - SplitLayout.PreviewSize(available, PreviewAtBottom, _logicalPreviewWidth, _logicalPreviewHeight, DeviceDpi))
    End Sub

    ''' <summary>96 DPI での値を、今の DPI の画素にする。</summary>
    Private Function ToDevice(logical As Integer) As Integer
        Return SplitLayout.ToDevice(logical, DeviceDpi)
    End Function

    ''' <summary>今の DPI の画素を、96 DPI での値にする。</summary>
    Private Function ToLogical(device As Integer) As Integer
        Return SplitLayout.ToLogical(device, DeviceDpi)
    End Function

    ' 利用者が列の幅や分割の位置を変えたら、96 DPI での値として覚える（DPI が変わったときと、M1-25 で保存するときに使う）
    Private Sub ItemList_ColumnWidthChanged(sender As Object, e As ColumnWidthChangedEventArgs) Handles ItemList1.ColumnWidthChanged, ItemList2.ColumnWidthChanged, ItemList3.ColumnWidthChanged
        ' 列を入れ替えている間の通知は、利用者が変えた幅ではない（M4-275a）
        If _applyingDpiLayout OrElse _applyingListColumns OrElse Not _layoutReady Then Return
        ' 列の幅はペインごと（M4-171）
        Dim pane As ExplorerPane = PaneOf(sender)
        If e.ColumnIndex >= pane.List.Columns.Count Then Return
        ' 列は表示によって足し外しするので、デザイナの並びでの位置に覚える（M3-08）
        Dim slot As Integer = Array.IndexOf(pane.DesignerColumns, pane.List.Columns(e.ColumnIndex))
        If slot < 0 OrElse slot >= pane.LogicalColumnWidths.Length Then Return
        pane.LogicalColumnWidths(slot) = ToLogical(pane.List.Columns(e.ColumnIndex).Width)
    End Sub

    Private Sub MainSplit_SplitterMoved(sender As Object, e As SplitterEventArgs) Handles MainSplit.SplitterMoved
        If _applyingDpiLayout OrElse Not _layoutReady Then Return
        _logicalSidebarWidth = ToLogical(MainSplit.SplitterDistance)
    End Sub

    ''' <summary>利用者が一覧とプレビューの分割を動かしている（SplitterMoving はマウス・キーで動かしたときだけ起きる。M4-81）。</summary>
    Private _userMovingContentSplitter As Boolean

    Private Sub ContentSplit_SplitterMoving(sender As Object, e As SplitterCancelEventArgs) Handles ContentSplit.SplitterMoving
        _userMovingContentSplitter = True
    End Sub

    ''' <summary>
    ''' 分割の操作を終えた（ボタン・キーを離した）。取り消した（Esc）ときは SplitterMoved が起きないので、印を落とす。SplitterMoved はこの後で起きうるので、
    ''' 今のメッセージを処理し終えてから落とす（後の、ウィンドウの大きさの変化などで動いた位置を、利用者の操作として覚えないように）。
    ''' </summary>
    Private Sub ContentSplit_InputEnded(sender As Object, e As EventArgs) Handles ContentSplit.MouseUp, ContentSplit.KeyUp
        If Not _userMovingContentSplitter OrElse Not IsHandleCreated Then Return
        BeginInvoke(New MethodInvoker(Sub() _userMovingContentSplitter = False))
    End Sub

    Private Sub ContentSplit_SplitterMoved(sender As Object, e As SplitterEventArgs) Handles ContentSplit.SplitterMoved
        Dim byUser As Boolean = _userMovingContentSplitter
        _userMovingContentSplitter = False
        ' プレビューペインを隠している間（M2-29a）は、大きさを覚え直さない
        If _applyingDpiLayout OrElse _previewHidden OrElse Not _layoutReady Then Return
        ' 位置ごとに覚える（右なら幅、下なら高さ。M4-81）。下の高さは、利用者が分割を動かしたときだけ覚える（決まっていない間は領域の半分にし直すので、
        ' ウィンドウの大きさの変化などで動いた位置を覚えない。02 §6.1）
        If PreviewAtBottom Then
            If byUser Then _logicalPreviewHeight = ToLogical(ContentSplit.Panel2.Height)
        Else
            _logicalPreviewWidth = ToLogical(ContentSplit.Panel2.Width)
        End If
    End Sub

    ''' <summary>
    ''' 一覧とプレビューの領域の大きさが変わった（ウィンドウの大きさを変えた・最大化した・最小化から戻した）。プレビューの位置を替えられずに待っていれば替え、
    ''' 下の高さが決まっていない間は、領域の半分にし直す（02 §6.1。M4-81）。
    ''' </summary>
    Private Sub ContentSplit_SizeChanged(sender As Object, e As EventArgs) Handles ContentSplit.SizeChanged
        If _applyingDpiLayout OrElse Not _layoutReady Then Return
        If _previewPositionPending Then
            ApplyPreviewPosition()
        ElseIf PreviewAtBottom AndAlso _logicalPreviewHeight <= 0 AndAlso Not _previewHidden Then
            _applyingDpiLayout = True
            Try
                SetPreviewSize()
            Finally
                _applyingDpiLayout = False
            End Try
        End If
    End Sub

    ''' <summary>
    ''' ウィンドウの位置・大きさ、サイドバーとプレビューの幅（プレビューは下に出したときの高さも。M4-81）、列の幅を戻す（03 §4、M1-25）。幅は 96 DPI での値（M1-01b）。
    ''' 開いたウィンドウがあれば、その大きさと最大化を引き継いで少しずらす（M1-24 の新しいウィンドウ）。
    ''' 保存した位置が今の画面に見えない（モニターを外したなど）ときは、OS の既定の位置のままにする。
    ''' </summary>
    Private Function RestoreWindowState() As Boolean
        Dim settings As ExplorerSettings = AppServices.Settings.Explorer
        If settings.SidebarWidth > 0 Then _logicalSidebarWidth = settings.SidebarWidth
        If settings.PreviewWidth > 0 Then _logicalPreviewWidth = settings.PreviewWidth
        If settings.PreviewHeight > 0 Then _logicalPreviewHeight = settings.PreviewHeight
        ' プレビューペインを隠していた（M2-29a）
        If Not settings.ShowPreview Then SetPreviewHidden(True)
        ' サイドバーを隠していた（M4-88）
        If Not settings.ShowSidebar Then SetSidebarVisible(False)
        ' 列を足す前（M1-85 の場所の列より前）に保存した幅も、ある分だけ使う（足りない列はデザイナの幅のまま）
        ' （ペインはどれも同じ幅から始める。07 §1 の 424）
        For Each pane As ExplorerPane In _panes
            If settings.ColumnWidths.Count > 0 AndAlso settings.ColumnWidths.Count <= pane.LogicalColumnWidths.Length Then
                For index As Integer = 0 To settings.ColumnWidths.Count - 1
                    pane.LogicalColumnWidths(index) = settings.ColumnWidths(index)
                Next
            End If
        Next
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
        ' 開いたウィンドウは、この後は使わない（閉じた後まで参照を持ち続けない）
        PlacementSource = Nothing
        If placement Is Nothing OrElse Not placement.IsUsable(Screen.AllScreens.Select(Function(screen) screen.WorkingArea)) Then Return False
        ' 大きさを変えると分割の位置が動くが、まだ DPI に合わせる前なので、利用者が変えた幅として覚えない
        _applyingDpiLayout = True
        Try
            StartPosition = FormStartPosition.Manual
            Dim target As Rectangle = placement.ToRectangle()
            Dim dpiBefore As Integer = DeviceDpi
            Bounds = target
            ' 拡大率の違うモニターの位置なら、DPI の変化の知らせ（WM_DPICHANGED。この中で同期して届く）で WinForms が OS の勧める大きさへ縮めるので、
            ' 保存した大きさ（そのモニターでの画素）へ戻す（M4-369）。モニターの間を利用者が引きずって移したときは、勧められた大きさに従う
            If DeviceDpi <> dpiBefore Then Bounds = target
            If placement.Maximized Then WindowState = FormWindowState.Maximized
        Finally
            _applyingDpiLayout = False
        End Try
        Return True
    End Function

    ''' <summary>新しいウィンドウを、開いたウィンドウからずらす量（96 DPI での値）。</summary>
    Private Const NewWindowOffset As Integer = 30

    ''' <summary>OS のシャットダウンの前に、閉じずに状態を設定へ書く（HostForm が保存の前に呼ぶ。確かめは出さない。何度呼んでもよい。M4-327）。</summary>
    Friend Sub SaveStateForShutdown()
        If IsDisposed OrElse Not _layoutReady Then Return
        SaveWindowState()
    End Sub

    ''' <summary>閉じるときに、ウィンドウの状態を設定に覚える（最後に閉じたウィンドウのものが残る。保存はホストが終了時に行う）。</summary>
    Private Sub SaveWindowState()
        Dim settings As ExplorerSettings = AppServices.Settings.Explorer
        Dim normalBounds As Rectangle = If(WindowState = FormWindowState.Normal, Bounds, RestoreBounds)
        settings.Window = WindowPlacement.FromRectangle(normalBounds, WindowState = FormWindowState.Maximized)
        settings.SidebarWidth = _logicalSidebarWidth
        settings.PreviewWidth = _logicalPreviewWidth
        settings.PreviewHeight = _logicalPreviewHeight
        settings.ShowPreview = Not _previewHidden
        settings.ShowSidebar = SidebarVisible
        ' 列の幅は、アクティブなペインのもの（07 §1 の 424）
        settings.ColumnWidths = If(ActivePane.LogicalColumnWidths Is Nothing, New List(Of Integer)(), ActivePane.LogicalColumnWidths.ToList())
        ' 前回のフォルダはペイン 1 のもの、ペイン 2・3 のフォルダは今のタブにある分だけ覚える（zip の中なら、zip のあるフォルダ。02 §5.1・§5.6。
        ' 07 §1 の 428。M4-106・M4-174）
        Dim first As String = RestorableFolderAt(0)
        If Not String.IsNullOrEmpty(first) Then settings.LastFolder = first
        settings.PaneFolders = RestorablePaneFolders(settings.PaneFolders)
    End Sub

End Class
