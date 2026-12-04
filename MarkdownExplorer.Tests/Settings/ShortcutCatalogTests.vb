Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>設定ウィンドウのショートカットのページの一覧（03 §5.1・§5.2。M3-42）。</summary>
<TestClass>
Public Class ShortcutCatalogTests

    ''' <summary>どちらのウィンドウにも行があり、同じウィンドウの中でキーが重ならない。03 §5 の代表的なキーが入っている。</summary>
    <TestMethod>
    Public Sub ListsShortcutsPerWindow()
        Assert.IsTrue(ShortcutCatalog.Explorer.Count >= 30)
        Assert.IsTrue(ShortcutCatalog.Viewer.Count >= 10)
        For Each list As IReadOnlyList(Of ShortcutEntry) In {ShortcutCatalog.Explorer, ShortcutCatalog.Viewer}
            Assert.AreEqual(list.Count, list.Select(Function(entry) entry.Keys).Distinct(StringComparer.Ordinal).Count(), "キーが重ならない")
            Assert.IsTrue(list.All(Function(entry) entry.Keys.Trim().Length > 0 AndAlso entry.Action.Trim().Length > 0))
        Next
        Assert.IsTrue(ShortcutCatalog.Explorer.Any(Function(entry) entry.Keys = "Ctrl+Shift+T" AndAlso entry.Action.Contains("ターミナル")))
        Assert.IsTrue(ShortcutCatalog.Viewer.Any(Function(entry) entry.Keys = "Ctrl+P" AndAlso entry.Action.Contains("クイックオープン")))
        Assert.ThrowsExactly(Of ArgumentException)(Function() New ShortcutEntry(" ", "x"))
        Assert.ThrowsExactly(Of ArgumentException)(Function() New ShortcutEntry("F1", ""))
    End Sub

End Class
