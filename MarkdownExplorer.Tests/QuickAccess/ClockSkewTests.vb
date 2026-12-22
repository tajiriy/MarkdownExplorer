Imports MarkdownExplorer.Core.QuickAccess
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>時計が進んでいた間の記録と、手で置いたファイルでの小さな異常系（B-QA-02・B-QA-05）。</summary>
<TestClass>
Public Class ClockSkewTests

    Private _folder As String
    Private _now As DateTime
    Private _database As AppDatabase

    <TestInitialize>
    Public Sub CreateFolder()
        _folder = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(_folder)
        _database = New AppDatabase(IO.Path.Combine(_folder, "app.db"))
        _database.Initialize()
        _now = New DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools()
        If IO.Directory.Exists(_folder) Then IO.Directory.Delete(_folder, True)
    End Sub

    ''' <summary>時計が数か月先の起動で、よく使うの大半が消えない。時計が戻れば、ふつうに消える。</summary>
    <TestMethod>
    Public Sub PruneKeepsMostRowsWhenClockJumpsAhead()
        Dim usage As New UsageStore(_database, clock:=Function() _now)
        For index As Integer = 0 To 19
            usage.RecordUse("D:\f" & index.ToString(), True)
        Next
        _now = _now.AddDays(400)
        Assert.AreEqual(0, usage.Prune())
        Assert.IsTrue(usage.PrunedBySafety)
        Assert.AreEqual(20, usage.GetAll().Count)
    End Sub

    ''' <summary>少数が古いだけなら、ふつうに消す。</summary>
    <TestMethod>
    Public Sub PruneStillRemovesAFewStaleRows()
        Dim usage As New UsageStore(_database, clock:=Function() _now)
        usage.RecordUse("D:\old", True)
        _now = _now.AddDays(400)
        For index As Integer = 0 To 19
            usage.RecordUse("D:\f" & index.ToString(), True)
        Next
        Assert.AreEqual(1, usage.Prune())
        Assert.IsFalse(usage.PrunedBySafety)
    End Sub

    ''' <summary>進んだ時計の最近使ったが、時計が直った後に先頭に居座らない。</summary>
    <TestMethod>
    Public Sub RecentFromAheadClockDoesNotStayOnTop()
        Dim recent As New RecentStore(_database, Function() _now)
        _now = _now.AddDays(100)
        recent.RecordUse("D:\future.md", False)
        _now = New DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc)
        recent.RecordUse("D:\real.md", False)
        CollectionAssert.AreEqual({"D:\real.md", "D:\future.md"}, recent.GetLatest(10).Select(Function(entry) entry.Path).ToArray())
    End Sub

    ''' <summary>未来の名前のバックアップを最新とみなさず、新しい世代を押し出さない。番号があふれる名前でも並べられる。</summary>
    <TestMethod>
    Public Sub BackupsIgnoreFutureNamesAndHugeSuffixes()
        Dim backups As New PinBackups(_folder, Function() _now)
        Dim empty As New PinExport()
        IO.File.WriteAllText(IO.Path.Combine(_folder, "pins-20990101-000000-000.json"), PinExportSerializer.Serialize(empty))
        IO.File.WriteAllText(IO.Path.Combine(_folder, "pins-20261203-000000-000-99999999999999.json"), PinExportSerializer.Serialize(empty))
        Dim list As List(Of String) = backups.List()
        Assert.AreEqual(2, list.Count)
        Assert.IsTrue(list.Last().EndsWith("pins-20990101-000000-000.json", StringComparison.Ordinal), "未来の名前は最も古い扱い")
        Assert.IsNotNull(backups.Save(New PinExport With {.Groups = {New PinExportGroup With {.Name = "g"}}.ToList()}), "以後のバックアップも書ける")
    End Sub

    ''' <summary>user_version が負でも、app.db を使える。</summary>
    <TestMethod>
    Public Sub NegativeUserVersionDoesNotBreakInitialize()
        Using connection As Microsoft.Data.Sqlite.SqliteConnection = _database.OpenConnection()
            Using command As Microsoft.Data.Sqlite.SqliteCommand = connection.CreateCommand()
                command.CommandText = "PRAGMA user_version = -5;"
                command.ExecuteNonQuery()
            End Using
        End Using
        _database.Initialize()
        Using connection As Microsoft.Data.Sqlite.SqliteConnection = _database.OpenConnection()
            Assert.AreEqual(AppDatabase.SchemaVersion, AppDatabase.GetUserVersion(connection))
        End Using
    End Sub

End Class
