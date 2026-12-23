Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウの一覧の行の描画（03 §1.2・§4。M4-34a）: 列見出しは OS に任せ、行は列ごとに自分で描く（行の間を空けたので、名前の列の
' アイコンを縦の中央に描く）。フォルダの一覧の名前とほかの列、検索結果の名前（一致箇所の強調・ピンの別名）、候補・結果の欄の見出し（あいまい一致の
' 区切り線）、本文検索の抜粋（まだなければ作るのを頼む。作る処理は ExplorerForm.FullTextSearch.vb）、フォーカスのある行の枠。M4-213 で
' ExplorerForm.Search.vb・ExplorerForm.FullTextSearch.vb から移した。XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>一致箇所を強調する太字（一覧のフォントから作る。DPI が変わってフォントが替わったら作り直す）。</summary>
    Private _boldListFont As Font
    Private _boldListFontBase As Font

    ''' <summary>一覧の行を描く（列見出しは OS に任せ、行は列ごとに自分で描く。M4-34a）。</summary>
    Private Sub ItemList_DrawColumnHeader(sender As Object, e As DrawListViewColumnHeaderEventArgs) Handles ItemList1.DrawColumnHeader, ItemList2.DrawColumnHeader, ItemList3.DrawColumnHeader
        e.DrawDefault = True
    End Sub

    Private Sub ItemList_DrawItem(sender As Object, e As DrawListViewItemEventArgs) Handles ItemList1.DrawItem, ItemList2.DrawItem, ItemList3.DrawItem
        ' 列ごとに描く（行の間を空けたので、名前の列のアイコンを縦の中央に描く。ほかの列も自分で描く: OS に描かせると、OS がフォーカスの枠を
        ' OS が描いた列だけに描き、行全体の枠にならないため。M4-34a）
        e.DrawDefault = False
    End Sub

    Private Sub ItemList_DrawSubItem(sender As Object, e As DrawListViewSubItemEventArgs) Handles ItemList1.DrawSubItem, ItemList2.DrawSubItem, ItemList3.DrawSubItem
        ' その一覧のペインの行（04 §3。M4-171）
        Dim pane As ExplorerPane = PaneOf(sender)
        DrawListSubItem(pane, e)
    End Sub

    Private Sub DrawListSubItem(pane As ExplorerPane, e As DrawListViewSubItemEventArgs)
        If pane.IsShowingDrives Then
            ' ドライブの一覧（空き領域の列は棒と数。02 §5.7。M4-270）
            DrawDriveSubItem(pane, e)
            Return
        End If
        If Not pane.IsShowingResults Then
            If e.ColumnIndex = 0 Then DrawEntryName(pane, e) Else DrawPlainSubItem(pane, e)
            Return
        End If
        If e.ItemIndex >= pane.ResultRows.Count Then
            e.DrawDefault = True
            Return
        End If
        Dim row As SearchResultRow = pane.ResultRows(e.ItemIndex)
        If row.Kind = SearchRowKind.Header Then
            DrawHeaderRow(pane, e, row)
            Return
        End If
        If e.Header Is pane.SnippetColumn Then
            ' 本文検索の抜粋（語を強調する。まだなければ作るのを頼む。M3-08）
            DrawSnippet(pane, e, row)
            Return
        End If
        If e.ColumnIndex <> 0 Then
            DrawPlainSubItem(pane, e)
            Return
        End If
        DrawResultName(pane, e, row)
    End Sub

    ''' <summary>
    ''' フォルダ表示の名前の列を描く: アイコン（行の縦の中央）と名前（入りきらなければ … で切る。隠し・システムの項目は薄く）。選んだ行は、
    ''' ほかの列と同じ色にする（M4-34a）。
    ''' </summary>
    Private Sub DrawEntryName(pane As ExplorerPane, e As DrawListViewSubItemEventArgs)
        Dim graphics As Graphics = e.Graphics
        Dim bounds As Rectangle = e.Bounds
        Dim active As Boolean = FillCellBackground(pane, e)
        Dim x As Integer = DrawNameIcon(e, active)
        Dim area As New Rectangle(x, bounds.Y, Math.Max(0, bounds.Right - x - LogicalToDeviceUnits(2)), bounds.Height)
        Const flags As TextFormatFlags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPrefix Or
                                         TextFormatFlags.EndEllipsis
        TextRenderer.DrawText(graphics, e.Item.Text, pane.List.Font, area, If(active, SystemColors.HighlightText, e.Item.ForeColor), flags)
        DrawRowFocus(pane, e)
    End Sub

    ''' <summary>
    ''' 検索結果の名前の列を描く: アイコン、名前（一致箇所を太字・強調の色に。02 §3.8、03 §1.2）、ピンの別名に一致した語があれば別名を添える
    ''' （「名前 — 別名」。別名の中の一致箇所も強調する）。選んだ行は、ほかの列と同じ色にする。
    ''' </summary>
    Private Sub DrawResultName(pane As ExplorerPane, e As DrawListViewSubItemEventArgs, row As SearchResultRow)
        Dim graphics As Graphics = e.Graphics
        Dim bounds As Rectangle = e.Bounds
        Dim active As Boolean = FillCellBackground(pane, e)
        Dim x As Integer = DrawNameIcon(e, active)
        Dim normal As Color = If(active, SystemColors.HighlightText, e.Item.ForeColor)
        Dim emphasis As Color = If(active, SystemColors.HighlightText, SystemColors.HotTrack)
        Dim muted As Color = If(active, SystemColors.HighlightText, SystemColors.GrayText)
        Dim state As Drawing2D.GraphicsState = graphics.Save()
        Try
            graphics.SetClip(bounds)
            Dim pendingName As String = PendingNameFor(row.FullPath)
            If pendingName IsNot Nothing Then
                ' 名前を変えている間は、新しい名前だけを出す（一致の強調と別名を外す。02 §5.4。M4-102）
                DrawSegments(pane, graphics, pendingName, Array.Empty(Of TextRange)(), x, bounds, normal, emphasis)
            Else
                x = DrawSegments(pane, graphics, row.Name, row.NameHighlights, x, bounds, normal, emphasis)
                If row.Alias IsNot Nothing Then
                    x = DrawSegments(pane, graphics, " — ", Array.Empty(Of TextRange)(), x, bounds, muted, muted)
                    DrawSegments(pane, graphics, row.Alias, row.AliasHighlights, x, bounds, muted, emphasis)
                End If
            End If
        Finally
            graphics.Restore(state)
        End Try
        DrawRowFocus(pane, e)
    End Sub

    ''' <summary>
    ''' 名前・抜粋のほかの列（更新日時・種類・サイズ・場所など）を描く（列見出しの寄せに合わせ、入りきらなければ … で切る。隠し・システムの項目は薄く）。
    ''' 選んだ行の色は名前の列と同じ（M4-34a）。
    ''' </summary>
    Private Sub DrawPlainSubItem(pane As ExplorerPane, e As DrawListViewSubItemEventArgs)
        Dim graphics As Graphics = e.Graphics
        Dim bounds As Rectangle = e.Bounds
        Dim active As Boolean = FillCellBackground(pane, e)
        Dim margin As Integer = LogicalToDeviceUnits(4)
        Dim area As New Rectangle(bounds.X + margin, bounds.Y, Math.Max(0, bounds.Width - margin * 2), bounds.Height)
        Dim flags As TextFormatFlags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPrefix Or
                                       TextFormatFlags.EndEllipsis
        If e.Header IsNot Nothing Then
            If e.Header.TextAlign = HorizontalAlignment.Right Then
                flags = flags Or TextFormatFlags.Right
            ElseIf e.Header.TextAlign = HorizontalAlignment.Center Then
                flags = flags Or TextFormatFlags.HorizontalCenter
            End If
        End If
        Dim text As String = If(e.SubItem Is Nothing, String.Empty, e.SubItem.Text)
        TextRenderer.DrawText(graphics, text, pane.List.Font, area, If(active, SystemColors.HighlightText, e.Item.ForeColor), flags)
        DrawRowFocus(pane, e)
    End Sub

    ''' <summary>
    ''' フォーカスのある行の枠（点線。行全体を囲む）のうち、この列にかかる分を描く。一覧にフォーカスがあり、OS がフォーカスの枠を出す状態のとき
    ''' だけ（マウスだけで操作している間は出さない）。列ごとに呼ばれるので、行全体の枠をその列の範囲で切って描く（M4-34a）。
    ''' </summary>
    Private Sub DrawRowFocus(pane As ExplorerPane, e As DrawListViewSubItemEventArgs)
        If Not e.Item.Focused OrElse Not pane.List.Focused OrElse Not NativeMethods.ShowsFocusCues(pane.List.Handle) Then Return
        Dim state As Drawing2D.GraphicsState = e.Graphics.Save()
        Try
            e.Graphics.SetClip(e.Bounds)
            ControlPaint.DrawFocusRectangle(e.Graphics, e.Item.Bounds)
        Finally
            e.Graphics.Restore(state)
        End Try
    End Sub

    ''' <summary>欄の見出しの行を描く（名前の列に太字・薄い色で見出しを出し、ほかの列は背景だけ。選んでも色を付けない）。</summary>
    Private Sub DrawHeaderRow(pane As ExplorerPane, e As DrawListViewSubItemEventArgs, row As SearchResultRow)
        Using brush As New SolidBrush(pane.List.BackColor)
            e.Graphics.FillRectangle(brush, e.Bounds)
        End Using
        ' 文字は列の境に関わらず行の幅いっぱいに描く（範囲の知らせなどの長い文も読めるように。M1-88）。列ごとに呼ばれるので、どの順で描かれても
        ' 重ならないよう、行全体に置いた文字のうち、その列の範囲だけを描く
        Dim rowBounds As Rectangle = e.Item.Bounds
        Dim left As Integer = rowBounds.X + LogicalToDeviceUnits(4)
        Dim area As New Rectangle(left, e.Bounds.Y, Math.Max(0, rowBounds.Right - left), e.Bounds.Height)
        Dim state As Drawing2D.GraphicsState = e.Graphics.Save()
        Try
            e.Graphics.SetClip(e.Bounds)
            Dim flags As TextFormatFlags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPrefix Or
                                           TextFormatFlags.EndEllipsis Or TextFormatFlags.PreserveGraphicsClipping
            TextRenderer.DrawText(e.Graphics, row.Name, BoldListFont(pane), area, SystemColors.GrayText, flags)
            If row.IsFuzzyDivider Then
                ' あいまい一致の区切り（02 §3.6 の「区切り線で区別する」。M3-31）: 文字の後ろから行の右端まで線を引く
                Dim textWidth As Integer = TextRenderer.MeasureText(e.Graphics, row.Name, BoldListFont(pane), area.Size, flags).Width
                Dim lineLeft As Integer = area.X + textWidth + LogicalToDeviceUnits(8)
                Dim lineY As Integer = area.Y + area.Height \ 2
                If lineLeft < rowBounds.Right - LogicalToDeviceUnits(4) Then
                    Using pen As New Pen(SystemColors.ControlDark, Math.Max(1, LogicalToDeviceUnits(1)))
                        e.Graphics.DrawLine(pen, lineLeft, lineY, rowBounds.Right - LogicalToDeviceUnits(4), lineY)
                    End Using
                End If
            End If
        Finally
            e.Graphics.Restore(state)
        End Try
    End Sub

    ''' <summary>
    ''' 本文検索の結果の抜粋の列を描く（語を太字・強調の色に。まだ作っていなければ空欄にして、作るのを頼む）。選んだ行は、ほかの列と同じ色にする。
    ''' </summary>
    Private Sub DrawSnippet(pane As ExplorerPane, e As DrawListViewSubItemEventArgs, row As SearchResultRow)
        Dim graphics As Graphics = e.Graphics
        Dim bounds As Rectangle = e.Bounds
        Dim active As Boolean = FillCellBackground(pane, e)
        If row.SnippetText Is Nothing Then
            RequestSnippet(pane, row)
            DrawRowFocus(pane, e)
            Return
        End If
        Dim normal As Color = If(active, SystemColors.HighlightText, e.Item.ForeColor)
        Dim emphasis As Color = If(active, SystemColors.HighlightText, SystemColors.HotTrack)
        Dim state As Drawing2D.GraphicsState = graphics.Save()
        Try
            graphics.SetClip(bounds)
            DrawSegments(pane, graphics, row.SnippetText, row.SnippetHighlights, bounds.X + LogicalToDeviceUnits(4), bounds, normal, emphasis)
        Finally
            graphics.Restore(state)
        End Try
        DrawRowFocus(pane, e)
    End Sub

    ''' <summary>
    ''' text を、強調する範囲だけ太字・強調の色で、x から左詰めに描く。描き終えた右端を返す。graphics が Nothing なら描かずに測るだけ（名前のクリックで
    ''' 名前の変更を始める範囲を、描くのと同じ幅で決めるため。M4-103）。
    ''' </summary>
    Private Function DrawSegments(pane As ExplorerPane, graphics As Graphics, text As String, highlights As IReadOnlyList(Of TextRange), x As Integer, bounds As Rectangle,
                                  normal As Color, emphasis As Color) As Integer
        Const flags As TextFormatFlags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPrefix
        Dim bold As Font = BoldListFont(pane)
        Dim position As Integer = 0
        Dim index As Integer = 0
        While position < text.Length AndAlso x < bounds.Right
            Dim isHighlight As Boolean = index < highlights.Count AndAlso highlights(index).Start <= position
            Dim [end] As Integer = If(isHighlight, Math.Min(text.Length, highlights(index).Start + highlights(index).Length),
                                     If(index < highlights.Count, Math.Min(text.Length, highlights(index).Start), text.Length))
            If [end] <= position Then
                index += 1
                Continue While
            End If
            Dim segment As String = text.Substring(position, [end] - position)
            Dim font As Font = If(isHighlight, bold, pane.List.Font)
            Dim area As New Rectangle(x, bounds.Y, Math.Max(0, bounds.Right - x), bounds.Height)
            If graphics IsNot Nothing Then
                TextRenderer.DrawText(graphics, segment, font, area, If(isHighlight, emphasis, normal), flags)
                x += TextRenderer.MeasureText(graphics, segment, font, New Size(Integer.MaxValue, bounds.Height), flags).Width
            Else
                x += TextRenderer.MeasureText(segment, font, New Size(Integer.MaxValue, bounds.Height), flags).Width
            End If
            position = [end]
            If isHighlight Then index += 1
        End While
        Return x
    End Function

    ''' <summary>一致箇所を強調する太字（一覧のフォントが替わったら作り直す）。</summary>
    Private Function BoldListFont(pane As ExplorerPane) As Font
        If _boldListFont Is Nothing OrElse _boldListFontBase IsNot pane.List.Font Then
            If _boldListFont IsNot Nothing Then _boldListFont.Dispose()
            _boldListFont = New Font(pane.List.Font, FontStyle.Bold)
            _boldListFontBase = pane.List.Font
        End If
        Return _boldListFont
    End Function

    ''' <summary>
    ''' 行のこの列の背景を塗る（選んだ行と落とす所の行は選択の色。一覧にフォーカスがなければ薄い色）。文字を選択の色で描くか（選んでいて一覧に
    ''' フォーカスがある・落とす所の行）を返す（M4-34a）。
    ''' </summary>
    Private Shared Function FillCellBackground(pane As ExplorerPane, e As DrawListViewSubItemEventArgs) As Boolean
        Dim selected As Boolean = e.Item.Selected OrElse e.ItemIndex = pane.DropHighlightRow
        Dim active As Boolean = (e.Item.Selected AndAlso pane.List.Focused) OrElse e.ItemIndex = pane.DropHighlightRow
        Dim background As Color = If(selected, If(active, SystemColors.Highlight, SystemColors.Control), pane.List.BackColor)
        Using brush As New SolidBrush(background)
            e.Graphics.FillRectangle(brush, e.Bounds)
        End Using
        Return active
    End Function

    ''' <summary>名前の列のアイコンを、行の縦の中央に描く（行の間を空けたため。M4-34a）。名前を描き始める x を返す。</summary>
    Private Function DrawNameIcon(e As DrawListViewSubItemEventArgs, active As Boolean) As Integer
        Dim bounds As Rectangle = e.Bounds
        Dim iconSize As Size = ShellIcons.SmallIconSize(DeviceDpi)
        Dim x As Integer = bounds.X + LogicalToDeviceUnits(4)
        ShellIcons.DrawSmallIcon(e.Graphics, SystemIconIndexOf(e.Item), x, bounds.Y + (bounds.Height - iconSize.Height) \ 2, active, iconSize)
        Return x + iconSize.Width + LogicalToDeviceUnits(4)
    End Function

End Class
