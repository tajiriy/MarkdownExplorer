Namespace Settings

    ''' <summary>設定の項目 1 つについて、設定のインポート（<see cref="SettingsTransfer.Merge"/>）で取り込むか、取り込まない（今の値を残す）かの分類（M4-358a。RF-13）。</summary>
    Public NotInheritable Class SettingsImportEntry

        Public Sub New(path As String, imported As Boolean, reason As String)
            Me.Path = path
            Me.Imported = imported
            Me.Reason = reason
        End Sub

        ''' <summary>項目の場所（「節.項目」。節ごと取り込まない項目は「節.*」）。</summary>
        Public ReadOnly Property Path As String

        ''' <summary>取り込む（True）か、今の値を残す（False）か。</summary>
        Public ReadOnly Property Imported As Boolean

        ''' <summary>取り込まないわけ（取り込む項目は、取り込む先のページ）。</summary>
        Public ReadOnly Property Reason As String

    End Class

    ''' <summary>
    ''' <see cref="AppSettings"/> の項目ごとの、設定のインポートでの扱いの表（M4-358a。RF-13）。<see cref="SettingsTransfer.Merge"/> の動きをそのまま書き写したもの
    ''' （動きは変えない）。項目を足したら、ここに 1 行足す（足し忘れは、単体テスト <c>SettingsImportCatalogTests</c> がリフレクションで見つけて落ちる）。
    ''' </summary>
    Public NotInheritable Class SettingsImportCatalog

        Private Sub New()
        End Sub

        Private Const DeviceReason As String = "端末ごとの値"
        Private Const NoPageReason As String = "ページに出ない値"

        Private Shared Function Take(path As String, page As String) As SettingsImportEntry
            Return New SettingsImportEntry(path, True, page)
        End Function

        Private Shared Function Keep(path As String, reason As String) As SettingsImportEntry
            Return New SettingsImportEntry(path, False, reason)
        End Function

        ''' <summary>すべての項目の扱い（「節.項目」。<c>Unknown</c>〔知らない項目〕は、どの節も取り込まないので、表に入れず、テストが別に確かめる）。</summary>
        Public Shared ReadOnly Entries As IReadOnlyList(Of SettingsImportEntry) = New List(Of SettingsImportEntry) From {
            Keep("Version", "設定ファイルの版。今の版のまま"),
            Take("General.MarkdownExtensions", "全般"),
            Take("General.LogLevel", "全般"),
            Take("General.ReuseViewerWindow", "全般"),
            Take("General.UiFontFamily", "全般"),
            Take("General.UiFontSize", "全般"),
            Keep("General.StartupFolder", DeviceReason),
            Keep("General.CheckForUpdates", DeviceReason & "（更新の確認）"),
            Keep("General.SkippedUpdateVersion", DeviceReason & "（更新の確認）"),
            Keep("General.UpdateFromFolder", DeviceReason & "（更新の取得元）"),
            Keep("General.UpdateFolder", DeviceReason & "（更新の配布フォルダ）"),
            Take("Search.StartupMode", "検索"),
            Take("Search.ResultLimit", "検索"),
            Take("Search.FuzzySearch", "検索"),
            Take("Search.UnifyKana", "検索"),
            Keep("Search.LastMode", NoPageReason & "（前回の検索モード）"),
            Keep("Search.LastScope", NoPageReason & "（前回の検索範囲）"),
            Take("QuickAccess.FrequentCount", "クイックアクセス"),
            Take("QuickAccess.RecentCount", "クイックアクセス"),
            Take("QuickAccess.HalfLifeDays", "クイックアクセス"),
            Keep("QuickAccess.ExcludedLocations", DeviceReason & "（記録しない場所）"),
            Take("Explorer.FrequentKind", "クイックアクセス"),
            Take("Explorer.RecentKind", "クイックアクセス"),
            Take("Explorer.ShowFrequentSection", "クイックアクセス"),
            Take("Explorer.ShowRecentSection", "クイックアクセス"),
            Take("Explorer.ExpandTreeToCurrentFolder", "クイックアクセス"),
            Keep("Explorer.ShowHidden", NoPageReason & "（隠しファイルの表示）"),
            Keep("Explorer.Window", DeviceReason & "（ウィンドウの位置・大きさ）"),
            Keep("Explorer.SidebarWidth", DeviceReason & "（分割）"),
            Keep("Explorer.PreviewWidth", DeviceReason & "（分割）"),
            Keep("Explorer.PreviewHeight", DeviceReason & "（分割）"),
            Keep("Explorer.ShowPreview", DeviceReason & "（パネルの表示）"),
            Keep("Explorer.ShowSidebar", DeviceReason & "（パネルの表示）"),
            Keep("Explorer.PreviewPosition", DeviceReason & "（プレビューの位置）"),
            Keep("Explorer.ColumnWidths", DeviceReason & "（列の幅）"),
            Keep("Explorer.LastFolder", DeviceReason & "（前回のフォルダ）"),
            Keep("Explorer.PaneFolders", DeviceReason & "（ペインのフォルダ）"),
            Keep("Explorer.PaneLayout", DeviceReason & "（ペインの並べ方）"),
            Take("Preview.DisplayLimitKilobytes", "プレビュー"),
            Take("Preview.DelayMilliseconds", "プレビュー"),
            Take("Preview.ShowFolderReadme", "プレビュー"),
            Take("Preview.LoadExternalImages", "プレビュー"),
            Take("Preview.TextExtensions", "プレビュー"),
            Keep("Preview.UsePreviewHandlers", DeviceReason & "（OS のプレビューハンドラ）"),
            Keep("Preview.KeepHandlerMinutes", DeviceReason & "（OS のプレビューハンドラ）"),
            Keep("Preview.SheetZoomPercent", NoPageReason & "（Excel のプレビューの倍率）"),
            Take("Viewer.Theme", "ビューワ"),
            Take("Viewer.Style", "ビューワ"),
            Take("Viewer.FontFamily", "ビューワ"),
            Take("Viewer.FontSize", "ビューワ"),
            Take("Viewer.HardLineBreaks", "ビューワ"),
            Take("Viewer.LoadExternalImages", "ビューワ"),
            Keep("Viewer.UserStyle", DeviceReason & "（独自スタイル）"),
            Keep("Viewer.StylesFolder", DeviceReason & "（独自スタイルの置き場）"),
            Keep("Viewer.CustomCss", DeviceReason & "（独自 CSS のパス）"),
            Keep("Viewer.Window", NoPageReason & "（ウィンドウの位置・大きさ）"),
            Keep("Viewer.FilePanelWidth", NoPageReason & "（パネルの幅）"),
            Keep("Viewer.TocWidth", NoPageReason & "（パネルの幅）"),
            Keep("Viewer.ShowFilePanel", NoPageReason & "（パネルの表示）"),
            Keep("Viewer.ShowToc", NoPageReason & "（パネルの表示）"),
            Keep("Viewer.Zoom", NoPageReason & "（倍率）"),
            Take("Indexing.Roots", "索引（includeIndexing のとき）"),
            Take("Indexing.Rules", "索引（includeIndexing のとき）"),
            Take("Indexing.DisabledPresetCategories", "索引（includeIndexing のとき）"),
            Take("Indexing.DisabledPresets", "索引（includeIndexing のとき）"),
            Keep("Indexing.SetupCompleted", NoPageReason & "（初回セットアップを終えたか）"),
            Keep("ExternalApps.*", DeviceReason & "（外部アプリのページの項目は、すべて端末ごと）"),
            Keep("Association.*", DeviceReason & "（関連付けのページの項目は、すべて端末ごと）"),
            Keep("PdfExport.*", NoPageReason & "（PDF 出力の設定。02 §7.6）")
        }

    End Class

End Namespace
