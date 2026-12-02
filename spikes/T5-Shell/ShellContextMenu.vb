Imports System.Runtime.InteropServices
Imports System.Text

''' <summary>
''' OS 標準の右クリックメニュー（T5。02 §5.5、04 §9）。同じフォルダの中の項目のパスから IContextMenu を作り、
''' QueryContextMenu でメニューに項目を入れて、表示・一覧・実行を行う。使い終わったら Dispose で COM とメニューを解放する。
''' </summary>
Friend NotInheritable Class ShellContextMenu
    Implements IDisposable

    Private Const FirstCommandId As UInteger = 1UI
    Private Const LastCommandId As UInteger = &H7FFFUI

    Private _contextMenu As ShellInterop.IContextMenu
    Private _contextMenu2 As ShellInterop.IContextMenu2
    Private _contextMenu3 As ShellInterop.IContextMenu3
    Private _menu As IntPtr
    Private ReadOnly _pidls As New List(Of IntPtr)()

    ''' <summary>QueryContextMenu にかかった時間（シェル拡張がメニューに項目を足す時間を含む）。</summary>
    Friend ReadOnly Property QueryMilliseconds As Double
        Get
            Return _queryMilliseconds
        End Get
    End Property

    ''' <summary>
    ''' paths はすべて同じフォルダの中の項目（M0-21。親の異なる複数の項目は M3 で扱う。ここでは検査せず、1 つ目の親フォルダを使う）。
    ''' 途中で失敗したら、それまでに作った PIDL・メニュー・COM を解放してから例外を投げ直す。
    ''' </summary>
    Friend Sub New(owner As IntPtr, paths As String())
        If paths Is Nothing OrElse paths.Length = 0 Then Throw New ArgumentException("パスを 1 つ以上指定してください。", NameOf(paths))
        Try
            Create(owner, paths)
        Catch
            Dispose()
            Throw
        End Try
    End Sub

    Private Sub Create(owner As IntPtr, paths As String())
        Dim parentFolder As ShellInterop.IShellFolder = Nothing
        Dim children As IntPtr() = New IntPtr(paths.Length - 1) {}
        Try
            For i As Integer = 0 To paths.Length - 1
                Dim pidl As IntPtr = IntPtr.Zero
                Dim attributes As UInteger = 0
                Marshal.ThrowExceptionForHR(ShellInterop.SHParseDisplayName(paths(i), IntPtr.Zero, pidl, 0, attributes))
                _pidls.Add(pidl)
                Dim folder As ShellInterop.IShellFolder = Nothing
                Dim last As IntPtr = IntPtr.Zero
                Marshal.ThrowExceptionForHR(ShellInterop.SHBindToParent(pidl, ShellInterop.IID_IShellFolder, folder, last))
                ' last は pidl の中を指すので、別に解放しない
                children(i) = last
                If parentFolder Is Nothing Then
                    parentFolder = folder
                Else
                    Marshal.ReleaseComObject(folder)
                End If
            Next

            Dim iid As Guid = ShellInterop.IID_IContextMenu
            Dim pointer As IntPtr = IntPtr.Zero
            Marshal.ThrowExceptionForHR(parentFolder.GetUIObjectOf(owner, CUInt(children.Length), children, iid, IntPtr.Zero, pointer))
            Try
                _contextMenu = CType(Marshal.GetObjectForIUnknown(pointer), ShellInterop.IContextMenu)
            Finally
                Marshal.Release(pointer)
            End Try
        Finally
            If parentFolder IsNot Nothing Then Marshal.ReleaseComObject(parentFolder)
        End Try

        ' サブメニューの描画とメッセージの転送（M0-22）のため、IContextMenu2/3 も取っておく
        _contextMenu2 = TryCast(_contextMenu, ShellInterop.IContextMenu2)
        _contextMenu3 = TryCast(_contextMenu, ShellInterop.IContextMenu3)

        _menu = ShellInterop.CreatePopupMenu()
        Dim watch As Stopwatch = Stopwatch.StartNew()
        Dim hr As Integer = _contextMenu.QueryContextMenu(_menu, 0, FirstCommandId, LastCommandId,
                                                          ShellInterop.CMF_NORMAL Or ShellInterop.CMF_EXPLORE Or ShellInterop.CMF_CANRENAME)
        _queryMilliseconds = watch.Elapsed.TotalMilliseconds
        If hr < 0 Then Marshal.ThrowExceptionForHR(hr)
    End Sub

    Private _queryMilliseconds As Double

    ''' <summary>メニューの項目を「表示の文字列 [動詞] (番号)」の形で一覧にする（サブメニューは字下げ）。</summary>
    Friend Function ListItems() As List(Of String)
        Dim lines As New List(Of String)()
        ListItems(_menu, 0, lines)
        Return lines
    End Function

    Private Sub ListItems(menu As IntPtr, depth As Integer, lines As List(Of String))
        Dim count As Integer = ShellInterop.GetMenuItemCount(menu)
        For position As Integer = 0 To count - 1
            Dim info As New ShellInterop.MENUITEMINFO With {
                .cbSize = Marshal.SizeOf(GetType(ShellInterop.MENUITEMINFO)),
                .fMask = ShellInterop.MIIM_STRING Or ShellInterop.MIIM_ID Or ShellInterop.MIIM_SUBMENU Or ShellInterop.MIIM_FTYPE}
            If Not ShellInterop.GetMenuItemInfo(menu, CUInt(position), True, info) Then Continue For
            Dim indent As New String(" "c, depth * 4)
            If (info.fType And ShellInterop.MFT_SEPARATOR) <> 0 Then
                lines.Add(indent & "----")
                Continue For
            End If
            Dim text As String = ReadItemText(menu, position, info.cch)
            Dim verb As String = If(info.hSubMenu = IntPtr.Zero, GetVerb(info.wID), "")
            lines.Add(String.Format("{0}{1}{2}{3}", indent, text,
                                    If(String.IsNullOrEmpty(verb), "", " [" & verb & "]"),
                                    If(info.hSubMenu = IntPtr.Zero, " (" & info.wID.ToString(Globalization.CultureInfo.InvariantCulture) & ")", " ▶")))
            If info.hSubMenu <> IntPtr.Zero Then ListItems(info.hSubMenu, depth + 1, lines)
        Next
    End Sub

    Private Shared Function ReadItemText(menu As IntPtr, position As Integer, length As UInteger) As String
        ' 文字列を持たない項目（オーナー描画など）は、空として扱う
        If length = 0UI Then Return ""
        Dim buffer As IntPtr = Marshal.AllocHGlobal(CInt(length + 1UI) * 2)
        Try
            Marshal.WriteInt16(buffer, 0, 0)
            Dim info As New ShellInterop.MENUITEMINFO With {
                .cbSize = Marshal.SizeOf(GetType(ShellInterop.MENUITEMINFO)),
                .fMask = ShellInterop.MIIM_STRING,
                .dwTypeData = buffer,
                .cch = length + 1UI}
            If Not ShellInterop.GetMenuItemInfo(menu, CUInt(position), True, info) Then Return ""
            Return Marshal.PtrToStringUni(buffer)
        Finally
            Marshal.FreeHGlobal(buffer)
        End Try
    End Function

    ''' <summary>コマンドの番号から、言語に依らない動詞（copy、delete、properties など）を得る。ないものは空。</summary>
    Private Function GetVerb(commandId As UInteger) As String
        If commandId < FirstCommandId OrElse commandId > LastCommandId Then Return ""
        Dim builder As New StringBuilder(256)
        Dim hr As Integer = _contextMenu.GetCommandString(New UIntPtr(commandId - FirstCommandId), ShellInterop.GCS_VERBW, IntPtr.Zero, builder, CUInt(builder.Capacity))
        Return If(hr < 0, "", builder.ToString())
    End Function

    ''' <summary>メニューを表示し、選ばれたコマンドを実行する。選ばれたコマンドの番号（取り消しなら 0）を返す。</summary>
    Friend Function Show(owner As IntPtr, screenX As Integer, screenY As Integer) As Integer
        ' 持ち主のウィンドウが前面にないと、メニューが表示されない・閉じられないことがある（TrackPopupMenu の決まり）
        ShellInterop.SetForegroundWindow(owner)
        Dim command As Integer = ShellInterop.TrackPopupMenuEx(_menu, ShellInterop.TPM_RETURNCMD Or ShellInterop.TPM_RIGHTBUTTON, screenX, screenY, owner, IntPtr.Zero)
        If command > 0 Then InvokeCommandId(owner, CUInt(command))
        Return command
    End Function

    Private Sub InvokeCommandId(owner As IntPtr, commandId As UInteger)
        Dim offset As New IntPtr(CInt(commandId - FirstCommandId))
        Dim info As New ShellInterop.CMINVOKECOMMANDINFOEX With {
            .cbSize = Marshal.SizeOf(GetType(ShellInterop.CMINVOKECOMMANDINFOEX)),
            .fMask = ShellInterop.CMIC_MASK_UNICODE,
            .hwnd = owner,
            .lpVerb = offset,
            .lpVerbW = offset,
            .nShow = ShellInterop.SW_SHOWNORMAL}
        Marshal.ThrowExceptionForHR(_contextMenu.InvokeCommand(info))
    End Sub

    ''' <summary>動詞（copy など）を、メニューを表示せずに実行する。</summary>
    Friend Sub InvokeVerb(owner As IntPtr, verb As String)
        Dim ansi As IntPtr = Marshal.StringToHGlobalAnsi(verb)
        Dim unicode As IntPtr = Marshal.StringToHGlobalUni(verb)
        Try
            Dim info As New ShellInterop.CMINVOKECOMMANDINFOEX With {
                .cbSize = Marshal.SizeOf(GetType(ShellInterop.CMINVOKECOMMANDINFOEX)),
                .fMask = ShellInterop.CMIC_MASK_UNICODE,
                .hwnd = owner,
                .lpVerb = ansi,
                .lpVerbW = unicode,
                .nShow = ShellInterop.SW_SHOWNORMAL}
            Marshal.ThrowExceptionForHR(_contextMenu.InvokeCommand(info))
        Finally
            Marshal.FreeHGlobal(ansi)
            Marshal.FreeHGlobal(unicode)
        End Try
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        If _menu <> IntPtr.Zero Then
            ShellInterop.DestroyMenu(_menu)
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
            ShellInterop.ILFree(pidl)
        Next
        _pidls.Clear()
    End Sub

End Class
