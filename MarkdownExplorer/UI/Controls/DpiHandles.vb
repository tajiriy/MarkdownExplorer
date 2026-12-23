Imports System.Runtime.InteropServices

''' <summary>
''' 窓を作るときの、DPI の変化に備える手当て（04 §1。M4-370・M4-371）。WinForms は、窓を作ったときのシステムの DPI（主のモニターの拡大率）を覚え、
''' 窓が別のモニターへ移ったときの OS の知らせ（<c>WM_DPICHANGED</c>）で、大きさとフォントを合わせる。窓を最初から拡大率の違うモニターに作ったとき
''' （マウスのあるモニターに出る設定の窓、そのモニターでの起動の直後、保存した位置へ出す前に動かしたときなど）は、OS が知らせを送らないので、
''' WinForms は作ったときの DPI の大きさのまま出す。<see cref="SyncToMonitor"/> で、同じ知らせを自分で送って、OS の本物の知らせと同じ道で合わせる。
''' </summary>
Friend NotInheritable Class DpiHandles

    Private Sub New()
    End Sub

    <StructLayout(LayoutKind.Sequential)>
    Private Structure NativeRect
        Public Left As Integer
        Public Top As Integer
        Public Right As Integer
        Public Bottom As Integer
    End Structure

    <DllImport("user32.dll", ExactSpelling:=True)>
    Private Shared Function GetDpiForWindow(hwnd As IntPtr) As UInteger
    End Function

    <DllImport("user32.dll", EntryPoint:="SendMessageW", ExactSpelling:=True)>
    Private Shared Function SendMessage(hwnd As IntPtr, msg As Integer, wParam As IntPtr, ByRef lParam As NativeRect) As IntPtr
    End Function

    <DllImport("user32.dll", EntryPoint:="SendMessageW", ExactSpelling:=True)>
    Private Shared Function SendMessageNoData(hwnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As IntPtr) As IntPtr
    End Function

    Private Const WM_DPICHANGED As Integer = &H2E0
    Private Const WM_DPICHANGED_BEFOREPARENT As Integer = &H2E2
    Private Const WM_DPICHANGED_AFTERPARENT As Integer = &H2E3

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
    ''' form の窓のあるモニターの DPI（<c>GetDpiForWindow</c>）が、WinForms が覚えている DPI（<c>DeviceDpi</c>）と違えば、OS が窓をモニターの間で動かしたときに送る
    ''' 知らせ（<c>WM_DPICHANGED</c>）を自分で送り、WinForms に拡大し直させる（フォームの <c>DpiChanged</c> も起きる）。窓は動かさない。知らせの「勧める
    ''' 位置と大きさ」は、keepBounds が True なら今の位置と大きさのまま（保存した位置と大きさを入れた直後）、False なら今の窓の中心を保ち、幅と高さを
    ''' 新しい DPI ÷ 今の <c>DeviceDpi</c> 倍にしたもの（作ったときの DPI の大きさのままの窓）。窓の位置を決め終えた後（フォームの <c>Load</c> など）に、UI スレッドで呼ぶ。
    ''' 送ったら True。ハンドルがない・DPI を取れない・同じとき（主のモニターは、ここで必ず戻る）は何もせず False。まだ開いていないページ・タブ・隠した部品も
    ''' 知らせを受けるように、送る前にハンドルを作る（ハンドルのない子は、知らせでフォントが変わらない）。
    ''' </summary>
    Friend Shared Function SyncToMonitor(form As Form, keepBounds As Boolean) As Boolean
        If form Is Nothing OrElse form.IsDisposed OrElse Not form.IsHandleCreated Then Return False
        Dim actual As Integer
        Try
            actual = CInt(GetDpiForWindow(form.Handle))
        Catch ex As EntryPointNotFoundException
            Return False
        End Try
        If Not NeedsSync(form.DeviceDpi, actual) Then Return False
        EnsureCreated(form)
        Dim bounds As Rectangle = form.Bounds
        If Not keepBounds Then bounds = ScaledAroundCenter(bounds, form.DeviceDpi, actual)
        Dim suggested As New NativeRect With {.Left = bounds.Left, .Top = bounds.Top, .Right = bounds.Right, .Bottom = bounds.Bottom}
        ' 自分でフォントを持つ子（親と別のフォントの物。デザイナで指定したもの）の、知らせの前のフォント。窓を作ったモニターの DPI で作られた子は、WinForms が
        ' 知らせでフォントを替えないので、替わらなかったものは後で自分で拡大する
        Dim knownDpi As Integer = form.DeviceDpi
        Dim ownFonts As New List(Of KeyValuePair(Of Control, Font))()
        CollectOwnFonts(form, ownFonts)
        ' OS は、窓へ知らせる前に子の窓へ BEFOREPARENT、後に AFTERPARENT を送る（子のコントロールの OnDpiChangedBeforeParent・AfterParent。自前の部品が使う）
        Dim children As New List(Of Control)()
        CollectHandled(form, children)
        For Each child As Control In children
            SendMessageNoData(child.Handle, WM_DPICHANGED_BEFOREPARENT, IntPtr.Zero, IntPtr.Zero)
        Next
        ' wParam は、下位・上位のワードに横・縦の DPI（同じ値）。lParam は、OS が勧める窓の位置と大きさ
        SendMessage(form.Handle, WM_DPICHANGED, New IntPtr((actual << 16) Or actual), suggested)
        For Each child As Control In children
            If Not child.IsDisposed Then SendMessageNoData(child.Handle, WM_DPICHANGED_AFTERPARENT, IntPtr.Zero, IntPtr.Zero)
        Next
        Dim ratio As Single = CSng(actual) / knownDpi
        For Each pair As KeyValuePair(Of Control, Font) In ownFonts
            If ReferenceEquals(pair.Key.Font, pair.Value) Then
                Dim old As Font = pair.Value
                pair.Key.Font = New Font(old.FontFamily, old.Size * ratio, old.Style, old.Unit, old.GdiCharSet)
            End If
        Next
        Return True
    End Function

    ''' <summary>parent の子孫のうち、ハンドルのあるものを、親が先になる順に集める。</summary>
    Private Shared Sub CollectHandled(parent As Control, result As List(Of Control))
        For Each child As Control In parent.Controls
            If child.IsHandleCreated Then result.Add(child)
            CollectHandled(child, result)
        Next
    End Sub

    ''' <summary>parent の子孫のうち、親と別のフォントを持つもの（親が先になる順）を、そのフォントと組で集める。</summary>
    Private Shared Sub CollectOwnFonts(parent As Control, result As List(Of KeyValuePair(Of Control, Font)))
        For Each child As Control In parent.Controls
            ' ToolStrip（ツールバー・ステータスバー）は、WinForms が項目のフォントも含めて自分で拡大するので、除く
            If Not ReferenceEquals(child.Font, parent.Font) AndAlso Not TypeOf child Is ToolStrip Then result.Add(New KeyValuePair(Of Control, Font)(child, child.Font))
            CollectOwnFonts(child, result)
        Next
    End Sub

    ''' <summary>フォームが思っている DPI と窓の DPI が違い、合わせ直しが要るか（窓の DPI を取れなかった 0 以下は、要らない）。</summary>
    Friend Shared Function NeedsSync(formDpi As Integer, windowDpi As Integer) As Boolean
        Return windowDpi > 0 AndAlso formDpi > 0 AndAlso windowDpi <> formDpi
    End Function

    ''' <summary>bounds の中心を保ち、幅と高さを newDpi ÷ oldDpi 倍にする。</summary>
    Private Shared Function ScaledAroundCenter(bounds As Rectangle, oldDpi As Integer, newDpi As Integer) As Rectangle
        Dim width As Integer = CInt(Math.Round(bounds.Width * CDbl(newDpi) / oldDpi))
        Dim height As Integer = CInt(Math.Round(bounds.Height * CDbl(newDpi) / oldDpi))
        Return New Rectangle(bounds.Left + (bounds.Width - width) \ 2, bounds.Top + (bounds.Height - height) \ 2, width, height)
    End Function

    ''' <summary>
    ''' container の子の配置（位置と大きさ）を、fromDpi での配置から toDpi での配置へ、倍率を掛けて直す（<c>Control.Scale</c>）。自分で自動拡大（<c>AutoScaleMode</c>）を持つ
    ''' ユーザーコントロールは、WinForms の DPI の変化の処理が中身を拡大しないので、その入れ物を拡大・縮小するときに使う。フォントは触らない。
    ''' 今の値に倍率を掛けるので、DPI を行き来すると丸めが積もりうる。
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
