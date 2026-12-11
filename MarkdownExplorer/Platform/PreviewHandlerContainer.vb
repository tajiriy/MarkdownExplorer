Imports System.Runtime.InteropServices

Namespace Platform

    ''' <summary>
    ''' OS のプレビューハンドラのウィンドウ（別のプロセスのもの）を子に持つ入れ物（ハンドラ専用のスレッドごとに 1 つ。04 §8。M4-133）。ハンドラ用のパネルの
    ''' 子のウィンドウとして実行時に作る（数がスレッドの数で変わるため）。WinForms のコントロールにしないのは、応答しないハンドラのウィンドウを子に持ったまま
    ''' ウィンドウを閉じるときに、パネルから切り離して残すため（<see cref="Detach"/>。フォームの破棄が、応答しないウィンドウへの破棄の知らせで止まらないように）。
    ''' 作ったときは入力を受けない（無効にしてある。ハンドラが表示の途中でフォーカスを取れないように。<see cref="SetInputEnabled"/>）。
    ''' </summary>
    Friend NotInheritable Class PreviewHandlerContainer
        Inherits NativeWindow
        Implements IDisposable

        Private Const WS_CHILD As Integer = &H40000000
        Private Const WS_VISIBLE As Integer = &H10000000
        Private Const WS_DISABLED As Integer = &H8000000
        Private Const WS_CLIPSIBLINGS As Integer = &H4000000
        Private Const WS_CLIPCHILDREN As Integer = &H2000000
        Private Const GW_CHILD As UInteger = 5
        Private Const SW_HIDE As Integer = 0
        Private Const SWP_NOSIZE As UInteger = &H1
        Private Const SWP_NOMOVE As UInteger = &H2
        Private Const SWP_NOZORDER As UInteger = &H4
        Private Const SWP_NOACTIVATE As UInteger = &H10
        Private Const WM_ERASEBKGND As Integer = &H14
        Private Const COLOR_WINDOW As Integer = 5

        ''' <summary>メッセージだけのウィンドウの親（切り離した入れ物を置く。画面に出ず、フォームの破棄に巻き込まれない）。</summary>
        Private Shared ReadOnly HWND_MESSAGE As New IntPtr(-3)

        <DllImport("user32.dll", SetLastError:=False)>
        Private Shared Function GetWindow(hWnd As IntPtr, uCmd As UInteger) As IntPtr
        End Function

        <DllImport("user32.dll", SetLastError:=False)>
        Private Shared Function ShowWindow(hWnd As IntPtr, nCmdShow As Integer) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("user32.dll", SetLastError:=True)>
        Private Shared Function SetParent(hWndChild As IntPtr, hWndNewParent As IntPtr) As IntPtr
        End Function

        <DllImport("user32.dll", SetLastError:=True)>
        Private Shared Function SetWindowPos(hWnd As IntPtr, hWndInsertAfter As IntPtr, x As Integer, y As Integer, cx As Integer, cy As Integer, flags As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("user32.dll", SetLastError:=False)>
        Private Shared Function EnableWindow(hWnd As IntPtr, <MarshalAs(UnmanagedType.Bool)> enable As Boolean) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("user32.dll", SetLastError:=False)>
        Private Shared Function GetClientRect(hWnd As IntPtr, ByRef rect As PreviewHandlerInterop.RECT) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("user32.dll", SetLastError:=False)>
        Private Shared Function FillRect(hdc As IntPtr, ByRef rect As PreviewHandlerInterop.RECT, brush As IntPtr) As Integer
        End Function

        <DllImport("user32.dll", SetLastError:=False)>
        Private Shared Function GetSysColorBrush(index As Integer) As IntPtr
        End Function

        Private _disposed As Boolean

        ''' <summary>parent（ハンドラ用のパネル）の子として、左上に size の大きさで作る（ほかの入れ物より上。入力は受けない）。UI スレッドで呼ぶ。</summary>
        Friend Sub New(parent As Control, size As Size)
            If parent Is Nothing Then Throw New ArgumentNullException(NameOf(parent))
            Dim params As New CreateParams() With {
                .Parent = parent.Handle,
                .Style = WS_CHILD Or WS_VISIBLE Or WS_DISABLED Or WS_CLIPSIBLINGS Or WS_CLIPCHILDREN,
                .Width = Math.Max(size.Width, 0),
                .Height = Math.Max(size.Height, 0)}
            CreateHandle(params)
            ' 子のウィンドウの並びの先頭（上）に置く（捨てた入れ物は隠してあるが、念のため）
            SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE Or SWP_NOSIZE Or SWP_NOACTIVATE)
        End Sub

        ''' <summary>破棄した（ハンドルがない）。</summary>
        Friend ReadOnly Property IsDisposed As Boolean
            Get
                Return _disposed OrElse Handle = IntPtr.Zero
            End Get
        End Property

        ''' <summary>
        ''' 子のウィンドウがある（ハンドラのウィンドウが残っている）。ハンドラのプロセスが落ちた・終了させられたときは、子への破棄の知らせ
        ''' （<c>WM_PARENTNOTIFY</c>）が来ないので、表示中はこれを見て確かめる（M4-134 のアプリでの確認）。
        ''' </summary>
        Friend ReadOnly Property HasChildWindow As Boolean
            Get
                Return Not IsDisposed AndAlso GetWindow(Handle, GW_CHILD) <> IntPtr.Zero
            End Get
        End Property

        ''' <summary>大きさを size にする（左上はパネルの左上）。</summary>
        Friend Sub SetSize(size As Size)
            If IsDisposed Then Return
            SetWindowPos(Handle, IntPtr.Zero, 0, 0, Math.Max(size.Width, 0), Math.Max(size.Height, 0), SWP_NOMOVE Or SWP_NOZORDER Or SWP_NOACTIVATE)
        End Sub

        ''' <summary>
        ''' 入力（クリック・ホイール・フォーカス）を受けるか（02 §6.2）。無効の間は、中のハンドラのウィンドウもフォーカスを取れない（Windows は、祖先が無効の
        ''' ウィンドウへフォーカスを移さない）。クリックとホイールは、パネルへ行く。
        ''' </summary>
        Friend Sub SetInputEnabled(enabled As Boolean)
            If IsDisposed Then Return
            EnableWindow(Handle, enabled)
        End Sub

        ''' <summary>隠す（返らないスレッドを捨てたとき）。</summary>
        Friend Sub Hide()
            If IsDisposed Then Return
            ShowWindow(Handle, SW_HIDE)
        End Sub

        ''' <summary>
        ''' 隠して、パネルから切り離す（メッセージだけのウィンドウの子にする）。ウィンドウを閉じるときに、返らないハンドラのウィンドウを子に持ったままの入れ物に使う
        ''' （フォームの破棄は、子のウィンドウへ破棄の知らせを送って返事を待つので、応答しないハンドラのウィンドウが中にあると、閉じ終わらない。M4-136 の
        ''' アプリでの確認）。切り離した入れ物は、スレッドが返ったら破棄し、返らなければアプリの終了で OS が片付ける。
        ''' </summary>
        Friend Sub Detach()
            If IsDisposed Then Return
            ShowWindow(Handle, SW_HIDE)
            SetParent(Handle, HWND_MESSAGE)
        End Sub

        ''' <summary>破棄する（中のハンドラのウィンドウがなくなってから呼ぶ。UI スレッドで）。</summary>
        Public Sub Dispose() Implements IDisposable.Dispose
            If _disposed Then Return
            _disposed = True
            If Handle <> IntPtr.Zero Then DestroyHandle()
        End Sub

        Protected Overrides Sub WndProc(ByRef m As Message)
            If m.Msg = WM_ERASEBKGND Then
                ' 背景はウィンドウの色で塗る（ハンドラのウィンドウが大きさを合わせるまでの隙間に、前の絵を残さない）
                Dim rect As PreviewHandlerInterop.RECT
                If GetClientRect(m.HWnd, rect) Then FillRect(m.WParam, rect, GetSysColorBrush(COLOR_WINDOW))
                m.Result = New IntPtr(1)
                Return
            End If
            MyBase.WndProc(m)
        End Sub

    End Class

End Namespace
