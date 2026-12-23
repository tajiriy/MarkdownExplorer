Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Logging
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Namespace Settings

    ''' <summary>全般の設定（02 §10）。</summary>
    Public NotInheritable Class GeneralSettings

        ''' <summary>Markdown として扱う拡張子（02 §1。小文字、先頭に「.」）。</summary>
        Public Property MarkdownExtensions As New List(Of String) From {".md", ".markdown", ".mdown", ".mkd"}

        ''' <summary>
        ''' ログの詳細度（04 §12。Info か Debug）。設定ファイルには名前で書き、知らない名前は Info として扱う（この 1 項目のために、設定のファイル全体を
        ''' 「壊れている」にしない。B-QA-05）。
        ''' </summary>
        <JsonIgnore>
        Public Property LogLevel As LogLevel
            Get
                If String.IsNullOrWhiteSpace(LogLevelName) Then Return LogLevel.Info
                For Each candidate As String In [Enum].GetNames(GetType(LogLevel))
                    If String.Equals(candidate, LogLevelName.Trim(), StringComparison.OrdinalIgnoreCase) Then
                        Return DirectCast([Enum].Parse(GetType(LogLevel), candidate), LogLevel)
                    End If
                Next
                Return LogLevel.Info
            End Get
            Set(value As LogLevel)
                LogLevelName = value.ToString()
            End Set
        End Property

        <JsonProperty("LogLevel", NullValueHandling:=NullValueHandling.Ignore)>
        Private Property LogLevelName As String = LogLevel.Info.ToString()

        ''' <summary>画面のフォントの名前（02 §10、M4-12。既定は Meiryo UI。<see cref="UiFont"/>）。設定のエクスポート・インポートに含める。</summary>
        Public Property UiFontFamily As String = UiFont.DefaultFamily

        ''' <summary>画面のフォントの大きさ（pt。8〜12。既定 9。M4-12）。</summary>
        Public Property UiFontSize As Single = UiFont.DefaultSize

        ''' <summary>
        ''' ビューワのウィンドウを使い回す（02 §7.3・§10。05 §3 の Q1。M2-50a）。既定は使い回す（最後にアクティブだったビューワで開く）。OFF なら、ビューワの外
        ''' （エクスプローラの一覧・プレビュー・検索結果など）から開く Markdown を、毎回新しいビューワで開く（ビューワの中のリンク・ファイルパネルは、そのビューワで開く）。
        ''' 設定の画面は M3。
        ''' </summary>
        Public Property ReuseViewerWindow As Boolean = True

        ''' <summary>
        ''' 起動時のフォルダ（固定。02 §10。M3-41）。Nothing なら前回のフォルダ（既定）。端末ごとの値（設定のインポートでは今の値を残す。02 §10）。
        ''' </summary>
        Public Property StartupFolder As String

        ''' <summary>
        ''' 起動時に新しい版を確かめる（02 §11.1。M4-62）。既定は OFF（OFF のときは「今すぐ確かめる」を押したとき以外は接続しない）。端末ごとの値
        ''' （設定の取り込みで写さない。2026-12-07 にユーザーが決めた）。
        ''' </summary>
        Public Property CheckForUpdates As Boolean

        ''' <summary>
        ''' 起動時の確認で知らせない版（「この版を飛ばす」。<c>X.Y.Z</c>。02 §11.2）。Nothing なら飛ばさない。端末ごとの値。設定ウィンドウの適用は書かない
        ''' （更新のダイアログだけが書く）。
        ''' </summary>
        Public Property SkippedUpdateVersion As String

        ''' <summary>
        ''' 更新の取得元を配布フォルダ（<see cref="UpdateFolder"/>）にする（02 §11.5。M4-90）。既定は GitHub のリリース（False）。端末ごとの値（設定の取り込みで
        ''' 写さない。他人の設定ファイルで取得元を替えさせないため。07 §1 の 327）。
        ''' </summary>
        Public Property UpdateFromFolder As Boolean

        ''' <summary>
        ''' 配布フォルダ（02 §11.5。社内の共有フォルダなど。ドライブか UNC の絶対パス）。Nothing なら指定しない。取得元が配布フォルダなら確かめる先、GitHub なら
        ''' 更新するときに zip を写す先。端末ごとの値。手で書き換えた使えない形は、そのまま残す（確かめるときに読めないとする）。
        ''' </summary>
        Public Property UpdateFolder As String

        ''' <summary>
        ''' 設定の画面に入力した配布フォルダをそろえる（02 §11.5）。スタイルのフォルダの欄と同じ決まり（<see cref="Documents.UserStyleCatalog.NormalizeFolderSetting"/>）:
        ''' 前後の空白と引用符を除き、区切りを「\」に、末尾の区切りを除いた形。空なら空の文字列。ドライブか UNC の絶対パスでない・<c>\\?\</c>・<c>\\.\</c> の形・
        ''' パスに使えない文字があるなら Nothing。フォルダがあるかは確かめない。
        ''' </summary>
        Public Shared Function NormalizeUpdateFolder(text As String) As String
            Return Documents.UserStyleCatalog.NormalizeFolderSetting(text)
        End Function

        ''' <summary>
        ''' 設定の画面に入力した起動時のフォルダをそろえる（M3-41）。前後の空白と引用符を除き、区切りを「\」に、末尾の区切りを除いた形にする。空なら空の文字列。
        ''' 絶対パスでない・<c>\\?\</c>・<c>\\.\</c> の形なら Nothing。フォルダがあるかは確かめない（起動のときに確かめる。つながっていない NAS の場所も指定できる）。
        ''' </summary>
        Public Shared Function NormalizeStartupFolder(text As String) As String
            Dim path As String = If(text, "").Trim().Trim(""""c).Trim()
            If path.Length = 0 Then Return ""
            If path.StartsWith("\\?\", StringComparison.Ordinal) OrElse path.StartsWith("\\.\", StringComparison.Ordinal) Then Return Nothing
            Return FileSystem.FolderPath.Normalize(path)
        End Function

        ''' <summary>この版が知らない項目（そのまま書き戻す）。</summary>
        <JsonExtensionData>
        Public Property Unknown As IDictionary(Of String, JToken)

        ''' <summary>
        ''' 拡張子を小文字・先頭に「.」の形にそろえ、空の要素と重複を除く。すべて空なら既定値に戻す。
        ''' ログの詳細度は Info と Debug だけを使う（それ以外なら Info）。起動時のフォルダは、空なら前回のフォルダ（Nothing）。
        ''' </summary>
        Public Sub Normalize()
            If String.IsNullOrWhiteSpace(StartupFolder) Then StartupFolder = Nothing
            SkippedUpdateVersion = If(String.IsNullOrWhiteSpace(SkippedUpdateVersion), Nothing, SkippedUpdateVersion.Trim())
            If String.IsNullOrWhiteSpace(UpdateFolder) Then UpdateFolder = Nothing
            MarkdownExtensions = ExtensionLists.Normalize(MarkdownExtensions, New GeneralSettings().MarkdownExtensions)
            If LogLevel <> LogLevel.Info AndAlso LogLevel <> LogLevel.Debug Then LogLevel = LogLevel.Info
            UiFontFamily = UiFont.NormalizeFamily(UiFontFamily)
            UiFontSize = UiFont.ClampSize(UiFontSize)
        End Sub

    End Class

End Namespace
