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

End Class
