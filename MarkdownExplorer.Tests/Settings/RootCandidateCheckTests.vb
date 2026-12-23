Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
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
            Assert.AreEqual(RootCandidateProblem.ContainsPercent, result.Problem, path)
            StringAssert.Contains(RootCandidateCheck.Describe(result), "%")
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

    ''' <summary>取り込むルートが 200 件を超えるファイルは、取り込まない。</summary>
    <TestMethod>
    Public Sub TooManyImportedRootsAreRefused()
        Dim roots As IEnumerable(Of String) = Enumerable.Range(0, SettingsTransfer.MaxImportedRoots + 1).Select(Function(i) "{""Path"": ""Z:\\a" & i.ToString() & """}")
        Dim json As String = "{""Indexing"": {""Roots"": [" & String.Join(",", roots) & "]}}"
        Assert.AreEqual(SettingsImportProblem.TooManyRoots, SettingsTransfer.Parse(json).Problem)
        Dim ok As IEnumerable(Of String) = roots.Take(SettingsTransfer.MaxImportedRoots)
        Assert.AreEqual(SettingsImportProblem.None, SettingsTransfer.Parse("{""Indexing"": {""Roots"": [" & String.Join(",", ok) & "]}}").Problem)
    End Sub

    ''' <summary>止まったドライブの 50 件は、先頭の 1 回だけ問い合わせ、残りは問い合わせずに時間切れにする。</summary>
    <TestMethod>
    Public Sub StalledDriveIsQueriedOnceForManyImportedRoots()
        Dim calls As Integer = 0
        Dim release As New Threading.ManualResetEventSlim(False)
        Try
            Dim paths As List(Of String) = Enumerable.Range(0, 50).Select(Function(i) "Z:\a" & i.ToString()).ToList()
            paths.Add("D:\ok")
            Dim results As List(Of RootCandidateResult) = RootCandidateCheck.CheckImportedAsync(paths,
                Function(p)
                    If p.StartsWith("Z:", StringComparison.OrdinalIgnoreCase) Then
                        Threading.Interlocked.Increment(calls)
                        release.Wait(TimeSpan.FromSeconds(20))
                    End If
                    Return RootKind.Folder
                End Function, Function(p) True, TimeSpan.FromMilliseconds(400)).Result
            Assert.AreEqual(1, calls, "止まったドライブへの問い合わせは 1 回")
            Assert.IsTrue(results.Take(50).All(Function(r) r.Problem = RootCandidateProblem.TimedOut))
            Assert.AreEqual(RootCandidateProblem.None, results(50).Problem, "ほかのドライブは確かめる")
        Finally
            release.Set()
        End Try
    End Sub

    Private Shared Function ThrowingClassify(path As String) As RootKind?
        Throw New InvalidOperationException("テスト")
    End Function

    ''' <summary>確かめる途中で想定外の例外が出たら、CheckFailed にして、ログに 1 件残す。</summary>
    <TestMethod>
    Public Sub UnexpectedExceptionInImportedCheckIsLogged()
        Dim log As New MemoryLog()
        Dim results As List(Of RootCandidateResult) = RootCandidateCheck.CheckImportedAsync(New List(Of String) From {"D:\a"},
            AddressOf ThrowingClassify, Function(p) True, TimeSpan.FromSeconds(20), log).Result
        Assert.AreEqual(1, results.Count)
        Assert.AreEqual(RootCandidateProblem.CheckFailed, results(0).Problem)
        Assert.AreEqual(1, log.Entries.Count)
        Dim entry As Tuple(Of LogLevel, String, Exception) = log.Entries.Single()
        Assert.AreEqual(LogLevel.Warning, entry.Item1)
        Assert.IsInstanceOfType(entry.Item3, GetType(InvalidOperationException))
    End Sub

    ''' <summary>届くドライブの残りは、同時 4 本までで確かめる。UNC は問い合わせない。</summary>
    <TestMethod>
    Public Sub ImportedChecksRunWithLimitedParallelism()
        Dim active As Integer = 0
        Dim maximum As Integer = 0
        Dim paths As List(Of String) = Enumerable.Range(0, 20).Select(Function(i) "D:\a" & i.ToString()).ToList()
        paths.Add("\\nas\share\x")
        Dim results As List(Of RootCandidateResult) = RootCandidateCheck.CheckImportedAsync(paths,
            Function(p)
                Dim now As Integer = Threading.Interlocked.Increment(active)
                SyncLock paths
                    maximum = Math.Max(maximum, now)
                End SyncLock
                Threading.Thread.Sleep(30)
                Threading.Interlocked.Decrement(active)
                Return RootKind.Folder
            End Function, Function(p) True, TimeSpan.FromSeconds(20)).Result
        Assert.IsTrue(results.All(Function(r) r.Problem = RootCandidateProblem.None))
        Assert.IsTrue(maximum <= RootCandidateCheck.MaxParallelChecks, "最大同時数: " & maximum.ToString())
    End Sub

End Class
