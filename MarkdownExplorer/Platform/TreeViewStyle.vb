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
        Private Const TVM_SELECTITEM As Integer = &H1100 + 11
        Private Const TVGN_DROPHILITE As Integer = &H8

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
        ''' tree の node を、ドラッグを落とす先として強調する（OS 標準のドロップ先の見た目。<c>TVGN_DROPHILITE</c>。02 §4.2。M4-99）。node が Nothing なら
        ''' 消す。選んでいる項目は変えない。node は tree の項目にする。ハンドルを作った後に呼ぶ。
        ''' </summary>
        Friend Shared Sub SetDropHighlight(tree As TreeView, node As TreeNode)
            If tree Is Nothing OrElse Not tree.IsHandleCreated Then Return
            Dim item As IntPtr = If(node Is Nothing OrElse node.TreeView IsNot tree, IntPtr.Zero, node.Handle)
            SendMessage(tree.Handle, TVM_SELECTITEM, New IntPtr(TVGN_DROPHILITE), item)
        End Sub

        Private Const TVM_GETTOOLTIPS As Integer = &H1100 + 25
        Private Const TTM_POP As Integer = &H400 + 28

        <DllImport("user32.dll", ExactSpelling:=True)>
        Private Shared Function IsWindowVisible(hWnd As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        ''' <summary>tree が持つヒントの窓（項目のヒント。<c>ShowNodeToolTips</c>）。ハンドルがない・ヒントの窓がないときは <c>IntPtr.Zero</c>。</summary>
        Private Shared Function ToolTipWindow(tree As TreeView) As IntPtr
            If tree Is Nothing OrElse tree.IsDisposed OrElse Not tree.IsHandleCreated Then Return IntPtr.Zero
            Return SendMessage(tree.Handle, TVM_GETTOOLTIPS, IntPtr.Zero, IntPtr.Zero)
        End Function

        ''' <summary>
        ''' tree の項目のヒントを出していれば消す（<c>TTM_POP</c>。消えずに残ることがあるため。M4-225）。マウスがほかの項目へ移れば、また出る。
        ''' </summary>
        Friend Shared Sub HideToolTip(tree As TreeView)
            Dim tip As IntPtr = ToolTipWindow(tree)
            If tip <> IntPtr.Zero AndAlso IsWindowVisible(tip) Then SendMessage(tip, TTM_POP, IntPtr.Zero, IntPtr.Zero)
        End Sub

    End Class

End Namespace
