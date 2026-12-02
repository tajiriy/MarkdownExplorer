Namespace FileSystem

    ''' <summary>一覧の項目を開く（ダブルクリック／Enter）ときにすること（02 §5.3、M1-14）。</summary>
    Public Enum OpenActionKind
        ''' <summary>フォルダへ移動する。</summary>
        Navigate
        ''' <summary>関連付けられたアプリで開く（OS の既定の動詞）。</summary>
        ShellOpen
        ''' <summary>ショートカット（.lnk）。リンク先がフォルダなら移動し、それ以外は .lnk を OS に開かせる（M1-15）。</summary>
        OpenShortcut
    End Enum

    ''' <summary>
    ''' 項目ごとの開き方を決める（02 §5.3 の表）。フォルダなら移動、ショートカットはリンク先を見て決める、それ以外は関連付けアプリ。
    ''' Markdown はビューワで開く（M2-39）は、ここに足していく。
    ''' </summary>
    Public NotInheritable Class OpenAction

        Private Sub New()
        End Sub

        Public Shared Function [For](entry As FileEntry) As OpenActionKind
            If entry Is Nothing Then Throw New ArgumentNullException(NameOf(entry))
            If entry.IsDirectory Then Return OpenActionKind.Navigate
            If entry.Name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) Then Return OpenActionKind.OpenShortcut
            Return OpenActionKind.ShellOpen
        End Function

    End Class

End Namespace
