Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>テストを動かす環境が、本体と同じ条件になっていることを確かめる。</summary>
<TestClass>
Public Class EnvironmentTests

    ''' <summary>本体は 64bit で動く（CLAUDE.md）ので、テストも 64bit のプロセスで動く（build.ps1 の /Platform:x64）。</summary>
    <TestMethod>
    Public Sub RunsIn64BitProcess()
        Assert.IsTrue(Environment.Is64BitProcess)
    End Sub

    ''' <summary>本体と同じ .NET Framework 4.x（CLR 4）で動く。</summary>
    <TestMethod>
    Public Sub RunsOnNetFramework4()
        Assert.AreEqual(4, Environment.Version.Major)
    End Sub

    ''' <summary>
    ''' Newtonsoft.Json は 13.x の最も古い版（13.0.1）を参照する（07 §1 の 302）。13.x はどれもアセンブリのバージョンが 13.0.0.0 で、.NET Framework は
    ''' 厳密な名前のアセンブリを GAC から先に探すので、GAC に古い 13.x がある PC ではそちらが使われる。新しい版にしかないメソッドを使うと、その PC で
    ''' MissingMethodException になる（0.9.0 で、プレビューとビューワを用意できなかった）。最も古い版でコンパイルすれば、使うメソッドはどの 13.x にもある。
    ''' </summary>
    <TestMethod>
    Public Sub ReferencesOldestNewtonsoftJson13()
        Dim location As String = GetType(Newtonsoft.Json.Linq.JToken).Assembly.Location
        Dim version As New Version(Diagnostics.FileVersionInfo.GetVersionInfo(location).FileVersion)
        Assert.AreEqual(New Version(13, 0, 1), New Version(version.Major, version.Minor, version.Build), "Newtonsoft.Json の版を上げない（07 §1 の 302）: " & location)
    End Sub

End Class
