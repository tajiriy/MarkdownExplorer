Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Logging
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Namespace Settings

    ''' <summary>Markdown の表示の設定（プレビュー・ビューワで共通。02 §7.5、§10 の「ビューワ」）。項目は、使う機能のタスクで足していく。</summary>
    Public NotInheritable Class ViewerSettings

        ''' <summary>
        ''' 改行をそのまま改行として表示する（02 §7.5。05 §3 の Q9。M2-18）。既定は CommonMark 準拠（行末の半角スペース 2 つ・バックスラッシュで改行し、
        ''' ただの改行は空白として続ける）。
        ''' </summary>
        Public Property HardLineBreaks As Boolean

        ''' <summary>
        ''' ビューワで、Markdown の中の外部の画像（https）を読み込む（02 §7.5。05 §3 の Q8。M2-28）。既定は読み込む（開いて読むと決めた文書なので）。
        ''' プレビューは <see cref="PreviewSettings.LoadExternalImages"/>。
        ''' </summary>
        Public Property LoadExternalImages As Boolean = True

        ''' <summary>
        ''' 本文の配色（02 §7.4。M2-20）。既定は OS の設定に従う。プレビューとビューワで共通。設定ファイルには名前で書き、知らない名前は「OS の設定に従う」
        ''' として扱って、名前はそのまま書き戻す。
        ''' </summary>
        <JsonIgnore>
        Public Property Theme As ViewerTheme
            Get
                If String.IsNullOrWhiteSpace(ThemeName) Then Return ViewerTheme.System
                For Each candidate As String In [Enum].GetNames(GetType(ViewerTheme))
                    If String.Equals(candidate, ThemeName.Trim(), StringComparison.OrdinalIgnoreCase) Then
                        Return DirectCast([Enum].Parse(GetType(ViewerTheme), candidate), ViewerTheme)
                    End If
                Next
                Return ViewerTheme.System
            End Get
            Set(value As ViewerTheme)
                ThemeName = value.ToString()
            End Set
        End Property

        <JsonProperty("Theme", NullValueHandling:=NullValueHandling.Ignore)>
        Private Property ThemeName As String

        ''' <summary>
        ''' 本文のスタイル（02 §7.4。07 §1 #260。M4-14）。既定は読みやすさ重視。プレビューとビューワで共通。設定ファイルには名前で書き、知らない名前は
        ''' 読みやすさ重視として扱って、名前はそのまま書き戻す。
        ''' </summary>
        <JsonIgnore>
        Public Property Style As MarkdownStyle
            Get
                If String.IsNullOrWhiteSpace(StyleName) Then Return MarkdownStyle.Readable
                For Each candidate As String In [Enum].GetNames(GetType(MarkdownStyle))
                    If String.Equals(candidate, StyleName.Trim(), StringComparison.OrdinalIgnoreCase) Then
                        Return DirectCast([Enum].Parse(GetType(MarkdownStyle), candidate), MarkdownStyle)
                    End If
                Next
                Return MarkdownStyle.Readable
            End Get
            Set(value As MarkdownStyle)
                StyleName = value.ToString()
            End Set
        End Property

        <JsonProperty("Style", NullValueHandling:=NullValueHandling.Ignore)>
        Private Property StyleName As String

        ''' <summary>
        ''' 選んでいる独自スタイルの名前（02 §7.8。M4-73。スタイルのフォルダの <c>&lt;名前&gt;.css</c>）。空なら独自スタイルなし。プレビューとビューワで共通。
        ''' 端末ごとの値（設定のインポートで取り込まない）。
        ''' </summary>
        Public Property UserStyle As String

        ''' <summary>
        ''' スタイルのフォルダ（絶対パス。02 §7.8。M4-73）。空なら既定（保存先の <c>styles</c>。<see cref="Storage.AppDataPaths.StylesFolder"/>）。
        ''' 端末ごとの値（設定のインポートで取り込まない）。
        ''' </summary>
        Public Property StylesFolder As String

        ''' <summary>
        ''' M4 までの独自 CSS のファイル（絶対パス。02 §7.4。M2-46）。読んだときに <see cref="Normalize"/> が独自スタイル（<see cref="StylesFolder"/>・
        ''' <see cref="UserStyle"/>）に移して消す（07 §1 の 318。消したら設定のファイルにも書かない）。移せない（<c>.css</c> でないなど）ものは残し、使わない。
        ''' </summary>
        <JsonProperty(NullValueHandling:=NullValueHandling.Ignore)>
        Public Property CustomCss As String

        ''' <summary>
        ''' ビューワの本文のフォント（名前を 1 つ。02 §10・03 §4。M2-46a）。空なら既定（ページの CSS のまま）。名前のフォントがないときは、ゴシック体になる。
        ''' プレビューには効かない。設定の画面は M3-39。
        ''' </summary>
        Public Property FontFamily As String

        ''' <summary>ビューワの本文の文字サイズ（px。8〜72 に収める。M2-46a）。Nothing なら既定（16px）。プレビューには効かない。</summary>
        Public Property FontSize As Integer?

        ''' <summary>最後に閉じたビューワの位置と大きさ（02 §7.1。M2-51。次にビューワを開くときに使う）。Nothing なら OS の既定の位置。</summary>
        Public Property Window As WindowPlacement

        ''' <summary>ファイルパネルの幅（96 DPI での値。M2-51）。0 ならデザイナの既定。</summary>
        Public Property FilePanelWidth As Integer

        ''' <summary>目次パネルの幅（96 DPI での値。M2-51）。0 ならデザイナの既定。</summary>
        Public Property TocWidth As Integer

        ''' <summary>ファイルパネルを出す（M2-48・M2-51）。既定は出す。</summary>
        Public Property ShowFilePanel As Boolean = True

        ''' <summary>目次パネルを出す（M2-48・M2-51）。既定は出す。</summary>
        Public Property ShowToc As Boolean = True

        ''' <summary>本文の表示の倍率（1.0 が 100%。M2-45・M2-51。戻すときに 25〜500% に収める）。</summary>
        Public Property Zoom As Double = 1.0

        ''' <summary>この版が知らない項目（そのまま書き戻す）。</summary>
        <JsonExtensionData>
        Public Property Unknown As IDictionary(Of String, JToken)

        ''' <summary>
        ''' 読んだ値を整える。M4 までの独自 CSS のパス（<see cref="CustomCss"/>）があれば、そのファイルのフォルダをスタイルのフォルダに、ファイルの名前を
        ''' 選んでいる独自スタイルにして、パスを消す（ファイルは動かさない。02 §7.8・07 §1 の 318）。移せないものは残す（空白だけなら消す）。
        ''' </summary>
        Public Sub Normalize()
            ' 手で書き換えた大きな値・負の値は収める（画面の用意がやり直しになる。B-QA-01）
            FilePanelWidth = SplitLayout.ClampLogical(FilePanelWidth)
            TocWidth = SplitLayout.ClampLogical(TocWidth)
            If Window IsNot Nothing AndAlso (Window.Width > SplitLayout.MaxLogicalSize * 2 OrElse Window.Height > SplitLayout.MaxLogicalSize * 2) Then Window = Nothing
            If String.IsNullOrWhiteSpace(CustomCss) Then
                CustomCss = Nothing
                Return
            End If
            Dim location As Documents.UserStyleLocation = Documents.UserStyleCatalog.SplitLegacyPath(CustomCss)
            If location Is Nothing Then Return
            StylesFolder = location.Folder
            UserStyle = location.Name
            CustomCss = Nothing
        End Sub

    End Class

End Namespace
