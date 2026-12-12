Imports MarkdownExplorer.Core.Logging
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class ErrorReportTests

    <TestMethod>
    Public Sub MessageIncludesTypeMessageAndLogFolder()
        Dim text As String = ErrorReport.UserMessage(New InvalidOperationException("状態が違う"), False, "C:\data\logs")
        StringAssert.Contains(text, "InvalidOperationException: 状態が違う")
        StringAssert.Contains(text, "作業を続けられます")
        StringAssert.Contains(text, "C:\data\logs")
    End Sub

    <TestMethod>
    Public Sub MessageSaysExitWhenProcessEnds()
        Dim text As String = ErrorReport.UserMessage(New OutOfMemoryException(), True, Nothing)
        StringAssert.Contains(text, "アプリを終了します")
        Assert.IsFalse(text.Contains("ログにあります"))
    End Sub

    ''' <summary>想定内のエラーの 1 行（M4-148）: 例外の種類とメッセージだけ（改行は空白にする。スタックトレースは付けない）。</summary>
    <TestMethod>
    Public Sub BriefIsOneLineWithTypeAndMessage()
        Assert.AreEqual("UnauthorizedAccessException: アクセスが拒否されました。: C:\ProgramData\x",
                        ErrorReport.Brief(New UnauthorizedAccessException("アクセスが拒否されました。: C:\ProgramData\x")))
        Assert.AreEqual("IOException: 1 行目 2 行目", ErrorReport.Brief(New IO.IOException("1 行目" & vbCrLf & "2 行目" & vbLf)))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() ErrorReport.Brief(Nothing))
    End Sub

    <TestMethod>
    Public Sub RejectsNothing()
        Assert.ThrowsExactly(Of ArgumentNullException)(
            Sub()
                ErrorReport.UserMessage(Nothing, False, Nothing)
            End Sub)
    End Sub

End Class
