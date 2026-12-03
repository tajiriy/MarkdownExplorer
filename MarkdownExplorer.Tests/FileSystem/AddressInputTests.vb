Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class AddressInputTests

    <TestMethod>
    Public Sub AbsolutePathsAreNormalized()
        Assert.AreEqual("C:\Windows", AddressInput.Resolve("C:\Windows", Nothing))
        Assert.AreEqual("C:\Program Files", AddressInput.Resolve("  ""C:\Program Files""  ", Nothing))
        Assert.AreEqual("c:\a\b", AddressInput.Resolve("c:/a/b/", Nothing))
        Assert.AreEqual("C:\", AddressInput.Resolve("C:", Nothing))
        Assert.AreEqual("C:\", AddressInput.Resolve("C:\", Nothing))
        Assert.AreEqual("C:\a", AddressInput.Resolve("C:\a\b\..", Nothing))
        Assert.AreEqual("\\server\share\a", AddressInput.Resolve("\\server\share\a\", Nothing))
        Assert.AreEqual("\\server\share", AddressInput.Resolve("\\server\share\a\..", Nothing))
        ' \\?\ 付きは外す
        Assert.AreEqual("C:\a", AddressInput.Resolve("\\?\C:\a", Nothing))
        Assert.AreEqual("\\server\share\a", AddressInput.Resolve("\\?\UNC\server\share\a", Nothing))
        ' 末尾の「.」と空白は、Windows のパスの規則どおり落ちる（標準エクスプローラと同じ）
        Assert.AreEqual("C:\a", AddressInput.Resolve("C:\a.", Nothing))
    End Sub

    ''' <summary>環境変数を展開する（このテストのプロセスだけに変数を置く）。</summary>
    <TestMethod>
    Public Sub ExpandsEnvironmentVariables()
        Environment.SetEnvironmentVariable("MDEXPLORER_TEST_BASE", "C:\base")
        Try
            Assert.AreEqual("C:\base\sub", AddressInput.Resolve("%MDEXPLORER_TEST_BASE%\sub", Nothing))
            ' 定義されていない変数は、そのまま残る（相対パスとして扱う）
            Assert.AreEqual("C:\cur\%MDEXPLORER_TEST_UNDEFINED%", AddressInput.Resolve("%MDEXPLORER_TEST_UNDEFINED%", "C:\cur"))
        Finally
            Environment.SetEnvironmentVariable("MDEXPLORER_TEST_BASE", Nothing)
        End Try
    End Sub

    <TestMethod>
    Public Sub RelativePathsUseCurrentFolder()
        Assert.AreEqual("C:\a", AddressInput.Resolve("..", "C:\a\b"))
        Assert.AreEqual("C:\a\sub\x", AddressInput.Resolve("sub\x", "C:\a"))
        Assert.AreEqual("C:\a", AddressInput.Resolve(".", "C:\a\"))
        Assert.AreEqual("C:\", AddressInput.Resolve("..", "C:\a"))
        Assert.AreEqual("\\server\share\b", AddressInput.Resolve("..\b", "\\server\share\a"))
    End Sub

    <TestMethod>
    Public Sub InvalidInputIsNothing()
        Assert.IsNull(AddressInput.Resolve(Nothing, "C:\a"))
        Assert.IsNull(AddressInput.Resolve("   ", "C:\a"))
        Assert.IsNull(AddressInput.Resolve("a|b", "C:\a"))
        Assert.IsNull(AddressInput.Resolve("sub", Nothing))
        Assert.IsNull(AddressInput.Resolve("C:a", "C:\x"))
        Assert.IsNull(AddressInput.Resolve("\a", "C:\x"))
        Assert.IsNull(AddressInput.Resolve("a:b:c", "C:\x"))
        Assert.IsNull(AddressInput.Resolve("\\.\pipe\x", "C:\x"))
    End Sub

End Class
