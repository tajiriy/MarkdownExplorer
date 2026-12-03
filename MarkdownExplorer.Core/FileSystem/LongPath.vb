Namespace FileSystem

    ''' <summary>
    ''' 長いパスの形（04 §4.3、01 §7.3）。ファイル I/O の Win32 API には <c>\\?\</c>（UNC は <c>\\?\UNC\</c>）を付けて渡す。
    ''' シェル API には付けない（付けると失敗する。04 §9）。
    ''' </summary>
    Public NotInheritable Class LongPath

        Private Sub New()
        End Sub

        Private Const ExtendedPrefix As String = "\\?\"
        Private Const ExtendedUncPrefix As String = "\\?\UNC\"

        ''' <summary>
        ''' ファイル I/O 用の形にする。<c>C:\a</c> → <c>\\?\C:\a</c>、<c>\\server\share\a</c> → <c>\\?\UNC\server\share\a</c>。
        ''' すでに付いていればそのまま返す（そのときは区切りなどを直さない）。区切りは「\」にそろえ、末尾の区切りはドライブの直下（<c>C:\</c>）以外では除く。
        ''' <c>\\?\</c> を付けると OS がパスを整えなくなるので、「.」「..」を含まない、整ったパスを渡す。
        ''' </summary>
        ''' <exception cref="ArgumentException">絶対パス（ドライブ名か、共有名まである UNC）でない。デバイスのパス（<c>\\.\</c>）も受け付けない。</exception>
        Public Shared Function ToExtended(path As String) As String
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            If path.StartsWith(ExtendedPrefix, StringComparison.Ordinal) Then Return path
            Dim normalized As String = path.Replace("/"c, "\"c)
            If normalized.Length >= 3 AndAlso Char.IsLetter(normalized(0)) AndAlso normalized(1) = ":"c AndAlso normalized(2) = "\"c Then
                Return ExtendedPrefix & TrimTrailingSeparator(normalized, 3)
            End If
            If normalized.Length >= 3 AndAlso normalized.StartsWith("\\", StringComparison.Ordinal) AndAlso normalized(2) <> "\"c Then
                Dim unc As String = TrimTrailingSeparator(normalized.Substring(2), 0)
                ' \\.\（デバイス）と、共有名のない \\server は受け付けない
                Dim parts As String() = unc.Split("\"c)
                If parts(0) <> "." AndAlso parts.Length >= 2 AndAlso parts(1).Length > 0 Then Return ExtendedUncPrefix & unc
            End If
            Throw New ArgumentException("絶対パス（ドライブ名か UNC）ではありません: " & path, NameOf(path))
        End Function

        ''' <summary>ファイル I/O 用の形から、通常の形（表示・シェル API 用）に戻す。付いていなければそのまま返す。</summary>
        Public Shared Function ToNormal(path As String) As String
            If path Is Nothing Then Throw New ArgumentNullException(NameOf(path))
            If path.StartsWith(ExtendedUncPrefix, StringComparison.OrdinalIgnoreCase) Then Return "\\" & path.Substring(ExtendedUncPrefix.Length)
            If path.StartsWith(ExtendedPrefix, StringComparison.Ordinal) Then Return path.Substring(ExtendedPrefix.Length)
            Return path
        End Function

        Private Shared Function TrimTrailingSeparator(path As String, minimumLength As Integer) As String
            Dim trimmed As String = path
            While trimmed.Length > Math.Max(minimumLength, 1) AndAlso trimmed.EndsWith("\", StringComparison.Ordinal)
                trimmed = trimmed.Substring(0, trimmed.Length - 1)
            End While
            Return trimmed
        End Function

    End Class

End Namespace
