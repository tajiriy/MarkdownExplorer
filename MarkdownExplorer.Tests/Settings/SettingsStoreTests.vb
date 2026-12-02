Imports System.IO
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>settings.json の守り（04 §11、M1-08）。一時フォルダで確かめる。</summary>
<TestClass>
Public Class SettingsStoreTests

    Private _folder As String
    Private _store As SettingsStore

    <TestInitialize>
    Public Sub CreateFolder()
        _folder = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(_folder)
        _store = New SettingsStore(Path.Combine(_folder, "settings.json"), Function() New DateTime(2026, 12, 2, 9, 30, 15))
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If Directory.Exists(_folder) Then Directory.Delete(_folder, True)
    End Sub

    Private Shared Function DebugSettings() As AppSettings
        Dim settings As New AppSettings()
        settings.General.LogLevel = LogLevel.Debug
        Return settings
    End Function

    <TestMethod>
    Public Sub MissingFileIsNotFound()
        Dim result As SettingsLoadResult = _store.Load()
        Assert.AreEqual(SettingsLoadStatus.NotFound, result.Status)
        Assert.AreEqual(LogLevel.Info, result.Settings.General.LogLevel)
    End Sub

    ''' <summary>正常に読めたら、それを .bak として残す。</summary>
    <TestMethod>
    Public Sub SuccessfulLoadUpdatesBackup()
        _store.Save(DebugSettings())
        Assert.IsFalse(File.Exists(_store.BackupPath))
        Dim result As SettingsLoadResult = _store.Load()
        Assert.AreEqual(SettingsLoadStatus.Loaded, result.Status)
        Assert.AreEqual(LogLevel.Debug, result.Settings.General.LogLevel)
        Assert.AreEqual(File.ReadAllText(_store.Path), File.ReadAllText(_store.BackupPath))
    End Sub

    ''' <summary>壊れていたら退避し、既定値で上書きしない。.bak があることを知らせる。</summary>
    <TestMethod>
    Public Sub BrokenFileIsMovedAside()
        _store.Save(DebugSettings())
        _store.Load()
        File.WriteAllText(_store.Path, "{ 壊れている")

        Dim result As SettingsLoadResult = _store.Load()

        Assert.AreEqual(SettingsLoadStatus.Broken, result.Status)
        Assert.AreEqual(Path.Combine(_folder, "settings.json.broken-20261202-093015"), result.BrokenCopyPath)
        Assert.AreEqual("{ 壊れている", File.ReadAllText(result.BrokenCopyPath))
        Assert.IsFalse(File.Exists(_store.Path), "壊れたファイルは退避して、既定値では上書きしない")
        Assert.IsTrue(result.BackupAvailable)
        Assert.IsInstanceOfType(Of SettingsFormatException)(result.Error)
        Assert.AreEqual(LogLevel.Info, result.Settings.General.LogLevel, "呼び出し側が決めるまでは既定値")
    End Sub

    ''' <summary>.bak で起動すると、.bak の内容が settings.json に戻る。</summary>
    <TestMethod>
    Public Sub LoadBackupRestoresSettings()
        _store.Save(DebugSettings())
        _store.Load()
        File.WriteAllText(_store.Path, "not json")
        _store.Load()

        Dim restored As AppSettings = _store.LoadBackup()

        Assert.AreEqual(LogLevel.Debug, restored.General.LogLevel)
        Assert.AreEqual(SettingsLoadStatus.Loaded, _store.Load().Status)
    End Sub

    ''' <summary>.bak を作れなくても（.bak の名前のフォルダがあるなど）、読んだ設定は捨てない。</summary>
    <TestMethod>
    Public Sub BackupFailureKeepsLoadedSettings()
        _store.Save(DebugSettings())
        Directory.CreateDirectory(_store.BackupPath)
        Dim result As SettingsLoadResult = _store.Load()
        Assert.AreEqual(SettingsLoadStatus.Loaded, result.Status)
        Assert.AreEqual(LogLevel.Debug, result.Settings.General.LogLevel)
        Assert.IsNotNull(result.BackupError)
    End Sub

    ''' <summary>同じ秒に 2 回壊れても、退避の名前がぶつからない。</summary>
    <TestMethod>
    Public Sub BrokenCopyNamesDoNotCollide()
        File.WriteAllText(_store.Path, "x")
        Dim first As String = _store.Load().BrokenCopyPath
        File.WriteAllText(_store.Path, "y")
        Dim second As String = _store.Load().BrokenCopyPath
        Assert.AreEqual(first & "-1", second)
        Assert.AreEqual("y", File.ReadAllText(second))
    End Sub

    <TestMethod>
    Public Sub BrokenWithoutBackup()
        File.WriteAllText(_store.Path, "[]x")
        Dim result As SettingsLoadResult = _store.Load()
        Assert.AreEqual(SettingsLoadStatus.Broken, result.Status)
        Assert.IsFalse(result.BackupAvailable)
    End Sub

    ''' <summary>書き込みは一時ファイル経由で置き換え、一時ファイルは残さない。</summary>
    <TestMethod>
    Public Sub SaveReplacesWithoutLeavingTemporaryFile()
        _store.Save(New AppSettings())
        _store.Save(DebugSettings())
        Assert.AreEqual(LogLevel.Debug, _store.Load().Settings.General.LogLevel)
        CollectionAssert.AreEquivalent({"settings.json", "settings.json.bak"}, Directory.GetFiles(_folder).Select(Function(file) Path.GetFileName(file)).ToArray())
    End Sub

    ''' <summary>書き込みに失敗しても、元のファイルは残る（一時ファイルを書けない状態で確かめる）。</summary>
    <TestMethod>
    Public Sub FailedSaveKeepsOriginal()
        _store.Save(DebugSettings())
        Dim original As String = File.ReadAllText(_store.Path)
        Directory.CreateDirectory(_store.Path & ".tmp")   ' 一時ファイルの名前のフォルダがあると書けない
        ' 例外の種類は OS の版で UnauthorizedAccessException か IOException になる
        Dim thrown As Exception = Assert.Throws(Of Exception)(
            Sub()
                _store.Save(New AppSettings())
            End Sub)
        Assert.IsTrue(TypeOf thrown Is UnauthorizedAccessException OrElse TypeOf thrown Is IOException, thrown.GetType().Name)
        Assert.AreEqual(original, File.ReadAllText(_store.Path))
    End Sub

End Class
