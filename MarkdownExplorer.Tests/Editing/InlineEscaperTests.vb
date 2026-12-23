Imports MarkdownExplorer.Core.Editing
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>打った文字の書き方（02 §7.7、04 §7.4。M4-50）。</summary>
<TestClass>
Public Class InlineEscaperTests

    ''' <summary>text 全体を書く。trimStart・trimEnd は、指定しなければ atLineStart・atLineEnd と同じ（行の始め・終わりは中身の始め・終わり）。</summary>
    Private Shared Function Escape(text As String, Optional inTable As Boolean = False, Optional inHeading As Boolean = False,
                                   Optional atLineStart As Boolean = True, Optional atLineEnd As Boolean = True, Optional nextSource As Char? = Nothing,
                                   Optional trimStart As Boolean? = Nothing, Optional trimEnd As Boolean? = Nothing) As EscapedText
        Dim needs As EscapeNeed() = InlineEscaper.Needs(text, inTable, inHeading, atLineStart, atLineEnd, nextSource)
        Return InlineEscaper.Write(text, 0, text.Length, needs, If(trimStart, atLineStart), If(trimEnd, atLineEnd))
    End Function

    ''' <summary>
    ''' inTableCell なら、改行は <c>&lt;br&gt;</c>（見えている文字は改行のまま・ソースの 4 文字）。先頭の改行は残し（前の空白は除く）、後ろの改行は除く
    ''' （M4-228）。
    ''' </summary>
    <TestMethod>
    Public Sub WritesLineBreaks()
        Dim text As String = " " & vbLf & " a" & vbLf & "*b" & vbLf & " "
        Dim needs As EscapeNeed() = InlineEscaper.Needs(text, True, False, False, False, Nothing)
        Dim written As EscapedText = InlineEscaper.Write(text, 0, text.Length, needs, True, True, inTableCell:=True)
        Assert.AreEqual("<br> a<br>\*b", written.Source)
        Assert.AreEqual(vbLf & " a" & vbLf & "*b", written.Visible)
        CollectionAssert.AreEqual({4, 1, 1, 4, 2, 1}, written.Widths)
        ' inTableCell でなければ空白
        Assert.AreEqual("a \*b", InlineEscaper.Write(text, 0, text.Length, needs, True, True).Source)
    End Sub

    ''' <summary>いつも付ける文字（強調・コード・リンク・HTML・取り消し線・数式の記号と、\ 自身）。日本語・数字・ふつうの記号には付けない。</summary>
    <TestMethod>
    Public Sub EscapesMarkupCharacters()
        Assert.AreEqual("a\*b\_c\`d\[e\]f\<g\~h\$i\\j", Escape("a*b_c`d[e]f<g~h$i\j").Source)
        Assert.AreEqual("合計は 1,280 件です。12:30、R&D、C# 入門、50% (税込) {x} 3 > 2 = 1 + 1 - 0 | x", Escape("合計は 1,280 件です。12:30、R&D、C# 入門、50% (税込) {x} 3 > 2 = 1 + 1 - 0 | x").Source)
    End Sub

    ''' <summary>表のセルでは |、見出しの終わりの # の並びに付ける（見出しの中の C# には付けない）。</summary>
    <TestMethod>
    Public Sub EscapesByContext()
        Assert.AreEqual("a \| b", Escape("a | b", inTable:=True).Source)
        Assert.AreEqual("a | b", Escape("a | b").Source)
        Assert.AreEqual("C# 入門 \#\#", Escape("C# 入門 ##", inHeading:=True).Source)
        Assert.AreEqual("C# 入門", Escape("C# 入門", inHeading:=True).Source)
        ' 見出しの終わりでなければ付けない
        Assert.AreEqual("入門 ##", Escape("入門 ##", inHeading:=True, atLineEnd:=False).Source)
    End Sub

    ''' <summary>行の始めの見出し・引用・リスト・番号付きのリスト・区切り線・見出しの下線の印に付ける（働かない形には付けない）。</summary>
    <TestMethod>
    Public Sub EscapesLineStartMarks()
        Assert.AreEqual("\# 見出し", Escape("# 見出し").Source)
        Assert.AreEqual("\> 引用", Escape("> 引用").Source)
        Assert.AreEqual("\- 項目", Escape("- 項目").Source)
        Assert.AreEqual("\+ 項目", Escape("+ 項目").Source)
        Assert.AreEqual("2026\. 年", Escape("2026. 年").Source)
        Assert.AreEqual("1\) 項目", Escape("1) 項目").Source)
        Assert.AreEqual("\===", Escape("===").Source)
        Assert.AreEqual("\- - -", Escape("- - -").Source)
        ' 働かない形には付けない
        Assert.AreEqual("#タグ", Escape("#タグ").Source)
        Assert.AreEqual("-1 度", Escape("-1 度").Source)
        Assert.AreEqual("2026.12.06", Escape("2026.12.06").Source)
        Assert.AreEqual("1,280 件", Escape("1,280 件").Source)
        ' 行の始めでなければ付けない
        Assert.AreEqual("- 項目", Escape("- 項目", atLineStart:=False).Source)
        ' 行の始めの空白（書かない）の後の印にも付ける
        Assert.AreEqual("\- 項目", Escape("  - 項目").Source)
        Assert.AreEqual("\# a", Escape(" # a").Source)
        Assert.AreEqual("\> x", Escape(ChrW(&HA0) & "> x").Source)
        Assert.AreEqual("1\. a", Escape(vbLf & "1. a").Source)
        Assert.AreEqual("\---", Escape("  ---").Source)
        ' 印の後の NBSP・改行も空白とみなす（Write で空白にするため）
        Assert.AreEqual("\- x", Escape("-" & ChrW(&HA0) & "x").Source)
    End Sub

    ''' <summary>文字の参照・絵文字・自動リンクの形を作るときだけ、&amp; と : に付ける。</summary>
    <TestMethod>
    Public Sub EscapesReferencesEmojiAndSchemes()
        Assert.AreEqual("\&amp; と \&#123; と R&D", Escape("&amp; と &#123; と R&D").Source)
        Assert.AreEqual("\:smile: と 12:30 と 注意:", Escape(":smile: と 12:30 と 注意:").Source)
        ' 時刻には付けない。英字のない名前は、絵文字の名前（+1・100 など）だけ。続いた形も見つける
        Assert.AreEqual("12:30:45 と \:+1: と \:100: と \:a\:b:", Escape("12:30:45 と :+1: と :100: と :a:b:").Source)
        Assert.AreEqual("https\://example.com と mailto\:a@b と Note: x と C:foo と HTTP\://x", Escape("https://example.com と mailto:a@b と Note: x と C:foo と HTTP://x").Source)
        ' www. は \ で止められない（変換し直して比べ、描き直す。04 §7.4）
        Assert.AreEqual("www.example.com", Escape("www.example.com").Source)
    End Sub

    ''' <summary>ランの最後の ! は、ソースの直後がリンク（[）のときだけ付ける。</summary>
    <TestMethod>
    Public Sub EscapesBangBeforeLinks()
        Assert.AreEqual("注意\!", Escape("注意!", nextSource:="["c).Source)
        Assert.AreEqual("注意!", Escape("注意!", nextSource:="*"c).Source)
        Assert.AreEqual("注意!", Escape("注意!").Source)
    End Sub

    ''' <summary>行の始めの空白・行の終わりの空白は除き、改行と NBSP は空白にする。見えている文字と、文字ごとのソースの文字数を返す。</summary>
    <TestMethod>
    Public Sub TrimsBlanksAndReportsWidths()
        Dim written As EscapedText = Escape("    a*b  ")
        Assert.AreEqual("a\*b", written.Source)
        Assert.AreEqual("a*b", written.Visible)
        CollectionAssert.AreEqual({1, 2, 1}, written.Widths)
        Assert.AreEqual(" a b ", Escape(" a" & vbLf & "b" & ChrW(&HA0), atLineStart:=False, atLineEnd:=False).Source)
        ' 行の始めでなくても、中身の始め（表のセル・見出し）なら空白を除く
        Assert.AreEqual("- x", Escape("  - x  ", atLineStart:=False, atLineEnd:=False, trimStart:=True, trimEnd:=True).Source)
        ' 範囲の途中では、行の始め・終わりでも空白を除かない
        Dim text As String = "  ab  "
        Dim needs As EscapeNeed() = InlineEscaper.Needs(text, False, False, True, True, Nothing)
        Assert.AreEqual(" a", InlineEscaper.Write(text, 1, 3, needs, True, True).Source)
        ' 途中の範囲の文字ごとのソースの文字数
        Dim marked As String = "x*y_z"
        Dim middle As EscapedText = InlineEscaper.Write(marked, 1, 4, InlineEscaper.Needs(marked, False, False, False, False, Nothing), False, False)
        Assert.AreEqual("\*y\_", middle.Source)
        CollectionAssert.AreEqual({2, 1, 2}, middle.Widths)
    End Sub

    ''' <summary>行の始めの印は、文字全体で決める（打った所の外の文字も Context になる）。</summary>
    <TestMethod>
    Public Sub MarksContextTriggers()
        Dim needs As EscapeNeed() = InlineEscaper.Needs("- a*b &amp;", False, False, True, True, Nothing)
        Assert.AreEqual(EscapeNeed.Context, needs(0))
        Assert.AreEqual(EscapeNeed.Always, needs(3))
        Assert.AreEqual(EscapeNeed.Context, needs(6))
        Assert.AreEqual(EscapeNeed.None, needs(1))
    End Sub

    ''' <summary>コードのランに書けない文字（`・改行・表のセルの |）。</summary>
    <TestMethod>
    Public Sub RefusesCodeCharacters()
        Assert.IsNull(InlineEscaper.CodeRefusal("a*b | c", inTable:=False))
        Assert.IsNotNull(InlineEscaper.CodeRefusal("a`b", False))
        Assert.IsNotNull(InlineEscaper.CodeRefusal("a" & vbLf & "b", False))
        Assert.IsNotNull(InlineEscaper.CodeRefusal("a|b", True))
    End Sub

    ''' <summary>
    ''' 書いた文字を段落・見出し・表のセル・リストの項目に置いて変換し直すと、ランの見えている文字が、打った文字（行の始めと終わりの空白を除く）になる。
    ''' </summary>
    <TestMethod>
    Public Sub RoundTripsThroughTheParser()
        Dim inputs As String() = {
            "a*b*c", "**太字**", "_x_", "`code`", "[リンク](x.md)", "![画像](i.png)", "<b>生</b>", "<https://example.com>", "~~消し~~", "$x$",
            "\*", "a\b", "&amp;", "&#123;", ":smile:", "https://example.com", "mailto:a@b.c", "# 見出し", "> 引用", "- 項目", "+ 項目",
            "1. 項目", "12) 項目", "===", "---", "- - -", "| a |", "a | b", "2 * 3 = 6", "100% (税込)", "R&D", "C# 入門 ##", "注意:",
            "  - 項目", "  # 見出し", "  1. 項目", "  ---", ChrW(&HA0) & "> 引用", "12:30:45", ":+1:", ":)", "^^^", "1 行目" & vbLf & "- 2 行目"}
        For Each input As String In inputs
            Check("{0}", input, inTable:=False, inHeading:=False, atLineStart:=True)
            Check("段落の前" & vbLf & "{0}", input, inTable:=False, inHeading:=False, atLineStart:=True)
            Check("- {0}", input, inTable:=False, inHeading:=False, atLineStart:=True)
            ' ATX の見出し・表のセルの中は、行の始めとして扱わない（EditMap と同じ）
            Check("# {0}", input, inTable:=False, inHeading:=True, atLineStart:=False)
            Check("| h |" & vbLf & "|---|" & vbLf & "| {0} |", input, inTable:=True, inHeading:=False, atLineStart:=False)
            ' Setext の見出しの行
            Check("{0}" & vbLf & "===", input, inTable:=False, inHeading:=True, atLineStart:=True)
        Next
    End Sub

    ''' <summary>input を書いて template の {0} に置き、変換し直して、最後のランの文字が input になるかを確かめる。</summary>
    Private Shared Sub Check(template As String, input As String, inTable As Boolean, inHeading As Boolean, atLineStart As Boolean)
        ' 表のセル・見出しの中身の前後の空白は、パーサが除くので書かない（ランは中身の始め・終わりにある）
        Dim written As EscapedText = Escape(input, inTable:=inTable, inHeading:=inHeading, atLineStart:=atLineStart, atLineEnd:=Not inTable,
                                            trimStart:=True, trimEnd:=True)
        Dim source As String = String.Format(Globalization.CultureInfo.InvariantCulture, template, written.Source)
        Dim map As EditMap = EditRendering.Check(source, "abcd0123")
        Dim texts As New List(Of String)()
        For Each run As EditRun In map.Runs
            texts.Add(run.Text)
        Next
        Dim message As String = "入力 " & input & " / ソース " & source.Replace(vbLf, "⏎")
        Assert.IsTrue(texts.Count >= 1, message)
        Assert.AreEqual(written.Visible, texts(texts.Count - 1), message)
    End Sub

End Class
