''' <summary>T9 のスパイクの入口（アプリケーションフレームワークは使わない）。</summary>
Friend Module Program

    <STAThread>
    Friend Sub Main()
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        Application.Run(New MainForm())
    End Sub

End Module
