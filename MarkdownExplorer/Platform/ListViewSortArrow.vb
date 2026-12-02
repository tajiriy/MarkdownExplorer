Imports System.Runtime.InteropServices

Namespace Platform

    ''' <summary>
    ''' 一覧（詳細表示）の列見出しに、並べ替えの矢印を出す（M1-13）。WinForms の ListView には矢印を出す方法がないので、
    ''' 見出しのコントロールに HDF_SORTUP・HDF_SORTDOWN を直接設定する。一覧のハンドルを作り直したときは、もう一度呼ぶ。
    ''' </summary>
    Friend NotInheritable Class ListViewSortArrow

        Private Sub New()
        End Sub

        <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode)>
        Private Structure HDITEM
            Public mask As UInteger
            Public cxy As Integer
            Public pszText As IntPtr
            Public hbm As IntPtr
            Public cchTextMax As Integer
            Public fmt As Integer
            Public lParam As IntPtr
            Public iImage As Integer
            Public iOrder As Integer
            Public type As UInteger
            Public pvFilter As IntPtr
            Public state As UInteger
        End Structure

        Private Const LVM_GETHEADER As Integer = &H101F
        Private Const HDM_GETITEMW As Integer = &H120B
        Private Const HDM_SETITEMW As Integer = &H120C
        Private Const HDI_FORMAT As UInteger = &H4UI
        Private Const HDF_SORTDOWN As Integer = &H200
        Private Const HDF_SORTUP As Integer = &H400

        <DllImport("user32.dll", EntryPoint:="SendMessageW", ExactSpelling:=True)>
        Private Shared Function SendMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As IntPtr) As IntPtr
        End Function

        <DllImport("user32.dll", EntryPoint:="SendMessageW", ExactSpelling:=True)>
        Private Shared Function SendMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, ByRef lParam As HDITEM) As IntPtr
        End Function

        ''' <summary>column の見出しにだけ矢印を出し、ほかの見出しの矢印を消す。descending なら下向き。</summary>
        Friend Shared Sub Apply(list As ListView, column As ColumnHeader, descending As Boolean)
            If Not list.IsHandleCreated Then Return
            Dim header As IntPtr = SendMessage(list.Handle, LVM_GETHEADER, IntPtr.Zero, IntPtr.Zero)
            If header = IntPtr.Zero Then Return
            For Each current As ColumnHeader In list.Columns
                Dim item As New HDITEM With {.mask = HDI_FORMAT}
                If SendMessage(header, HDM_GETITEMW, New IntPtr(current.Index), item) = IntPtr.Zero Then Continue For
                item.fmt = item.fmt And Not (HDF_SORTUP Or HDF_SORTDOWN)
                If current Is column Then item.fmt = item.fmt Or If(descending, HDF_SORTDOWN, HDF_SORTUP)
                SendMessage(header, HDM_SETITEMW, New IntPtr(current.Index), item)
            Next
        End Sub

    End Class

End Namespace
