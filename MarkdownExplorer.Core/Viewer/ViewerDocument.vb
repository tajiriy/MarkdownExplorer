Imports MarkdownExplorer.Core.FileSystem

Namespace Viewer

    ''' <summary>
    ''' ビューワで開く文書の大きさの決まり（02 §6.1 の「ビューワは 10MB を超えたら、開く前に確かめる」。M2-39）。
    ''' </summary>
    Public NotInheritable Class ViewerDocument

        Private Sub New()
        End Sub

        ''' <summary>これより大きい文書は、開く前に確かめる。</summary>
        Public Const ConfirmBytes As Long = 10L * 1024 * 1024

        ''' <summary>読む大きさの上限（確かめた後でも、これより大きいものは読まない。全体をメモリに読んで変換するため）。</summary>
        Public Const MaxBytes As Long = 256L * 1024 * 1024

        ''' <summary>開く前に確かめるか（size は一覧・索引の大きさ）。</summary>
        Public Shared Function NeedsConfirmation(size As Long) As Boolean
            Return size > ConfirmBytes
        End Function

        ''' <summary>確かめるときの文。</summary>
        Public Shared Function ConfirmText(name As String, size As Long) As String
            Return If(name, "") & " は大きいファイルです（" & SizeText.FormatTotal(Math.Max(0L, size)) & "）。" & vbCrLf & vbCrLf &
                "表示に時間がかかることがあります。ビューワで開きますか？"
        End Function

        ''' <summary>上限を超えて読まなかったときの知らせ。</summary>
        Public Shared Function TooLargeText(size As Long) As String
            Return "大きすぎるので、表示しません（" & SizeText.FormatTotal(Math.Max(0L, size)) & "。ビューワは 256 MB まで）。"
        End Function

    End Class

End Namespace
