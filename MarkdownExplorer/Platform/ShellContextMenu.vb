Imports System.Runtime.InteropServices
Imports System.Text

Namespace Platform

    ''' <summary>
    ''' OS 標準の右クリックメニュー（02 §5.5、04 §9。M3-24。技術検証 T5 の M0-21）。同じフォルダの中の項目のパスから <c>IContextMenu</c> を作り、
    ''' <c>QueryContextMenu</c> でメニューに項目を入れ、<c>TrackPopupMenuEx</c> で出して、選ばれた番号を返す。実行は呼び出し側が決める（アプリで受け持つ
    ''' 動詞〔開く・名前の変更・削除など〕は、アプリの処理に回すため）。COM のオブジェクトなので UI スレッドで作り、使い、<see cref="Dispose"/> で解放する
    ''' （04 §14）。シェル API なので、パスに <c>\\?\</c> を付けない。
    ''' </summary>
    Friend NotInheritable Class ShellContextMenu
        Implements IDisposable

        ''' <summary>シェルの項目に使う番号の範囲（アプリの項目は、これより後の番号を使う）。</summary>
        Friend Const FirstCommandId As UInteger = 1UI
        Friend Const LastCommandId As UInteger = &H7FFFUI

        Private _contextMenu As IContextMenu
        Private _contextMenu2 As IContextMenu2
        Private _contextMenu3 As IContextMenu3
        Private _menu As IntPtr
        Private ReadOnly _pidls As New List(Of IntPtr)()
        ''' <summary>項目の実行に渡す作業フォルダ（項目のあるフォルダ。長すぎる・求められないときは Nothing。B-PF-06）。</summary>
        Private ReadOnly _workingDirectory As String

        ''' <summary>
        ''' paths（すべて同じフォルダの中の項目。ふだんの形のフルパス）のメニューを作る。canRename なら「名前の変更」も入れる（1 つのときだけ）。
        ''' extendedVerbs なら、Shift+右クリックのときだけ出す拡張の動詞も問い合わせる（標準エクスプローラと同じ。02 §5.5。M4-70）。途中で失敗したら、作った分を解放してから例外（COMException など、HRESULT による型）。
        ''' </summary>
        Friend Sub New(owner As IntPtr, paths As IReadOnlyList(Of String), canRename As Boolean, Optional extendedVerbs As Boolean = False)
            If paths Is Nothing OrElse paths.Count = 0 Then Throw New ArgumentException("パスを 1 つ以上指定してください。", NameOf(paths))
            _workingDirectory = WorkingDirectoryOf(paths(0))
            Try
                Dim watch As Stopwatch = Stopwatch.StartNew()
                _contextMenu = CreateContextMenu(owner, paths, _pidls)
                ' サブメニューの中身とアイコンの描画（M3-25）のため、IContextMenu2/3 も取っておく（同じオブジェクトの別のインターフェイス）
                _contextMenu2 = TryCast(_contextMenu, IContextMenu2)
                _contextMenu3 = TryCast(_contextMenu, IContextMenu3)
                CreateMilliseconds = watch.Elapsed.TotalMilliseconds
                _menu = CreatePopupMenu()
                If _menu = IntPtr.Zero Then Throw New ComponentModel.Win32Exception()
                watch.Restart()
                Dim flags As UInteger = CMF_NORMAL Or CMF_EXPLORE Or If(canRename, CMF_CANRENAME, 0UI) Or If(extendedVerbs, CMF_EXTENDEDVERBS, 0UI)
                Dim hr As Integer = _contextMenu.QueryContextMenu(_menu, 0UI, FirstCommandId, LastCommandId, flags)
                QueryMilliseconds = watch.Elapsed.TotalMilliseconds
                If hr < 0 Then Marshal.ThrowExceptionForHR(hr)
            Catch
                Dispose()
                Throw
            End Try
        End Sub

        ''' <summary>IContextMenu を作るまでにかかった時間（PIDL の解決・<c>GetUIObjectOf</c>）。</summary>
        Friend ReadOnly Property CreateMilliseconds As Double

        ''' <summary><c>QueryContextMenu</c> にかかった時間（シェル拡張がメニューに項目を足す時間を含む）。</summary>
        Friend ReadOnly Property QueryMilliseconds As Double

        ''' <summary>メニュー（アプリの項目を足すため。解放はこのオブジェクトが行う）。</summary>
        Friend ReadOnly Property Menu As IntPtr
            Get
                Return _menu
            End Get
        End Property

        ''' <summary>paths の親フォルダの <c>IShellFolder</c> から <c>GetUIObjectOf</c> で IContextMenu を作る。作った PIDL は pidls に入れる（呼び出し側が解放する）。</summary>
        Private Shared Function CreateContextMenu(owner As IntPtr, paths As IReadOnlyList(Of String), pidls As List(Of IntPtr)) As IContextMenu
            Dim parentFolder As IShellFolder = Nothing
            Dim children(paths.Count - 1) As IntPtr
            Try
                For i As Integer = 0 To paths.Count - 1
                    Dim pidl As IntPtr = ShellItemIds.Parse(paths(i))
                    pidls.Add(pidl)
                    Dim folder As IShellFolder = Nothing
                    Dim last As IntPtr = IntPtr.Zero
                    Dim iidFolder As Guid = IID_IShellFolder
                    Marshal.ThrowExceptionForHR(SHBindToParent(pidl, iidFolder, folder, last))
                    ' last は pidl の中を指すので、別に解放しない
                    children(i) = last
                    If parentFolder Is Nothing Then
                        parentFolder = folder
                    Else
                        Marshal.ReleaseComObject(folder)
                    End If
                Next
                Dim iid As Guid = IID_IContextMenu
                Dim pointer As IntPtr = IntPtr.Zero
                Marshal.ThrowExceptionForHR(parentFolder.GetUIObjectOf(owner, CUInt(children.Length), children, iid, IntPtr.Zero, pointer))
                Try
                    Return CType(Marshal.GetObjectForIUnknown(pointer), IContextMenu)
                Finally
                    Marshal.Release(pointer)
                End Try
            Finally
                If parentFolder IsNot Nothing Then Marshal.ReleaseComObject(parentFolder)
            End Try
        End Function

        ''' <summary>
        ''' アプリの項目を、メニューの先頭に足す（番号と表示の文字。番号はシェルの項目の範囲〔<see cref="LastCommandId"/> まで〕の後ろにする。M3-26）。
        ''' 足したら、シェルの項目との間に区切り線を入れる。
        ''' </summary>
        Friend Sub InsertTopItems(items As IReadOnlyList(Of KeyValuePair(Of Integer, String)))
            If items Is Nothing OrElse items.Count = 0 Then Return
            For position As Integer = 0 To items.Count - 1
                If items(position).Key <= LastCommandId Then Throw New ArgumentException("アプリの項目の番号が、シェルの項目の範囲に入っています。", NameOf(items))
                If Not InsertMenu(_menu, CUInt(position), MF_BYPOSITION Or MF_STRING, New UIntPtr(CUInt(items(position).Key)), items(position).Value) Then
                    Throw New ComponentModel.Win32Exception()
                End If
            Next
            InsertMenu(_menu, CUInt(items.Count), MF_BYPOSITION Or MF_SEPARATOR, UIntPtr.Zero, Nothing)
            TidySeparators()
        End Sub

        ''' <summary>先頭・末尾の区切り線と、続けて並んだ区切り線を外す（項目を外した・足した後。TrackPopupMenu は自分では畳まない）。</summary>
        Private Sub TidySeparators()
            Dim previousWasSeparator As Boolean = True
            Dim position As Integer = 0
            While position < GetMenuItemCount(_menu)
                Dim separator As Boolean = (GetMenuState(_menu, CUInt(position), MF_BYPOSITION) And MF_SEPARATOR) <> 0
                If separator AndAlso previousWasSeparator Then
                    DeleteMenu(_menu, CUInt(position), MF_BYPOSITION)
                    Continue While
                End If
                previousWasSeparator = separator
                position += 1
            End While
            Dim last As Integer = GetMenuItemCount(_menu) - 1
            If last >= 0 AndAlso (GetMenuState(_menu, CUInt(last), MF_BYPOSITION) And MF_SEPARATOR) <> 0 Then DeleteMenu(_menu, CUInt(last), MF_BYPOSITION)
        End Sub

        ''' <summary>動詞が verb のシェルの項目を、メニューの一番上の階層から外す（アプリの項目と重なるもの。M3-26）。</summary>
        Friend Sub RemoveVerb(verb As String)
            For position As Integer = GetMenuItemCount(_menu) - 1 To 0 Step -1
                Dim id As Integer = GetMenuItemID(_menu, position)
                If id > 0 AndAlso String.Equals(VerbOf(id), verb, StringComparison.OrdinalIgnoreCase) Then DeleteMenu(_menu, CUInt(position), MF_BYPOSITION)
            Next
            TidySeparators()
        End Sub

        ''' <summary>
        ''' メニューを出し、選ばれた番号を返す（取り消しなら 0）。出す前に持ち主のウィンドウを前面に出す（前面にないと、メニューが出ない・閉じられないことが
        ''' ある。TrackPopupMenu の決まり）。
        ''' </summary>
        Friend Function Track(owner As IntPtr, screenX As Integer, screenY As Integer) As Integer
            SetForegroundWindow(owner)
            ' 閉じた後に WM_NULL を送る（SetForegroundWindow の後の TrackPopupMenu の決まり。送らないと、まれに次のメニューがすぐ閉じる）
            Dim command As Integer = TrackPopupMenuEx(_menu, TPM_RETURNCMD Or TPM_RIGHTBUTTON, screenX, screenY, owner, IntPtr.Zero)
            PostMessage(owner, WM_NULL, IntPtr.Zero, IntPtr.Zero)
            Return command
        End Function

        Private Const WM_INITMENUPOPUP As Integer = &H117
        Private Const WM_DRAWITEM As Integer = &H2B
        Private Const WM_MEASUREITEM As Integer = &H2C
        Private Const WM_MENUCHAR As Integer = &H120
        Private Const ODT_MENU As Integer = 1

        ''' <summary>
        ''' メニューを出している間に、持ち主のウィンドウに届くメッセージをシェル拡張へ渡す（M3-25。技術検証 T5 の M0-22）。サブメニューの中身（「送る」
        ''' 「アクセスを許可する」「プログラムから開く」など）は WM_INITMENUPOPUP で入り、アイコン付きの項目は WM_MEASUREITEM・WM_DRAWITEM で描かれる。
        ''' 渡して処理されたら True を返し、m.Result に結果を入れる（WM_DRAWITEM・WM_MEASUREITEM は、処理したら TRUE を返す決まり）。
        ''' </summary>
        Friend Function HandleMenuMessage(ByRef m As Message) As Boolean
            Select Case m.Msg
                Case WM_DRAWITEM, WM_MEASUREITEM
                    ' 子のコントロールのオーナー描画にも使われるので、メニューのもの（構造体の先頭の CtlType が ODT_MENU）だけを渡す
                    If m.LParam = IntPtr.Zero OrElse Marshal.ReadInt32(m.LParam) <> ODT_MENU Then Return False
            End Select
            Select Case m.Msg
                Case WM_INITMENUPOPUP, WM_DRAWITEM, WM_MEASUREITEM, WM_MENUCHAR
                    Dim result As IntPtr = IntPtr.Zero
                    If ForwardMenuMessage(m.Msg, m.WParam, m.LParam, result) Then
                        If (m.Msg = WM_DRAWITEM OrElse m.Msg = WM_MEASUREITEM) AndAlso result = IntPtr.Zero Then result = New IntPtr(1)
                        m.Result = result
                        Return True
                    End If
            End Select
            Return False
        End Function

        ''' <summary>IContextMenu3（なければ IContextMenu2）にメッセージを渡す。どちらもなければ False。</summary>
        Private Function ForwardMenuMessage(message As Integer, wParam As IntPtr, lParam As IntPtr, ByRef result As IntPtr) As Boolean
            If _contextMenu3 IsNot Nothing Then Return _contextMenu3.HandleMenuMsg2(CUInt(message), wParam, lParam, result) >= 0
            ' WM_MENUCHAR は IContextMenu3 の役割なので、IContextMenu2 には渡さない
            If _contextMenu2 IsNot Nothing AndAlso message <> WM_MENUCHAR Then Return _contextMenu2.HandleMenuMsg(CUInt(message), wParam, lParam) >= 0
            Return False
        End Function

        ''' <summary>シェルの項目の番号から、言語に依らない動詞（open・delete・rename・copy など）を得る。シェルの項目でない・動詞のない項目は空。</summary>
        Friend Function VerbOf(commandId As Integer) As String
            If commandId < FirstCommandId OrElse commandId > LastCommandId Then Return ""
            Dim builder As New StringBuilder(256)
            Dim hr As Integer = _contextMenu.GetCommandString(New UIntPtr(CUInt(commandId) - FirstCommandId), GCS_VERBW, IntPtr.Zero, builder, CUInt(builder.Capacity))
            Return If(hr < 0, "", builder.ToString())
        End Function

        ''' <summary>シェルの項目を実行する（point はメニューを出した場所。シェル拡張が画面を出す位置に使う）。失敗は例外（利用者の取り消しも含む）。</summary>
        Friend Sub Invoke(owner As IntPtr, commandId As Integer, screenX As Integer, screenY As Integer)
            Dim offset As New IntPtr(commandId - CInt(FirstCommandId))
            ' 作業フォルダ（項目のあるフォルダ。標準エクスプローラと同じ）と、Shift・Ctrl の状態を渡す（シェル拡張が見る。B-PF-06。M4-322）
            Dim modifiers As Keys = Control.ModifierKeys
            Dim mask As UInteger = CMIC_MASK_UNICODE Or CMIC_MASK_PTINVOKE
            If (modifiers And Keys.Shift) <> 0 Then mask = mask Or CMIC_MASK_SHIFT_DOWN
            If (modifiers And Keys.Control) <> 0 Then mask = mask Or CMIC_MASK_CONTROL_DOWN
            Dim directory As IntPtr = If(_workingDirectory Is Nothing, IntPtr.Zero, Marshal.StringToCoTaskMemUni(_workingDirectory))
            Try
                Dim info As New CMINVOKECOMMANDINFOEX With {
                    .cbSize = Marshal.SizeOf(GetType(CMINVOKECOMMANDINFOEX)),
                    .fMask = mask,
                    .hwnd = owner,
                    .lpVerb = offset,
                    .lpVerbW = offset,
                    .lpDirectoryW = directory,
                    .nShow = SW_SHOWNORMAL,
                    .ptInvoke = New POINT With {.X = screenX, .Y = screenY}}
                Marshal.ThrowExceptionForHR(_contextMenu.InvokeCommand(info))
            Finally
                If directory <> IntPtr.Zero Then Marshal.FreeCoTaskMem(directory)
            End Try
        End Sub

        ''' <summary>項目 path のあるフォルダ（作業フォルダに使う。プロセスの作業フォルダは長いパスにできないので、258 文字以上は Nothing）。</summary>
        Private Shared Function WorkingDirectoryOf(path As String) As String
            Try
                Dim directory As String = IO.Path.GetDirectoryName(Core.FileSystem.LongPath.ToNormal(path))
                If String.IsNullOrEmpty(directory) OrElse directory.Length >= 258 Then Return Nothing
                Return directory
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is NotSupportedException
                Return Nothing
            End Try
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            If _menu <> IntPtr.Zero Then
                DestroyMenu(_menu)
                _menu = IntPtr.Zero
            End If
            If _contextMenu IsNot Nothing Then
                ' 2 と 3 は同じ RCW を別のインターフェイスで見ているだけなので、解放は 1 回でよい
                Marshal.ReleaseComObject(_contextMenu)
                _contextMenu = Nothing
                _contextMenu2 = Nothing
                _contextMenu3 = Nothing
            End If
            For Each pidl As IntPtr In _pidls
                ShellItemIds.Free(pidl)
            Next
            _pidls.Clear()
        End Sub

        ' ---- COM のインターフェイスと Win32 API（vtable の順に並べる。技術検証 T5 の ShellInterop から） ----

        Private Shared ReadOnly IID_IShellFolder As New Guid("000214E6-0000-0000-C000-000000000046")
        Private Shared ReadOnly IID_IContextMenu As New Guid("000214E4-0000-0000-C000-000000000046")

        Private Const CMF_NORMAL As UInteger = &H0UI
        Private Const CMF_EXPLORE As UInteger = &H4UI
        Private Const CMF_CANRENAME As UInteger = &H10UI
        Private Const CMF_EXTENDEDVERBS As UInteger = &H100UI
        Private Const CMIC_MASK_UNICODE As UInteger = &H4000UI
        Private Const CMIC_MASK_PTINVOKE As UInteger = &H20000000UI
        Private Const CMIC_MASK_SHIFT_DOWN As UInteger = &H10000000UI
        Private Const CMIC_MASK_CONTROL_DOWN As UInteger = &H40000000UI
        Private Const GCS_VERBW As UInteger = &H4UI
        Private Const TPM_RETURNCMD As UInteger = &H100UI
        Private Const TPM_RIGHTBUTTON As UInteger = &H2UI
        Private Const SW_SHOWNORMAL As Integer = 1

        <ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
        Private Interface IShellFolder
            <PreserveSig> Function ParseDisplayName(hwnd As IntPtr, pbc As IntPtr, <MarshalAs(UnmanagedType.LPWStr)> pszDisplayName As String,
                                                    ByRef pchEaten As UInteger, ByRef ppidl As IntPtr, ByRef pdwAttributes As UInteger) As Integer
            <PreserveSig> Function EnumObjects(hwnd As IntPtr, grfFlags As Integer, ByRef ppenumIDList As IntPtr) As Integer
            <PreserveSig> Function BindToObject(pidl As IntPtr, pbc As IntPtr, ByRef riid As Guid, ByRef ppv As IntPtr) As Integer
            <PreserveSig> Function BindToStorage(pidl As IntPtr, pbc As IntPtr, ByRef riid As Guid, ByRef ppv As IntPtr) As Integer
            <PreserveSig> Function CompareIDs(lParam As IntPtr, pidl1 As IntPtr, pidl2 As IntPtr) As Integer
            <PreserveSig> Function CreateViewObject(hwndOwner As IntPtr, ByRef riid As Guid, ByRef ppv As IntPtr) As Integer
            <PreserveSig> Function GetAttributesOf(cidl As UInteger, <MarshalAs(UnmanagedType.LPArray)> apidl As IntPtr(), ByRef rgfInOut As UInteger) As Integer
            <PreserveSig> Function GetUIObjectOf(hwndOwner As IntPtr, cidl As UInteger, <MarshalAs(UnmanagedType.LPArray)> apidl As IntPtr(),
                                                 ByRef riid As Guid, rgfReserved As IntPtr, ByRef ppv As IntPtr) As Integer
        End Interface

        <ComImport, Guid("000214E4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
        Private Interface IContextMenu
            <PreserveSig> Function QueryContextMenu(hmenu As IntPtr, indexMenu As UInteger, idCmdFirst As UInteger, idCmdLast As UInteger, uFlags As UInteger) As Integer
            <PreserveSig> Function InvokeCommand(ByRef pici As CMINVOKECOMMANDINFOEX) As Integer
            <PreserveSig> Function GetCommandString(idCmd As UIntPtr, uType As UInteger, pReserved As IntPtr, pszName As StringBuilder, cchMax As UInteger) As Integer
        End Interface

        <ComImport, Guid("000214F4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
        Private Interface IContextMenu2
            <PreserveSig> Function QueryContextMenu(hmenu As IntPtr, indexMenu As UInteger, idCmdFirst As UInteger, idCmdLast As UInteger, uFlags As UInteger) As Integer
            <PreserveSig> Function InvokeCommand(ByRef pici As CMINVOKECOMMANDINFOEX) As Integer
            <PreserveSig> Function GetCommandString(idCmd As UIntPtr, uType As UInteger, pReserved As IntPtr, pszName As StringBuilder, cchMax As UInteger) As Integer
            <PreserveSig> Function HandleMenuMsg(uMsg As UInteger, wParam As IntPtr, lParam As IntPtr) As Integer
        End Interface

        <ComImport, Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
        Private Interface IContextMenu3
            <PreserveSig> Function QueryContextMenu(hmenu As IntPtr, indexMenu As UInteger, idCmdFirst As UInteger, idCmdLast As UInteger, uFlags As UInteger) As Integer
            <PreserveSig> Function InvokeCommand(ByRef pici As CMINVOKECOMMANDINFOEX) As Integer
            <PreserveSig> Function GetCommandString(idCmd As UIntPtr, uType As UInteger, pReserved As IntPtr, pszName As StringBuilder, cchMax As UInteger) As Integer
            <PreserveSig> Function HandleMenuMsg(uMsg As UInteger, wParam As IntPtr, lParam As IntPtr) As Integer
            <PreserveSig> Function HandleMenuMsg2(uMsg As UInteger, wParam As IntPtr, lParam As IntPtr, ByRef plResult As IntPtr) As Integer
        End Interface

        ''' <summary>CMINVOKECOMMANDINFOEX。ANSI の文字列の欄は使わないので IntPtr にしておく（Unicode の欄に渡す）。</summary>
        <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode)>
        Private Structure CMINVOKECOMMANDINFOEX
            Public cbSize As Integer
            Public fMask As UInteger
            Public hwnd As IntPtr
            Public lpVerb As IntPtr
            Public lpParameters As IntPtr
            Public lpDirectory As IntPtr
            Public nShow As Integer
            Public dwHotKey As UInteger
            Public hIcon As IntPtr
            Public lpTitle As IntPtr
            Public lpVerbW As IntPtr
            Public lpParametersW As IntPtr
            Public lpDirectoryW As IntPtr
            Public lpTitleW As IntPtr
            Public ptInvoke As POINT
        End Structure

        <StructLayout(LayoutKind.Sequential)>
        Private Structure POINT
            Public X As Integer
            Public Y As Integer
        End Structure

        <DllImport("shell32.dll", ExactSpelling:=True)>
        Private Shared Function SHBindToParent(pidl As IntPtr, ByRef riid As Guid, <MarshalAs(UnmanagedType.Interface)> ByRef ppv As IShellFolder, ByRef ppidlLast As IntPtr) As Integer
        End Function

        <DllImport("user32.dll", SetLastError:=True)>
        Private Shared Function CreatePopupMenu() As IntPtr
        End Function

        <DllImport("user32.dll", SetLastError:=True)>
        Private Shared Function DestroyMenu(hMenu As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("user32.dll", SetLastError:=True)>
        Private Shared Function TrackPopupMenuEx(hMenu As IntPtr, uFlags As UInteger, x As Integer, y As Integer, hwnd As IntPtr, lptpm As IntPtr) As Integer
        End Function

        <DllImport("user32.dll")>
        Private Shared Function SetForegroundWindow(hWnd As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        Private Const WM_NULL As Integer = &H0

        <DllImport("user32.dll")>
        Private Shared Function PostMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        Private Const MF_BYPOSITION As UInteger = &H400UI
        Private Const MF_STRING As UInteger = &H0UI
        Private Const MF_SEPARATOR As UInteger = &H800UI

        <DllImport("user32.dll", CharSet:=CharSet.Unicode, EntryPoint:="InsertMenuW", ExactSpelling:=True, SetLastError:=True)>
        Private Shared Function InsertMenu(hMenu As IntPtr, position As UInteger, flags As UInteger, newItem As UIntPtr, text As String) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("user32.dll", SetLastError:=True)>
        Private Shared Function DeleteMenu(hMenu As IntPtr, position As UInteger, flags As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("user32.dll")>
        Private Shared Function GetMenuItemCount(hMenu As IntPtr) As Integer
        End Function

        <DllImport("user32.dll")>
        Private Shared Function GetMenuItemID(hMenu As IntPtr, position As Integer) As Integer
        End Function

        <DllImport("user32.dll")>
        Private Shared Function GetMenuState(hMenu As IntPtr, id As UInteger, flags As UInteger) As UInteger
        End Function

    End Class

End Namespace
