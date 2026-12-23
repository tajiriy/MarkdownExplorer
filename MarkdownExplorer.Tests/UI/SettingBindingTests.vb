Imports System.Windows.Forms
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>設定のページの束ね（<see cref="SettingBinding(Of T)"/>・<see cref="SettingBindings"/>）と、束ねに替えたページの動き（M4-358b。RF-13）。コントロールを作るだけで、窓は出さない。</summary>
<TestClass>
Public Class SettingBindingTests

    Private Shared Function Text(settings As AppSettings) As String
        Return SettingsSerializer.Serialize(settings)
    End Function

    <TestMethod>
    Public Sub CheckBoxBindingLoadsAppliesAndTracksChanges()
        Dim box As New CheckBox()
        Dim binding As ISettingBinding = SettingBindings.CheckBox(box, Function(s) s.Search.FuzzySearch, Sub(s, v) s.Search.FuzzySearch = v)
        Dim settings As New AppSettings()
        settings.Search.FuzzySearch = False
        binding.Load(settings)
        Assert.IsFalse(box.Checked)
        Assert.IsFalse(binding.IsDirty)
        box.Checked = True
        Assert.IsTrue(binding.IsDirty)
        binding.Apply(settings)
        Assert.IsTrue(settings.Search.FuzzySearch)
    End Sub

    <TestMethod>
    Public Sub NumberBindingClampsTheControlButKeepsTheLoadedValue()
        Dim upDown As New NumericUpDown() With {.Minimum = 10, .Maximum = 100}
        Dim binding As ISettingBinding = SettingBindings.Number(upDown, Function(s) s.Search.ResultLimit, Sub(s, v) s.Search.ResultLimit = v)
        Dim settings As New AppSettings()
        settings.Search.ResultLimit = 5000
        binding.Load(settings)
        Assert.AreEqual(100D, upDown.Value)
        ' 読み込んだ値は元のまま覚える（範囲の外の値は、欄に収めた時点で変更ありになる。これまでと同じ）
        Assert.IsTrue(binding.IsDirty)
    End Sub

    <TestMethod>
    Public Sub ChoiceBindingFallsBackToFirstAndOnlyIfChangedSkipsUntouched()
        Dim combo As New ComboBox()
        combo.Items.AddRange(New Object() {"前回", "すべて", "フォルダ"})
        Dim choices As SearchMode?() = {Nothing, SearchMode.All, SearchMode.Folders}
        Dim binding As ISettingBinding = SettingBindings.Choice(Of SearchMode?)(combo, choices, Function(s) s.Search.StartupMode, Sub(s, v) s.Search.StartupMode = v, onlyIfChanged:=True)
        Dim settings As New AppSettings()
        settings.Search.StartupMode = SearchMode.Folders
        binding.Load(settings)
        Assert.AreEqual(2, combo.SelectedIndex)
        ' 触っていなければ書かない（ほかのところで変わった値を上書きしない）
        Dim other As New AppSettings()
        other.Search.StartupMode = SearchMode.All
        binding.Apply(other)
        Assert.AreEqual(SearchMode.All, other.Search.StartupMode)
        combo.SelectedIndex = 0
        binding.Apply(other)
        Assert.IsFalse(other.Search.StartupMode.HasValue)
    End Sub

    <TestMethod>
    Public Sub TextBindingImportMarksDirtyWithoutChangingLoadedValue()
        Dim box As New TextBox()
        Dim binding As ISettingBinding = SettingBindings.Text(box, Function(s) s.General.UiFontFamily, Sub(s, v) s.General.UiFontFamily = v)
        Dim settings As New AppSettings()
        binding.Load(settings)
        Assert.IsFalse(binding.IsDirty)
        Dim imported As New AppSettings()
        imported.General.UiFontFamily = "Imported Font"
        binding.Import(imported)
        Assert.IsTrue(binding.IsDirty)
        Assert.AreEqual("Imported Font", box.Text)
    End Sub

    ''' <summary>検索のページ: 読み込んで何も触らずに適用しても、設定は変わらない。</summary>
    <TestMethod>
    Public Sub SearchPageApplyWithoutChangesLeavesSettingsUnchanged()
        Using page As New SearchSettingsPage()
            Dim settings As New AppSettings()
            settings.Search.ResultLimit = 321
            settings.Search.FuzzySearch = False
            settings.Search.StartupMode = SearchMode.Body
            Dim before As String = Text(settings)
            page.LoadFrom(settings)
            Assert.IsFalse(page.IsDirty)
            page.ApplyTo(settings)
            Assert.AreEqual(before, Text(settings))
        End Using
    End Sub

    ''' <summary>検索のページ: 1 つ変えて適用すると、その項目だけが変わる。触っていない起動時のモードは、ほかで変わっていても上書きしない。</summary>
    <TestMethod>
    Public Sub SearchPageApplyChangesOnlyTheChangedItem()
        Using page As New SearchSettingsPage()
            Dim settings As New AppSettings()
            page.LoadFrom(settings)
            page.FuzzyCheckBox.Checked = Not settings.Search.FuzzySearch
            Assert.IsTrue(page.IsDirty)
            Dim target As New AppSettings()
            target.Search.StartupMode = SearchMode.Files
            page.ApplyTo(target)
            Assert.AreEqual(Not settings.Search.FuzzySearch, target.Search.FuzzySearch)
            Assert.AreEqual(SearchMode.Files, target.Search.StartupMode)
            Assert.AreEqual(settings.Search.ResultLimit, target.Search.ResultLimit)
            Assert.AreEqual(settings.Search.UnifyKana, target.Search.UnifyKana)
        End Using
    End Sub

    <TestMethod>
    Public Sub SearchPageImportFillsControlsAndMarksDirty()
        Using page As New SearchSettingsPage()
            page.LoadFrom(New AppSettings())
            Dim imported As New AppSettings()
            imported.Search.ResultLimit = 777
            imported.Search.StartupMode = SearchMode.Markdown
            page.ImportFrom(imported)
            Assert.IsTrue(page.IsDirty)
            Dim target As New AppSettings()
            page.ApplyTo(target)
            Assert.AreEqual(777, target.Search.ResultLimit)
            Assert.AreEqual(SearchMode.Markdown, target.Search.StartupMode)
        End Using
    End Sub

    ''' <summary>プレビューのページ: 読み込んで何も触らずに適用しても、設定は変わらない。</summary>
    <TestMethod>
    Public Sub PreviewPageApplyWithoutChangesLeavesSettingsUnchanged()
        Using page As New PreviewSettingsPage()
            Dim settings As New AppSettings()
            settings.Preview.DisplayLimitKilobytes = 777
            settings.Preview.DelayMilliseconds = 150
            settings.Preview.LoadExternalImages = True
            settings.Preview.UsePreviewHandlers = False
            settings.Explorer.PreviewPosition = PreviewPosition.Bottom
            Dim before As String = Text(settings)
            page.LoadFrom(settings)
            Assert.IsFalse(page.IsDirty)
            page.ApplyTo(settings)
            Assert.AreEqual(before, Text(settings))
        End Using
    End Sub

    ''' <summary>プレビューのページ: 1 つ変えて適用すると、その項目だけが変わる。位置は触っていなければ、ほかで変わった値を上書きしない。</summary>
    <TestMethod>
    Public Sub PreviewPageApplyChangesOnlyTheChangedItem()
        Using page As New PreviewSettingsPage()
            Dim settings As New AppSettings()
            page.LoadFrom(settings)
            page.ReadmeCheckBox.Checked = Not settings.Preview.ShowFolderReadme
            Assert.IsTrue(page.IsDirty)
            Dim target As New AppSettings()
            target.Explorer.PreviewPosition = PreviewPosition.Bottom
            Dim expected As String = Text(target)
            page.ApplyTo(target)
            Assert.AreEqual(Not settings.Preview.ShowFolderReadme, target.Preview.ShowFolderReadme)
            Assert.AreEqual(PreviewPosition.Bottom, target.Explorer.PreviewPosition)
            target.Preview.ShowFolderReadme = settings.Preview.ShowFolderReadme
            Assert.AreEqual(expected, Text(target))
        End Using
    End Sub

    ''' <summary>プレビューのページ: インポートで、PC ごとの値（OS のプレビューハンドラ・残す時間）は触らない。</summary>
    <TestMethod>
    Public Sub PreviewPageImportSkipsDeviceSpecificItems()
        Using page As New PreviewSettingsPage()
            Dim settings As New AppSettings()
            page.LoadFrom(settings)
            Dim imported As New AppSettings()
            imported.Preview.DelayMilliseconds = 333
            imported.Preview.UsePreviewHandlers = Not settings.Preview.UsePreviewHandlers
            imported.Preview.KeepHandlerMinutes = settings.Preview.KeepHandlerMinutes + 1
            page.ImportFrom(imported)
            Dim target As New AppSettings()
            page.ApplyTo(target)
            Assert.AreEqual(333, target.Preview.DelayMilliseconds)
            Assert.AreEqual(settings.Preview.UsePreviewHandlers, target.Preview.UsePreviewHandlers)
            Assert.AreEqual(settings.Preview.KeepHandlerMinutes, target.Preview.KeepHandlerMinutes)
        End Using
    End Sub

End Class