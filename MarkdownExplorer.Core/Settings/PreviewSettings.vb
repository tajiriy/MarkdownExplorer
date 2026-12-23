Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Logging
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Namespace Settings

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

End Namespace
