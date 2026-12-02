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

        ''' <summary>この版が知らない項目（そのまま書き戻す）。</summary>
        <JsonExtensionData>
        Public Property Unknown As IDictionary(Of String, JToken)

        ''' <summary>
        ''' 読み込んだ後に、値を使える形にそろえる（null と書かれた項目を既定値に戻す、リストの空の要素を除くなど）。
        ''' 手で編集されたファイルでも、使う所で NullReferenceException にならないようにするため。項目を足したら、ここでそろえる。
        ''' </summary>
        Public Sub Normalize()
            If General Is Nothing Then General = New GeneralSettings()
            General.Normalize()
            If Explorer Is Nothing Then Explorer = New ExplorerSettings()
        End Sub

    End Class

    ''' <summary>全般の設定（02 §10）。</summary>
    Public NotInheritable Class GeneralSettings

        ''' <summary>Markdown として扱う拡張子（02 §1。小文字、先頭に「.」）。</summary>
        Public Property MarkdownExtensions As New List(Of String) From {".md", ".markdown", ".mdown", ".mkd"}

        ''' <summary>ログの詳細度（04 §12。Info か Debug）。</summary>
        Public Property LogLevel As LogLevel = LogLevel.Info

        ''' <summary>この版が知らない項目（そのまま書き戻す）。</summary>
        <JsonExtensionData>
        Public Property Unknown As IDictionary(Of String, JToken)

        ''' <summary>
        ''' 拡張子を小文字・先頭に「.」の形にそろえ、空の要素と重複を除く。すべて空なら既定値に戻す。
        ''' ログの詳細度は Info と Debug だけを使う（それ以外なら Info）。
        ''' </summary>
        Public Sub Normalize()
            Dim extensions As New List(Of String)()
            If MarkdownExtensions IsNot Nothing Then
                For Each extension As String In MarkdownExtensions
                    If String.IsNullOrWhiteSpace(extension) Then Continue For
                    Dim normalized As String = extension.Trim().ToLowerInvariant()
                    If Not normalized.StartsWith(".", StringComparison.Ordinal) Then normalized = "." & normalized
                    If Not extensions.Contains(normalized) Then extensions.Add(normalized)
                Next
            End If
            MarkdownExtensions = If(extensions.Count = 0, New GeneralSettings().MarkdownExtensions, extensions)
            If LogLevel <> LogLevel.Info AndAlso LogLevel <> LogLevel.Debug Then LogLevel = LogLevel.Info
        End Sub

    End Class

    ''' <summary>エクスプローラウィンドウの設定（02 §5）。すべてのウィンドウで共通。</summary>
    Public NotInheritable Class ExplorerSettings

        ''' <summary>隠し・システムの項目を一覧に出す（02 §5.2、Ctrl+H。M1-21）。既定は出さない（標準エクスプローラと同じ）。</summary>
        Public Property ShowHidden As Boolean

        ''' <summary>この版が知らない項目（そのまま書き戻す）。</summary>
        <JsonExtensionData>
        Public Property Unknown As IDictionary(Of String, JToken)

    End Class

End Namespace
