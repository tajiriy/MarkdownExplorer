Imports MarkdownExplorer.Core.Documents
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>スタイルエディタの範囲の CSS（02 §7.8.1・04 §7.5。M4-139）。ファイルには触れない。</summary>
<TestClass>
Public Class StyleEditorSheetTests

    Private Const BeginMark As String = "/* " & StyleEditorSheet.BeginToken & " */"
    Private Const EndMark As String = "/* " & StyleEditorSheet.EndToken & " */"

    Private Shared Function Item(id As String) As StyleEditorItem
        Dim found As StyleEditorItem = StyleEditorCatalog.FindItem(id)
        Assert.IsNotNull(found, id)
        Return found
    End Function

    ''' <summary>いろいろな種類の値を入れたもの。</summary>
    Private Shared Function SampleValues() As StyleEditorValues
        Dim values As New StyleEditorValues()
        values.SetText(Item("body.font"), "BIZ UDP""Gothic")
        values.SetNumber(Item("body.size.viewer"), 17D)
        values.SetNumber(Item("body.size.preview"), 13D)
        values.SetNumber(Item("body.lineHeight"), 1.9D)
        values.SetNumber(Item("body.maxWidth"), 60D)
        values.SetNumber(Item("body.padding.viewer.sides"), 40D)
        values.SetColor(Item("body.background.dark"), New StyleColor(1, 2, 3, 128))
        values.SetNumber(Item("blocks.after"), 1.5D)
        values.SetText(Item("headings.weight"), "normal")
        values.SetNumber(Item("h1.size"), 2.2D)
        values.SetColor(Item("h1.color.light"), New StyleColor(&H1A, &H23, &H7E))
        values.SetColor(Item("h1.color.dark"), New StyleColor(&H8A, &HB4, &HF8))
        values.SetNumber(Item("h1.underline"), 0D)
        values.SetNumber(Item("h2.leftLine"), 6D)
        values.SetNumber(Item("table.padding.vertical"), 10D)
        values.SetText(Item("table.width"), "full")
        values.SetText(Item("code.font"), "Consolas")
        values.SetText(Item("code.wrap"), "wrap")
        values.SetNumber(Item("code.border"), 1D)
        values.SetNumber(Item("inlineCode.size"), 0.9D)
        values.SetText(Item("link.underline"), "underline")
        Return values
    End Function

    ' ---- 範囲を探す ----

    <TestMethod>
    Public Sub FindsNoRangeInPlainCss()
        Assert.AreEqual(StyleEditorRangeState.None, StyleEditorSheet.FindRange("").State)
        Assert.AreEqual(StyleEditorRangeState.None, StyleEditorSheet.FindRange(".markdown-body h1 { color: red; }").State)
    End Sub

    <TestMethod>
    Public Sub FindsRangeFromBeginCommentToEndComment()
        Dim css As String = "a { }" & vbCrLf & BeginMark & vbCrLf & ".markdown-body { color: #000; }" & vbCrLf & EndMark & vbCrLf & "b { }"
        Dim range As StyleEditorRange = StyleEditorSheet.FindRange(css)
        Assert.AreEqual(StyleEditorRangeState.Found, range.State)
        Assert.AreEqual(css.IndexOf("/*", StringComparison.Ordinal), range.Start)
        Assert.AreEqual(BeginMark & vbCrLf & ".markdown-body { color: #000; }" & vbCrLf & EndMark, range.Text)
    End Sub

    ''' <summary>印が片方だけ・2 つ以上・逆の順なら壊れている。文字列・url() の中の印は印ではない。</summary>
    <TestMethod>
    Public Sub DetectsBrokenMarks()
        Assert.AreEqual(StyleEditorRangeState.Broken, StyleEditorSheet.FindRange(BeginMark).State)
        Assert.AreEqual(StyleEditorRangeState.Broken, StyleEditorSheet.FindRange(EndMark).State)
        Assert.AreEqual(StyleEditorRangeState.Broken, StyleEditorSheet.FindRange(EndMark & BeginMark).State)
        Assert.AreEqual(StyleEditorRangeState.Broken, StyleEditorSheet.FindRange(BeginMark & BeginMark & EndMark).State)
        Assert.AreEqual(StyleEditorRangeState.Broken, StyleEditorSheet.FindRange(BeginMark & EndMark & EndMark).State)
        Dim quoted As String = "a::before { content: ""/* " & StyleEditorSheet.BeginToken & " */""; background: url(x/*" & StyleEditorSheet.EndToken & "*/.png); }"
        Assert.AreEqual(StyleEditorRangeState.None, StyleEditorSheet.FindRange(quoted).State)
        Assert.AreEqual(StyleEditorRangeState.Found, StyleEditorSheet.FindRange(quoted & BeginMark & EndMark).State)
    End Sub

    ''' <summary>印はコメントの 1 行目だけで探す（2 行目より後の説明で印の言葉に触れても、印にならない）。</summary>
    <TestMethod>
    Public Sub MarksAreOnTheFirstLineOfComments()
        Dim explanation As String = "/* 説明:" & vbCrLf & "   " & StyleEditorSheet.BeginToken & " と " & StyleEditorSheet.EndToken & " で囲んだ範囲 */" & vbCrLf
        Assert.AreEqual(StyleEditorRangeState.None, StyleEditorSheet.FindRange(explanation).State)
        Assert.AreEqual(StyleEditorRangeState.Found, StyleEditorSheet.FindRange(explanation & BeginMark & vbCrLf & EndMark).State)
        ' 作った範囲の説明の行（2〜4 行目）は印にならない
        Assert.AreEqual(StyleEditorRangeState.Found, StyleEditorSheet.FindRange(StyleEditorSheet.Block(SampleValues(), vbLf)).State)
    End Sub

    ''' <summary>
    ''' 範囲の前（範囲がなければ終わり）でコメントか { が閉じていなければ、閉じていない（保存できない）。文字列の中の括弧・余分な } と、範囲の後ろは
    ''' 見ない。閉じていないときは値を読まない。
    ''' </summary>
    <TestMethod>
    Public Sub DetectsUnclosedBeforeRange()
        Dim range As String = BeginMark & vbLf & ".markdown-body { line-height: 2; }" & vbLf & EndMark
        For Each css As String In {".a {", "/* 閉じていない", ".a { color: red;" & vbLf & range, "@media print {" & vbLf & range & vbLf & "}"}
            Assert.AreEqual(StyleEditorRangeState.Unclosed, StyleEditorSheet.FindRange(css).State, css)
            Assert.AreEqual(0, StyleEditorSheet.Read(css).Values.Count, css)
        Next
        For Each css As String In {".a { content: ""{""; }", "} .a {}", ".a { background: url({.png); }"}
            Assert.AreEqual(StyleEditorRangeState.None, StyleEditorSheet.FindRange(css).State, css)
        Next
        Assert.AreEqual(StyleEditorRangeState.Found, StyleEditorSheet.FindRange(".a {}" & vbLf & range & vbLf & ".b {").State)
    End Sub

    ''' <summary>閉じていなければ保存の差し替えはしない。見本では、閉じてから終わりに範囲を足したものを使う。</summary>
    <TestMethod>
    Public Sub UnclosedRefusesApplyButPreviewClosesAndAppends()
        Dim values As New StyleEditorValues()
        values.SetNumber(Item("body.lineHeight"), 2D)
        Assert.ThrowsExactly(Of InvalidOperationException)(Sub() StyleEditorSheet.Apply(".a { color: red;", values))
        Assert.AreEqual(".a { color: red;" & vbCrLf & "}" & vbCrLf & vbCrLf & StyleEditorSheet.Block(values, vbCrLf) & vbCrLf,
                        StyleEditorSheet.Preview(".a { color: red;", values))
        Assert.AreEqual("/* a" & vbLf & " */" & vbLf & vbLf & StyleEditorSheet.Block(values, vbLf) & vbLf,
                        StyleEditorSheet.Preview("/* a" & vbLf, values))
    End Sub

    ' ---- 作る・読む ----

    ''' <summary>値がなければ、範囲は印だけ。読むと値はなく、扱えない記述もない。</summary>
    <TestMethod>
    Public Sub EmptyValuesWriteMarksOnly()
        Dim block As String = StyleEditorSheet.Block(New StyleEditorValues(), vbCrLf)
        StringAssert.StartsWith(block, "/* ==== スタイルエディタの範囲: ここから（" & StyleEditorSheet.BeginToken)
        StringAssert.EndsWith(block, StyleEditorSheet.EndToken & "） ==== */")
        Assert.IsFalse(block.Contains("{"))
        Dim read As StyleEditorRead = StyleEditorSheet.Read(block)
        Assert.AreEqual(StyleEditorRangeState.Found, read.Range.State)
        Assert.AreEqual(0, read.Values.Count)
        Assert.AreEqual(0, read.Unhandled)
    End Sub

    ''' <summary>作った範囲を読むと、同じ値になる（扱えない記述はない）。</summary>
    <TestMethod>
    Public Sub WrittenRangeReadsBackTheSameValues()
        Dim values As StyleEditorValues = SampleValues()
        Dim css As String = StyleEditorSheet.Apply("", values)
        Dim read As StyleEditorRead = StyleEditorSheet.Read(css)
        Assert.AreEqual(0, read.Unhandled, css)
        Assert.AreEqual(values.Count, read.Values.Count)
        Assert.AreEqual(StyleEditorSheet.Block(values, vbCrLf), StyleEditorSheet.Block(read.Values, vbCrLf))
    End Sub

    ''' <summary>すべての項目に値を入れても、読み戻せる（項目どうしで性質が重ならない）。</summary>
    <TestMethod>
    Public Sub EveryItemReadsBack()
        Dim values As New StyleEditorValues()
        For Each entry As StyleEditorItem In StyleEditorCatalog.AllItems()
            Select Case entry.Kind
                Case StyleItemKind.Color
                    values.SetColor(entry, New StyleColor(10, 20, 30))
                Case StyleItemKind.Font, StyleItemKind.MonospaceFont
                    values.SetText(entry, "Meiryo")
                Case StyleItemKind.Choice
                    values.SetText(entry, entry.Choices(entry.Choices.Count - 1).Key)
                Case Else
                    values.SetNumber(entry, entry.Maximum)
            End Select
        Next
        Dim read As StyleEditorRead = StyleEditorSheet.Read(StyleEditorSheet.Apply("", values))
        Assert.AreEqual(0, read.Unhandled)
        Assert.AreEqual(StyleEditorCatalog.AllItems().Count(), read.Values.Count)
        Assert.AreEqual(StyleEditorSheet.Block(values, vbLf), StyleEditorSheet.Block(read.Values, vbLf))
    End Sub

    ''' <summary>書く形（02 §7.8.1・04 §7.5）: 部位の名前のコメント、1 行 1 つの宣言、配色の @media、組の性質。</summary>
    <TestMethod>
    Public Sub WritesExpectedCss()
        Dim block As String = StyleEditorSheet.Block(SampleValues(), vbLf)
        StringAssert.Contains(block, "/* 本文 */" & vbLf & ".markdown-body {" & vbLf & "  font-family: ""BIZ UDP\""Gothic"", sans-serif;" & vbLf & "  line-height: 1.9;" & vbLf & "}")
        StringAssert.Contains(block, "html:not(.compact) .markdown-body {" & vbLf & "  font-size: 17px;" & vbLf & "  max-width: 60em;" & vbLf & "  margin-left: auto;" & vbLf & "  margin-right: auto;" & vbLf & "  padding-left: 40px;" & vbLf & "  padding-right: 40px;" & vbLf & "}")
        StringAssert.Contains(block, "html.compact .markdown-body {" & vbLf & "  font-size: 13px;" & vbLf & "}")
        StringAssert.Contains(block, ".markdown-body h1 {" & vbLf & "  font-size: 2.2em;" & vbLf & "  border-bottom-style: none;" & vbLf & "  border-bottom-width: 0;" & vbLf & "}")
        StringAssert.Contains(block, ".markdown-body h2 {" & vbLf & "  border-left-style: solid;" & vbLf & "  border-left-width: 6px;" & vbLf & "}")
        StringAssert.Contains(block, ".markdown-body h1," & vbLf & ".markdown-body h2," & vbLf)
        StringAssert.Contains(block, ".markdown-body table {" & vbLf & "  width: 100%;" & vbLf & "  display: table;" & vbLf & "}")
        StringAssert.Contains(block, ".markdown-body pre:not(.mermaid-diagram)," & vbLf & ".markdown-body pre:not(.mermaid-diagram) > code {" & vbLf & "  white-space: pre-wrap;" & vbLf & "  word-break: break-all;" & vbLf & "}")
        StringAssert.Contains(block, "@media (prefers-color-scheme: light) {" & vbLf & "  /* 見出し 1 */" & vbLf & "  .markdown-body h1 {" & vbLf & "    color: #1a237e;" & vbLf & "  }" & vbLf & "}")
        StringAssert.Contains(block, "@media (prefers-color-scheme: dark) {" & vbLf & "  /* 本文 */" & vbLf & "  html:not(.compact)," & vbLf & "  html:not(.compact) body," & vbLf & "  .markdown-body {" & vbLf & "    background: rgba(1, 2, 3, 0.5);")
        ' 配色を持たない規則 → ライト → ダーク の順
        Assert.IsTrue(block.IndexOf("font-size: 2.2em", StringComparison.Ordinal) < block.IndexOf("(prefers-color-scheme: light)", StringComparison.Ordinal))
        Assert.IsTrue(block.IndexOf("(prefers-color-scheme: light)", StringComparison.Ordinal) < block.IndexOf("(prefers-color-scheme: dark)", StringComparison.Ordinal))
        Assert.IsFalse(block.Contains(vbCr))
    End Sub

    ''' <summary>本文の最大幅の 0 は none（左右の auto は書かない）。読むと 0。</summary>
    <TestMethod>
    Public Sub MaxWidthZeroMeansNone()
        Dim values As New StyleEditorValues()
        values.SetNumber(Item("body.maxWidth"), 0D)
        Dim block As String = StyleEditorSheet.Block(values, vbLf)
        StringAssert.Contains(block, "  max-width: none;" & vbLf & "}")
        Assert.IsFalse(block.Contains("margin-left"))
        Assert.AreEqual(0D, StyleEditorSheet.Read(block).Values.GetNumber(Item("body.maxWidth")).Value)
    End Sub

    ''' <summary>手で書いた近い形（空白の違うセレクタ・#rgb・rgb()・単位のない 0・コメント・大文字の性質）も読む。組の性質は数えない。</summary>
    <TestMethod>
    Public Sub ReadsHandEditedForms()
        Dim css As String = BeginMark & vbLf &
            "/* { コメントの中の括弧 } */" & vbLf &
            ".markdown-body   table th ,.markdown-body table td{PADDING-TOP:0;padding-bottom : 12px}" & vbLf &
            "@media ( prefers-color-scheme : dark ){ .markdown-body h3 { color: rgb(1,2,3) } }" & vbLf &
            ".markdown-body h1 { color: #abc; border-bottom-style: dashed; border-bottom-width: 3px; }" & vbLf &
            ".markdown-body li+li { margin-top: .5em }" & vbLf &
            EndMark
        Dim read As StyleEditorRead = StyleEditorSheet.Read(css)
        ' color は配色の @media の外なので、扱えない（色はライト・ダークの中だけ）
        Assert.AreEqual(1, read.Unhandled)
        Assert.AreEqual(12D, read.Values.GetNumber(Item("table.padding.vertical")).Value)
        Assert.AreEqual(New StyleColor(1, 2, 3), read.Values.GetColor(Item("h3.color.dark")).Value)
        Assert.AreEqual(3D, read.Values.GetNumber(Item("h1.underline")).Value)
        Assert.AreEqual(0.5D, read.Values.GetNumber(Item("blocks.itemGap")).Value)
    End Sub

    ''' <summary>扱えない記述を数える（項目にない性質・セレクタ、読めない値、!important、ほかの @ 規則、入れ子、壊れた規則）。読める値は読む。</summary>
    <TestMethod>
    Public Sub CountsUnhandledStatements()
        Dim css As String = BeginMark & vbLf &
            ".markdown-body { margin: 0; line-height: 2; font-size: 20px !important; }" & vbLf &
            ".markdown-body h7 { color: red; }" & vbLf &
            ".markdown-body h1 { font-size: big; }" & vbLf &
            "@import url(""x.css"");" & vbLf &
            "@supports (display: grid) { .markdown-body { line-height: 3; } }" & vbLf &
            "@media (min-width: 100px) { .markdown-body { line-height: 3; } }" & vbLf &
            ".markdown-body h2 { & span { color: red; } font-size: 2em; }" & vbLf &
            "stray }" & vbLf &
            "}" & vbLf &
            "@media (prefers-color-scheme: dark) { broken }" & vbLf &
            EndMark
        Dim read As StyleEditorRead = StyleEditorSheet.Read(css)
        ' margin・!important・h7・big・@import・@supports・@media（幅）・入れ子・stray（{ のない文字。続く } とで 1 つ）・余った }・
        ' 配色の @media の中の broken（} は @media を閉じる）
        Assert.AreEqual(11, read.Unhandled)
        Assert.AreEqual(2D, read.Values.GetNumber(Item("body.lineHeight")).Value)
        Assert.AreEqual(2D, read.Values.GetNumber(Item("h2.size")).Value)
        Assert.AreEqual(2, read.Values.Count)
    End Sub

    ''' <summary>閉じていない規則は、扱えない記述として数え、それまでの値は読む。</summary>
    <TestMethod>
    Public Sub CountsUnclosedRule()
        Dim css As String = BeginMark & vbLf & ".markdown-body { line-height: 2; }" & vbLf & ".markdown-body h1 { font-size: 2em;" & vbLf & EndMark
        Dim read As StyleEditorRead = StyleEditorSheet.Read(css)
        Assert.AreEqual(1, read.Unhandled)
        Assert.AreEqual(2D, read.Values.GetNumber(Item("body.lineHeight")).Value)
    End Sub

    ' ---- ファイルの中で差し替える ----

    ''' <summary>範囲がなければ、終わりに空行を 1 つ置いて足す（範囲の外は変えない。最後に改行）。2 回目は同じ位置で差し替える。</summary>
    <TestMethod>
    Public Sub AppendsThenReplacesInPlace()
        Dim original As String = "/* mine */" & vbCrLf & ".markdown-body h1 { color: red; }"
        Dim first As String = StyleEditorSheet.Apply(original, SampleValues())
        StringAssert.StartsWith(first, original & vbCrLf & vbCrLf & "/* ==== スタイルエディタの範囲")
        StringAssert.EndsWith(first, "==== */" & vbCrLf)
        Dim values As New StyleEditorValues()
        values.SetNumber(Item("body.lineHeight"), 2D)
        Dim second As String = StyleEditorSheet.Apply(first, values)
        Assert.AreEqual(original & vbCrLf & vbCrLf & StyleEditorSheet.Block(values, vbCrLf) & vbCrLf, second)
        ' 終わりが改行のファイルには、空行 1 つだけを置く
        Assert.AreEqual("a {}" & vbCrLf & vbCrLf & StyleEditorSheet.Block(values, vbCrLf) & vbCrLf, StyleEditorSheet.Apply("a {}" & vbCrLf, values))
        ' 空のファイルには、範囲だけ
        Assert.AreEqual(StyleEditorSheet.Block(values, vbCrLf) & vbCrLf, StyleEditorSheet.Apply("", values))
    End Sub

    ''' <summary>前へ移した範囲は、その位置のまま書き直す。範囲の外の文字（後ろも）は変えない。</summary>
    <TestMethod>
    Public Sub KeepsMovedRangePosition()
        Dim values As New StyleEditorValues()
        values.SetNumber(Item("h1.size"), 3D)
        Dim css As String = "/* head */" & vbLf & StyleEditorSheet.Block(New StyleEditorValues(), vbLf) & vbLf & ".markdown-body h1 { color: red; }" & vbLf
        Dim applied As String = StyleEditorSheet.Apply(css, values)
        Assert.AreEqual("/* head */" & vbLf & StyleEditorSheet.Block(values, vbLf) & vbLf & ".markdown-body h1 { color: red; }" & vbLf, applied)
    End Sub

    ''' <summary>値がなく範囲もなければ、ファイルを変えない。範囲があれば印だけを残す。</summary>
    <TestMethod>
    Public Sub EmptyValuesKeepFileOrLeaveMarks()
        Dim css As String = "a {}" & vbCrLf
        Assert.AreSame(css, StyleEditorSheet.Apply(css, New StyleEditorValues()))
        Dim withRange As String = StyleEditorSheet.Apply(css, SampleValues())
        Assert.AreEqual(css & vbCrLf & StyleEditorSheet.Block(New StyleEditorValues(), vbCrLf) & vbCrLf, StyleEditorSheet.Apply(withRange, New StyleEditorValues()))
    End Sub

    ''' <summary>改行は、ファイルで最初に現れる改行の形に合わせる（LF だけのファイルには CR を入れない）。</summary>
    <TestMethod>
    Public Sub FollowsFileNewlines()
        Assert.AreEqual(vbCrLf, StyleEditorSheet.NewlineOf("a" & vbCrLf & "b"))
        Assert.AreEqual(vbLf, StyleEditorSheet.NewlineOf("a" & vbLf & "b"))
        Assert.AreEqual(vbCrLf, StyleEditorSheet.NewlineOf("a"))
        ' 混ざっていれば、最初に現れる改行の形
        Assert.AreEqual(vbLf, StyleEditorSheet.NewlineOf("a" & vbLf & "b" & vbCrLf & "c"))
        Assert.AreEqual(vbCrLf, StyleEditorSheet.NewlineOf("a" & vbCrLf & "b" & vbLf & "c"))
        Dim applied As String = StyleEditorSheet.Apply("a {}" & vbLf, SampleValues())
        Assert.IsFalse(applied.Contains(vbCr))
    End Sub

    ''' <summary>印が壊れていれば保存の差し替えはしない。見本では、終わりに範囲を足したものを使う。</summary>
    <TestMethod>
    Public Sub BrokenMarksRefuseApplyButPreviewAppends()
        Dim css As String = BeginMark & vbLf & "a {}" & vbLf
        Assert.ThrowsExactly(Of InvalidOperationException)(Sub() StyleEditorSheet.Apply(css, SampleValues()))
        Dim preview As String = StyleEditorSheet.Preview(css, SampleValues())
        StringAssert.StartsWith(preview, css & vbLf)
        StringAssert.Contains(preview, "font-size: 17px;")
        Assert.AreEqual(StyleEditorRangeState.Broken, StyleEditorSheet.Read(css).Range.State)
        Assert.AreEqual(0, StyleEditorSheet.Read(css).Values.Count)
    End Sub

End Class
