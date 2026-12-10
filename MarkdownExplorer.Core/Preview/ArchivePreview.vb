Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.FileSystem

Namespace Preview

    ''' <summary>
    ''' zip の中の項目のプレビュー（02 §5.6 の「プレビュー」。04 §15。M4-108）: 取り出す大きさの上限と、取り出さないときにファイル情報に添える文。
    ''' </summary>
    Public NotInheritable Class ArchivePreview

        Private Sub New()
        End Sub

        ''' <summary>プレビューで取り出す大きさ（展開後）の上限（種類ごとの上限が小さければ、そちら。<see cref="LimitFor"/>）。</summary>
        Public Const MaxBytes As Long = 16L * 1024 * 1024

        ''' <summary>zip がクラウドのみなので、取り出さなかったときの添える文（ふだんのクラウドのみと同じボタンを出す）。</summary>
        Public Const CloudOnlyNote As String = "zip がクラウドにだけあるので、表示するとダウンロードされます。"

        ''' <summary>
        ''' kind の項目をプレビューで取り出す大きさの上限: 16 MB と、種類ごとの上限（Markdown・テキストは表示の上限 displayLimit、画像は 64 MB、PDF は 256 MB）の
        ''' 小さいほう。
        ''' </summary>
        Public Shared Function LimitFor(kind As PreviewKind, displayLimit As Long) As Long
            Select Case kind
                Case PreviewKind.Markdown, PreviewKind.Text
                    Return Math.Min(MaxBytes, Math.Max(0L, displayLimit))
                Case PreviewKind.Image
                    Return Math.Min(MaxBytes, ImagePreview.MaxBytes)
                Case PreviewKind.Pdf
                    Return Math.Min(MaxBytes, PdfPreview.MaxBytes)
            End Select
            Return MaxBytes
        End Function

        ''' <summary>上限 limit を超えるので取り出さなかったときの添える文（開けば取り出す）。</summary>
        Public Shared Function TooLargeNote(size As Long, limit As Long) As String
            Return "大きいので、プレビューでは取り出しません（" & SizeText.FormatTotal(Math.Max(0L, size)) & "。プレビューで取り出すのは " &
                   TextPreview.LimitText(Math.Max(0L, limit)) & " まで）。"
        End Function

        ''' <summary>取り出さない項目（わけ problem）の添える文。</summary>
        Public Shared Function RefusedNote(problem As ZipExtractProblem) As String
            Select Case problem
                Case ZipExtractProblem.Encrypted
                    Return "パスワード付きの項目なので、中を表示できません。"
                Case ZipExtractProblem.UnsupportedMethod
                    Return "この圧縮方式には対応していません。"
                Case ZipExtractProblem.None
                    Return Nothing
            End Select
            Return "この項目は取り出せません（" & ZipExtractor.ReasonOf(problem) & "）。"
        End Function

    End Class

End Namespace
