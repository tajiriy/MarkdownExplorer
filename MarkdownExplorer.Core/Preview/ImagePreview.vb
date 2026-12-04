Imports MarkdownExplorer.Core.FileSystem

Namespace Preview

    ''' <summary>
    ''' 画像のプレビュー（02 §6.2。M2-33）。表示中のファイル自体の URL（<see cref="Documents.ViewTarget"/>）を <c>&lt;img&gt;</c> で読み、ペインに合わせて
    ''' 縮小して出す（大きくはしない）。SVG も画像として出す（画像として読むので、中のスクリプトは動かない）。
    ''' </summary>
    Public NotInheritable Class ImagePreview

        Private Sub New()
        End Sub

        ''' <summary>出す画像の大きさの上限（配信はメモリに読み込んでから返すので、これより大きい画像は読まない）。</summary>
        Public Const MaxBytes As Long = 64L * 1024 * 1024

        ''' <summary>見出しに出す文（種類〔拡張子を大文字で〕とファイルの大きさ。画像の幅と高さは、ページが読み込んだ後に足す）。</summary>
        Public Shared Function Describe(path As String, size As Long) As String
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            Dim name As String = path.Substring(path.LastIndexOf("\"c) + 1)
            Dim dot As Integer = name.LastIndexOf("."c)
            Dim sizeLabel As String = SizeText.FormatTotal(Math.Max(0L, size))
            If dot < 0 OrElse dot = name.Length - 1 Then Return sizeLabel
            Return name.Substring(dot + 1).ToUpperInvariant() & "・" & sizeLabel
        End Function

        ''' <summary>
        ''' 幅と高さ（ピクセル）を出すか。SVG は出さない（拡大縮小する図で、大きさを書いていない SVG でも、ブラウザは決まった大きさ〔300 × 150 など〕を返すため）。
        ''' </summary>
        Public Shared Function HasPixelSize(path As String) As Boolean
            Return Not String.Equals(Documents.ContentPolicy.ImageMimeType(path), "image/svg+xml", StringComparison.Ordinal)
        End Function

        ''' <summary>大きいのでプレビューしないときの添える文。</summary>
        Public Shared Function TooLargeNote(size As Long) As String
            Return "大きいので、プレビューしません（" & SizeText.FormatTotal(Math.Max(0L, size)) & "。画像は 64 MB まで）。"
        End Function

    End Class

End Namespace
