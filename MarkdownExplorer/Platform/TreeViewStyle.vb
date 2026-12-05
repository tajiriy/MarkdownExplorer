Imports System.Runtime.InteropServices

Namespace Platform

    ''' <summary>
    ''' TreeView の見た目を標準エクスプローラにそろえる（03 §4、04 §3、M4-08・M4-09）。選択・ホバーを Explorer のテーマ（<c>SetWindowTheme</c>）にし、
    ''' ちらつきを抑える（<c>TVS_EX_DOUBLEBUFFER</c>）。字下げなどは呼び出し側が DPI に合わせて決める。
    ''' </summary>
    Friend NotInheritable Class TreeViewStyle

        Private Sub New()
        End Sub

        Private Const TVM_SETEXTENDEDSTYLE As Integer = &H1100 + 44
        Private Const TVS_EX_DOUBLEBUFFER As Integer = &H4
        Private Const TVM_SETITEMHEIGHT As Integer = &H1100 + 27
        Private Const TVM_GETITEMHEIGHT As Integer = &H1100 + 28

        <DllImport("uxtheme.dll", CharSet:=CharSet.Unicode)>
        Private Shared Function SetWindowTheme(hWnd As IntPtr, subAppName As String, subIdList As String) As Integer
        End Function

        <DllImport("user32.dll", EntryPoint:="SendMessageW", ExactSpelling:=True)>
        Private Shared Function SendMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As IntPtr) As IntPtr
        End Function

        ''' <summary>tree に Explorer のテーマを当てる。ハンドルを作った後に呼ぶ（作り直したときも呼ぶので、HandleCreated から呼ぶ）。</summary>
        Friend Shared Sub Apply(tree As TreeView)
            If tree Is Nothing OrElse Not tree.IsHandleCreated Then Return
            SetWindowTheme(tree.Handle, "Explorer", Nothing)
            SendMessage(tree.Handle, TVM_SETEXTENDEDSTYLE, New IntPtr(TVS_EX_DOUBLEBUFFER), New IntPtr(TVS_EX_DOUBLEBUFFER))
        End Sub

        ''' <summary>
        ''' tree の行の高さを、OS の既定の高さ（フォントとアイコンから決まる高さ）に extra（px）を足した高さにする（行の間を少し空ける。03 §4。M4-34）。
        ''' 既定に戻してから測るので、フォント・DPI が変わったら呼び直せばよい。高さは偶数にそろえる（奇数は OS が切り捨てるため）。ハンドルを作った後に呼ぶ。
        ''' </summary>
        Friend Shared Sub SetRowSpacing(tree As TreeView, extra As Integer)
            If tree Is Nothing OrElse Not tree.IsHandleCreated Then Return
            SendMessage(tree.Handle, TVM_SETITEMHEIGHT, New IntPtr(-1), IntPtr.Zero)
            Dim height As Integer = CInt(SendMessage(tree.Handle, TVM_GETITEMHEIGHT, IntPtr.Zero, IntPtr.Zero)) + Math.Max(0, extra)
            If height Mod 2 <> 0 Then height += 1
            ' WinForms が覚えている高さも合わせる（ハンドルを作り直したときに当て直すため）。同じ値なら WinForms は送らないので、自分でも送る
            tree.ItemHeight = height
            SendMessage(tree.Handle, TVM_SETITEMHEIGHT, New IntPtr(height), IntPtr.Zero)
        End Sub

        ''' <summary>
        ''' 開閉の矢印（▸ 閉じている／▾ 開いている）を size の大きさに描く（サイドバーの見出しの画像。03 §4、M4-08）。線の色は、標準エクスプローラの
        ''' 矢印に近い灰色。
        ''' </summary>
        Friend Shared Function DrawChevron(size As Size, expanded As Boolean) As Bitmap
            Dim image As New Bitmap(size.Width, size.Height)
            Using graphics As Graphics = Graphics.FromImage(image)
                graphics.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias
                graphics.Clear(Color.Transparent)
                Dim w As Single = size.Width
                Dim h As Single = size.Height
                Dim points As PointF() = If(expanded,
                                            {New PointF(w * 0.3F, h * 0.4F), New PointF(w * 0.5F, h * 0.6F), New PointF(w * 0.7F, h * 0.4F)},
                                            {New PointF(w * 0.4F, h * 0.3F), New PointF(w * 0.6F, h * 0.5F), New PointF(w * 0.4F, h * 0.7F)})
                Using pen As New Pen(Color.FromArgb(&HFF, &H60, &H60, &H60), Math.Max(1.0F, w / 12.0F)) With {.LineJoin = Drawing2D.LineJoin.Round,
                                                                                                    .StartCap = Drawing2D.LineCap.Round, .EndCap = Drawing2D.LineCap.Round}
                    graphics.DrawLines(pen, points)
                End Using
            End Using
            Return image
        End Function

    End Class

End Namespace
