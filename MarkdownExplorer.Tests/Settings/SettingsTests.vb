Imports System.IO
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class SettingsTests

    ''' <summary>書いて読むと同じ値に戻る（M1-07 の完了条件）。</summary>
    <TestMethod>
    Public Sub RoundTripKeepsValues()
        Dim settings As New AppSettings()
        settings.General.MarkdownExtensions = New List(Of String) From {".md", ".txt"}
        settings.General.LogLevel = LogLevel.Debug
        settings.Explorer.ShowHidden = True
        settings.Search.UnifyKana = False

        Dim restored As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings))

        Assert.AreEqual(AppSettings.CurrentVersion, restored.Version)
        CollectionAssert.AreEqual(New List(Of String) From {".md", ".txt"}, restored.General.MarkdownExtensions)
        Assert.AreEqual(LogLevel.Debug, restored.General.LogLevel)
        Assert.IsTrue(restored.Explorer.ShowHidden)
        Assert.IsFalse(restored.Search.UnifyKana)
    End Sub

    ''' <summary>改行の扱い（M2-18）。既定は CommonMark 準拠（False）。書いて読み戻せる。項目がない・null の「ビューワ」は既定値になる。</summary>
    <TestMethod>
    Public Sub ViewerSettingsRoundTrip()
        Assert.IsFalse(New AppSettings().Viewer.HardLineBreaks)
        Dim settings As New AppSettings()
        settings.Viewer.HardLineBreaks = True
        Dim json As String = SettingsSerializer.Serialize(settings)
        StringAssert.Contains(json, """HardLineBreaks"": true")
        Assert.IsTrue(SettingsSerializer.Deserialize(json).Viewer.HardLineBreaks)
        Assert.IsFalse(SettingsSerializer.Deserialize("{ ""General"": {} }").Viewer.HardLineBreaks)
        Dim nullViewer As AppSettings = SettingsSerializer.Deserialize("{ ""Viewer"": null }")
        Assert.IsNotNull(nullViewer.Viewer)
        Assert.IsFalse(nullViewer.Viewer.HardLineBreaks)
        StringAssert.Contains(SettingsSerializer.Serialize(SettingsSerializer.Deserialize("{ ""Viewer"": { ""FutureOption"": ""a"" } }")), """FutureOption"": ""a""", "知らない項目は書き戻す")
        ' 独自スタイル（M4-73）。既定はなし・既定のフォルダ。書いて読み戻せる
        Assert.IsNull(New AppSettings().Viewer.UserStyle)
        Assert.IsNull(New AppSettings().Viewer.StylesFolder)
        Assert.IsNull(New AppSettings().Viewer.CustomCss)
        settings.Viewer.UserStyle = "会社用"
        settings.Viewer.StylesFolder = "D:\styles"
        Dim styles As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings))
        Assert.AreEqual("会社用", styles.Viewer.UserStyle)
        Assert.AreEqual("D:\styles", styles.Viewer.StylesFolder)
        ' フォント・文字サイズ（M2-46a）。既定は使わない
        Assert.IsNull(New AppSettings().Viewer.FontFamily)
        Assert.IsFalse(New AppSettings().Viewer.FontSize.HasValue)
        settings.Viewer.FontFamily = "BIZ UDPゴシック"
        settings.Viewer.FontSize = 18
        Dim fonts As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings))
        Assert.AreEqual("BIZ UDPゴシック", fonts.Viewer.FontFamily)
        Assert.AreEqual(18, fonts.Viewer.FontSize.Value)
    End Sub

    ''' <summary>
    ''' M4 までの独自 CSS のパスは、読むときに独自スタイルへ移して消す（02 §7.8。07 §1 の 318）。今の独自スタイルの値より優先する（古い版で選び直したもの）。
    ''' .css でない・名前に使えないものは移さずに残す。空白だけなら消す。
    ''' </summary>
    <TestMethod>
    Public Sub MovesLegacyCustomCss()
        Dim moved As AppSettings = SettingsSerializer.Deserialize("{""Viewer"": {""UserStyle"": ""old"", ""StylesFolder"": ""E:\\old"", ""CustomCss"": ""C:\\Users\\me\\.crossnote\\markdown-custom.css""}}")
        Assert.AreEqual("C:\Users\me\.crossnote", moved.Viewer.StylesFolder)
        Assert.AreEqual("markdown-custom", moved.Viewer.UserStyle)
        Assert.IsNull(moved.Viewer.CustomCss)
        Dim json As String = SettingsSerializer.Serialize(moved)
        Assert.IsFalse(json.Contains("CustomCss"), "移したら書かない")
        ' 読み直しても同じ（移し直さない）
        Dim again As AppSettings = SettingsSerializer.Deserialize(json)
        Assert.AreEqual("markdown-custom", again.Viewer.UserStyle)
        For Each legacy As String In {"C:\\styles\\a.txt", "C:\\styles\\con.css", "styles\\a.css"}
            Dim kept As AppSettings = SettingsSerializer.Deserialize("{""Viewer"": {""CustomCss"": """ & legacy & """}}")
            Assert.AreEqual(legacy.Replace("\\", "\"), kept.Viewer.CustomCss, legacy)
            Assert.IsNull(kept.Viewer.UserStyle, legacy)
            Assert.IsNull(kept.Viewer.StylesFolder, legacy)
        Next
        Assert.IsNull(SettingsSerializer.Deserialize("{""Viewer"": {""CustomCss"": ""  ""}}").Viewer.CustomCss)
    End Sub

    ''' <summary>ビューワのウィンドウの状態（M2-51）。既定は位置なし・パネルを出す・100%。書いて読み戻せる。</summary>
    <TestMethod>
    Public Sub ViewerWindowStateRoundTrip()
        Dim defaults As New AppSettings()
        Assert.IsNull(defaults.Viewer.Window)
        Assert.AreEqual(0, defaults.Viewer.FilePanelWidth)
        Assert.IsTrue(defaults.Viewer.ShowFilePanel)
        Assert.IsTrue(defaults.Viewer.ShowToc)
        Assert.AreEqual(1.0, defaults.Viewer.Zoom)
        Dim settings As New AppSettings()
        settings.Viewer.Window = WindowPlacement.FromRectangle(New Drawing.Rectangle(10, 20, 800, 600), True)
        settings.Viewer.FilePanelWidth = 180
        settings.Viewer.TocWidth = 260
        settings.Viewer.ShowFilePanel = False
        settings.Viewer.Zoom = 1.25
        Dim loaded As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings))
        Assert.AreEqual(800, loaded.Viewer.Window.Width)
        Assert.IsTrue(loaded.Viewer.Window.Maximized)
        Assert.AreEqual(180, loaded.Viewer.FilePanelWidth)
        Assert.AreEqual(260, loaded.Viewer.TocWidth)
        Assert.IsFalse(loaded.Viewer.ShowFilePanel)
        Assert.IsTrue(loaded.Viewer.ShowToc)
        Assert.AreEqual(1.25, loaded.Viewer.Zoom)
        ' 項目がない（前の版の）設定は既定
        Dim old As AppSettings = SettingsSerializer.Deserialize("{ ""Viewer"": { ""HardLineBreaks"": true } }")
        Assert.IsNull(old.Viewer.Window)
        Assert.IsTrue(old.Viewer.ShowFilePanel)
        Assert.IsTrue(old.Viewer.ShowToc)
        Assert.AreEqual(1.0, old.Viewer.Zoom)
    End Sub

    ''' <summary>外部エディタ（M2-53）。既定は空（初めて使うときに探す）。書いて読み戻せる。区分が null なら既定。</summary>
    <TestMethod>
    Public Sub ExternalEditorSettingsRoundTrip()
        Assert.IsNull(New AppSettings().ExternalApps.EditorPath)
        Dim settings As New AppSettings()
        settings.ExternalApps.EditorPath = "C:\Code\Code.exe"
        settings.ExternalApps.EditorArguments = MarkdownExplorer.Core.FileSystem.ExternalEditor.VsCodeArguments
        Dim loaded As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings))
        Assert.AreEqual("C:\Code\Code.exe", loaded.ExternalApps.EditorPath)
        Assert.AreEqual(MarkdownExplorer.Core.FileSystem.ExternalEditor.VsCodeArguments, loaded.ExternalApps.EditorArguments)
        Dim nullSection As AppSettings = SettingsSerializer.Deserialize("{ ""ExternalApps"": null }")
        Assert.IsNotNull(nullSection.ExternalApps)
        Assert.IsNull(nullSection.ExternalApps.EditorPath)
    End Sub

    ''' <summary>ターミナルの設定（M3-21）。既定は空（既定のターミナルを探す）。書いて読み戻せる。</summary>
    <TestMethod>
    Public Sub TerminalSettingsRoundTrip()
        Assert.IsNull(New AppSettings().ExternalApps.TerminalPath)
        Assert.IsNull(New AppSettings().ExternalApps.TerminalArguments)
        Dim settings As New AppSettings()
        settings.ExternalApps.TerminalPath = "C:\Tools\term.exe"
        settings.ExternalApps.TerminalArguments = "--cwd ""{path}"""
        Dim loaded As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings))
        Assert.AreEqual("C:\Tools\term.exe", loaded.ExternalApps.TerminalPath)
        Assert.AreEqual("--cwd ""{path}""", loaded.ExternalApps.TerminalArguments)
    End Sub

    ''' <summary>あいまい検索（02 §3.6。M3-31）。既定は使う。書いて読み戻せる。項目がなければ既定。</summary>
    <TestMethod>
    Public Sub FuzzySearchRoundTrip()
        Assert.IsTrue(New AppSettings().Search.FuzzySearch)
        Dim settings As New AppSettings()
        settings.Search.FuzzySearch = False
        Assert.IsFalse(SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings)).Search.FuzzySearch)
        Assert.IsTrue(SettingsSerializer.Deserialize("{""Search"": {""UnifyKana"": true}}").Search.FuzzySearch, "項目がなければ既定")
    End Sub

    ''' <summary>
    ''' クイックアクセスの設定（02 §10。M3-36）: 既定はよく使う 15 件・最近使った 20 件・半減期 14 日。書いて読み戻せ、範囲の外の値は範囲に収める
    ''' （件数は 5〜50、半減期は 1〜90 日）。項目がない・null なら既定値。
    ''' </summary>
    <TestMethod>
    Public Sub QuickAccessRoundTrip()
        Dim settings As New AppSettings()
        Assert.AreEqual(15, settings.QuickAccess.FrequentCount)
        Assert.AreEqual(20, settings.QuickAccess.RecentCount)
        Assert.AreEqual(14, settings.QuickAccess.HalfLifeDays)
        Assert.AreEqual(TimeSpan.FromDays(14), settings.QuickAccess.HalfLife)
        settings.QuickAccess.FrequentCount = 30
        settings.QuickAccess.RecentCount = 5
        settings.QuickAccess.HalfLifeDays = 90
        Dim loaded As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings))
        Assert.AreEqual(30, loaded.QuickAccess.FrequentCount)
        Assert.AreEqual(5, loaded.QuickAccess.RecentCount)
        Assert.AreEqual(90, loaded.QuickAccess.HalfLifeDays)
        Dim outside As AppSettings = SettingsSerializer.Deserialize("{""QuickAccess"": {""FrequentCount"": 0, ""RecentCount"": 999, ""HalfLifeDays"": -3}}")
        Assert.AreEqual(5, outside.QuickAccess.FrequentCount, "範囲に収める")
        Assert.AreEqual(50, outside.QuickAccess.RecentCount)
        Assert.AreEqual(1, outside.QuickAccess.HalfLifeDays)
        Assert.AreEqual(90, SettingsSerializer.Deserialize("{""QuickAccess"": {""HalfLifeDays"": 365}}").QuickAccess.HalfLifeDays)
        Assert.AreEqual(15, SettingsSerializer.Deserialize("{""QuickAccess"": null}").QuickAccess.FrequentCount, "null なら既定値")
        Assert.AreEqual(20, SettingsSerializer.Deserialize("{}").QuickAccess.RecentCount)
    End Sub

    ''' <summary>
    ''' プレビューの設定（02 §6.1・§10。M3-38）: 表示の上限は既定 1,024 KB（256〜10,240）、待ち時間は既定 150 ミリ秒（0〜1,000）。書いて読み戻せ、範囲の外の値は
    ''' 範囲に収める。
    ''' </summary>
    <TestMethod>
    Public Sub PreviewLimitsRoundTrip()
        Dim settings As New AppSettings()
        Assert.AreEqual(1024, settings.Preview.DisplayLimitKilobytes)
        Assert.AreEqual(1024L * 1024, settings.Preview.DisplayLimitBytes)
        Assert.AreEqual(150, settings.Preview.DelayMilliseconds)
        Assert.AreEqual(TimeSpan.FromMilliseconds(150), settings.Preview.Delay)
        settings.Preview.DisplayLimitKilobytes = 2048
        settings.Preview.DelayMilliseconds = 0
        Dim loaded As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings))
        Assert.AreEqual(2048, loaded.Preview.DisplayLimitKilobytes)
        Assert.AreEqual(0, loaded.Preview.DelayMilliseconds)
        Dim outside As AppSettings = SettingsSerializer.Deserialize("{""Preview"": {""DisplayLimitKilobytes"": 1, ""DelayMilliseconds"": 99999}}")
        Assert.AreEqual(256, outside.Preview.DisplayLimitKilobytes, "範囲に収める")
        Assert.AreEqual(1000, outside.Preview.DelayMilliseconds)
        Assert.AreEqual(10240, SettingsSerializer.Deserialize("{""Preview"": {""DisplayLimitKilobytes"": 99999}}").Preview.DisplayLimitKilobytes)
        Assert.AreEqual(0, SettingsSerializer.Deserialize("{""Preview"": {""DelayMilliseconds"": -5}}").Preview.DelayMilliseconds)
    End Sub

    ''' <summary>
    ''' 設定の画面に入力した拡張子の並び（M3-38）: 空白・「,」「;」「、」で区切り、小文字・先頭に「.」にそろえ、重複を除く。拡張子にできない語は分けて返す。
    ''' </summary>
    <TestMethod>
    Public Sub ParsesExtensionList()
        Dim invalid As New List(Of String)()
        CollectionAssert.AreEqual({".txt", ".log", ".csv", ".json"}, ExtensionLists.Parse(" .TXT log,csv;.txt、json" & vbCrLf, invalid))
        Assert.AreEqual(0, invalid.Count)
        CollectionAssert.AreEqual({".md"}, ExtensionLists.Parse("tar.gz . md a*b c/d", invalid))
        CollectionAssert.AreEqual({"tar.gz", ".", "a*b", "c/d"}, invalid)
        Assert.AreEqual(0, ExtensionLists.Parse("  ", New List(Of String)()).Count)
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() ExtensionLists.Parse("x", Nothing))
    End Sub

    ''' <summary>
    ''' 起動時のフォルダ（02 §10。M3-41）: 既定は前回のフォルダ（StartupFolder は Nothing）。固定のフォルダがあればそれを開く。空・空白は前回のフォルダ。
    ''' 設定の画面の入力は、前後の空白と引用符を除き、末尾の区切りを除いた形にそろえ、絶対パスでない・\\?\ の形は使えない。
    ''' </summary>
    <TestMethod>
    Public Sub StartupFolderRoundTrip()
        Dim settings As New AppSettings()
        Assert.IsNull(settings.General.StartupFolder)
        Assert.IsNull(settings.InitialFolder)
        settings.Explorer.LastFolder = "D:\last"
        Assert.AreEqual("D:\last", settings.InitialFolder, "前回のフォルダ")
        settings.General.StartupFolder = "D:\fixed"
        Assert.AreEqual("D:\fixed", settings.InitialFolder, "固定のフォルダ")
        Dim loaded As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings))
        Assert.AreEqual("D:\fixed", loaded.General.StartupFolder)
        Assert.IsNull(SettingsSerializer.Deserialize("{""General"": {""StartupFolder"": ""  ""}}").General.StartupFolder, "空白は前回のフォルダ")
        Assert.AreEqual("", GeneralSettings.NormalizeStartupFolder(" "))
        Assert.AreEqual("D:\work", GeneralSettings.NormalizeStartupFolder(" ""D:\work\"" "))
        Assert.AreEqual("C:\", GeneralSettings.NormalizeStartupFolder("C:"))
        Assert.AreEqual("\\server\share\docs", GeneralSettings.NormalizeStartupFolder("\\server\share\docs\"))
        Assert.IsNull(GeneralSettings.NormalizeStartupFolder("work"))
        Assert.IsNull(GeneralSettings.NormalizeStartupFolder("\\?\D:\work"))
    End Sub

    ''' <summary>記録しない場所（02 §4.5。M3-37）: 既定は空。書いて読み戻せ、null は空のリストに、空の要素は除く。</summary>
    <TestMethod>
    Public Sub ExcludedLocationsRoundTrip()
        Dim settings As New AppSettings()
        Assert.AreEqual(0, settings.QuickAccess.ExcludedLocations.Count)
        settings.QuickAccess.ExcludedLocations = New List(Of String) From {"D:\private", "\\nas\share\x"}
        CollectionAssert.AreEqual({"D:\private", "\\nas\share\x"}, SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings)).QuickAccess.ExcludedLocations)
        Assert.AreEqual(0, SettingsSerializer.Deserialize("{""QuickAccess"": {""ExcludedLocations"": null}}").QuickAccess.ExcludedLocations.Count, "null は空")
        CollectionAssert.AreEqual({"D:\a"}, SettingsSerializer.Deserialize("{""QuickAccess"": {""ExcludedLocations"": [""D:\\a"", """", null, ""  ""]}}").QuickAccess.ExcludedLocations, "空の要素は除く")
    End Sub

    ''' <summary>
    ''' 起動時のモード（02 §3.2。M3-35）: 既定は前回のモード（Nothing）。固定のモードは名前で書いて読み戻せ、新しく開くウィンドウのモード（InitialMode）になる。
    ''' 知らない名前は前回のモード。最大表示件数（02 §10）: 既定 1,000 件、100〜10,000 に収める。
    ''' </summary>
    <TestMethod>
    Public Sub StartupModeAndResultLimitRoundTrip()
        Dim settings As New AppSettings()
        Assert.IsFalse(settings.Search.StartupMode.HasValue)
        settings.Search.LastMode = MarkdownExplorer.Core.Search.SearchMode.Files
        Assert.AreEqual(MarkdownExplorer.Core.Search.SearchMode.Files, settings.Search.InitialMode, "前回のモード")
        settings.Search.StartupMode = MarkdownExplorer.Core.Search.SearchMode.Markdown
        Assert.AreEqual(MarkdownExplorer.Core.Search.SearchMode.Markdown, settings.Search.InitialMode, "固定のモード")
        Dim loaded As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings))
        Assert.AreEqual(MarkdownExplorer.Core.Search.SearchMode.Markdown, loaded.Search.StartupMode.Value)
        Assert.IsFalse(SettingsSerializer.Deserialize("{""Search"": {""StartupMode"": ""Future""}}").Search.StartupMode.HasValue, "知らない名前は前回のモード")
        Assert.AreEqual(1000, New AppSettings().Search.ResultLimit)
        settings.Search.ResultLimit = 5000
        Assert.AreEqual(5000, SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings)).Search.ResultLimit)
        Assert.AreEqual(100, SettingsSerializer.Deserialize("{""Search"": {""ResultLimit"": 3}}").Search.ResultLimit, "範囲に収める")
        Assert.AreEqual(10000, SettingsSerializer.Deserialize("{""Search"": {""ResultLimit"": 99999}}").Search.ResultLimit)
    End Sub

    ''' <summary>プレビューペインの表示（M2-29a）。既定は出す。書いて読み戻せる。項目がなければ既定。</summary>
    <TestMethod>
    Public Sub ShowPreviewRoundTrip()
        Assert.IsTrue(New AppSettings().Explorer.ShowPreview)
        Dim settings As New AppSettings()
        settings.Explorer.ShowPreview = False
        Assert.IsFalse(SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings)).Explorer.ShowPreview)
        Assert.IsTrue(SettingsSerializer.Deserialize("{ ""Explorer"": { ""PreviewWidth"": 300 } }").Explorer.ShowPreview)
    End Sub

    ''' <summary>サイドバーのツリーを表示中のフォルダまで開くか（02 §4.1。M4-161a）。既定は開かない。書いて読み戻せる。項目がなければ（前の版の設定）開かない。</summary>
    <TestMethod>
    Public Sub ExpandTreeToCurrentFolderRoundTrip()
        Assert.IsFalse(New AppSettings().Explorer.ExpandTreeToCurrentFolder)
        Dim settings As New AppSettings()
        settings.Explorer.ExpandTreeToCurrentFolder = True
        Dim json As String = SettingsSerializer.Serialize(settings)
        StringAssert.Contains(json, """ExpandTreeToCurrentFolder"": true")
        Assert.IsTrue(SettingsSerializer.Deserialize(json).Explorer.ExpandTreeToCurrentFolder)
        Assert.IsFalse(SettingsSerializer.Deserialize("{ ""Explorer"": { ""ShowHidden"": true } }").Explorer.ExpandTreeToCurrentFolder)
    End Sub

    ''' <summary>
    ''' サイドバーに「よく使う」「最近使った」の節を出すか（02 §4.1・§10。M4-279）。既定は出す。それぞれ書いて読み戻せる。項目がなければ（前の版の設定）出す。
    ''' </summary>
    <TestMethod>
    Public Sub UsageSectionsVisibilityRoundTrip()
        Dim defaults As New AppSettings()
        Assert.IsTrue(defaults.Explorer.ShowFrequentSection)
        Assert.IsTrue(defaults.Explorer.ShowRecentSection)
        Dim settings As New AppSettings()
        settings.Explorer.ShowFrequentSection = False
        Dim json As String = SettingsSerializer.Serialize(settings)
        StringAssert.Contains(json, """ShowFrequentSection"": false")
        Dim restored As AppSettings = SettingsSerializer.Deserialize(json)
        Assert.IsFalse(restored.Explorer.ShowFrequentSection)
        Assert.IsTrue(restored.Explorer.ShowRecentSection, "片方だけを隠せる")
        settings.Explorer.ShowFrequentSection = True
        settings.Explorer.ShowRecentSection = False
        restored = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings))
        Assert.IsTrue(restored.Explorer.ShowFrequentSection)
        Assert.IsFalse(restored.Explorer.ShowRecentSection)
        Dim older As AppSettings = SettingsSerializer.Deserialize("{ ""Explorer"": { ""ShowHidden"": true } }")
        Assert.IsTrue(older.Explorer.ShowFrequentSection)
        Assert.IsTrue(older.Explorer.ShowRecentSection)
    End Sub

    ''' <summary>サイドバーの表示（02 §4.1。M4-88）。既定は出す。書いて読み戻せる。項目がなければ（前の版の設定）出す。</summary>
    <TestMethod>
    Public Sub ShowSidebarRoundTrip()
        Assert.IsTrue(New AppSettings().Explorer.ShowSidebar)
        Dim settings As New AppSettings()
        settings.Explorer.ShowSidebar = False
        Dim json As String = SettingsSerializer.Serialize(settings)
        StringAssert.Contains(json, """ShowSidebar"": false")
        Assert.IsFalse(SettingsSerializer.Deserialize(json).Explorer.ShowSidebar)
        Assert.IsTrue(SettingsSerializer.Deserialize("{ ""Explorer"": { ""SidebarWidth"": 300 } }").Explorer.ShowSidebar)
    End Sub

    ''' <summary>
    ''' プレビューの位置（02 §6.1。M4-81）。既定は右。名前で書いて読み戻せる。大文字小文字は区別しない。知らない名前は右として扱い、名前はそのまま書き戻す。
    ''' </summary>
    <TestMethod>
    Public Sub PreviewPositionRoundTripsAndToleratesUnknownNames()
        Dim settings As New AppSettings()
        Assert.AreEqual(PreviewPosition.Right, settings.Explorer.PreviewPosition)
        Assert.IsFalse(SettingsSerializer.Serialize(settings).Contains("PreviewPosition"), "既定のままなら書かない")
        settings.Explorer.PreviewPosition = PreviewPosition.Bottom
        Dim json As String = SettingsSerializer.Serialize(settings)
        StringAssert.Contains(json, """PreviewPosition"": ""Bottom""")
        Assert.AreEqual(PreviewPosition.Bottom, SettingsSerializer.Deserialize(json).Explorer.PreviewPosition)
        Assert.AreEqual(PreviewPosition.Bottom, SettingsSerializer.Deserialize("{ ""Explorer"": { ""PreviewPosition"": "" bottom "" } }").Explorer.PreviewPosition,
                        "大文字小文字と前後の空白は区別しない")
        Dim unknown As AppSettings = SettingsSerializer.Deserialize("{ ""Explorer"": { ""PreviewPosition"": ""Left"" } }")
        Assert.AreEqual(PreviewPosition.Right, unknown.Explorer.PreviewPosition)
        StringAssert.Contains(SettingsSerializer.Serialize(unknown), """PreviewPosition"": ""Left""", "知らない名前は書き戻す")
        Assert.AreEqual(PreviewPosition.Right, SettingsSerializer.Deserialize("{ ""Explorer"": { ""PreviewPosition"": null } }").Explorer.PreviewPosition)
    End Sub

    ''' <summary>
    ''' ペインの並べ方（02 §5.1。M4-170）。既定は 1 つで、書かない。名前で書いて読み戻せる。知らない名前は 1 つとして扱い、名前はそのまま書き戻す。
    ''' </summary>
    <TestMethod>
    Public Sub PaneLayoutRoundTripsAndToleratesUnknownNames()
        Dim settings As New AppSettings()
        Assert.AreEqual(PaneLayout.One, settings.Explorer.PaneLayout)
        Assert.IsFalse(SettingsSerializer.Serialize(settings).Contains("""PaneLayout"""), "既定のままなら書かない")
        settings.Explorer.PaneLayout = PaneLayout.ThreeStacked
        Dim json As String = SettingsSerializer.Serialize(settings)
        StringAssert.Contains(json, """PaneLayout"": ""ThreeStacked""")
        Assert.AreEqual(PaneLayout.ThreeStacked, SettingsSerializer.Deserialize(json).Explorer.PaneLayout)
        Dim unknown As AppSettings = SettingsSerializer.Deserialize("{ ""Explorer"": { ""PaneLayout"": ""FourGrid"" } }")
        Assert.AreEqual(PaneLayout.One, unknown.Explorer.PaneLayout)
        StringAssert.Contains(SettingsSerializer.Serialize(unknown), """PaneLayout"": ""FourGrid""", "知らない名前は書き戻す")
        settings.Explorer.PaneLayout = PaneLayout.One
        Assert.IsFalse(SettingsSerializer.Serialize(settings).Contains("""PaneLayout"""), "1 つに戻したら書かない")
    End Sub

    ''' <summary>ペイン 2・3 のフォルダ（M4-170）。書いて読み戻せる。3 つ目より後は捨て、空は「なし」、null の一覧は空にする。</summary>
    <TestMethod>
    Public Sub PaneFoldersRoundTripAndNormalize()
        Dim settings As New AppSettings()
        Assert.AreEqual(0, settings.Explorer.PaneFolders.Count)
        settings.Explorer.PaneFolders = New List(Of String) From {"D:\a", Nothing}
        Dim loaded As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings))
        CollectionAssert.AreEqual(New String() {"D:\a", Nothing}, loaded.Explorer.PaneFolders)
        Dim odd As AppSettings = SettingsSerializer.Deserialize("{ ""Explorer"": { ""PaneFolders"": [ "" "", ""C:\\b"", ""C:\\c"" ] } }")
        CollectionAssert.AreEqual(New String() {Nothing, "C:\b"}, odd.Explorer.PaneFolders)
        Assert.AreEqual(0, SettingsSerializer.Deserialize("{ ""Explorer"": { ""PaneFolders"": null } }").Explorer.PaneFolders.Count)
    End Sub

    ''' <summary>プレビューを下に出したときの高さ（M4-81）。既定は 0（領域の半分）。書いて読み戻せる。右の幅とは別。負の値は 0 に戻す。</summary>
    <TestMethod>
    Public Sub PreviewHeightRoundTripsAndRejectsNegative()
        Dim settings As New AppSettings()
        Assert.AreEqual(0, settings.Explorer.PreviewHeight)
        settings.Explorer.PreviewHeight = 280
        settings.Explorer.PreviewWidth = 360
        Dim loaded As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings))
        Assert.AreEqual(280, loaded.Explorer.PreviewHeight)
        Assert.AreEqual(360, loaded.Explorer.PreviewWidth)
        Assert.AreEqual(0, SettingsSerializer.Deserialize("{ ""Explorer"": { ""PreviewHeight"": -5 } }").Explorer.PreviewHeight)
    End Sub

    ''' <summary>関連付けの「今後確認しない」exe（M2-61）。既定は空。書いて読み戻せる。空の要素と重複は除く。区分が null なら既定。</summary>
    <TestMethod>
    Public Sub AssociationSettingsRoundTrip()
        Assert.AreEqual(0, New AppSettings().Association.IgnoredExePaths.Count)
        Dim settings As New AppSettings()
        settings.Association.IgnoredExePaths.Add("C:\Dev\MarkdownExplorer.exe")
        Dim loaded As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings))
        CollectionAssert.AreEqual({"C:\Dev\MarkdownExplorer.exe"}, loaded.Association.IgnoredExePaths.ToArray())
        Dim messy As AppSettings = SettingsSerializer.Deserialize("{ ""Association"": { ""IgnoredExePaths"": [ ""C:\\A\\ME.exe"", """", null, ""c:\\a\\me.exe"", "" C:\\B\\ME.exe "" ] } }")
        CollectionAssert.AreEqual({"C:\A\ME.exe", "C:\B\ME.exe"}, messy.Association.IgnoredExePaths.ToArray())
        Dim nullSection As AppSettings = SettingsSerializer.Deserialize("{ ""Association"": null }")
        Assert.IsNotNull(nullSection.Association)
        Assert.AreEqual(0, nullSection.Association.IgnoredExePaths.Count)
    End Sub

    ''' <summary>ビューワのウィンドウの使い回し（M2-50a）。既定は使い回す。書いて読み戻せる。項目がなければ既定。</summary>
    <TestMethod>
    Public Sub ReuseViewerWindowRoundTrip()
        Assert.IsTrue(New AppSettings().General.ReuseViewerWindow)
        Dim settings As New AppSettings()
        settings.General.ReuseViewerWindow = False
        Assert.IsFalse(SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings)).General.ReuseViewerWindow)
        Assert.IsTrue(SettingsSerializer.Deserialize("{ ""General"": { ""LogLevel"": ""Info"" } }").General.ReuseViewerWindow)
    End Sub

    ''' <summary>外部の画像の読み込み（M2-28。05 §3 の Q8）。既定はビューワでは読み込み、プレビューでは読み込まない。書いて読み戻せる。</summary>
    <TestMethod>
    Public Sub ExternalImageSettingsRoundTrip()
        Dim settings As New AppSettings()
        Assert.IsTrue(settings.Viewer.LoadExternalImages)
        Assert.IsFalse(settings.Preview.LoadExternalImages)
        settings.Viewer.LoadExternalImages = False
        settings.Preview.LoadExternalImages = True
        Dim loaded As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings))
        Assert.IsFalse(loaded.Viewer.LoadExternalImages)
        Assert.IsTrue(loaded.Preview.LoadExternalImages)
        ' 項目がない・区分が null のときは既定
        Dim old As AppSettings = SettingsSerializer.Deserialize("{ ""Viewer"": { ""HardLineBreaks"": true }, ""Preview"": null }")
        Assert.IsTrue(old.Viewer.LoadExternalImages)
        Assert.IsNotNull(old.Preview)
        Assert.IsFalse(old.Preview.LoadExternalImages)
        StringAssert.Contains(SettingsSerializer.Serialize(SettingsSerializer.Deserialize("{ ""Preview"": { ""Delay"": 150 } }")), """Delay"": 150", "知らない項目は書き戻す")
    End Sub

    ''' <summary>本文の配色（M2-20）。既定は OS の設定に従う。名前で書いて読み戻す。知らない名前は OS の設定に従うとして扱い、名前はそのまま書き戻す。</summary>
    <TestMethod>
    Public Sub ViewerThemeRoundTripsAndToleratesUnknownNames()
        Dim settings As New AppSettings()
        Assert.AreEqual(ViewerTheme.System, settings.Viewer.Theme)
        settings.Viewer.Theme = ViewerTheme.Dark
        Dim json As String = SettingsSerializer.Serialize(settings)
        StringAssert.Contains(json, """Theme"": ""Dark""")
        Assert.AreEqual(ViewerTheme.Dark, SettingsSerializer.Deserialize(json).Viewer.Theme)
        Assert.AreEqual(ViewerTheme.Light, SettingsSerializer.Deserialize("{ ""Viewer"": { ""Theme"": "" light "" } }").Viewer.Theme, "大文字小文字・前後の空白は区別しない")
        Dim unknown As AppSettings = SettingsSerializer.Deserialize("{ ""Viewer"": { ""Theme"": ""Sepia"" } }")
        Assert.AreEqual(ViewerTheme.System, unknown.Viewer.Theme)
        StringAssert.Contains(SettingsSerializer.Serialize(unknown), """Theme"": ""Sepia""", "知らない名前は書き戻す")
        Assert.AreEqual(ViewerTheme.System, SettingsSerializer.Deserialize("{ ""Viewer"": { ""Theme"": ""2"" } }").Viewer.Theme, "数は名前として扱わない")
    End Sub

    ''' <summary>本文のスタイル（M4-14）。既定は読みやすさ重視。名前で書いて読み戻す。知らない名前は読みやすさ重視として扱い、名前はそのまま書き戻す。</summary>
    <TestMethod>
    Public Sub MarkdownStyleRoundTripsAndToleratesUnknownNames()
        Dim settings As New AppSettings()
        Assert.AreEqual(MarkdownStyle.Readable, settings.Viewer.Style)
        StringAssert.DoesNotMatch(SettingsSerializer.Serialize(settings), New Text.RegularExpressions.Regex("""Style"""), "既定のままなら書かない")
        settings.Viewer.Style = MarkdownStyle.GitHub
        Dim json As String = SettingsSerializer.Serialize(settings)
        StringAssert.Contains(json, """Style"": ""GitHub""")
        Assert.AreEqual(MarkdownStyle.GitHub, SettingsSerializer.Deserialize(json).Viewer.Style)
        Assert.AreEqual(MarkdownStyle.GitHub, SettingsSerializer.Deserialize("{ ""Viewer"": { ""Style"": "" github "" } }").Viewer.Style, "大文字小文字・前後の空白は区別しない")
        Dim unknown As AppSettings = SettingsSerializer.Deserialize("{ ""Viewer"": { ""Style"": ""Novel"" } }")
        Assert.AreEqual(MarkdownStyle.Readable, unknown.Viewer.Style)
        StringAssert.Contains(SettingsSerializer.Serialize(unknown), """Style"": ""Novel""", "知らない名前は書き戻す")
        Assert.AreEqual(MarkdownStyle.Readable, SettingsSerializer.Deserialize("{ ""Viewer"": { ""Style"": ""1"" } }").Viewer.Style, "数は名前として扱わない")
    End Sub

    ''' <summary>最後に使った検索モード（M1-84b）。既定は「すべて」。名前で書いて読み戻す。知らない名前は「すべて」として扱い、名前はそのまま書き戻す。</summary>
    <TestMethod>
    Public Sub LastSearchModeRoundTripsAndToleratesUnknownNames()
        Dim settings As New AppSettings()
        Assert.AreEqual(Core.Search.SearchMode.All, settings.Search.LastMode)
        settings.Search.LastMode = Core.Search.SearchMode.Markdown
        Dim json As String = SettingsSerializer.Serialize(settings)
        StringAssert.Contains(json, """LastMode"": ""Markdown""")
        Assert.AreEqual(Core.Search.SearchMode.Markdown, SettingsSerializer.Deserialize(json).Search.LastMode)
        Assert.AreEqual(Core.Search.SearchMode.Folders, SettingsSerializer.Deserialize("{ ""Search"": { ""LastMode"": ""folders"" } }").Search.LastMode, "大文字小文字は区別しない")
        Dim unknown As AppSettings = SettingsSerializer.Deserialize("{ ""Search"": { ""LastMode"": ""Content"" } }")
        Assert.AreEqual(Core.Search.SearchMode.All, unknown.Search.LastMode)
        StringAssert.Contains(SettingsSerializer.Serialize(unknown), """LastMode"": ""Content""", "知らない名前は書き戻す")
        Assert.AreEqual(Core.Search.SearchMode.All, SettingsSerializer.Deserialize("{ ""Search"": { ""LastMode"": ""2"" } }").Search.LastMode, "数は名前として扱わない")
    End Sub

    ''' <summary>画面のフォント（M4-12）。既定は Meiryo UI の 9pt。空の名前は既定、大きさは 8〜12 に収める。名前は一覧にないものも残す。</summary>
    <TestMethod>
    Public Sub UiFontDefaultsAndNormalizes()
        Dim settings As New AppSettings()
        Assert.AreEqual("Meiryo UI", settings.General.UiFontFamily)
        Assert.AreEqual(9.0F, settings.General.UiFontSize)
        Dim blank As AppSettings = SettingsSerializer.Deserialize("{ ""General"": { ""UiFontFamily"": ""  "", ""UiFontSize"": 30 } }")
        Assert.AreEqual("Meiryo UI", blank.General.UiFontFamily)
        Assert.AreEqual(12.0F, blank.General.UiFontSize)
        Assert.AreEqual(8.0F, SettingsSerializer.Deserialize("{ ""General"": { ""UiFontSize"": 5 } }").General.UiFontSize)
        settings.General.UiFontFamily = " ないフォント "
        settings.General.UiFontSize = 10.5F
        Dim restored As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings))
        Assert.AreEqual("ないフォント", restored.General.UiFontFamily, "一覧にない名前も残す（表示のときに既定に落とす）")
        Assert.AreEqual(10.5F, restored.General.UiFontSize)
    End Sub

    ''' <summary>最後に選んだ検索の範囲（M4-03）。既定は「全体」。名前で書いて読み戻す。知らない名前は「全体」として扱い、名前はそのまま書き戻す。</summary>
    <TestMethod>
    Public Sub LastSearchScopeRoundTripsAndToleratesUnknownNames()
        Dim settings As New AppSettings()
        Assert.AreEqual(Core.Search.SearchScope.All, settings.Search.LastScope)
        settings.Search.LastScope = Core.Search.SearchScope.Children
        Dim json As String = SettingsSerializer.Serialize(settings)
        StringAssert.Contains(json, """LastScope"": ""Children""")
        Assert.AreEqual(Core.Search.SearchScope.Children, SettingsSerializer.Deserialize(json).Search.LastScope)
        Assert.AreEqual(Core.Search.SearchScope.Subtree, SettingsSerializer.Deserialize("{ ""Search"": { ""LastScope"": ""subtree"" } }").Search.LastScope, "大文字小文字は区別しない")
        Dim unknown As AppSettings = SettingsSerializer.Deserialize("{ ""Search"": { ""LastScope"": ""Drive"" } }")
        Assert.AreEqual(Core.Search.SearchScope.All, unknown.Search.LastScope)
        StringAssert.Contains(SettingsSerializer.Serialize(unknown), """LastScope"": ""Drive""", "知らない名前は書き戻す")
        Assert.AreEqual(Core.Search.SearchScope.All, SettingsSerializer.Deserialize("{ ""Search"": { ""LastScope"": ""2"" } }").Search.LastScope, "数は名前として扱わない")
    End Sub

    ''' <summary>サイドバーの「よく使う」の種類（M1-96）。既定は「すべて」。名前で書いて読み戻す。知らない名前は「すべて」として扱い、名前はそのまま書き戻す。</summary>
    <TestMethod>
    Public Sub FrequentKindRoundTripsAndToleratesUnknownNames()
        Dim settings As New AppSettings()
        Assert.AreEqual(Core.QuickAccess.UsageKind.All, settings.Explorer.FrequentKind)
        settings.Explorer.FrequentKind = Core.QuickAccess.UsageKind.Folders
        Dim json As String = SettingsSerializer.Serialize(settings)
        StringAssert.Contains(json, """FrequentKind"": ""Folders""")
        Assert.AreEqual(Core.QuickAccess.UsageKind.Folders, SettingsSerializer.Deserialize(json).Explorer.FrequentKind)
        Dim unknown As AppSettings = SettingsSerializer.Deserialize("{ ""Explorer"": { ""FrequentKind"": ""Markdown"" } }")
        Assert.AreEqual(Core.QuickAccess.UsageKind.All, unknown.Explorer.FrequentKind)
        StringAssert.Contains(SettingsSerializer.Serialize(unknown), """FrequentKind"": ""Markdown""", "知らない名前は書き戻す")
    End Sub

    ''' <summary>更新の確認（02 §11。M4-62）: 既定は OFF。飛ばした版は前後の空白を除き、空なら Nothing。読み書きで戻る。</summary>
    <TestMethod>
    Public Sub UpdateSettingsDefaultOffAndRoundTrip()
        Dim settings As New AppSettings()
        Assert.IsFalse(settings.General.CheckForUpdates)
        Assert.IsNull(settings.General.SkippedUpdateVersion)
        settings.General.CheckForUpdates = True
        settings.General.SkippedUpdateVersion = " 0.9.1 "
        settings.General.Normalize()
        Assert.AreEqual("0.9.1", settings.General.SkippedUpdateVersion)
        Dim restored As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings))
        Assert.IsTrue(restored.General.CheckForUpdates)
        Assert.AreEqual("0.9.1", restored.General.SkippedUpdateVersion)
        settings.General.SkippedUpdateVersion = "  "
        settings.General.Normalize()
        Assert.IsNull(settings.General.SkippedUpdateVersion)
    End Sub

    ''' <summary>
    ''' 更新の取得元と配布フォルダ（02 §11.5。M4-90）: 既定は GitHub で配布フォルダなし。読み書きで戻る。空白だけの配布フォルダは Nothing、手で書いた使えない形は残す。
    ''' 項目のない古い設定は既定のまま。
    ''' </summary>
    <TestMethod>
    Public Sub UpdateSourceSettingsDefaultAndRoundTrip()
        Dim settings As New AppSettings()
        Assert.IsFalse(settings.General.UpdateFromFolder)
        Assert.IsNull(settings.General.UpdateFolder)
        settings.General.UpdateFromFolder = True
        settings.General.UpdateFolder = "\\server\share\MarkdownExplorer"
        Dim restored As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings))
        Assert.IsTrue(restored.General.UpdateFromFolder)
        Assert.AreEqual("\\server\share\MarkdownExplorer", restored.General.UpdateFolder)
        Dim blank As AppSettings = SettingsSerializer.Deserialize("{""General"": {""UpdateFromFolder"": true, ""UpdateFolder"": ""  ""}}")
        Assert.IsTrue(blank.General.UpdateFromFolder)
        Assert.IsNull(blank.General.UpdateFolder, "空白だけなら指定なし")
        Dim handWritten As AppSettings = SettingsSerializer.Deserialize("{""General"": {""UpdateFolder"": ""relative\\folder""}}")
        Assert.AreEqual("relative\folder", handWritten.General.UpdateFolder, "使えない形は残す（確かめるときに読めないとする）")
        Dim old As AppSettings = SettingsSerializer.Deserialize("{""General"": {""CheckForUpdates"": true}}")
        Assert.IsFalse(old.General.UpdateFromFolder)
        Assert.IsNull(old.General.UpdateFolder)
    End Sub

    ''' <summary>配布フォルダの欄のそろえ方（02 §11.5）: スタイルのフォルダの欄と同じ決まり。</summary>
    <TestMethod>
    Public Sub NormalizesUpdateFolderInput()
        Assert.AreEqual("", GeneralSettings.NormalizeUpdateFolder("  "))
        Assert.AreEqual("", GeneralSettings.NormalizeUpdateFolder(Nothing))
        Assert.AreEqual("\\server\share\MarkdownExplorer", GeneralSettings.NormalizeUpdateFolder(" ""\\server\share\MarkdownExplorer\"" "))
        Assert.AreEqual("D:\dist", GeneralSettings.NormalizeUpdateFolder("D:/dist/"))
        Assert.AreEqual("D:\", GeneralSettings.NormalizeUpdateFolder("D:\"))
        Assert.IsNull(GeneralSettings.NormalizeUpdateFolder("dist"), "相対パス")
        Assert.IsNull(GeneralSettings.NormalizeUpdateFolder("\\?\D:\dist"), "\\?\ の形")
        Assert.IsNull(GeneralSettings.NormalizeUpdateFolder("\\.\pipe\x"), "デバイスのパス")
        Assert.IsNull(GeneralSettings.NormalizeUpdateFolder("D:\di|st"), "パスに使えない文字")
    End Sub

    ''' <summary>サイドバーの「最近使った」の種類（M4-60）。よく使うと同じ書き方で、よく使うとは別に覚える。</summary>
    <TestMethod>
    Public Sub RecentKindRoundTripsAndToleratesUnknownNames()
        Dim settings As New AppSettings()
        Assert.AreEqual(Core.QuickAccess.UsageKind.All, settings.Explorer.RecentKind)
        settings.Explorer.RecentKind = Core.QuickAccess.UsageKind.Folders
        Dim json As String = SettingsSerializer.Serialize(settings)
        StringAssert.Contains(json, """RecentKind"": ""Folders""")
        Dim restored As AppSettings = SettingsSerializer.Deserialize(json)
        Assert.AreEqual(Core.QuickAccess.UsageKind.Folders, restored.Explorer.RecentKind)
        Assert.AreEqual(Core.QuickAccess.UsageKind.All, restored.Explorer.FrequentKind, "よく使うとは別")
        Dim unknown As AppSettings = SettingsSerializer.Deserialize("{ ""Explorer"": { ""RecentKind"": ""files"" } }")
        Assert.AreEqual(Core.QuickAccess.UsageKind.Files, unknown.Explorer.RecentKind, "大文字小文字は区別しない")
        Assert.AreEqual(Core.QuickAccess.UsageKind.All, SettingsSerializer.Deserialize("{ ""Explorer"": { ""RecentKind"": ""Markdown"" } }").Explorer.RecentKind)
    End Sub

    ''' <summary>
    ''' 初回セットアップの前（終えた印がなく、ルートが 0 件。M1-99a）。印は書いて読み戻せる。ルートがあれば、印がなくてもセットアップの前ではない
    ''' （この印がなかった版の設定）。
    ''' </summary>
    <TestMethod>
    Public Sub TellsWhetherSetupIsNeeded()
        Dim settings As New AppSettings()
        Assert.IsTrue(settings.Indexing.NeedsSetup)
        settings.Indexing.Roots.Add(Core.Index.IndexRoot.Create("D:\work", Core.Index.RootKind.Folder))
        Assert.IsFalse(settings.Indexing.NeedsSetup, "ルートがある")
        settings.Indexing.Roots.Clear()
        settings.Indexing.SetupCompleted = True
        Assert.IsFalse(settings.Indexing.NeedsSetup, "ルートを外しても、終えた印があれば")
        Dim json As String = SettingsSerializer.Serialize(settings)
        StringAssert.Contains(json, """SetupCompleted"": true")
        Assert.IsFalse(json.Contains("NeedsSetup"), "求めた値は書かない")
        Assert.IsTrue(SettingsSerializer.Deserialize(json).Indexing.SetupCompleted)
        Assert.IsTrue(SettingsSerializer.Deserialize("{ ""Version"": 1 }").Indexing.NeedsSetup)
    End Sub

    ''' <summary>列挙は名前で書く（人が読み書きしやすく、値の並びを変えても壊れない）。</summary>
    <TestMethod>
    Public Sub WritesEnumAsName()
        Dim settings As New AppSettings()
        settings.General.LogLevel = LogLevel.Debug
        StringAssert.Contains(SettingsSerializer.Serialize(settings), """LogLevel"": ""Debug""")
    End Sub

    ''' <summary>ない項目は既定値になる。</summary>
    <TestMethod>
    Public Sub MissingValuesUseDefaults()
        Dim restored As AppSettings = SettingsSerializer.Deserialize("{ ""Version"": 1 }")
        CollectionAssert.AreEqual(New List(Of String) From {".md", ".markdown", ".mdown", ".mkd"}, restored.General.MarkdownExtensions)
        Assert.AreEqual(LogLevel.Info, restored.General.LogLevel)
        Assert.IsFalse(restored.Explorer.ShowHidden)
        Assert.IsTrue(restored.Search.UnifyKana, "かなの統一は既定 ON（02 §3.5）")
    End Sub

    ''' <summary>null と書かれた項目も既定値に戻す。</summary>
    <TestMethod>
    Public Sub NullSectionsUseDefaults()
        Dim restored As AppSettings = SettingsSerializer.Deserialize("{ ""General"": null, ""Explorer"": null, ""Search"": null }")
        Assert.IsNotNull(restored.General)
        Assert.IsNotNull(restored.Explorer)
        Assert.IsTrue(restored.Search.UnifyKana)
        Assert.AreEqual(4, restored.General.MarkdownExtensions.Count)
        restored = SettingsSerializer.Deserialize("{ ""General"": { ""MarkdownExtensions"": null } }")
        Assert.AreEqual(4, restored.General.MarkdownExtensions.Count)
    End Sub

    ''' <summary>リストは既定値に足さずに置き換える（Json.NET の既定は足してしまう）。</summary>
    <TestMethod>
    Public Sub ListsReplaceDefaults()
        Dim restored As AppSettings = SettingsSerializer.Deserialize("{ ""General"": { ""MarkdownExtensions"": ["".md""] } }")
        CollectionAssert.AreEqual(New List(Of String) From {".md"}, restored.General.MarkdownExtensions)
    End Sub

    ''' <summary>手で編集された拡張子を、小文字・先頭に「.」の形にそろえ、空の要素と重複を除く。</summary>
    <TestMethod>
    Public Sub NormalizesExtensions()
        Dim restored As AppSettings = SettingsSerializer.Deserialize("{ ""General"": { ""MarkdownExtensions"": ["".MD"", null, "" "", ""markdown"", "".md""] } }")
        CollectionAssert.AreEqual(New List(Of String) From {".md", ".markdown"}, restored.General.MarkdownExtensions)
        restored = SettingsSerializer.Deserialize("{ ""General"": { ""MarkdownExtensions"": [null, """"] } }")
        Assert.AreEqual(4, restored.General.MarkdownExtensions.Count, "すべて空なら既定値")
    End Sub

    ''' <summary>フォルダの README のプレビュー（M2-36）は既定で ON。OFF にしたものは書いて読める。</summary>
    <TestMethod>
    Public Sub FolderReadmeSettingRoundTrips()
        Assert.IsTrue(SettingsSerializer.Deserialize("{ ""Version"": 1 }").Preview.ShowFolderReadme)
        Dim settings As New AppSettings()
        settings.Preview.ShowFolderReadme = False
        Assert.IsFalse(SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings)).Preview.ShowFolderReadme)
    End Sub

    ''' <summary>Office 等を OS のプレビューハンドラで表示する設定（M4-131）は既定で ON（項目のない前の版の設定ファイルも ON）。OFF にしたものは書いて読める。</summary>
    <TestMethod>
    Public Sub PreviewHandlersSettingRoundTrips()
        Assert.IsTrue(New AppSettings().Preview.UsePreviewHandlers)
        Assert.IsTrue(SettingsSerializer.Deserialize("{ ""Version"": 1, ""Preview"": { ""ShowFolderReadme"": false } }").Preview.UsePreviewHandlers)
        Dim settings As New AppSettings()
        settings.Preview.UsePreviewHandlers = False
        Assert.IsFalse(SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings)).Preview.UsePreviewHandlers)
    End Sub

    ''' <summary>
    ''' 表示の後もアプリを残す時間（M4-145）は既定 10 分（項目のない前の版の設定ファイルも 10 分）。0（残さない）も書いて読め、範囲の外は 0〜60 に収める。
    ''' </summary>
    <TestMethod>
    Public Sub KeepHandlerMinutesRoundTripsAndClamps()
        Assert.AreEqual(10, New AppSettings().Preview.KeepHandlerMinutes)
        Assert.AreEqual(10, SettingsSerializer.Deserialize("{ ""Version"": 1, ""Preview"": { ""ShowFolderReadme"": false } }").Preview.KeepHandlerMinutes)
        Dim settings As New AppSettings()
        settings.Preview.KeepHandlerMinutes = 0
        Assert.AreEqual(0, SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings)).Preview.KeepHandlerMinutes)
        settings.Preview.KeepHandlerMinutes = 60
        Assert.AreEqual(60, SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings)).Preview.KeepHandlerMinutes)
        Assert.AreEqual(60, SettingsSerializer.Deserialize("{""Preview"": {""KeepHandlerMinutes"": 999}}").Preview.KeepHandlerMinutes)
        Assert.AreEqual(0, SettingsSerializer.Deserialize("{""Preview"": {""KeepHandlerMinutes"": -3}}").Preview.KeepHandlerMinutes)
    End Sub

    ''' <summary>Excel のプレビューの倍率（M4-249）は既定 0（ファイルのまま）。選べる値は書いて読め、ほかの値は 0 として読む。</summary>
    <TestMethod>
    Public Sub SheetZoomPercentRoundTripsAndNormalizes()
        Assert.AreEqual(0, New AppSettings().Preview.SheetZoomPercent)
        Assert.AreEqual(0, SettingsSerializer.Deserialize("{ ""Version"": 1, ""Preview"": { ""ShowFolderReadme"": false } }").Preview.SheetZoomPercent)
        Dim settings As New AppSettings()
        settings.Preview.SheetZoomPercent = 125
        Assert.AreEqual(125, SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings)).Preview.SheetZoomPercent)
        Assert.AreEqual(0, SettingsSerializer.Deserialize("{""Preview"": {""SheetZoomPercent"": 60}}").Preview.SheetZoomPercent)
        Assert.AreEqual(0, SettingsSerializer.Deserialize("{""Preview"": {""SheetZoomPercent"": -100}}").Preview.SheetZoomPercent)
        Assert.AreEqual(200, SettingsSerializer.Deserialize("{""Preview"": {""SheetZoomPercent"": 200}}").Preview.SheetZoomPercent)
    End Sub

    ''' <summary>プレビューのテキスト・コードの拡張子（M2-32）。既定値があり、手で編集されたものはそろえる（すべて空・null なら既定値）。</summary>
    <TestMethod>
    Public Sub NormalizesTextExtensions()
        Dim defaults As List(Of String) = SettingsSerializer.Deserialize("{ ""Version"": 1 }").Preview.TextExtensions
        CollectionAssert.Contains(defaults, ".txt")
        CollectionAssert.Contains(defaults, ".log")
        CollectionAssert.Contains(defaults, ".vb")
        CollectionAssert.DoesNotContain(defaults, ".md", "Markdown は Markdown として出す")
        Dim restored As AppSettings = SettingsSerializer.Deserialize("{ ""Preview"": { ""TextExtensions"": ["".LOG"", ""txt"", null, "".log""] } }")
        CollectionAssert.AreEqual(New List(Of String) From {".log", ".txt"}, restored.Preview.TextExtensions)
        restored = SettingsSerializer.Deserialize("{ ""Preview"": { ""TextExtensions"": null } }")
        Assert.AreEqual(defaults.Count, restored.Preview.TextExtensions.Count)
        restored = SettingsSerializer.Deserialize("{ ""Preview"": { ""TextExtensions"": ["" ""] } }")
        Assert.AreEqual(defaults.Count, restored.Preview.TextExtensions.Count, "すべて空なら既定値")
        Dim roundTrip As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(restored))
        CollectionAssert.AreEqual(defaults, roundTrip.Preview.TextExtensions)
    End Sub

    ''' <summary>ログの詳細度は Info と Debug だけを使う（ほかの値なら Info）。</summary>
    <TestMethod>
    Public Sub LogLevelLimitedToInfoOrDebug()
        Assert.AreEqual(LogLevel.Info, SettingsSerializer.Deserialize("{ ""General"": { ""LogLevel"": ""Warning"" } }").General.LogLevel)
    End Sub

    ''' <summary>知らない項目（新しい版の設定）は、読んで書き戻しても失わない。</summary>
    <TestMethod>
    Public Sub UnknownValuesSurviveRoundTrip()
        Dim json As String = "{ ""Version"": 1, ""FutureSection"": { ""A"": 1 }, ""General"": { ""FutureFlag"": true } }"
        Dim written As String = SettingsSerializer.Serialize(SettingsSerializer.Deserialize(json))
        StringAssert.Contains(written, """FutureSection""")
        StringAssert.Contains(written, """FutureFlag"": true")
    End Sub

    <TestMethod>
    Public Sub BrokenJsonThrowsSettingsFormatException()
        ' 列挙は名前だけを受け付ける（数値だと、定義にない値も通ってしまうため）
        For Each json As String In {"{ ""General"": ", "not json", "", "{ ""General"": { ""ReuseViewerWindow"": ""yes"" } }", "{ ""General"": { ""UiFontSize"": [] } }", "{ ""Version"": ""abc"" }", "{ ""General"": [1, 2] }", "{ ""General"": { ""MarkdownExtensions"": {} } }"}
            Assert.ThrowsExactly(Of SettingsFormatException)(
                Sub()
                    SettingsSerializer.Deserialize(json)
                End Sub, "JSON: " & json)
        Next
    End Sub

    ''' <summary>ファイルへの書き込みと読み込み（一時フォルダで。実際の保存先には触れない）。</summary>
    <TestMethod>
    Public Sub StoreSavesAndLoads()
        Dim folder As String = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Try
            Dim store As New SettingsStore(Path.Combine(folder, "settings.json"))
            Assert.AreEqual(LogLevel.Info, store.Load().Settings.General.LogLevel, "ファイルがなければ既定値")
            Dim settings As New AppSettings()
            settings.General.LogLevel = LogLevel.Debug
            store.Save(settings)
            Assert.AreEqual(LogLevel.Debug, store.Load().Settings.General.LogLevel)
            ' BOM なしの UTF-8
            Dim bytes As Byte() = File.ReadAllBytes(store.Path)
            Assert.AreNotEqual(&HEF, CInt(bytes(0)))
        Finally
            If Directory.Exists(folder) Then Directory.Delete(folder, True)
        End Try
    End Sub

End Class
