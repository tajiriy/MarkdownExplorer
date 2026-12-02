Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Storage
Imports Microsoft.VisualBasic.ApplicationServices

Namespace My

    ''' <summary>
    ''' VB のアプリケーションフレームワークのイベント。
    ''' 単一インスタンス・終了の条件などの設定は Application.myapp にある（CLAUDE.md の Q14）。
    ''' </summary>
    Partial Friend Class MyApplication

        Private Sub MyApplication_Startup(sender As Object, e As StartupEventArgs) Handles Me.Startup
            AppServices.Initialize(AppDataPaths.CreateDefault())
            AppServices.Log.Write(LogLevel.Info, String.Format("起動: バージョン {0}、{1}、引数「{2}」",
                                                              Info.Version, If(Environment.Is64BitProcess, "64bit", "32bit"), String.Join(" ", e.CommandLine)))
        End Sub

        Private Sub MyApplication_Shutdown(sender As Object, e As EventArgs) Handles Me.Shutdown
            AppServices.Log.Write(LogLevel.Info, "終了")
            AppServices.Shutdown()
        End Sub

    End Class

End Namespace
