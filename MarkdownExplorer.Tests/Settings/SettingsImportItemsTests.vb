Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>設定のインポートで変わる項目の一覧（今 → 取り込む値。02 §10。S-15）。</summary>
<TestClass>
Public Class SettingsImportItemsTests

    <TestMethod>
    Public Sub SameSettingsHaveNoChanges()
        Assert.AreEqual(0, SettingsTransfer.CompareItems(New AppSettings(), New AppSettings()).Count)
    End Sub

    <TestMethod>
    Public Sub ListsChangedItemsIncludingExternalImages()
        Dim current As New AppSettings()
        current.Preview.LoadExternalImages = False
        Dim imported As New AppSettings()
        imported.Preview.LoadExternalImages = True
        imported.Search.ResultLimit = 123
        Dim changes As List(Of SettingsItemChange) = SettingsTransfer.CompareItems(current, imported)
        Dim texts As List(Of String) = changes.Select(Function(item) item.ToString()).ToList()
        CollectionAssert.Contains(texts, "プレビューで外部の画像を読み込む: OFF → ON")
        Assert.IsTrue(texts.Any(Function(text) text.EndsWith("→ 123", StringComparison.Ordinal)), String.Join(" / ", texts))
    End Sub

    <TestMethod>
    Public Sub DoesNotListDeviceSpecificOrIndexingItems()
        Dim current As New AppSettings()
        Dim imported As New AppSettings()
        imported.General.StartupFolder = "D:\other"
        imported.ExternalApps.EditorPath = "C:\x.exe"
        imported.Indexing.DisabledPresets.Add("x")
        Assert.AreEqual(0, SettingsTransfer.CompareItems(current, imported).Count)
    End Sub

End Class
