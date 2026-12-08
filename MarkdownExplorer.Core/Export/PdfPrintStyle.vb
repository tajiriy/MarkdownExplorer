Imports System.Globalization
Imports System.Text
Imports MarkdownExplorer.Core.Settings

Namespace Export

    ''' <summary>
    ''' WebView2 の PDF の作成（<c>PrintToPdfStreamAsync</c>）に渡す用紙・余白（インチ。04 §7.3。M4-40）。CSS の <c>@page</c> と同じ値にする（Chromium は
    ''' <c>@page</c> を優先し、用紙の大きさが違うと縮めて載せるため。07 §1 #277）。向きは幅と高さで表す（縦のまま渡す）。
    ''' </summary>
    Public NotInheritable Class PdfPageSetup

        Public Sub New(pageWidthInches As Double, pageHeightInches As Double, verticalMarginInches As Double, horizontalMarginInches As Double,
                       printBackgrounds As Boolean)
            Me.PageWidthInches = pageWidthInches
            Me.PageHeightInches = pageHeightInches
            Me.VerticalMarginInches = verticalMarginInches
            Me.HorizontalMarginInches = horizontalMarginInches
            Me.PrintBackgrounds = printBackgrounds
        End Sub

        ''' <summary>用紙の幅（インチ。向きを当てたもの）。</summary>
        Public ReadOnly Property PageWidthInches As Double

        ''' <summary>用紙の高さ（インチ。向きを当てたもの）。</summary>
        Public ReadOnly Property PageHeightInches As Double

        ''' <summary>上下の余白（インチ）。</summary>
        Public ReadOnly Property VerticalMarginInches As Double

        ''' <summary>左右の余白（インチ）。</summary>
        Public ReadOnly Property HorizontalMarginInches As Double

        ''' <summary>背景の色を出す。</summary>
        Public ReadOnly Property PrintBackgrounds As Boolean

    End Class

    ''' <summary>
    ''' PDF 用の CSS（02 §7.6、04 §7.3。M4-40）。印刷元のページの <c>&lt;style id="print-style"&gt;</c> に入れる（独自 CSS より後ろ）。本文の要素は
    ''' <c>#content.markdown-body</c>（テンプレートの本文の入れ物）で選び、ビューワのフォントの CSS・読みやすさ重視のスタイル・ふつうの独自 CSS より強くする。
    ''' </summary>
    Public NotInheritable Class PdfPrintStyle

        Private Sub New()
        End Sub

        Private Const MillimetersPerInch As Double = 25.4
        Private Const MillimetersPerPoint As Double = 25.4 / 72

        ''' <summary>本文の要素（テンプレートの本文の入れ物）。</summary>
        Private Const Body As String = "#content.markdown-body"

        ''' <summary>余白の中の文字（ページ番号・ヘッダー）の書式。</summary>
        Private Const MarginTextStyle As String = "font-family: ""Segoe UI"", ""Yu Gothic UI"", Meiryo, sans-serif; font-size: 8pt; color: #59636e;"

        ''' <summary>
        ''' 設定から PDF 用の CSS を作る。fileName はヘッダーに出す文書のファイル名、exportedOn はヘッダーに出す日付（どちらもヘッダーを出すときだけ使う）。
        ''' </summary>
        Public Shared Function Css(settings As PdfExportSettings, fileName As String, exportedOn As Date) As String
            If settings Is Nothing Then Throw New ArgumentNullException(NameOf(settings))
            Dim paper As PaperSize = PaperSizes.SizeOf(settings.Paper, settings.Orientation)
            Dim vertical As Integer = PdfExportSettings.NormalizeMargin(settings.VerticalMargin)
            Dim horizontal As Integer = PdfExportSettings.NormalizeMargin(settings.HorizontalMargin)
            Dim rules As New StringBuilder()
            ' 用紙・余白と、余白の中のページ番号・ヘッダー（Chromium 131 以降の余白の箱）
            rules.Append("@page { size: ").Append(Number(paper.WidthMillimeters)).Append("mm ").Append(Number(paper.HeightMillimeters)).Append("mm; ")
            rules.Append("margin: ").Append(Number(vertical)).Append("mm ").Append(Number(horizontal)).Append("mm;")
            If settings.PageNumbers Then
                rules.Append(" @bottom-center { content: counter(page) "" / "" counter(pages); ").Append(MarginTextStyle).Append(" }")
            End If
            If settings.Header Then
                rules.Append(" @top-left { content: ").Append(CssString(If(fileName, ""))).Append("; ").Append(MarginTextStyle).Append(" white-space: nowrap; }")
                rules.Append(" @top-right { content: ").Append(CssString(exportedOn.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture))).Append("; ").Append(MarginTextStyle).Append(" }")
            End If
            rules.Append(" }").Append(vbLf)
            ' 本文: 文字の大きさ、用紙の幅いっぱい（読みやすさ重視の 1 行の長さの制限と、本文の外の余白を外す）
            rules.Append(Body).Append(" { font-size: ").Append(Number(PdfExportSettings.NormalizeFontSize(settings.FontSize))).Append("pt; ")
            rules.Append("max-width: none; min-width: 0; margin: 0; padding: 0; }").Append(vbLf)
            ' コードのコピーボタンは出さない
            rules.Append(Body).Append(" .code-copy { display: none; }").Append(vbLf)
            ' 見出しの直後・表の行の途中では、なるべく改ページしない
            rules.Append(Body).Append(" :is(h1, h2, h3, h4, h5, h6) { break-after: avoid; break-inside: avoid; }").Append(vbLf)
            rules.Append(Body).Append(" tr { break-inside: avoid; }").Append(vbLf)
            ' 表は用紙の幅に収まるように、セルの中で折り返す（画面では横にスクロールする〔github-markdown-css は表をブロックにしている〕が、印刷ではスクロール
            ' できず、はみ出した部分が消えるため。表に戻すと、ページをまたぐ表の見出しの行も各ページに出る）。それでも入らない表は切れる
            rules.Append(Body).Append(" table { display: table; width: auto; max-width: 100%; overflow: visible; }").Append(vbLf)
            rules.Append(Body).Append(" :is(td, th) { overflow-wrap: anywhere; }").Append(vbLf)
            ' コードブロック（pre）・別行の数式（div.math。app.css）は、画面では横にスクロールする（overflow: auto）が、印刷ではスクロールバーが描かれて
            ' しまうので、はみ出した部分を切るだけにする（clip はスクロールの入れ物を作らないので、長いコードもページの境目で分かれる。M4-46a）
            rules.Append(Body).Append(" :is(pre, div.math) { overflow: clip; }").Append(vbLf)
            ' 見出しの前の改ページ（改ページする種類の見出しのうち、最初のものの前ではしない。その前の内容と同じページに続ける）
            Select Case settings.HeadingBreak
                Case HeadingPageBreak.Level1
                    rules.Append(Body).Append(" > h1 ~ h1 { break-before: page; }").Append(vbLf)
                Case HeadingPageBreak.Level1And2
                    rules.Append(Body).Append(" > :is(h1, h2) ~ :is(h1, h2) { break-before: page; }").Append(vbLf)
            End Select
            ' 表・コードブロック・引用（アラートを含む）を、なるべくページの途中で分けない（図〔pre.mermaid〕は画像のページ送りに従う）
            If settings.KeepBlocksWhole Then
                rules.Append(Body).Append(" :is(pre:not(.mermaid), table, blockquote, .code-block, .markdown-alert) { break-inside: avoid; }").Append(vbLf)
            End If
            ' コードの長い行を折り返す（折り返さないときは、はみ出した部分が切れる。図〔pre.mermaid〕は除く）。折り返さないときも規則を出し、独自スタイルが
            ' 折り返しを決めていても（見本「くっきり」など）、PDF ではこの設定を強くする（02 §7.6。07 §1 の 325。M4-86）
            If settings.WrapCode Then
                rules.Append(Body).Append(" pre:not(.mermaid), ").Append(Body).Append(" pre:not(.mermaid) > code { white-space: pre-wrap; overflow-wrap: anywhere; }").Append(vbLf)
            Else
                rules.Append(Body).Append(" pre:not(.mermaid), ").Append(Body).Append(" pre:not(.mermaid) > code { white-space: pre; overflow-wrap: normal; word-break: normal; }").Append(vbLf)
            End If
            ' 画像のページ送り（07 §1 #274）。送るときは、1 ページに収まらない画像・図を縮める（Chromium は 1 ページより大きいものだけを切るため）
            If settings.KeepImagesWhole Then
                Dim limit As String = Number(MaxImageHeightMillimeters(settings)) & "mm"
                rules.Append(Body).Append(" img, ").Append(Body).Append(" .mermaid svg { max-height: ").Append(limit).Append("; object-fit: contain; }").Append(vbLf)
            End If
            ' 分けるときの画像・図の箱（ページのスクリプトが包む。高さを持つふつうのブロックなので、Chromium はページの境目で分け、中身も分けて描く）
            rules.Append(Body).Append(" .print-split { position: relative; display: block; box-sizing: border-box; }").Append(vbLf)
            rules.Append(Body).Append(" .print-split > :is(img, svg) { position: absolute; inset: 0; width: 100%; height: 100%; max-width: none; max-height: none; }").Append(vbLf)
            Return rules.ToString()
        End Function

        ''' <summary>
        ''' 画像のページ送りがオンのときの、画像・図の高さの上限（mm）。1 ページの本文の高さ（用紙の高さ − 上下の余白）から、画像を置く行の文字の下の
        ''' すき間と段落の余白の分（本文の文字の大きさの 1.5 倍 + 2mm）を引く。10mm より小さくはしない。
        ''' </summary>
        Public Shared Function MaxImageHeightMillimeters(settings As PdfExportSettings) As Double
            If settings Is Nothing Then Throw New ArgumentNullException(NameOf(settings))
            Dim paper As PaperSize = PaperSizes.SizeOf(settings.Paper, settings.Orientation)
            Dim content As Double = paper.HeightMillimeters - 2 * PdfExportSettings.NormalizeMargin(settings.VerticalMargin)
            Dim allowance As Double = PdfExportSettings.NormalizeFontSize(settings.FontSize) * MillimetersPerPoint * 1.5 + 2
            Return Math.Max(10, Math.Round(content - allowance, 1))
        End Function

        ''' <summary>WebView2 に渡す用紙・余白（インチ）。</summary>
        Public Shared Function PageSetup(settings As PdfExportSettings) As PdfPageSetup
            If settings Is Nothing Then Throw New ArgumentNullException(NameOf(settings))
            Dim paper As PaperSize = PaperSizes.SizeOf(settings.Paper, settings.Orientation)
            Return New PdfPageSetup(paper.WidthMillimeters / MillimetersPerInch, paper.HeightMillimeters / MillimetersPerInch,
                                    PdfExportSettings.NormalizeMargin(settings.VerticalMargin) / MillimetersPerInch,
                                    PdfExportSettings.NormalizeMargin(settings.HorizontalMargin) / MillimetersPerInch, settings.PrintBackgrounds)
        End Function

        ''' <summary>
        ''' 文字を CSS の文字列（二重引用符で囲む）にする。<c>\</c> と <c>"</c> は前に <c>\</c> を付け、改行などの制御文字と <c>&lt;</c>（HTML に埋め込まれても
        ''' タグにならないように）は 16 進の書き方（<c>\a </c>・<c>\3c </c> など）にする。
        ''' </summary>
        Public Shared Function CssString(text As String) As String
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            Dim quoted As New StringBuilder(text.Length + 2)
            quoted.Append(""""c)
            For Each c As Char In text
                If c = "\"c OrElse c = """"c Then
                    quoted.Append("\"c).Append(c)
                ElseIf Char.IsControl(c) OrElse c = "<"c Then
                    quoted.Append("\"c).Append(AscW(c).ToString("x", CultureInfo.InvariantCulture)).Append(" "c)
                Else
                    quoted.Append(c)
                End If
            Next
            quoted.Append(""""c)
            Return quoted.ToString()
        End Function

        ''' <summary>CSS に書く数（小数点は「.」、小数は 3 桁まで、末尾の 0 は書かない）。</summary>
        Private Shared Function Number(value As Double) As String
            Return value.ToString("0.###", CultureInfo.InvariantCulture)
        End Function

    End Class

End Namespace
