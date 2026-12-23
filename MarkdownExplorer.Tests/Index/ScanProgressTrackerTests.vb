Imports MarkdownExplorer.Core.Index
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class ScanProgressTrackerTests

    Private Shared Function Progress(path As String, entries As Integer, completed As Boolean) As ScanProgressEventArgs
        Dim job As New ScanJob(IndexRoot.Create(path, RootKind.Folder), path, 1US, rescan:=False)
        Return New ScanProgressEventArgs(job, 1, entries, completed, completed)
    End Function

    <TestMethod>
    Public Sub 始めは何もない()
        Dim tracker As New ScanProgressTracker(New Object())
        Assert.AreEqual(0, tracker.Running().Count)
        Assert.IsNull(tracker.LastCompleted())
    End Sub

    <TestMethod>
    Public Sub 走っている進捗は始めた順で同じルートの進捗は置き換わる()
        Dim tracker As New ScanProgressTracker(New Object())
        tracker.Record(Progress("C:\a", 1, False))
        tracker.Record(Progress("C:\b", 1, False))
        tracker.Record(Progress("C:\A", 5, False))
        Dim running As List(Of ScanProgressEventArgs) = tracker.Running()
        Assert.AreEqual(2, running.Count)
        Assert.AreEqual("C:\a", running(0).Job.RootFolder, True)
        Assert.AreEqual(5, running(0).EntriesListed)
        Assert.AreEqual("C:\b", running(1).Job.RootFolder)
    End Sub

    <TestMethod>
    Public Sub 終わったスキャンは一覧から外れて最後のスキャンになる()
        Dim tracker As New ScanProgressTracker(New Object())
        tracker.Record(Progress("C:\a", 1, False))
        Dim done As ScanProgressEventArgs = Progress("C:\a", 9, True)
        tracker.Record(done)
        Assert.AreEqual(0, tracker.Running().Count)
        Assert.AreSame(done, tracker.LastCompleted())
    End Sub

End Class
