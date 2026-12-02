Imports Microsoft.VisualBasic.ApplicationServices

Namespace My

    ''' <summary>
    ''' VB のアプリケーションフレームワークのイベント（M0-36）。単一インスタンス（IsSingleInstance）は Application.myapp で設定している。
    ''' T1 はウィンドウが 1 つなので、MainForm をそのままメインフォームにする（本体の作り〔非表示のホスト〕は T8 の M0-33）。
    ''' 2 つ目の起動の Markdown は、表示中のウィンドウで開き直す。
    ''' </summary>
    Partial Friend Class MyApplication

        Private Sub MyApplication_StartupNextInstance(sender As Object, e As StartupNextInstanceEventArgs) Handles Me.StartupNextInstance
            Dim form As Global.T1WebView2.MainForm = TryCast(Me.MainForm, Global.T1WebView2.MainForm)
            If form Is Nothing OrElse e.CommandLine.Count = 0 Then Return
            form.OpenMarkdown(IO.Path.GetFullPath(e.CommandLine(0)))
        End Sub

    End Class

End Namespace
