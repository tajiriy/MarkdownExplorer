Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Logging
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Namespace Settings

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

End Namespace
