Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Logging
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Namespace Settings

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

End Namespace
