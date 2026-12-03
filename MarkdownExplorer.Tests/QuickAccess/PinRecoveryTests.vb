Imports MarkdownExplorer.Core.QuickAccess
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class PinRecoveryTests

    Private _folder As String

    <TestInitialize>
    Public Sub CreateFolder()
        _folder = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(_folder)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If IO.Directory.Exists(_folder) Then IO.Directory.Delete(_folder, True)
    End Sub

    ''' <summary>
    ''' 壊れた app.db を作り直したとき（04 §11、M1-77a）: ピンのある最も新しいバックアップを見つけ、戻すと（置き換え）壊れる前のピン・グループになる。
    ''' 作り直していないとき、戻せるバックアップがないときは確かめない。
    ''' </summary>
    <TestMethod>
    Public Sub RestoresPinsAfterRecovery()
        Dim path As String = IO.Path.Combine(_folder, "app.db")
        Dim backups As New PinBackups(IO.Path.Combine(_folder, "backups"))
        Dim database As New AppDatabase(path)
        Assert.AreEqual(AppDatabaseOpenStatus.Created, database.InitializeOrRecover().Status)
        Dim pins As New PinStore(database)
        AddHandler pins.Changed, Sub(sender, e) backups.Save(AddressOf pins.Export)
        Dim work As Long = pins.AddGroup("仕事")
        pins.AddPin("D:\docs", True, work)
        pins.SetAlias(pins.FindPin("D:\docs").Id, "資料")
        pins.AddPin("D:\notes", True)
        Dim before As String() = pins.GetGroups().Select(Function(group) group.Name & ":" & String.Join(",", group.Pins.Select(Function(pin) pin.ToString()))).ToArray()
        Assert.IsNull(PinRecovery.FindRestorable(database.InitializeOrRecover(), pins, backups), "作り直していないときは確かめない")

        ' app.db が壊れて、起動時に作り直した
        IO.File.WriteAllText(path, "これはデータベースではない。これはデータベースではない。")
        Dim reopened As New AppDatabase(path)
        Dim result As AppDatabaseOpenResult = reopened.InitializeOrRecover()
        Assert.AreEqual(AppDatabaseOpenStatus.Recovered, result.Status)
        Dim fresh As New PinStore(reopened)
        Dim backup As PinBackup = PinRecovery.FindRestorable(result, fresh, backups)
        Assert.IsNotNull(backup)
        Assert.AreEqual(2, backup.PinCount)
        Assert.AreEqual(2, PinRecovery.Restore(fresh, backup))
        CollectionAssert.AreEqual(before, fresh.GetGroups().Select(Function(group) group.Name & ":" & String.Join(",", group.Pins.Select(Function(pin) pin.ToString()))).ToArray())

        ' 確かめている間にピンが足されても、戻すときに消さない（置き換えではなく足す）
        Dim other1 As New AppDatabase(IO.Path.Combine(_folder, "again.db"))
        other1.Initialize()
        Dim during As New PinStore(other1)
        during.AddPin("E:\added", True)
        Assert.AreEqual(2, PinRecovery.Restore(during, backup))
        CollectionAssert.AreEquivalent({"E:\added", "D:\docs", "D:\notes"}, during.GetPins().Select(Function(pin) pin.Path).ToArray())
        Assert.IsNull(PinRecovery.FindRestorable(result, fresh, backups), "もうピンがあれば確かめない")
        Dim other As New AppDatabase(IO.Path.Combine(_folder, "other.db"))
        other.Initialize()
        Assert.IsNull(PinRecovery.FindRestorable(result, New PinStore(other), New PinBackups(IO.Path.Combine(_folder, "none"))), "戻せるバックアップがない")
        Assert.IsNull(PinRecovery.FindRestorable(Nothing, fresh, backups))
    End Sub

End Class
