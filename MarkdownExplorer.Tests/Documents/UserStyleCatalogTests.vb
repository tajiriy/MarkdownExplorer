Imports System.IO
Imports System.Text.RegularExpressions
Imports System.Threading
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>独自スタイルの一覧と名前の決まり（02 §7.8。M4-73）。ファイルシステムには触れない（偽の列挙を使う）。</summary>
<TestClass>
Public Class UserStyleCatalogTests

    Private Const Folder As String = "C:\styles"

    ''' <summary>直下の .css だけを、名前の順に出す（拡張子の大文字小文字は区別しない）。フォルダ・隠し・システム・.css だけの名前・使えない名前は除く。</summary>
    <TestMethod>
    Public Sub SelectsStyleSheets()
        Dim files As New FakeDirectoryEnumerator()
        files.AddFile(Folder & "\company.css", 10)
        files.AddFile(Folder & "\Bold.CSS", 10)
        files.AddFile(Folder & "\a.b.css", 10)
        files.AddFile(Folder & "\readme.md", 10)
        files.AddFile(Folder & "\style.less", 10)
        files.AddFile(Folder & "\old.css.bak", 10)
        files.AddFile(Folder & "\.css", 10)
        files.AddFile(Folder & "\hidden.css", 10, FileAttributes.Hidden)
        files.AddFile(Folder & "\system.css", 10, FileAttributes.System)
        files.AddFile(Folder & "\dot..css", 10)
        files.AddFile(Folder & "\con.css", 10)
        files.AddFile(Folder & "\" & New String("x"c, 65) & ".css", 10)
        files.AddFolder(Folder & "\folder.css")
        files.AddFile(Folder & "\sub\nested.css", 10)
        Dim list As UserStyleList = UserStyleCatalog.List(Folder, files, CancellationToken.None)
        CollectionAssert.AreEqual({"a.b", "Bold", "company"}, list.Names.ToArray())
        Assert.AreEqual(0, list.Omitted)
        Assert.IsTrue(list.Contains("COMPANY"))
        Assert.IsFalse(list.Contains("readme"))
        Assert.IsFalse(list.Contains(Nothing))
    End Sub

    ''' <summary>大文字小文字だけが違う名前（大文字小文字を区別するフォルダ）は、最初のものだけを残す。</summary>
    <TestMethod>
    Public Sub KeepsFirstOfCaseVariants()
        Dim entries As FileEntry() = {
            New FileEntry("Dark.css", FileAttributes.Archive, 1, DateTime.MinValue),
            New FileEntry("dark.css", FileAttributes.Archive, 1, DateTime.MinValue)}
        CollectionAssert.AreEqual({"Dark"}, UserStyleCatalog.SelectStyles(entries).Names.ToArray())
    End Sub

    ''' <summary>上限を超えた分は出さず、数を返す。</summary>
    <TestMethod>
    Public Sub LimitsCount()
        Dim entries As New List(Of FileEntry)()
        For index As Integer = UserStyleCatalog.MaxStyles + 4 To 0 Step -1
            entries.Add(New FileEntry("s" & index.ToString("000") & ".css", FileAttributes.Archive, 1, DateTime.MinValue))
        Next
        Dim list As UserStyleList = UserStyleCatalog.SelectStyles(entries)
        Assert.AreEqual(UserStyleCatalog.MaxStyles, list.Names.Count)
        Assert.AreEqual(5, list.Omitted)
        Assert.AreEqual("s000", list.Names(0))
        Assert.AreEqual("s199", list.Names(UserStyleCatalog.MaxStyles - 1))
    End Sub

    ''' <summary>フォルダがなければ空の一覧。アクセス拒否などは例外のまま返す。</summary>
    <TestMethod>
    Public Sub ListsMissingFolderAsEmpty()
        Dim files As New FakeDirectoryEnumerator()
        Dim list As UserStyleList = UserStyleCatalog.List("C:\none", files, CancellationToken.None)
        Assert.AreEqual(0, list.Names.Count)
        files.AddFolder("C:\denied")
        files.FailAt("C:\denied", 0, New UnauthorizedAccessException("拒否"))
        Assert.ThrowsExactly(Of UnauthorizedAccessException)(Sub() UserStyleCatalog.List("C:\denied", files, CancellationToken.None))
    End Sub

    ''' <summary>一覧が同じか（名前・順・大文字小文字・出さなかった数）。</summary>
    <TestMethod>
    Public Sub ComparesLists()
        Dim a As New UserStyleList({"a", "b"}, 0)
        Assert.IsTrue(a.SameAs(New UserStyleList({"a", "b"}, 0)))
        Assert.IsFalse(a.SameAs(New UserStyleList({"a", "B"}, 0)))
        Assert.IsFalse(a.SameAs(New UserStyleList({"b", "a"}, 0)))
        Assert.IsFalse(a.SameAs(New UserStyleList({"a", "b"}, 1)))
        Assert.IsFalse(a.SameAs(New UserStyleList({"a"}, 0)))
        Assert.IsFalse(a.SameAs(Nothing))
    End Sub

    ''' <summary>ファイルの名前から独自スタイルの名前。</summary>
    <TestMethod>
    Public Sub NamesFromFiles()
        Assert.AreEqual("company", UserStyleCatalog.StyleNameFromFile("company.css"))
        Assert.AreEqual("Company", UserStyleCatalog.StyleNameFromFile("Company.CSS"))
        Assert.AreEqual("my style.v2", UserStyleCatalog.StyleNameFromFile("my style.v2.css"))
        Assert.IsNull(UserStyleCatalog.StyleNameFromFile("company.less"))
        Assert.IsNull(UserStyleCatalog.StyleNameFromFile(".css"))
        Assert.IsNull(UserStyleCatalog.StyleNameFromFile(" a.css"))
        Assert.IsNull(UserStyleCatalog.StyleNameFromFile("a .css"))
        Assert.IsNull(UserStyleCatalog.StyleNameFromFile("nul.css"))
        Assert.IsNull(UserStyleCatalog.StyleNameFromFile(Nothing))
    End Sub

    ''' <summary>新しい名前の確かめ（前後の空白は除いて見る）。</summary>
    <TestMethod>
    Public Sub ChecksNewNames()
        Dim existing As String() = {"company", "dark"}
        Assert.AreEqual(UserStyleNameProblem.None, UserStyleCatalog.CheckNewName("  会社用 ", existing))
        Assert.AreEqual(UserStyleNameProblem.None, UserStyleCatalog.CheckNewName("a.b", existing))
        Assert.AreEqual(UserStyleNameProblem.None, UserStyleCatalog.CheckNewName(New String("x"c, UserStyleCatalog.MaxNameLength), existing))
        Assert.AreEqual(UserStyleNameProblem.Empty, UserStyleCatalog.CheckNewName("   ", existing))
        Assert.AreEqual(UserStyleNameProblem.Empty, UserStyleCatalog.CheckNewName(Nothing, existing))
        Assert.AreEqual(UserStyleNameProblem.TooLong, UserStyleCatalog.CheckNewName(New String("x"c, UserStyleCatalog.MaxNameLength + 1), existing))
        For Each name As String In {"a/b", "a\b", "a:b", "a*b", "a?b", "a""b", "a<b", "a>b", "a|b", "a" & ChrW(1) & "b", "a" & vbTab & "b"}
            Assert.AreEqual(UserStyleNameProblem.InvalidCharacters, UserStyleCatalog.CheckNewName(name, existing), name)
        Next
        Assert.AreEqual(UserStyleNameProblem.BadEnd, UserStyleCatalog.CheckNewName("style.", existing))
        For Each name As String In {"con", "NUL", "com1", "lpt9", "aux.x"}
            Assert.AreEqual(UserStyleNameProblem.Reserved, UserStyleCatalog.CheckNewName(name, existing), name)
        Next
        Assert.AreEqual(UserStyleNameProblem.Exists, UserStyleCatalog.CheckNewName("Company", existing))
        Assert.AreEqual(UserStyleNameProblem.None, UserStyleCatalog.CheckNewName("company", Nothing))
        For Each problem As UserStyleNameProblem In [Enum].GetValues(GetType(UserStyleNameProblem))
            Assert.AreEqual(problem = UserStyleNameProblem.None, UserStyleCatalog.ProblemText(problem).Length = 0, problem.ToString())
        Next
    End Sub

    ''' <summary>使うフォルダ（空・使えない形なら既定）と、入力したフォルダのそろえ方。</summary>
    <TestMethod>
    Public Sub ResolvesFolder()
        Assert.AreEqual("D:\data\styles", UserStyleCatalog.ResolveFolder(Nothing, "D:\data\styles"))
        Assert.AreEqual("D:\data\styles", UserStyleCatalog.ResolveFolder("  ", "D:\data\styles"))
        Assert.AreEqual("D:\data\styles", UserStyleCatalog.ResolveFolder("relative", "D:\data\styles"))
        Assert.AreEqual("C:\Users\me\styles", UserStyleCatalog.ResolveFolder(" ""C:/Users/me/styles\"" ", "D:\data\styles"))
        Assert.AreEqual("", UserStyleCatalog.NormalizeFolderSetting(" "))
        Assert.AreEqual("\\server\share\styles", UserStyleCatalog.NormalizeFolderSetting("\\server\share\styles\"))
        Assert.AreEqual("C:\", UserStyleCatalog.NormalizeFolderSetting("C:\"))
        For Each text As String In {"styles", "\styles", "C:styles", "\\?\C:\styles", "\\.\C:\styles", "C:\a<b", "C:\a|b", "C:\a*", "C:\a?", "C:\a""b", "C:\a:b", "C:\a" & vbTab & "b", "%USERPROFILE%\styles"}
            Assert.IsNull(UserStyleCatalog.NormalizeFolderSetting(text), text)
        Next
    End Sub

    ''' <summary>名前からパス（ドライブの直下・共有の直下でも区切りは 1 つ）。</summary>
    <TestMethod>
    Public Sub BuildsPaths()
        Assert.AreEqual("C:\styles\company.css", UserStyleCatalog.PathFor("C:\styles", "company"))
        Assert.AreEqual("C:\styles\company.css", UserStyleCatalog.PathFor("C:\styles\", "company"))
        Assert.AreEqual("C:\a.b.css", UserStyleCatalog.PathFor("C:\", "a.b"))
        Assert.AreEqual("\\server\share\x.css", UserStyleCatalog.PathFor("\\server\share", "x"))
    End Sub

    ''' <summary>M4 までの独自 CSS のパスを、フォルダと名前に分ける。</summary>
    <TestMethod>
    Public Sub SplitsLegacyPaths()
        Dim location As UserStyleLocation = UserStyleCatalog.SplitLegacyPath("C:\Users\me\.crossnote\markdown-custom.css")
        Assert.AreEqual("C:\Users\me\.crossnote", location.Folder)
        Assert.AreEqual("markdown-custom", location.Name)
        location = UserStyleCatalog.SplitLegacyPath(" ""C:/styles/Company.CSS"" ")
        Assert.AreEqual("C:\styles", location.Folder)
        Assert.AreEqual("Company", location.Name)
        location = UserStyleCatalog.SplitLegacyPath("C:\top.css")
        Assert.AreEqual("C:\", location.Folder)
        Assert.AreEqual("top", location.Name)
        location = UserStyleCatalog.SplitLegacyPath("\\server\share\styles\a.css")
        Assert.AreEqual("\\server\share\styles", location.Folder)
        For Each path As String In {Nothing, "", "  ", "C:\styles\a.txt", "C:\styles\.css", "C:\styles\con.css", "a.css", "\\?\C:\styles\a.css", "C:\", "\\server\share",
                                    "C:\a<b\c.css", "C:\a\b|.css", "C:\a:b\c.css", "C:\a" & ChrW(0) & "\c.css", "C:\styles\a .css"}
            Assert.IsNull(UserStyleCatalog.SplitLegacyPath(path), If(path, "(Nothing)"))
        Next
    End Sub

    ''' <summary>ひな形は、名前を書き、規則をすべてコメントの中に置く（作っただけでは見た目を変えない）。</summary>
    <TestMethod>
    Public Sub TemplateKeepsRulesInComments()
        Dim text As String = UserStyleCatalog.Template("会社用")
        StringAssert.Contains(text, "独自スタイル「会社用」")
        StringAssert.Contains(text, ".markdown-body h1")
        StringAssert.Contains(text, "prefers-color-scheme: dark")
        Dim outside As String = Regex.Replace(text, "/\*.*?\*/", "", RegexOptions.Singleline)
        Assert.AreEqual("", outside.Trim(), "コメントの外に何かある")
        Assert.IsFalse(text.Contains(vbLf) AndAlso text.Replace(vbCrLf, "").Contains(vbLf), "改行が CRLF でない")
        Assert.ThrowsExactly(Of ArgumentException)(Function() UserStyleCatalog.Template("a*/b"))
    End Sub

End Class
