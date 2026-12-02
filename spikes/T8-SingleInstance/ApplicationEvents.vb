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
            Dim host As HostForm = TryCast(MainForm, HostForm)
            If host IsNot Nothing Then host.OpenDocument(SpikeOptions.Parse(e.CommandLine))
        End Sub

        Private Sub MyApplication_Shutdown(sender As Object, e As EventArgs) Handles Me.Shutdown
            SpikeLog.Write("Shutdown")
        End Sub

    End Class

End Namespace
