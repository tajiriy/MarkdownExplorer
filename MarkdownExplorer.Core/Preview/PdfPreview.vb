Imports MarkdownExplorer.Core.FileSystem

Namespace Preview

    ''' <summary>
    ''' PDF のプレビュー（02 §6.2。M2-34）。表示中のファイル自体の URL（<see cref="Documents.ViewTarget"/>）へ遷移し、WebView2 の内蔵のビューアで出す
    ''' （ページ送り・拡大縮小はビューアのもの。保存のボタンは出さない）。
    ''' </summary>
    Public NotInheritable Class PdfPreview

        Private Sub New()
        End Sub

        ''' <summary>出す PDF の大きさの上限（配信はメモリに読み込んでから返すので、これより大きい PDF は読まない）。</summary>
        Public Const MaxBytes As Long = 256L * 1024 * 1024

        ''' <summary>大きいのでプレビューしないときの添える文。</summary>
        Public Shared Function TooLargeNote(size As Long) As String
            Return "大きいので、プレビューしません（" & SizeText.FormatTotal(Math.Max(0L, size)) & "。PDF は 256 MB まで）。"
        End Function

    End Class

End Namespace
