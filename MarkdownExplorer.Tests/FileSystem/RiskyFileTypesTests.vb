Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>実行できる種類の判定と、zip の中のファイルを開く前の確かめの文（02 §5.6。S-06・B-ZP-03。M4-316）。</summary>
<TestClass>
Public Class RiskyFileTypesTests

    ''' <summary>一覧の拡張子は、大文字小文字を区別せず、末尾のピリオド・空白があっても実行できる種類。文書・画像・拡張子なしは違う。</summary>
    <TestMethod>
    Public Sub DetectsExecutableTypes()
        For Each extension As String In {"exe", "com", "scr", "msi", "bat", "cmd", "ps1", "lnk", "url", "js", "jse", "vbs", "vbe", "wsf", "hta", "cpl", "reg", "jar",
                                      "pif", "msc", "ws", "wsc", "wsh", "sct", "scf", "inf", "msp", "mst", "application", "appref-ms", "gadget", "psm1", "ps1xml", "psc1",
                                      "chm", "library-ms", "search-ms", "settingcontent-ms", "website"}
            Assert.IsTrue(RiskyFileTypes.IsExecutableType("tool." & extension), extension)
            Assert.IsTrue(RiskyFileTypes.IsExecutableType("TOOL." & extension.ToUpperInvariant()), extension)
        Next
        Assert.IsTrue(RiskyFileTypes.IsExecutableType("a.exe."))
        Assert.IsTrue(RiskyFileTypes.IsExecutableType(".exe"), "名前が拡張子だけでも、Windows は拡張子として扱う")
        Assert.IsTrue(RiskyFileTypes.IsExecutableType("a.exe  "))
        Assert.IsTrue(RiskyFileTypes.IsExecutableType("docs\sub/setup.msi"))
        For Each name As String In {"a.md", "a.txt", "a.png", "a.docm", "a.xlsm", "a.dll", "a.ocx", "exe", "a.exe.txt", "a.executable", "", Nothing}
            Assert.IsFalse(RiskyFileTypes.IsExecutableType(name), If(name, "(Nothing)"))
        Next
    End Sub

    ''' <summary>名前の双方向の制御文字（U+202A〜U+202E・U+2066〜U+2069）を見つけ、確かめの画面では見える形にして、本当の拡張子を示す。</summary>
    <TestMethod>
    Public Sub ShowsRealExtensionForBidiNames()
        Dim spoofed As String = "invoice_" & ChrW(&H202E) & "fdp.exe"
        Assert.IsTrue(RiskyFileTypes.HasBidiControl(spoofed))
        Assert.IsTrue(RiskyFileTypes.HasBidiControl("a" & ChrW(&H2066) & "b.txt"))
        Assert.IsFalse(RiskyFileTypes.HasBidiControl("invoice.pdf"))
        Assert.IsFalse(RiskyFileTypes.HasBidiControl(ChrW(&H202F) & "x"))
        Assert.AreEqual(".exe", RiskyFileTypes.ExtensionOf(spoofed))
        Assert.IsTrue(RiskyFileTypes.IsExecutableType(spoofed))
        Assert.AreEqual("invoice_[U+202E]fdp.exe", RiskyFileTypes.VisibleName(spoofed))
        Dim text As String = RiskyFileTypes.ConfirmOpenText(spoofed)
        StringAssert.Contains(text, "[U+202E]")
        StringAssert.Contains(text, "拡張子 .exe")
        StringAssert.Contains(text, "制御文字")
        Assert.IsFalse(text.Contains(ChrW(&H202E)), "制御文字そのものは文に入れない")
        Assert.IsFalse(RiskyFileTypes.ConfirmOpenText("setup.exe").Contains("制御文字"))
    End Sub

    ''' <summary>1GB 以上は取り出す前に尋ねる。空き容量が足りなければ知らせ、分からなければ（Nothing）通す。</summary>
    <TestMethod>
    Public Sub ChecksSizeAndSpaceBeforeOpening()
        Assert.IsFalse(ZipOpenChecks.NeedsSizeConfirmation(ZipOpenChecks.ConfirmBytes - 1))
        Assert.IsTrue(ZipOpenChecks.NeedsSizeConfirmation(ZipOpenChecks.ConfirmBytes))
        StringAssert.Contains(ZipOpenChecks.ConfirmSizeText("big.bin", 5L * 1024 * 1024 * 1024), "big.bin")
        Assert.IsNull(ZipOpenChecks.SpaceNotice(1000, 1000))
        Assert.IsNull(ZipOpenChecks.SpaceNotice(50L * 1024 * 1024 * 1024, Nothing))
        StringAssert.Contains(ZipOpenChecks.SpaceNotice(50L * 1024 * 1024 * 1024, 1024L * 1024 * 1024), "空き容量が足りません")
        StringAssert.Contains(ZipOpenChecks.OpenedCopyNotice("a.txt"), "zip には戻りません")
    End Sub

End Class
