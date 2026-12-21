Imports MarkdownExplorer.Core.Startup
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ウィンドウの題（03 §4。07 §1 #264。M4-29）。</summary>
<TestClass>
Public Class AppTitleTests

    ''' <summary>版は先頭 3 つ。2 つだけの版は 3 つ目を 0 にする。Nothing なら空。</summary>
    <TestMethod>
    Public Sub FormatsVersion()
        Assert.AreEqual("0.9.0", AppTitle.VersionText(New Version(0, 9, 0, 0)))
        Assert.AreEqual("1.2.3", AppTitle.VersionText(New Version(1, 2, 3, 4)))
        Assert.AreEqual("1.2.0", AppTitle.VersionText(New Version(1, 2)))
        Assert.AreEqual("", AppTitle.VersionText(Nothing))
    End Sub

    ''' <summary>「名前 - MarkdownExplorer 版」。名前が空ならアプリの名前と版だけ。版がなければ添えない。</summary>
    <TestMethod>
    Public Sub FormatsTitle()
        Dim version As New Version(0, 9, 0, 0)
        Assert.AreEqual("docs - MarkdownExplorer 0.9.0", AppTitle.Format("docs", version))
        Assert.AreEqual("readme.md - MarkdownExplorer 0.9.0", AppTitle.Format("readme.md", version))
        Assert.AreEqual("MarkdownExplorer 0.9.0", AppTitle.Format("", version))
        Assert.AreEqual("MarkdownExplorer 0.9.0", AppTitle.Format(Nothing, version))
        Assert.AreEqual("docs - MarkdownExplorer", AppTitle.Format("docs", Nothing))
    End Sub

    ''' <summary>エクスプローラの題は、フォルダの名前。ドライブの直下・共有の根はパス、空ならアプリの名前と版（03 §4）。</summary>
    <TestMethod>
    Public Sub FormatsFolderTitle()
        Dim version As New Version(0, 9, 0, 0)
        Assert.AreEqual("docs - MarkdownExplorer 0.9.0", AppTitle.ForFolder("C:\work\docs", version))
        Assert.AreEqual("docs - MarkdownExplorer 0.9.0", AppTitle.ForFolder("C:\work\docs\", version))
        Assert.AreEqual("C:\ - MarkdownExplorer 0.9.0", AppTitle.ForFolder("C:\", version))
        Assert.AreEqual("\\server\share - MarkdownExplorer 0.9.0", AppTitle.ForFolder("\\server\share", version))
        Assert.AreEqual("\\server\share\ - MarkdownExplorer 0.9.0", AppTitle.ForFolder("\\server\share\", version))
        Assert.AreEqual("sub - MarkdownExplorer 0.9.0", AppTitle.ForFolder("\\server\share\sub", version))
        Assert.AreEqual("MarkdownExplorer 0.9.0", AppTitle.ForFolder("", version))
        Assert.AreEqual("MarkdownExplorer 0.9.0", AppTitle.ForFolder(Nothing, version))
        Assert.AreEqual("ドライブ／ネットワーク - MarkdownExplorer 0.9.0", AppTitle.ForFolder(DriveListLocation.Path, version), "ドライブの一覧（M4-266）")
    End Sub

    ''' <summary>本体と Core の版（AssemblyVersion・AssemblyFileVersion）がそろっている（release.ps1 は本体の版だけを確かめるため。07 §1 #264）。</summary>
    <TestMethod>
    Public Sub CoreVersionMatchesApp()
        Dim app As Reflection.Assembly = Reflection.Assembly.Load("MarkdownExplorer")
        Dim core As Reflection.Assembly = GetType(AppTitle).Assembly
        Assert.AreEqual(app.GetName().Version, core.GetName().Version, "AssemblyVersion")
        Assert.AreEqual(FileVersionOf(app), FileVersionOf(core), "AssemblyFileVersion")
        Assert.AreEqual(app.GetName().Version.ToString(), FileVersionOf(app), "本体の AssemblyVersion と AssemblyFileVersion")
    End Sub

    Private Shared Function FileVersionOf(assembly As Reflection.Assembly) As String
        Dim attribute As Reflection.AssemblyFileVersionAttribute =
            assembly.GetCustomAttributes(GetType(Reflection.AssemblyFileVersionAttribute), False).OfType(Of Reflection.AssemblyFileVersionAttribute)().FirstOrDefault()
        Return If(attribute Is Nothing, Nothing, attribute.Version)
    End Function

End Class
