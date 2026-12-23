Imports System.ComponentModel
Imports System.Runtime.InteropServices

Namespace Platform

    ''' <summary>
    ''' 関連付けられたアプリで開く（04 §9 の「開く」、M1-14）。<c>ShellExecuteEx</c> はファイルを読んだり、DDE で待ったりするので、
    ''' UI スレッドでは呼ばず、呼ぶたびに作る STA スレッドで呼ぶ（04 §14）。スレッドは呼んだ後すぐに終わるので、
    ''' <c>SEE_MASK_NOASYNC</c> を付けて、OS が裏で続ける処理を待ってから戻らせる（Microsoft の説明）。
    ''' シェル API なので、パスには \\?\ を付けない（04 §9）。
    ''' </summary>
    Friend NotInheritable Class ShellLauncher

        Private Sub New()
        End Sub

        <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode)>
        Friend Structure SHELLEXECUTEINFO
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

        Private Const SEE_MASK_NOASYNC As UInteger = &H100UI
        Friend Const SEE_MASK_INVOKEIDLIST As UInteger = &HCUI
        Private Const SW_SHOWNORMAL As Integer = 1
        Private Const ERROR_CANCELLED As Integer = 1223

        <DllImport("shell32.dll", CharSet:=CharSet.Unicode, EntryPoint:="ShellExecuteExW", ExactSpelling:=True, SetLastError:=True)>
        Private Shared Function ShellExecuteEx(ByRef info As SHELLEXECUTEINFO) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        ''' <summary>
        ''' path を既定の動詞で開く。owner は、OS が出すダイアログ（関連付けがないときの「アプリを選ぶ」など）の親。
        ''' 開けなかったら <see cref="Win32Exception"/> で終わる Task を返す。利用者が取り消した（アプリを選ぶ画面を閉じた、
        ''' 確認で「いいえ」を選んだ）ときは、失敗にしない。
        ''' </summary>
        Friend Shared Function OpenAsync(path As String, owner As IntPtr) As Task
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            Return StaWorker.RunAsync("ShellLauncher", Function() Open(path, owner))
        End Function

        ''' <summary>
        ''' http(s)・mailto の URL を既定のアプリ（ブラウザ・メール）で開く（利用者がリンクを押したときだけ呼ぶ。アプリ自身は通信しない。01 §7.2・04 §7.1）。
        ''' 作業フォルダは指定しない。環境変数は展開しない（<c>SEE_MASK_DOENVSUBST</c> を付けないので、URL の中の <c>%…%</c> はそのまま渡る。M2-26）。
        ''' </summary>
        Friend Shared Function OpenUrlAsync(url As String, owner As IntPtr) As Task
            If String.IsNullOrEmpty(url) OrElse Not (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) OrElse url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) OrElse
                                                    url.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) Then
                Throw New ArgumentException("http(s)・mailto の URL ではありません: " & url, NameOf(url))
            End If
            Return StaWorker.RunAsync("ShellLauncher", Function() Execute(url, Nothing, owner))
        End Function

        ''' <summary>
        ''' Windows の設定画面（<c>ms-settings:</c> の URI）を開く（利用者がボタンを押したときだけ。「既定のアプリ」の設定。02 §9、M2-60）。
        ''' </summary>
        Friend Shared Function OpenSystemSettingsAsync(uri As String, owner As IntPtr) As Task
            If String.IsNullOrEmpty(uri) OrElse Not uri.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase) Then
                Throw New ArgumentException("Windows の設定画面の URI ではありません: " & uri, NameOf(uri))
            End If
            Return StaWorker.RunAsync("ShellLauncher", Function() Execute(uri, Nothing, owner))
        End Function

        ''' <summary>STA スレッドで呼ぶ。開いたら True、利用者が取り消したら False。</summary>
        Private Shared Function Open(path As String, owner As IntPtr) As Boolean
            Return Execute(path, WorkingDirectoryFor(path), owner)
        End Function

        ''' <summary>
        ''' フォルダ folder を、標準エクスプローラで開く（<c>explore</c> の動詞。フォルダの既定の動詞〔<c>open</c>〕は、ほかのファイル管理のアプリに
        ''' 差し替えられていることがあるため。M3-20）。開けなかったら <see cref="Win32Exception"/> で終わる Task を返す。
        ''' </summary>
        Friend Shared Function ExploreAsync(folder As String, owner As IntPtr) As Task
            If String.IsNullOrEmpty(folder) Then Throw New ArgumentException("パスが空です。", NameOf(folder))
            Return StaWorker.RunAsync("ShellLauncher", Function() Execute(folder, Nothing, owner, "explore"))
        End Function

        ''' <summary>
        ''' STA スレッドで呼ぶ。target を verb（Nothing なら既定）の動詞で開く。開いたら True、利用者が取り消したら False。
        ''' ファイル・フォルダは、パスの文字列ではなく PIDL（<c>SHParseDisplayName</c>）で渡す（<c>SEE_MASK_INVOKEIDLIST</c>）。文字列で渡すと、
        ''' <c>ShellExecuteEx</c> は拡張子のないパスに <c>.cmd</c>・<c>.exe</c> などを足して探し、隣の同名の実行ファイルを走らせる
        ''' （<c>gradlew</c> と <c>gradlew.bat</c> など。S-02。M4-318）。URL（http・mailto・ms-settings）は、ファイルではないので文字列で渡す。
        ''' </summary>
        Private Shared Function Execute(target As String, directory As String, owner As IntPtr, Optional verb As String = Nothing) As Boolean
            Dim pidl As IntPtr = IntPtr.Zero
            Try
                Dim info As SHELLEXECUTEINFO = Prepare(target, directory, owner, verb, pidl)
                If ShellExecuteEx(info) Then Return True
                Dim errorCode As Integer = Marshal.GetLastWin32Error()
                If errorCode = ERROR_CANCELLED Then Return False
                ' 失敗の一部では GetLastError が設定されず、hInstApp に SE_ERR_*（32 以下）だけが入る
                If errorCode = 0 Then Throw New Win32Exception(0, String.Format("開けませんでした（ShellExecuteEx のエラー {0}）", info.hInstApp.ToInt64()))
                Throw New Win32Exception(errorCode)
            Finally
                ShellItemIds.Free(pidl)
            End Try
        End Function

        ''' <summary>
        ''' <c>ShellExecuteEx</c> に渡す中身を作る（OS はまだ呼ばない）。ファイル・フォルダは PIDL（pidl に返す。呼び出し側が <see cref="ShellItemIds.Free"/> で解放する）、
        ''' URL は文字列で入れる。単体テストは、ここまでを確かめる（<c>ShellExecuteEx</c> を呼ぶと、関連付けのないファイルでは OS の「アプリを選ぶ」の窓が
        ''' 利用者の画面に出る。<c>SEE_MASK_FLAG_NO_UI</c> を付けても出るので、テストからは呼ばない）。
        ''' </summary>
        Friend Shared Function Prepare(target As String, directory As String, owner As IntPtr, verb As String, ByRef pidl As IntPtr) As SHELLEXECUTEINFO
            Dim info As New SHELLEXECUTEINFO With {
                .cbSize = Marshal.SizeOf(GetType(SHELLEXECUTEINFO)),
                .fMask = SEE_MASK_NOASYNC,
                .lpVerb = verb,
                .hwnd = owner,
                .lpDirectory = directory,
                .nShow = SW_SHOWNORMAL}
            If IsUrl(target) Then
                info.lpFile = target
            Else
                pidl = ParseToPidl(target)
                info.lpIDList = pidl
                info.fMask = info.fMask Or SEE_MASK_INVOKEIDLIST
            End If
            Return info
        End Function

        ''' <summary>path の PIDL。作れなければ、HRESULT に対応する Win32 のエラー（ファイルがないなど）の <see cref="Win32Exception"/>（呼び出し側の「想定内」の扱いに合わせる）。</summary>
        Private Shared Function ParseToPidl(path As String) As IntPtr
            Try
                Return ShellItemIds.Parse(path)
            Catch ex As Exception When Not TypeOf ex Is OutOfMemoryException
                ' ThrowExceptionForHR は HRESULT によって型の違う例外（FileNotFoundException・UnauthorizedAccessException・ArgumentException・COMException など）にする。
                ' 型によらず HRESULT から作り直し、呼び出し側が「想定内」とする Win32Exception にそろえる。0x8007xxxx は Win32 エラーの HRESULT
                If (ex.HResult And &HFFFF0000) = &H80070000 Then Throw New Win32Exception(ex.HResult And &HFFFF)
                Throw New Win32Exception(0, "開けませんでした（" & ex.Message & "）")
            End Try
        End Function

        ''' <summary>文字列で渡す対象（URL・ms-settings の URI）か。ドライブ文字のパス（<c>C:\</c>）をスキームと取り違えないよう、スキームは 2 文字以上とする。</summary>
        Private Shared Function IsUrl(target As String) As Boolean
            Dim colon As Integer = target.IndexOf(":"c)
            If colon < 2 Then Return False
            For i As Integer = 0 To colon - 1
                Dim c As Char = target(i)
                If Not (Char.IsLetterOrDigit(c) OrElse c = "+"c OrElse c = "-"c OrElse c = "."c) Then Return False
            Next
            Return True
        End Function

        ''' <summary>
        ''' 開くアプリの作業フォルダ（標準エクスプローラと同じく、ファイルのあるフォルダ）。プロセスの作業フォルダは長いパスにできないので、
        ''' 長いときは指定しない（OS の既定に任せる）。
        ''' </summary>
        Private Shared Function WorkingDirectoryFor(path As String) As String
            Dim directory As String = IO.Path.GetDirectoryName(path)
            If directory Is Nothing OrElse directory.Length >= MaxWorkingDirectoryLength Then Return Nothing
            Return directory
        End Function

        ''' <summary>作業フォルダの長さの上限（MAX_PATH から、末尾の区切りと終端の分を引いたもの）。</summary>
        Private Const MaxWorkingDirectoryLength As Integer = 258

    End Class

End Namespace
