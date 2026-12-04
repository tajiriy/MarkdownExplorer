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

        ''' <summary>
        ''' paths から、同じパスの重なりと、ほかの項目の配下にあるパスを除く（元の順と形を保つ。大文字小文字は区別しない）。フォルダとその中の項目を
        ''' 一緒に選んで操作するとき、フォルダへの操作だけにする（中の項目も積むと、フォルダを先に消した後で見つからずに失敗するため。M3-13）。
        ''' 絶対パスでないものは、比べずにそのまま残す。
        ''' </summary>
        Public Shared Function RemoveNested(paths As IEnumerable(Of String)) As List(Of String)
            If paths Is Nothing Then Throw New ArgumentNullException(NameOf(paths))
            Dim items As New List(Of String)(paths)
            Dim selected As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each path As String In items
                Dim normalized As String = Normalize(path)
                If normalized IsNot Nothing Then selected.Add(normalized)
            Next
            Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            Dim result As New List(Of String)()
            For Each path As String In items
                Dim normalized As String = Normalize(path)
                If normalized IsNot Nothing Then
                    If Not seen.Add(normalized) Then Continue For
                    ' 親をたどって、選んだ項目に当たれば配下（選んだ数ではなく、深さの分だけ調べる）
                    Dim parent As String = GetParent(normalized)
                    Dim nested As Boolean = False
                    While parent IsNot Nothing AndAlso Not nested
                        nested = selected.Contains(parent)
                        parent = GetParent(parent)
                    End While
                    If nested Then Continue For
                End If
                result.Add(path)
            Next
            Return result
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
