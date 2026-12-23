Imports System.Runtime.InteropServices
Imports MarkdownExplorer.Core.Logging

''' <summary>
''' 窓の DPI の変わり目で、WinForms が合わせない所の手当て（04 §1。M4-370・M4-371）。WinForms は、フォームが覚えている DPI（<c>DeviceDpi</c>。作ったときは
''' システムの DPI＝主のモニターの拡大率）を、窓が別のモニターへ移ったときの OS の知らせ（<c>WM_DPICHANGED</c>）で替え、大きさとフォントを合わせる。指定した
''' フォント（デザイナやコードで入れたフォント。親から引き継いでいないもの）は、子の窓が受ける知らせ（<c>WM_DPICHANGED_BEFOREPARENT</c>）で、その子の DPI が
''' 変わったときにだけ拡大する。そのため、次の 2 つが漏れる。
''' 1. 窓を最初から拡大率の違うモニターに作ったとき（そのモニターから起動した直後、マウスのあるモニターに出る設定の窓など）。OS が知らせを送らないので、
'''    フォームは作ったときの DPI の大きさのまま出る。<see cref="SyncToMonitor"/> で、同じ知らせを自分で送って合わせる。
''' 2. 知らせのときに窓（ハンドル）のない子（まだ開いていないページ・タブ、隠してある検索のバーなど）と、右クリックのメニュー。知らせを受けないので、指定した
'''    フォントが替わらず、後で出したときに元の DPI の大きさで出る。フォームの <c>DpiChanged</c> で、自分で拡大する（<see cref="SyncToMonitor"/> が見張りを付ける）。
''' どちらも、指定したフォントは「フォームの DPI での大きさ」で持っている、という前提で、新しい DPI ÷ 前の DPI の比を掛ける（<see cref="UiFonts"/> が当てる
''' フォントも、そうなるように直してある）。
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
    ''' 位置と大きさ」は、今の窓の中心を保ち、幅と高さを新しい DPI ÷ 今の <c>DeviceDpi</c> 倍にしたもの（作ったときの DPI の大きさのままの窓）。
    ''' フォームの <c>Load</c> で、窓を動かす（保存した位置を入れる・持ち主の中央に置く）前に、UI スレッドで呼ぶ。先に合わせておけば、その後に窓がモニターを
    ''' またいでも、OS の本物の知らせで正しく替わる（合わせる前にまたぐと、子の窓だけが DPI の変化を受けて、指定したフォントが二重に拡大される）。
    ''' 送ったら True。ハンドルがない・DPI を取れない・同じとき（主のモニターは、ここで必ず戻る）は送らず False。まだ開いていないページ・タブ・隠した部品も
    ''' 知らせを受けるように、送る前にハンドルを作る。
    ''' あわせて、この後の DPI の変化（OS の本物の知らせを含む）で、窓のない子とメニューのフォントを合わせる見張りを付ける（何度呼んでも 1 つ）。
    ''' </summary>
    Friend Shared Function SyncToMonitor(form As Form) As Boolean
        If form Is Nothing OrElse form.IsDisposed Then Return False
        RemoveHandler form.DpiChanged, AddressOf Form_DpiChanged
        AddHandler form.DpiChanged, AddressOf Form_DpiChanged
        If Not form.IsHandleCreated Then Return False
        Dim actual As Integer
        Try
            actual = CInt(GetDpiForWindow(form.Handle))
        Catch ex As EntryPointNotFoundException
            ' Windows 10 1607 より前（関数がない）。モニターごとの DPI の処理そのものが働かないので、何もしない
            Return False
        End Try
        If Not NeedsSync(form.DeviceDpi, actual) Then Return False
        EnsureCreated(form)
        Dim knownDpi As Integer = form.DeviceDpi
        Dim bounds As Rectangle = ScaledAroundCenter(form.Bounds, knownDpi, actual)
        Dim suggested As New NativeRect With {.Left = bounds.Left, .Top = bounds.Top, .Right = bounds.Right, .Bottom = bounds.Bottom}
        ' フォントを指定した子の、知らせの前のフォント。この窓のモニターで窓を作った子は、もう新しい DPI を覚えているので、WinForms は知らせでフォントを替えない。
        ' 替わらなかったものを、後で自分で拡大する
        Dim ownFonts As New List(Of KeyValuePair(Of Control, Font))()
        CollectOwnFonts(form, ownFonts, withoutHandleOnly:=False)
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
            If Not pair.Key.IsDisposed AndAlso ReferenceEquals(pair.Key.Font, pair.Value) Then pair.Key.Font = ScaledFont(pair.Value, ratio)
        Next
        Return True
    End Function

    ''' <summary>
    ''' place（窓を置く処理。Location・Bounds を入れる）を行い、その中でフォームの DPI が変わったら（拡大率の違うモニターへ移り、OS の知らせで WinForms が
    ''' 大きさを替えた。知らせは左上を保って大きさだけを替える）、替わった後の大きさでもう一度行う。持ち主の中央など、自分の大きさで位置を決める窓を、
    ''' フォームの Load で置くときに使う（<see cref="SyncToMonitor"/> の後）。DPI が変わらなければ、place は 1 回だけ。
    ''' </summary>
    Friend Shared Sub PlaceAcrossMonitors(form As Form, place As Action)
        If form Is Nothing OrElse place Is Nothing Then Return
        Dim before As Integer = form.DeviceDpi
        place()
        If form.DeviceDpi <> before Then place()
    End Sub

    ''' <summary>
    ''' フォームの DPI が変わった（OS の本物の知らせでも、<see cref="SyncToMonitor"/> の知らせでも来る。WinForms がフォームを拡大する前）。窓のない子は知らせを
    ''' 受けないので、指定したフォントを自分で拡大する（窓のある子は、WinForms が子への知らせで拡大している）。右クリックのメニューは、フォームの子では
    ''' ないので、<see cref="UiFonts"/> が当てたフォントを同じ比で拡大する。
    ''' </summary>
    Private Shared Sub Form_DpiChanged(sender As Object, e As DpiChangedEventArgs)
        Dim form As Form = TryCast(sender, Form)
        If form Is Nothing OrElse form.IsDisposed OrElse Not NeedsSync(e.DeviceDpiOld, e.DeviceDpiNew) Then Return
        Dim ratio As Single = CSng(e.DeviceDpiNew) / e.DeviceDpiOld
        Dim hidden As New List(Of KeyValuePair(Of Control, Font))()
        CollectOwnFonts(form, hidden, withoutHandleOnly:=True)
        For Each pair As KeyValuePair(Of Control, Font) In hidden
            pair.Key.Font = ScaledFont(pair.Value, ratio)
        Next
        For Each menu As ContextMenuStrip In UiFonts.MenusOf(form)
            ' 行の高さ・余白・アイコンの大きさを先に入れ直してから、フォントを替える（フォントを替えると並べ直すので、新しい DPI の値で並ぶ）
            RescaleConstants(menu, e.DeviceDpiOld, e.DeviceDpiNew)
            If UiFonts.IsFontSet(menu) Then menu.Font = ScaledFont(menu.Font, ratio)
        Next
    End Sub

    ''' <summary><c>Control.RescaleConstantsForDpi</c>（protected。DPI で決まる値の入れ直し。ToolStrip は、項目の余白・アイコンの大きさを入れ直す）。</summary>
    Private Shared ReadOnly RescaleConstantsMethod As Reflection.MethodInfo = GetType(Control).GetMethod(
        "RescaleConstantsForDpi", Reflection.BindingFlags.Instance Or Reflection.BindingFlags.NonPublic, Nothing, {GetType(Integer), GetType(Integer)}, Nothing)

    ''' <summary>
    ''' menu（右クリックのメニュー）に、DPI の変化を伝える。WinForms は、子の窓には知らせ（<c>WM_DPICHANGED_BEFOREPARENT</c>）でこれを呼ぶが、メニューはフォームの
    ''' 子ではないので、窓を作るときにしか呼ばない。そのため、窓を作る前に並べた大きさ（行の高さ・余白）が、前の DPI のまま残る。外から呼べないメソッド
    ''' （派生クラス向け）なので、リフレクションで呼ぶ。見つからない・中で失敗したときは、ログに残して続ける（行の高さが前の DPI のまま残るだけで、
    ''' フォントはこの後で替える。DPI の変化の処理の途中なので、ここで止めない）。
    ''' </summary>
    Private Shared Sub RescaleConstants(menu As ToolStrip, oldDpi As Integer, newDpi As Integer)
        If menu Is Nothing OrElse menu.IsDisposed Then Return
        If RescaleConstantsMethod Is Nothing Then
            If Not _missingLogged Then
                _missingLogged = True
                AppServices.Log.Write(LogLevel.Warning, "Control.RescaleConstantsForDpi が見つからないので、メニューの行の高さを DPI に合わせ直せない")
            End If
            Return
        End If
        Try
            RescaleConstantsMethod.Invoke(menu, New Object() {oldDpi, newDpi})
        Catch ex As Reflection.TargetInvocationException
            AppServices.Log.Write(LogLevel.Warning, "メニューの行の高さを DPI に合わせ直せなかった（" & menu.Name & "）", If(ex.InnerException, ex))
        End Try
    End Sub

    ''' <summary><see cref="RescaleConstantsMethod"/> が見つからないことを、ログに残した（1 度だけ残す）。</summary>
    Private Shared _missingLogged As Boolean

    ''' <summary>
    ''' font の大きさを ratio 倍にしたフォント。元のフォントは解放しない（デザイナが作ったもの・ほかと共有しているものがあり、まだ使っている所を壊さないため。
    ''' 窓ごとに数個なので、ガベージコレクションに任せる）。
    ''' </summary>
    Private Shared Function ScaledFont(font As Font, ratio As Single) As Font
        Return New Font(font.FontFamily, font.Size * ratio, font.Style, font.Unit, font.GdiCharSet, font.GdiVerticalFont)
    End Function

    ''' <summary>parent の子孫のうち、ハンドルのあるものを、親が先になる順に集める。</summary>
    Private Shared Sub CollectHandled(parent As Control, result As List(Of Control))
        For Each child As Control In parent.Controls
            If child.IsHandleCreated Then result.Add(child)
            CollectHandled(child, result)
        Next
    End Sub

    ''' <summary>
    ''' parent の子孫のうち、フォントを指定したもの（親が先になる順）を、そのフォントと組で集める。withoutHandleOnly なら、ハンドルのないものだけ。
    ''' </summary>
    Private Shared Sub CollectOwnFonts(parent As Control, result As List(Of KeyValuePair(Of Control, Font)), withoutHandleOnly As Boolean)
        For Each child As Control In ChildrenOf(parent)
            If HasOwnFont(child, parent) AndAlso Not (withoutHandleOnly AndAlso child.IsHandleCreated) Then result.Add(New KeyValuePair(Of Control, Font)(child, child.Font))
            CollectOwnFonts(child, result, withoutHandleOnly)
        Next
    End Sub

    ''' <summary>
    ''' parent の子。ToolStrip は、載せたコントロール（検索の入力欄など。ToolStripControlHost）も含める（ToolStrip を出すまで、Controls に入らないことがある）。
    ''' </summary>
    Private Shared Function ChildrenOf(parent As Control) As List(Of Control)
        Dim children As New List(Of Control)(parent.Controls.Count)
        For Each child As Control In parent.Controls
            children.Add(child)
        Next
        Dim strip As ToolStrip = TryCast(parent, ToolStrip)
        If strip IsNot Nothing Then
            For Each item As ToolStripItem In strip.Items
                Dim host As ToolStripControlHost = TryCast(item, ToolStripControlHost)
                If host IsNot Nothing AndAlso host.Control IsNot Nothing AndAlso Not children.Contains(host.Control) Then children.Add(host.Control)
            Next
        End If
        Return children
    End Function

    ''' <summary>
    ''' child がフォントを指定しているか（親から引き継いでいない）。ToolStrip（ツールバー・ステータスバー）は、指定していなくても、親と別の既定のフォントを返し、
    ''' それは WinForms が DPI ごとに選び直すので、指定したとき（<see cref="UiFonts"/> が当てたとき）だけを数える。ToolStrip に載せたコントロールは、ToolStrip と
    ''' 同じフォントのオブジェクトを持っていても引き継いではいないので、同じく指定で見る。
    ''' </summary>
    Private Shared Function HasOwnFont(child As Control, parent As Control) As Boolean
        If TypeOf child Is ToolStrip OrElse TypeOf parent Is ToolStrip Then Return UiFonts.IsFontSet(child)
        Return Not ReferenceEquals(child.Font, parent.Font)
    End Function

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
