''' <summary>
''' 見えるウィンドウ（T8）。本体のビューワ・エクスプローラウィンドウの代わりで、開いたパスを表示するだけ。
''' </summary>
Public Class DocumentForm

    Private ReadOnly _options As SpikeOptions

    Public Sub New()
        Me.New(New SpikeOptions())
    End Sub

    Friend Sub New(options As SpikeOptions)
        InitializeComponent()
        _options = options
        PathLabel.Text = If(options.Path, "（引数なし）")
        Text = "T8: " & If(options.Path Is Nothing, "（引数なし）", IO.Path.GetFileName(options.Path))
    End Sub

    Private Sub DocumentForm_Shown(sender As Object, e As EventArgs) Handles MyBase.Shown
        SpikeLog.Write(String.Format("ウィンドウを表示した（プロセスの起動から {0:F0} ms、MainForm は {1}）: {2}",
                                     SpikeLog.SinceProcessStart(), My.Application.ApplicationContext.MainForm.GetType().Name, PathLabel.Text))
        If _options.AutoCloseMilliseconds > 0 Then
            AutoCloseTimer.Interval = _options.AutoCloseMilliseconds
            AutoCloseTimer.Start()
        End If
    End Sub

    Private Sub AutoCloseTimer_Tick(sender As Object, e As EventArgs) Handles AutoCloseTimer.Tick
        AutoCloseTimer.Stop()
        SpikeLog.Write("ウィンドウを自動で閉じる: " & PathLabel.Text)
        Close()
    End Sub

End Class
