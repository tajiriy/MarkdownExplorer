Imports Microsoft.VisualBasic.ApplicationServices

Namespace My

    ''' <summary>
    ''' VB のアプリケーションフレームワークのイベント（T8）。
    ''' 単一インスタンス（IsSingleInstance）と終了の条件（AfterMainFormCloses）は Application.myapp で設定している。
    ''' MainForm は常に非表示の HostForm にし、見えるウィンドウは HostForm が引数に従って開く。
    ''' </summary>
    Partial Friend Class MyApplication

        Private Sub MyApplication_Startup(sender As Object, e As StartupEventArgs) Handles Me.Startup
            SpikeLog.Write(String.Format("Startup（プロセスの起動から {0:F0} ms）: {1}", SpikeLog.SinceProcessStart(), String.Join(" ", e.CommandLine)))
            ' 関連付けの登録・解除・状態の表示（M0-35）は、ウィンドウを開かずに終わる
            If RunAssociationCommand(e.CommandLine) Then
                e.Cancel = True
                Return
            End If
            ' 比べるための別の方法: Startup の中で MainForm を差し替える（自動生成の OnCreateMainForm を通らずに済むかを確かめる）
            If e.CommandLine.Contains("--direct") Then
                Me.MainForm = New DocumentForm(SpikeOptions.Parse(e.CommandLine))
                SpikeLog.Write("Startup で MainForm を DocumentForm に差し替えた")
            End If
        End Sub

        ''' <summary>2 つ目のプロセスから引数が届いた。2 つ目のプロセスは、渡し終えるとすぐに終わる。</summary>
        Private Sub MyApplication_StartupNextInstance(sender As Object, e As StartupNextInstanceEventArgs) Handles Me.StartupNextInstance
            ' 隠しの HostForm を前面に出そうとしないようにする（開いたウィンドウを前面に出すのは HostForm が行う）
            e.BringToForeground = False
            SpikeLog.Write(String.Format("StartupNextInstance（スレッド {0}、UI スレッド {1}）: {2}",
                                         Threading.Thread.CurrentThread.ManagedThreadId, Not MainForm.InvokeRequired, String.Join(" ", e.CommandLine)))
            ' ほかの T8 が動いているときに関連付けのコマンドを実行した場合も、ウィンドウは開かない
            If RunAssociationCommand(e.CommandLine) Then Return
            Dim host As HostForm = TryCast(MainForm, HostForm)
            If host IsNot Nothing Then host.OpenDocument(SpikeOptions.Parse(e.CommandLine))
        End Sub

        ''' <summary>
        ''' 関連付けのコマンドなら実行して True を返す（M0-35）。
        '''   --association-status   今の状態を記録する（読むだけ）
        '''   --register [--dry-run]    登録する（--dry-run なら、書き込む内容を記録するだけ）。登録したら「既定のアプリ」の設定画面を開く
        '''   --unregister [--dry-run]  解除する（--dry-run なら、消す内容を記録するだけ）
        ''' --dry-run のない登録・解除はユーザーの環境（HKCU のレジストリ）を変えるので、ユーザーが実行する（07 §3）。
        ''' </summary>
        Private Function RunAssociationCommand(commandLine As IList(Of String)) As Boolean
            Dim dryRun As Boolean = commandLine.Contains("--dry-run")
            If commandLine.Contains("--association-status") Then
                For Each line As String In Association.Describe()
                    SpikeLog.Write("状態: " & line)
                Next
                Return True
            End If
            If commandLine.Contains("--register") Then
                Dim exePath As String = System.Windows.Forms.Application.ExecutablePath
                For Each write As Tuple(Of String, String, String) In Association.PlannedWrites(exePath)
                    SpikeLog.Write(String.Format("{0}書き込む: HKCU\{1} [{2}] = {3}", If(dryRun, "（dry-run）", ""), write.Item1, If(write.Item2 = "", "（既定）", write.Item2), write.Item3))
                Next
                If dryRun Then Return True
                Association.Register(exePath)
                SpikeLog.Write("登録した。既定のアプリの設定画面を開く: " & Association.DefaultAppsSettingsUri)
                Try
                    Process.Start(Association.DefaultAppsSettingsUri)
                Catch ex As ComponentModel.Win32Exception
                    SpikeLog.Write("設定画面を開けなかった: " & ex.Message)
                End Try
                Return True
            End If
            If commandLine.Contains("--unregister") Then
                SpikeLog.Write(String.Format("{0}消す: HKCU\Software\Classes\{1}、.md・.markdown の OpenWithProgids の {1}、HKCU\Software\{2}、RegisteredApplications の {2}",
                                             If(dryRun, "（dry-run）", ""), Association.ProgId, Association.ApplicationRegistrationName))
                If dryRun Then Return True
                Association.Unregister()
                SpikeLog.Write("解除した")
                Return True
            End If
            Return False
        End Function

        Private Sub MyApplication_Shutdown(sender As Object, e As EventArgs) Handles Me.Shutdown
            SpikeLog.Write("Shutdown")
        End Sub

    End Class

End Namespace
