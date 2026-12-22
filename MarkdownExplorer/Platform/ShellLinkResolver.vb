Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Runtime.InteropServices.ComTypes
Imports System.Text
Imports MarkdownExplorer.Core.FileSystem

Namespace Platform

    ''' <summary>
    ''' ショートカット（.lnk）のリンク先を得る（04 §9 の「ショートカットの解決」、M1-15）。IShellLink で読み取り専用で読み込み、
    ''' UI を出さず、.lnk を書き換えず、移動したリンク先を探さずに解決する（切断した NAS で待たされないため。技術検証 T5）。
    ''' .lnk を読むとクラウドのみの .lnk はダウンロードされるので、利用者が開く操作をしたときだけ呼ぶ（04 §9）。
    ''' </summary>
    Friend NotInheritable Class ShellLinkResolver

        Private Sub New()
        End Sub

        Private Const SLR_NO_UI As UInteger = &H1UI
        Private Const SLR_NOUPDATE As UInteger = &H8UI
        Private Const SLR_NOSEARCH As UInteger = &H10UI
        Private Const SLR_NOTRACK As UInteger = &H20UI
        Private Const SLR_NOLINKINFO As UInteger = &H40UI
        Private Const STGM_READ As Integer = 0
        ''' <summary>リンク先のパスの最大の長さ（長いパスも受け取れるように、NTFS の上限に合わせる）。</summary>
        Private Const MaxTargetLength As Integer = 32768

        ''' <summary>シェルのショートカット（ShellLink）のクラス（ショートカットを作るときも使う。M4-113）。</summary>
        Friend Shared ReadOnly CLSID_ShellLink As New Guid("00021401-0000-0000-C000-000000000046")

        ''' <summary>ショートカットを読み書きするインターフェイス（vtable の順。ショートカットを作るときも使う。M4-113）。</summary>
        <ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
        Friend Interface IShellLinkW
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
        ''' linkPath のリンク先を、UI スレッドの外（STA）で得る。リンク先がファイルシステムのパスでない（コントロールパネルなど）ときは Nothing。
        ''' 読み込めない .lnk（壊れている・アクセス拒否）は、例外で終わる Task を返す。
        ''' </summary>
        Friend Shared Function ResolveAsync(linkPath As String) As Task(Of ShortcutTarget)
            If String.IsNullOrEmpty(linkPath) Then Throw New ArgumentException("パスが空です。", NameOf(linkPath))
            Return StaWorker.RunAsync("ShellLinkResolver", Function() Resolve(linkPath))
        End Function

        Private Shared Function Resolve(linkPath As String) As ShortcutTarget
            Dim link As IShellLinkW = DirectCast(Activator.CreateInstance(Type.GetTypeFromCLSID(CLSID_ShellLink)), IShellLinkW)
            Try
                ' シェル API なので、パスには \\?\ を付けない（04 §9）
                DirectCast(link, IPersistFile).Load(linkPath, STGM_READ)
                ' 解決できなくても（リンク先がない・切断）、記録されたパスはそのまま使う。結果は見ない
                link.Resolve(IntPtr.Zero, SLR_NO_UI Or SLR_NOUPDATE Or SLR_NOSEARCH Or SLR_NOTRACK Or SLR_NOLINKINFO)
                Dim target As String = TargetPathOf(link)
                If String.IsNullOrEmpty(target) Then Return Nothing
                Return New ShortcutTarget(target, IsDirectory(target))
            Finally
                Marshal.ReleaseComObject(link)
            End Try
        End Function

        ''' <summary>
        ''' linkPath に記録されたリンク先のパスだけを、UI スレッドの外（STA）で読む（プレビューのファイル情報。M2-30a）。解決（Resolve）もリンク先の確かめもしない
        ''' （リンク先の共有が止まっていても待たされないため）。ファイルシステムのパスでないときは Nothing。読み込めない .lnk は、例外で終わる Task を返す。
        ''' .lnk 自身がクラウドのみなら呼ばない（読むとダウンロードされる。04 §9）。
        ''' </summary>
        Friend Shared Function ReadTargetPathAsync(linkPath As String) As Task(Of String)
            If String.IsNullOrEmpty(linkPath) Then Throw New ArgumentException("パスが空です。", NameOf(linkPath))
            Return StaWorker.RunAsync("ShellLinkResolver", Function() ReadTargetPath(linkPath))
        End Function

        Private Shared Function ReadTargetPath(linkPath As String) As String
            Dim link As IShellLinkW = DirectCast(Activator.CreateInstance(Type.GetTypeFromCLSID(CLSID_ShellLink)), IShellLinkW)
            Try
                ' シェル API なので、パスには \\?\ を付けない（04 §9）
                DirectCast(link, IPersistFile).Load(linkPath, STGM_READ)
                Return TargetPathOf(link)
            Finally
                Marshal.ReleaseComObject(link)
            End Try
        End Function

        ''' <summary>
        ''' linkPath を解決する前の確かめ（S-09・S-10。M4-321）。<c>.lnk</c> 自身の「インターネットから来た」印と、記録されたリンク先・アイコンの場所を、
        ''' 解決せずに読む（リンク先の確かめも、アイコンを取ることもしない）。UI スレッドの外（STA）で呼ぶ。印を読めない・.lnk を読み込めないときも、
        ''' 安全な側（<see cref="ShortcutInspection.IsMarked"/> が True、リンク先なし）にして返す。クラウドのみの .lnk は、読むとダウンロードされるので（04 §9）、一覧のアイコンでは呼ばない（個別に取る対象から外れている）。利用者が開く操作をしたときだけは呼ぶ（解決もするので、同じ）。
        ''' </summary>
        Friend Shared Function Inspect(linkPath As String) As ShortcutInspection
            Dim marked As Boolean
            Try
                marked = Core.Preview.HandlerPreview.IsBlockedZone(ZoneIdentifier.ReadMark(linkPath))
            Catch ex As IOException
                marked = True
            End Try
            Dim target As String = Nothing
            Dim iconLocation As String = Nothing
            Dim link As IShellLinkW = DirectCast(Activator.CreateInstance(Type.GetTypeFromCLSID(CLSID_ShellLink)), IShellLinkW)
            Try
                DirectCast(link, IPersistFile).Load(linkPath, STGM_READ)
                target = TargetPathOf(link)
                Dim buffer As New StringBuilder(MaxTargetLength)
                Dim iconIndex As Integer
                If link.GetIconLocation(buffer, buffer.Capacity, iconIndex) = 0 AndAlso buffer.Length > 0 Then iconLocation = buffer.ToString()
            Catch ex As Exception When TypeOf ex Is COMException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                ' 読めない（壊れている・アクセス拒否）。リンク先なしで返す（呼び出し側は印のあるものと同じに、OS に任せる）
                marked = True
            Finally
                Marshal.ReleaseComObject(link)
            End Try
            Return New ShortcutInspection(marked, target, iconLocation)
        End Function

        ''' <summary><see cref="Inspect"/> を STA スレッドで呼ぶ。</summary>
        Friend Shared Function InspectAsync(linkPath As String) As Task(Of ShortcutInspection)
            If String.IsNullOrEmpty(linkPath) Then Throw New ArgumentException("パスが空です。", NameOf(linkPath))
            Return StaWorker.RunAsync("ShellLinkResolver", Function() Inspect(linkPath))
        End Function

        ''' <summary>
        ''' リンク先のファイルシステムのパス。GetPath は MAX_PATH までしか返さないので、先に ID リストから長いパスのまま取る
        ''' （SHGetPathFromIDListEx）。ファイルシステムでないもの（コントロールパネルなど）は Nothing。
        ''' </summary>
        Private Shared Function TargetPathOf(link As IShellLinkW) As String
            Dim pidl As IntPtr = IntPtr.Zero
            If link.GetIDList(pidl) = 0 AndAlso pidl <> IntPtr.Zero Then
                Try
                    Dim longBuffer As New StringBuilder(MaxTargetLength)
                    If SHGetPathFromIDListEx(pidl, longBuffer, longBuffer.Capacity, 0UI) Then Return longBuffer.ToString()
                Finally
                    Marshal.FreeCoTaskMem(pidl)
                End Try
            End If
            ' ID リストがない・ファイルシステムでないときは、記録されたパスを見る（S_FALSE ならパスなし）
            Dim buffer As New StringBuilder(MaxTargetLength)
            Marshal.ThrowExceptionForHR(link.GetPath(buffer, buffer.Capacity, IntPtr.Zero, 0UI))
            Return If(buffer.Length = 0, Nothing, buffer.ToString())
        End Function

        <DllImport("shell32.dll", CharSet:=CharSet.Unicode, ExactSpelling:=True)>
        Private Shared Function SHGetPathFromIDListEx(pidl As IntPtr, <MarshalAs(UnmanagedType.LPWStr)> pszPath As StringBuilder, cchPath As Integer, uOpts As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        ''' <summary>リンク先がフォルダか（属性を読むだけなので、クラウドのみのものもダウンロードされない）。ない・読めないときは False。</summary>
        Private Shared Function IsDirectory(target As String) As Boolean
            Dim extended As String
            Try
                extended = LongPath.ToExtended(target)
            Catch ex As ArgumentException
                ' 相対パスや \\.\ で始まるものなど、フォルダとして開けない形。フォルダでないものとして .lnk のまま開かせる
                Return False
            End Try
            Return IO.Directory.Exists(extended)
        End Function

    End Class

    ''' <summary><see cref="ShellLinkResolver.Inspect"/> の結果（解決せずに読んだもの）。</summary>
    Friend NotInheritable Class ShortcutInspection

        Friend Sub New(isMarked As Boolean, targetPath As String, iconLocation As String)
            Me.IsMarked = isMarked
            Me.TargetPath = targetPath
            Me.IconLocation = iconLocation
        End Sub

        ''' <summary>.lnk 自身に「インターネットから来た」印がある（読めなかったときも True）。</summary>
        Friend ReadOnly Property IsMarked As Boolean

        ''' <summary>記録されたリンク先（ファイルシステムのパスでなければ Nothing）。</summary>
        Friend ReadOnly Property TargetPath As String

        ''' <summary>記録されたアイコンの場所（ファイルのパス。なければ Nothing）。</summary>
        Friend ReadOnly Property IconLocation As String

    End Class

    ''' <summary>ショートカットのリンク先。</summary>
    Friend NotInheritable Class ShortcutTarget

        Friend Sub New(path As String, isDirectory As Boolean)
            Me.Path = path
            Me.IsDirectory = isDirectory
        End Sub

        ''' <summary>リンク先のパス（\\?\ なし）。</summary>
        Friend ReadOnly Property Path As String

        ''' <summary>リンク先がフォルダで、今あるか。</summary>
        Friend ReadOnly Property IsDirectory As Boolean

    End Class

End Namespace
