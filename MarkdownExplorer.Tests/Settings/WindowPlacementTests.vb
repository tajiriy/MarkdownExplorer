Imports System.Drawing
Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class WindowPlacementTests

    Private Shared ReadOnly Primary As New Rectangle(0, 0, 1920, 1040)
    Private Shared ReadOnly Secondary As New Rectangle(1920, 0, 2560, 1400)

    <TestMethod>
    Public Sub UsableWhenTitleBarIsOnAScreen()
        Assert.IsTrue(New WindowPlacement() With {.Left = 100, .Top = 100, .Width = 1200, .Height = 800}.IsUsable({Primary}))
        ' 2 つ目のモニターの上
        Assert.IsTrue(New WindowPlacement() With {.Left = 2000, .Top = 50, .Width = 1200, .Height = 800}.IsUsable({Primary, Secondary}))
        ' 左に少しはみ出していても、タイトルバーが十分に見えていればよい
        Assert.IsTrue(New WindowPlacement() With {.Left = -300, .Top = 10, .Width = 1200, .Height = 800}.IsUsable({Primary}))
    End Sub

    <TestMethod>
    Public Sub NotUsableWhenOffScreenOrTooSmall()
        ' 外したモニターの上にあった
        Assert.IsFalse(New WindowPlacement() With {.Left = 2000, .Top = 50, .Width = 1200, .Height = 800}.IsUsable({Primary}))
        ' タイトルバーが画面の上に出ている
        Assert.IsFalse(New WindowPlacement() With {.Left = 100, .Top = -500, .Width = 1200, .Height = 400}.IsUsable({Primary}))
        ' 小さすぎる
        Assert.IsFalse(New WindowPlacement() With {.Left = 100, .Top = 100, .Width = 50, .Height = 800}.IsUsable({Primary}))
    End Sub

    <TestMethod>
    Public Sub RoundTripsRectangle()
        Dim placement As WindowPlacement = WindowPlacement.FromRectangle(New Rectangle(10, 20, 300, 400), True)
        Assert.AreEqual(New Rectangle(10, 20, 300, 400), placement.ToRectangle())
        Assert.IsTrue(placement.Maximized)
    End Sub

    ''' <summary>ウィンドウの状態は settings.json に書いて読むと同じに戻る。使えない値は既定に戻す。</summary>
    <TestMethod>
    Public Sub ExplorerStateRoundTripsAndNormalizes()
        Dim settings As New AppSettings()
        settings.Explorer.Window = WindowPlacement.FromRectangle(New Rectangle(10, 20, 1200, 800), False)
        settings.Explorer.SidebarWidth = 250
        settings.Explorer.PreviewWidth = 400
        settings.Explorer.ColumnWidths = New List(Of Integer) From {220, 160, 120, 80}
        settings.Explorer.LastFolder = "C:\Users\me\docs"
        Dim restored As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings))
        Assert.AreEqual("C:\Users\me\docs", restored.Explorer.LastFolder)
        Assert.AreEqual(New Rectangle(10, 20, 1200, 800), restored.Explorer.Window.ToRectangle())
        Assert.AreEqual(250, restored.Explorer.SidebarWidth)
        Assert.AreEqual(400, restored.Explorer.PreviewWidth)
        CollectionAssert.AreEqual(New List(Of Integer) From {220, 160, 120, 80}, restored.Explorer.ColumnWidths)

        Dim broken As AppSettings = SettingsSerializer.Deserialize(
            "{ ""Explorer"": { ""Window"": { ""Width"": 10, ""Height"": 10 }, ""SidebarWidth"": -5, ""ColumnWidths"": [100, 0] } }")
        Assert.IsNull(broken.Explorer.Window)
        Assert.AreEqual(0, broken.Explorer.SidebarWidth)
        Assert.AreEqual(0, broken.Explorer.ColumnWidths.Count)
        Dim nulls As AppSettings = SettingsSerializer.Deserialize("{ ""Explorer"": { ""ColumnWidths"": null, ""LastFolder"": ""  "" } }")
        Assert.AreEqual(0, nulls.Explorer.ColumnWidths.Count)
        Assert.IsNull(nulls.Explorer.LastFolder)
    End Sub

End Class
