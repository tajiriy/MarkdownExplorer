Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Logging
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Namespace Settings

    ''' <summary>
    ''' アプリの設定（02 §10）。<c>settings.json</c> に保存する。項目は、使う機能のタスクで足していく。
    ''' 知らない項目（新しい版で足された項目など）は <see cref="Unknown"/> に入れて、保存するときにそのまま書き戻す
    ''' （古い版で開いて保存しても、新しい版の設定を失わないため）。
    ''' </summary>
    Public NotInheritable Class AppSettings

        ''' <summary>設定のファイルの形の版。形を変えたら上げ、読み込み時に移し替える。</summary>
        Public Const CurrentVersion As Integer = 1

        ''' <summary>
        ''' このファイルの形の版。新しい版で書かれたファイル（この版より大きい）を読んだときは、その値と知らない項目をそのまま書き戻す
        ''' （古い版で開いて保存しても、新しい版で開き直せるようにするため）。
        ''' </summary>
        Public Property Version As Integer = CurrentVersion

        ''' <summary>全般（02 §10）。</summary>
        Public Property General As New GeneralSettings()

        ''' <summary>エクスプローラウィンドウ（02 §5）。</summary>
        Public Property Explorer As New ExplorerSettings()

        ''' <summary>検索（02 §3、§10）。</summary>
        Public Property Search As New SearchSettings()

        ''' <summary>クイックアクセス（02 §4、§10 の「クイックアクセス」。M3-36）。</summary>
        Public Property QuickAccess As New QuickAccessSettings()

        ''' <summary>索引（02 §2。ルートと除外ルール）。</summary>
        Public Property Indexing As New IndexingSettings()

        ''' <summary>Markdown の表示（プレビュー・ビューワ。02 §7.5、§10 の「ビューワ」）。</summary>
        Public Property Viewer As New ViewerSettings()

        ''' <summary>プレビューペイン（02 §6、§10 の「プレビュー」）。</summary>
        Public Property Preview As New PreviewSettings()

        ''' <summary>外部アプリ（外部エディタ。02 §8、§10 の「外部アプリ」。M2-53）。</summary>
        Public Property ExternalApps As New ExternalAppsSettings()

        ''' <summary>.md の関連付け（02 §9、§10 の「関連付け」。M2-61）。</summary>
        Public Property Association As New AssociationSettings()

        ''' <summary>PDF 出力（02 §7.6。M4-39。「PDF に出力」ウィンドウで保存したときに覚える）。</summary>
        Public Property PdfExport As New PdfExportSettings()

        ''' <summary>この版が知らない項目（そのまま書き戻す）。</summary>
        <JsonExtensionData>
        Public Property Unknown As IDictionary(Of String, JToken)

        ''' <summary>
        ''' 引数なしで起動したとき・新しいウィンドウ（<c>--new-window</c>）で開くフォルダ（02 §1・§10 の起動時のフォルダ。M3-41）。固定のフォルダ
        ''' （<see cref="GeneralSettings.StartupFolder"/>）があればそれ、なければ前回のフォルダ（<see cref="ExplorerSettings.LastFolder"/>）。どちらもなければ Nothing
        ''' （%USERPROFILE%）。
        ''' </summary>
        <JsonIgnore>
        Public ReadOnly Property InitialFolder As String
            Get
                Return If(General.StartupFolder, Explorer.LastFolder)
            End Get
        End Property

        ''' <summary>
        ''' 読み込んだ後に、値を使える形にそろえる（null と書かれた項目を既定値に戻す、リストの空の要素を除くなど）。
        ''' 手で編集されたファイルでも、使う所で NullReferenceException にならないようにするため。項目を足したら、ここでそろえる。
        ''' </summary>
        Public Sub Normalize()
            If General Is Nothing Then General = New GeneralSettings()
            General.Normalize()
            If Explorer Is Nothing Then Explorer = New ExplorerSettings()
            Explorer.Normalize()
            If Search Is Nothing Then Search = New SearchSettings()
            If QuickAccess Is Nothing Then QuickAccess = New QuickAccessSettings()
            QuickAccess.Normalize()
            If Indexing Is Nothing Then Indexing = New IndexingSettings()
            Indexing.Normalize()
            If Viewer Is Nothing Then Viewer = New ViewerSettings()
            Viewer.Normalize()
            If Preview Is Nothing Then Preview = New PreviewSettings()
            If ExternalApps Is Nothing Then ExternalApps = New ExternalAppsSettings()
            If Association Is Nothing Then Association = New AssociationSettings()
            Association.Normalize()
            Preview.Normalize()
            If PdfExport Is Nothing Then PdfExport = New PdfExportSettings()
            PdfExport.Normalize()
        End Sub

    End Class

    ''' <summary>プレビューペインの設定（02 §6、§10 の「プレビュー」）。</summary>
    Public NotInheritable Class PreviewSettings

        ''' <summary>
        ''' Markdown の中の外部の画像（https）を読み込む（02 §7.5。05 §3 の Q8。M2-28）。既定は読み込まない（選んだだけで外部へ要求が出て、開封を追跡されうるため）。
        ''' </summary>
        Public Property LoadExternalImages As Boolean

        ''' <summary>フォルダを選んだとき、中の README.md をプレビューする（02 §6.1。OFF なら中身の一覧。M2-36）。</summary>
        Public Property ShowFolderReadme As Boolean = True

        ''' <summary>
        ''' Office 等を OS のプレビューハンドラで表示する（02 §6.2・§10。既定 ON。OFF ならファイル情報と「開く」。07 §1 の 384。M4-131）。
        ''' </summary>
        Public Property UsePreviewHandlers As Boolean = True

        ''' <summary>
        ''' テキスト・コードとしてプレビューする拡張子（02 §6.2 の「テキスト・コード」。小文字、先頭に「.」。M2-32）。Markdown の拡張子は Markdown として出す。
        ''' </summary>
        Public Property TextExtensions As New List(Of String) From {
            ".txt", ".log", ".csv", ".tsv", ".json", ".xml", ".yaml", ".yml", ".ini", ".toml", ".config", ".vb", ".cs", ".js", ".mjs", ".ts",
            ".py", ".ps1", ".psm1", ".psd1", ".bat", ".cmd", ".sql", ".html", ".htm", ".css", ".sh", ".java", ".c", ".h", ".cpp", ".go", ".rs", ".rb", ".php"}

        ''' <summary>Markdown・テキストの表示の上限（KB）の下限・上限・既定（02 §6.1・§10。M3-38）。</summary>
        Public Const MinDisplayLimitKilobytes As Integer = 256
        Public Const MaxDisplayLimitKilobytes As Integer = 10 * 1024
        Public Const DefaultDisplayLimitKilobytes As Integer = 1024

        ''' <summary>
        ''' Markdown・テキストの表示の上限（KB。02 §6.1。既定 1 MB、256 KB〜10 MB）。Markdown はこれを超えるとプレビューせず、テキスト・コードは先頭のこの大きさまでを出す。
        ''' 範囲の外の値は、読むときに範囲に収める。
        ''' </summary>
        Public Property DisplayLimitKilobytes As Integer
            Get
                Return _displayLimitKilobytes
            End Get
            Set(value As Integer)
                _displayLimitKilobytes = Math.Max(MinDisplayLimitKilobytes, Math.Min(MaxDisplayLimitKilobytes, value))
            End Set
        End Property

        Private _displayLimitKilobytes As Integer = DefaultDisplayLimitKilobytes

        ''' <summary>表示の上限（バイト。<see cref="DisplayLimitKilobytes"/> から）。</summary>
        <JsonIgnore>
        Public ReadOnly Property DisplayLimitBytes As Long
            Get
                Return DisplayLimitKilobytes * 1024L
            End Get
        End Property

        ''' <summary>選んでから読み込むまでの待ち時間（ミリ秒）の下限・上限・既定（02 §6.1・§10。M3-38）。</summary>
        Public Const MinDelayMilliseconds As Integer = 0
        Public Const MaxDelayMilliseconds As Integer = 1000
        Public Const DefaultDelayMilliseconds As Integer = 150

        ''' <summary>
        ''' 選んでから読み込むまでの待ち時間（ミリ秒。02 §6.1。既定 150、0〜1,000）。↑↓ で素早く移ったときに、途中の項目を読み込まないため。範囲の外の値は、
        ''' 読むときに範囲に収める。
        ''' </summary>
        Public Property DelayMilliseconds As Integer
            Get
                Return _delayMilliseconds
            End Get
            Set(value As Integer)
                _delayMilliseconds = Math.Max(MinDelayMilliseconds, Math.Min(MaxDelayMilliseconds, value))
            End Set
        End Property

        Private _delayMilliseconds As Integer = DefaultDelayMilliseconds

        ''' <summary>待ち時間（<see cref="DelayMilliseconds"/> から）。</summary>
        <JsonIgnore>
        Public ReadOnly Property Delay As TimeSpan
            Get
                Return TimeSpan.FromMilliseconds(DelayMilliseconds)
            End Get
        End Property

        ''' <summary>表示の後もアプリを残す時間（分）の下限・上限・既定（02 §6.2・§10。07 §1 の 401。M4-145）。</summary>
        Public Const MinKeepHandlerMinutes As Integer = 0
        Public Const MaxKeepHandlerMinutes As Integer = 60
        Public Const DefaultKeepHandlerMinutes As Integer = 10

        ''' <summary>
        ''' OS のプレビューハンドラの表示を終えた後も、ハンドラ（Office のアプリ）を残して次の表示で使い回す時間（分。02 §6.2。既定 10、0〜60。0 なら残さない。
        ''' PC ごとの値。07 §1 の 401・402）。範囲の外の値は、読むときに範囲に収める。
        ''' </summary>
        Public Property KeepHandlerMinutes As Integer
            Get
                Return _keepHandlerMinutes
            End Get
            Set(value As Integer)
                _keepHandlerMinutes = Math.Max(MinKeepHandlerMinutes, Math.Min(MaxKeepHandlerMinutes, value))
            End Set
        End Property

        Private _keepHandlerMinutes As Integer = DefaultKeepHandlerMinutes

        ''' <summary>
        ''' Excel のプレビューの倍率（02 §6.2・§10。04 §8。M4-249。0 はファイルのまま、ほかは百分率）。プレビューの上の帯で選び、設定のページには出さない
        ''' （インポートでは変えない）。選べる値（<see cref="Preview.SheetZoom.Choices"/>）以外は、読むときに 0 にする。
        ''' </summary>
        Public Property SheetZoomPercent As Integer
            Get
                Return _sheetZoomPercent
            End Get
            Set(value As Integer)
                _sheetZoomPercent = Preview.SheetZoom.Normalize(value)
            End Set
        End Property

        Private _sheetZoomPercent As Integer = Preview.SheetZoom.AsSaved

        ''' <summary>この版が知らない項目（そのまま書き戻す）。</summary>
        <JsonExtensionData>
        Public Property Unknown As IDictionary(Of String, JToken)

        ''' <summary>拡張子を小文字・先頭に「.」の形にそろえ、空の要素と重複を除く。すべて空なら既定値に戻す。</summary>
        Public Sub Normalize()
            TextExtensions = ExtensionLists.Normalize(TextExtensions, New PreviewSettings().TextExtensions)
        End Sub

    End Class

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

    ''' <summary>拡張子の一覧のそろえ方（Markdown の拡張子・プレビューの対象の拡張子で共通）。</summary>
    Public NotInheritable Class ExtensionLists

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 設定の画面に入力した拡張子の並び（空白・「,」「;」「、」で区切る）を、小文字・先頭に「.」の形にそろえて返す（重複は除く。M3-38）。
        ''' 拡張子にできない語（「.」が 2 つ以上・ファイル名に使えない文字・「.」だけ）は invalid に入れ、返す一覧には入れない。
        ''' </summary>
        Public Shared Function Parse(text As String, invalid As List(Of String)) As List(Of String)
            If invalid Is Nothing Then Throw New ArgumentNullException(NameOf(invalid))
            Dim extensions As New List(Of String)()
            If String.IsNullOrWhiteSpace(text) Then Return extensions
            Dim separators As Char() = {" "c, ChrW(&H3000), ChrW(9), ChrW(13), ChrW(10), ","c, ";"c, "、"c, "，"c, "；"c}
            For Each token As String In text.Split(separators, StringSplitOptions.RemoveEmptyEntries)
                Dim normalized As String = token.Trim().ToLowerInvariant()
                If Not normalized.StartsWith(".", StringComparison.Ordinal) Then normalized = "." & normalized
                Dim body As String = normalized.Substring(1)
                If body.Length = 0 OrElse body.Contains(".") OrElse body.IndexOfAny(IO.Path.GetInvalidFileNameChars()) >= 0 Then
                    If Not invalid.Contains(token) Then invalid.Add(token)
                    Continue For
                End If
                If Not extensions.Contains(normalized) Then extensions.Add(normalized)
            Next
            Return extensions
        End Function

        ''' <summary>小文字・先頭に「.」の形にそろえ、空の要素と重複を除く。すべて空なら defaults に戻す。</summary>
        Friend Shared Function Normalize(list As IEnumerable(Of String), defaults As List(Of String)) As List(Of String)
            Dim extensions As New List(Of String)()
            If list IsNot Nothing Then
                For Each extension As String In list
                    If String.IsNullOrWhiteSpace(extension) Then Continue For
                    Dim normalized As String = extension.Trim().ToLowerInvariant()
                    If Not normalized.StartsWith(".", StringComparison.Ordinal) Then normalized = "." & normalized
                    If Not extensions.Contains(normalized) Then extensions.Add(normalized)
                Next
            End If
            Return If(extensions.Count = 0, defaults, extensions)
        End Function

    End Class

    ''' <summary>索引の設定（02 §2）。</summary>
    Public NotInheritable Class IndexingSettings

        ''' <summary>索引のルート（02 §2.2。M1-34）。包含関係にあるものは、内側がサブルートになる（<see cref="RootLayout"/>）。</summary>
        Public Property Roots As New List(Of IndexRoot)()

        ''' <summary>利用者が足した除外ルール（02 §2.3。推奨プリセットは <see cref="RulePresets"/> に持ち、ここには入れない）。</summary>
        Public Property Rules As New List(Of ExclusionRule)()

        ''' <summary>推奨プリセットのうち、OFF にしたカテゴリの ID（<see cref="PresetCategory.Id"/>。M1-33）。</summary>
        Public Property DisabledPresetCategories As New List(Of String)()

        ''' <summary>
        ''' 推奨プリセットのうち、OFF にした項目の ID（<see cref="PresetRule.Id"/>）。ここにない項目は ON（アプリの更新で足された項目も ON になる）。
        ''' 知らない ID（なくなった項目や、新しい版の項目）も、そのまま残す。
        ''' </summary>
        Public Property DisabledPresets As New List(Of String)()

        ''' <summary>
        ''' 初回セットアップを終えた（「後で」で閉じたときも。02 §2.2、M1-103）。設定ウィンドウでルートを足したときも終えたものとする（M1-100）。
        ''' </summary>
        Public Property SetupCompleted As Boolean

        ''' <summary>
        ''' 初回セットアップの前（終えた印がなく、ルートが 0 件）。この間は、索引のサービスがルートの項目を消さない（04 §4.6、M1-99a。ルートが 0 件の
        ''' 既定値で、残っている索引を消さないため。設定が壊れていた起動の後に既定値を保存したときも、次の起動でここに当たる）。
        ''' </summary>
        <JsonIgnore>
        Public ReadOnly Property NeedsSetup As Boolean
            Get
                Return Not SetupCompleted AndAlso (Roots Is Nothing OrElse Roots.Count = 0)
            End Get
        End Property

        ''' <summary>この版が知らない項目（そのまま書き戻す）。</summary>
        <JsonExtensionData>
        Public Property Unknown As IDictionary(Of String, JToken)

        Public Function IsPresetCategoryEnabled(categoryId As String) As Boolean
            Return DisabledPresetCategories Is Nothing OrElse Not DisabledPresetCategories.Contains(categoryId)
        End Function

        ''' <summary>カテゴリを ON／OFF する。カテゴリの中の項目ごとの ON／OFF はそのまま残る（カテゴリを ON に戻すと、元の状態に戻る）。</summary>
        Public Sub SetPresetCategoryEnabled(categoryId As String, enabled As Boolean)
            If DisabledPresetCategories Is Nothing Then DisabledPresetCategories = New List(Of String)()
            SetDisabled(DisabledPresetCategories, categoryId, Not enabled)
        End Sub

        ''' <summary>項目そのものが ON か（カテゴリの ON／OFF は見ない）。</summary>
        Public Function IsPresetEnabled(presetId As String) As Boolean
            Return DisabledPresets Is Nothing OrElse Not DisabledPresets.Contains(presetId)
        End Function

        Public Sub SetPresetEnabled(presetId As String, enabled As Boolean)
            If DisabledPresets Is Nothing Then DisabledPresets = New List(Of String)()
            SetDisabled(DisabledPresets, presetId, Not enabled)
        End Sub

        ''' <summary>推奨設定に戻す（プリセットをすべて ON にする。利用者が足したルールはそのまま。02 §2.3）。</summary>
        Public Sub ResetPresets()
            DisabledPresetCategories = New List(Of String)()
            DisabledPresets = New List(Of String)()
        End Sub

        ''' <summary>
        ''' 空の要素（null）を除く。使えないルール（書き方が正しくない・名前で指定した例外・知らない種類など。<see cref="ExclusionRule.IsValid"/>）は
        ''' 捨てずに残す（手で書いたルールを、次の保存で消さないため）。判定のとき（M1-30）に記録して飛ばす。
        ''' OFF にしたプリセットの ID は、空の要素と重複を除き、前後の空白を取る。
        ''' ルートは空の要素を除き、パスをそろえた形にする（使えないパスは、手で書いたものを消さないよう、そのまま残す）。
        ''' </summary>
        Public Sub Normalize()
            If Roots Is Nothing Then Roots = New List(Of IndexRoot)()
            Roots.RemoveAll(Function(root) root Is Nothing)
            For Each root As IndexRoot In Roots
                root.Normalize()
                Dim path As String = RootPath.Normalize(root.Path)
                If path IsNot Nothing Then root.Path = path
            Next
            If Rules Is Nothing Then Rules = New List(Of ExclusionRule)()
            Rules.RemoveAll(Function(rule) rule Is Nothing)
            DisabledPresetCategories = CleanIds(DisabledPresetCategories)
            DisabledPresets = CleanIds(DisabledPresets)
        End Sub

        Private Shared Sub SetDisabled(ids As List(Of String), id As String, disabled As Boolean)
            If String.IsNullOrWhiteSpace(id) Then Throw New ArgumentException("ID が空です。", NameOf(id))
            Dim trimmed As String = id.Trim()
            ids.RemoveAll(Function(item) item = trimmed)
            If disabled Then ids.Add(trimmed)
        End Sub

        Private Shared Function CleanIds(ids As List(Of String)) As List(Of String)
            Dim result As New List(Of String)()
            If ids Is Nothing Then Return result
            For Each id As String In ids
                If String.IsNullOrWhiteSpace(id) Then Continue For
                Dim trimmed As String = id.Trim()
                If Not result.Contains(trimmed) Then result.Add(trimmed)
            Next
            Return result
        End Function

    End Class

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

    ''' <summary>外部アプリの設定（02 §8・§10。M2-53）。設定の画面は M3。</summary>
    Public NotInheritable Class ExternalAppsSettings

        ''' <summary>
        ''' 外部エディタの実行ファイル（02 §8）。空なら、初めて使うときに既定を探して入れる（VS Code の <c>Code.exe</c>。なければメモ帳。
        ''' <see cref="FileSystem.ExternalEditor.Detect"/>）。
        ''' </summary>
        Public Property EditorPath As String

        ''' <summary>外部エディタの引数のテンプレート（<c>{path}</c>・<c>{line}</c> を置き換える。空なら <c>"{path}"</c>）。</summary>
        Public Property EditorArguments As String

        ''' <summary>
        ''' ターミナルの実行ファイル（02 §5.4・§10。M3-21）。空なら既定（Windows Terminal → PowerShell 7 → Windows PowerShell を、決まった場所で探す。
        ''' <see cref="FileSystem.TerminalCommand.DefaultCandidates"/>。探した結果は設定に残さない）。
        ''' </summary>
        Public Property TerminalPath As String

        ''' <summary>ターミナルの引数のテンプレート（<c>{path}</c> を開くフォルダのパスに置き換える。空なら引数なし。いつも開くフォルダを作業フォルダにする）。</summary>
        Public Property TerminalArguments As String

        ''' <summary>この版が知らない項目（そのまま書き戻す）。</summary>
        <JsonExtensionData>
        Public Property Unknown As IDictionary(Of String, JToken)

    End Class

    ''' <summary>.md の関連付けの設定（02 §9。M2-61）。</summary>
    Public NotInheritable Class AssociationSettings

        ''' <summary>
        ''' 関連付けに別の exe が登録されていても、起動のときに確かめない exe（「この exe では今後確認しない」を選んだもの。フルパス。開発中のビルドとリリース版を
        ''' 両方使うときに、毎回確かめが出ないように）。
        ''' </summary>
        Public Property IgnoredExePaths As New List(Of String)()

        ''' <summary>この版が知らない項目（そのまま書き戻す）。</summary>
        <JsonExtensionData>
        Public Property Unknown As IDictionary(Of String, JToken)

        ''' <summary>空の要素と重複（大文字小文字は区別しない）を除く。</summary>
        Public Sub Normalize()
            If IgnoredExePaths Is Nothing Then IgnoredExePaths = New List(Of String)()
            IgnoredExePaths = IgnoredExePaths.Where(Function(path) Not String.IsNullOrWhiteSpace(path)).
                                              Select(Function(path) path.Trim()).
                                              Distinct(StringComparer.OrdinalIgnoreCase).ToList()
        End Sub

    End Class

    ''' <summary>検索の設定（02 §3、§10）。</summary>
    Public NotInheritable Class SearchSettings

        ''' <summary>ひらがなとカタカナを区別しない（02 §3.5。既定 ON）。変えたら名前の索引を作り直す（04 §4.2）。</summary>
        Public Property UnifyKana As Boolean = True

        ''' <summary>
        ''' あいまい検索を使う（02 §3.6。既定 ON。名前の語が 3 文字以上のとき、部分一致の下に、区切り線で分けてあいまい一致を出す。M3-31）。
        ''' 設定画面の項目は M3-35。
        ''' </summary>
        Public Property FuzzySearch As Boolean = True

        ''' <summary>
        ''' 最後に使った検索モード（02 §3.2 の「前回のモード」。M1-84b）。すべてのウィンドウで共通。設定ファイルには名前で書き、知らない名前
        ''' （新しい版で足したモードなど）は「すべて」として扱う（名前はそのまま書き戻す）。起動時のモードを固定にする設定は M3-35 で足す。
        ''' </summary>
        <JsonIgnore>
        Public Property LastMode As Search.SearchMode
            Get
                If String.IsNullOrWhiteSpace(LastModeName) Then Return Search.SearchMode.All
                For Each candidate As String In [Enum].GetNames(GetType(Search.SearchMode))
                    If String.Equals(candidate, LastModeName.Trim(), StringComparison.OrdinalIgnoreCase) Then
                        Return DirectCast([Enum].Parse(GetType(Search.SearchMode), candidate), Search.SearchMode)
                    End If
                Next
                Return Search.SearchMode.All
            End Get
            Set(value As Search.SearchMode)
                LastModeName = value.ToString()
            End Set
        End Property

        <JsonProperty("LastMode", NullValueHandling:=NullValueHandling.Ignore)>
        Private Property LastModeName As String

        ''' <summary>
        ''' 最後に選んだ検索の範囲（02 §3.3 の「前回の範囲」。M4-03）。新しいエクスプローラウィンドウ・タブはこの範囲から始める。設定のページには出さない
        ''' （設定のインポートでは今の値を残す）。設定ファイルには名前で書き、知らない名前は「全体」として扱う（名前はそのまま書き戻す）。
        ''' </summary>
        <JsonIgnore>
        Public Property LastScope As Search.SearchScope
            Get
                If String.IsNullOrWhiteSpace(LastScopeName) Then Return Search.SearchScope.All
                For Each candidate As String In [Enum].GetNames(GetType(Search.SearchScope))
                    If String.Equals(candidate, LastScopeName.Trim(), StringComparison.OrdinalIgnoreCase) Then
                        Return DirectCast([Enum].Parse(GetType(Search.SearchScope), candidate), Search.SearchScope)
                    End If
                Next
                Return Search.SearchScope.All
            End Get
            Set(value As Search.SearchScope)
                LastScopeName = value.ToString()
            End Set
        End Property

        <JsonProperty("LastScope", NullValueHandling:=NullValueHandling.Ignore)>
        Private Property LastScopeName As String

        ''' <summary>
        ''' 起動時のモード（02 §3.2 の「前回のモード」か「固定のモード」。M3-35）。Nothing なら前回のモード（<see cref="LastMode"/>）。設定ファイルには名前で書き
        ''' （前回のモードなら項目を書かない）、知らない名前（新しい版で足したモードなど）は前回のモードとして扱う（名前はそのまま書き戻す）。
        ''' </summary>
        <JsonIgnore>
        Public Property StartupMode As Search.SearchMode?
            Get
                If String.IsNullOrWhiteSpace(StartupModeName) Then Return Nothing
                For Each candidate As String In [Enum].GetNames(GetType(Search.SearchMode))
                    If String.Equals(candidate, StartupModeName.Trim(), StringComparison.OrdinalIgnoreCase) Then
                        Return DirectCast([Enum].Parse(GetType(Search.SearchMode), candidate), Search.SearchMode)
                    End If
                Next
                Return Nothing
            End Get
            Set(value As Search.SearchMode?)
                StartupModeName = If(value.HasValue, value.Value.ToString(), Nothing)
            End Set
        End Property

        <JsonProperty("StartupMode", NullValueHandling:=NullValueHandling.Ignore)>
        Private Property StartupModeName As String

        ''' <summary>新しく開くエクスプローラウィンドウの検索モード（固定のモードがあればそれ、なければ前回のモード）。</summary>
        <JsonIgnore>
        Public ReadOnly Property InitialMode As Search.SearchMode
            Get
                Dim fixedMode As Search.SearchMode? = StartupMode
                Return If(fixedMode.HasValue, fixedMode.Value, LastMode)
            End Get
        End Property

        ''' <summary>最大表示件数の下限・上限・既定（02 §10。M3-35）。</summary>
        Public Const MinResultLimit As Integer = 100
        Public Const MaxResultLimit As Integer = 10000
        Public Const DefaultResultLimit As Integer = 1000

        ''' <summary>
        ''' 検索結果の最大表示件数（02 §3.1・§3.9・§10。名前検索と本文検索の両方。既定 1,000 件、<see cref="MinResultLimit"/>〜<see cref="MaxResultLimit"/>。
        ''' 範囲の外の値は、読むときに範囲に収める）。
        ''' </summary>
        Public Property ResultLimit As Integer
            Get
                Return _resultLimit
            End Get
            Set(value As Integer)
                _resultLimit = Math.Max(MinResultLimit, Math.Min(MaxResultLimit, value))
            End Set
        End Property

        Private _resultLimit As Integer = DefaultResultLimit

        ''' <summary>この版が知らない項目（そのまま書き戻す）。</summary>
        <JsonExtensionData>
        Public Property Unknown As IDictionary(Of String, JToken)

    End Class

    ''' <summary>
    ''' クイックアクセスの設定（02 §4.3・§4.4・§10 の「クイックアクセス」。M3-36）。表示件数はサイドバーと候補表示（02 §3.1）の両方に効く（07 §1 #184）。
    ''' 範囲の外の値は、読むときに範囲に収める。
    ''' </summary>
    Public NotInheritable Class QuickAccessSettings

        ''' <summary>表示件数の下限・上限（02 §10）。</summary>
        Public Const MinCount As Integer = 5
        Public Const MaxCount As Integer = 50

        ''' <summary>「よく使う」の表示件数の既定（02 §4.3 の上位 15 件）。</summary>
        Public Const DefaultFrequentCount As Integer = 15

        ''' <summary>「最近使った」の表示件数の既定（02 §4.4 の最新 20 件）。</summary>
        Public Const DefaultRecentCount As Integer = 20

        ''' <summary>半減期（日）の下限・上限・既定（02 §4.3）。</summary>
        Public Const MinHalfLifeDays As Integer = 1
        Public Const MaxHalfLifeDays As Integer = 90
        Public Const DefaultHalfLifeDays As Integer = 14

        ''' <summary>「よく使う」の表示件数（<see cref="MinCount"/>〜<see cref="MaxCount"/>）。</summary>
        Public Property FrequentCount As Integer
            Get
                Return _frequentCount
            End Get
            Set(value As Integer)
                _frequentCount = Clamp(value, MinCount, MaxCount)
            End Set
        End Property

        Private _frequentCount As Integer = DefaultFrequentCount

        ''' <summary>「最近使った」の表示件数（<see cref="MinCount"/>〜<see cref="MaxCount"/>）。</summary>
        Public Property RecentCount As Integer
            Get
                Return _recentCount
            End Get
            Set(value As Integer)
                _recentCount = Clamp(value, MinCount, MaxCount)
            End Set
        End Property

        Private _recentCount As Integer = DefaultRecentCount

        ''' <summary>
        ''' 「よく使う」のスコアの半減期（日。<see cref="MinHalfLifeDays"/>〜<see cref="MaxHalfLifeDays"/>）。変えると、それまでのスコアも新しい半減期で減っていく
        ''' （<see cref="QuickAccess.UsageStore.HalfLife"/>）。
        ''' </summary>
        Public Property HalfLifeDays As Integer
            Get
                Return _halfLifeDays
            End Get
            Set(value As Integer)
                _halfLifeDays = Clamp(value, MinHalfLifeDays, MaxHalfLifeDays)
            End Set
        End Property

        Private _halfLifeDays As Integer = DefaultHalfLifeDays

        ''' <summary>半減期（<see cref="HalfLifeDays"/> の日数）。</summary>
        <JsonIgnore>
        Public ReadOnly Property HalfLife As TimeSpan
            Get
                Return TimeSpan.FromDays(HalfLifeDays)
            End Get
        End Property

        ''' <summary>
        ''' この場所の履歴を記録しない（02 §4.5。M3-37）: この場所と配下を使っても、よく使う・最近使ったに記録しない。端末ごとの値（設定のインポートでは
        ''' 今の値を残す。02 §10）。読むときに空の要素を除く。書き換えるときは、新しいリストを入れる（ほかのスレッドが読んでいる間に、中身を変えない）。
        ''' </summary>
        Public Property ExcludedLocations As New List(Of String)()

        ''' <summary>読み込んだ後に、値を使える形にそろえる（null を空のリストに、空の要素を除く）。</summary>
        Public Sub Normalize()
            ExcludedLocations = If(ExcludedLocations, New List(Of String)()).Where(Function(location) Not String.IsNullOrWhiteSpace(location)).ToList()
        End Sub

        ''' <summary>この版が知らない項目（そのまま書き戻す）。</summary>
        <JsonExtensionData>
        Public Property Unknown As IDictionary(Of String, JToken)

        Private Shared Function Clamp(value As Integer, minimum As Integer, maximum As Integer) As Integer
            Return Math.Max(minimum, Math.Min(maximum, value))
        End Function

    End Class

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
