Imports System.IO
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>設定のファイルの壊れ方（NUL で埋まった・空白だけ・null・配列・知らないログのレベル。B-QA-05・T-10）。</summary>
<TestClass>
Public Class SettingsCorruptionTests

    Private _folder As String
    Private _testFolder As TestFolder

    <TestInitialize>
    Public Sub CreateFolder()
        _testFolder = New TestFolder()
        _folder = _testFolder.Path
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If _testFolder IsNot Nothing Then _testFolder.Dispose()
    End Sub

    Private Function LoadText(text As String) As SettingsLoadResult
        Dim store As New SettingsStore(Path.Combine(_folder, "settings.json"), Function() New DateTime(2026, 12, 2, 9, 30, 15))
        File.WriteAllText(store.Path, text)
        Return store.Load()
    End Function

    <TestMethod>
    Public Sub UnreadableShapesAreBrokenNotExceptions()
        For Each text As String In {New String(ChrW(0), 64), "   ", "null", "[]", "5", """x"""}
            Dim result As SettingsLoadResult = LoadText(text)
            Assert.AreEqual(SettingsLoadStatus.Broken, result.Status, text.Length.ToString() & ":" & text.Trim(ChrW(0)))
            File.Delete(Path.Combine(_folder, "settings.json"))
            For Each moved As String In Directory.GetFiles(_folder, "settings.json.broken-*")
                File.Delete(moved)
            Next
        Next
    End Sub

    ''' <summary>知らないログのレベルの名前だけで、設定のファイル全体を壊れているにしない。</summary>
    <TestMethod>
    Public Sub UnknownLogLevelFallsBackToInfo()
        Dim result As SettingsLoadResult = LoadText("{""General"": {""LogLevel"": ""Verbose"", ""ReuseViewerWindow"": false}}")
        Assert.AreEqual(SettingsLoadStatus.Loaded, result.Status)
        Assert.AreEqual(LogLevel.Info, result.Settings.General.LogLevel)
        Assert.IsFalse(result.Settings.General.ReuseViewerWindow, "ほかの項目は読む")
        Assert.AreEqual(LogLevel.Debug, SettingsSerializer.Deserialize("{""General"": {""LogLevel"": ""debug""}}").General.LogLevel)
    End Sub

End Class
