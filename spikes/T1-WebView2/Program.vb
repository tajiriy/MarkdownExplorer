Imports System.Windows.Forms

''' <summary>T1 のスパイクのエントリポイント。</summary>
Friend Module Program

    <STAThread>
    Friend Sub Main()
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        Application.Run(New MainForm())
    End Sub

End Module
