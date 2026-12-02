Imports System.IO
Imports System.Text
Imports Microsoft.Web.WebView2.Core

''' <summary>
''' T1 のスパイク: WebView2 を net48・64bit の WinForms に載せ、Markdown を Markdig で変換して表示する。
''' 表示する Markdown はコマンドラインの最初の引数で指定する（省略時は samples\sample.md）。
''' ユーザーデータフォルダは exe の隣ではなく %LOCALAPPDATA% の配下に置く（04 §7）。
''' </summary>
Public Class MainForm

    ''' <summary>スパイク用のユーザーデータフォルダ。本体の保存先（%LOCALAPPDATA%\MarkdownExplorer）とは分ける。</summary>
    Private Shared ReadOnly UserDataFolder As String =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                     "MarkdownExplorer.Spikes", "T1-WebView2", "WebView2")

    Private Async Sub MainForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        Try
            Dim environment As CoreWebView2Environment =
                Await CoreWebView2Environment.CreateAsync(Nothing, UserDataFolder)
            Await WebView.EnsureCoreWebView2Async(environment)

            Dim markdownPath As String = GetMarkdownPath()
            ' ファイルの読み込みは UI スレッドの外で行う
            Dim source As String = Await Task.Run(Function() File.ReadAllText(markdownPath, Encoding.UTF8))
            WebView.NavigateToString(MarkdownRenderer.ToHtmlDocument(source, Path.GetFileName(markdownPath)))
            StatusLabel.Text = String.Format("WebView2 {0} / {1} / {2}",
                                             environment.BrowserVersionString,
                                             If(System.Environment.Is64BitProcess, "64bit", "32bit"),
                                             UserDataFolder)
        Catch ex As WebView2RuntimeNotFoundException
            StatusLabel.Text = "WebView2 ランタイムが見つかりません: " & ex.Message
        Catch ex As Exception
            ' スパイクなので、原因を確かめられるようにする。ステータスバーは 1 行に収まらないと消えるため、全文はダイアログに出す
            StatusLabel.Text = "初期化または表示に失敗しました: " & ex.Message
            MessageBox.Show(Me, ex.ToString(), "T1: 初期化または表示に失敗しました", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    ''' <summary>表示する Markdown のパス。コマンドラインの最初の引数、なければ同梱のサンプル。</summary>
    Private Shared Function GetMarkdownPath() As String
        Dim args As String() = System.Environment.GetCommandLineArgs()
        If args.Length >= 2 Then Return Path.GetFullPath(args(1))
        Return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "samples", "sample.md")
    End Function

End Class
