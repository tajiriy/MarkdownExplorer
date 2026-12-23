Imports System.Drawing.Drawing2D
Imports MarkdownExplorer.Core.Export
Imports MarkdownExplorer.Core.Logging

''' <summary>
''' PDF のページを縦に並べて見せるプレビュー（PDF 出力。02 §7.6・03 §2.2・04 §7.3。M4-44）。ページの配置は Core の <see cref="PdfPreviewLayout"/>、絵は
''' Platform の <see cref="PdfDocumentRenderer"/> で、見えているページと前後 1 ページだけを、表示する幅（2,000 物理ピクセルまで）で描く。
''' 新しい PDF を出す（<see cref="ShowDocument"/>）ときは、見ていたページとその中の位置を保ち、新しい絵ができるまで前の絵を同じ場所に出しておく。
''' 大きさ・DPI が変わったら、0.2 秒待ってから描き直す（それまでは前の絵を伸縮して出す）。UI スレッドで使う。
''' </summary>
Public Class PdfPagesView

    ''' <summary>全体の周りの余白・ページの間（96 DPI での値）。</summary>
    Private Const MarginLogical As Integer = 12
    Private Const GapLogical As Integer = 12

    ''' <summary>ホイールの 1 行・↑↓ で動かす量（96 DPI での値）。</summary>
    Private Const LineLogical As Integer = 40

    ''' <summary>絵を描く幅の上限（物理ピクセル。それより広い表示は拡大して出す。メモリと描く時間を抑えるため）。</summary>
    Private Const MaxRenderWidth As Integer = 2000

    Private _renderer As PdfDocumentRenderer
    Private _pages As IReadOnlyList(Of PageExtent) = New PageExtent() {}
    Private _layout As PdfPreviewLayout
    Private _zoom As PreviewZoom = PreviewZoom.FitWidth
    Private _scrollY As Integer
    Private _currentPage As Integer = -1
    Private _notifiedPageCount As Integer
    Private _placeholder As String = ""

    ''' <summary>スクロールバーの値をこちらで書き換えている間（その ValueChanged では動かない）。</summary>
    Private _syncingScrollBar As Boolean

    ''' <summary>今の文書の絵（ページの番号 → 絵）と、それを描いた幅。</summary>
    Private ReadOnly _bitmaps As New Dictionary(Of Integer, Bitmap)()
    Private ReadOnly _bitmapWidths As New Dictionary(Of Integer, Integer)()

    ''' <summary>前の文書の絵（新しい絵ができるまで、同じ番号のページの場所に出す）。</summary>
    Private ReadOnly _staleBitmaps As New Dictionary(Of Integer, Bitmap)()

    ''' <summary>描いている途中（描くのは 1 つずつ。<see cref="PdfDocumentRenderer.RenderAsync"/> を重ねて呼ばない）と、描き直しの頼み。</summary>
    Private _rendering As Boolean
    Private _renderAgain As Boolean

    ''' <summary>描いている途中に替えた前の描き手（描き終えてから破棄する）。</summary>
    Private ReadOnly _retired As New List(Of PdfDocumentRenderer)()

    ''' <summary>描けなかったことを記録したか（同じ文書で何度も記録しない）。</summary>
    Private _failureLogged As Boolean

    Public Sub New()
        InitializeComponent()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.Selectable, True)
        TabStop = True
        AddHandler Disposed, AddressOf PdfPagesView_Disposed
    End Sub

    ''' <summary>今のページが替わった（ページの数が替わったときも）。</summary>
    Friend Event CurrentPageChanged As EventHandler

    ''' <summary>新しい PDF（<see cref="ShowDocument"/>）の見えているページを、すべて描き終えた（文書ごとに 1 回。時間の記録に使う。01 §7.1）。</summary>
    Friend Event VisiblePagesRendered As EventHandler

    ''' <summary>新しい PDF の見えているページを描き終えたことを、まだ知らせていない。</summary>
    Private _announceVisible As Boolean

    ''' <summary>ページがないときに中央に出す文（「PDF を作っています…」など）。</summary>
    Friend Property PlaceholderText As String
        Get
            Return _placeholder
        End Get
        Set(value As String)
            _placeholder = If(value, "")
            If _layout Is Nothing OrElse _layout.PageCount = 0 Then Invalidate()
        End Set
    End Property

    ''' <summary>拡大のしかた（替えても、見ていたページとその中の位置を保つ）。</summary>
    Friend Property Zoom As PreviewZoom
        Get
            Return _zoom
        End Get
        Set(value As PreviewZoom)
            If value = _zoom Then Return
            Dim anchor As PreviewAnchor? = CurrentAnchor()
            _zoom = value
            UpdateLayout(anchor)
            ScheduleRender(immediate:=True)
        End Set
    End Property

    ''' <summary>ページの数（文書がなければ 0）。</summary>
    Friend ReadOnly Property PageCount As Integer
        Get
            Return If(_layout Is Nothing, 0, _layout.PageCount)
        End Get
    End Property

    ''' <summary>今のページ（0 から数える。ページがなければ -1）。</summary>
    Friend ReadOnly Property CurrentPage As Integer
        Get
            Return _currentPage
        End Get
    End Property

    ''' <summary>今のページの文（「3 / 12 ページ」。ページがなければ空）。</summary>
    Friend ReadOnly Property PageText As String
        Get
            If _currentPage < 0 Then Return ""
            Return (_currentPage + 1).ToString() & " / " & PageCount.ToString() & " ページ"
        End Get
    End Property

    ''' <summary>
    ''' 新しい PDF を出す（renderer はこのコントロールが持ち、次の PDF を出したとき・破棄したときに破棄する）。pages は各ページの大きさ（DIP）。見ていた
    ''' ページとその中の位置を保ち、新しい絵ができるまで前の絵を出しておく。
    ''' </summary>
    Friend Sub ShowDocument(renderer As PdfDocumentRenderer, pages As IReadOnlyList(Of PageExtent))
        If renderer Is Nothing Then Throw New ArgumentNullException(NameOf(renderer))
        If pages Is Nothing Then Throw New ArgumentNullException(NameOf(pages))
        Dim anchor As PreviewAnchor? = CurrentAnchor()
        ' 今の絵を、前の文書の絵に移す（それより前の絵は捨てる）
        DisposeAll(_staleBitmaps)
        For Each pair As KeyValuePair(Of Integer, Bitmap) In _bitmaps
            _staleBitmaps(pair.Key) = pair.Value
        Next
        _bitmaps.Clear()
        _bitmapWidths.Clear()
        RetireRenderer()
        _renderer = renderer
        _pages = pages
        _failureLogged = False
        _announceVisible = True
        UpdateLayout(anchor)
        ScheduleRender(immediate:=True)
    End Sub

    ''' <summary>文書を出さない（絵と描き手を捨てる。<see cref="PlaceholderText"/> を出す）。</summary>
    Friend Sub Clear()
        DisposeAll(_staleBitmaps)
        DisposeAll(_bitmaps)
        _bitmapWidths.Clear()
        RetireRenderer()
        _renderer = Nothing
        _pages = New PageExtent() {}
        _scrollY = 0
        UpdateLayout(Nothing)
    End Sub

    ''' <summary>今の位置（作り直し・拡大の切り替え・大きさの変化の後に戻すため）。ページがなければ Nothing。</summary>
    Private Function CurrentAnchor() As PreviewAnchor?
        If _layout Is Nothing OrElse _layout.PageCount = 0 Then Return Nothing
        Return _layout.AnchorAt(_scrollY)
    End Function

    ''' <summary>配置を計算し直し、スクロールバーを合わせ、anchor の位置へ戻す（Nothing なら今の位置を範囲に収める）。</summary>
    Private Sub UpdateLayout(anchor As PreviewAnchor?)
        Dim viewWidth As Integer = Math.Max(0, ClientSize.Width - PageScrollBar.Width)
        Dim viewHeight As Integer = Math.Max(0, ClientSize.Height)
        _layout = PdfPreviewLayout.Create(_pages, viewWidth, viewHeight, _zoom, LogicalToDeviceUnits(MarginLogical), LogicalToDeviceUnits(GapLogical))
        Dim target As Integer = If(anchor.HasValue, _layout.ScrollFor(anchor.Value), _layout.ClampScroll(_scrollY))
        ' スクロールバー（届くいちばん下の値は Maximum − LargeChange + 1 = 全体の高さ − 表示の高さ）。書き換えている間の ValueChanged では動かない
        _syncingScrollBar = True
        Try
            PageScrollBar.Value = 0
            PageScrollBar.LargeChange = Math.Max(1, viewHeight)
            PageScrollBar.SmallChange = Math.Max(1, LogicalToDeviceUnits(LineLogical))
            PageScrollBar.Maximum = Math.Max(0, _layout.ContentHeight - 1)
            PageScrollBar.Enabled = _layout.MaxScroll > 0
        Finally
            _syncingScrollBar = False
        End Try
        SetScroll(target)
        Invalidate()
    End Sub

    ''' <summary>スクロールの位置を替える（範囲に収め、スクロールバー・今のページを合わせ、描き直す）。</summary>
    Private Sub SetScroll(y As Integer)
        If _layout Is Nothing Then Return
        _scrollY = _layout.ClampScroll(y)
        If PageScrollBar.Enabled AndAlso PageScrollBar.Value <> _scrollY Then
            _syncingScrollBar = True
            Try
                PageScrollBar.Value = _scrollY
            Finally
                _syncingScrollBar = False
            End Try
        End If
        Invalidate()
        UpdateCurrentPage()
    End Sub

    ''' <summary>今のページ・ページの数が替わったら知らせる（読み上げと <see cref="CurrentPageChanged"/>）。</summary>
    Private Sub UpdateCurrentPage()
        Dim page As Integer = If(_layout Is Nothing, -1, _layout.CurrentPage(_scrollY))
        If page = _currentPage AndAlso PageCount = _notifiedPageCount Then Return
        _currentPage = page
        _notifiedPageCount = PageCount
        AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1)
        RaiseEvent CurrentPageChanged(Me, EventArgs.Empty)
    End Sub

    Private Sub PageScrollBar_ValueChanged(sender As Object, e As EventArgs) Handles PageScrollBar.ValueChanged
        If _syncingScrollBar OrElse _layout Is Nothing OrElse PageScrollBar.Value = _scrollY Then Return
        _scrollY = _layout.ClampScroll(PageScrollBar.Value)
        Invalidate()
        UpdateCurrentPage()
        ScheduleRender(immediate:=True)
    End Sub

    ''' <summary>大きさ（と DPI）が変わった: 配置を計算し直して位置を保ち、少し待ってから描き直す（それまでは今の絵を伸縮して出す）。</summary>
    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        If _layout Is Nothing Then Return
        UpdateLayout(CurrentAnchor())
        ScheduleRender(immediate:=False)
    End Sub

    ''' <summary>DPI が変わった（大きさが変わらないときも、余白・ページの間・描く幅が変わる）。</summary>
    Protected Overrides Sub OnDpiChangedAfterParent(e As EventArgs)
        MyBase.OnDpiChangedAfterParent(e)
        If _layout Is Nothing Then Return
        UpdateLayout(CurrentAnchor())
        ScheduleRender(immediate:=False)
    End Sub

    Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
        MyBase.OnMouseWheel(e)
        If _layout Is Nothing OrElse _layout.MaxScroll = 0 Then Return
        Dim lines As Integer = SystemInformation.MouseWheelScrollLines
        Dim stepSize As Integer = If(lines < 0, Math.Max(1, ClientSize.Height - LogicalToDeviceUnits(LineLogical)), lines * LogicalToDeviceUnits(LineLogical))
        SetScroll(_scrollY - CInt(Math.Round(e.Delta / 120.0 * stepSize)))
        ScheduleRender(immediate:=True)
        Dim handled As HandledMouseEventArgs = TryCast(e, HandledMouseEventArgs)
        If handled IsNot Nothing Then handled.Handled = True
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        If Not ContainsFocus Then Focus()
    End Sub

    ''' <summary>
    ''' ↑↓・PageUp／PageDown・Home／End でスクロールする。UserControl はフォーカスを子（スクロールバー）へ渡すことがあるので、OnKeyDown ではなく、
    ''' フォーカスがこのコントロールの中にあるときに通る ProcessCmdKey で受ける（フォームの既定の処理に回さない）。
    ''' </summary>
    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
        If _layout IsNot Nothing Then
            Dim line As Integer = LogicalToDeviceUnits(LineLogical)
            Dim page As Integer = Math.Max(line, ClientSize.Height - line)
            Dim target As Integer? = Nothing
            Select Case keyData
                Case Keys.Up
                    target = _scrollY - line
                Case Keys.Down
                    target = _scrollY + line
                Case Keys.PageUp
                    ' ページ全体なら、今のページの途中にいるときは、まずそのページの先頭へ
                    Dim current As Integer = _layout.CurrentPage(_scrollY)
                    target = If(_zoom = PreviewZoom.FitPage, If(_scrollY > PageTop(current), PageTop(current), PageTop(current - 1)), _scrollY - page)
                Case Keys.PageDown
                    target = If(_zoom = PreviewZoom.FitPage, PageTop(_layout.CurrentPage(_scrollY) + 1), _scrollY + page)
                Case Keys.Home
                    target = 0
                Case Keys.End
                    target = _layout.MaxScroll
            End Select
            If target.HasValue Then
                SetScroll(target.Value)
                ScheduleRender(immediate:=True)
                Return True
            End If
        End If
        Return MyBase.ProcessCmdKey(msg, keyData)
    End Function

    ''' <summary>ページ全体のときの PageUp／PageDown の行き先（そのページの上の余白から見せる位置。範囲の外のページは端のページ）。</summary>
    Private Function PageTop(index As Integer) As Integer
        If _layout.PageCount = 0 Then Return 0
        Dim page As Integer = Math.Max(0, Math.Min(_layout.PageCount - 1, index))
        Return _layout.PageBounds(page).Y - LogicalToDeviceUnits(MarginLogical)
    End Function

    ' フォーカスの枠は、フォーカスがこのコントロールの中（スクロールバーを含む）にある間に出す
    Protected Overrides Sub OnEnter(e As EventArgs)
        MyBase.OnEnter(e)
        Invalidate()
    End Sub

    Protected Overrides Sub OnLeave(e As EventArgs)
        MyBase.OnLeave(e)
        Invalidate()
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        MyBase.OnPaint(e)
        Dim g As Graphics = e.Graphics
        Dim area As New Rectangle(0, 0, Math.Max(0, ClientSize.Width - PageScrollBar.Width), ClientSize.Height)
        If _layout Is Nothing OrElse _layout.PageCount = 0 Then
            If _placeholder.Length > 0 Then
                TextRenderer.DrawText(g, _placeholder, Font, area, Color.White, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.WordBreak)
            End If
        Else
            Dim range As PreviewPageRange = _layout.VisiblePages(_scrollY)
            If Not range.IsEmpty Then
                Dim shadow As Integer = Math.Max(1, LogicalToDeviceUnits(2))
                Using shadowBrush As New SolidBrush(Color.FromArgb(70, 70, 70))
                    For i As Integer = range.First To range.Last
                        Dim bounds As PreviewPageBounds = _layout.PageBounds(i)
                        Dim rect As New Rectangle(bounds.X, bounds.Y - _scrollY, bounds.Width, bounds.Height)
                        g.FillRectangle(shadowBrush, New Rectangle(rect.X + shadow, rect.Y + shadow, rect.Width, rect.Height))
                        g.FillRectangle(Brushes.White, rect)
                        Dim bitmap As Bitmap = Nothing
                        If Not _bitmaps.TryGetValue(i, bitmap) Then _staleBitmaps.TryGetValue(i, bitmap)
                        If bitmap IsNot Nothing Then DrawPage(g, bitmap, rect)
                    Next
                End Using
            End If
        End If
        If ContainsFocus AndAlso ShowFocusCues Then
            area.Inflate(-1, -1)
            ControlPaint.DrawFocusRectangle(g, area)
        End If
    End Sub

    ''' <summary>
    ''' 絵を rect に出す（ピクセルの数が同じなら補間しない。違えば伸縮する）。絵の解像度（DPI）によらず、描く先の矩形とピクセルで指定する。
    ''' </summary>
    Private Shared Sub DrawPage(g As Graphics, bitmap As Bitmap, rect As Rectangle)
        If bitmap.Width = rect.Width AndAlso bitmap.Height = rect.Height Then
            g.DrawImage(bitmap, rect, 0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel)
            Return
        End If
        Dim previousMode As InterpolationMode = g.InterpolationMode
        Dim previousOffset As PixelOffsetMode = g.PixelOffsetMode
        g.InterpolationMode = InterpolationMode.HighQualityBicubic
        g.PixelOffsetMode = PixelOffsetMode.HighQuality
        g.DrawImage(bitmap, rect, 0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel)
        g.InterpolationMode = previousMode
        g.PixelOffsetMode = previousOffset
    End Sub

    ''' <summary>描き直しを頼む（immediate でなければ、0.2 秒待つ。続けて頼んだら、最後から 0.2 秒）。</summary>
    Private Sub ScheduleRender(immediate As Boolean)
        RenderTimer.Stop()
        If immediate Then
            RenderVisible()
        Else
            RenderTimer.Start()
        End If
    End Sub

    Private Sub RenderTimer_Tick(sender As Object, e As EventArgs) Handles RenderTimer.Tick
        RenderTimer.Stop()
        RenderVisible()
    End Sub

    ''' <summary>
    ''' 見えているページ（と前後 1 ページ）の絵を、今の幅で描く（1 つずつ。見えているページから）。描いている途中に頼まれたら、終わってからもう一度回る。
    ''' 文書・配置が替わったら、その回は打ち切る。見えている範囲から離れた絵は捨てる。
    ''' </summary>
    Private Async Sub RenderVisible()
        If _rendering Then
            _renderAgain = True
            Return
        End If
        _rendering = True
        Try
            Do
                _renderAgain = False
                DisposeRetired()
                Dim renderer As PdfDocumentRenderer = _renderer
                Dim layout As PdfPreviewLayout = _layout
                If renderer Is Nothing OrElse layout Is Nothing OrElse layout.PageCount = 0 OrElse IsDisposed Then Exit Do
                Dim range As PreviewPageRange = layout.VisiblePages(_scrollY)
                If range.IsEmpty Then Exit Do
                Dim order As New List(Of Integer)()
                For i As Integer = range.First To range.Last
                    order.Add(i)
                Next
                If range.Last + 1 < layout.PageCount Then order.Add(range.Last + 1)
                If range.First - 1 >= 0 Then order.Add(range.First - 1)
                For Each index As Integer In order
                    If renderer IsNot _renderer OrElse layout IsNot _layout Then
                        _renderAgain = True
                        Exit For
                    End If
                    Dim width As Integer = Math.Min(layout.PageBounds(index).Width, MaxRenderWidth)
                    Dim drawnWidth As Integer
                    If _bitmapWidths.TryGetValue(index, drawnWidth) AndAlso drawnWidth = width Then Continue For
                    Dim bitmap As Bitmap
                    Try
                        bitmap = Await renderer.RenderAsync(index, width)
                    Catch ex As Exception When TypeOf ex IsNot OutOfMemoryException
                        ' 描いている間に、新しい PDF が届いて前のものを捨てた（捨てた描き手は、描きかけを失敗で返す）なら、失敗ではない。新しい文書を最初から
                        ' 描き直す（ここで回を終えると、新しい文書の絵がないまま白くなる。M4-329）
                        If renderer IsNot _renderer OrElse layout IsNot _layout Then
                            _renderAgain = Not IsDisposed
                            Exit For
                        End If
                        ' WinRT が描けなかった（壊れた PDF など。プレビューが出ないだけで、PDF の保存はできる）。同じ文書では 1 回だけ記録する
                        If Not _failureLogged Then
                            _failureLogged = True
                            AppServices.Log.Write(LogLevel.Warning, "PDF 出力: プレビューのページを描けなかった（" & (index + 1).ToString() & " ページ目）", ex)
                        End If
                        Exit For
                    End Try
                    If IsDisposed OrElse renderer IsNot _renderer Then
                        bitmap.Dispose()
                        _renderAgain = Not IsDisposed
                        Exit For
                    End If
                    Dim previous As Bitmap = Nothing
                    If _bitmaps.TryGetValue(index, previous) Then previous.Dispose()
                    _bitmaps(index) = bitmap
                    _bitmapWidths(index) = width
                    Dim stale As Bitmap = Nothing
                    If _staleBitmaps.TryGetValue(index, stale) Then
                        stale.Dispose()
                        _staleBitmaps.Remove(index)
                    End If
                    Dim bounds As PreviewPageBounds = layout.PageBounds(index)
                    Invalidate(New Rectangle(bounds.X, bounds.Y - _scrollY, bounds.Width + LogicalToDeviceUnits(2), bounds.Height + LogicalToDeviceUnits(2)))
                Next
                If renderer Is _renderer AndAlso Not IsDisposed Then
                    PruneBitmaps(_layout.VisiblePages(_scrollY))
                    If _announceVisible AndAlso AllVisibleDrawn() Then
                        _announceVisible = False
                        RaiseEvent VisiblePagesRendered(Me, EventArgs.Empty)
                    End If
                End If
            Loop While _renderAgain AndAlso Not IsDisposed
        Catch ex As Exception When TypeOf ex IsNot OutOfMemoryException
            ' Async Sub の例外は UI スレッドの未処理になって落ちるので、ここで止める（プレビューが出ないだけで、PDF の保存はできる。M4-329）
            AppServices.Log.Write(LogLevel.Warning, "PDF 出力: プレビューの描画で例外", ex)
        Finally
            _rendering = False
            DisposeRetired()
            If IsDisposed Then ReleaseAll()
        End Try
    End Sub

    ''' <summary>見えているページを、今の文書・今の幅で描き終えているか。</summary>
    Private Function AllVisibleDrawn() As Boolean
        If _layout Is Nothing Then Return False
        Dim range As PreviewPageRange = _layout.VisiblePages(_scrollY)
        If range.IsEmpty Then Return False
        For i As Integer = range.First To range.Last
            Dim width As Integer
            If Not _bitmapWidths.TryGetValue(i, width) OrElse width <> Math.Min(_layout.PageBounds(i).Width, MaxRenderWidth) Then Return False
        Next
        Return True
    End Function

    ''' <summary>見えている範囲（と前後 1 ページ）から離れた絵を捨てる（前の文書の絵も）。</summary>
    Private Sub PruneBitmaps(range As PreviewPageRange)
        Dim keepFirst As Integer = If(range.IsEmpty, 0, range.First - 1)
        Dim keepLast As Integer = If(range.IsEmpty, -1, range.Last + 1)
        For Each table As Dictionary(Of Integer, Bitmap) In {_bitmaps, _staleBitmaps}
            For Each index As Integer In table.Keys.ToList()
                If index < keepFirst OrElse index > keepLast Then
                    table(index).Dispose()
                    table.Remove(index)
                    _bitmapWidths.Remove(index)
                End If
            Next
        Next
    End Sub

    ''' <summary>今の描き手を退ける（描いている途中なら、描き終えてから破棄する）。</summary>
    Private Sub RetireRenderer()
        If _renderer Is Nothing Then Return
        If _rendering Then
            _retired.Add(_renderer)
        Else
            _renderer.Dispose()
        End If
        _renderer = Nothing
    End Sub

    ''' <summary>退けた描き手を破棄する（描いていないときだけ呼ぶ）。</summary>
    Private Sub DisposeRetired()
        For Each retired As PdfDocumentRenderer In _retired
            retired.Dispose()
        Next
        _retired.Clear()
    End Sub

    Private Shared Sub DisposeAll(table As Dictionary(Of Integer, Bitmap))
        For Each bitmap As Bitmap In table.Values
            bitmap.Dispose()
        Next
        table.Clear()
    End Sub

    ''' <summary>絵と描き手をすべて捨てる（破棄したとき。描いている途中なら、描き終えたときに捨てる）。</summary>
    Private Sub ReleaseAll()
        DisposeAll(_staleBitmaps)
        DisposeAll(_bitmaps)
        _bitmapWidths.Clear()
        RetireRenderer()
        If Not _rendering Then DisposeRetired()
    End Sub

    Private Sub PdfPagesView_Disposed(sender As Object, e As EventArgs)
        RenderTimer.Stop()
        ReleaseAll()
    End Sub

    Protected Overrides Function CreateAccessibilityInstance() As AccessibleObject
        Return New PagesAccessibleObject(Me)
    End Function

    ''' <summary>読み上げに名前と今のページ（「3 / 12 ページ」）を出す。</summary>
    Private NotInheritable Class PagesAccessibleObject
        Inherits ControlAccessibleObject

        Private ReadOnly _view As PdfPagesView

        Public Sub New(view As PdfPagesView)
            MyBase.New(view)
            _view = view
        End Sub

        Public Overrides ReadOnly Property Role As AccessibleRole
            Get
                Return AccessibleRole.Pane
            End Get
        End Property

        Public Overrides Property Value As String
            Get
                Return _view.PageText
            End Get
            Set(value As String)
                ' 読み上げからは変えさせない
            End Set
        End Property

    End Class

End Class
