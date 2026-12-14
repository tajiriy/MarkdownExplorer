Imports MarkdownExplorer.Core.Editing
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>簡易編集のブロック・ランの対応（02 §7.7、04 §7.4。M4-49）。</summary>
<TestClass>
Public Class EditMapTests

    Private Const Token As String = "abcd0123"

    Friend Shared ReadOnly Sample As String = String.Join(vbLf, {
        "# 見出し **太字**",
        "",
        "本文の a\*b &amp; :smile: と `code 1` と [リンク](x.md)",
        "次の行",
        "",
        "| 名前 | 数 |",
        "|:--|--:|",
        "| りんご | 3 |",
        "",
        "> - [ ] 項目 12",
        ">   続き",
        "",
        "https://example.com/ と ![代替](i.png) と ` x ` と $a+b$"})

    Private Shared Function MapOf(source As String) As EditMap
        Return EditRendering.Check(source, Token)
    End Function

    Private Shared Function Texts(map As EditMap) As String()
        Dim result As New List(Of String)()
        For Each run As EditRun In map.Runs
            result.Add(run.Text)
        Next
        Return result.ToArray()
    End Function

    ''' <summary>ランの見えている文字と、ソースの範囲（<c>\</c> を付けた文字・表のセルの前後の空白・コードの区切り）。</summary>
    <TestMethod>
    Public Sub MapsRunsToSource()
        Dim map As EditMap = MapOf(Sample)
        Assert.AreEqual(Token, map.Token)
        CollectionAssert.AreEqual({"見出し ", "太字", "本文の a*b ", " ", " と ", "code 1", " と ", "リンク", "次の行",
                                   "名前", "数", "りんご", "3", " 項目 12", "続き", " と ", " と ", "x", " と "}, Texts(map))
        Dim sources As New List(Of String)()
        For Each run As EditRun In map.Runs
            sources.Add(Sample.Substring(run.Start, run.Length))
        Next
        CollectionAssert.AreEqual({"見出し ", "太字", "本文の a\*b ", " ", " と ", "code 1", " と ", "リンク", "次の行",
                                   "名前", "数", "りんご", "3", " 項目 12", "続き", " と ", " と ", "x", " と "}, sources)
        ' 見えている位置からソースの位置へ（\* の後ろは 1 つずれる）
        Dim escaped As EditRun = map.Runs(2)
        Assert.AreEqual(escaped.Start + 5, escaped.SourceIndex(5))
        Assert.AreEqual("\"c, Sample(escaped.SourceIndex(5)))
        Assert.AreEqual("b"c, Sample(escaped.SourceIndex(6)))
        Assert.AreEqual(escaped.Start + escaped.Length, escaped.SourceIndex(escaped.Text.Length))
        Assert.AreEqual(EditRunKind.Code, map.Runs(5).Kind)
        Assert.AreEqual(EditRunKind.Code, map.Runs(17).Kind)
        Assert.AreEqual(EditRunKind.Text, map.Runs(2).Kind)
    End Sub

    ''' <summary>CRLF の文書でも、ランは改行を含まず、ソースの位置が合う。</summary>
    <TestMethod>
    Public Sub MapsCrLfDocuments()
        Dim source As String = "1 行目" & vbCrLf & "2 行目" & vbCrLf & vbCrLf & "- 項目" & vbCrLf
        Dim map As EditMap = MapOf(source)
        CollectionAssert.AreEqual({"1 行目", "2 行目", "項目"}, Texts(map))
        For Each run As EditRun In map.Runs
            Assert.AreEqual(run.Text, source.Substring(run.Start, run.Length))
        Next
    End Sub

    ''' <summary>ランの印（表のセル・見出し・行の始めと終わり・空になったときに消す記号）。</summary>
    <TestMethod>
    Public Sub MarksRunContexts()
        Dim runs As IReadOnlyList(Of EditRun) = MapOf(Sample).Runs
        ' 見出し
        ' ATX の見出しの中は、行の始めとして扱わない（行の始めの記号が働かない）
        Assert.IsTrue(runs(0).InHeading AndAlso Not runs(0).AtLineStart AndAlso Not runs(0).AtLineEnd)
        Assert.IsTrue(runs(1).InHeading AndAlso runs(1).AtLineEnd)
        Assert.AreEqual(2, runs(1).RemoveBefore)
        Assert.AreEqual(2, runs(1).RemoveAfter)
        ' 段落の行の始めと終わり（改行の前後）
        Assert.IsTrue(runs(2).AtLineStart AndAlso Not runs(2).AtLineEnd)
        Assert.IsTrue(runs(7).AtLineEnd AndAlso Not runs(7).AtLineStart)
        Assert.IsTrue(runs(8).AtLineStart AndAlso runs(8).AtLineEnd)
        ' リンクの中: [ と ](x.md)
        Assert.AreEqual(1, runs(7).RemoveBefore)
        Assert.AreEqual(7, runs(7).RemoveAfter)
        ' コード: 区切り（と前後の空白）
        Assert.AreEqual(1, runs(5).RemoveBefore)
        Assert.AreEqual(1, runs(5).RemoveAfter)
        Assert.AreEqual(2, runs(17).RemoveBefore)
        Assert.AreEqual(2, runs(17).RemoveAfter)
        ' ふつうの文字は消す記号がない
        Assert.AreEqual(0, runs(2).RemoveBefore + runs(2).RemoveAfter)
        ' 表のセル
        For i As Integer = 9 To 12
            Assert.IsTrue(runs(i).InTable, i.ToString())
        Next
        Assert.IsFalse(runs(2).InTable)
        ' 表のセルの中は、行の始め・終わりとして扱わない
        Assert.IsFalse(runs(9).AtLineStart OrElse runs(9).AtLineEnd)
        ' Setext の見出しの行は、行の始め・終わりとして扱う
        Dim setext As EditRun = MapOf("見出し" & vbLf & "===").Runs(0)
        Assert.IsTrue(setext.InHeading AndAlso setext.AtLineStart AndAlso setext.AtLineEnd)
        ' タスクリストの印の後は、行の始めではない
        Assert.IsFalse(runs(13).AtLineStart)
        Assert.IsTrue(runs(14).AtLineStart)
    End Sub

    ''' <summary>空になったときに消す記号: ランだけを包む強調・取り消し線・リンク（入れ子も）とコードの区切り。ランが一部だけのときは消さない。</summary>
    <TestMethod>
    Public Sub MeasuresWrappingMarks()
        ' 強調の中のコード: ** と ` で前後 3 文字ずつ
        Dim code As EditRun = MapOf("**`x`**").Runs(0)
        Assert.AreEqual(EditRunKind.Code, code.Kind)
        Assert.AreEqual(3, code.RemoveBefore)
        Assert.AreEqual(3, code.RemoveAfter)
        ' 取り消し線
        Dim strike As EditRun = MapOf("~~a~~").Runs(0)
        Assert.AreEqual(2, strike.RemoveBefore)
        Assert.AreEqual(2, strike.RemoveAfter)
        ' 強調の中で、\ を含む 1 つのラン
        Dim escaped As EditRun = MapOf("**a\*b**").Runs(0)
        Assert.AreEqual("a*b", escaped.Text)
        Assert.AreEqual(2, escaped.RemoveBefore)
        Assert.AreEqual(2, escaped.RemoveAfter)
        ' 入れ子（強調の中のリンク）
        Dim nested As EditRun = MapOf("**[a](x)**").Runs(0)
        Assert.AreEqual(3, nested.RemoveBefore)
        Assert.AreEqual(6, nested.RemoveAfter)
        ' ランが強調の一部だけのとき
        Dim partialRuns As IReadOnlyList(Of EditRun) = MapOf("**a** b").Runs
        Assert.AreEqual(2, partialRuns(0).RemoveBefore)
        Assert.AreEqual(0, partialRuns(1).RemoveBefore + partialRuns(1).RemoveAfter)
        Dim mixed As IReadOnlyList(Of EditRun) = MapOf("**a `c` b**").Runs
        CollectionAssert.AreEqual({"a ", "c", " b"}, Texts(MapOf("**a `c` b**")))
        For Each run As EditRun In mixed
            If run.Kind = EditRunKind.Code Then
                Assert.AreEqual(1, run.RemoveBefore)
            Else
                Assert.AreEqual(0, run.RemoveBefore + run.RemoveAfter)
            End If
        Next
    End Sub

    ''' <summary>ブロックの種類の判定（フロントマター・字下げのコード・mermaid 以外のフェンス・Setext の見出し）と、番号を持たないもの（生の HTML・リンクの参照の定義）、空の文書。</summary>
    <TestMethod>
    Public Sub ClassifiesBlocks()
        Dim source As String = String.Join(vbLf, {
            "---",                      ' 0
            "title: 見本",              ' 1
            "---",                      ' 2
            "",                         ' 3
            "見出し",                   ' 4
            "===",                      ' 5
            "",                         ' 6
            "    字下げのコード",       ' 7
            "",                         ' 8
            "```vb",                    ' 9
            "Dim a As Integer",         ' 10
            "```",                      ' 11
            "",                         ' 12
            "<div>生</div>",            ' 13
            "",                         ' 14
            "[ref]: https://example.com", ' 15
            "",                         ' 16
            "> | a |",                  ' 17
            "> |---|",                  ' 18
            "> | 1 |"})                 ' 19
        Dim map As EditMap = MapOf(source)
        Dim kinds As New List(Of String)()
        For Each block As EditBlock In map.Blocks
            kinds.Add(block.Kind.ToString() & "@" & block.StartLine & "-" & block.EndLine)
        Next
        CollectionAssert.AreEqual({"FrontMatter@0-2", "Heading@4-5", "CodeBlock@7-7", "CodeBlock@9-11", "Quote@17-19", "Table@17-19"}, kinds, String.Join(", ", kinds))
        Assert.AreEqual("メタ情報", map.Blocks(0).Name)
        ' 引用の中の表も、区切りの行が分かる
        Assert.IsNotNull(map.Blocks(5).Table)
        Assert.AreEqual(18, map.Blocks(5).Table.DelimiterLine)
        ' 空の文書
        Assert.AreEqual(0, MapOf("").Blocks.Count)
        Assert.AreEqual(0, MapOf("").Runs.Count)
    End Sub

    ''' <summary>コードブロックの最後の &gt; だけの行は、中身なので、ブロックの終わりの行に含める（引用の中の空行のように除かない）。</summary>
    <TestMethod>
    Public Sub KeepsQuoteMarkLinesInCode()
        Dim map As EditMap = MapOf("```" & vbLf & "a" & vbLf & ">")
        Assert.AreEqual(EditBlockKind.CodeBlock, map.Blocks(0).Kind)
        Assert.AreEqual(2, map.Blocks(0).EndLine)
    End Sub

    ''' <summary>ブロックの種類・行・外側・削除の対象・表の行。</summary>
    <TestMethod>
    Public Sub MapsBlocks()
        Dim source As String = String.Join(vbCrLf, {
            "# 見出し",                 ' 0
            "",                         ' 1
            "- 項目 A",                 ' 2
            "",                         ' 3
            "  続きの段落",             ' 4
            "- 項目 B",                 ' 5
            "",                         ' 6
            "> 引用の 1 段落目",        ' 7
            ">",                        ' 8
            "> 2 段落目",               ' 9
            "",                         ' 10
            "> [!NOTE]",                ' 11
            "> メモ",                   ' 12
            "",                         ' 13
            "| a | b |",                ' 14
            "|---|--:|",                ' 15
            "| 1 | 2 |",                ' 16
            "| 3 | 4 |",                ' 17
            "",                         ' 18
            "```mermaid",               ' 19
            "flowchart LR",             ' 20
            "```",                      ' 21
            "",                         ' 22
            "$$",                       ' 23
            "x",                        ' 24
            "$$",                       ' 25
            "",                         ' 26
            "---",                      ' 27
            "",                         ' 28
            "<div>生</div>",            ' 29
            ""})
        Dim map As EditMap = MapOf(source)
        Dim kinds As New List(Of String)()
        For Each block As EditBlock In map.Blocks
            kinds.Add(block.Kind.ToString() & "@" & block.StartLine & "-" & block.EndLine)
        Next
        ' アラートの最初の段落は、Markdig では [!NOTE] の行から始まる
        CollectionAssert.AreEqual({"Heading@0-0", "List@2-5", "ListItem@2-4", "Paragraph@2-2", "Paragraph@4-4", "ListItem@5-5", "Paragraph@5-5",
                                   "Quote@7-9", "Paragraph@7-7", "Paragraph@9-9", "Alert@11-12", "Paragraph@11-12", "Table@14-17",
                                   "Diagram@19-21", "Math@23-25", "ThematicBreak@27-27"}, kinds)
        ' 外側
        Assert.AreEqual(-1, map.Blocks(0).Parent)
        Assert.AreEqual(2, map.Blocks(3).Parent)
        Assert.AreEqual(1, map.Blocks(2).Parent)
        ' 削除の対象: 項目の最初の段落は項目、2 つ目の段落はそれ自身、引用の段落はそれ自身、アラートの段落はアラート
        Assert.AreEqual(2, map.Blocks(3).DeleteTarget)
        Assert.AreEqual(4, map.Blocks(4).DeleteTarget)
        Assert.AreEqual(5, map.Blocks(6).DeleteTarget)
        Assert.AreEqual(8, map.Blocks(8).DeleteTarget)
        Assert.AreEqual(10, map.Blocks(11).DeleteTarget)
        Assert.AreEqual(12, map.Blocks(12).DeleteTarget)
        ' 表の行
        Dim table As EditTable = map.Blocks(12).Table
        Assert.IsNotNull(table)
        Assert.AreEqual(14, table.HeaderLine)
        Assert.AreEqual(15, table.DelimiterLine)
        CollectionAssert.AreEqual({16, 17}, table.BodyLines.ToArray())
        Assert.IsNull(map.Blocks(0).Table)
        ' 表のセルのランは表のブロックに属す
        For Each run As EditRun In map.Runs
            If run.InTable Then Assert.AreEqual(12, run.Block)
        Next
        Assert.AreEqual("段落", map.Blocks(3).Name)
        Assert.AreEqual("リストの項目", map.Blocks(2).Name)
    End Sub

    ''' <summary>2 段落の脚注・アラートの最初の段落（印の行を共有する）は外側を、2 段落目はそれ自身を削除の対象にする。</summary>
    <TestMethod>
    Public Sub ClimbsMarkerLinesForDeletion()
        Dim source As String = String.Join(vbLf, {
            "本文[^1]",                 ' 0
            "",                         ' 1
            "> [!NOTE]",                ' 2
            "> 1 段落目",               ' 3
            ">",                        ' 4
            "> 2 段落目",               ' 5
            "",                         ' 6
            "[^1]: 脚注の 1 段落目",    ' 7
            "",                         ' 8
            "    脚注の 2 段落目"})     ' 9
        Dim map As EditMap = MapOf(source)
        Dim alert As EditBlock = map.Blocks.First(Function(b) b.Kind = EditBlockKind.Alert)
        Dim footnote As EditBlock = map.Blocks.First(Function(b) b.Kind = EditBlockKind.Footnote)
        Dim alertParagraphs As EditBlock() = map.Blocks.Where(Function(b) b.Parent = alert.Index).ToArray()
        Dim footnoteParagraphs As EditBlock() = map.Blocks.Where(Function(b) b.Parent = footnote.Index).ToArray()
        Assert.AreEqual(2, alertParagraphs.Length)
        Assert.AreEqual(alert.Index, alertParagraphs(0).DeleteTarget)
        Assert.AreEqual(alertParagraphs(1).Index, alertParagraphs(1).DeleteTarget)
        Assert.AreEqual(2, footnoteParagraphs.Length)
        Assert.AreEqual(footnote.Index, footnoteParagraphs(0).DeleteTarget)
        Assert.AreEqual(footnoteParagraphs(1).Index, footnoteParagraphs(1).DeleteTarget)
        Assert.AreEqual(7, footnote.StartLine)
        Assert.AreEqual("脚注", footnote.Name)
    End Sub

    ''' <summary>ただ 1 つの項目のリスト・引用の中のただ 1 つのリストは、外側をたどって削除する。</summary>
    <TestMethod>
    Public Sub ClimbsSoleChildrenForDeletion()
        Dim map As EditMap = MapOf("> - 項目" & vbLf & vbLf & "後")
        ' Quote@0, List@0, ListItem@0, Paragraph@0, Paragraph(後)
        Assert.AreEqual(EditBlockKind.Paragraph, map.Blocks(3).Kind)
        Assert.AreEqual(0, map.Blocks(3).DeleteTarget)
        Assert.AreEqual(4, map.Blocks(4).DeleteTarget)
    End Sub

    ''' <summary>行の中にソースの位置が合わないもの（絵文字・文字の参照・自動リンク・数式）はランにならない。</summary>
    <TestMethod>
    Public Sub SkipsUnmappableInlines()
        CollectionAssert.AreEqual({" ", " ", " ", " "}, Texts(MapOf(":smile: &copy; <https://example.com> $x$ www.example.com")))
    End Sub

    ''' <summary>確かめ（描かずに対応だけ）は、同じ目印で同じ形の対応を作り、形が変われば違うと分かる。</summary>
    <TestMethod>
    Public Sub ComparesShapes()
        Dim map As EditMap = MapOf(Sample)
        Assert.IsTrue(map.SameShape(MapOf(Sample)))
        ' 見出しの文字を変えた（目次の id が替わる）
        Assert.IsFalse(map.SameShape(MapOf(Sample.Replace("# 見出し", "# 見だし"))))
        ' ランの文字を変えた
        Assert.IsFalse(map.SameShape(MapOf(Sample.Replace("次の行", "次の文"))))
        ' 自動リンクになった
        Assert.IsFalse(map.SameShape(MapOf(Sample.Replace("次の行", "www.example.com"))))
        ' ブロックが減った
        Assert.IsFalse(map.SameShape(MapOf(Sample.Replace("| りんご | 3 |", ""))))
        Assert.IsFalse(map.SameShape(Nothing))
    End Sub

    ''' <summary>
    ''' 表のセルの <c>&lt;br&gt;</c>（<c>&lt;br/&gt;</c>・<c>&lt;BR /&gt;</c> も）は、ランの中の改行（ソースのタグの文字数に対応）。改行だけのもの・表の外の
    ''' <c>&lt;br&gt;</c> はランにしない（04 §7.4。M4-228）。
    ''' </summary>
    <TestMethod>
    Public Sub MapsLineBreaksInCells()
        Dim source As String = String.Join(vbLf, {"| 名前 | 備考 |", "|---|---|", "| a<br>b | <BR />c<br/> |", "| **x**<br>**y** | <br> |", "| **p**<br>q | z |", "", "s<br>t"})
        Dim map As EditMap = MapOf(source)
        CollectionAssert.AreEqual({"名前", "備考", "a" & vbLf & "b", vbLf & "c" & vbLf, "x", "y", "p", vbLf & "q", "z", "s", "t"}, Texts(map))
        Dim sources As New List(Of String)()
        For Each run As EditRun In map.Runs
            sources.Add(source.Substring(run.Start, run.Length))
        Next
        CollectionAssert.AreEqual({"名前", "備考", "a<br>b", "<BR />c<br/>", "x", "y", "p", "<br>q", "z", "s", "t"}, sources)
        ' 改行 1 文字が、タグの文字数に対応する
        Dim cell As EditRun = map.Runs(3)
        Assert.AreEqual(cell.Start + 6, cell.SourceIndex(1))
        Assert.AreEqual(cell.Start + 7, cell.SourceIndex(2))
        Assert.AreEqual(cell.Start + 12, cell.SourceIndex(3))
        Assert.IsTrue(cell.InTable AndAlso cell.AtContentStart AndAlso cell.AtContentEnd)
        ' 強調の後の改行から始まるランは、中身の始めではない
        Assert.IsFalse(map.Runs(7).AtContentStart)
        Assert.IsFalse(map.Runs(9).InTable)
    End Sub

End Class
