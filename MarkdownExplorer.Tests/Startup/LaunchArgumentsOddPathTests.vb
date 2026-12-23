Imports MarkdownExplorer.Core.Startup
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>起動の引数の、変わった形のパス（<c>file:///</c> の URL・代替データストリーム・シェルの名前空間）を、開かずに断る（T-10。M4-338）。</summary>
<TestClass>
Public Class LaunchArgumentsOddPathTests

    Private Shared ReadOnly Extensions As String() = {".md"}

    Private Shared Function Parse(currentFolder As String, argument As String) As LaunchRequest
        Return LaunchArguments.Parse({argument}, currentFolder, Extensions)
    End Function

    <TestMethod>
    Public Sub FileUrlIsRejectedNotOpened()
        For Each current As String In {Nothing, "C:\work"}
            Dim request As LaunchRequest = Parse(current, "file:///C:/docs/a.md")
            Assert.AreEqual(LaunchTargetKind.Rejected, request.Kind, "file:/// は開かない（現在のフォルダ: " & If(current, "なし") & "）")
        Next
    End Sub

    <TestMethod>
    Public Sub AlternateDataStreamAndShellNamespaceAreNotOpenedAsMarkdown()
        For Each argument As String In {"C:\docs\a.md::$DATA", "C:\docs\a.md:stream", "C:\docs\::{20D04FE0-3AEA-1069-A2D8-08002B30309D}", "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}"}
            Dim request As LaunchRequest = Parse("C:\work", argument)
            Assert.AreEqual(LaunchTargetKind.Rejected, request.Kind, argument)
        Next
    End Sub

End Class
