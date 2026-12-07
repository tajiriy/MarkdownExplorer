Imports System.ComponentModel
Imports MarkdownExplorer.Platform

''' <summary>
''' 空のときに薄い字で説明（<see cref="CueBanner"/>）を出す 1 行の入力欄（設定の索引のルートのパス〔M4-77〕・除外ルールの対象・スタイルのフォルダ〔M4-78〕）。.NET Framework の TextBox には
''' PlaceholderText がないので、EM_SETCUEBANNER で出す。フォーカスがあっても、打つまで出しておく。説明の文字列はデザイナで設定する。
''' </summary>
Public Class CueTextBox
    Inherits TextBox

    Private _cueBanner As String = ""

    ''' <summary>空のときに薄い字で出す説明。</summary>
    <Category("Appearance"), DefaultValue(""), Localizable(True), Description("空のときに薄い字で出す説明。")>
    Public Property CueBanner As String
        Get
            Return _cueBanner
        End Get
        Set(value As String)
            _cueBanner = If(value, "")
            If IsHandleCreated Then ApplyCueBanner()
        End Set
    End Property

    ''' <summary>ハンドルを作り直したとき（DPI の変更など）にも出し直す。</summary>
    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        ApplyCueBanner()
    End Sub

    Private Sub ApplyCueBanner()
        NativeMethods.SetCueBanner(Handle, _cueBanner, showWhenFocused:=True)
    End Sub

End Class
