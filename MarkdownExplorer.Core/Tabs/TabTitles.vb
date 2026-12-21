Imports MarkdownExplorer.Core.FileSystem

Namespace Tabs

    ''' <summary>
    ''' エクスプローラのタブの見出し（02 §5.1。07 §1 #252。M4-19）。フォルダはフォルダの名前（ドライブは <c>C:</c>、共有は共有の名前）、検索結果は
    ''' 「検索: クエリ」、候補表示は「よく使う・最近使った」。
    ''' </summary>
    Public NotInheritable Class TabTitles

        Private Sub New()
        End Sub

        ''' <summary>候補表示の見出し。</summary>
        Public Const Candidates As String = "よく使う・最近使った"

        ''' <summary>フォルダの見出し（空なら空の文字列。ドライブの一覧の印なら「ドライブ／ネットワーク」。02 §5.7。M4-266）。</summary>
        Public Shared Function ForFolder(path As String) As String
            If String.IsNullOrEmpty(path) Then Return ""
            If DriveListLocation.IsPath(path) Then Return DriveListLocation.DisplayName
            Dim name As String = FolderPath.GetName(path)
            If name IsNot Nothing Then Return name
            ' ドライブの直下（C:\ → C:）と共有の直下（\\server\share → share）
            Dim trimmed As String = path.TrimEnd("\"c)
            If trimmed.StartsWith("\\", StringComparison.Ordinal) Then
                Dim separator As Integer = trimmed.LastIndexOf("\"c)
                If separator >= 2 AndAlso separator < trimmed.Length - 1 Then Return trimmed.Substring(separator + 1)
            End If
            Return If(trimmed.Length > 0, trimmed, path)
        End Function

        ''' <summary>検索結果の見出し（「検索: クエリ」。前後の空白は除く）。</summary>
        Public Shared Function ForSearch(query As String) As String
            Return "検索: " & If(query, "").Trim()
        End Function

    End Class

End Namespace
