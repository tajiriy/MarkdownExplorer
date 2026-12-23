Namespace FileSystem

    ''' <summary>
    ''' フォルダに届くかの確かめ（<see cref="LocationChecker"/>・<c>LocationProbe</c>）の結果から、ステータスバーに出す知らせと記録の文を決める（M4-360c）。
    ''' 開く前に確かめる 4 か所（VS Code・ビューワ・ターミナル・ショートカットを作る前）にあった同じ文の写しを 1 つにした。画面には触れない。
    ''' </summary>
    Public NotInheritable Class FolderStatusNotice

        Private Sub New()
        End Sub

        ''' <summary>
        ''' ステータスバーに出す知らせ。届く（<see cref="LocationStatus.Available"/>）なら Nothing（続けてよい）。見つからなければ「フォルダが見つかりません」、
        ''' ほかは（未接続・応答なし）「場所にアクセスできません（未接続）」。
        ''' </summary>
        Public Shared Function Message(status As LocationStatus, folder As String) As String
            If status = LocationStatus.Available Then Return Nothing
            If status = LocationStatus.Missing Then Return "フォルダが見つかりません: " & folder
            Return "場所にアクセスできません（未接続）: " & folder
        End Function

        ''' <summary>開かなかったときの記録の文（what は操作の名前。「VS Code で開く」など）。届くなら Nothing。</summary>
        Public Shared Function LogText(status As LocationStatus, what As String, folder As String) As String
            If status = LocationStatus.Available Then Return Nothing
            If status = LocationStatus.Missing Then Return what & "フォルダが見つからないので開かなかった: " & folder
            Return what & "フォルダにアクセスできないので開かなかった: " & folder
        End Function

    End Class

End Namespace
