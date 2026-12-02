Imports System.Windows.Forms

''' <summary>T6 のスパイクのエントリポイント。プレビューハンドラは STA のスレッドで扱う。</summary>
Friend Module Program

    <STAThread>
    Friend Sub Main()
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        Application.Run(New MainForm())
    End Sub

End Module
