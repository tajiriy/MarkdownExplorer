Imports System.IO
Imports System.Runtime.InteropServices

''' <summary>
''' シェル API が 260 文字を超えるパスを扱えるかを確かめる（M0-24。01 §7.3）。
''' 各 API を、そのままの長いパスと、\\?\ を付けたパスの両方で呼び、成否を記録する。
''' 確かめるファイルは一時フォルダの中に作ったものだけを使う。
''' </summary>
Friend NotInheritable Class LongPathProbe

    Private Sub New()
    End Sub

    <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode)>
    Private Structure SHFILEINFO
        Public hIcon As IntPtr
        Public iIcon As Integer
        Public dwAttributes As UInteger
        <MarshalAs(UnmanagedType.ByValTStr, SizeConst:=260)> Public szDisplayName As String
        <MarshalAs(UnmanagedType.ByValTStr, SizeConst:=80)> Public szTypeName As String
    End Structure

    Private Const SHGFI_ICON As UInteger = &H100UI
    Private Const SHGFI_SMALLICON As UInteger = &H1UI
    Private Const SHGFI_TYPENAME As UInteger = &H400UI

    <DllImport("shell32.dll", CharSet:=CharSet.Unicode, EntryPoint:="SHGetFileInfoW", ExactSpelling:=True)>
    Private Shared Function SHGetFileInfo(pszPath As String, dwFileAttributes As UInteger, ByRef psfi As SHFILEINFO, cbFileInfo As UInteger, uFlags As UInteger) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Private Shared Function DestroyIcon(hIcon As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode)>
    Private Structure SHELLEXECUTEINFO
        Public cbSize As Integer
        Public fMask As UInteger
        Public hwnd As IntPtr
        <MarshalAs(UnmanagedType.LPWStr)> Public lpVerb As String
        <MarshalAs(UnmanagedType.LPWStr)> Public lpFile As String
        <MarshalAs(UnmanagedType.LPWStr)> Public lpParameters As String
        <MarshalAs(UnmanagedType.LPWStr)> Public lpDirectory As String
        Public nShow As Integer
        Public hInstApp As IntPtr
        Public lpIDList As IntPtr
        <MarshalAs(UnmanagedType.LPWStr)> Public lpClass As String
        Public hkeyClass As IntPtr
        Public dwHotKey As UInteger
        Public hIconOrMonitor As IntPtr
        Public hProcess As IntPtr
    End Structure

    Private Const SEE_MASK_INVOKEIDLIST As UInteger = &HCUI
    Private Const SEE_MASK_FLAG_NO_UI As UInteger = &H400UI

    <DllImport("shell32.dll", CharSet:=CharSet.Unicode, EntryPoint:="ShellExecuteExW", ExactSpelling:=True, SetLastError:=True)>
    Private Shared Function ShellExecuteEx(ByRef lpExecInfo As SHELLEXECUTEINFO) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    ''' <summary>
    ''' longFile（260 文字を超えるファイル）と workFolder（一時フォルダの中のフォルダ）で各 API を試す。
    ''' コピーは workFolder の下に作る新しい空のフォルダに行い、終わったらそのフォルダごと消す（既存のファイルに触れないため）。
    ''' </summary>
    Friend Shared Sub Run(owner As IntPtr, longFile As String, workFolder As String, log As Action(Of String))
        Dim tempRoot As String = Path.GetFullPath(Path.GetTempPath())
        If Not Path.GetFullPath(workFolder).StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase) Then
            log("中止: コピー先は一時フォルダ（" & tempRoot & "）の中にする")
            Return
        End If
        log(String.Format("対象: {0} 文字のパス", longFile.Length))
        For Each target As String In {longFile, "\\?\" & longFile}
            Dim label As String = If(target.StartsWith("\\?\", StringComparison.Ordinal), "\\?\ 付き", "そのまま")
            log("--- " & label & " ---")
            log("SHGetFileInfo（アイコンと種類）: " & Probe(Function() IconProbe(target)))
            log("SHParseDisplayName: " & Probe(Function() ParseProbe(target)))
            log("右クリックメニュー（IContextMenu）: " & Probe(Function() MenuProbe(owner, target)))
            Dim copyFolder As String = Path.Combine(workFolder, "t5-longpath-" & Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(copyFolder)
            Try
                log("IFileOperation でコピー: " & Probe(Function() CopyProbe(owner, target, copyFolder)))
            Finally
                Directory.Delete(copyFolder, True)
            End Try
            log("ShellExecuteEx（properties）: " & Probe(Function() ExecuteProbe(owner, target)))
        Next
    End Sub

    Private Shared Function Probe(action As Func(Of String)) As String
        Try
            Return action()
        Catch ex As Exception
            Return "失敗（" & ex.GetType().Name & ": " & ex.Message.Trim() & "）"
        End Try
    End Function

    Private Shared Function IconProbe(path As String) As String
        Dim info As New SHFILEINFO()
        Dim result As IntPtr = SHGetFileInfo(path, 0, info, CUInt(Marshal.SizeOf(GetType(SHFILEINFO))), SHGFI_ICON Or SHGFI_SMALLICON Or SHGFI_TYPENAME)
        If result = IntPtr.Zero Then Return "失敗（戻り値 0）"
        Dim text As String = String.Format("成功（アイコン {0}、種類「{1}」）", If(info.hIcon = IntPtr.Zero, "なし", "あり"), info.szTypeName)
        If info.hIcon <> IntPtr.Zero Then DestroyIcon(info.hIcon)
        Return text
    End Function

    Private Shared Function ParseProbe(path As String) As String
        Dim pidl As IntPtr = IntPtr.Zero
        Dim attributes As UInteger = 0
        Dim hr As Integer = ShellInterop.SHParseDisplayName(path, IntPtr.Zero, pidl, 0, attributes)
        If pidl <> IntPtr.Zero Then ShellInterop.ILFree(pidl)
        Return If(hr >= 0, "成功", String.Format("失敗（HRESULT 0x{0:X8}）", hr))
    End Function

    Private Shared Function MenuProbe(owner As IntPtr, path As String) As String
        Using menu As New ShellContextMenu(owner, {path})
            Return String.Format("成功（項目 {0} 行）", menu.ListItems().Count)
        End Using
    End Function

    ''' <summary>copyFolder（このために作った空のフォルダ）へコピーし、ファイルができたかを見る。後始末は呼び出し側でフォルダごと行う。</summary>
    Private Shared Function CopyProbe(owner As IntPtr, source As String, copyFolder As String) As String
        Using operation As New FileOperation(owner, FileOperation.FOF_NOCONFIRMMKDIR)
            operation.QueueCopy(source, copyFolder)
            Dim aborted As Boolean = operation.Perform()
            Dim exists As Boolean = Directory.GetFiles(copyFolder).Length > 0
            Return String.Format("{0}（取り消し {1}、コピー先にできた {2}）", If(exists, "成功", "失敗"), aborted, exists)
        End Using
    End Function

    ''' <summary>
    ''' ShellExecuteEx に長いパスを渡せるかを、properties の動詞で確かめる（プロパティのダイアログはこのプロセスの中に開く）。
    ''' open の動詞は使わない。関連付けのアプリ（メモ帳など）が、ユーザーが開いている既存のウィンドウにファイルを開くことがあるため。
    ''' </summary>
    Private Shared Function ExecuteProbe(owner As IntPtr, path As String) As String
        Dim info As New SHELLEXECUTEINFO With {
            .cbSize = Marshal.SizeOf(GetType(SHELLEXECUTEINFO)),
            .fMask = SEE_MASK_INVOKEIDLIST Or SEE_MASK_FLAG_NO_UI,
            .hwnd = owner,
            .lpVerb = "properties",
            .lpFile = path,
            .nShow = 1}
        If Not ShellExecuteEx(info) Then Return String.Format("失敗（Win32 エラー {0}）", Marshal.GetLastWin32Error())
        Return "成功（プロパティのダイアログを開く要求が通った）"
    End Function

End Class
