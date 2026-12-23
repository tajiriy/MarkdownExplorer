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

End Namespace
