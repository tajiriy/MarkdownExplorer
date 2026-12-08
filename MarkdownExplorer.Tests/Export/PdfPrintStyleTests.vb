Imports MarkdownExplorer.Core.Export
Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>PDF 用の CSS と、WebView2 に渡す用紙・余白（02 §7.6、04 §7.3。07 §1 #274・#277。M4-40）。</summary>
<TestClass>
Public Class PdfPrintStyleTests

    Private Shared ReadOnly ExportedOn As New Date(2026, 12, 6, 9, 30, 0)

    Private Shared Function CssOf(settings As PdfExportSettings, Optional fileName As String = "spec.md") As String
        Return PdfPrintStyle.Css(settings, fileName, ExportedOn)
    End Function

    ''' <summary>既定: A4 縦・余白 20mm／15mm・10.5pt・ページ番号あり・ヘッダーなし・コードの折り返し・画像の上限あり・見出しの改ページなし・分けない指定なし。</summary>
    <TestMethod>
    Public Sub DefaultCss()
        Dim css As String = CssOf(New PdfExportSettings())
        StringAssert.Contains(css, "@page { size: 210mm 297mm; margin: 20mm 15mm;")
        StringAssert.Contains(css, "@bottom-center { content: counter(page) "" / "" counter(pages);")
        Assert.IsFalse(css.Contains("@top-left"), "ヘッダーなし")
        StringAssert.Contains(css, "#content.markdown-body { font-size: 10.5pt; max-width: none; min-width: 0; margin: 0; padding: 0; }")
        StringAssert.Contains(css, "#content.markdown-body .code-copy { display: none; }")
        StringAssert.Contains(css, "#content.markdown-body :is(h1, h2, h3, h4, h5, h6) { break-after: avoid; break-inside: avoid; }")
        StringAssert.Contains(css, "#content.markdown-body tr { break-inside: avoid; }")
        StringAssert.Contains(css, "#content.markdown-body table { display: table; width: auto; max-width: 100%; overflow: visible; }")
        StringAssert.Contains(css, "#content.markdown-body :is(pre, div.math) { overflow: clip; }", "印刷にスクロールバーを描かない")
        StringAssert.Contains(css, "#content.markdown-body :is(td, th) { overflow-wrap: anywhere; }")
        StringAssert.Contains(css, "#content.markdown-body pre:not(.mermaid), #content.markdown-body pre:not(.mermaid) > code { white-space: pre-wrap; overflow-wrap: anywhere; }")
        Assert.IsFalse(css.Contains("{ white-space: pre; overflow-wrap: normal; word-break: normal; }"), "折り返すときは、折り返さない規則を出さない")
        StringAssert.Contains(css, "#content.markdown-body img, #content.markdown-body .mermaid svg { max-height: 249.4mm; object-fit: contain; }")
        Assert.IsFalse(css.Contains("break-before: page"), "見出しの改ページなし")
        Assert.IsFalse(css.Contains(":is(pre, table"), "分けない指定なし")
        StringAssert.Contains(css, "#content.markdown-body .print-split { position: relative;")
    End Sub

    ''' <summary>用紙・向き・余白・文字の大きさ（小数は「.」で書く。今のカルチャによらない）。</summary>
    <TestMethod>
    Public Sub PaperOrientationMarginsAndFontSize()
        Dim settings As New PdfExportSettings() With {.Paper = PaperKind.Letter, .Orientation = PageOrientation.Landscape, .VerticalMargin = 0, .HorizontalMargin = 50, .FontSize = 12.5}
        Dim previous As Globalization.CultureInfo = Threading.Thread.CurrentThread.CurrentCulture
        Try
            Threading.Thread.CurrentThread.CurrentCulture = New Globalization.CultureInfo("de-DE")
            Dim css As String = CssOf(settings)
            StringAssert.Contains(css, "@page { size: 279.4mm 215.9mm; margin: 0mm 50mm;")
            StringAssert.Contains(css, "font-size: 12.5pt;")
        Finally
            Threading.Thread.CurrentThread.CurrentCulture = previous
        End Try
        ' 範囲の外の値は収めて書く（設定を読み込んだ後に変えられていても）
        Dim outside As New PdfExportSettings() With {.VerticalMargin = 99, .FontSize = 40}
        StringAssert.Contains(CssOf(outside), "margin: 50mm 15mm;")
        StringAssert.Contains(CssOf(outside), "font-size: 24pt;")
    End Sub

    ''' <summary>ページ番号を出さない・ヘッダーを出す（ファイル名は CSS の文字列として引用し、日付は yyyy/MM/dd）。</summary>
    <TestMethod>
    Public Sub PageNumbersAndHeader()
        Dim settings As New PdfExportSettings() With {.PageNumbers = False, .Header = True}
        Dim css As String = CssOf(settings, "仕様 ""v2"".md")
        Assert.IsFalse(css.Contains("@bottom-center"))
        StringAssert.Contains(css, "@top-left { content: ""仕様 \""v2\"".md"";")
        StringAssert.Contains(css, "@top-right { content: ""2026/12/06"";")
        StringAssert.Contains(CssOf(settings, Nothing), "@top-left { content: """";", "ファイル名がなければ空")
    End Sub

    ''' <summary>見出しの改ページ（改ページする種類の見出しのうち、最初のものの前ではしない）。</summary>
    <TestMethod>
    Public Sub HeadingBreaks()
        StringAssert.Contains(CssOf(New PdfExportSettings() With {.HeadingBreak = HeadingPageBreak.Level1}),
                              "#content.markdown-body > h1 ~ h1 { break-before: page; }")
        StringAssert.Contains(CssOf(New PdfExportSettings() With {.HeadingBreak = HeadingPageBreak.Level1And2}),
                              "#content.markdown-body > :is(h1, h2) ~ :is(h1, h2) { break-before: page; }")
    End Sub

    ''' <summary>表・コードを分けない、コードを折り返さない、画像を分ける（上限の高さを書かない）。</summary>
    <TestMethod>
    Public Sub BlocksCodeAndImages()
        Dim settings As New PdfExportSettings() With {.KeepBlocksWhole = True, .WrapCode = False, .KeepImagesWhole = False}
        Dim css As String = CssOf(settings)
        StringAssert.Contains(css, "#content.markdown-body :is(pre:not(.mermaid), table, blockquote, .code-block, .markdown-alert) { break-inside: avoid; }", "図（pre.mermaid）は画像のページ送りに従う")
        Assert.IsFalse(css.Contains(":is(pre, table"), "図を含む書き方にしない")
        Assert.IsFalse(css.Contains("pre-wrap"))
        StringAssert.Contains(css, "#content.markdown-body pre:not(.mermaid), #content.markdown-body pre:not(.mermaid) > code { white-space: pre; overflow-wrap: normal; word-break: normal; }",
                              "折り返さないときも規則を出す（独自スタイルの折り返しより強くする。M4-86）")
        StringAssert.Contains(css, ":is(pre, div.math) { overflow: clip; }", "折り返さないときも、スクロールバーを描かない")
        Assert.IsFalse(css.Contains("object-fit: contain"), "分けるときは縮めない")
        StringAssert.Contains(css, ".print-split > :is(img, svg) { position: absolute; inset: 0;")
    End Sub

    ''' <summary>画像の上限の高さ: 本文の高さから、文字の大きさの 1.5 倍 + 2mm を引く（10mm より小さくしない）。</summary>
    <TestMethod>
    Public Sub MaxImageHeight()
        ' A4 縦: 297 − 40 = 257、10.5pt × 0.3528 × 1.5 + 2 ≒ 7.556 → 249.4
        Assert.AreEqual(249.4, PdfPrintStyle.MaxImageHeightMillimeters(New PdfExportSettings()), 0.0001)
        ' A4 横・余白 10mm・11pt: 210 − 20 = 190、11 × 0.3528 × 1.5 + 2 ≒ 7.821 → 182.2
        Assert.AreEqual(182.2, PdfPrintStyle.MaxImageHeightMillimeters(
            New PdfExportSettings() With {.Orientation = PageOrientation.Landscape, .VerticalMargin = 10, .FontSize = 11}), 0.0001)
        ' いちばん本文の低い組み合わせ（A5 横・余白 50mm・24pt）: 148 − 100 = 48、24 × 0.3528 × 1.5 + 2 = 14.7 → 33.3
        Assert.AreEqual(33.3, PdfPrintStyle.MaxImageHeightMillimeters(
            New PdfExportSettings() With {.Paper = PaperKind.A5, .Orientation = PageOrientation.Landscape, .VerticalMargin = 50, .FontSize = 24}), 0.0001)
    End Sub

    ''' <summary>WebView2 に渡す用紙・余白は、@page と同じ値のインチ（向きは幅と高さで表す）。</summary>
    <TestMethod>
    Public Sub PageSetupInInches()
        Dim portrait As PdfPageSetup = PdfPrintStyle.PageSetup(New PdfExportSettings())
        Assert.AreEqual(210 / 25.4, portrait.PageWidthInches, 0.000001)
        Assert.AreEqual(297 / 25.4, portrait.PageHeightInches, 0.000001)
        Assert.AreEqual(20 / 25.4, portrait.VerticalMarginInches, 0.000001)
        Assert.AreEqual(15 / 25.4, portrait.HorizontalMarginInches, 0.000001)
        Assert.IsTrue(portrait.PrintBackgrounds)
        Dim landscape As PdfPageSetup = PdfPrintStyle.PageSetup(
            New PdfExportSettings() With {.Paper = PaperKind.B5, .Orientation = PageOrientation.Landscape, .VerticalMargin = 70, .PrintBackgrounds = False})
        Assert.AreEqual(257 / 25.4, landscape.PageWidthInches, 0.000001)
        Assert.AreEqual(182 / 25.4, landscape.PageHeightInches, 0.000001)
        Assert.AreEqual(50 / 25.4, landscape.VerticalMarginInches, 0.000001, "範囲に収める")
        Assert.IsFalse(landscape.PrintBackgrounds)
    End Sub

    ''' <summary>CSS の文字列の引用: \ と " の前に \、制御文字と &lt; は 16 進の書き方（後ろに空白）、ほかはそのまま。</summary>
    <TestMethod>
    Public Sub QuotesCssStrings()
        Assert.AreEqual("""a.md""", PdfPrintStyle.CssString("a.md"))
        Assert.AreEqual("""C:\\docs\\\""x\"".md""", PdfPrintStyle.CssString("C:\docs\""x"".md"))
        Assert.AreEqual("""a\a b\d c\9 d\7f e""", PdfPrintStyle.CssString("a" & vbLf & "b" & vbCr & "c" & vbTab & "d" & ChrW(&H7F) & "e"))
        Assert.AreEqual("""日本語 } @page {""", PdfPrintStyle.CssString("日本語 } @page {"), "引用の中の括弧は文字のまま")
        Assert.AreEqual("""\3c /style>.md""", PdfPrintStyle.CssString("</style>.md"), "< は 16 進の書き方")
        Assert.AreEqual("""""", PdfPrintStyle.CssString(""))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() PdfPrintStyle.CssString(Nothing))
    End Sub

End Class
