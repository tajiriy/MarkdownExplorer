Imports System.Runtime.InteropServices

''' <summary>
''' 窓を作るときの、DPI の変化に備える手当て（04 §1。M4-370・M4-371）。WinForms は、窓を作ったときのシステムの DPI（主のモニターの拡大率）を覚え、
''' 窓が別のモニターへ移ったときの OS の知らせ（<c>WM_DPICHANGED</c>）で、大きさとフォントを合わせる。次の 2 つは、この仕組みに乗らない。
''' ・窓を最初から拡大率の違うモニターに作ったとき（マウスのあるモニターに出る設定の窓、そのモニターで起動した直後など）は、OS が知らせを送らないので、
'''   WinForms は作ったときの DPI の大きさのまま出す。<see cref="MoveToSystemDpiMonitor"/> で、ハンドルを作った直後に主のモニターへ置いておけば、
'''   後で目的のモニターへ移すときに、OS の本物の知らせで WinForms が合わせる。
''' ・まだ表示していないページ・タブ・隠した部品は、ハンドル（ウィンドウ）がないと知らせを受けず、DPI が変わった後に出すと、作ったときの DPI の大きさ
'''   （フォントも）のままで出る。<see cref="EnsureCreated"/> で、先にハンドルを作っておく。
''' </summary>
Friend NotInheritable Class DpiHandles

    Private Sub New()
    End Sub

    <DllImport("user32.dll", ExactSpelling:=True)>
    Private Shared Function GetDpiForWindow(hwnd As IntPtr) As UInteger
    End Function

    ''' <summary>root とその子孫のうち、ハンドルのないものにハンドルを作る（見えなくてもよい）。UI スレッドで呼ぶ。</summary>
    Friend Shared Sub EnsureCreated(root As Control)
        If root Is Nothing OrElse root.IsDisposed Then Return
        If Not root.IsHandleCreated Then
            Dim unused As IntPtr = root.Handle
        End If
        For Each child As Control In root.Controls
            EnsureCreated(child)
        Next
    End Sub

    ''' <summary>
    ''' form の窓が、WinForms が覚えている DPI（<c>DeviceDpi</c>。作ったときのシステムの DPI）と違う DPI のモニターに作られていたら、主のモニター（システムの
    ''' DPI のモニター）の左上へ移す。フォームの <c>HandleCreated</c> で呼ぶ（子のハンドルを作る前に移すので、子も同じ DPI で作られる）。この後で窓の位置を
    ''' 決める（目的のモニターへ移す）と、OS が DPI の変化を知らせ、WinForms が大きさとフォントを合わせる。窓の大きさは移すときに変わりうるので、位置と
    ''' 大きさを決め直す前提（表示する前に、フォームの <c>Load</c> や <c>StartPosition</c> で決まる）。同じなら何もしない。
    ''' </summary>
    Friend Shared Sub MoveToSystemDpiMonitor(form As Form)
        If form Is Nothing OrElse form.IsDisposed OrElse Not form.IsHandleCreated Then Return
        Dim actual As Integer = CInt(GetDpiForWindow(form.Handle))
        If actual <= 0 OrElse actual = form.DeviceDpi Then Return
        Dim primary As Screen = Screen.PrimaryScreen
        If primary Is Nothing Then Return
        form.Location = primary.WorkingArea.Location
    End Sub

    ''' <summary>
    ''' container の子の配置（位置と大きさ）を、fromDpi での配置から toDpi での配置へ、倍率を掛けて直す（<c>Control.Scale</c>）。自分で自動拡大（<c>AutoScaleMode</c>）を持つ
    ''' ユーザーコントロールは、WinForms の DPI の変化の処理が中身を拡大しないので、その入れ物を拡大・縮小するときに使う。フォントは触らない。
    ''' </summary>
    Friend Shared Sub ScaleLayout(container As Control, fromDpi As Integer, toDpi As Integer)
        If container Is Nothing OrElse fromDpi <= 0 OrElse toDpi <= 0 OrElse fromDpi = toDpi Then Return
        Dim ratio As Single = CSng(toDpi) / fromDpi
        container.SuspendLayout()
        Try
            For Each child As Control In container.Controls
                child.Scale(New SizeF(ratio, ratio))
            Next
        Finally
            container.ResumeLayout(True)
        End Try
    End Sub

End Class
