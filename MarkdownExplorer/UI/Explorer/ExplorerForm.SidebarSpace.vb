Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウのサイドバーのドライブ・共有の空き（02 §4.1、03 §4。M4-260・M4-261）: ドライブ／ネットワークの節のドライブ・共有の項目
' （デスクトップ・ダウンロードは除く）の空きを、アプリで 1 つの問い合わせ役（AppServices.DriveSpaces。場所ごとに 1 本まで・専用のスレッド）に頼み、
' 届いたら、項目を 2 段の高さにして 2 段目に使用量の棒と空きを描き（Platform の TreeSecondRow）、ヒントにも出す。問い合わせ直すのは、ドライブの
' 並べ直し・F5・ウィンドウがアクティブになったとき（1 分より古ければ）・アプリの中のファイル操作の後（操作したフォルダのドライブ・共有だけ）。
' XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>ドライブ・共有の項目の 2 段目を描き足す差し込み（M4-261）。</summary>
    Private _driveRows As TreeSecondRow

    ''' <summary>2 段目を描けなかったことを記録したか（描くたびに起きうるので、ウィンドウごとに 1 回だけ記録する）。</summary>
    Private _driveRowFailureLogged As Boolean

    ' 2 段目の見た目（96 DPI での px と色。標準エクスプローラの「PC」のドライブと同じ。03 §4）
    Private Const DriveBarHeight As Integer = 6
    Private Const DriveRowGap As Integer = 6
    Private Const DriveRowIndent As Integer = 2
    Private Shared ReadOnly DriveBarUsed As Color = Color.FromArgb(38, 160, 218)
    Private Shared ReadOnly DriveBarLow As Color = Color.FromArgb(218, 38, 38)
    Private Shared ReadOnly DriveBarBack As Color = Color.FromArgb(230, 230, 230)
    Private Shared ReadOnly DriveBarBorder As Color = Color.FromArgb(188, 188, 188)

    ''' <summary>このウィンドウのドライブ・共有の項目に出している空き（項目のパス → 空き。取れていない項目は入れない。M4-260）。</summary>
    Private ReadOnly _driveSpaces As New Dictionary(Of String, DriveSpace)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>ウィンドウがアクティブになったときに問い合わせ直す、前の問い合わせからの古さ（02 §4.1）。</summary>
    Private Shared ReadOnly DriveSpaceRefreshAge As TimeSpan = TimeSpan.FromMinutes(1)

    ''' <summary>空きを出すドライブ・共有の項目（ドライブ／ネットワークの節の直下で、デスクトップ・ダウンロードでないもの）のパス。</summary>
    Private Function DriveSpaceRoots() As List(Of String)
        If _drivesNode Is Nothing Then Return New List(Of String)()
        Return _drivesNode.Nodes.Cast(Of TreeNode)().Select(Function(node) TryCast(node.Tag, String)).
            Where(Function(path) path IsNot Nothing AndAlso Not _knownFolderPaths.Contains(path)).ToList()
    End Function

    ''' <summary>パスが root のドライブ・共有の項目（なければ Nothing）。</summary>
    Private Function DriveSpaceNode(root As String) As TreeNode
        If _drivesNode Is Nothing OrElse _knownFolderPaths.Contains(root) Then Return Nothing
        For Each node As TreeNode In _drivesNode.Nodes
            If String.Equals(TryCast(node.Tag, String), root, StringComparison.OrdinalIgnoreCase) Then Return node
        Next
        Return Nothing
    End Function

    ''' <summary>
    ''' ドライブ・共有の空きを問い合わせ直し、届いたら項目に映す（02 §4.1。M4-260）。maxAge より新しい結果があれば（ほかのウィンドウの問い合わせも）、
    ''' 問い合わせずにそれを使う。問い合わせている途中の場所は重ねない。並べ直しで外れた項目の空きは忘れる。
    ''' </summary>
    Private Sub RefreshDriveSpaces(maxAge As TimeSpan)
        If IsDisposed OrElse _drivesNode Is Nothing Then Return
        Dim roots As List(Of String) = DriveSpaceRoots()
        For Each gone As String In _driveSpaces.Keys.Where(Function(key) Not roots.Contains(key, StringComparer.OrdinalIgnoreCase)).ToList()
            ForgetDriveSpace(gone)
        Next
        For Each root As String In roots
            QueryDriveSpace(root, maxAge)
        Next
    End Sub

    ''' <summary>
    ''' 外れた・空きを出さなくなった（デスクトップ・ダウンロードへ役割が替わった）項目 root の空きを忘れ、まだ並んでいれば、ヒントをパスだけに戻す。
    ''' </summary>
    Private Sub ForgetDriveSpace(root As String)
        _driveSpaces.Remove(root)
        If _drivesNode Is Nothing Then Return
        For Each node As TreeNode In _drivesNode.Nodes
            If String.Equals(TryCast(node.Tag, String), root, StringComparison.OrdinalIgnoreCase) Then
                node.ToolTipText = root
                TreeSecondRow.SetRows(SidebarTree, node, 1)
            End If
        Next
    End Sub

    ''' <summary>
    ''' ドライブ／ネットワークの節の項目の高さを、空きを取れている項目は 2 段・ほかは 1 段にそろえる（M4-261）。項目を作り直すと（並べ直しで動かした・ハンドルを
    ''' 作り直した）高さが 1 段に戻るので、ドライブを並べ直した後とハンドルを作った後に呼ぶ。
    ''' </summary>
    Private Sub ApplyDriveRows()
        If IsDisposed OrElse _drivesNode Is Nothing OrElse Not SidebarTree.IsHandleCreated Then Return
        For Each node As TreeNode In _drivesNode.Nodes
            Dim root As String = TryCast(node.Tag, String)
            Dim twoRows As Boolean = root IsNot Nothing AndAlso Not _knownFolderPaths.Contains(root) AndAlso _driveSpaces.ContainsKey(root)
            TreeSecondRow.SetRows(SidebarTree, node, If(twoRows, 2, 1))
        Next
    End Sub

    ''' <summary>
    ''' ドライブ・共有の項目 node の 2 段目（row。ツリーの座標で行の幅いっぱい）に、名前の左端から使用量の棒と空きを描く（03 §4。M4-261）。棒は灰色の枠と地に、
    ''' 使っている割合を青で塗る（空きが 1 割を切ったら赤）。棒の幅は、空きの数が入るように 96 DPI で 40〜140px に縮める（狭ければ数の右が切れる）。
    ''' </summary>
    Private Sub PaintDriveSpaceRow(node As TreeNode, g As Graphics, row As Rectangle)
        Dim root As String = TryCast(node.Tag, String)
        Dim space As DriveSpace = Nothing
        If root Is Nothing OrElse node.Parent IsNot _drivesNode OrElse _knownFolderPaths.Contains(root) OrElse Not _driveSpaces.TryGetValue(root, space) Then Return
        Dim scale As Double = SidebarTree.DeviceDpi / 96.0
        Const flags As TextFormatFlags = TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix
        Dim textWidth As Integer = TextRenderer.MeasureText(g, space.Text, SidebarTree.Font, Size.Empty, flags).Width
        Dim gap As Integer = CInt(Math.Round(DriveRowGap * scale))
        Dim left As Integer = node.Bounds.Left + CInt(Math.Round(DriveRowIndent * scale))
        Dim barWidth As Integer = DriveSpace.BarWidth(row.Right - left - gap - textWidth - gap, scale)
        Dim barHeight As Integer = Math.Max(3, CInt(Math.Round(DriveBarHeight * scale)))
        Dim bar As New Rectangle(left, row.Top + (row.Height - barHeight) \ 2, barWidth, barHeight)
        Using back As New SolidBrush(DriveBarBack), used As New SolidBrush(If(space.IsLow, DriveBarLow, DriveBarUsed)), border As New Pen(DriveBarBorder)
            g.FillRectangle(back, bar)
            Dim filled As Integer = space.FilledWidth(bar.Width - 2)
            If filled > 0 Then g.FillRectangle(used, bar.X + 1, bar.Y + 1, filled, bar.Height - 2)
            g.DrawRectangle(border, bar.X, bar.Y, bar.Width - 1, bar.Height - 1)
        End Using
        Dim textBounds As Rectangle = Rectangle.FromLTRB(bar.Right + gap, row.Top, row.Right, row.Bottom)
        If textBounds.Width > 0 Then TextRenderer.DrawText(g, space.Text, SidebarTree.Font, textBounds, SystemColors.GrayText, flags)
    End Sub

    ''' <summary>
    ''' 2 段目を描く途中の例外（<see cref="TreeSecondRow"/> が受けて渡す）。想定外。空きは飾りなので、描かずに続け、ウィンドウごとに最初の 1 回だけ記録する
    ''' （描くたびに起きうるので、ログをあふれさせない）。
    ''' </summary>
    Private Sub DriveSpaceRowFailed(ex As Exception)
        If _driveRowFailureLogged Then Return
        _driveRowFailureLogged = True
        AppServices.Log.Write(LogLevel.Error, "ドライブの空きを描けなかった（このウィンドウでは、続けて起きても記録しない）", ex)
    End Sub

    ''' <summary>アプリの中のファイル操作で変えたフォルダ folders のある、ドライブ・共有の空きだけを問い合わせ直す（02 §4.1）。</summary>
    Private Sub RefreshDriveSpacesFor(folders As IEnumerable(Of String))
        If IsDisposed OrElse _drivesNode Is Nothing Then Return
        Dim changed As List(Of String) = folders.Where(Function(folder) folder IsNot Nothing).ToList()
        For Each root As String In DriveSpaceRoots()
            If changed.Any(Function(folder) FolderPath.IsSameOrUnder(folder, root)) Then QueryDriveSpace(root, TimeSpan.Zero)
        Next
    End Sub

    ''' <summary>ドライブ・共有 root の空きを問い合わせ（UI スレッドの外で）、届いたら、その時点で並んでいる同じ項目に映す。</summary>
    Private Async Sub QueryDriveSpace(root As String, maxAge As TimeSpan)
        Dim space As DriveSpace
        Try
            space = Await AppServices.DriveSpaces.GetAsync(root, maxAge)
        Catch ex As Exception
            ' 想定外（取れないときは Nothing が返る）。空きは飾りなので、記録して 1 段にする（Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ドライブの空きを問い合わせる途中で想定外のエラー: " & root, ex)
            space = Nothing
        End Try
        If IsDisposed Then Return
        ApplyDriveSpace(root, space)
    End Sub

    ''' <summary>
    ''' ドライブ・共有 root の項目に、空き space を映す（取れなければ Nothing。1 段に戻す）。項目がもうなければ忘れるだけ。変わらなければ何もしない。
    ''' ヒントは、パスに続けて空き（2 段目が切れたときのため）。
    ''' </summary>
    Private Sub ApplyDriveSpace(root As String, space As DriveSpace)
        Dim node As TreeNode = DriveSpaceNode(root)
        If node Is Nothing Then
            _driveSpaces.Remove(root)
            Return
        End If
        Dim shown As DriveSpace = Nothing
        _driveSpaces.TryGetValue(root, shown)
        If Object.Equals(shown, space) Then Return
        If space Is Nothing Then
            _driveSpaces.Remove(root)
        Else
            _driveSpaces(root) = space
        End If
        node.ToolTipText = If(space Is Nothing, root, root & vbCrLf & space.Text)
        ' 2 段にする・1 段に戻す（M4-261）。段の数が変わらなくても、数が変わったので描き直す
        TreeSecondRow.SetRows(SidebarTree, node, If(space Is Nothing, 1, 2))
        SidebarTree.Invalidate()
    End Sub

End Class
