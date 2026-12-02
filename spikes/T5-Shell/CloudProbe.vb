Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Runtime.InteropServices.ComTypes
Imports System.Text

''' <summary>
''' SHGetFileInfo・IShellLink が、OneDrive などの「クラウドのみ」のファイルのダウンロードを起こすかを確かめる（M0-25。04 §9）。
''' API を 1 つ呼び、呼ぶ前・直後・数秒後のファイルの属性（クラウドのみの印）を記録する。
''' ダウンロードが起きると印が消える（ファイルの状態が変わる）ので、1 つのファイルには 1 回だけ使い、API ごとに別のファイルを使う。
''' このスパイクは、ファイルの中身もリンクも変更しない（IShellLink.Resolve には SLR_NOUPDATE を付ける）。
''' </summary>
Friend NotInheritable Class CloudProbe

    Private Sub New()
    End Sub

    ' クラウドのみの印（04 §9）と、OneDrive の「常にこのデバイスに保持する」「空き容量を増やす」の印
    Private Const FILE_ATTRIBUTE_OFFLINE As Integer = &H1000
    Private Const FILE_ATTRIBUTE_RECALL_ON_OPEN As Integer = &H40000
    Private Const FILE_ATTRIBUTE_PINNED As Integer = &H80000
    Private Const FILE_ATTRIBUTE_UNPINNED As Integer = &H100000
    Private Const FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS As Integer = &H400000

    Private Const SLR_NO_UI As UInteger = &H1UI
    Private Const SLR_NOUPDATE As UInteger = &H8UI
    Private Const SLR_NOSEARCH As UInteger = &H10UI
    Private Const SLR_NOTRACK As UInteger = &H20UI
    Private Const SLR_NOLINKINFO As UInteger = &H40UI
    Private Const STGM_READ As Integer = 0

    Private Shared ReadOnly CLSID_ShellLink As New Guid("00021401-0000-0000-C000-000000000046")

    <ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
    Private Interface IShellLinkW
        <PreserveSig> Function GetPath(<MarshalAs(UnmanagedType.LPWStr)> pszFile As StringBuilder, cch As Integer, pfd As IntPtr, fFlags As UInteger) As Integer
        <PreserveSig> Function GetIDList(ByRef ppidl As IntPtr) As Integer
        <PreserveSig> Function SetIDList(pidl As IntPtr) As Integer
        <PreserveSig> Function GetDescription(<MarshalAs(UnmanagedType.LPWStr)> pszName As StringBuilder, cch As Integer) As Integer
        <PreserveSig> Function SetDescription(<MarshalAs(UnmanagedType.LPWStr)> pszName As String) As Integer
        <PreserveSig> Function GetWorkingDirectory(<MarshalAs(UnmanagedType.LPWStr)> pszDir As StringBuilder, cch As Integer) As Integer
        <PreserveSig> Function SetWorkingDirectory(<MarshalAs(UnmanagedType.LPWStr)> pszDir As String) As Integer
        <PreserveSig> Function GetArguments(<MarshalAs(UnmanagedType.LPWStr)> pszArgs As StringBuilder, cch As Integer) As Integer
        <PreserveSig> Function SetArguments(<MarshalAs(UnmanagedType.LPWStr)> pszArgs As String) As Integer
        <PreserveSig> Function GetHotkey(ByRef pwHotkey As UShort) As Integer
        <PreserveSig> Function SetHotkey(wHotkey As UShort) As Integer
        <PreserveSig> Function GetShowCmd(ByRef piShowCmd As Integer) As Integer
        <PreserveSig> Function SetShowCmd(iShowCmd As Integer) As Integer
        <PreserveSig> Function GetIconLocation(<MarshalAs(UnmanagedType.LPWStr)> pszIconPath As StringBuilder, cch As Integer, ByRef piIcon As Integer) As Integer
        <PreserveSig> Function SetIconLocation(<MarshalAs(UnmanagedType.LPWStr)> pszIconPath As String, iIcon As Integer) As Integer
        <PreserveSig> Function SetRelativePath(<MarshalAs(UnmanagedType.LPWStr)> pszPathRel As String, dwReserved As UInteger) As Integer
        <PreserveSig> Function Resolve(hwnd As IntPtr, fFlags As UInteger) As Integer
        <PreserveSig> Function SetPath(<MarshalAs(UnmanagedType.LPWStr)> pszFile As String) As Integer
    End Interface

    ''' <summary>
    ''' api に従って API を 1 つ呼び、属性の変化を記録する。
    '''   attr         属性を読むだけ（比較の基準。読むだけではダウンロードされないことを確かめる）
    '''   icon         SHGetFileInfo（SHGFI_ICON・SHGFI_TYPENAME。ファイルに触れる呼び方）
    '''   icon-attr    SHGetFileInfo（SHGFI_USEFILEATTRIBUTES を付ける。拡張子だけで決め、ファイルに触れない呼び方）
    '''   lnk          IShellLink で .lnk を読み込み、リンク先のパスを取る（GetPath）
    '''   lnk-resolve  lnk に加えて、リンク先を解決する（Resolve。UI・探索・リンクの更新をしない）
    ''' </summary>
    Friend Shared Async Function RunAsync(owner As IntPtr, api As String, path As String, log As Action(Of String)) As Task
        log(String.Format("対象: {0}（{1}）", path, api))
        log("呼ぶ前: " & Describe(path))
        Dim target As String = Nothing
        Dim watch As Stopwatch = Stopwatch.StartNew()
        Select Case api
            Case "attr"
                log("API: 呼ばない")
            Case "icon"
                log("API: " & IconProbe(path, 0UI))
            Case "icon-attr"
                log("API: " & IconProbe(path, ShellInterop.SHGFI_USEFILEATTRIBUTES))
            Case "lnk", "lnk-resolve"
                Dim result As String = LinkProbe(owner, path, api = "lnk-resolve", target)
                log("API: " & result)
            Case Else
                log("不明な API: " & api & "（attr|icon|icon-attr|lnk|lnk-resolve）")
                Return
        End Select
        log(String.Format("API の時間: {0:F1} ms", watch.Elapsed.TotalMilliseconds))
        log("直後: " & Describe(path))
        If target IsNot Nothing Then log("リンク先（直後）: " & Describe(target))
        ' ダウンロードが非同期で始まることがあるので、少し待ってからもう一度見る
        Await Task.Delay(5000)
        log("5 秒後: " & Describe(path))
        If target IsNot Nothing Then log("リンク先（5 秒後）: " & Describe(target))
    End Function

    ''' <summary>属性と、クラウドのみの印があるかを文字列にする。属性を読むだけでは、ダウンロードは起きない。</summary>
    Private Shared Function Describe(path As String) As String
        If Not File.Exists(path) AndAlso Not Directory.Exists(path) Then Return "見つからない"
        Dim attributes As Integer = CInt(File.GetAttributes(path))
        Dim cloudOnly As Boolean = (attributes And (FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS Or FILE_ATTRIBUTE_RECALL_ON_OPEN Or FILE_ATTRIBUTE_OFFLINE)) <> 0
        Return String.Format("属性 0x{0:X8}（クラウドのみ {1}、常に保持 {2}、空き容量を増やす {3}）",
                             attributes, cloudOnly, (attributes And FILE_ATTRIBUTE_PINNED) <> 0, (attributes And FILE_ATTRIBUTE_UNPINNED) <> 0)
    End Function

    Private Shared Function IconProbe(path As String, extraFlags As UInteger) As String
        Dim info As New ShellInterop.SHFILEINFO()
        Dim result As IntPtr = ShellInterop.SHGetFileInfo(path, 0UI, info, CUInt(Marshal.SizeOf(GetType(ShellInterop.SHFILEINFO))),
                                                         ShellInterop.SHGFI_ICON Or ShellInterop.SHGFI_SMALLICON Or ShellInterop.SHGFI_TYPENAME Or extraFlags)
        If result = IntPtr.Zero Then Return "SHGetFileInfo: 失敗（戻り値 0）"
        Dim text As String = String.Format("SHGetFileInfo: 成功（アイコン {0}、種類「{1}」）", If(info.hIcon = IntPtr.Zero, "なし", "あり"), info.szTypeName)
        If info.hIcon <> IntPtr.Zero Then ShellInterop.DestroyIcon(info.hIcon)
        Return text
    End Function

    ''' <summary>.lnk を読み込み（読み取り専用）、リンク先のパスを取る。resolve なら、リンクを書き換えずに解決する。</summary>
    Private Shared Function LinkProbe(owner As IntPtr, path As String, resolve As Boolean, ByRef target As String) As String
        Dim link As IShellLinkW = DirectCast(Activator.CreateInstance(Type.GetTypeFromCLSID(CLSID_ShellLink)), IShellLinkW)
        Try
            DirectCast(link, IPersistFile).Load(path, STGM_READ)
            Dim buffer As New StringBuilder(32768)
            Dim hr As Integer = link.GetPath(buffer, buffer.Capacity, IntPtr.Zero, 0UI)
            If hr < 0 Then Return String.Format("GetPath: 失敗（HRESULT 0x{0:X8}）", hr)
            target = If(buffer.Length = 0, Nothing, buffer.ToString())
            Dim text As String = "GetPath: " & If(target, "（パスなし）")
            If resolve Then
                hr = link.Resolve(owner, SLR_NO_UI Or SLR_NOUPDATE Or SLR_NOSEARCH Or SLR_NOTRACK Or SLR_NOLINKINFO)
                text &= String.Format("、Resolve: HRESULT 0x{0:X8}", hr)
            End If
            Return text
        Finally
            Marshal.ReleaseComObject(link)
        End Try
    End Function

End Class
