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

    ''' <summary>通信に関わる項目は先頭に並ぶ。値は制御文字・双方向の制御文字を除き、長いものは切る。</summary>
    <TestMethod>
    Public Sub PutsExternalImagesFirstAndCleansValues()
        Dim current As New AppSettings()
        current.Preview.LoadExternalImages = False
        Dim imported As New AppSettings()
        imported.Preview.LoadExternalImages = True
        imported.Viewer.LoadExternalImages = Not current.Viewer.LoadExternalImages
        imported.General.UiFontFamily = "A" & vbCrLf & ChrW(&H202E) & "B" & ChrW(&H2066) & String.Concat(Enumerable.Repeat("x", 200))
        imported.Preview.TextExtensions = Enumerable.Range(0, 30).Select(Function(i) ".e" & i.ToString()).ToList()
        Dim changes As List(Of SettingsItemChange) = SettingsTransfer.CompareItems(current, imported)
        Assert.IsTrue(changes(0).Label.Contains("外部の画像"))
        Assert.IsTrue(changes(1).Label.Contains("外部の画像"))
        Dim font As SettingsItemChange = changes.Single(Function(item) item.Label = "画面のフォント")
        Assert.IsFalse(font.After.Any(Function(c) Char.IsControl(c) OrElse c = ChrW(&H202E) OrElse c = ChrW(&H2066)))
        Assert.IsTrue(font.After.Length <= 81)
        Assert.IsTrue(font.After.EndsWith("…", StringComparison.Ordinal))
        Dim extensions As SettingsItemChange = changes.Single(Function(item) item.Label.StartsWith("テキストとして", StringComparison.Ordinal))
        Assert.IsTrue(extensions.After.Length <= 81)
    End Sub

    ''' <summary>11 個目以降だけが違う一覧は、表示が同じでも「変わる項目」に出る（一言が付く）。</summary>
    <TestMethod>
    Public Sub ListDifferingOnlyAfterTheShownItemsIsListed()
        Dim current As New AppSettings()
        current.Preview.TextExtensions = Enumerable.Range(0, 12).Select(Function(i) ".e" & i.ToString()).ToList()
        Dim imported As New AppSettings()
        imported.Preview.TextExtensions = Enumerable.Range(0, 12).Select(Function(i) ".e" & i.ToString()).ToList()
        imported.Preview.TextExtensions(11) = ".changed"
        Dim changes As List(Of SettingsItemChange) = SettingsTransfer.CompareItems(current, imported)
        Dim item As SettingsItemChange = changes.Single()
        Assert.IsTrue(item.Label.StartsWith("テキストとして", StringComparison.Ordinal))
        Assert.IsTrue(item.After.EndsWith(SettingsTransfer.SameDisplayNote, StringComparison.Ordinal), item.After)
    End Sub

    ''' <summary>80 文字より後だけが違う文字列も、「変わる項目」に出る。</summary>
    <TestMethod>
    Public Sub TextDifferingOnlyAfterTheShownLengthIsListed()
        Dim current As New AppSettings()
        current.General.UiFontFamily = String.Concat(Enumerable.Repeat("x", 100)) & "a"
        Dim imported As New AppSettings()
        imported.General.UiFontFamily = String.Concat(Enumerable.Repeat("x", 100)) & "b"
        Dim item As SettingsItemChange = SettingsTransfer.CompareItems(current, imported).Single()
        Assert.AreEqual("画面のフォント", item.Label)
        Assert.IsTrue(item.After.EndsWith(SettingsTransfer.SameDisplayNote, StringComparison.Ordinal), item.After)
    End Sub

    ''' <summary>表示が違うときは、一言を足さない。</summary>
    <TestMethod>
    Public Sub NoteIsNotAddedWhenDisplayDiffers()
        Dim current As New AppSettings()
        Dim imported As New AppSettings()
        imported.Search.ResultLimit = 123
        Dim item As SettingsItemChange = SettingsTransfer.CompareItems(current, imported).Single()
        Assert.IsFalse(item.After.Contains(SettingsTransfer.SameDisplayNote))
    End Sub

End Class
