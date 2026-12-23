Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>名前の変更で打った名前の整え方と確かめ方、初めに選ぶ範囲（M3-16）。</summary>
<TestClass>
Public Class FileNameRulesTests

    ''' <summary>前後の半角の空白と、末尾のピリオド・空白を除く（標準エクスプローラと同じ。全角の空白は名前の一部として残す）。</summary>
    <TestMethod>
    Public Sub CleansSpacesAndTrailingDots()
        Assert.AreEqual("memo.md", FileNameRules.Clean("  memo.md  "))
        Assert.AreEqual("memo", FileNameRules.Clean("memo. . ."))
        Assert.AreEqual(".gitignore", FileNameRules.Clean(".gitignore"))
        Assert.AreEqual("", FileNameRules.Clean(".."))
        Assert.AreEqual("", FileNameRules.Clean(Nothing))
        Assert.AreEqual(ChrW(&H3000) & "メモ", FileNameRules.Clean(ChrW(&H3000) & "メモ"))
    End Sub

    ''' <summary>空・使えない文字・Windows が使う名前（拡張子付きも）・長すぎる名前は付けない。似ているだけの名前は付けられる。</summary>
    <TestMethod>
    Public Sub ChecksNames()
        Assert.AreEqual(FileNameProblem.None, FileNameRules.Check("議事録 2026-12.md"))
        Assert.AreEqual(FileNameProblem.Empty, FileNameRules.Check(""))
        For Each name As String In {"a/b", "a\b", "a:b", "a*b", "a?b", "a""b", "a<b", "a>b", "a|b", "a" & ChrW(9) & "b"}
            Assert.AreEqual(FileNameProblem.InvalidCharacters, FileNameRules.Check(name), name)
        Next
        For Each name As String In {"CON", "con.txt", "Nul .md", "COM1", "lpt9.log", "AUX"}
            Assert.AreEqual(FileNameProblem.Reserved, FileNameRules.Check(name), name)
        Next
        For Each name As String In {"CONSOLE", "COM10", "LPT", "my.con", "aux-notes.md"}
            Assert.AreEqual(FileNameProblem.None, FileNameRules.Check(name), name)
        Next
        Assert.AreEqual(FileNameProblem.None, FileNameRules.Check(New String("a"c, 255)))
        Assert.AreEqual(FileNameProblem.TooLong, FileNameRules.Check(New String("a"c, 256)))
    End Sub

    ''' <summary>COM0・LPT0・上付き数字の COM・LPT・CONIN$・CONOUT$ も Windows が使う名前（B-ZP-07）。リンクの許可規則と同じ一覧を使う。</summary>
    <TestMethod>
    Public Sub ChecksExtendedReservedNames()
        For Each name As String In {"COM0", "lpt0.txt", "COM" & ChrW(&HB9), "LPT" & ChrW(&HB3) & ".md", "CONIN$", "conout$.log"}
            Assert.AreEqual(FileNameProblem.Reserved, FileNameRules.Check(name), name)
            Assert.IsTrue(FileNameRules.IsReservedName(name), name)
        Next
        Assert.IsFalse(FileNameRules.IsReservedName("COM10"))
        Assert.IsFalse(FileNameRules.IsReservedName(""))
    End Sub

    ''' <summary>初めに選ぶのは、ファイルなら拡張子の前まで。フォルダ・拡張子なし・「.」で始まるだけのものは全体。</summary>
    <TestMethod>
    Public Sub SelectsStem()
        Assert.AreEqual(4, FileNameRules.StemLength("memo.md", isFolder:=False))
        Assert.AreEqual(5, FileNameRules.StemLength("a.tar.gz", isFolder:=False), "最後の拡張子の前まで")
        Assert.AreEqual(7, FileNameRules.StemLength("v1.2.md", isFolder:=True), "フォルダは全体")
        Assert.AreEqual(4, FileNameRules.StemLength("memo", isFolder:=False))
        Assert.AreEqual(10, FileNameRules.StemLength(".gitignore", isFolder:=False))
    End Sub

    ''' <summary>新しいフォルダの名前は、重なれば「 (2)」「 (3)」…を付ける（大文字小文字の違いも重なりとみなすかは exists に任せる）。試しきれなければ Nothing。</summary>
    <TestMethod>
    Public Sub ChoosesUniqueName()
        Dim taken As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"新しいフォルダー", "新しいフォルダー (2)"}
        Assert.AreEqual("新しいフォルダー (3)", FileNameRules.UniqueName("新しいフォルダー", Function(name) taken.Contains(name)))
        Assert.AreEqual("other", FileNameRules.UniqueName("other", Function(name) taken.Contains(name)))
        Assert.IsNull(FileNameRules.UniqueName("x", Function(name) True, maxTries:=5))
    End Sub

    ''' <summary>新しいファイルの名前は、重なれば拡張子の前に「 (2)」…を付ける（拡張子を替えない。M4-71）。拡張子のない名前は末尾に付ける。</summary>
    <TestMethod>
    Public Sub ChoosesUniqueFileNameBeforeExtension()
        Dim taken As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"新しいテキスト ドキュメント.txt", "新しいテキスト ドキュメント (2).TXT"}
        Assert.AreEqual("新しいテキスト ドキュメント (3).txt", FileNameRules.UniqueFileName("新しいテキスト ドキュメント.txt", Function(name) taken.Contains(name)))
        Assert.AreEqual("新しい Markdown ドキュメント.md", FileNameRules.UniqueFileName("新しい Markdown ドキュメント.md", Function(name) taken.Contains(name)))
        Dim plain As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"memo", ".gitignore", "a.b.c"}
        Assert.AreEqual("memo (2)", FileNameRules.UniqueFileName("memo", Function(name) plain.Contains(name)), "拡張子のない名前は末尾")
        Assert.AreEqual(".gitignore (2)", FileNameRules.UniqueFileName(".gitignore", Function(name) plain.Contains(name)), "「.」で始まるだけの名前は拡張子とみなさない")
        Assert.AreEqual("a.b (2).c", FileNameRules.UniqueFileName("a.b.c", Function(name) plain.Contains(name)), "最後の「.」からが拡張子")
        Assert.IsNull(FileNameRules.UniqueFileName("x.txt", Function(name) True, maxTries:=5))
        Assert.ThrowsExactly(Of ArgumentException)(Function() FileNameRules.UniqueFileName("", Function(name) False))
    End Sub

    ''' <summary>拡張子が替わるか（大文字小文字だけなら替わらない。フォルダは見ない）。</summary>
    <TestMethod>
    Public Sub DetectsExtensionChanges()
        Assert.IsFalse(FileNameRules.ExtensionChanges("memo.md", "note.md", isFolder:=False))
        Assert.IsFalse(FileNameRules.ExtensionChanges("memo.md", "memo.MD", isFolder:=False))
        Assert.IsTrue(FileNameRules.ExtensionChanges("memo.md", "memo.txt", isFolder:=False))
        Assert.IsTrue(FileNameRules.ExtensionChanges("memo.md", "memo", isFolder:=False))
        Assert.IsTrue(FileNameRules.ExtensionChanges("memo", "memo.md", isFolder:=False))
        Assert.IsFalse(FileNameRules.ExtensionChanges("v1.0", "v2.0-beta", isFolder:=True))
    End Sub

End Class
