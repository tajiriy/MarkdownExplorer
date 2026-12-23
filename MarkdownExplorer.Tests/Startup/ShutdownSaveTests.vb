Imports MarkdownExplorer.Core.Startup
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>シャットダウンの保存の順（B-FS-03。M4-327）。</summary>
<TestClass>
Public Class ShutdownSaveTests

    <TestMethod>
    Public Sub WritesStatesBeforeSaving()
        Dim order As New List(Of String)()
        ShutdownSave.Run({CType(Sub() order.Add("a"), Action), CType(Sub() order.Add("b"), Action)}, Sub() order.Add("save"))
        CollectionAssert.AreEqual({"a", "b", "save"}, order)
    End Sub

    <TestMethod>
    Public Sub SavesEvenWhenAStateWriterFails()
        Dim saved As Boolean = False
        ShutdownSave.Run({CType(Sub() Throw New InvalidOperationException("x"), Action)}, Sub() saved = True)
        Assert.IsTrue(saved)
    End Sub

    <TestMethod>
    Public Sub CanRunAgainAfterACancelledShutdown()
        Dim count As Integer = 0
        ShutdownSave.Run(Nothing, Sub() count += 1)
        ShutdownSave.Run(Nothing, Sub() count += 1)
        Assert.AreEqual(2, count)
    End Sub

End Class
