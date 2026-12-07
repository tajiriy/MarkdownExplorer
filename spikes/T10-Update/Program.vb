Imports System.IO
Imports System.Net
Imports System.Net.Http
Imports System.Runtime.InteropServices
Imports System.Windows.Forms

''' <summary>
''' 技術検証 T10（M4-61a）。使い方: T10-Update.exe replace &lt;作業フォルダ&gt; | redirect &lt;URL&gt; | window。結果は標準出力に書く。
''' </summary>
Public Module Program

    <STAThread>
    Public Function Main(args As String()) As Integer
        If args.Length = 0 Then
            Console.WriteLine("使い方: replace <作業フォルダ> | redirect <URL> | window")
            Return 2
        End If
        Select Case args(0)
            Case "replace"
                Return CheckReplace(args(1))
            Case "redirect"
                Return CheckRedirect(args(1))
            Case "window"
                Return CheckWindow()
        End Select
        Return 2
    End Function

    ''' <summary>File.Replace: 退避先がすでにあるとき、置き換える先・退避先を相手が開いているときの動き。</summary>
    Private Function CheckReplace(folder As String) As Integer
        Directory.CreateDirectory(folder)
        Dim target As String = Path.Combine(folder, "a.dll")
        Dim source As String = Path.Combine(folder, "a.dll.new-update")
        Dim backup As String = Path.Combine(folder, "a.dll.old-update")
        ' 1. 退避先がすでにある
        File.WriteAllText(target, "old")
        File.WriteAllText(source, "new")
        File.WriteAllText(backup, "stale")
        Try
            File.Replace(source, target, backup)
            Console.WriteLine("1. 退避先がすでにある: 成功。target={0} backup={1} source あり={2}", File.ReadAllText(target), File.ReadAllText(backup), File.Exists(source))
        Catch ex As Exception
            Console.WriteLine("1. 退避先がすでにある: 失敗 {0}: {1}", ex.GetType().Name, ex.Message)
        End Try
        ' 2. 置き換える先を、ほかが読み取りで開いている（FileShare.Read のみ。削除を許さない）
        File.WriteAllText(target, "old2")
        File.WriteAllText(source, "new2")
        If File.Exists(backup) Then File.Delete(backup)
        Using holder As New FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read)
            Try
                File.Replace(source, target, backup)
                Console.WriteLine("2. 先を読み取りで開いている（削除不可）: 成功")
            Catch ex As Exception
                Console.WriteLine("2. 先を読み取りで開いている（削除不可）: 失敗 {0}: {1}", ex.GetType().Name, ex.Message)
            End Try
        End Using
        ' 3. 置き換える先を、削除を許して開いている（実行中の DLL の写像に近い）
        If Not File.Exists(source) Then File.WriteAllText(source, "new3")
        If File.Exists(backup) Then File.Delete(backup)
        Using holder As New FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read Or FileShare.Delete)
            Try
                File.Replace(source, target, backup)
                Console.WriteLine("3. 先を削除を許して開いている: 成功 target={0}", File.ReadAllText(target))
            Catch ex As Exception
                Console.WriteLine("3. 先を削除を許して開いている: 失敗 {0}: {1}", ex.GetType().Name, ex.Message)
            End Try
        End Using
        ' 4. 戻し: 退避先から名前を戻す（File.Replace の逆）
        File.WriteAllText(target, "new4")
        File.WriteAllText(backup, "old4")
        Try
            File.Replace(backup, target, Nothing)
            Console.WriteLine("4. 退避先から戻す（退避なし）: 成功 target={0} backup あり={1}", File.ReadAllText(target), File.Exists(backup))
        Catch ex As Exception
            Console.WriteLine("4. 退避先から戻す: 失敗 {0}: {1}", ex.GetType().Name, ex.Message)
        End Try
        Return 0
    End Function

    ''' <summary>net48 の HttpClient で、自動の転送を切って GET したときの答え（状態・Location）と、転送先を自分で追えること。</summary>
    Private Function CheckRedirect(url As String) As Integer
        Using handler As New HttpClientHandler() With {.AllowAutoRedirect = False, .UseProxy = True, .DefaultProxyCredentials = CredentialCache.DefaultCredentials},
              client As New HttpClient(handler) With {.Timeout = TimeSpan.FromSeconds(30)}
            client.DefaultRequestHeaders.UserAgent.ParseAdd("MarkdownExplorer-spike/0.1")
            Dim current As New Uri(url)
            For hop As Integer = 0 To 5
                Using response As HttpResponseMessage = client.GetAsync(current, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult()
                    Dim location As Uri = response.Headers.Location
                    Console.WriteLine("{0}. {1} {2} → {3}（大きさ {4}）", hop, CInt(response.StatusCode), current.Host,
                                      If(location Is Nothing, "-", location.Scheme & "://" & location.Host & "/..."), response.Content.Headers.ContentLength)
                    If CInt(response.StatusCode) < 300 OrElse CInt(response.StatusCode) >= 400 OrElse location Is Nothing Then Exit For
                    current = If(location.IsAbsoluteUri, location, New Uri(current, location))
                End Using
            Next
        End Using
        Console.WriteLine("TLS の既定: {0}", ServicePointManager.SecurityProtocol)
        Return 0
    End Function

    <DllImport("user32.dll")>
    Private Function GetForegroundWindow() As IntPtr
    End Function

    <DllImport("user32.dll")>
    Private Function GetWindow(hwnd As IntPtr, command As UInteger) As IntPtr
    End Function

    ''' <summary>アクティブなフォームの上に、持ち主のない「アクティブにしない」フォームを出したとき、前面に来るか・アクティブが移らないか。</summary>
    Private Function CheckWindow() As Integer
        Application.EnableVisualStyles()
        Dim main As New Form() With {.Text = "T10 main", .Width = 600, .Height = 400, .StartPosition = FormStartPosition.CenterScreen}
        Dim box As New TextBox() With {.Dock = DockStyle.Top}
        main.Controls.Add(box)
        AddHandler main.Shown,
            Sub()
                main.Activate()
                box.Focus()
                Dim timer As New Timer() With {.Interval = 800}
                AddHandler timer.Tick,
                    Sub()
                        timer.Stop()
                        Dim notice As New NoActivateForm() With {.Text = "T10 notice", .Width = 300, .Height = 200, .StartPosition = FormStartPosition.Manual,
                                                               .Location = New Drawing.Point(main.Left + 150, main.Top + 100), .ShowInTaskbar = True}
                        notice.Show()
                        Application.DoEvents()
                        Dim foreground As IntPtr = GetForegroundWindow()
                        Console.WriteLine("前面: {0}（main={1} notice={2}）", foreground, main.Handle, notice.Handle)
                        Console.WriteLine("main がアクティブのまま: {0}、入力欄にフォーカス: {1}", foreground = main.Handle, box.Focused)
                        ' Z 順: notice から下へたどって main に当たれば、notice が上
                        Dim walker As IntPtr = notice.Handle
                        Dim above As Boolean = False
                        For i As Integer = 0 To 500
                            walker = GetWindow(walker, 2) ' GW_HWNDNEXT
                            If walker = IntPtr.Zero Then Exit For
                            If walker = main.Handle Then above = True : Exit For
                        Next
                        Console.WriteLine("notice は main より上: {0}", above)
                        notice.Close()
                        main.Close()
                    End Sub
                timer.Start()
            End Sub
        Application.Run(main)
        Return 0
    End Function

    ''' <summary>表示しても、アクティブにしないフォーム。</summary>
    Private NotInheritable Class NoActivateForm
        Inherits Form

        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property
    End Class

End Module
