Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ルートを足す検査と、ピンの取り込みの確かめ（02 §2.2・§4.2・§10。S-03・S-04）。</summary>
<TestClass>
Public Class RootCandidateCheckTests

    Private _classifyCalls As Integer
    Private _isFolderCalls As Integer

    Private Function Classify(path As String) As RootKind?
        _classifyCalls += 1
        If path.StartsWith("\\", StringComparison.Ordinal) Then Return RootKind.Network
        Return If(path.StartsWith("E:", StringComparison.OrdinalIgnoreCase), CType(Nothing, RootKind?), RootKind.Folder)
    End Function

    Private Function IsFolder(path As String) As Boolean
        _isFolderCalls += 1
        Return Not path.EndsWith("missing", StringComparison.Ordinal) AndAlso Not path.StartsWith("\\down", StringComparison.Ordinal)
    End Function

    Private Function Run(path As String, source As RootCandidateSource) As RootCandidateResult
        Return RootCandidateCheck.Check(path, source, AddressOf Classify, AddressOf IsFolder)
    End Function

    <TestMethod>
    Public Sub ImportedUncIsNotQueried()
        Dim result As RootCandidateResult = Run("\\attacker\share\x", RootCandidateSource.Imported)
        Assert.IsTrue(result.IsAccepted)
        Assert.AreEqual(RootKind.Network, result.Kind)
        Assert.AreEqual(0, _classifyCalls)
        Assert.AreEqual(0, _isFolderCalls)
    End Sub

    <TestMethod>
    Public Sub ImportedPercentIsRejectedWithoutQuery()
        For Each path As String In {"C:\%USERNAME%\x", "\\attacker\s\%USERNAME%", "%SystemDrive%\"}
            Dim result As RootCandidateResult = Run(path, RootCandidateSource.Imported)
            Assert.AreEqual(RootCandidateProblem.BadForm, result.Problem, path)
        Next
        Assert.AreEqual(0, _classifyCalls)
        Assert.AreEqual(0, _isFolderCalls)
    End Sub

    <TestMethod>
    Public Sub BadFormsAreRejectedWithoutQuery()
        For Each path As String In {"\\?\C:\x", "\\.\pipe\x", "relative", "", Nothing}
            Assert.AreEqual(RootCandidateProblem.BadForm, Run(path, RootCandidateSource.Typed).Problem, If(path, "(Nothing)"))
        Next
        Assert.AreEqual(0, _classifyCalls)
    End Sub

    <TestMethod>
    Public Sub LocalKindsAndExistence()
        Assert.AreEqual(RootCandidateProblem.None, Run("D:\work", RootCandidateSource.Imported).Problem)
        Assert.AreEqual(RootCandidateProblem.UnsupportedKind, Run("E:\x", RootCandidateSource.Imported).Problem)
        Assert.AreEqual(RootCandidateProblem.NotFound, Run("D:\missing", RootCandidateSource.Typed).Problem)
    End Sub

    <TestMethod>
    Public Sub TypedUncIsQueriedAndAsksWhenUnreachable()
        Assert.AreEqual(RootCandidateProblem.None, Run("\\nas\share", RootCandidateSource.Typed).Problem)
        Assert.AreEqual(1, _classifyCalls)
        Assert.AreEqual(RootCandidateProblem.NetworkUnreachable, Run("\\down\share", RootCandidateSource.Typed).Problem)
    End Sub

    <TestMethod>
    Public Sub TimeoutIsNotReportedAsRemovable()
        Assert.AreEqual(RootCandidateProblem.TimedOut, RootCandidateCheck.OnTimeout("D:\work", RootCandidateSource.Typed).Problem)
        Assert.AreEqual(RootCandidateProblem.None, RootCandidateCheck.OnTimeout("\\nas\share", RootCandidateSource.Imported).Problem)
        Assert.AreEqual(RootCandidateProblem.NetworkUnreachable, RootCandidateCheck.OnTimeout("\\nas\share", RootCandidateSource.Typed).Problem)
    End Sub

    <TestMethod>
    Public Sub UnknownServersExcludeKnownOnes()
        Dim found As List(Of String) = UnknownServers.Find(
            {"\\NAS\share\a", "\\evil\x", "\\Evil\y", "\\new\z", "D:\local"},
            {"\\nas\share", "\\?\UNC\new\docs"})
        CollectionAssert.AreEqual({"evil"}, found)
    End Sub

    <TestMethod>
    Public Sub PinImportLimits()
        Dim export As New PinExport()
        Dim group As New PinExportGroup With {.Name = "g"}
        For index As Integer = 0 To PinTransfer.MaxPins
            group.Pins.Add(New PinExportItem With {.Path = "D:\a" & index.ToString()})
        Next
        export.Groups.Add(group)
        Assert.IsNotNull(PinTransfer.Prepare(export).LimitProblem)
        group.Pins.RemoveAt(0)
        Assert.IsNull(PinTransfer.Prepare(export).LimitProblem)
        group.Pins(0).Alias = New String("a"c, PinTransfer.MaxNameLength + 1)
        Assert.IsNotNull(PinTransfer.Prepare(export).LimitProblem)
        group.Pins(0).Alias = New String("a"c, PinTransfer.MaxNameLength)
        group.Name = New String("g"c, PinTransfer.MaxNameLength + 1)
        Assert.IsNotNull(PinTransfer.Prepare(export).LimitProblem)
        group.Name = "g"
        For index As Integer = 0 To PinTransfer.MaxGroups
            export.Groups.Add(New PinExportGroup With {.Name = "x" & index.ToString()})
        Next
        Assert.IsNotNull(PinTransfer.Prepare(export).LimitProblem)
    End Sub

End Class
