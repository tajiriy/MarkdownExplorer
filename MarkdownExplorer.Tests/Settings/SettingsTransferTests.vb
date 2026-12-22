Imports MarkdownExplorer.Core.Export
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>設定のエクスポート／インポート（02 §10。07 §1 #182。M3-45）。</summary>
<TestClass>
Public Class SettingsTransferTests

    ''' <summary>読めない・設定でない（General も Indexing もない）ファイルは取り込まない。設定のファイルは読める（書き出したものを読み戻せる）。</summary>
    <TestMethod>
    Public Sub ParsesOnlySettingsFiles()
        Assert.AreEqual(SettingsImportProblem.Unreadable, SettingsTransfer.Parse("{ 壊れている").Problem)
        Assert.AreEqual(SettingsImportProblem.Unreadable, SettingsTransfer.Parse("[1, 2]").Problem)
        Assert.AreEqual(SettingsImportProblem.Unreadable, SettingsTransfer.Parse("  ").Problem)
        Assert.AreEqual(SettingsImportProblem.NotSettings, SettingsTransfer.Parse("{""Version"": 1, ""Groups"": []}").Problem, "ピンの書き出しなど")
        Dim settings As New AppSettings()
        settings.Search.ResultLimit = 3000
        Dim result As SettingsImportResult = SettingsTransfer.Parse(SettingsTransfer.Export(settings))
        Assert.AreEqual(SettingsImportProblem.None, result.Problem)
        Assert.AreEqual(3000, result.Settings.Search.ResultLimit)
        Assert.AreEqual(SettingsImportProblem.None, SettingsTransfer.Parse("{""indexing"": {}}").Problem, "大文字小文字は区別しない")
        ' 型・値の形が違うものは、読めないとして扱う（例外を外へ出さない）
        Assert.AreEqual(SettingsImportProblem.Unreadable, SettingsTransfer.Parse("{""General"": 5}").Problem)
        Assert.AreEqual(SettingsImportProblem.Unreadable, SettingsTransfer.Parse("{""General"": {""ReuseViewerWindow"": ""yes""}}").Problem)
        ' 索引の項目があるか（なければ、索引は比べない）
        Assert.IsFalse(SettingsTransfer.Parse("{""General"": {}}").HasIndexing)
        Assert.IsTrue(result.HasIndexing)
    End Sub

    ''' <summary>
    ''' 重ねるのはページに出る項目だけ。端末ごとの値（起動時のフォルダ・外部アプリ・確かめない exe・独自スタイルとスタイルのフォルダ・記録しない場所・ウィンドウ・前回のフォルダ・OS のプレビューハンドラ）と、
    ''' ページに出ない値（前回のモード・よく使うの表示・隠しファイル・初回セットアップ）と、今の設定の知らない項目は、今の値を残す。ファイルの知らない項目は取り込まない。
    ''' </summary>
    <TestMethod>
    Public Sub MergesOnlyPageItems()
        Dim current As AppSettings = SettingsSerializer.Deserialize("{""Future"": {""Keep"": 1}, ""General"": {""StartupFolder"": ""D:\\here""}}")
        current.ExternalApps.EditorPath = "C:\tools\edit.exe"
        current.Association.IgnoredExePaths.Add("C:\old\MarkdownExplorer.exe")
        current.Viewer.UserStyle = "mine"
        current.Viewer.StylesFolder = "C:\styles"
        current.Viewer.Zoom = 1.5
        current.QuickAccess.ExcludedLocations = New List(Of String) From {"D:\private"}
        current.Explorer.LastFolder = "D:\last"
        current.Explorer.PreviewPosition = PreviewPosition.Bottom
        current.Explorer.PreviewHeight = 250
        current.Explorer.ShowSidebar = False
        current.Preview.UsePreviewHandlers = True
        current.Preview.KeepHandlerMinutes = 3
        current.Preview.SheetZoomPercent = 75
        current.General.UpdateFromFolder = True
        current.General.UpdateFolder = "D:\dist"
        current.Search.LastMode = SearchMode.Files
        current.Search.LastScope = SearchScope.Subtree
        current.Indexing.SetupCompleted = True
        current.Indexing.Roots.Add(IndexRoot.Create("D:\docs", RootKind.Folder))

        Dim imported As AppSettings = SettingsSerializer.Deserialize("{""Other"": 2, ""General"": {""StartupFolder"": ""E:\\there""}}")
        imported.General.MarkdownExtensions = New List(Of String) From {".md", ".txt"}
        imported.General.ReuseViewerWindow = False
        imported.Search.ResultLimit = 5000
        imported.Search.FuzzySearch = False
        imported.Search.StartupMode = SearchMode.Markdown
        imported.Search.LastScope = SearchScope.Children
        imported.General.UiFontFamily = "BIZ UDPGothic"
        imported.General.UiFontSize = 11.0F
        imported.QuickAccess.FrequentCount = 30
        imported.Explorer.FrequentKind = Core.QuickAccess.UsageKind.Files
        imported.Explorer.RecentKind = Core.QuickAccess.UsageKind.Folders
        imported.Explorer.ExpandTreeToCurrentFolder = True
        imported.Explorer.ShowFrequentSection = False
        imported.Explorer.ShowRecentSection = False
        imported.General.CheckForUpdates = True
        imported.General.SkippedUpdateVersion = "9.9.9"
        imported.General.UpdateFromFolder = False
        imported.General.UpdateFolder = "\\attacker\share"
        imported.QuickAccess.ExcludedLocations = New List(Of String) From {"E:\secret"}
        imported.Preview.DisplayLimitKilobytes = 2048
        imported.Preview.UsePreviewHandlers = False
        imported.Preview.KeepHandlerMinutes = 45
        imported.Preview.SheetZoomPercent = 200
        imported.Viewer.Theme = ViewerTheme.Dark
        imported.Viewer.Style = MarkdownStyle.GitHub
        imported.Viewer.FontSize = 20
        imported.Viewer.UserStyle = "other"
        imported.Viewer.StylesFolder = "E:\styles"
        imported.ExternalApps.EditorPath = "E:\editor.exe"
        imported.Explorer.LastFolder = "E:\last"
        imported.Explorer.PreviewPosition = PreviewPosition.Right
        imported.Explorer.PreviewHeight = 400
        imported.Indexing.SetupCompleted = False
        imported.Indexing.Roots.Add(IndexRoot.Create("E:\work", RootKind.Folder))

        Dim merged As AppSettings = SettingsTransfer.Merge(current, imported, includeIndexing:=False)
        ' ページに出る項目は取り込む
        CollectionAssert.AreEqual({".md", ".txt"}, merged.General.MarkdownExtensions)
        Assert.IsFalse(merged.General.ReuseViewerWindow)
        Assert.AreEqual(5000, merged.Search.ResultLimit)
        Assert.IsFalse(merged.Search.FuzzySearch)
        Assert.AreEqual(SearchMode.Markdown, merged.Search.StartupMode.Value)
        Assert.AreEqual(30, merged.QuickAccess.FrequentCount)
        Assert.AreEqual(Core.QuickAccess.UsageKind.Files, merged.Explorer.FrequentKind, "よく使う・最近使ったの種類はクイックアクセスのページに出るので取り込む（M4-60）")
        Assert.AreEqual(Core.QuickAccess.UsageKind.Folders, merged.Explorer.RecentKind)
        Assert.IsTrue(merged.Explorer.ExpandTreeToCurrentFolder, "表示中のフォルダまで開くかはクイックアクセスのページに出るので取り込む（M4-161a）")
        Assert.IsFalse(merged.Explorer.ShowFrequentSection, "よく使う・最近使ったの節を出すかはクイックアクセスのページに出るので取り込む（M4-279）")
        Assert.IsFalse(merged.Explorer.ShowRecentSection)
        Assert.AreEqual(2048, merged.Preview.DisplayLimitKilobytes)
        Assert.AreEqual(ViewerTheme.Dark, merged.Viewer.Theme)
        Assert.AreEqual(MarkdownStyle.GitHub, merged.Viewer.Style)
        Assert.AreEqual(20, merged.Viewer.FontSize.Value)
        ' 端末ごとの値・ページに出ない値は今のまま
        Assert.AreEqual("D:\here", merged.General.StartupFolder)
        Assert.AreEqual("C:\tools\edit.exe", merged.ExternalApps.EditorPath)
        CollectionAssert.AreEqual({"C:\old\MarkdownExplorer.exe"}, merged.Association.IgnoredExePaths)
        Assert.AreEqual("mine", merged.Viewer.UserStyle, "独自スタイルは端末ごと（M4-73）")
        Assert.AreEqual("C:\styles", merged.Viewer.StylesFolder)
        Assert.AreEqual(1.5, merged.Viewer.Zoom)
        CollectionAssert.AreEqual({"D:\private"}, merged.QuickAccess.ExcludedLocations)
        Assert.AreEqual("D:\last", merged.Explorer.LastFolder)
        Assert.AreEqual(PreviewPosition.Bottom, merged.Explorer.PreviewPosition, "プレビューの位置は PC ごと（M4-81）")
        Assert.AreEqual(250, merged.Explorer.PreviewHeight)
        Assert.IsFalse(merged.Explorer.ShowSidebar, "サイドバーの表示はパネルの表示なので PC ごと（M4-88）")
        Assert.IsTrue(merged.Preview.UsePreviewHandlers, "OS のプレビューハンドラで表示するかは PC ごと（入っているアプリが違う。M4-131）")
        Assert.AreEqual(3, merged.Preview.KeepHandlerMinutes, "表示の後もアプリを残す時間は PC ごと（メモリが違う。M4-145）")
        Assert.AreEqual(75, merged.Preview.SheetZoomPercent, "Excel のプレビューの倍率はページに出ない（M4-249）")
        Assert.IsFalse(merged.General.CheckForUpdates, "更新の確認は端末ごと（M4-62。ユーザーが決めた）")
        Assert.IsNull(merged.General.SkippedUpdateVersion)
        Assert.IsTrue(merged.General.UpdateFromFolder, "更新の取得元は端末ごと（M4-90。他人の設定ファイルで替えさせない。今の値を残す）")
        Assert.AreEqual("D:\dist", merged.General.UpdateFolder, "配布フォルダは端末ごと（M4-90）")
        Assert.AreEqual(SearchMode.Files, merged.Search.LastMode)
        Assert.AreEqual(SearchScope.Subtree, merged.Search.LastScope, "前回の範囲はページに出ないので今のまま")
        Assert.AreEqual("BIZ UDPGothic", merged.General.UiFontFamily, "画面のフォントは取り込む（端末ごとの値ではない）")
        Assert.AreEqual(11.0F, merged.General.UiFontSize)
        Assert.IsTrue(merged.Indexing.SetupCompleted)
        ' 知らない項目: 今の設定のものは残し、ファイルのものは取り込まない
        Assert.IsTrue(merged.Unknown.ContainsKey("Future"))
        Assert.IsFalse(merged.Unknown IsNot Nothing AndAlso merged.Unknown.ContainsKey("Other"))
        ' 索引を取り込まないなら、ルートは今のまま。取り込むなら置き換える（初回セットアップの印は今のまま）
        CollectionAssert.AreEqual({"D:\docs"}, merged.Indexing.Roots.Select(Function(root) root.Path).ToArray())
        Dim withIndexing As AppSettings = SettingsTransfer.Merge(current, imported, includeIndexing:=True)
        CollectionAssert.AreEqual({"E:\work"}, withIndexing.Indexing.Roots.Select(Function(root) root.Path).ToArray())
        Assert.IsTrue(withIndexing.Indexing.SetupCompleted)
        ' current は変えない
        Assert.AreEqual(1000, current.Search.ResultLimit)
    End Sub

    ''' <summary>ペインの並べ方とペイン 2・3 のフォルダ（02 §5.1・§10。M4-170）は PC ごと。取り込まずに今の値を残す。</summary>
    <TestMethod>
    Public Sub KeepsCurrentPaneLayoutAndFolders()
        Dim current As New AppSettings()
        current.Explorer.PaneLayout = PaneLayout.ThreeStacked
        current.Explorer.PaneFolders = New List(Of String) From {"D:\two", "D:\three"}
        Dim imported As New AppSettings()
        imported.Explorer.PaneLayout = PaneLayout.TwoSideBySide
        imported.Explorer.PaneFolders = New List(Of String) From {"E:\two"}
        Dim merged As AppSettings = SettingsTransfer.Merge(current, imported, includeIndexing:=False)
        Assert.AreEqual(PaneLayout.ThreeStacked, merged.Explorer.PaneLayout)
        CollectionAssert.AreEqual({"D:\two", "D:\three"}, merged.Explorer.PaneFolders)
    End Sub

    ''' <summary>PDF 出力の設定（02 §7.6。M4-39）は、書き出しには入るが、取り込まない（ウィンドウの位置と同じく今の値を残す）。</summary>
    <TestMethod>
    Public Sub KeepsCurrentPdfExportSettings()
        Dim current As New AppSettings()
        current.PdfExport.FontSize = 12
        Dim imported As New AppSettings()
        imported.PdfExport.FontSize = 9
        imported.PdfExport.Paper = PaperKind.Letter
        StringAssert.Contains(SettingsTransfer.Export(imported), """Paper"": ""Letter""", "書き出しには入る")
        Dim merged As AppSettings = SettingsTransfer.Merge(current, imported, includeIndexing:=False)
        Assert.AreEqual(12.0, merged.PdfExport.FontSize)
        Assert.AreEqual(PaperKind.A4, merged.PdfExport.Paper)
    End Sub

    ''' <summary>
    ''' 足すルートの検査の相手（M3-45）: 今の設定にないルートと、そろえられないルート（\\?\ の形・相対パス）。同じルートの 2 つ目は除く側に入れ、今の設定に
    ''' あるルート（書き方が違っても）は検査しない。返すのは取り込む設定の中のルートそのもの。
    ''' </summary>
    <TestMethod>
    Public Sub SelectsRootsToCheck()
        Dim current As New IndexingSettings()
        current.Roots.Add(IndexRoot.Create("D:\keep", RootKind.Folder))
        Dim imported As New IndexingSettings()
        Dim keep As IndexRoot = IndexRoot.Create("d:\KEEP\", RootKind.Folder)
        Dim added As IndexRoot = IndexRoot.Create("E:\new", RootKind.Folder)
        Dim again As IndexRoot = IndexRoot.Create("e:\NEW", RootKind.Folder)
        ' 設定のファイルを手で書いたもの（Create はそろえるので、そのままの形で作る）
        Dim extended As New IndexRoot With {.Path = "\\?\F:\long"}
        Dim relative As New IndexRoot With {.Path = "relative\path"}
        imported.Roots.AddRange({keep, added, again, extended, relative})
        Dim duplicates As New List(Of IndexRoot)()
        Dim check As List(Of IndexRoot) = SettingsTransfer.RootsToCheck(current, imported, duplicates)
        Assert.AreEqual(3, check.Count)
        Assert.AreSame(added, check(0))
        Assert.AreSame(extended, check(1), "\\?\ の形は検査で拒む")
        Assert.AreSame(relative, check(2), "そろえられないものも検査で拒む")
        Assert.AreEqual(1, duplicates.Count)
        Assert.AreSame(again, duplicates(0))
    End Sub

    ''' <summary>索引の差分: 足す・外す・無効にする・ほかの設定が変わるルートと、除外ルールの変更。パスの書き方（大文字小文字・末尾の区切り）の違いは同じルート。</summary>
    <TestMethod>
    Public Sub ComparesIndexing()
        Dim current As New IndexingSettings()
        current.Roots.Add(IndexRoot.Create("D:\keep", RootKind.Folder))
        current.Roots.Add(IndexRoot.Create("D:\gone", RootKind.Folder))
        current.Roots.Add(IndexRoot.Create("D:\off", RootKind.Folder))
        current.Roots.Add(IndexRoot.Create("D:\deep", RootKind.Folder))
        Dim imported As New IndexingSettings()
        imported.Roots.Add(IndexRoot.Create("d:\KEEP\", RootKind.Folder))
        Dim off As IndexRoot = IndexRoot.Create("D:\off", RootKind.Folder)
        off.Enabled = False
        imported.Roots.Add(off)
        Dim deep As IndexRoot = IndexRoot.Create("D:\deep", RootKind.Folder)
        deep.Watch = Not current.Roots(3).Watch
        imported.Roots.Add(deep)
        imported.Roots.Add(IndexRoot.Create("E:\new", RootKind.Folder))
        Dim changes As IndexingImportChanges = SettingsTransfer.CompareIndexing(current, imported)
        CollectionAssert.AreEqual({"E:\new"}, changes.AddedRoots.ToArray())
        CollectionAssert.AreEqual({"D:\gone"}, changes.RemovedRoots.ToArray())
        CollectionAssert.AreEqual({"D:\off"}, changes.DisabledRoots.ToArray())
        CollectionAssert.AreEqual({"D:\deep"}, changes.ChangedRoots.ToArray())
        Assert.IsFalse(changes.RulesChanged)
        Assert.IsFalse(changes.IsEmpty)
        imported.Rules.Add(New ExclusionRule(ExclusionKind.Exclude, "node_modules"))
        Assert.IsTrue(SettingsTransfer.CompareIndexing(current, imported).RulesChanged)
        Assert.IsTrue(SettingsTransfer.CompareIndexing(current, current).IsEmpty)
    End Sub

End Class
