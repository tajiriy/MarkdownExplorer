Namespace FileSystem

    ''' <summary>
    ''' ドライブ／ネットワークの一覧（02 §5.7。M4-266）の場所の印と、そこへの移り方の決まり。ドライブの一覧は、フォルダと同じく 1 つの場所として
    ''' 履歴・タブ・ペイン・前回のフォルダに乗せ、パスの代わりに <see cref="Path"/> の印で表す（04 §14）。印は絶対パスではない（先頭が「:」）ので、
    ''' <see cref="FolderPath"/> の関数は Nothing・False を返し、ファイルの API は断る（ただしシェルの API は「PC」として受け付けるので、渡さない）。
    ''' </summary>
    Public NotInheritable Class DriveListLocation

        Private Sub New()
        End Sub

        ''' <summary>ドライブの一覧の場所の印（シェルの「PC」の名前）。</summary>
        Public Const Path As String = "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}"

        ''' <summary>ドライブの一覧の表示名（アドレスバー・タブ・ペインの見出し・ウィンドウの題）。</summary>
        Public Const DisplayName As String = "ドライブ／ネットワーク"

        ''' <summary>location がドライブの一覧の印か（大文字小文字は区別しない。Nothing は False）。</summary>
        Public Shared Function IsPath(location As String) As Boolean
            Return location IsNot Nothing AndAlso String.Equals(location, Path, StringComparison.OrdinalIgnoreCase)
        End Function

        ''' <summary>
        ''' location で上へを押したときの行き先（02 §5.1・§5.7）: 親フォルダがあればそれ、ドライブ・共有の直下（<c>C:\</c>・<c>\\server\share</c>）なら
        ''' ドライブの一覧の印。ドライブの一覧・絶対パスでない・空なら Nothing（上へは押せない）。
        ''' </summary>
        Public Shared Function UpTarget(location As String) As String
            If String.IsNullOrEmpty(location) OrElse IsPath(location) Then Return Nothing
            Dim parent As String = FolderPath.GetParent(location)
            If parent IsNot Nothing Then Return parent
            Return If(FolderPath.Normalize(location) IsNot Nothing, Path, Nothing)
        End Function

        ''' <summary>
        ''' ドライブの一覧へ移ったときに選ぶ行（02 §5.7。§5.1 の来た道のフォルダと同じ考え）: 前に出していた場所 previous のある、roots（行のドライブ・共有の
        ''' 根）のうち一番長いもの（入れ子の共有なら深いほう）。previous が絶対パスでない（ドライブの一覧・空など）か、どの根の下でもなければ Nothing。
        ''' 返すのは roots の中の文字列（形は roots のもの）。
        ''' </summary>
        Public Shared Function RowToward(previous As String, roots As IEnumerable(Of String)) As String
            If roots Is Nothing OrElse FolderPath.Normalize(previous) Is Nothing Then Return Nothing
            Dim best As String = Nothing
            Dim bestLength As Integer = -1
            For Each root As String In roots
                Dim normalized As String = FolderPath.Normalize(root)
                If normalized Is Nothing OrElse Not FolderPath.IsSameOrUnder(previous, normalized) Then Continue For
                If normalized.Length > bestLength Then
                    best = root
                    bestLength = normalized.Length
                End If
            Next
            Return best
        End Function

    End Class

End Namespace
