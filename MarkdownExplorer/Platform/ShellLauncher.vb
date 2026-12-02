Imports System.ComponentModel
Imports System.Runtime.InteropServices
Imports System.Threading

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

        Private Const SEE_MASK_NOASYNC As UInteger = &H100UI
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
            Dim completion As New TaskCompletionSource(Of Boolean)()
            Dim worker As New Thread(
                Sub()
                    Try
                        Dim info As New SHELLEXECUTEINFO With {
                            .cbSize = Marshal.SizeOf(GetType(SHELLEXECUTEINFO)),
                            .fMask = SEE_MASK_NOASYNC,
                            .hwnd = owner,
                            .lpFile = path,
                            .lpDirectory = WorkingDirectoryFor(path),
                            .nShow = SW_SHOWNORMAL}
                        If ShellExecuteEx(info) Then
                            completion.SetResult(True)
                        Else
                            Dim errorCode As Integer = Marshal.GetLastWin32Error()
                            If errorCode = ERROR_CANCELLED Then
                                completion.SetResult(False)
                            ElseIf errorCode = 0 Then
                                ' 失敗の一部では GetLastError が設定されず、hInstApp に SE_ERR_*（32 以下）だけが入る
                                completion.SetException(New Win32Exception(0, String.Format("開けませんでした（ShellExecuteEx のエラー {0}）", info.hInstApp.ToInt64())))
                            Else
                                completion.SetException(New Win32Exception(errorCode))
                            End If
                        End If
                    Catch ex As Exception
                        completion.SetException(ex)
                    End Try
                End Sub) With {.IsBackground = True, .Name = "ShellLauncher"}
            worker.SetApartmentState(ApartmentState.STA)
            worker.Start()
            Return completion.Task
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
