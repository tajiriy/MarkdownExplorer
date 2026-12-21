Imports System.Runtime.InteropServices

Namespace Platform

    ''' <summary>
    ''' TreeView の項目を 2 段の高さにして、2 段目を描き足す（サイドバーのドライブ・共有の使用量の棒と空き。03 §4。04 §3。M4-261）。高さは
    ''' <c>TVM_SETITEMW</c> の <c>iIntegral</c>（<see cref="SetRows"/>）で決める。描き足しは、WinForms がツリーへ反射した <c>NM_CUSTOMDRAW</c> を、ツリーの
    ''' 窓プロシージャに差し込んで受け、項目の <c>CDDS_ITEMPREPAINT</c> の答えに <c>CDRF_NOTIFYPOSTPAINT</c> を足し、<c>CDDS_ITEMPOSTPAINT</c> で 2 段目の
    ''' 範囲を渡して描かせる（OS はアイコン・名前・開閉の印を 1 段目に、選択・ホバーの色を 2 段の高さに描く。2026-12-21 に確かめた）。ハンドルを作り直したら
    ''' 差し込み直す（<c>iIntegral</c> は項目を作り直すと消えるので、呼び出し側が当て直す）。UI スレッドで使う。
    ''' </summary>
    Friend NotInheritable Class TreeSecondRow
        Inherits NativeWindow
        Implements IDisposable

        Private Const WM_REFLECT_NOTIFY As Integer = &H2000 + &H4E
        Private Const NM_CUSTOMDRAW As Integer = -12
        Private Const CDDS_ITEMPREPAINT As Integer = &H10001
        Private Const CDDS_ITEMPOSTPAINT As Integer = &H10002
        Private Const CDRF_NOTIFYPOSTPAINT As Integer = &H10
        Private Const TVM_SETITEMW As Integer = &H1100 + 63
        Private Const TVIF_HANDLE As Integer = &H10
        Private Const TVIF_INTEGRAL As Integer = &H80

        <StructLayout(LayoutKind.Sequential)>
        Private Structure NMHDR
            Public hwndFrom As IntPtr
            Public idFrom As IntPtr
            Public code As Integer
        End Structure

        <StructLayout(LayoutKind.Sequential)>
        Private Structure RECT
            Public left As Integer
            Public top As Integer
            Public right As Integer
            Public bottom As Integer
        End Structure

        <StructLayout(LayoutKind.Sequential)>
        Private Structure NMCUSTOMDRAW
            Public hdr As NMHDR
            Public dwDrawStage As Integer
            Public hdc As IntPtr
            Public rc As RECT
            Public dwItemSpec As IntPtr
            Public uItemState As Integer
            Public lItemlParam As IntPtr
        End Structure

        <StructLayout(LayoutKind.Sequential)>
        Private Structure TVITEMEX
            Public mask As Integer
            Public hItem As IntPtr
            Public state As Integer
            Public stateMask As Integer
            Public pszText As IntPtr
            Public cchTextMax As Integer
            Public iImage As Integer
            Public iSelectedImage As Integer
            Public cChildren As Integer
            Public lParam As IntPtr
            Public iIntegral As Integer
            Public uStateEx As Integer
            Public hwnd As IntPtr
            Public iExpandedImage As Integer
            Public iReserved As Integer
        End Structure

        <DllImport("user32.dll", EntryPoint:="SendMessageW", ExactSpelling:=True)>
        Private Shared Function SendMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, ByRef lParam As TVITEMEX) As IntPtr
        End Function

        <DllImport("gdi32.dll", ExactSpelling:=True)>
        Private Shared Function SaveDC(hdc As IntPtr) As Integer
        End Function

        <DllImport("gdi32.dll", ExactSpelling:=True)>
        Private Shared Function RestoreDC(hdc As IntPtr, nSavedDC As Integer) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        Private ReadOnly _tree As TreeView
        Private ReadOnly _paint As Action(Of TreeNode, Graphics, Rectangle)
        Private ReadOnly _failed As Action(Of Exception)
        Private _disposed As Boolean

        ''' <summary>
        ''' tree に差し込む。paint は、2 段にした項目の 2 段目を描く（項目・描く先・2 段目の範囲〔ツリーの座標。行の幅いっぱい〕）。描き足しの途中の例外
        ''' （paint のものも）は、窓プロシージャから外へ出さず、failed に渡す（記録は呼び出し側。描くたびに起きうるので、間引いて記録する）。
        ''' </summary>
        Friend Sub New(tree As TreeView, paint As Action(Of TreeNode, Graphics, Rectangle), failed As Action(Of Exception))
            If tree Is Nothing Then Throw New ArgumentNullException(NameOf(tree))
            If paint Is Nothing Then Throw New ArgumentNullException(NameOf(paint))
            If failed Is Nothing Then Throw New ArgumentNullException(NameOf(failed))
            _tree = tree
            _paint = paint
            _failed = failed
            AddHandler _tree.HandleCreated, AddressOf Tree_HandleCreated
            AddHandler _tree.HandleDestroyed, AddressOf Tree_HandleDestroyed
            If _tree.IsHandleCreated Then AssignHandle(_tree.Handle)
        End Sub

        ''' <summary>tree の node の高さを rows 段にする（1 で元に戻す）。ハンドルを作った後に呼ぶ。node は tree の項目にする。</summary>
        Friend Shared Sub SetRows(tree As TreeView, node As TreeNode, rows As Integer)
            If tree Is Nothing OrElse Not tree.IsHandleCreated OrElse node Is Nothing OrElse node.TreeView IsNot tree Then Return
            Dim item As New TVITEMEX With {.mask = TVIF_HANDLE Or TVIF_INTEGRAL, .hItem = node.Handle, .iIntegral = Math.Max(1, rows)}
            SendMessage(tree.Handle, TVM_SETITEMW, IntPtr.Zero, item)
        End Sub

        Private Sub Tree_HandleCreated(sender As Object, e As EventArgs)
            If Not _disposed AndAlso Handle = IntPtr.Zero Then AssignHandle(_tree.Handle)
        End Sub

        Private Sub Tree_HandleDestroyed(sender As Object, e As EventArgs)
            ReleaseHandle()
        End Sub

        Protected Overrides Sub WndProc(ByRef m As Message)
            If m.Msg <> WM_REFLECT_NOTIFY OrElse m.LParam = IntPtr.Zero Then
                MyBase.WndProc(m)
                Return
            End If
            Dim draw As NMCUSTOMDRAW
            Dim customDraw As Boolean = False
            Try
                customDraw = Marshal.PtrToStructure(Of NMHDR)(m.LParam).code = NM_CUSTOMDRAW
                If customDraw Then draw = Marshal.PtrToStructure(Of NMCUSTOMDRAW)(m.LParam)
            Catch ex As Exception
                customDraw = False
                _failed.Invoke(ex)
            End Try
            ' 色などは今までどおり WinForms が決める
            MyBase.WndProc(m)
            If Not customDraw Then Return
            Try
                If draw.dwDrawStage = CDDS_ITEMPREPAINT Then
                    ' 2 段の項目だけ、描き終えたら知らせる印を WinForms の答えに足す
                    If IsTwoRows(draw) Then m.Result = New IntPtr(m.Result.ToInt64() Or CDRF_NOTIFYPOSTPAINT)
                ElseIf draw.dwDrawStage = CDDS_ITEMPOSTPAINT Then
                    PaintSecondRow(draw)
                End If
            Catch ex As Exception
                ' 窓プロシージャの外へ出すと、描くたびにエラーの窓になる。呼び出し側が記録する
                _failed.Invoke(ex)
            End Try
        End Sub

        ''' <summary>draw の項目が 2 段以上の高さか。</summary>
        Private Function IsTwoRows(draw As NMCUSTOMDRAW) As Boolean
            Dim rowHeight As Integer = _tree.ItemHeight
            Return rowHeight > 0 AndAlso draw.rc.bottom - draw.rc.top >= rowHeight * 2
        End Function

        ''' <summary>2 段の項目なら、OS が描き終えた後に 2 段目を描かせる（1 段の項目では何もしない）。</summary>
        Private Sub PaintSecondRow(draw As NMCUSTOMDRAW)
            Dim rowHeight As Integer = _tree.ItemHeight
            If draw.hdc = IntPtr.Zero OrElse Not IsTwoRows(draw) Then Return
            Dim node As TreeNode = TreeNode.FromHandle(_tree, draw.dwItemSpec)
            If node Is Nothing Then Return
            Dim row As Rectangle = Rectangle.FromLTRB(draw.rc.left, draw.rc.top + rowHeight, draw.rc.right, draw.rc.top + rowHeight * 2)
            ' GDI+ が変えた描く先の状態を、OS の続きの描画に残さない
            Dim saved As Integer = SaveDC(draw.hdc)
            Try
                Using g As Graphics = Graphics.FromHdc(draw.hdc)
                    _paint.Invoke(node, g, row)
                End Using
            Finally
                If saved <> 0 Then RestoreDC(draw.hdc, saved)
            End Try
        End Sub

        ''' <summary>差し込みを外す（ウィンドウを閉じたとき）。</summary>
        Public Sub Dispose() Implements IDisposable.Dispose
            If _disposed Then Return
            _disposed = True
            RemoveHandler _tree.HandleCreated, AddressOf Tree_HandleCreated
            RemoveHandler _tree.HandleDestroyed, AddressOf Tree_HandleDestroyed
            ReleaseHandle()
        End Sub

    End Class

End Namespace
