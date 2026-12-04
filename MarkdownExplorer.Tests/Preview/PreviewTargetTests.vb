Imports MarkdownExplorer.Core.Preview
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>プレビューに出すものの種類（02 §6、M2-29）。</summary>
<TestClass>
Public Class PreviewTargetTests

    Private Shared ReadOnly Extensions As String() = {".md", ".markdown"}
    Private Shared ReadOnly Modified As New DateTime(2026, 12, 1, 1, 2, 0, DateTimeKind.Utc)

    ''' <summary>一覧の項目から種類を決める（フォルダ・Markdown〔拡張子は設定。大文字小文字は区別しない〕・そのほか）。</summary>
    <TestMethod>
    Public Sub ClassifiesItems()
        Assert.AreEqual(PreviewKind.Markdown, PreviewTarget.ForItem("C:\docs\a.md", False, 10, Modified, Extensions).Kind)
        Assert.AreEqual(PreviewKind.Markdown, PreviewTarget.ForItem("C:\docs\A.MARKDOWN", False, 10, Modified, Extensions).Kind)
        Assert.AreEqual(PreviewKind.Other, PreviewTarget.ForItem("C:\docs\a.txt", False, 10, Modified, Extensions).Kind)
        Assert.AreEqual(PreviewKind.Other, PreviewTarget.ForItem("C:\docs.md\readme", False, 10, Modified, Extensions).Kind, "フォルダの名前の拡張子は見ない")
        Assert.AreEqual(PreviewKind.Other, PreviewTarget.ForItem("C:\docs\a.md", False, 10, Modified, Nothing).Kind)
        Dim folder As PreviewTarget = PreviewTarget.ForItem("C:\docs\notes.md", True, 99, Modified, Extensions)
        Assert.AreEqual(PreviewKind.Folder, folder.Kind, "フォルダは名前が .md でもフォルダ")
        Assert.AreEqual(0L, folder.Size)
        Assert.AreEqual(PreviewKind.None, PreviewTarget.None.Kind)
        Assert.ThrowsExactly(Of ArgumentException)(Function() PreviewTarget.ForItem("", False, 0, Modified, Extensions))
    End Sub

    ''' <summary>テキスト・コードの拡張子（設定）はテキスト。Markdown の拡張子が先。フォルダはフォルダ（M2-32）。</summary>
    <TestMethod>
    Public Sub ClassifiesTextItems()
        Dim texts As String() = {".txt", ".LOG", ".md"}
        Assert.AreEqual(PreviewKind.Text, PreviewTarget.ForItem("C:\logs\a.log", False, 10, Modified, Extensions, textExtensions:=texts).Kind)
        Assert.AreEqual(PreviewKind.Text, PreviewTarget.ForItem("C:\logs\A.TXT", False, 10, Modified, Extensions, textExtensions:=texts).Kind)
        Assert.AreEqual(PreviewKind.Markdown, PreviewTarget.ForItem("C:\docs\a.md", False, 10, Modified, Extensions, textExtensions:=texts).Kind)
        Assert.AreEqual(PreviewKind.Other, PreviewTarget.ForItem("C:\docs\a.csv", False, 10, Modified, Extensions, textExtensions:=texts).Kind)
        Assert.AreEqual(PreviewKind.Other, PreviewTarget.ForItem("C:\docs\a.log", False, 10, Modified, Extensions).Kind, "設定がなければテキストにしない")
        Assert.AreEqual(PreviewKind.Folder, PreviewTarget.ForItem("C:\logs\old.log", True, 0, Modified, Extensions, textExtensions:=texts).Kind)
        Assert.IsTrue(PreviewTarget.ForItem("C:\logs\a.log", False, 10, Modified, Extensions, isCloudOnly:=True, textExtensions:=texts).IsCloudOnly)
    End Sub

    ''' <summary>画像の拡張子は画像（大文字小文字は区別しない）。Markdown・テキストの拡張子が先。フォルダ・フォルダの名前の拡張子は画像にしない（M2-33）。</summary>
    <TestMethod>
    Public Sub ClassifiesImageItems()
        For Each name As String In {"C:\img\a.png", "C:\img\B.JPG", "C:\img\c.jpeg", "C:\img\d.gif", "C:\img\e.bmp", "C:\img\f.webp", "C:\img\g.svg", "C:\img\h.ico"}
            Assert.AreEqual(PreviewKind.Image, PreviewTarget.ForItem(name, False, 10, Modified, Extensions).Kind, name)
        Next
        Assert.AreEqual(PreviewKind.Text, PreviewTarget.ForItem("C:\img\a.svg", False, 10, Modified, Extensions, textExtensions:={".svg"}).Kind, "テキストの拡張子が先")
        Assert.AreEqual(PreviewKind.Folder, PreviewTarget.ForItem("C:\img\photos.png", True, 0, Modified, Extensions).Kind)
        Assert.AreEqual(PreviewKind.Other, PreviewTarget.ForItem("C:\img.png\readme", False, 10, Modified, Extensions).Kind)
        Assert.AreEqual(PreviewKind.Other, PreviewTarget.ForItem("C:\img\a.tiff", False, 10, Modified, Extensions).Kind)
    End Sub

    ''' <summary>.pdf は PDF（大文字小文字は区別しない）。テキストの拡張子が先。フォルダ・ショートカットは PDF にしない（M2-34）。</summary>
    <TestMethod>
    Public Sub ClassifiesPdfItems()
        Assert.AreEqual(PreviewKind.Pdf, PreviewTarget.ForItem("C:\docs\a.pdf", False, 10, Modified, Extensions).Kind)
        Assert.AreEqual(PreviewKind.Pdf, PreviewTarget.ForItem("\\nas\share\B.PDF", False, 10, Modified, Extensions).Kind)
        Assert.AreEqual(PreviewKind.Text, PreviewTarget.ForItem("C:\docs\a.pdf", False, 10, Modified, Extensions, textExtensions:={".pdf"}).Kind)
        Assert.AreEqual(PreviewKind.Folder, PreviewTarget.ForItem("C:\docs\old.pdf", True, 0, Modified, Extensions).Kind)
        Assert.AreEqual(PreviewKind.Other, PreviewTarget.ForItem("C:\docs\a.pdf.lnk", False, 10, Modified, Extensions).Kind)
    End Sub

    ''' <summary>ショートカット（.lnk。大文字小文字は区別しない。フォルダは違う）とクラウドのみの印（M2-30a）。</summary>
    <TestMethod>
    Public Sub MarksShortcutsAndCloudOnlyItems()
        Assert.IsTrue(PreviewTarget.ForItem("C:\docs\a.LNK", False, 1, Modified, Extensions).IsShortcut)
        Assert.IsFalse(PreviewTarget.ForItem("C:\docs\a.lnk", True, 1, Modified, Extensions).IsShortcut)
        Assert.IsFalse(PreviewTarget.ForItem("C:\docs\a.txt", False, 1, Modified, Extensions).IsShortcut)
        Assert.IsFalse(PreviewTarget.None.IsShortcut)
        Assert.IsTrue(PreviewTarget.ForItem("C:\docs\a.lnk", False, 1, Modified, Extensions, isCloudOnly:=True).IsCloudOnly)
        Assert.IsFalse(PreviewTarget.ForItem("C:\docs\a.lnk", False, 1, Modified, Extensions).IsCloudOnly)
        Assert.IsFalse(PreviewTarget.ForItem("C:\docs\sub", True, 0, Modified, Extensions, isCloudOnly:=True).IsCloudOnly, "フォルダはクラウドのみにしない")
    End Sub

    ''' <summary>同じものか（種類とパス。パスの大文字小文字は区別しない。複数は数と合計）。</summary>
    <TestMethod>
    Public Sub ComparesTargets()
        Dim a As PreviewTarget = PreviewTarget.ForItem("C:\docs\a.md", False, 10, Modified, Extensions)
        Assert.IsTrue(a.SameAs(PreviewTarget.ForItem("c:\DOCS\A.md", False, 20, DateTime.MinValue, Extensions)))
        Assert.IsFalse(a.SameAs(PreviewTarget.ForItem("C:\docs\b.md", False, 10, Modified, Extensions)))
        Assert.IsFalse(a.SameAs(PreviewTarget.ForUnreachable("C:\docs\a.md", 10, Modified, "つながらない")), "種類が違えば違う")
        Assert.IsFalse(a.SameAs(Nothing))
        Assert.IsTrue(PreviewTarget.None.SameAs(PreviewTarget.None))
        Assert.IsTrue(PreviewTarget.ForMultiple(2, 30).SameAs(PreviewTarget.ForMultiple(2, 30)))
        Assert.IsFalse(PreviewTarget.ForMultiple(2, 30).SameAs(PreviewTarget.ForMultiple(3, 30)))
        Assert.IsFalse(PreviewTarget.ForMultiple(2, 0, hasFiles:=True).SameAs(PreviewTarget.ForMultiple(2, 0, hasFiles:=False)), "0 バイトのファイルの有無で違う")
    End Sub

    ''' <summary>読まない項目の知らせ: 理由と索引の情報（名前・場所・大きさ・更新日時。日時は地方時）。わからない値は出さない。</summary>
    <TestMethod>
    Public Sub DescribesUnreachableItems()
        Dim target As PreviewTarget = PreviewTarget.ForUnreachable("\\nas\share\docs\a.md", 2048, Modified, "ルートが未接続なので読み込みません。")
        Dim lines As String() = target.DescribeUnreachable().Split(ChrW(10))
        Assert.AreEqual("ルートが未接続なので読み込みません。", lines(0))
        CollectionAssert.Contains(lines, "名前: a.md")
        CollectionAssert.Contains(lines, "場所: \\nas\share\docs")
        Assert.IsTrue(lines.Any(Function(line) line.StartsWith("大きさ: ", StringComparison.Ordinal)))
        CollectionAssert.Contains(lines, "更新日時: " & Modified.ToLocalTime().ToString("yyyy/MM/dd HH:mm", Globalization.CultureInfo.InvariantCulture))
        Dim bare As String() = PreviewTarget.ForUnreachable("\\nas\share\a.md", 0, DateTime.MinValue, Nothing).DescribeUnreachable().Split(ChrW(10))
        Assert.IsFalse(bare.Any(Function(line) line.StartsWith("大きさ", StringComparison.Ordinal) OrElse line.StartsWith("更新日時", StringComparison.Ordinal)))
    End Sub

End Class
