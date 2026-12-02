Imports MarkdownExplorer.Core.FileSystem

Namespace Index

    ''' <summary>ルートのパスの形と、包含関係（02 §2.2、M1-34）。</summary>
    Public NotInheritable Class RootPath

        Private Sub New()
        End Sub

        ''' <summary>
        ''' ルートのパスの形にそろえる（<c>\\?\</c> と末尾の区切りを除き、区切りを「\」に、ドライブの文字を大文字に。ドライブの直下は <c>C:\</c>）。
        ''' ドライブのパスか UNC の共有（<c>\\server\share</c>）以下でなければ Nothing。空の階層・「.」「..」・ワイルドカード・パスに使えない文字を含むものも Nothing。
        ''' </summary>
        Public Shared Function Normalize(path As String) As String
            If String.IsNullOrWhiteSpace(path) Then Return Nothing
            Dim normalized As String = FolderPath.Normalize(path.Trim())
            If normalized Is Nothing Then Return Nothing
            If normalized.IndexOfAny(IO.Path.GetInvalidPathChars()) >= 0 OrElse normalized.IndexOfAny({"*"c, "?"c, """"c, "<"c, ">"c, "|"c}) >= 0 Then Return Nothing
            Dim isUnc As Boolean = normalized.StartsWith("\\", StringComparison.Ordinal)
            If normalized.IndexOf(":"c, If(isUnc, 0, 2)) >= 0 Then Return Nothing
            Dim body As String = If(isUnc, normalized.Substring(2), normalized.Substring(3))
            If body.Length > 0 Then
                For Each segment As String In body.Split("\"c)
                    If segment.Length = 0 OrElse segment = "." OrElse segment = ".." Then Return Nothing
                Next
            End If
            If Not isUnc Then normalized = Char.ToUpperInvariant(normalized(0)) & normalized.Substring(1)
            Return normalized
        End Function

        ''' <summary>ドライブの直下（<c>C:\</c>）か。</summary>
        Public Shared Function IsDriveRoot(normalizedPath As String) As Boolean
            Return normalizedPath IsNot Nothing AndAlso normalizedPath.Length = 3 AndAlso normalizedPath(1) = ":"c AndAlso normalizedPath(2) = "\"c
        End Function

        ''' <summary>UNC のパス（<c>\\server\share</c> 以下）か。</summary>
        Public Shared Function IsUnc(normalizedPath As String) As Boolean
            Return normalizedPath IsNot Nothing AndAlso normalizedPath.StartsWith("\\", StringComparison.Ordinal)
        End Function

        ''' <summary>inner が outer と同じか、その内側か（どちらもそろえた形。大文字小文字を区別しない）。<c>C:\Users</c> は <c>C:\Users2</c> を含まない。</summary>
        Public Shared Function IsSameOrInside(inner As String, outer As String) As Boolean
            If inner Is Nothing OrElse outer Is Nothing Then Return False
            If Not inner.StartsWith(outer, StringComparison.OrdinalIgnoreCase) Then Return False
            Return inner.Length = outer.Length OrElse outer.EndsWith("\", StringComparison.Ordinal) OrElse inner(outer.Length) = "\"c
        End Function

    End Class

End Namespace
