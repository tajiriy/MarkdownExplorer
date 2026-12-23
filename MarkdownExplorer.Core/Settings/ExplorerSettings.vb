Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Logging
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Namespace Settings

    ''' <summary>エクスプローラウィンドウの設定（02 §5）。すべてのウィンドウで共通。</summary>
    Public NotInheritable Class ExplorerSettings

        ''' <summary>隠し・システムの項目を一覧に出す（02 §5.2、Ctrl+H。M1-21）。既定は出さない（標準エクスプローラと同じ）。</summary>
        Public Property ShowHidden As Boolean

        ''' <summary>
        ''' フォルダを表示したときに、サイドバーのドライブ／ネットワークの節のツリーをそのフォルダまで開いて選ぶ（02 §4.1 の「表示中のフォルダまで開く」。標準
        ''' エクスプローラの「開いているフォルダーまで展開」。M4-161a）。既定は開かない。クイックアクセスのページに出し、設定のエクスポート／インポートで移す。
        ''' </summary>
        Public Property ExpandTreeToCurrentFolder As Boolean

        ''' <summary>
        ''' サイドバーの「よく使う」に出す種類（02 §4.3 の「すべて／フォルダ／ファイル」。M1-96）。設定ファイルには名前で書き、知らない名前は「すべて」として扱って、
        ''' 名前はそのまま書き戻す。
        ''' </summary>
        <JsonIgnore>
        Public Property FrequentKind As QuickAccess.UsageKind
            Get
                Return ParseKind(FrequentKindName)
            End Get
            Set(value As QuickAccess.UsageKind)
                FrequentKindName = value.ToString()
            End Set
        End Property

        <JsonProperty("FrequentKind", NullValueHandling:=NullValueHandling.Ignore)>
        Private Property FrequentKindName As String

        ''' <summary>
        ''' サイドバーの「最近使った」に出す種類（02 §4.4 の「すべて／フォルダ／ファイル」。M4-60）。書き方は <see cref="FrequentKind"/> と同じ。
        ''' </summary>
        <JsonIgnore>
        Public Property RecentKind As QuickAccess.UsageKind
            Get
                Return ParseKind(RecentKindName)
            End Get
            Set(value As QuickAccess.UsageKind)
                RecentKindName = value.ToString()
            End Set
        End Property

        <JsonProperty("RecentKind", NullValueHandling:=NullValueHandling.Ignore)>
        Private Property RecentKindName As String

        ''' <summary>
        ''' サイドバーに「よく使う」の節を出す（02 §4.1・§10。43 回目の要望。M4-279）。既定は出す。出さなくても、利用の記録・候補表示・クイックオープン・
        ''' 検索の並びは今までどおり（07 §1 #463）。クイックアクセスのページに出し、設定のエクスポート／インポートで移す。
        ''' </summary>
        Public Property ShowFrequentSection As Boolean = True

        ''' <summary>サイドバーに「最近使った」の節を出す（<see cref="ShowFrequentSection"/> と同じ。既定は出す。M4-279）。</summary>
        Public Property ShowRecentSection As Boolean = True

        ''' <summary>設定ファイルの種類の名前を読む（空・知らない名前は「すべて」。大文字小文字は区別しない）。</summary>
        Private Shared Function ParseKind(name As String) As QuickAccess.UsageKind
            If String.IsNullOrWhiteSpace(name) Then Return QuickAccess.UsageKind.All
            For Each candidate As String In [Enum].GetNames(GetType(QuickAccess.UsageKind))
                If String.Equals(candidate, name.Trim(), StringComparison.OrdinalIgnoreCase) Then
                    Return DirectCast([Enum].Parse(GetType(QuickAccess.UsageKind), candidate), QuickAccess.UsageKind)
                End If
            Next
            Return QuickAccess.UsageKind.All
        End Function

        ''' <summary>最後に閉じたウィンドウの位置と大きさ（M1-25。次に最初のウィンドウを開くときに使う）。Nothing なら OS の既定の位置。</summary>
        Public Property Window As WindowPlacement

        ''' <summary>サイドバーの幅（96 DPI での値。M1-01b・M1-25）。0 ならデザイナの既定。</summary>
        Public Property SidebarWidth As Integer

        ''' <summary>プレビューを右に出したときの幅（96 DPI での値）。0 ならデザイナの既定。</summary>
        Public Property PreviewWidth As Integer

        ''' <summary>プレビューを下に出したときの高さ（96 DPI での値。02 §6.1。M4-81）。0 なら、一覧とプレビューの領域の半分。</summary>
        Public Property PreviewHeight As Integer

        ''' <summary>プレビューペインを出す（Alt+P で切り替える。02 §6.1。M2-29a）。既定は出す。</summary>
        Public Property ShowPreview As Boolean = True

        ''' <summary>サイドバーを出す（Ctrl+B と検索バーのボタンで切り替える。02 §4.1。M4-88）。既定は出す。</summary>
        Public Property ShowSidebar As Boolean = True

        ''' <summary>
        ''' プレビューペインの位置（02 §6.1。M4-81）。既定は右。すべてのウィンドウで共通。設定ファイルには名前で書き、知らない名前は右として扱って、名前は
        ''' そのまま書き戻す。PC ごとの値（設定の取り込みでは今の値を残す。02 §10）。
        ''' </summary>
        <JsonIgnore>
        Public Property PreviewPosition As PreviewPosition
            Get
                If String.IsNullOrWhiteSpace(PreviewPositionName) Then Return PreviewPosition.Right
                For Each candidate As String In [Enum].GetNames(GetType(PreviewPosition))
                    If String.Equals(candidate, PreviewPositionName.Trim(), StringComparison.OrdinalIgnoreCase) Then
                        Return DirectCast([Enum].Parse(GetType(PreviewPosition), candidate), PreviewPosition)
                    End If
                Next
                Return PreviewPosition.Right
            End Get
            Set(value As PreviewPosition)
                PreviewPositionName = value.ToString()
            End Set
        End Property

        <JsonProperty("PreviewPosition", NullValueHandling:=NullValueHandling.Ignore)>
        Private Property PreviewPositionName As String

        ''' <summary>一覧の列の幅（96 DPI での値。名前・更新日時・種類・サイズの順）。空ならデザイナの既定。</summary>
        Public Property ColumnWidths As New List(Of Integer)()

        ''' <summary>最後に閉じたウィンドウで表示していたフォルダ（ペインを並べていたらペイン 1 のフォルダ。M1-25a。引数なしで起動したときに開く。02 §1）。Nothing なら %USERPROFILE%。</summary>
        Public Property LastFolder As String

        ''' <summary>
        ''' 最後に閉じたウィンドウのペイン 2・3 のフォルダ（並べていなかったペインは Nothing。02 §5.1。M4-170）。新しいウィンドウ・起動で、ペイン 2・3 に出す
        ''' （なければペイン 1 と同じフォルダ）。PC ごとの値（設定の取り込みでは今の値を残す。02 §10）。
        ''' </summary>
        Public Property PaneFolders As New List(Of String)()

        ''' <summary>
        ''' 最後に選んだペインの並べ方（02 §5.1。M4-170）。既定は 1 つ。新しいウィンドウ・起動はこの並べ方で開く。設定ファイルには名前で書き、知らない名前は 1 つとして
        ''' 扱って、名前はそのまま書き戻す。PC ごとの値。
        ''' </summary>
        <JsonIgnore>
        Public Property PaneLayout As PaneLayout
            Get
                Return Tabs.PaneLayouts.Parse(PaneLayoutName)
            End Get
            Set(value As PaneLayout)
                PaneLayoutName = If(value = PaneLayout.One, Nothing, value.ToString())
            End Set
        End Property

        <JsonProperty("PaneLayout", NullValueHandling:=NullValueHandling.Ignore)>
        Private Property PaneLayoutName As String

        ''' <summary>この版が知らない項目（そのまま書き戻す）。</summary>
        <JsonExtensionData>
        Public Property Unknown As IDictionary(Of String, JToken)

        ''' <summary>
        ''' 使えない値を既定に戻す（手で編集されたファイルでも、画面が壊れないように）。小さすぎる配置は捨て、幅は負なら既定、
        ''' 列の幅は 1 つでも正でなければ全体を既定に戻す（列の数が合わないときは、使う側で既定にする）。
        ''' </summary>
        Public Sub Normalize()
            If Window IsNot Nothing AndAlso (Window.Width < WindowPlacement.MinimumWidth OrElse Window.Height < WindowPlacement.MinimumHeight) Then Window = Nothing
            If Window IsNot Nothing AndAlso (Window.Width > SplitLayout.MaxLogicalSize * 2 OrElse Window.Height > SplitLayout.MaxLogicalSize * 2) Then Window = Nothing
            SidebarWidth = SplitLayout.ClampLogical(SidebarWidth)
            PreviewWidth = SplitLayout.ClampLogical(PreviewWidth)
            PreviewHeight = SplitLayout.ClampLogical(PreviewHeight)
            If ColumnWidths Is Nothing OrElse ColumnWidths.Any(Function(width) width <= 0) Then ColumnWidths = New List(Of Integer)()
            ColumnWidths = ColumnWidths.Select(Function(width) Math.Min(width, SplitLayout.MaxLogicalSize)).ToList()
            If String.IsNullOrWhiteSpace(LastFolder) Then LastFolder = Nothing
            ' ペイン 2・3 の 2 つまで。空のものは「なし」
            If PaneFolders Is Nothing Then PaneFolders = New List(Of String)()
            PaneFolders = PaneFolders.Take(Tabs.PaneLayouts.MaxPanes - 1).Select(Function(folder) If(String.IsNullOrWhiteSpace(folder), Nothing, folder)).ToList()
        End Sub

    End Class

End Namespace
