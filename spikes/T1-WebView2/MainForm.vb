Imports System.IO
Imports Microsoft.Web.WebView2.Core

''' <summary>
''' T1 のスパイク: WebView2 を net48・64bit の WinForms に載せ、固定の HTML を表示する。
''' ユーザーデータフォルダは exe の隣ではなく %LOCALAPPDATA% の配下に置く（04 §7）。
''' </summary>
Public Class MainForm

    ''' <summary>スパイク用のユーザーデータフォルダ。本体の保存先（%LOCALAPPDATA%\MarkdownExplorer）とは分ける。</summary>
    Private Shared ReadOnly UserDataFolder As String =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                     "MarkdownExplorer.Spikes", "T1-WebView2", "WebView2")

    Private Const FixedHtml As String =
        "<!DOCTYPE html><html lang=""ja""><head><meta charset=""utf-8""><title>T1</title>" &
        "<style>body{font-family:'Segoe UI','Yu Gothic UI',sans-serif;margin:2em}</style></head>" &
        "<body><h1>T1: WebView2 の表示</h1><p>固定の HTML を表示しています。日本語の表示も確かめる。</p>" &
        "<ul><li>net48</li><li>64bit</li><li>ユーザーデータは %LOCALAPPDATA% の配下</li></ul></body></html>"

    Private Async Sub MainForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        Try
            Dim environment As CoreWebView2Environment =
                Await CoreWebView2Environment.CreateAsync(Nothing, UserDataFolder)
            Await WebView.EnsureCoreWebView2Async(environment)
            WebView.NavigateToString(FixedHtml)
            StatusLabel.Text = String.Format("WebView2 {0} / {1} / {2}",
                                             environment.BrowserVersionString,
                                             If(System.Environment.Is64BitProcess, "64bit", "32bit"),
                                             UserDataFolder)
        Catch ex As WebView2RuntimeNotFoundException
            StatusLabel.Text = "WebView2 ランタイムが見つかりません: " & ex.Message
        Catch ex As Exception
            ' スパイクなので、原因を確かめられるようにする。ステータスバーは 1 行に収まらないと消えるため、全文はダイアログに出す
            StatusLabel.Text = "WebView2 の初期化に失敗しました: " & ex.Message
            MessageBox.Show(Me, ex.ToString(), "T1: WebView2 の初期化に失敗しました", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

End Class
