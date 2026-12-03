Namespace FileSystem

    ''' <summary>
    ''' フォルダのパスの親と名前（「上へ」で使う。M1-16）。表示用の形（<c>\\?\</c> なし）を扱う。<c>\\?\</c> 付きのものは外してから扱う。
    ''' ドライブの直下（<c>C:\</c>）と、UNC の共有（<c>\\server\share</c>）より上には上がらない（サーバーの共有の一覧は扱わない）。
    ''' </summary>
    Public NotInheritable Class FolderPath

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 親フォルダ。<c>C:\a\b</c> → <c>C:\a</c>、<c>C:\a</c> → <c>C:\</c>、<c>\\server\share\a</c> → <c>\\server\share</c>。
        ''' これより上がない（<c>C:\</c>、<c>\\server\share</c>）、または絶対パスでないときは Nothing。
        ''' </summary>
        Public Shared Function GetParent(path As String) As String
            Dim rootLength As Integer
            Dim trimmed As String = Normalize(path, rootLength)
            If trimmed Is Nothing OrElse trimmed.Length <= rootLength Then Return Nothing
            Dim separator As Integer = trimmed.LastIndexOf("\"c)
            ' 親が上がれない部分なら、その形で返す（ドライブの直下は区切りを残して「C:\」、UNC の共有は「\\server\share」）
            If separator < rootLength Then Return trimmed.Substring(0, rootLength)
            Return trimmed.Substring(0, separator)
        End Function

        ''' <summary>最後のフォルダの名前（<c>C:\a\b</c> → <c>b</c>）。ドライブの直下・UNC の共有・絶対パスでないときは Nothing。</summary>
        Public Shared Function GetName(path As String) As String
            Dim rootLength As Integer
            Dim trimmed As String = Normalize(path, rootLength)
            If trimmed Is Nothing OrElse trimmed.Length <= rootLength Then Return Nothing
            Return trimmed.Substring(trimmed.LastIndexOf("\"c) + 1)
        End Function

        ''' <summary>区切りを「\」にそろえ、<c>\\?\</c> と末尾の区切りを除いた形（ドライブの直下は <c>C:\</c>）。絶対パスでなければ Nothing。</summary>
        Public Shared Function Normalize(path As String) As String
            Dim rootLength As Integer
            Return Normalize(path, rootLength)
        End Function

        ''' <summary>
        ''' 区切りを「\」にそろえ、末尾の区切りを除く（ドライブの直下は「C:\」のまま）。rootLength は上がれない部分の長さ
        ''' （<c>C:\</c> は 3、<c>\\server\share</c> はその長さ）。絶対パスでなければ Nothing。
        ''' </summary>
        Private Shared Function Normalize(path As String, ByRef rootLength As Integer) As String
            rootLength = 0
            If String.IsNullOrEmpty(path) Then Return Nothing
            Dim normalized As String = LongPath.ToNormal(path).Replace("/"c, "\"c)
            If normalized.Length >= 2 AndAlso Char.IsLetter(normalized(0)) AndAlso normalized(1) = ":"c Then
                If normalized.Length = 2 Then normalized &= "\"
                If normalized(2) <> "\"c Then Return Nothing
                rootLength = 3
                Return normalized.TrimEnd("\"c).PadRight(3, "\"c)
            End If
            ' UNC（\\server\share）。デバイスのパス（\\.\）は扱わない
            If normalized.StartsWith("\\", StringComparison.Ordinal) AndAlso normalized.Length > 2 AndAlso normalized(2) <> "\"c AndAlso
               Not normalized.StartsWith("\\.\", StringComparison.Ordinal) Then
                Dim trimmed As String = normalized.TrimEnd("\"c)
                Dim serverEnd As Integer = trimmed.IndexOf("\"c, 2)
                If serverEnd < 0 OrElse serverEnd = trimmed.Length - 1 Then Return Nothing
                Dim shareEnd As Integer = trimmed.IndexOf("\"c, serverEnd + 1)
                rootLength = If(shareEnd < 0, trimmed.Length, shareEnd)
                Return trimmed
            End If
            Return Nothing
        End Function

    End Class

End Namespace
