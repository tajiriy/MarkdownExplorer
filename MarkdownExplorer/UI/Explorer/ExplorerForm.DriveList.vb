Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウのドライブ／ネットワークの一覧（02 §5.7。42 回目の要望。M4-270〜M4-274）: サイドバーのドライブ／ネットワークの節のドライブ・共有
' （デスクトップ・ダウンロードは除く）を、メインペインに名前・種類・合計サイズ・空き領域の行で出す。場所は印のパス（DriveListLocation）で、読み込み・履歴・
' タブはフォルダと同じ流れに乗せ、行はペインの DriveRows に持つ（フォルダの中身には入れない）。行は、フォームが覚えたドライブの並び（サイドバーの項目）・
' 表示名・種類（_driveKinds）・空き（_driveSpaces）から作るだけで、場所には触れない（どれも UI スレッドの外で取ったもの。04 §14）。
' XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ' 空き領域の列の使用量の棒（96 DPI での値。標準エクスプローラの「PC」のドライブの棒と同じ色。03 §4）
    ''' <summary>棒の高さ。</summary>
    Private Const DriveBarHeight As Integer = 6
    ''' <summary>棒と空きの数の間。</summary>
    Private Const DriveBarGap As Integer = 6
    ''' <summary>使っている分の色（空きが 1 割を切ったら赤）。</summary>
    Private Shared ReadOnly DriveBarUsed As Color = Color.FromArgb(38, 160, 218)
    Private Shared ReadOnly DriveBarLow As Color = Color.FromArgb(218, 38, 38)
    ''' <summary>棒の地と枠の色。</summary>
    Private Shared ReadOnly DriveBarBack As Color = Color.FromArgb(230, 230, 230)
    Private Shared ReadOnly DriveBarBorder As Color = Color.FromArgb(188, 188, 188)

    ' ドライブの一覧で効かない操作の知らせ（02 §5.7。M4-273）
    ''' <summary>ファイル操作のキー（ドライブそのものを変えない）。</summary>
    Private Const DriveListOperationNotice As String = "ドライブ／ネットワークの一覧では、この操作はできません"
    ''' <summary>Ctrl+V（貼り付ける先のフォルダがない）。</summary>
    Private Const DriveListPasteNotice As String = "ドライブを開いてから貼り付けてください"
    ''' <summary>行に効くキーで、行を選んでいない（表示中の場所には効かせない）。</summary>
    Private Const DriveListSelectNotice As String = "ドライブを選んでください"

    ''' <summary>
    ''' ドライブの一覧の行を作る（サイドバーの順。並べ方〔pane の <see cref="ExplorerPane.DriveSortBy"/>〕で並べる）。名前はサイドバーの項目の文字（表示名。
    ''' 共有はパス。取れるまでは仮の名前）、種類とアイコンは <see cref="_driveKinds"/>、空きは <see cref="_driveSpaces"/> から。場所には触れない。
    ''' </summary>
    Private Function BuildDriveRows(pane As ExplorerPane) As List(Of DriveListRow)
        Dim rows As New List(Of DriveListRow)()
        If _drivesNode IsNot Nothing Then
            For Each node As TreeNode In _drivesNode.Nodes
                Dim root As String = TryCast(node.Tag, String)
                If root Is Nothing OrElse _knownFolderPaths.Contains(root) Then Continue For
                Dim kind As DriveKind = Nothing
                _driveKinds.TryGetValue(root, kind)
                Dim space As DriveSpace = Nothing
                _driveSpaces.TryGetValue(root, space)
                Dim state As DriveSpaceState = DriveListRow.StateOf(space, _driveSpaceAnswered.Contains(root), kind IsNot Nothing, kind IsNot Nothing AndAlso kind.IsOptical)
                ' 空きは、取れた行だけが持つ（行が状態で決める。CD・DVD の行には、前に取った値があっても出さない）
                rows.Add(New DriveListRow(root, node.Text, If(kind Is Nothing, Nothing, kind.TypeName), If(kind Is Nothing, -1, kind.IconIndex),
                                          space, state, rows.Count))
            Next
        End If
        Return DriveListSort.Sort(rows, pane.DriveSortBy, pane.DriveSortDescending)
    End Function

    ''' <summary>出しているドライブの一覧を作り直すのを、予約しているか（<see cref="RefreshDriveListViews"/>）。</summary>
    Private _driveListRefreshPending As Boolean

    ''' <summary>
    ''' 出しているドライブの一覧（見えているペインのうち、ドライブの一覧を出しているもの）の行を作り直す（空き・表示名・種類が届いた、ドライブを並べ直した。
    ''' 02 §5.7。M4-271）。ドライブを並べ直すと、ドライブの数だけ表示名と空きが続けて届くので、作り直しは予約して 1 回にまとめる。検索結果・候補を出している
    ''' ペインは、検索結果をやめたときに作り直すので飛ばす。
    ''' </summary>
    Private Sub RefreshDriveListViews()
        If _driveListRefreshPending OrElse IsDisposed OrElse Not IsHandleCreated Then Return
        _driveListRefreshPending = True
        Try
            BeginInvoke(New MethodInvoker(AddressOf RefreshDriveListViewsNow))
        Catch ex As InvalidOperationException
            ' 閉じる途中でハンドルがなくなった
            _driveListRefreshPending = False
        End Try
    End Sub

    Private Sub RefreshDriveListViewsNow()
        _driveListRefreshPending = False
        If IsDisposed Then Return
        For Each pane As ExplorerPane In VisiblePanes
            If pane.IsShowingDrives Then RefreshDriveList(pane)
        Next
    End Sub

    ''' <summary>
    ''' pane のドライブの一覧の行を作り直して並べ直す（並べ方を替えた・行の中身が替わった）。選んでいた行・フォーカス・一番上に見えていた行は、ドライブ・共有の
    ''' 場所で保つ（外れた行は飛ばす）。件数も数え直す（02 §5.7。M4-271）。
    ''' </summary>
    Private Sub RefreshDriveList(pane As ExplorerPane)
        Dim state As ListViewState = pane.CaptureListViewState()
        pane.DriveRows = BuildDriveRows(pane)
        ' 仮想リストは、行の数が変わっても選択の番号を残すので、消してから場所で選び直す
        pane.List.SelectedIndices.Clear()
        pane.List.VirtualListSize = pane.RowCount
        pane.RestoreListViewState(state)
        ' 右クリックメニューを出している行は、並びが替わっても強調し続ける
        If pane.DriveMenuRoot IsNot Nothing Then SetListDropHighlight(pane, pane.IndexOfRowKey(pane.DriveMenuRoot))
        pane.List.Invalidate()
        ShowCount(pane, String.Format("{0:N0} 個の項目", pane.RowCount))
        If pane Is ActivePane Then ScheduleSelectionUpdate()
    End Sub

    ''' <summary>ドライブの一覧の行 row の仮想リストの項目（名前・種類・合計サイズ・空き領域の数。アイコンの番号は Tag に持つ。空き領域の列の棒は描くときに描く）。</summary>
    Private Shared Function DriveListItem(row As DriveListRow) As ListViewItem
        Dim item As New ListViewItem(row.Name) With {.ImageIndex = 0, .Tag = row.IconIndex}
        item.SubItems.Add(row.TypeText)
        item.SubItems.Add(row.TotalText)
        item.SubItems.Add(row.FreeText)
        Return item
    End Function

    ''' <summary>
    ''' ドライブの一覧の列を描く（名前はフォルダの一覧と同じ、種類・合計サイズは文字だけ、空き領域は棒と数。03 §4）。
    ''' </summary>
    Private Sub DrawDriveSubItem(pane As ExplorerPane, e As DrawListViewSubItemEventArgs)
        If e.ColumnIndex = 0 Then
            DrawEntryName(pane, e)
        ElseIf e.Header Is pane.FreeColumn Then
            DrawDriveSpaceCell(pane, e)
        Else
            DrawPlainSubItem(pane, e)
        End If
    End Sub

    ''' <summary>
    ''' 空き領域の列を描く: 列の左から使用量の棒（灰色の枠と地に、使っている割合を塗る。空きが 1 割を切ったら赤）と空きの数。列が狭ければ棒を縮め
    ''' （<see cref="DriveSpace.BarWidth"/> の最小まで）、それでも入らなければ数を切る。空きを取れていない行は背景だけ（02 §5.7・03 §4）。
    ''' </summary>
    Private Sub DrawDriveSpaceCell(pane As ExplorerPane, e As DrawListViewSubItemEventArgs)
        Dim active As Boolean = FillCellBackground(pane, e)
        Dim row As DriveListRow = If(e.ItemIndex >= 0 AndAlso e.ItemIndex < pane.DriveRows.Count, pane.DriveRows(e.ItemIndex), Nothing)
        If row IsNot Nothing AndAlso row.Space IsNot Nothing Then
            Dim space As DriveSpace = row.Space
            Dim graphics As Graphics = e.Graphics
            Dim bounds As Rectangle = e.Bounds
            Dim scale As Double = DeviceDpi / 96.0
            Dim margin As Integer = LogicalToDeviceUnits(4)
            Dim gap As Integer = LogicalToDeviceUnits(DriveBarGap)
            Const flags As TextFormatFlags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPrefix Or
                                             TextFormatFlags.EndEllipsis
            Dim text As String = row.FreeText
            Dim textWidth As Integer = TextRenderer.MeasureText(graphics, text, pane.List.Font, Size.Empty, flags).Width
            Dim left As Integer = bounds.X + margin
            Dim barWidth As Integer = DriveSpace.BarWidth(bounds.Right - margin - left - gap - textWidth, scale)
            Dim barHeight As Integer = Math.Max(3, LogicalToDeviceUnits(DriveBarHeight))
            Dim bar As New Rectangle(left, bounds.Y + (bounds.Height - barHeight) \ 2, barWidth, barHeight)
            Dim state As Drawing2D.GraphicsState = graphics.Save()
            Try
                graphics.SetClip(bounds)
                Using back As New SolidBrush(DriveBarBack), used As New SolidBrush(If(space.IsLow, DriveBarLow, DriveBarUsed)), border As New Pen(DriveBarBorder)
                    graphics.FillRectangle(back, bar)
                    Dim filled As Integer = space.FilledWidth(bar.Width - 2)
                    If filled > 0 Then graphics.FillRectangle(used, bar.X + 1, bar.Y + 1, filled, bar.Height - 2)
                    graphics.DrawRectangle(border, bar.X, bar.Y, bar.Width - 1, bar.Height - 1)
                End Using
            Finally
                graphics.Restore(state)
            End Try
            Dim area As Rectangle = Rectangle.FromLTRB(bar.Right + gap, bounds.Y, bounds.Right - margin, bounds.Bottom)
            If area.Width > 0 Then TextRenderer.DrawText(graphics, text, pane.List.Font, area, If(active, SystemColors.HighlightText, e.Item.ForeColor), flags)
        End If
        DrawRowFocus(pane, e)
    End Sub

    ''' <summary>ドライブの一覧で選んでいる行のドライブ・共有の場所（一覧の並び。選んでいなければ空）。</summary>
    Private Shared Function SelectedDriveRoots(pane As ExplorerPane) As List(Of String)
        Dim roots As New List(Of String)()
        If Not pane.IsShowingDrives Then Return roots
        For Each index As Integer In pane.List.SelectedIndices
            If index < pane.DriveRows.Count Then roots.Add(pane.DriveRows(index).Root)
        Next
        Return roots
    End Function

    ''' <summary>ドライブの一覧の、選んでいる行のうちフォーカスのある行（<see cref="ExplorerPane.FocusedSelectedIndex"/>）のドライブ・共有の場所（なければ Nothing）。</summary>
    Private Shared Function FocusedDriveRoot(pane As ExplorerPane) As String
        If Not pane.IsShowingDrives Then Return Nothing
        Dim index As Integer = pane.FocusedSelectedIndex()
        Return If(index >= 0 AndAlso index < pane.DriveRows.Count, pane.DriveRows(index).Root, Nothing)
    End Function

    ''' <summary>
    ''' pane にドライブの一覧を出す（サイドバーの節の見出し「ドライブ／ネットワーク」のクリック・Enter。02 §4.1・§5.7。M4-272）。出しているときは出し直す
    ''' （同じフォルダを開き直したときと同じく、履歴は足さない）。
    ''' </summary>
    Private Sub ShowDriveList(pane As ExplorerPane)
        LoadFolder(pane, New FolderLoad(DriveListLocation.Path))
    End Sub

    ''' <summary>ドライブの一覧の行 index のドライブ・共有へ移る（Enter・ダブルクリック。利用は、サイドバーのドライブの項目と同じく数える。02 §5.7）。</summary>
    Private Sub OpenDriveRow(pane As ExplorerPane, index As Integer)
        If index < 0 OrElse index >= pane.DriveRows.Count Then Return
        NavigateTo(pane, pane.DriveRows(index).Root, NavigationSource.Drive)
    End Sub

    ''' <summary>
    ''' ドライブの一覧の行 index の右クリックメニュー（サイドバーのドライブ・共有の項目と同じメニュー。shellMenu なら OS 標準のメニュー。02 §5.5・§5.7。M4-273）。
    ''' 右クリックした 1 行に効くので、ほかの行も選んでいたら、その行だけを選び直す。行のドライブ・共有がサイドバーから外れていれば（抜いた）、出さずに知らせる。
    ''' position はスクリーン座標。
    ''' </summary>
    Private Sub ShowDriveRowMenu(pane As ExplorerPane, index As Integer, position As Point, shellMenu As Boolean)
        If index < 0 OrElse index >= pane.DriveRows.Count Then Return
        Dim root As String = pane.DriveRows(index).Root
        Dim node As TreeNode = DriveSpaceNode(root)
        If node Is Nothing Then
            MessageLabel.PlainText = "右クリックした項目がなくなったので、メニューを出しませんでした"
            Return
        End If
        If pane.List.SelectedIndices.Count <> 1 OrElse Not pane.List.SelectedIndices.Contains(index) Then
            pane.List.SelectedIndices.Clear()
            pane.List.SelectedIndices.Add(index)
        End If
        pane.List.Items(index).Focused = True
        ShowTreeContextMenu(node, root, position, shellMenu, fromDriveList:=pane)
    End Sub

    ''' <summary>
    ''' ドライブの一覧の、右クリックメニューを出している行を root にする（ドロップ先と同じく強調する。Nothing で外す。02 §5.7。M4-273）。
    ''' </summary>
    Private Sub SetDriveMenuHighlight(pane As ExplorerPane, root As String)
        pane.DriveMenuRoot = root
        SetListDropHighlight(pane, If(root Is Nothing OrElse Not pane.IsShowingDrives, -1, pane.IndexOfRowKey(root)))
    End Sub

    ''' <summary>場所 path のヒント（パス。ドライブの一覧なら「ドライブ／ネットワーク」）。</summary>
    Private Shared Function LocationTip(path As String) As String
        Return If(DriveListLocation.IsPath(path), DriveListLocation.DisplayName, path)
    End Function

End Class
