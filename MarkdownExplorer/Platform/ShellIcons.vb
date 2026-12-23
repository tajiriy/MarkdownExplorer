Imports System.Collections.Concurrent
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Threading

Namespace Platform

    ''' <summary>
    ''' OS のアイコンと種類の名前（04 §9、M1-12）。アイコンはシステムのイメージリスト（小さいアイコン）の番号で扱い、一覧にそのまま貼る。
    ''' シェル API には \\?\ を付けずに渡す（04 §9）。
    ''' </summary>
    Friend NotInheritable Class ShellIcons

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

        Private Const SHGFI_SMALLICON As UInteger = &H1UI
        Private Const SHGFI_ICON As UInteger = &H100UI
        Private Const SHGFI_DISPLAYNAME As UInteger = &H200UI
        Private Const SHGFI_USEFILEATTRIBUTES As UInteger = &H10UI
        Private Const SHGFI_TYPENAME As UInteger = &H400UI
        Private Const SHGFI_SYSICONINDEX As UInteger = &H4000UI
        Private Const FILE_ATTRIBUTE_DIRECTORY As UInteger = &H10UI
        Private Const FILE_ATTRIBUTE_NORMAL As UInteger = &H80UI

        <DllImport("shell32.dll", CharSet:=CharSet.Unicode, EntryPoint:="SHGetFileInfoW", ExactSpelling:=True)>
        Private Shared Function SHGetFileInfo(pszPath As String, dwFileAttributes As UInteger, ByRef psfi As SHFILEINFO, cbFileInfo As UInteger, uFlags As UInteger) As IntPtr
        End Function

        Private Const SHGFI_PIDL As UInteger = &H8UI

        <DllImport("shell32.dll", CharSet:=CharSet.Unicode, EntryPoint:="SHGetFileInfoW", ExactSpelling:=True)>
        Private Shared Function SHGetFileInfo(pidl As IntPtr, dwFileAttributes As UInteger, ByRef psfi As SHFILEINFO, cbFileInfo As UInteger, uFlags As UInteger) As IntPtr
        End Function

        <DllImport("user32.dll", ExactSpelling:=True)>
        Private Shared Function DestroyIcon(hIcon As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        Private Shared ReadOnly InfoSize As UInteger = CUInt(Marshal.SizeOf(GetType(SHFILEINFO)))

        Private Const ILD_TRANSPARENT As UInteger = &H1UI
        Private Const ILD_SELECTED As UInteger = &H4UI

        <DllImport("comctl32.dll", ExactSpelling:=True)>
        Private Shared Function ImageList_Draw(himl As IntPtr, i As Integer, hdcDst As IntPtr, x As Integer, y As Integer, fStyle As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        ''' <summary>システムのイメージリスト（小さいアイコン。プロセスで共有なので、壊さない）。</summary>
        Private Shared _smallImageList As IntPtr

        <DllImport("user32.dll", ExactSpelling:=True)>
        Private Shared Function GetSystemMetricsForDpi(nIndex As Integer, dpi As UInteger) As Integer
        End Function

        <DllImport("comctl32.dll", ExactSpelling:=True)>
        Private Shared Function ImageList_GetIconSize(himl As IntPtr, ByRef cx As Integer, ByRef cy As Integer) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("user32.dll", ExactSpelling:=True)>
        Private Shared Function DrawIconEx(hdc As IntPtr, xLeft As Integer, yTop As Integer, hIcon As IntPtr, cxWidth As Integer, cyWidth As Integer, istepIfAniCur As UInteger, hbrFlickerFreeDraw As IntPtr, diFlags As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        Private Const SM_CXSMICON As Integer = 49
        Private Const SM_CYSMICON As Integer = 50
        Private Const DI_NORMAL As UInteger = &H3UI

        ''' <summary>
        ''' 小さいアイコンの大きさ（その DPI での画素。96 DPI で 16、144 DPI で 24）。<c>SystemInformation.SmallIconSize</c> は、システムの DPI（主のモニターの拡大率）の
        ''' 大きさのままなので、拡大率の違うモニターのウィンドウでは、そのウィンドウの DPI（<c>DeviceDpi</c>）でこちらを使う（M4-370）。
        ''' </summary>
        Friend Shared Function SmallIconSize(dpi As Integer) As Size
            If dpi <= 0 Then Return SystemInformation.SmallIconSize
            Dim width As Integer = GetSystemMetricsForDpi(SM_CXSMICON, CUInt(dpi))
            Dim height As Integer = GetSystemMetricsForDpi(SM_CYSMICON, CUInt(dpi))
            If width <= 0 OrElse height <= 0 Then Return SystemInformation.SmallIconSize
            Return New Size(width, height)
        End Function

        ''' <summary>
        ''' システムのイメージリストの小さいアイコン index を、graphics の (x, y) に size の大きさで描く（自分で描く一覧の行。M1-85）。selected なら、選んだ行と同じく
        ''' 色を重ねる。システムのイメージリストの絵（システムの DPI の大きさ）と size が違うとき（拡大率の違うモニターのウィンドウ。M4-370）は、絵を取り出して
        ''' size に縮めて描く（色を重ねない）。UI スレッドで呼ぶ。
        ''' </summary>
        Friend Shared Sub DrawSmallIcon(graphics As Graphics, index As Integer, x As Integer, y As Integer, selected As Boolean, size As Size)
            If index < 0 Then Return
            Dim list As IntPtr = SmallImageList()
            If list = IntPtr.Zero Then Return
            Dim nativeWidth As Integer
            Dim nativeHeight As Integer
            If ImageList_GetIconSize(list, nativeWidth, nativeHeight) AndAlso nativeWidth > 0 AndAlso (nativeWidth <> size.Width OrElse nativeHeight <> size.Height) Then
                ' 選んだ行の色の重ねは、絵を取り出すときに付ける（ImageList_GetIcon は、描くときと同じ印を受け付ける）
                Dim icon As IntPtr = ImageList_GetIcon(list, index, ILD_TRANSPARENT Or If(selected, ILD_SELECTED, 0UI))
                If icon = IntPtr.Zero Then Return
                Dim scaledDc As IntPtr = graphics.GetHdc()
                Try
                    DrawIconEx(scaledDc, x, y, icon, size.Width, size.Height, 0UI, IntPtr.Zero, DI_NORMAL)
                Finally
                    graphics.ReleaseHdc(scaledDc)
                    DestroyIcon(icon)
                End Try
                Return
            End If
            Dim hdc As IntPtr = graphics.GetHdc()
            Try
                ImageList_Draw(list, index, hdc, x, y, ILD_TRANSPARENT Or If(selected, ILD_SELECTED, 0UI))
            Finally
                graphics.ReleaseHdc(hdc)
            End Try
        End Sub

        ''' <summary>
        ''' システムのイメージリスト（小さいアイコン）。取れなければ IntPtr.Zero。最初の 1 回は、ほかのスレッドがアイコンを問い合わせる前に UI スレッドで
        ''' 呼んでおく（シェルがイメージリストを用意している間に、ほかのスレッドが SHGetFileInfo でアイコンを取ると、アイコンが返らないことがある。M4-34a）。
        ''' </summary>
        Friend Shared Function SmallImageList() As IntPtr
            If _smallImageList = IntPtr.Zero Then
                Dim info As New SHFILEINFO()
                _smallImageList = SHGetFileInfo("file", FILE_ATTRIBUTE_NORMAL, info, InfoSize, SHGFI_SYSICONINDEX Or SHGFI_SMALLICON Or SHGFI_USEFILEATTRIBUTES)
            End If
            Return _smallImageList
        End Function

        ''' <summary>
        ''' 拡張子（<see cref="Core.FileSystem.IconKey"/> のキー）ごとのアイコンの番号と種類の名前。ファイルに触れない（SHGFI_USEFILEATTRIBUTES）。
        ''' </summary>
        Friend Shared Function ForKey(key As String) As ShellIconInfo
            Dim isFolder As Boolean = key = Core.FileSystem.IconKey.Folder
            Dim info As New SHFILEINFO()
            Dim result As IntPtr = SHGetFileInfo(If(isFolder, "folder", "file" & key), If(isFolder, FILE_ATTRIBUTE_DIRECTORY, FILE_ATTRIBUTE_NORMAL), info, InfoSize,
                                                 SHGFI_SYSICONINDEX Or SHGFI_SMALLICON Or SHGFI_TYPENAME Or SHGFI_USEFILEATTRIBUTES)
            If result = IntPtr.Zero Then Return New ShellIconInfo(-1, "")
            Return New ShellIconInfo(info.iIcon, info.szTypeName)
        End Function

        ''' <summary>
        ''' シェルの項目（<c>shell:::{CLSID}</c> の名前や、フォルダのパス）の小さいアイコンの絵（サイドバーの節の見出し。03 §4。M4-37）。シェルの項目を
        ''' 読み込むので、UI スレッドからは呼ばず、STA スレッドで呼ぶ。その Windows にない項目なら COMException など。アイコンがなければ Nothing。
        ''' 絵は呼び出し側が Dispose する。
        ''' </summary>
        Friend Shared Function SmallImageForShellName(shellName As String) As Bitmap
            Dim pidl As IntPtr = ShellItemIds.Parse(shellName)
            Try
                Dim info As New SHFILEINFO()
                Dim result As IntPtr = SHGetFileInfo(pidl, 0UI, info, InfoSize, SHGFI_PIDL Or SHGFI_ICON Or SHGFI_SMALLICON)
                If result = IntPtr.Zero OrElse info.hIcon = IntPtr.Zero Then Return Nothing
                Try
                    Using icon As Icon = Icon.FromHandle(info.hIcon)
                        Return icon.ToBitmap()
                    End Using
                Finally
                    DestroyIcon(info.hIcon)
                End Try
            Finally
                ShellItemIds.Free(pidl)
            End Try
        End Function

        ''' <summary>
        ''' 種類（<see cref="Core.FileSystem.IconKey"/> のキー）の小さいアイコンの絵（サイドバーのピンなど。M1-92）。ファイルに触れない（SHGFI_USEFILEATTRIBUTES）が、
        ''' 種類のアイコンの処理を読み込むことがあるので、UI スレッドからは呼ばず、STA スレッドで呼ぶ。取れなければ Nothing。絵は呼び出し側が Dispose する。
        ''' </summary>
        Friend Shared Function SmallImageForKey(key As String) As Bitmap
            Dim isFolder As Boolean = key = Core.FileSystem.IconKey.Folder
            Dim info As New SHFILEINFO()
            Dim result As IntPtr = SHGetFileInfo(If(isFolder, "folder", "file" & key), If(isFolder, FILE_ATTRIBUTE_DIRECTORY, FILE_ATTRIBUTE_NORMAL), info, InfoSize,
                                                 SHGFI_ICON Or SHGFI_SMALLICON Or SHGFI_USEFILEATTRIBUTES)
            If result = IntPtr.Zero OrElse info.hIcon = IntPtr.Zero Then Return Nothing
            Try
                Using icon As Icon = Icon.FromHandle(info.hIcon)
                    Return icon.ToBitmap()
                End Using
            Finally
                DestroyIcon(info.hIcon)
            End Try
        End Function

        Private Const SHIL_EXTRALARGE As Integer = 2
        Private Shared ReadOnly IID_IImageList As New Guid("46EB5926-582E-4017-9FDF-E8998DAA0950")

        <DllImport("shell32.dll", EntryPoint:="SHGetImageList", ExactSpelling:=True)>
        Private Shared Function SHGetImageList(iImageList As Integer, ByRef riid As Guid, ByRef ppv As IntPtr) As Integer
        End Function

        <DllImport("comctl32.dll", ExactSpelling:=True)>
        Private Shared Function ImageList_GetIcon(himl As IntPtr, i As Integer, flags As UInteger) As IntPtr
        End Function

        ''' <summary>
        ''' 種類（<see cref="Core.FileSystem.IconKey"/> のキー）の大きいアイコン（48px の「特大」のイメージリスト。プレビューのファイル情報。M2-30）。
        ''' ファイルに触れない（SHGFI_USEFILEATTRIBUTES）が、種類のアイコンの処理を読み込むことがあるので、UI スレッドからは呼ばず、STA スレッドで呼ぶ。
        ''' 取れなければ Nothing。絵は呼び出し側が Dispose する。
        ''' </summary>
        Friend Shared Function LargeImageForKey(key As String) As Bitmap
            Dim info As ShellIconInfo = ForKey(key)
            If info.Index < 0 Then Return Nothing
            Dim iid As Guid = IID_IImageList
            Dim imageList As IntPtr = IntPtr.Zero
            If SHGetImageList(SHIL_EXTRALARGE, iid, imageList) <> 0 OrElse imageList = IntPtr.Zero Then Return Nothing
            Try
                ' IImageList は HIMAGELIST としても使える
                Dim handle As IntPtr = ImageList_GetIcon(imageList, info.Index, ILD_TRANSPARENT)
                If handle = IntPtr.Zero Then Return Nothing
                Try
                    Using icon As Icon = Icon.FromHandle(handle)
                        Return icon.ToBitmap()
                    End Using
                Finally
                    DestroyIcon(handle)
                End Try
            Finally
                Marshal.Release(imageList)
            End Try
        End Function

        ''' <summary>
        ''' ドライブの表示名（「ローカル ディスク (C:)」など）と小さいアイコン（M1-23）、種類の名前とシステムのイメージリストのアイコンの番号（ドライブの一覧。
        ''' 02 §5.7。M4-268）。ドライブに問い合わせる（切断したネットワークドライブでは待たされる）ので、UI スレッドから呼ばず、STA スレッドで呼ぶ。
        ''' 取れなければ Nothing。アイコンは呼び出し側が Dispose する。
        ''' </summary>
        Friend Shared Function ForDrive(root As String) As ShellDriveInfo
            Dim info As New SHFILEINFO()
            ' SHGFI_ICON で、アイコンの番号（システムのイメージリストの）も iIcon に入る
            Dim result As IntPtr = SHGetFileInfo(root, 0UI, info, InfoSize, SHGFI_DISPLAYNAME Or SHGFI_ICON Or SHGFI_SMALLICON Or SHGFI_TYPENAME)
            If result = IntPtr.Zero Then Return Nothing
            Dim iconIndex As Integer = If(info.hIcon <> IntPtr.Zero, info.iIcon, -1)
            Dim image As Bitmap = Nothing
            If info.hIcon <> IntPtr.Zero Then
                Try
                    Using icon As Icon = Icon.FromHandle(info.hIcon)
                        image = icon.ToBitmap()
                    End Using
                Finally
                    DestroyIcon(info.hIcon)
                End Try
            End If
            Return New ShellDriveInfo(info.szDisplayName, image, info.szTypeName, iconIndex)
        End Function

        ''' <summary>ファイルから個別にアイコンの番号を取る（ファイルを読む。UI スレッドから呼ばない）。取れなければ -1。</summary>
        Friend Shared Function IndexForFile(path As String) As Integer
            Dim info As New SHFILEINFO()
            Dim result As IntPtr = SHGetFileInfo(path, 0UI, info, InfoSize, SHGFI_SYSICONINDEX Or SHGFI_SMALLICON)
            Return If(result = IntPtr.Zero, -1, info.iIcon)
        End Function

    End Class

    ''' <summary>ドライブの表示名と小さいアイコン（取れなければ Nothing）、種類の名前（取れなければ空）とアイコンの番号（取れなければ -1）。</summary>
    Friend NotInheritable Class ShellDriveInfo

        Friend Sub New(displayName As String, image As Bitmap, typeName As String, iconIndex As Integer)
            Me.DisplayName = displayName
            Me.Image = image
            Me.TypeName = typeName
            Me.IconIndex = iconIndex
        End Sub

        Friend ReadOnly Property DisplayName As String
        Friend ReadOnly Property Image As Bitmap
        Friend ReadOnly Property TypeName As String
        Friend ReadOnly Property IconIndex As Integer

    End Class

    ''' <summary>アイコンの番号（システムのイメージリスト）と、種類の名前。</summary>
    Friend NotInheritable Class ShellIconInfo

        Friend Sub New(index As Integer, typeName As String)
            Me.Index = index
            Me.TypeName = typeName
        End Sub

        Friend ReadOnly Property Index As Integer
        Friend ReadOnly Property TypeName As String

    End Class

    ''' <summary>
    ''' ファイルごとのアイコンを、専用の STA スレッドで取る（シェル API は COM を使うため STA で呼ぶ。ファイルを読むので UI スレッドで呼ばない）。
    ''' 結果は、作ったときに渡した同期コンテキスト（UI スレッド）で知らせる。
    ''' </summary>
    Friend NotInheritable Class PerFileIconLoader
        Implements IDisposable

        Private ReadOnly _queue As New BlockingCollection(Of Tuple(Of String, Integer))()
        Private ReadOnly _context As SynchronizationContext
        Private ReadOnly _loaded As Action(Of String, Integer)
        Private ReadOnly _worker As Thread
        ''' <summary>世代（フォルダを移るたびに上げる）。古い世代の要求は取らずに捨てる。</summary>
        Private _generation As Integer
        Private _disposed As Integer

        ''' <summary>loaded（パス、アイコンの番号）は UI スレッドで呼ばれる（今の世代の結果だけ）。</summary>
        Friend Sub New(loaded As Action(Of String, Integer))
            _context = SynchronizationContext.Current
            If _context Is Nothing Then Throw New InvalidOperationException("UI スレッドで作る。")
            _loaded = loaded
            _worker = New Thread(AddressOf Work) With {.IsBackground = True, .Name = "PerFileIconLoader", .Priority = ThreadPriority.BelowNormal}
            _worker.SetApartmentState(ApartmentState.STA)
            _worker.Start()
        End Sub

        ''' <summary>それまでの要求を捨てる（フォルダを移ったとき。待っている要求の後ろに、新しいフォルダの要求が並ばないように）。</summary>
        Friend Sub Reset()
            Interlocked.Increment(_generation)
        End Sub

        ''' <summary>アイコンを取るファイルを足す（重複は呼び出し側で除く）。</summary>
        Friend Sub Request(path As String)
            If Volatile.Read(_disposed) = 0 Then _queue.Add(Tuple.Create(path, Volatile.Read(_generation)))
        End Sub

        Private Sub Work()
            For Each request As Tuple(Of String, Integer) In _queue.GetConsumingEnumerable()
                If Volatile.Read(_disposed) <> 0 Then Exit For
                If request.Item2 <> Volatile.Read(_generation) Then Continue For
                Dim index As Integer = -1
                Try
                    index = If(UseExtensionIcon(request.Item1), ShellIcons.ForKey(".lnk").Index, ShellIcons.IndexForFile(request.Item1))
                Catch ex As Exception
                    ' アイコンが取れなくても、拡張子のアイコンのまま続ける（スレッドを終わらせない）
                    PlatformLog.Current.Write(Core.Logging.LogLevel.Warning, "アイコンを取れなかった: " & request.Item1, ex)
                End Try
                Dim generation As Integer = request.Item2
                Try
                    _context.Post(
                        Sub(state)
                            If Volatile.Read(_disposed) = 0 AndAlso generation = Volatile.Read(_generation) Then _loaded(request.Item1, index)
                        End Sub, Nothing)
                Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ObjectDisposedException
                    ' UI スレッド（のコントロール）が終わった後は、知らせる先がない。このスレッドを終わらせる（未処理の例外で、終了時に異常終了しない。B-PF-05。M4-322）
                    Exit For
                End Try
            Next
        End Sub

        ''' <summary>
        ''' ショートカット（.lnk）のアイコンを、ファイルから取らず拡張子のアイコンにとどめるか（印がある・アイコンの場所やリンク先が UNC のとき。ファイルから取ると、
        ''' その共有へつながりうる。S-10。M4-321）。.lnk の読み込みは、このスレッド（UI スレッドの外）で行う。読めないときもとどめる。
        ''' </summary>
        Private Shared Function UseExtensionIcon(path As String) As Boolean
            If Not path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) Then Return False
            Try
                Dim inspection As ShortcutInspection = ShellLinkResolver.Inspect(path)
                Return Core.FileSystem.ShortcutPolicy.UseExtensionIcon(inspection.IsMarked, inspection.IconLocation, inspection.TargetPath)
            Catch ex As Exception
                PlatformLog.Current.Write(Core.Logging.LogLevel.Warning, "ショートカットを確かめられなかったので、拡張子のアイコンにする: " & path, ex)
                Return True
            End Try
        End Function

        ''' <summary>待っている要求を捨てて、スレッドを終わらせる（取っている途中の 1 件は終わるまで待たない）。</summary>
        Public Sub Dispose() Implements IDisposable.Dispose
            If Interlocked.Exchange(_disposed, 1) = 0 Then _queue.CompleteAdding()
        End Sub

    End Class

End Namespace
