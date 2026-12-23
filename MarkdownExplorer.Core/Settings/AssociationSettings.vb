Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Logging
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Namespace Settings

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

End Namespace
