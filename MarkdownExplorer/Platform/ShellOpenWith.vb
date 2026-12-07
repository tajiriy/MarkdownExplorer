Imports System.Runtime.InteropServices

Namespace Platform

    ''' <summary>
    ''' OS の「プログラムから開く」の画面（<c>SHOpenWithDialog</c>。右クリックのアプリのメニューの「プログラムから開く」。02 §5.5。M4-70）。OS 標準の
    ''' 右クリックメニューを作らずに出せる。モーダルの画面なので、UI スレッドで持ち主のウィンドウを渡して呼ぶ。シェル API なので、パスに <c>\\?\</c> を付けない。
    ''' </summary>
    Friend NotInheritable Class ShellOpenWith

        Private Sub New()
        End Sub

        ''' <summary>
        ''' path（ファイル）の「プログラムから開く」の画面を出し、選んだアプリで開く。開いたら True、利用者が取り消したら False。ほかの失敗は例外
        ''' （HRESULT による型）。
        ''' </summary>
        Friend Shared Function Show(owner As IntPtr, path As String) As Boolean
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            ' 登録の扱い（OAIF_ALLOW_REGISTRATION）は Windows 10 以降では無視される（文書による）が、標準エクスプローラに合わせて渡す
            Dim info As New OPENASINFO With {.pcszFile = path, .pcszClass = Nothing, .oaifInFlags = OAIF_ALLOW_REGISTRATION Or OAIF_EXEC}
            Dim hr As Integer = SHOpenWithDialog(owner, info)
            If hr = HRESULT_CANCELLED Then Return False
            Marshal.ThrowExceptionForHR(hr)
            Return True
        End Function

        Private Const OAIF_ALLOW_REGISTRATION As Integer = &H1
        Private Const OAIF_EXEC As Integer = &H4

        ''' <summary>HRESULT_FROM_WIN32(ERROR_CANCELLED)（利用者が画面を閉じた）。</summary>
        Private Const HRESULT_CANCELLED As Integer = &H800704C7

        <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode)>
        Private Structure OPENASINFO
            <MarshalAs(UnmanagedType.LPWStr)> Public pcszFile As String
            <MarshalAs(UnmanagedType.LPWStr)> Public pcszClass As String
            Public oaifInFlags As Integer
        End Structure

        <DllImport("shell32.dll", CharSet:=CharSet.Unicode, ExactSpelling:=True)>
        Private Shared Function SHOpenWithDialog(hwndParent As IntPtr, ByRef poainfo As OPENASINFO) As Integer
        End Function

    End Class

End Namespace
