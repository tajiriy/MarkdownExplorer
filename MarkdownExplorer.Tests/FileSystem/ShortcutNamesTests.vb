Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ショートカットを作るときの名前と、ウィザードの引数（02 §5.4。07 §1 の 359・360。M4-113〜M4-115）。</summary>
<TestClass>
Public Class ShortcutNamesTests

    ''' <summary>ファイルは拡張子を残して「 - ショートカット.lnk」を付け、フォルダも同じ（標準エクスプローラの link の動詞で確かめた名前）。</summary>
    <TestMethod>
    Public Sub NamesShortcutsLikeExplorer()
        Assert.AreEqual("a.txt - ショートカット.lnk", ShortcutNames.BaseNameFor("a.txt", isFolder:=False))
        Assert.AreEqual("docs - ショートカット.lnk", ShortcutNames.BaseNameFor("docs", isFolder:=True))
        Assert.AreEqual("README - ショートカット.lnk", ShortcutNames.BaseNameFor("README", isFolder:=False))
        Assert.AreEqual(".gitignore - ショートカット.lnk", ShortcutNames.BaseNameFor(".gitignore", isFolder:=False))
    End Sub

    ''' <summary>
    ''' ショートカットの種類（.lnk・.url・.pif・.appref-ms・.website。大文字小文字によらない）は複製するので、名前はそのまま。名前がその拡張子で終わる
    ''' フォルダ・拡張子だけの名前・ほかの種類（.scf・.library-ms など）は複製しない。
    ''' </summary>
    <TestMethod>
    Public Sub CopiesShortcutFiles()
        For Each name As String In {"s1.lnk", "S1.LNK", "x.url", "y.pif", "app.appref-ms", "site.WEBSITE"}
            Assert.IsTrue(ShortcutNames.IsShortcutFile(name, isFolder:=False), name)
            Assert.AreEqual(name, ShortcutNames.BaseNameFor(name, isFolder:=False), name)
        Next
        Assert.IsFalse(ShortcutNames.IsShortcutFile("x.lnk", isFolder:=True))
        Assert.AreEqual("x.lnk - ショートカット.lnk", ShortcutNames.BaseNameFor("x.lnk", isFolder:=True))
        Assert.IsFalse(ShortcutNames.IsShortcutFile(".lnk", isFolder:=False))
        Assert.IsFalse(ShortcutNames.IsShortcutFile(".url", isFolder:=False))
        Assert.IsFalse(ShortcutNames.IsShortcutFile("a.scf", isFolder:=False))
        Assert.IsFalse(ShortcutNames.IsShortcutFile("a.library-ms", isFolder:=False))
        Assert.IsFalse(ShortcutNames.IsShortcutFile("a.lnk.txt", isFolder:=False))
        Assert.AreEqual("a.scf - ショートカット.lnk", ShortcutNames.BaseNameFor("a.scf", isFolder:=False))
        Assert.IsFalse(ShortcutNames.IsShortcutFile(Nothing, isFolder:=False))
    End Sub

    ''' <summary>空の名前は受けない。</summary>
    <TestMethod>
    Public Sub RejectsEmptyName()
        Assert.ThrowsExactly(Of ArgumentException)(Function() ShortcutNames.BaseNameFor("", isFolder:=False))
        Assert.ThrowsExactly(Of ArgumentException)(Function() ShortcutNames.BaseNameFor(Nothing, isFolder:=True))
    End Sub

    ''' <summary>重なったときは .lnk の前に番号を付ける（a.txt - ショートカット (2).lnk。複製は s1 (2).lnk・x (2).url。標準エクスプローラと同じ）。</summary>
    <TestMethod>
    Public Sub NumbersBeforeExtension()
        Dim existing As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"a.txt - ショートカット.lnk", "s1.lnk", "x.url"}
        Assert.AreEqual("a.txt - ショートカット (2).lnk", FileNameRules.UniqueFileName(ShortcutNames.BaseNameFor("a.txt", False), AddressOf existing.Contains))
        Assert.AreEqual("s1 (2).lnk", FileNameRules.UniqueFileName(ShortcutNames.BaseNameFor("s1.lnk", False), AddressOf existing.Contains))
        Assert.AreEqual("x (2).url", FileNameRules.UniqueFileName(ShortcutNames.BaseNameFor("x.url", False), AddressOf existing.Contains))
        Assert.AreEqual("docs - ショートカット.lnk", FileNameRules.UniqueFileName(ShortcutNames.BaseNameFor("docs", True), AddressOf existing.Contains))
    End Sub

    ''' <summary>
    ''' 名前が 255 文字を超えるショートカットは、作る前に「名前が長すぎます」と分かる（付け足す「 - ショートカット.lnk」を含めて数える。02 §5.4）。
    ''' </summary>
    <TestMethod>
    Public Sub DetectsTooLongNames()
        Dim added As Integer = (ShortcutNames.Suffix & ShortcutNames.Extension).Length
        Dim fits As String = New String("a"c, FileNameRules.MaxLength - added - 4) & ".txt"
        Assert.AreEqual(FileNameRules.MaxLength, ShortcutNames.BaseNameFor(fits, isFolder:=False).Length)
        Assert.AreNotEqual(FileNameProblem.TooLong, FileNameRules.Check(ShortcutNames.BaseNameFor(fits, isFolder:=False)))
        Assert.AreEqual(FileNameProblem.TooLong, FileNameRules.Check(ShortcutNames.BaseNameFor("a" & fits, isFolder:=False)))
    End Sub

    ''' <summary>使えない文字と制御文字を除き、前後の空白・末尾のピリオドを整える。</summary>
    <TestMethod>
    Public Sub RemovesInvalidCharacters()
        Assert.AreEqual("ローカル ディスク (C)", ShortcutNames.RemoveInvalidCharacters("ローカル ディスク (C:)"))
        Assert.AreEqual("abc", ShortcutNames.RemoveInvalidCharacters("a/b<c>|*?"""))
        Assert.AreEqual("ab", ShortcutNames.RemoveInvalidCharacters(" a" & vbTab & "b. "))
        Assert.AreEqual("", ShortcutNames.RemoveInvalidCharacters(":\"))
        Assert.AreEqual("", ShortcutNames.RemoveInvalidCharacters(Nothing))
    End Sub

    ''' <summary>根元の名前は、OS の表示名から使えない文字を除いたもの。表示名がなければ、ドライブは文字、共有は「share (server)」。</summary>
    <TestMethod>
    Public Sub NamesRoots()
        Assert.AreEqual("ローカル ディスク (C)", ShortcutNames.RootItemName("C:\", "ローカル ディスク (C:)"))
        Assert.AreEqual("C", ShortcutNames.RootItemName("c:\", Nothing))
        Assert.AreEqual("D", ShortcutNames.RootItemName("\\?\D:\", ":"))
        Assert.AreEqual("share (server)", ShortcutNames.RootItemName("\\server\share", ""))
        Assert.AreEqual("share (server)", ShortcutNames.RootItemName("\\?\UNC\server\share\", Nothing))
        Assert.AreEqual("docs (server)", ShortcutNames.RootItemName("\\server\docs", "docs (\\server)"))
        Assert.AreEqual("ショートカット", ShortcutNames.RootItemName("", Nothing))
    End Sub

    ''' <summary>ウィザードの引数は、置いたファイルのパスを引用符で囲まずに末尾に付ける（空白を含んでも。\\?\ は外す）。</summary>
    <TestMethod>
    Public Sub BuildsWizardArguments()
        Assert.AreEqual("C:\Windows\System32\appwiz.cpl,NewLinkHere C:\work\a b\新しいショートカット.lnk",
                        ShortcutNames.WizardArguments("C:\Windows\System32\appwiz.cpl", "C:\work\a b\新しいショートカット.lnk"))
        Assert.AreEqual("C:\Windows\System32\appwiz.cpl,NewLinkHere \\server\share\新しいショートカット.lnk",
                        ShortcutNames.WizardArguments("C:\Windows\System32\appwiz.cpl", "\\?\UNC\server\share\新しいショートカット.lnk"))
        Assert.ThrowsExactly(Of ArgumentException)(Function() ShortcutNames.WizardArguments("C:\Windows\System32\appwiz.cpl", ""))
    End Sub

    ''' <summary>ウィザードに渡せるのは、260 文字未満で、制御文字・引用符を含まないパス。</summary>
    <TestMethod>
    Public Sub LimitsWizardPaths()
        Dim prefix As String = "C:\"
        Dim name As String = ShortcutNames.NewShortcutName
        Dim fill As New String("a"c, ShellPathLimit.MaxPath - 1 - prefix.Length - 1 - name.Length)
        Dim justFits As String = prefix & fill & "\" & name
        Assert.AreEqual(ShellPathLimit.MaxPath - 1, justFits.Length)
        Assert.IsTrue(ShortcutNames.CanUseWizard(justFits))
        Assert.IsFalse(ShortcutNames.CanUseWizard(prefix & fill & "a\" & name))
        Assert.IsTrue(ShortcutNames.CanUseWizard("\\?\C:\work\" & name))
        Assert.IsFalse(ShortcutNames.CanUseWizard("C:\work" & vbLf & "\" & name))
        Assert.IsFalse(ShortcutNames.CanUseWizard("C:\wo""rk\" & name))
        Assert.IsFalse(ShortcutNames.CanUseWizard(""))
    End Sub

End Class
