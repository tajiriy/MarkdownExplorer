Imports System.IO
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.Logging
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>zip の処理の失敗・取り消しの記録と知らせ（RF-14。M4-359d）。</summary>
<TestClass>
Public Class ZipFailureReportTests

    Private Shared Function Texts() As ZipFailureTexts
        Return New ZipFailureTexts With {
            .CanceledLog = "取り消し記録", .CanceledNotice = "取り消し知らせ", .FailedNotice = "できませんでした",
            .RewriteLog = "書き直さず記録", .HandlesSource = True, .CorruptLog = "壊れ記録", .IoLog = "入出力記録", .UnexpectedLog = "想定外記録"}
    End Function

    <TestMethod>
    Public Sub Canceled_IsInfoWithoutException()
        Dim failure As ZipFailure = ZipFailureReport.Describe(New OperationCanceledException(), Texts())
        Assert.AreEqual(LogLevel.Info, failure.Level)
        Assert.AreEqual("取り消し記録", failure.LogMessage)
        Assert.IsNull(failure.Exception)
        Assert.AreEqual("取り消し知らせ", failure.Notice)
    End Sub

    <TestMethod>
    Public Sub Canceled_IncludesTaskCanceled()
        Assert.AreEqual("取り消し知らせ", ZipFailureReport.Describe(New Threading.Tasks.TaskCanceledException(), Texts()).Notice)
    End Sub

    <TestMethod>
    Public Sub RewriteProblem_AddsItemPathForItemReasons()
        Dim ex As New ZipRewriteException(ZipRewriteProblem.NotFound, "a/b.txt")
        Dim failure As ZipFailure = ZipFailureReport.Describe(ex, Texts())
        Assert.AreEqual(LogLevel.Info, failure.Level)
        Assert.AreEqual("書き直さず記録", failure.LogMessage)
        Assert.AreSame(ex, failure.Exception)
        Assert.AreEqual("できませんでした（項目が見つかりません: a\b.txt）", failure.Notice)
        Assert.AreEqual("できませんでした（読み取り専用の zip です）",
                        ZipFailureReport.Describe(New ZipRewriteException(ZipRewriteProblem.ReadOnlyZip, "x/y"), Texts()).Notice)
    End Sub

    <TestMethod>
    Public Sub SourceException_NamesTheItem()
        Dim ex As New ZipSourceException("C:\data\読めない.txt", New IOException("使用中です"))
        Dim failure As ZipFailure = ZipFailureReport.Describe(ex, Texts())
        Assert.AreEqual(LogLevel.Warning, failure.Level)
        Assert.AreEqual("zip に入れる項目を読めなかった: C:\data\読めない.txt", failure.LogMessage)
        Assert.AreEqual("できませんでした（「読めない.txt」を読めません: 使用中です）", failure.Notice)
    End Sub

    <TestMethod>
    Public Sub CorruptZip_IsWarning()
        Dim failure As ZipFailure = ZipFailureReport.Describe(New InvalidDataException("x"), Texts())
        Assert.AreEqual(LogLevel.Warning, failure.Level)
        Assert.AreEqual("壊れ記録", failure.LogMessage)
        Assert.AreEqual("できませんでした（zip が壊れています）", failure.Notice)
    End Sub

    <TestMethod>
    Public Sub IoAndAccessDenied_AreWarningsWithMessage()
        For Each ex As Exception In New Exception() {New IOException("切断されました"), New UnauthorizedAccessException("切断されました")}
            Dim failure As ZipFailure = ZipFailureReport.Describe(ex, Texts())
            Assert.AreEqual(LogLevel.Warning, failure.Level)
            Assert.AreEqual("入出力記録", failure.LogMessage)
            Assert.AreEqual("できませんでした（切断されました）", failure.Notice)
        Next
    End Sub

    <TestMethod>
    Public Sub Unexpected_IsErrorAndPointsToTheLog()
        Dim failure As ZipFailure = ZipFailureReport.Describe(New InvalidOperationException("x"), Texts())
        Assert.AreEqual(LogLevel.Error, failure.Level)
        Assert.AreEqual("想定外記録", failure.LogMessage)
        Assert.AreEqual("できませんでした（ログを確認してください）", failure.Notice)
    End Sub

    ''' <summary>操作が見分けないと決めた種類は、後ろの種類として扱う（圧縮は zip の壊れを見分けず、すべて展開は項目の読めなさを見分けない）。</summary>
    <TestMethod>
    Public Sub KindsNotHandled_FallThrough()
        Dim texts As New ZipFailureTexts With {.CanceledLog = "c", .CanceledNotice = "c", .FailedNotice = "失敗", .IoLog = "io", .UnexpectedLog = "un"}
        Assert.AreEqual(LogLevel.Error, ZipFailureReport.Describe(New InvalidDataException("x"), texts).Level)
        Dim source As ZipFailure = ZipFailureReport.Describe(New ZipSourceException("C:\a.txt", New IOException("m")), texts)
        Assert.AreEqual("io", source.LogMessage)
        Assert.AreEqual("失敗（m）", source.Notice)
        Assert.AreEqual("io", ZipFailureReport.Describe(New ZipRewriteException(ZipRewriteProblem.InUse, Nothing), texts).LogMessage)
    End Sub

End Class
