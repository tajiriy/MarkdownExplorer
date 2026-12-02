Namespace FileSystem

    ''' <summary>一覧の項目を開く（ダブルクリック／Enter）ときにすること（02 §5.3、M1-14）。</summary>
    Public Enum OpenActionKind
        ''' <summary>フォルダへ移動する。</summary>
        Navigate
        ''' <summary>関連付けられたアプリで開く（OS の既定の動詞）。</summary>
        ShellOpen
    End Enum

    ''' <summary>
    ''' 項目ごとの開き方を決める（02 §5.3 の表）。今は、フォルダなら移動、それ以外は関連付けアプリ。
    ''' ショートカットのリンク先がフォルダなら移動する（M1-15）、Markdown はビューワで開く（M2-39）は、ここに足していく。
    ''' </summary>
    Public NotInheritable Class OpenAction

        Private Sub New()
        End Sub

        Public Shared Function [For](entry As FileEntry) As OpenActionKind
            If entry Is Nothing Then Throw New ArgumentNullException(NameOf(entry))
            Return If(entry.IsDirectory, OpenActionKind.Navigate, OpenActionKind.ShellOpen)
        End Function

    End Class

End Namespace
