Namespace FileSystem

    ''' <summary>
    ''' アドレスバーに入力された文字列を、移動先のパスにする（M1-19）。ファイルシステムには触れない（あるかどうかは呼び出し側が確かめる）。
    ''' </summary>
    Public NotInheritable Class AddressInput

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 入力を絶対パスにする。環境変数（<c>%USERPROFILE%</c> など）を展開し、前後の空白と引用符（"）を外す。
        ''' 相対パス（<c>..</c>、<c>sub\dir</c>）は currentFolder からの位置にする。「.」「..」は整え、末尾の区切りは除く（ドライブの直下は「C:\」）。
        ''' 空・パスとして使えない文字を含む・相対なのに currentFolder がないときは Nothing。
        ''' </summary>
        Public Shared Function Resolve(text As String, currentFolder As String) As String
            If text Is Nothing Then Return Nothing
            Dim expanded As String = Environment.ExpandEnvironmentVariables(text).Trim()
            If expanded.Length >= 2 AndAlso expanded.StartsWith("""", StringComparison.Ordinal) AndAlso expanded.EndsWith("""", StringComparison.Ordinal) Then
                expanded = expanded.Substring(1, expanded.Length - 2).Trim()
            End If
            If expanded.Length = 0 OrElse expanded.IndexOfAny(IO.Path.GetInvalidPathChars()) >= 0 Then Return Nothing
            ' \\?\ 付きは外して通常の形にする（後の処理は通常の形を前提にする）。デバイスのパス（\\.\）は扱わない
            expanded = LongPath.ToNormal(expanded).Replace("/"c, "\"c)
            If expanded.StartsWith("\\.\", StringComparison.Ordinal) OrElse expanded.StartsWith("\\?\", StringComparison.Ordinal) Then Return Nothing
            ' 「C:」だけはドライブの直下とみなす（ドライブごとの作業フォルダは使わない）
            If expanded.Length = 2 AndAlso Char.IsLetter(expanded(0)) AndAlso expanded(1) = ":"c Then expanded &= "\"
            Dim combined As String
            If IsAbsolute(expanded) Then
                combined = expanded
            Else
                ' 「C:a」のようなドライブ相対や、「\a」のようなルート相対は扱わない
                If currentFolder Is Nothing OrElse expanded.StartsWith("\", StringComparison.Ordinal) OrElse expanded.IndexOf(":"c) >= 0 Then Return Nothing
                combined = currentFolder.TrimEnd("\"c) & "\" & expanded
            End If
            Dim full As String
            Try
                full = IO.Path.GetFullPath(combined)
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is IO.PathTooLongException
                ' パスとして使えない形（コロンの位置が不正など）。入力の誤りとして Nothing を返す
                Return Nothing
            End Try
            ' 「..」で UNC の共有より上に出たものは、GetFullPath が「\\server」などにする。上がれないので使わない
            If FolderPath.GetName(full) Is Nothing AndAlso FolderPath.GetParent(full) Is Nothing AndAlso Not IsRoot(full) Then Return Nothing
            Return If(IsRoot(full), full, full.TrimEnd("\"c))
        End Function

        Private Shared Function IsAbsolute(path As String) As Boolean
            If path.Length >= 3 AndAlso Char.IsLetter(path(0)) AndAlso path(1) = ":"c AndAlso path(2) = "\"c Then Return True
            Return path.StartsWith("\\", StringComparison.Ordinal)
        End Function

        ''' <summary>ドライブの直下（C:\）か、UNC の共有（\\server\share）。</summary>
        Private Shared Function IsRoot(path As String) As Boolean
            If path.Length = 3 AndAlso Char.IsLetter(path(0)) AndAlso path(1) = ":"c AndAlso path(2) = "\"c Then Return True
            If Not path.StartsWith("\\", StringComparison.Ordinal) Then Return False
            Dim parts As String() = path.Substring(2).TrimEnd("\"c).Split("\"c)
            Return parts.Length = 2 AndAlso parts(0).Length > 0 AndAlso parts(1).Length > 0
        End Function

    End Class

End Namespace
