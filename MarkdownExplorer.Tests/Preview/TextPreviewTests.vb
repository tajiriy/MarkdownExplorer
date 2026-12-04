Imports MarkdownExplorer.Core.Preview
Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>テキスト・コードのプレビュー（02 §6.1・§6.2。M2-32）。</summary>
<TestClass>
Public Class TextPreviewTests

    ''' <summary>強調表示の言語は拡張子で決める（大文字小文字は区別しない。色を付けない種類・わからない拡張子・フォルダの名前の拡張子は Nothing）。</summary>
    <TestMethod>
    Public Sub DecidesLanguageByExtension()
        Assert.AreEqual("vbnet", TextPreview.LanguageFor("C:\src\Form1.vb"))
        Assert.AreEqual("powershell", TextPreview.LanguageFor("C:\src\build.PS1"))
        Assert.AreEqual("javascript", TextPreview.LanguageFor("C:\src\app.mjs"))
        Assert.AreEqual("xml", TextPreview.LanguageFor("C:\src\App.config"))
        Assert.AreEqual("dos", TextPreview.LanguageFor("\\server\share\run.cmd"))
        Assert.AreEqual("json", TextPreview.LanguageFor("C:\src\.json"))
        Assert.IsNull(TextPreview.LanguageFor("C:\logs\app.log"))
        Assert.IsNull(TextPreview.LanguageFor("C:\data\table.csv"))
        Assert.IsNull(TextPreview.LanguageFor("C:\notes\readme.txt"))
        Assert.IsNull(TextPreview.LanguageFor("C:\src.cs\Makefile"), "フォルダの名前の拡張子は見ない")
        Assert.IsNull(TextPreview.LanguageFor("C:\src\a.unknown"))
        Assert.IsNull(TextPreview.LanguageFor(""))
        Assert.IsNull(TextPreview.LanguageFor(Nothing))
    End Sub

    ''' <summary>HTML ファイルは、既定の設定でテキスト・コードとしてソースを出し、XML として色を付ける（描画しない。M2-35）。</summary>
    <TestMethod>
    Public Sub ShowsHtmlAsSource()
        Dim settings As New PreviewSettings()
        CollectionAssert.Contains(settings.TextExtensions, ".html")
        CollectionAssert.Contains(settings.TextExtensions, ".htm")
        For Each name As String In {"C:\site\index.html", "C:\site\OLD.HTM"}
            Assert.AreEqual(PreviewKind.Text, PreviewTarget.ForItem(name, False, 10, DateTime.MinValue, {".md"}, textExtensions:=settings.TextExtensions).Kind, name)
            Assert.AreEqual("xml", TextPreview.LanguageFor(name), name)
        Next
    End Sub

    ''' <summary>256KB（文字数）を超えたら色を付けない。</summary>
    <TestMethod>
    Public Sub SkipsHighlightingForLargeText()
        Assert.AreEqual("csharp", TextPreview.HighlightLanguage("C:\src\a.cs", TextPreview.MaxHighlightLength))
        Assert.IsNull(TextPreview.HighlightLanguage("C:\src\a.cs", TextPreview.MaxHighlightLength + 1))
        Assert.IsNull(TextPreview.HighlightLanguage("C:\src\a.txt", 10))
    End Sub

    ''' <summary>改行を LF にそろえる（CRLF・CR。CR がなければ、そのまま返す）。</summary>
    <TestMethod>
    Public Sub NormalizesNewlines()
        Assert.AreEqual("a" & vbLf & "b" & vbLf & "c" & vbLf & vbLf, TextPreview.NormalizeNewlines("a" & vbCrLf & "b" & vbCr & "c" & vbLf & vbCr))
        Dim plain As String = "a" & vbLf & "b"
        Assert.AreSame(plain, TextPreview.NormalizeNewlines(plain))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() TextPreview.NormalizeNewlines(Nothing))
    End Sub

    ''' <summary>行の数（最後の改行の後は数えない。空なら 0）。</summary>
    <TestMethod>
    Public Sub CountsLines()
        Assert.AreEqual(0, TextPreview.CountLines(""))
        Assert.AreEqual(1, TextPreview.CountLines("a"))
        Assert.AreEqual(1, TextPreview.CountLines("a" & vbLf))
        Assert.AreEqual(2, TextPreview.CountLines("a" & vbLf & "b"))
        Assert.AreEqual(2, TextPreview.CountLines("a" & vbLf & vbLf))
        Assert.AreEqual(1, TextPreview.CountLines(vbLf))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() TextPreview.CountLines(Nothing))
    End Sub

    ''' <summary>見出しの文（文字コードと行の数。空のファイルはその旨）と、添える文（先頭だけ・色を付けない）。</summary>
    <TestMethod>
    Public Sub DescribesText()
        Assert.AreEqual("UTF-8・1,234 行", TextPreview.Describe("UTF-8", 1234))
        Assert.AreEqual("1 行", TextPreview.Describe(Nothing, 1))
        Assert.AreEqual("空のファイルです。", TextPreview.Describe("UTF-8", 0))
        Assert.IsNull(TextPreview.NoteFor(False, 100, False))
        Assert.AreEqual("先頭 1 MB だけを表示しています（全体は 5.00 MB）。続きは開いて確認してください。", TextPreview.NoteFor(True, 5L * 1024 * 1024, False))
        Assert.AreEqual("先頭 256 KB だけを表示しています（全体は 5.00 MB）。続きは開いて確認してください。", TextPreview.NoteFor(True, 5L * 1024 * 1024, False, 256L * 1024), "表示の上限は設定の値")
        Assert.AreEqual("大きいので、色を付けていません（色を付けるのは 256 KB まで）。", TextPreview.NoteFor(False, 300000, True))
        Assert.AreEqual(2, TextPreview.NoteFor(True, 5L * 1024 * 1024, True).Split(ChrW(10)).Length)
    End Sub

    ''' <summary>表示の上限の文（02 §6.1・§10。M3-38）: KB で割り切れて 1 MB 未満は KB、MB で割り切れれば MB、それ以外は MB で小数 2 桁まで。</summary>
    <TestMethod>
    Public Sub DescribesDisplayLimit()
        Assert.AreEqual("256 KB", TextPreview.LimitText(256L * 1024))
        Assert.AreEqual("768 KB", TextPreview.LimitText(768L * 1024))
        Assert.AreEqual("1 MB", TextPreview.LimitText(1024L * 1024))
        Assert.AreEqual("1.25 MB", TextPreview.LimitText(1280L * 1024))
        Assert.AreEqual("1.5 MB", TextPreview.LimitText(1536L * 1024))
        Assert.AreEqual("10 MB", TextPreview.LimitText(10L * 1024 * 1024))
        Assert.AreEqual("0 KB", TextPreview.LimitText(0))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() TextPreview.LimitText(-1))
    End Sub

End Class
