Namespace FileSystem

    ''' <summary>一覧の項目を開く（ダブルクリック／Enter）ときにすること（02 §5.3、M1-14）。</summary>
    Public Enum OpenActionKind
        ''' <summary>フォルダへ移動する。</summary>
        Navigate
        ''' <summary>関連付けられたアプリで開く（OS の既定の動詞）。</summary>
        ShellOpen
        ''' <summary>ショートカット（.lnk）。リンク先がフォルダなら移動し、それ以外は .lnk を OS に開かせる（M1-15）。</summary>
        OpenShortcut
        ''' <summary>Markdown。アプリのビューワで開く（02 §5.3・§7。M2-39）。</summary>
        OpenInViewer
        ''' <summary>zip ファイル。フォルダと同じく、zip の中へ移る（02 §5.6。M4-106）。</summary>
        OpenArchive
    End Enum

    ''' <summary>
    ''' 項目ごとの開き方を決める（02 §5.3 の表）。フォルダなら移動、ショートカットはリンク先を見て決める、Markdown はビューワ（M2-39）、それ以外は
    ''' 関連付けアプリ。
    ''' </summary>
    Public NotInheritable Class OpenAction

        Private Sub New()
        End Sub

        ''' <summary>
        ''' entry の開き方。markdownExtensions（「.md」の形。大文字小文字は区別しない）の拡張子のファイルはビューワで開く（渡さなければ関連付けアプリ）。
        ''' zip ファイルは中へ移る（02 §5.6）。insideArchive（zip の中の項目）なら、zip の中の zip には入らず、ショートカットのリンク先も解決しない
        ''' （どちらも、取り出して既定のアプリで開く。02 §5.6）。
        ''' </summary>
        Public Shared Function [For](entry As FileEntry, Optional markdownExtensions As IEnumerable(Of String) = Nothing,
                                     Optional insideArchive As Boolean = False) As OpenActionKind
            If entry Is Nothing Then Throw New ArgumentNullException(NameOf(entry))
            If entry.IsDirectory Then Return OpenActionKind.Navigate
            If Not insideArchive AndAlso Archives.ArchivePath.IsZipName(entry.Name) Then Return OpenActionKind.OpenArchive
            If Not insideArchive AndAlso entry.Name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) Then Return OpenActionKind.OpenShortcut
            If markdownExtensions IsNot Nothing Then
                Dim dot As Integer = entry.Name.LastIndexOf("."c)
                If dot >= 0 Then
                    Dim extension As String = entry.Name.Substring(dot)
                    If markdownExtensions.Any(Function(candidate) String.Equals(candidate, extension, StringComparison.OrdinalIgnoreCase)) Then Return OpenActionKind.OpenInViewer
                End If
            End If
            Return OpenActionKind.ShellOpen
        End Function

    End Class

End Namespace
