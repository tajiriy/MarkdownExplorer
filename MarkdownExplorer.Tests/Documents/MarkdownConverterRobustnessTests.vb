Imports System.Diagnostics
Imports System.Text
Imports System.Threading
Imports MarkdownExplorer.Core.Documents
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>他人が書いた文書で、変換が止まらない・落ちない（M4-286。B-MD-01〜04）。時間は余裕のある上限（10 秒）だけを見る。測った値は出力に書く。</summary>
<TestClass>
Public Class MarkdownConverterRobustnessTests

    Public Property TestContext As TestContext

    Private Const Limit As Integer = 10000

    Private Function Measure(name As String, work As Action) As Long
        Dim watch As Stopwatch = Stopwatch.StartNew()
        work()
        watch.Stop()
        TestContext.WriteLine("{0}: {1} ms", name, watch.ElapsedMilliseconds)
        Assert.IsTrue(watch.ElapsedMilliseconds < Limit, name & ": " & watch.ElapsedMilliseconds & " ms")
        Return watch.ElapsedMilliseconds
    End Function

    ''' <summary>タグの数え（1 回の走査）: 数・深さ・コメント・閉じタグの扱い。</summary>
    <TestMethod>
    Public Sub CountsRawTags()
        Dim simple As RawHtmlTags.Result = RawHtmlTags.Scan("<div><span>a</span><br><img src=x><p>t</div>")
        Assert.AreEqual(0, simple.Balance)
        Assert.AreEqual(2, simple.MaxDepth)
        Assert.AreEqual(1, RawHtmlTags.Scan("<details><summary>s</summary>").Balance)
        Assert.AreEqual(0, RawHtmlTags.Scan("<!-- <div> --><!--").Balance)
        Assert.AreEqual(0, RawHtmlTags.Scan("<a href=""x"" />").Balance)
        Assert.AreEqual(-1, RawHtmlTags.Scan("</div>").Balance)
        ' 閉じ忘れの span は、段落の終わりで閉じる（深さが積み上がらない）
        Assert.AreEqual(2, RawHtmlTags.Scan(String.Concat(Enumerable.Repeat("<p><span>x</p>", 1000))).MaxDepth)
        ' li が続くと前の li を閉じる
        Assert.AreEqual(2, RawHtmlTags.Scan("<ul><li>a<li>b<li>c</ul>").MaxDepth)
        ' 属性の中の ">" の手前までがタグ（目安）。閉じのない "<" は文字
        Assert.AreEqual(0, RawHtmlTags.Scan("a < b <3 <").Balance)
    End Sub

    ''' <summary>閉じない <c>&lt;a </c> を 1MB 並べても、数えは線形（正規表現では長さの 2 乗だった）。</summary>
    <TestMethod>
    Public Sub RawTagScanIsLinear()
        Dim open As String = "<div " & String.Concat(Enumerable.Repeat("<a ", 350000))
        Measure("タグの数え（閉じない <a >）", Sub() RawHtmlTags.Scan(open))
        Dim comments As String = String.Concat(Enumerable.Repeat("<!--", 250000))
        Measure("タグの数え（閉じないコメント）", Sub() RawHtmlTags.Scan(comments))
        Dim names As String = String.Concat(Enumerable.Repeat("<a", 500000))
        Measure("タグの数え（> のないタグ）", Sub() RawHtmlTags.Scan(names))
    End Sub

    ''' <summary>1 行目が <c>&lt;div </c>、続けて <c>&lt;a </c> を 1MB 並べた文書の変換が、時間内に終わる。</summary>
    <TestMethod>
    Public Sub ConvertsUnclosedTagsInTime()
        Dim source As String = "<div " & vbLf & String.Concat(Enumerable.Repeat("<a ", 350000))
        Measure("変換（閉じない <div ・<a ）", Sub() MarkdownConverter.ToSafeHtml(source, "C:\docs\a.md", False))
    End Sub

    ''' <summary>開いたタグの入れ子が深すぎる文書（10 万段の div）は、DocumentTooComplexException で知らせる。</summary>
    <TestMethod>
    Public Sub RejectsVeryDeepHtml()
        Dim source As String = String.Concat(Enumerable.Repeat("<div>", 100000)) & "x"
        Measure("変換（10 万段の div）", Sub() Assert.ThrowsExactly(Of DocumentTooComplexException)(Function() MarkdownConverter.ToSafeHtml(source, "C:\docs\a.md", False)))
    End Sub

    ''' <summary>大きい表・リスト・強調（1MB 前後）の変換の時間を測る。</summary>
    <TestMethod>
    Public Sub ConvertsLargeBlocksInTime()
        Dim table As New StringBuilder("| a | b | c |" & vbLf & "|---|---|---|" & vbLf)
        For i As Integer = 0 To 29999
            table.Append("| ").Append(i).Append(" | ").Append("セル").Append(i).Append(" | x |").Append(vbLf)
        Next
        Measure("変換（表 3 万行 " & table.Length \ 1024 & " KB）", Sub() MarkdownConverter.ToSafeHtml(table.ToString(), "C:\docs\a.md", False))
        Dim list As New StringBuilder()
        For i As Integer = 0 To 39999
            list.Append("- 項目 ").Append(i).Append(vbLf)
        Next
        Measure("変換（リスト 4 万項目 " & list.Length \ 1024 & " KB）", Sub() MarkdownConverter.ToSafeHtml(list.ToString(), "C:\docs\a.md", False))
        Dim emphasis As String = String.Concat(Enumerable.Repeat("*a* **b** `c` *d* **e**" & vbLf & vbLf, 30000))
        Measure("変換（強調の並び " & emphasis.Length \ 1024 & " KB）", Sub() MarkdownConverter.ToSafeHtml(emphasis, "C:\docs\a.md", False))
    End Sub

    ''' <summary>取り消しの印を通すと、まとまりごとに止まる。</summary>
    <TestMethod>
    Public Sub StopsWhenCancelled()
        Dim source As String = String.Concat(Enumerable.Repeat("段落" & vbLf & vbLf, 3000))
        Using cancellation As New CancellationTokenSource()
            cancellation.Cancel()
            Assert.ThrowsExactly(Of OperationCanceledException)(Function() MarkdownConverter.ToSafeHtml(source, "C:\docs\a.md", False, cancellation:=cancellation.Token))
        End Using
        ' 取り消さなければ変換できる
        Assert.IsTrue(MarkdownConverter.ToSafeHtml(source, "C:\docs\a.md", False, cancellation:=CancellationToken.None).Contains("段落"))
    End Sub

End Class
