Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Namespace Settings

    ''' <summary>設定のファイルを取り込めなかったわけ（M3-45）。</summary>
    Public Enum SettingsImportProblem
        ''' <summary>取り込める。</summary>
        None
        ''' <summary>JSON として読めない（壊れている・ほかの形式）。</summary>
        Unreadable
        ''' <summary>設定のファイルではない（<c>General</c> も <c>Indexing</c> もない。ピンの書き出しなど）。</summary>
        NotSettings
        ''' <summary>索引のルートが <see cref="SettingsTransfer.MaxImportedRoots"/> 件を超える（確かめで、数万の問い合わせを投げないため）。</summary>
        TooManyRoots
    End Enum

    ''' <summary>設定のファイルを読んだ結果（M3-45）。</summary>
    Public NotInheritable Class SettingsImportResult

        Public Sub New(settings As AppSettings, problem As SettingsImportProblem, Optional hasIndexing As Boolean = False)
            Me.Settings = settings
            Me.Problem = problem
            Me.HasIndexing = hasIndexing
        End Sub

        ''' <summary>読んだ設定（取り込めなければ Nothing）。</summary>
        Public ReadOnly Property Settings As AppSettings

        Public ReadOnly Property Problem As SettingsImportProblem

        ''' <summary>ファイルに索引の項目（<c>Indexing</c>）がある（なければ、索引は比べず、取り込まない）。</summary>
        Public ReadOnly Property HasIndexing As Boolean

    End Class

    ''' <summary>設定を取り込むときの、索引のルート・除外ルールの差分（1 つの確かめで出す。02 §10。M3-45）。パスはそろえた形。</summary>
    Public NotInheritable Class IndexingImportChanges

        Public Sub New(added As IReadOnlyList(Of String), removed As IReadOnlyList(Of String), disabled As IReadOnlyList(Of String), changed As IReadOnlyList(Of String),
                       rulesChanged As Boolean)
            AddedRoots = added
            RemovedRoots = removed
            DisabledRoots = disabled
            ChangedRoots = changed
            Me.RulesChanged = rulesChanged
        End Sub

        ''' <summary>足すルート（今の設定にない）。</summary>
        Public ReadOnly Property AddedRoots As IReadOnlyList(Of String)

        ''' <summary>外すルート（取り込む設定にない。索引から消える）。</summary>
        Public ReadOnly Property RemovedRoots As IReadOnlyList(Of String)

        ''' <summary>無効にするルート（今は有効で、取り込む設定では無効）。</summary>
        Public ReadOnly Property DisabledRoots As IReadOnlyList(Of String)

        ''' <summary>そのほかの設定（深さ・再スキャン・監視など）が変わるルート。</summary>
        Public ReadOnly Property ChangedRoots As IReadOnlyList(Of String)

        ''' <summary>除外ルール（独自のルール・推奨プリセットの ON／OFF）が変わる。</summary>
        Public ReadOnly Property RulesChanged As Boolean

        ''' <summary>変わるものがない。</summary>
        Public ReadOnly Property IsEmpty As Boolean
            Get
                Return AddedRoots.Count = 0 AndAlso RemovedRoots.Count = 0 AndAlso DisabledRoots.Count = 0 AndAlso ChangedRoots.Count = 0 AndAlso Not RulesChanged
            End Get
        End Property

    End Class

    ''' <summary>設定のインポートで値が変わる項目 1 つ（今 → 取り込む値。S-15）。</summary>
    Public NotInheritable Class SettingsItemChange

        Public Sub New(label As String, before As String, after As String)
            Me.Label = label
            Me.Before = before
            Me.After = after
        End Sub

        Public ReadOnly Property Label As String
        Public ReadOnly Property Before As String
        Public ReadOnly Property After As String

        ''' <summary>「項目: 今 → 取り込む値」。</summary>
        Public Overrides Function ToString() As String
            Return Label & ": " & Before & " → " & After
        End Function

    End Class

    ''' <summary>
    ''' 設定のエクスポート／インポート（02 §10。07 §1 #182。M3-45）。書き出すのは適用済みの設定そのもの。取り込むのは、設定ウィンドウのページに出る項目だけで
    ''' （置き換えで取り込み、項目ごとには選ばない）、ページに出ない値・端末ごとの値・ファイルの中の知らない項目は、今の値を残す。
    ''' </summary>
    Public NotInheritable Class SettingsTransfer

        Private Sub New()
        End Sub

        ''' <summary>取り込める索引のルートの数の上限（超えるファイルは何も取り込まずに知らせる）。</summary>
        Public Const MaxImportedRoots As Integer = 200

        ''' <summary>書き出す文（適用済みの設定の JSON。設定のファイルと同じ形）。</summary>
        Public Shared Function Export(settings As AppSettings) As String
            If settings Is Nothing Then Throw New ArgumentNullException(NameOf(settings))
            Return SettingsSerializer.Serialize(settings)
        End Function

        ''' <summary>
        ''' 取り込むファイルの中身を読む。JSON のオブジェクトとして読めなければ <see cref="SettingsImportProblem.Unreadable"/>、<c>General</c> も <c>Indexing</c> も
        ''' なければ <see cref="SettingsImportProblem.NotSettings"/>（ピンの書き出しなど、形式の違うファイル）。
        ''' </summary>
        Public Shared Function Parse(json As String) As SettingsImportResult
            If String.IsNullOrWhiteSpace(json) Then Return New SettingsImportResult(Nothing, SettingsImportProblem.Unreadable)
            Dim root As JObject
            Try
                root = TryCast(JToken.Parse(json), JObject)
            Catch ex As JsonException
                Return New SettingsImportResult(Nothing, SettingsImportProblem.Unreadable)
            End Try
            If root Is Nothing Then Return New SettingsImportResult(Nothing, SettingsImportProblem.Unreadable)
            If root.Property("General", StringComparison.OrdinalIgnoreCase) Is Nothing AndAlso root.Property("Indexing", StringComparison.OrdinalIgnoreCase) Is Nothing Then
                Return New SettingsImportResult(Nothing, SettingsImportProblem.NotSettings)
            End If
            Dim hasIndexing As Boolean = root.Property("Indexing", StringComparison.OrdinalIgnoreCase) IsNot Nothing
            Try
                Dim parsed As AppSettings = SettingsSerializer.Deserialize(json)
                If hasIndexing AndAlso parsed.Indexing IsNot Nothing AndAlso parsed.Indexing.Roots IsNot Nothing AndAlso parsed.Indexing.Roots.Count > MaxImportedRoots Then
                    Return New SettingsImportResult(Nothing, SettingsImportProblem.TooManyRoots)
                End If
                Return New SettingsImportResult(parsed, SettingsImportProblem.None, hasIndexing)
            Catch ex As Exception When TypeOf ex Is JsonException OrElse TypeOf ex Is SettingsFormatException
                ' 型・値の形が違う（{"General": 5} など。読み込みは SettingsFormatException に包んで投げる）
                Return New SettingsImportResult(Nothing, SettingsImportProblem.Unreadable)
            End Try
        End Function

        ''' <summary>
        ''' 今の設定（current）の写しに、取り込む設定（imported）のページに出る項目を重ねた設定を返す（current は変えない）。includeIndexing が False なら、
        ''' 索引のルート・除外ルールも今のまま。今のまま残すもの:
        ''' - 端末ごとの値: 起動時のフォルダ、外部エディタ・ターミナル、起動のときに確かめない exe、独自 CSS のパス、記録しない場所、ウィンドウの位置・大きさ・分割・
        '''   列の幅・倍率・パネルの表示、プレビューの位置（M4-81）、OS のプレビューハンドラで表示するか（M4-131）、前回のフォルダ、ペインの並べ方とペイン 2・3 のフォルダ（M4-170）、更新の確認・飛ばした版・取得元・配布フォルダ（02 §11.5。M4-90）
        ''' - ページに出ない値: 隠しファイルの表示、前回の検索モード、前回の検索範囲、PDF 出力の設定（02 §7.6）、Excel のプレビューの倍率（02 §6.2。M4-249）、初回セットアップを
        '''   終えたか、知らない項目
        ''' </summary>
        Public Shared Function Merge(current As AppSettings, imported As AppSettings, includeIndexing As Boolean) As AppSettings
            If current Is Nothing Then Throw New ArgumentNullException(NameOf(current))
            If imported Is Nothing Then Throw New ArgumentNullException(NameOf(imported))
            Dim merged As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(current))
            Dim source As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(imported))
            ' 全般（起動時のフォルダは端末ごと）
            merged.General.MarkdownExtensions = source.General.MarkdownExtensions
            merged.General.LogLevel = source.General.LogLevel
            merged.General.ReuseViewerWindow = source.General.ReuseViewerWindow
            merged.General.UiFontFamily = source.General.UiFontFamily
            merged.General.UiFontSize = source.General.UiFontSize
            ' 検索（前回のモード・範囲はページに出ない）
            merged.Search.StartupMode = source.Search.StartupMode
            merged.Search.ResultLimit = source.Search.ResultLimit
            merged.Search.FuzzySearch = source.Search.FuzzySearch
            merged.Search.UnifyKana = source.Search.UnifyKana
            ' クイックアクセス（記録しない場所は端末ごと）
            merged.QuickAccess.FrequentCount = source.QuickAccess.FrequentCount
            merged.QuickAccess.RecentCount = source.QuickAccess.RecentCount
            merged.QuickAccess.HalfLifeDays = source.QuickAccess.HalfLifeDays
            ' サイドバーのよく使う・最近使ったに出す種類（クイックアクセスのページに出す。M4-60）
            merged.Explorer.FrequentKind = source.Explorer.FrequentKind
            merged.Explorer.RecentKind = source.Explorer.RecentKind
            ' サイドバーによく使う・最近使ったの節を出すか（クイックアクセスのページに出す。M4-279）
            merged.Explorer.ShowFrequentSection = source.Explorer.ShowFrequentSection
            merged.Explorer.ShowRecentSection = source.Explorer.ShowRecentSection
            ' サイドバーのツリーを表示中のフォルダまで開くか（クイックアクセスのページに出す。M4-161a）
            merged.Explorer.ExpandTreeToCurrentFolder = source.Explorer.ExpandTreeToCurrentFolder
            ' プレビュー
            merged.Preview.DisplayLimitKilobytes = source.Preview.DisplayLimitKilobytes
            merged.Preview.DelayMilliseconds = source.Preview.DelayMilliseconds
            merged.Preview.ShowFolderReadme = source.Preview.ShowFolderReadme
            merged.Preview.LoadExternalImages = source.Preview.LoadExternalImages
            merged.Preview.TextExtensions = source.Preview.TextExtensions
            ' OS のプレビューハンドラで表示するか（UsePreviewHandlers）と、表示の後もアプリを残す時間（KeepHandlerMinutes）は PC ごと（入っているアプリと
            ' メモリが PC ごとに違う。02 §10。M4-131・M4-145）。Excel のプレビューの倍率（SheetZoomPercent）はページに出ない
            ' ビューワ（独自 CSS のパスは端末ごと。ウィンドウの位置・パネル・倍率はページに出ない）
            merged.Viewer.Theme = source.Viewer.Theme
            merged.Viewer.Style = source.Viewer.Style
            merged.Viewer.FontFamily = source.Viewer.FontFamily
            merged.Viewer.FontSize = source.Viewer.FontSize
            merged.Viewer.HardLineBreaks = source.Viewer.HardLineBreaks
            merged.Viewer.LoadExternalImages = source.Viewer.LoadExternalImages
            ' 外部アプリ・関連付けのページの項目は、すべて端末ごと（今のまま）
            ' 索引（初回セットアップを終えたかはページに出ない）
            If includeIndexing Then
                merged.Indexing.Roots = source.Indexing.Roots
                merged.Indexing.Rules = source.Indexing.Rules
                merged.Indexing.DisabledPresetCategories = source.Indexing.DisabledPresetCategories
                merged.Indexing.DisabledPresets = source.Indexing.DisabledPresets
            End If
            Return merged
        End Function

        ''' <summary>
        ''' 取り込むと値が変わる項目を、「今 → 取り込む値」で並べる（<see cref="Merge"/> が取り込む項目だけ。索引のルート・除外ルールは含めない。S-15）。
        ''' 通信に関わる項目（外部の画像の読み込み）も並ぶ。
        ''' </summary>
        Public Shared Function CompareItems(current As AppSettings, imported As AppSettings) As List(Of SettingsItemChange)
            If current Is Nothing Then Throw New ArgumentNullException(NameOf(current))
            If imported Is Nothing Then Throw New ArgumentNullException(NameOf(imported))
            Dim merged As AppSettings = Merge(current, imported, includeIndexing:=False)
            Dim result As New List(Of SettingsItemChange)()
            Dim add As Action(Of String, Func(Of AppSettings, Object)) =
                Sub(label, getter)
                    ' 変わるかは切る前の値で決める（表示は切るので、11 個目以降・80 文字より後だけの違いが見えなくなる）
                    Dim valueBefore As Object = getter(current)
                    Dim valueAfter As Object = getter(merged)
                    If RawText(valueBefore) = RawText(valueAfter) Then Return
                    Dim before As String = Describe(valueBefore)
                    Dim after As String = Describe(valueAfter)
                    ' 表示が同じになる違い（切った先だけが違う）は、利用者が気づけるように一言足す
                    If before = after Then after &= SameDisplayNote
                    result.Add(New SettingsItemChange(label, before, after))
                End Sub
            ' 通信に関わる項目は先頭に並べる（一覧が長くても見落とさないように）
            add("プレビューで外部の画像を読み込む", Function(x) x.Preview.LoadExternalImages)
            add("ビューワで外部の画像を読み込む", Function(x) x.Viewer.LoadExternalImages)
            add("Markdown の拡張子", Function(x) x.General.MarkdownExtensions)
            add("ログのレベル", Function(x) x.General.LogLevel)
            add("ビューワのウィンドウを使い回す", Function(x) x.General.ReuseViewerWindow)
            add("画面のフォント", Function(x) x.General.UiFontFamily)
            add("画面のフォントの大きさ", Function(x) x.General.UiFontSize)
            add("検索の起動時のモード", Function(x) x.Search.StartupMode)
            add("検索結果の上限", Function(x) x.Search.ResultLimit)
            add("あいまい検索", Function(x) x.Search.FuzzySearch)
            add("かなをそろえる", Function(x) x.Search.UnifyKana)
            add("よく使うの件数", Function(x) x.QuickAccess.FrequentCount)
            add("最近使ったの件数", Function(x) x.QuickAccess.RecentCount)
            add("使用実績の半減期（日）", Function(x) x.QuickAccess.HalfLifeDays)
            add("サイドバーのよく使うの種類", Function(x) x.Explorer.FrequentKind)
            add("サイドバーの最近使ったの種類", Function(x) x.Explorer.RecentKind)
            add("サイドバーによく使うの節を出す", Function(x) x.Explorer.ShowFrequentSection)
            add("サイドバーに最近使ったの節を出す", Function(x) x.Explorer.ShowRecentSection)
            add("ツリーを表示中のフォルダまで開く", Function(x) x.Explorer.ExpandTreeToCurrentFolder)
            add("プレビューの表示上限（KB）", Function(x) x.Preview.DisplayLimitKilobytes)
            add("プレビューの待ち時間（ミリ秒）", Function(x) x.Preview.DelayMilliseconds)
            add("フォルダの README を出す", Function(x) x.Preview.ShowFolderReadme)
            add("テキストとして出す拡張子", Function(x) x.Preview.TextExtensions)
            add("ビューワの配色", Function(x) x.Viewer.Theme)
            add("ビューワのスタイル", Function(x) x.Viewer.Style)
            add("ビューワのフォント", Function(x) x.Viewer.FontFamily)
            add("ビューワのフォントの大きさ", Function(x) x.Viewer.FontSize)
            add("ビューワで改行をそのまま出す", Function(x) x.Viewer.HardLineBreaks)
            Return result
        End Function

        ''' <summary>除外ルールを短く言う（「独自のルール n 個、OFF にしたプリセット m 個」。取り込みの確かめで、今と取り込む値を並べる）。</summary>
        Public Shared Function RulesSummary(settings As IndexingSettings) As String
            If settings Is Nothing Then Throw New ArgumentNullException(NameOf(settings))
            Dim culture As Globalization.CultureInfo = Globalization.CultureInfo.CurrentCulture
            Return String.Format(culture, "独自のルール {0:N0} 個、OFF にしたプリセット {1:N0} 個",
                                 If(settings.Rules, New List(Of ExclusionRule)()).Count,
                                 If(settings.DisabledPresets, New List(Of String)()).Count + If(settings.DisabledPresetCategories, New List(Of String)()).Count)
        End Function

        ''' <summary>1 項目の値の表示の長さの上限（文字数）。</summary>
        Private Const MaxDisplayLength As Integer = 80

        ''' <summary>一覧の値で、並べる要素の数の上限。</summary>
        Private Const MaxDisplayItems As Integer = 10

        ''' <summary>表示が同じなのに中身が違うときに、取り込む値の後ろに足す一言。</summary>
        Public Const SameDisplayNote As String = "（中身が違います）"

        ''' <summary>値を比べるための、切る前の文字列（一覧は要素を順のまま並べる。<see cref="Merge"/> は一覧をそのまま入れる）。</summary>
        Private Shared Function RawText(value As Object) As String
            If value Is Nothing Then Return ""
            Dim list As IEnumerable(Of String) = TryCast(value, IEnumerable(Of String))
            If list IsNot Nothing Then Return String.Join(ChrW(0), list.Select(Function(item) If(item, "")))
            Return Convert.ToString(value, Globalization.CultureInfo.InvariantCulture)
        End Function

        Private Shared Function Describe(value As Object) As String
            If value Is Nothing Then Return "（なし）"
            Dim list As IEnumerable(Of String) = TryCast(value, IEnumerable(Of String))
            If list IsNot Nothing Then
                Dim items As List(Of String) = list.ToList()
                If items.Count = 0 Then Return "（なし）"
                Dim shown As String = String.Join(" ", items.Take(MaxDisplayItems).Select(Function(item) SafeText(item)))
                If items.Count > MaxDisplayItems Then shown &= " ほか " & (items.Count - MaxDisplayItems).ToString(Globalization.CultureInfo.CurrentCulture) & " 個"
                Return Shorten(shown)
            End If
            If TypeOf value Is Boolean Then Return If(CBool(value), "ON", "OFF")
            Dim text As String = Convert.ToString(value, Globalization.CultureInfo.CurrentCulture)
            Return If(String.IsNullOrEmpty(text), "（なし）", Shorten(SafeText(text)))
        End Function

        ''' <summary>取り込むファイルの文字を表示するために、改行・制御文字・双方向の制御文字（U+200E・200F・202A〜202E・2066〜2069）を取り除く。</summary>
        Friend Shared Function SafeText(text As String) As String
            If text Is Nothing Then Return ""
            Dim builder As New Text.StringBuilder(text.Length)
            For Each c As Char In text
                If Char.IsControl(c) OrElse MarkdownExplorer.Core.FileSystem.BidiControls.IsBidiControl(c) Then Continue For
                builder.Append(c)
            Next
            Return builder.ToString()
        End Function

        ''' <summary>長ければ <see cref="MaxDisplayLength"/> 文字で「…」と切る（サロゲートペアの途中で切らない）。</summary>
        Private Shared Function Shorten(text As String) As String
            If text.Length <= MaxDisplayLength Then Return text
            Dim cut As Integer = MaxDisplayLength
            If Char.IsHighSurrogate(text(cut - 1)) Then cut -= 1
            Return text.Substring(0, cut) & "…"
        End Function

        ''' <summary>
        ''' 今の索引の設定（current）から、取り込む設定（imported）へ変えたときの差分（確かめに出す）。ルートはそろえたパス（<see cref="RootPath.Normalize"/>）で
        ''' 突き合わせる（大文字小文字は区別しない）。
        ''' </summary>
        Public Shared Function CompareIndexing(current As IndexingSettings, imported As IndexingSettings) As IndexingImportChanges
            If current Is Nothing Then Throw New ArgumentNullException(NameOf(current))
            If imported Is Nothing Then Throw New ArgumentNullException(NameOf(imported))
            Dim before As Dictionary(Of String, IndexRoot) = RootsByPath(current)
            Dim after As Dictionary(Of String, IndexRoot) = RootsByPath(imported)
            Dim added As New List(Of String)()
            Dim removed As New List(Of String)()
            Dim disabled As New List(Of String)()
            Dim changed As New List(Of String)()
            For Each pair As KeyValuePair(Of String, IndexRoot) In after
                Dim old As IndexRoot = Nothing
                If Not before.TryGetValue(pair.Key, old) Then
                    added.Add(pair.Key)
                ElseIf old.Enabled AndAlso Not pair.Value.Enabled Then
                    disabled.Add(pair.Key)
                ElseIf RootText(old) <> RootText(pair.Value) Then
                    changed.Add(pair.Key)
                End If
            Next
            For Each key As String In before.Keys
                If Not after.ContainsKey(key) Then removed.Add(key)
            Next
            Dim rulesChanged As Boolean = RulesText(current) <> RulesText(imported)
            Return New IndexingImportChanges(added, removed, disabled, changed, rulesChanged)
        End Function

        ''' <summary>
        ''' 取り込む設定の索引のルートのうち、追加の検査（02 §2.2）を当てるものを選ぶ（M3-45）: 今の設定にない（そろえたパスで比べる）ルートと、そろえられない
        ''' ルート（相対パス・<c>\\?\</c> の形など。検査で拒む）。同じルート（そろえたパスが同じ）の 2 つ目は duplicates に入れる（取り込まない）。どれも、
        ''' 取り込む設定の中のルートそのもの（参照）を返すので、呼び出し側は拒んだものを参照で除く。
        ''' </summary>
        Public Shared Function RootsToCheck(current As IndexingSettings, imported As IndexingSettings, duplicates As List(Of IndexRoot)) As List(Of IndexRoot)
            If current Is Nothing Then Throw New ArgumentNullException(NameOf(current))
            If imported Is Nothing Then Throw New ArgumentNullException(NameOf(imported))
            If duplicates Is Nothing Then Throw New ArgumentNullException(NameOf(duplicates))
            Dim existing As Dictionary(Of String, IndexRoot) = RootsByPath(current)
            Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            Dim result As New List(Of IndexRoot)()
            For Each root As IndexRoot In If(imported.Roots, New List(Of IndexRoot)())
                If root Is Nothing Then Continue For
                Dim path As String = If(root.Path, "").Trim()
                Dim key As String = If(path.StartsWith("\\?\", StringComparison.Ordinal) OrElse path.StartsWith("\\.\", StringComparison.Ordinal),
                                       Nothing, RootPath.Normalize(path))
                If key Is Nothing Then
                    result.Add(root)
                ElseIf Not seen.Add(key) Then
                    duplicates.Add(root)
                ElseIf Not existing.ContainsKey(key) Then
                    result.Add(root)
                End If
            Next
            Return result
        End Function

        ''' <summary>そろえたパス → ルート（設定の順。同じパスの 2 つ目と、ルートにできないパスは飛ばす）。</summary>
        Private Shared Function RootsByPath(settings As IndexingSettings) As Dictionary(Of String, IndexRoot)
            Dim result As New Dictionary(Of String, IndexRoot)(StringComparer.OrdinalIgnoreCase)
            For Each root As IndexRoot In If(settings.Roots, New List(Of IndexRoot)())
                If root Is Nothing Then Continue For
                Dim key As String = RootPath.Normalize(root.Path)
                If key IsNot Nothing AndAlso Not result.ContainsKey(key) Then result.Add(key, root)
            Next
            Return result
        End Function

        ''' <summary>ルートの設定を比べるための文（パスの書き方の違いは比べない）。</summary>
        Private Shared Function RootText(root As IndexRoot) As String
            Dim token As JObject = JObject.FromObject(root, JsonSerializer.CreateDefault())
            token.Remove("Path")
            Return token.ToString(Formatting.None)
        End Function

        ''' <summary>除外ルールを比べるための文（独自のルールと、推奨プリセットの ON／OFF）。</summary>
        Private Shared Function RulesText(settings As IndexingSettings) As String
            Return JsonConvert.SerializeObject(New Object() {settings.Rules, settings.DisabledPresetCategories, settings.DisabledPresets}, Formatting.None)
        End Function

    End Class

End Namespace
