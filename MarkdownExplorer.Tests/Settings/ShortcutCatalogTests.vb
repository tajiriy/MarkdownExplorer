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
        ' 右クリックメニューは、アプリケーションキーがアプリのメニュー、Shift+F10 が OS 標準のメニュー（02 §5.5。M4-70）
        Assert.IsTrue(ShortcutCatalog.Explorer.Any(Function(entry) entry.Keys = "アプリケーションキー" AndAlso entry.Action.Contains("アプリのメニュー")))
        Assert.IsTrue(ShortcutCatalog.Explorer.Any(Function(entry) entry.Keys = "Shift+F10" AndAlso entry.Action.Contains("OS 標準")))
        ' サイドバーの表示切替（02 §4.1。ビューワのファイルパネルと同じキー。M4-88）
        Assert.IsTrue(ShortcutCatalog.Explorer.Any(Function(entry) entry.Keys = "Ctrl+B" AndAlso entry.Action.Contains("サイドバー")))
        ' フルパス照合の切替（02 §3.4。M4-192）
        Assert.IsTrue(ShortcutCatalog.Explorer.Any(Function(entry) entry.Keys = "Ctrl+Shift+L" AndAlso entry.Action.Contains("フルパス照合")))
        Assert.IsTrue(ShortcutCatalog.Viewer.Any(Function(entry) entry.Keys = "Ctrl+P" AndAlso entry.Action.Contains("クイックオープン")))
        ' 足す入力欄のキー（02 §7.7。M4-125）
        Assert.IsTrue(ShortcutCatalog.Viewer.Any(Function(entry) entry.Keys = "Enter・Shift+Enter" AndAlso entry.Action.Contains("次の入力欄")))
        Assert.IsTrue(ShortcutCatalog.Viewer.Any(Function(entry) entry.Keys = "Ctrl+Enter" AndAlso entry.Action.Contains("足す入力欄")))
        Assert.IsTrue(ShortcutCatalog.Viewer.Any(Function(entry) entry.Keys = "↑↓・Backspace" AndAlso entry.Action.Contains("隣の入力欄")))
        Assert.IsTrue(ShortcutCatalog.Viewer.Any(Function(entry) entry.Keys = "Tab・Shift+Tab" AndAlso entry.Action.Contains("隣のセル")))
        ' 表のセルの中の改行（02 §7.7。M4-229）
        Assert.IsTrue(ShortcutCatalog.Viewer.Any(Function(entry) entry.Keys = "Shift+Enter" AndAlso entry.Action.Contains("表のセル")))
        ' リンクの設定（02 §7.7。M4-231）
        Assert.IsTrue(ShortcutCatalog.Viewer.Any(Function(entry) entry.Keys = "Ctrl+K" AndAlso entry.Action.Contains("リンク")))
        ' 図の編集（02 §7.7。M4-128）
        Assert.IsTrue(ShortcutCatalog.Viewer.Any(Function(entry) entry.Keys = "ダブルクリック（図）" AndAlso entry.Action.Contains("図を編集")))
        Assert.ThrowsExactly(Of ArgumentException)(Function() New ShortcutEntry(" ", "x"))
        Assert.ThrowsExactly(Of ArgumentException)(Function() New ShortcutEntry("F1", ""))
    End Sub

End Class
