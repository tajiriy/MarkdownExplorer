Imports System.IO
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class IconKeyTests

    Private Shared Function Entry(name As String, Optional attributes As FileAttributes = FileAttributes.Archive) As FileEntry
        Return New FileEntry(name, attributes, 1, DateTime.UtcNow)
    End Function

    <TestMethod>
    Public Sub ExtensionKeyForOrdinaryFiles()
        Assert.AreEqual(".md", IconKey.ForEntry(Entry("README.MD")))
        Assert.AreEqual("", IconKey.ForEntry(Entry("Makefile")))
        Assert.AreEqual(IconKey.Folder, IconKey.ForEntry(Entry("docs", FileAttributes.Directory)))
    End Sub

    ''' <summary>実行ファイル・ショートカットなどは、ファイルから個別に取る。</summary>
    <TestMethod>
    Public Sub PerFileForExecutablesAndShortcuts()
        For Each name As String In {"setup.exe", "Tool.LNK", "app.ico"}
            Assert.IsNull(IconKey.ForEntry(Entry(name)), name)
        Next
    End Sub

    ''' <summary>.url は、いつも拡張子のアイコン（IconFile= が UNC でも、アイコンを取るために共有へつながらない。S-10）。</summary>
    <TestMethod>
    Public Sub InternetShortcutsAlwaysUseExtensionIcon()
        Assert.AreEqual(".url", IconKey.ForEntry(Entry("site.URL")))
        Assert.AreEqual(".url", IconKey.ForName("site.url", False, False))
    End Sub

    ''' <summary>.lnk のアイコンは、印がある・アイコンの場所やリンク先が UNC なら拡張子のアイコンにとどめる（S-10）。</summary>
    <TestMethod>
    Public Sub ShortcutIconStaysWithExtensionWhenRemoteOrMarked()
        Assert.IsTrue(ShortcutPolicy.UseExtensionIcon(True, Nothing, "C:\a"))
        Assert.IsTrue(ShortcutPolicy.UseExtensionIcon(False, "\\evil\share\i.ico", "C:\a"))
        Assert.IsTrue(ShortcutPolicy.UseExtensionIcon(False, Nothing, "\\evil\share\a.exe"))
        Assert.IsTrue(ShortcutPolicy.UseExtensionIcon(False, Nothing, "//evil/share/a.exe"))
        Assert.IsTrue(ShortcutPolicy.UseExtensionIcon(False, Nothing, "\\?\UNC\evil\share\a.exe"))
        Assert.IsFalse(ShortcutPolicy.UseExtensionIcon(False, "C:\Windows\System32\shell32.dll", "C:\work\a.exe"))
        Assert.IsFalse(ShortcutPolicy.UseExtensionIcon(False, Nothing, "\\?\C:\work\a.exe"), "ローカルの長いパスの形は共有ではない")
        Assert.IsFalse(ShortcutPolicy.UseExtensionIcon(False, Nothing, Nothing))
        Assert.IsFalse(ShortcutPolicy.UseExtensionIcon(False, "", ""))
    End Sub

    ''' <summary>.lnk を開くとき、リンク先が別の共有の UNC なら確かめる（同じ共有・ローカルは確かめない。S-09）。</summary>
    <TestMethod>
    Public Sub ShortcutConfirmsOtherShares()
        Assert.IsTrue(ShortcutPolicy.NeedsShareConfirmation("C:\docs\a.lnk", "\\evil\share\x"))
        Assert.IsTrue(ShortcutPolicy.NeedsShareConfirmation("\\nas\share\a.lnk", "\\nas\other\x"))
        Assert.IsTrue(ShortcutPolicy.NeedsShareConfirmation("\\nas\share\a.lnk", "\\?\UNC\evil\share\x"))
        Assert.IsFalse(ShortcutPolicy.NeedsShareConfirmation("\\NAS\SHARE\sub\a.lnk", "\\nas\share\x"))
        Assert.IsFalse(ShortcutPolicy.NeedsShareConfirmation("\\nas\share\a.lnk", "\\?\UNC\nas\share\x"))
        Assert.IsFalse(ShortcutPolicy.NeedsShareConfirmation("C:\docs\a.lnk", "D:\x"))
        Assert.IsFalse(ShortcutPolicy.NeedsShareConfirmation("C:\docs\a.lnk", Nothing))
    End Sub

    ''' <summary>クラウドのみなら、個別の種類でも拡張子のアイコンにする（ファイルに触れない。04 §9）。</summary>
    <TestMethod>
    Public Sub CloudOnlyNeverTouchesFile()
        Dim cloudOnly As FileAttributes = CType(&H400000 Or FileAttributes.Archive, FileAttributes)
        Assert.AreEqual(".exe", IconKey.ForEntry(Entry("setup.exe", cloudOnly)))
    End Sub

    ''' <summary>名前に <c>"</c>・<c>&lt;</c>・<c>&gt;</c>・<c>|</c> を含む項目（Samba などの共有）でも、拡張子を取れる（B-EX-12 (g)。M4-327）。</summary>
    <TestMethod>
    Public Sub ExtensionSurvivesInvalidPathCharacters()
        Assert.AreEqual(".TXT", IconKey.ExtensionOf("a|b<c>"" d.TXT"))
        Assert.AreEqual(".gz", IconKey.ExtensionOf("x.tar.gz"))
        Assert.AreEqual("", IconKey.ExtensionOf("noext"))
        Assert.AreEqual("", IconKey.ExtensionOf("end."))
        Assert.AreEqual("", IconKey.ExtensionOf("dir.d\file"))
        Assert.AreEqual(".md", IconKey.ExtensionOf(".md"))
        Assert.AreEqual("", IconKey.ExtensionOf(Nothing))
        Assert.AreEqual("", IconKey.ExtensionOf("a.txt:stream"), "「:」を含む名前は、Path.GetExtension と同じく空")
        Assert.AreEqual(".txt", IconKey.ForName("a|b.TXT", False, False))
    End Sub

End Class
