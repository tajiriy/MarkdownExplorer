Imports System.ComponentModel
Imports MarkdownExplorer.Core.Tabs

''' <summary>タブの帯の 1 つのタブ（見出し・ヒント・持ち主のデータ）。</summary>
Friend NotInheritable Class TabStripItem

    Friend Sub New(text As String, toolTipText As String, tag As Object)
        Me.Text = text
        Me.ToolTipText = toolTipText
        Me.Tag = tag
    End Sub

    Friend Property Text As String
    Friend Property ToolTipText As String
    Friend Property Tag As Object

End Class

''' <summary>タブの帯の知らせ（どのタブか。右クリックのときは帯の座標の位置）。</summary>
Friend NotInheritable Class TabStripEventArgs
    Inherits EventArgs

    Friend Sub New(index As Integer, location As Point)
        Me.Index = index
        Me.Location = location
    End Sub

    Friend ReadOnly Property Index As Integer
    Friend ReadOnly Property Location As Point

End Class

''' <summary>タブを並べ替えた（帯の中のドラッグ）。</summary>
Friend NotInheritable Class TabMovedEventArgs
    Inherits EventArgs

    Friend Sub New(fromIndex As Integer, toIndex As Integer)
        Me.FromIndex = fromIndex
        Me.ToIndex = toIndex
    End Sub

    Friend ReadOnly Property FromIndex As Integer
    Friend ReadOnly Property ToIndex As Integer

End Class

''' <summary>
''' エクスプローラのタブの帯（02 §5.1。04 §3。07 §1 #252。M4-17）。タブ（名前・×）と「＋」を自前で描く。フォーカスを取らない（クリックしても、候補表示など
''' 今フォーカスのある場所を閉じない）。タブの選び替え・閉じる・新しいタブは、持ち主へ知らせるだけで、帯の選択は持ち主が <see cref="SelectedIndex"/> で
''' 決める（切り替える前に、今のタブの処理を取り消すため）。ドラッグの並べ替えだけは帯が並べ替えてから知らせる。右クリックのメニューは、帯の
''' ContextMenuStrip（持ち主がデザイナで置く）が出し、どのタブかは <see cref="ContextTabIndex"/> で見る。入りきらないときは、タブを縮め
''' （幅の計算は Core の <see cref="TabStripLayout"/>）、それでも入らなければ左右の矢印・ホイールで送る。タブの名前と選んでいるかは、UI Automation に
''' 出す（PageTabList・PageTab）。
''' </summary>
Public Class TabStripBar
    Inherits Control

    ''' <summary>帯の中の場所（マウスの下にあるもの）。</summary>
    Private Enum Part
        None
        Tab
        Close
        NewTab
        ScrollLeft
        ScrollRight
    End Enum

    Private ReadOnly _tabs As New List(Of TabStripItem)()
    Private _selected As Integer = -1

    ''' <summary>各タブの幅（Relayout で決める）・送っている量・入りきらないか。</summary>
    Private _widths As Integer() = New Integer() {}
    Private _offset As Integer
    Private _overflow As Boolean

    ''' <summary>マウスの下にあるもの。</summary>
    Private _hoverPart As Part
    Private _hoverIndex As Integer = -1

    ''' <summary>ボタンを押したところ（離したときに、同じ場所なら働かせる）。</summary>
    Private _pressPart As Part
    Private _pressIndex As Integer = -1
    Private _pressButton As MouseButtons
    Private _pressPoint As Point
    Private _dragging As Boolean

    Private ReadOnly _toolTip As New ToolTip()
    Private _toolTipText As String

    Public Sub New()
        SetStyle(ControlStyles.Selectable, False)
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.UserPaint Or ControlStyles.ResizeRedraw, True)
        TabStop = False
    End Sub

    ''' <summary>タブを選び替えたい（クリック。帯の選択は、持ち主が <see cref="SelectedIndex"/> で替える）。</summary>
    Friend Event SelectRequested As EventHandler(Of TabStripEventArgs)

    ''' <summary>タブを閉じたい（×・中クリック）。</summary>
    Friend Event CloseRequested As EventHandler(Of TabStripEventArgs)

    ''' <summary>新しいタブを開きたい（＋）。</summary>
    Friend Event NewTabRequested As EventHandler

    ''' <summary>ドラッグでタブを並べ替えた（帯の並びは替えた後。選んでいるタブも動いた先を指す）。</summary>
    Friend Event TabMoved As EventHandler(Of TabMovedEventArgs)

    ''' <summary>タブ（左から順）。</summary>
    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Friend ReadOnly Property Tabs As IReadOnlyList(Of TabStripItem)
        Get
            Return _tabs.AsReadOnly()
        End Get
    End Property

    ''' <summary>
    ''' 最後に右のボタンを押したタブ（タブの外なら -1）。右クリックのメニュー（帯の ContextMenuStrip）を出すときに、どのタブかを見る（キーでは帯に
    ''' フォーカスが来ないので、メニューは右クリックでだけ出る）。
    ''' </summary>
    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Friend ReadOnly Property ContextTabIndex As Integer
        Get
            Return _contextIndex
        End Get
    End Property

    Private _contextIndex As Integer = -1

    ''' <summary>選んでいるタブ（なければ -1）。替えると、そのタブが見えるように送る。</summary>
    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Friend Property SelectedIndex As Integer
        Get
            Return _selected
        End Get
        Set(value As Integer)
            Dim index As Integer = If(value >= 0 AndAlso value < _tabs.Count, value, -1)
            If index = _selected Then Return
            _selected = index
            Relayout()
            EnsureVisible(index)
            Invalidate()
            If index >= 0 AndAlso IsHandleCreated Then
                AccessibilityNotifyClients(AccessibleEvents.Selection, index)
            End If
        End Set
    End Property

    ''' <summary>index の位置にタブを入れる（選んでいるタブは同じタブを指したまま）。</summary>
    Friend Sub InsertTab(index As Integer, item As TabStripItem)
        If item Is Nothing Then Throw New ArgumentNullException(NameOf(item))
        Dim position As Integer = Math.Max(0, Math.Min(index, _tabs.Count))
        _tabs.Insert(position, item)
        If _selected >= position Then _selected += 1
        CancelPress()
        TabsChanged()
    End Sub

    ''' <summary>index のタブを除く（選んでいるタブを除いたら、選択はなし〔-1〕。持ち主が選び直す）。</summary>
    Friend Sub RemoveTabAt(index As Integer)
        If index < 0 OrElse index >= _tabs.Count Then Return
        _tabs.RemoveAt(index)
        If _selected = index Then
            _selected = -1
        ElseIf _selected > index Then
            _selected -= 1
        End If
        CancelPress()
        TabsChanged()
    End Sub

    ''' <summary>index のタブの見出しとヒントを替える。</summary>
    Friend Sub UpdateTab(index As Integer, text As String, toolTipText As String)
        If index < 0 OrElse index >= _tabs.Count Then Return
        Dim item As TabStripItem = _tabs(index)
        If String.Equals(item.Text, text, StringComparison.Ordinal) AndAlso String.Equals(item.ToolTipText, toolTipText, StringComparison.Ordinal) Then Return
        item.Text = text
        item.ToolTipText = toolTipText
        TabsChanged()
        If index = _hoverIndex Then UpdateToolTip()
        If IsHandleCreated Then AccessibilityNotifyClients(AccessibleEvents.NameChange, index)
    End Sub

    ''' <summary>index のタブの、帯の中の位置（見えていなければ、帯の外にはみ出した位置）。</summary>
    Friend Function TabBounds(index As Integer) As Rectangle
        If index < 0 OrElse index >= _widths.Length Then Return Rectangle.Empty
        Return New Rectangle(TabsLeft + TabStripLayout.LeftOf(_widths, index) - _offset, TabTop, _widths(index), Height - TabTop)
    End Function

    ' ---- 寸法（DPI に合わせる） ----

    Private Function Unit(logical As Integer) As Integer
        Return LogicalToDeviceUnits(logical)
    End Function

    Private ReadOnly Property TabsLeft As Integer
        Get
            Return Unit(4)
        End Get
    End Property

    Private ReadOnly Property TabTop As Integer
        Get
            Return Unit(4)
        End Get
    End Property

    Private ReadOnly Property ButtonWidth As Integer
        Get
            Return Unit(28)
        End Get
    End Property

    Private ReadOnly Property ArrowWidth As Integer
        Get
            Return Unit(22)
        End Get
    End Property

    ''' <summary>タブを並べられる幅（右の「＋」と、入りきらないときの矢印を除く）。</summary>
    Private ReadOnly Property Viewport As Integer
        Get
            Return Math.Max(0, Width - TabsLeft - ButtonWidth - Unit(4) - If(_overflow, ArrowWidth * 2, 0))
        End Get
    End Property

    ''' <summary>帯の高さ（文字の高さに合わせる）。</summary>
    Friend ReadOnly Property PreferredBarHeight As Integer
        Get
            Return Font.Height + Unit(14)
        End Get
    End Property

    Protected Overrides ReadOnly Property DefaultSize As Size
        Get
            Return New Size(400, 32)
        End Get
    End Property

    ' ---- 並べ方 ----

    Private Sub TabsChanged()
        ' 右クリックしたタブの位置は、タブが替わったら使わない
        _contextIndex = -1
        Relayout()
        If _selected >= 0 Then EnsureVisible(_selected)
        RefreshHover()
        Invalidate()
        If IsHandleCreated Then AccessibilityNotifyClients(AccessibleEvents.Reorder, -1)
    End Sub

    ''' <summary>押している最中の操作（並べ替え・× など）をやめる（タブが替わった・マウスのキャプチャを失った）。</summary>
    Private Sub CancelPress()
        _pressPart = Part.None
        _pressIndex = -1
        _pressButton = MouseButtons.None
        _dragging = False
    End Sub

    ''' <summary>マウスの下にあるものを、今のマウスの位置で見直す（タブが替わった・送った後。古いタブの × やヒントを残さない）。</summary>
    Private Sub RefreshHover()
        Dim index As Integer = -1
        Dim hit As Part = Part.None
        If IsHandleCreated Then
            Dim location As Point = PointToClient(Cursor.Position)
            If ClientRectangle.Contains(location) Then hit = HitTest(location, index)
        End If
        If hit = _hoverPart AndAlso index = _hoverIndex Then Return
        _hoverPart = hit
        _hoverIndex = index
        UpdateToolTip()
        Invalidate()
    End Sub

    ''' <summary>各タブの幅と、入りきらないかを決め直す。</summary>
    Private Sub Relayout()
        Dim preferred As New List(Of Integer)(_tabs.Count)
        For Each item As TabStripItem In _tabs
            Dim measured As Size = TextRenderer.MeasureText(If(item.Text, ""), Font, Size.Empty, TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine)
            preferred.Add(measured.Width + Unit(10) + Unit(4) + Unit(16) + Unit(6))
        Next
        Dim minWidth As Integer = Unit(76)
        Dim maxWidth As Integer = Unit(220)
        _overflow = False
        _widths = TabStripLayout.Widths(preferred, Viewport, minWidth, maxWidth)
        If TabStripLayout.Total(_widths) > Viewport Then
            _overflow = True
            _widths = TabStripLayout.Widths(preferred, Viewport, minWidth, maxWidth)
        End If
        _offset = TabStripLayout.ClampOffset(_widths, _offset, Viewport)
    End Sub

    Private Sub EnsureVisible(index As Integer)
        _offset = TabStripLayout.EnsureVisible(_widths, index, _offset, Viewport)
    End Sub

    Private Sub ScrollBy(delta As Integer)
        Dim offset As Integer = TabStripLayout.ClampOffset(_widths, _offset + delta, Viewport)
        If offset = _offset Then Return
        _offset = offset
        RefreshHover()
        Invalidate()
    End Sub

    Private Sub AdjustHeight()
        If Dock = DockStyle.Top OrElse Dock = DockStyle.Bottom OrElse Dock = DockStyle.None Then
            If Height <> PreferredBarHeight Then Height = PreferredBarHeight
        End If
    End Sub

    Protected Overrides Sub OnFontChanged(e As EventArgs)
        MyBase.OnFontChanged(e)
        AdjustHeight()
        Relayout()
        Invalidate()
    End Sub

    Protected Overrides Sub OnDpiChangedAfterParent(e As EventArgs)
        MyBase.OnDpiChangedAfterParent(e)
        AdjustHeight()
        Relayout()
        Invalidate()
    End Sub

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        AdjustHeight()
        Relayout()
    End Sub

    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        Relayout()
        If _selected >= 0 Then EnsureVisible(_selected)
    End Sub

    ' ---- 場所 ----

    Private Function NewTabBounds() As Rectangle
        Dim x As Integer
        If _overflow Then
            x = Width - Unit(4) - ButtonWidth
        Else
            x = TabsLeft + TabStripLayout.Total(_widths) + Unit(2)
        End If
        Return New Rectangle(x, TabTop + Unit(2), ButtonWidth, Height - TabTop - Unit(6))
    End Function

    Private Function ArrowBounds(left As Boolean) As Rectangle
        Dim x As Integer = Width - Unit(4) - ButtonWidth - ArrowWidth * If(left, 2, 1)
        Return New Rectangle(x, TabTop + Unit(2), ArrowWidth, Height - TabTop - Unit(6))
    End Function

    Private Function CloseBounds(tab As Rectangle) As Rectangle
        Dim size As Integer = Unit(16)
        Return New Rectangle(tab.Right - Unit(6) - size, tab.Top + (tab.Height - size) \ 2, size, size)
    End Function

    ''' <summary>× を出すタブ（選んでいるタブと、マウスの下のタブ）。</summary>
    Private Function ShowsClose(index As Integer) As Boolean
        Return index = _selected OrElse index = _hoverIndex
    End Function

    Private Function HitTest(location As Point, ByRef index As Integer) As Part
        index = -1
        If _overflow Then
            If ArrowBounds(True).Contains(location) Then Return Part.ScrollLeft
            If ArrowBounds(False).Contains(location) Then Return Part.ScrollRight
        End If
        If NewTabBounds().Contains(location) Then Return Part.NewTab
        If location.X < TabsLeft OrElse location.X >= TabsLeft + Viewport Then Return Part.None
        Dim hit As Integer = TabStripLayout.IndexAt(_widths, location.X - TabsLeft + _offset)
        If hit < 0 OrElse location.Y < TabTop Then Return Part.None
        index = hit
        If ShowsClose(hit) AndAlso CloseBounds(TabBounds(hit)).Contains(location) Then Return Part.Close
        Return Part.Tab
    End Function

    ' ---- マウス ----

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        If (e.Button And MouseButtons.Left) = MouseButtons.Left AndAlso _pressButton = MouseButtons.Left AndAlso _pressPart = Part.Tab AndAlso _pressIndex >= 0 Then
            Dim drag As Size = SystemInformation.DragSize
            If Not _dragging AndAlso (Math.Abs(e.X - _pressPoint.X) > drag.Width \ 2 OrElse Math.Abs(e.Y - _pressPoint.Y) > drag.Height \ 2) Then _dragging = True
            If _dragging Then DragTo(e.X)
        End If
        Dim index As Integer
        Dim hit As Part = HitTest(e.Location, index)
        If hit <> _hoverPart OrElse index <> _hoverIndex Then
            _hoverPart = hit
            _hoverIndex = index
            UpdateToolTip()
            Invalidate()
        End If
    End Sub

    ''' <summary>つかんでいるタブを、指の下の位置へ移す。</summary>
    Private Sub DragTo(x As Integer)
        If _pressIndex < 0 OrElse _pressIndex >= _tabs.Count Then Return
        Dim target As Integer = TabStripLayout.MoveTarget(_widths, x - TabsLeft + _offset)
        If target < 0 OrElse target = _pressIndex Then Return
        Dim item As TabStripItem = _tabs(_pressIndex)
        Dim from As Integer = _pressIndex
        _tabs.RemoveAt(from)
        _tabs.Insert(target, item)
        If _selected = from Then
            _selected = target
        ElseIf from < _selected AndAlso target >= _selected Then
            _selected -= 1
        ElseIf from > _selected AndAlso target <= _selected Then
            _selected += 1
        End If
        _pressIndex = target
        _contextIndex = -1
        Relayout()
        RefreshHover()
        Invalidate()
        If IsHandleCreated Then AccessibilityNotifyClients(AccessibleEvents.Reorder, -1)
        RaiseEvent TabMoved(Me, New TabMovedEventArgs(from, target))
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        If _pressButton <> MouseButtons.None Then Return
        Dim index As Integer
        Dim hit As Part = HitTest(e.Location, index)
        If hit <> _hoverPart OrElse index <> _hoverIndex Then
            _hoverPart = hit
            _hoverIndex = index
            UpdateToolTip()
            Invalidate()
        End If
        _pressPart = hit
        _pressIndex = index
        _pressButton = e.Button
        _pressPoint = e.Location
        _dragging = False
        If e.Button = MouseButtons.Right Then _contextIndex = If(hit = Part.Tab OrElse hit = Part.Close, index, -1)
        If e.Button <> MouseButtons.Left Then Return
        Select Case hit
            Case Part.Tab
                ' タブはボタンを押したときに選ぶ（ブラウザと同じ。そのままドラッグで並べ替えられる）
                If index <> _selected Then RaiseEvent SelectRequested(Me, New TabStripEventArgs(index, e.Location))
            Case Part.ScrollLeft
                ScrollBy(-Unit(120))
            Case Part.ScrollRight
                ScrollBy(Unit(120))
        End Select
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        Dim index As Integer
        Dim hit As Part = HitTest(e.Location, index)
        Dim pressedPart As Part = _pressPart
        Dim pressedIndex As Integer = _pressIndex
        Dim pressedButton As MouseButtons = _pressButton
        Dim dragged As Boolean = _dragging
        _pressPart = Part.None
        _pressIndex = -1
        _pressButton = MouseButtons.None
        _dragging = False
        If dragged OrElse e.Button <> pressedButton Then Return
        Select Case e.Button
            Case MouseButtons.Left
                If hit = Part.Close AndAlso pressedPart = Part.Close AndAlso index = pressedIndex Then
                    RaiseEvent CloseRequested(Me, New TabStripEventArgs(index, e.Location))
                ElseIf hit = Part.NewTab AndAlso pressedPart = Part.NewTab Then
                    RaiseEvent NewTabRequested(Me, EventArgs.Empty)
                End If
            Case MouseButtons.Middle
                If (hit = Part.Tab OrElse hit = Part.Close) AndAlso index = pressedIndex AndAlso index >= 0 Then
                    RaiseEvent CloseRequested(Me, New TabStripEventArgs(index, e.Location))
                End If
        End Select
    End Sub

    Protected Overrides Sub OnMouseCaptureChanged(e As EventArgs)
        MyBase.OnMouseCaptureChanged(e)
        ' ボタンを離したのが届かなかった（ダイアログが出た・Alt+Tab など）。押している最中の操作をやめる
        If Not Capture Then CancelPress()
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        If _hoverPart = Part.None AndAlso _hoverIndex < 0 Then Return
        _hoverPart = Part.None
        _hoverIndex = -1
        UpdateToolTip()
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
        MyBase.OnMouseWheel(e)
        If _overflow Then ScrollBy(-Math.Sign(e.Delta) * Unit(120))
    End Sub

    Private Sub UpdateToolTip()
        Dim tip As String = Nothing
        Select Case _hoverPart
            Case Part.Tab, Part.Close
                If _hoverIndex >= 0 AndAlso _hoverIndex < _tabs.Count Then tip = If(_hoverPart = Part.Close, "タブを閉じる（Ctrl+W）", _tabs(_hoverIndex).ToolTipText)
            Case Part.NewTab
                tip = "新しいタブ（Ctrl+T）"
        End Select
        If String.Equals(tip, _toolTipText, StringComparison.Ordinal) Then Return
        _toolTipText = tip
        _toolTip.Hide(Me)
        _toolTip.SetToolTip(Me, tip)
    End Sub

    ' ---- 描く ----

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        g.Clear(BackColor)
        Dim baseline As Integer = Height - 1
        Using border As New Pen(SystemColors.ControlDark)
            g.DrawLine(border, 0, baseline, Width, baseline)
        End Using
        Dim clip As New Rectangle(TabsLeft, 0, Viewport, Height)
        Dim state As Drawing2D.GraphicsState = g.Save()
        g.SetClip(clip)
        For i As Integer = 0 To _tabs.Count - 1
            DrawTab(g, i)
        Next
        g.Restore(state)
        DrawButton(g, NewTabBounds(), Part.NewTab, True)
        If _overflow Then
            DrawButton(g, ArrowBounds(True), Part.ScrollLeft, _offset > 0)
            DrawButton(g, ArrowBounds(False), Part.ScrollRight, _offset < TabStripLayout.Total(_widths) - Viewport)
        End If
    End Sub

    Private Sub DrawTab(g As Graphics, index As Integer)
        Dim bounds As Rectangle = TabBounds(index)
        If bounds.Right < TabsLeft OrElse bounds.Left > TabsLeft + Viewport Then Return
        Dim selected As Boolean = index = _selected
        Dim hovered As Boolean = index = _hoverIndex AndAlso (_hoverPart = Part.Tab OrElse _hoverPart = Part.Close)
        If selected Then
            Using fill As New SolidBrush(SystemColors.Window)
                g.FillRectangle(fill, bounds.Left, bounds.Top, bounds.Width, bounds.Height)
            End Using
            Using border As New Pen(SystemColors.ControlDark)
                g.DrawLine(border, bounds.Left, bounds.Bottom, bounds.Left, bounds.Top)
                g.DrawLine(border, bounds.Left, bounds.Top, bounds.Right - 1, bounds.Top)
                g.DrawLine(border, bounds.Right - 1, bounds.Top, bounds.Right - 1, bounds.Bottom)
            End Using
        ElseIf hovered Then
            Using fill As New SolidBrush(SystemColors.ControlLight)
                g.FillRectangle(fill, bounds.Left + 1, bounds.Top + 1, bounds.Width - 2, bounds.Height - 2)
            End Using
        Else
            ' 選んでいないタブの区切り（右端の短い線）
            Using separator As New Pen(SystemColors.ControlDark)
                g.DrawLine(separator, bounds.Right - 1, bounds.Top + Unit(6), bounds.Right - 1, bounds.Bottom - Unit(6))
            End Using
        End If
        Dim close As Rectangle = CloseBounds(bounds)
        Dim textRight As Integer = If(ShowsClose(index), close.Left - Unit(4), bounds.Right - Unit(10))
        Dim textBounds As New Rectangle(bounds.Left + Unit(10), bounds.Top, Math.Max(0, textRight - bounds.Left - Unit(10)), bounds.Height)
        TextRenderer.DrawText(g, _tabs(index).Text, Font, textBounds, If(selected, SystemColors.WindowText, SystemColors.ControlText),
                              TextFormatFlags.PreserveGraphicsClipping Or TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine Or TextFormatFlags.VerticalCenter Or TextFormatFlags.Left Or TextFormatFlags.EndEllipsis)
        If ShowsClose(index) Then
            If _hoverPart = Part.Close AndAlso _hoverIndex = index Then
                Using fill As New SolidBrush(SystemColors.ControlLight)
                    g.FillRectangle(fill, close)
                End Using
            End If
            Using pen As New Pen(SystemColors.ControlText, Math.Max(1, Unit(1)))
                Dim inset As Integer = Unit(4)
                g.DrawLine(pen, close.Left + inset, close.Top + inset, close.Right - inset - 1, close.Bottom - inset - 1)
                g.DrawLine(pen, close.Right - inset - 1, close.Top + inset, close.Left + inset, close.Bottom - inset - 1)
            End Using
        End If
    End Sub

    Private Sub DrawButton(g As Graphics, bounds As Rectangle, kind As Part, enabled As Boolean)
        If _hoverPart = kind AndAlso enabled Then
            Using fill As New SolidBrush(SystemColors.ControlLight)
                g.FillRectangle(fill, bounds)
            End Using
        End If
        Dim color As Color = If(enabled, SystemColors.ControlText, SystemColors.GrayText)
        Dim cx As Integer = bounds.Left + bounds.Width \ 2
        Dim cy As Integer = bounds.Top + bounds.Height \ 2
        Dim half As Integer = Unit(5)
        Select Case kind
            Case Part.NewTab
                Using pen As New Pen(color, Math.Max(1, Unit(1)))
                    g.DrawLine(pen, cx - half, cy, cx + half, cy)
                    g.DrawLine(pen, cx, cy - half, cx, cy + half)
                End Using
            Case Part.ScrollLeft, Part.ScrollRight
                Dim direction As Integer = If(kind = Part.ScrollLeft, -1, 1)
                Using brush As New SolidBrush(color)
                    g.FillPolygon(brush, {New Point(cx + direction * Unit(3), cy), New Point(cx - direction * Unit(2), cy - Unit(5)), New Point(cx - direction * Unit(2), cy + Unit(5))})
                End Using
        End Select
    End Sub

    ' ---- 読み上げ（UI Automation） ----

    Protected Overrides Function CreateAccessibilityInstance() As AccessibleObject
        Return New TabStripBarAccessibleObject(Me)
    End Function

    ''' <summary>
    ''' 読み上げなどから、タブを選ぶ（クリックと同じく、持ち主に知らせる）。読み上げの呼び出しの中では働かせず、メッセージの順に回す（ほかのプロセスからの
    ''' 呼び出しの中で、フォーカスを動かしたり、表示を読み込んだりしないように）。
    ''' </summary>
    Private Sub RequestSelect(index As Integer)
        If Not IsHandleCreated OrElse index < 0 OrElse index >= _tabs.Count Then Return
        ' 回している間に閉じた・並べ替えたタブを取り違えないように、タブそのものを覚えて、後で位置を引き直す
        Dim item As TabStripItem = _tabs(index)
        BeginInvoke(New MethodInvoker(
            Sub()
                Dim current As Integer = _tabs.IndexOf(item)
                If current >= 0 AndAlso current <> _selected Then RaiseEvent SelectRequested(Me, New TabStripEventArgs(current, Point.Empty))
            End Sub))
    End Sub

    Private Sub RequestNewTab()
        If Not IsHandleCreated Then Return
        BeginInvoke(New MethodInvoker(Sub() RaiseEvent NewTabRequested(Me, EventArgs.Empty)))
    End Sub

    Private NotInheritable Class TabStripBarAccessibleObject
        Inherits ControlAccessibleObject

        Private ReadOnly _bar As TabStripBar

        Public Sub New(bar As TabStripBar)
            MyBase.New(bar)
            _bar = bar
        End Sub

        Public Overrides ReadOnly Property Role As AccessibleRole
            Get
                Return AccessibleRole.PageTabList
            End Get
        End Property

        Public Overrides Function GetChildCount() As Integer
            Return _bar._tabs.Count + 1
        End Function

        Public Overrides Function GetChild(index As Integer) As AccessibleObject
            If index >= 0 AndAlso index < _bar._tabs.Count Then Return New TabAccessibleObject(_bar, index, Me)
            If index = _bar._tabs.Count Then Return New NewTabAccessibleObject(_bar, Me)
            Return Nothing
        End Function

        Public Overrides Function GetSelected() As AccessibleObject
            Return If(_bar._selected >= 0, GetChild(_bar._selected), Nothing)
        End Function

        Public Overrides Function HitTest(x As Integer, y As Integer) As AccessibleObject
            Dim location As Point = _bar.PointToClient(New Point(x, y))
            Dim index As Integer
            Dim hit As Part = _bar.HitTest(location, index)
            If index >= 0 Then Return GetChild(index)
            If hit = Part.NewTab Then Return GetChild(_bar._tabs.Count)
            Return MyBase.HitTest(x, y)
        End Function

    End Class

    ''' <summary>帯の子（タブと新しいタブのボタン）の、前後の兄弟（読み上げでたどる）。</summary>
    Private Shared Function NavigateSibling(parent As AccessibleObject, index As Integer, direction As AccessibleNavigation) As AccessibleObject
        Select Case direction
            Case AccessibleNavigation.Next, AccessibleNavigation.Right
                Return If(index + 1 < parent.GetChildCount(), parent.GetChild(index + 1), Nothing)
            Case AccessibleNavigation.Previous, AccessibleNavigation.Left
                Return If(index > 0, parent.GetChild(index - 1), Nothing)
        End Select
        Return Nothing
    End Function

    Private NotInheritable Class TabAccessibleObject
        Inherits AccessibleObject

        Private ReadOnly _bar As TabStripBar
        Private ReadOnly _index As Integer
        Private ReadOnly _parent As AccessibleObject

        Public Sub New(bar As TabStripBar, index As Integer, parent As AccessibleObject)
            _bar = bar
            _index = index
            _parent = parent
        End Sub

        Public Overrides Property Name As String
            Get
                Return If(_index < _bar._tabs.Count, _bar._tabs(_index).Text, Nothing)
            End Get
            Set(value As String)
            End Set
        End Property

        Public Overrides ReadOnly Property Description As String
            Get
                Return If(_index < _bar._tabs.Count, _bar._tabs(_index).ToolTipText, Nothing)
            End Get
        End Property

        Public Overrides ReadOnly Property Role As AccessibleRole
            Get
                Return AccessibleRole.PageTab
            End Get
        End Property

        Public Overrides ReadOnly Property State As AccessibleStates
            Get
                Dim result As AccessibleStates = AccessibleStates.Selectable
                If _index = _bar._selected Then result = result Or AccessibleStates.Selected
                Dim bounds As Rectangle = _bar.TabBounds(_index)
                If bounds.Right <= _bar.TabsLeft OrElse bounds.Left >= _bar.TabsLeft + _bar.Viewport Then result = result Or AccessibleStates.Offscreen
                Return result
            End Get
        End Property

        Public Overrides ReadOnly Property Bounds As Rectangle
            Get
                Return _bar.RectangleToScreen(_bar.TabBounds(_index))
            End Get
        End Property

        Public Overrides ReadOnly Property Parent As AccessibleObject
            Get
                Return _parent
            End Get
        End Property

        Public Overrides ReadOnly Property DefaultAction As String
            Get
                Return "切り替え"
            End Get
        End Property

        Public Overrides Sub DoDefaultAction()
            _bar.RequestSelect(_index)
        End Sub

        Public Overrides Sub [Select](flags As AccessibleSelection)
            If (flags And (AccessibleSelection.TakeSelection Or AccessibleSelection.AddSelection)) <> 0 Then _bar.RequestSelect(_index)
        End Sub

        Public Overrides Function Navigate(direction As AccessibleNavigation) As AccessibleObject
            Return NavigateSibling(_parent, _index, direction)
        End Function

    End Class

    Private NotInheritable Class NewTabAccessibleObject
        Inherits AccessibleObject

        Private ReadOnly _bar As TabStripBar
        Private ReadOnly _parent As AccessibleObject

        Public Sub New(bar As TabStripBar, parent As AccessibleObject)
            _bar = bar
            _parent = parent
        End Sub

        Public Overrides Property Name As String
            Get
                Return "新しいタブ"
            End Get
            Set(value As String)
            End Set
        End Property

        Public Overrides ReadOnly Property Role As AccessibleRole
            Get
                Return AccessibleRole.PushButton
            End Get
        End Property

        Public Overrides ReadOnly Property Bounds As Rectangle
            Get
                Return _bar.RectangleToScreen(_bar.NewTabBounds())
            End Get
        End Property

        Public Overrides ReadOnly Property Parent As AccessibleObject
            Get
                Return _parent
            End Get
        End Property

        Public Overrides ReadOnly Property DefaultAction As String
            Get
                Return "押す"
            End Get
        End Property

        Public Overrides Sub DoDefaultAction()
            _bar.RequestNewTab()
        End Sub

        Public Overrides Function Navigate(direction As AccessibleNavigation) As AccessibleObject
            Return NavigateSibling(_parent, _bar._tabs.Count, direction)
        End Function

    End Class

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then _toolTip.Dispose()
        MyBase.Dispose(disposing)
    End Sub

End Class
