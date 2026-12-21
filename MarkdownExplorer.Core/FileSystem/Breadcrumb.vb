Namespace FileSystem

    ''' <summary>アドレスバーのパンくずの 1 階層（M1-17）。</summary>
    Public NotInheritable Class BreadcrumbSegment

        Public Sub New(name As String, path As String)
            Me.Name = name
            Me.Path = path
        End Sub

        ''' <summary>表示する名前（ドライブは「C:」、UNC の共有は「\\server\share」）。</summary>
        Public ReadOnly Property Name As String

        ''' <summary>この階層のフォルダのパス（クリックで移動する先）。</summary>
        Public ReadOnly Property Path As String

    End Class

    ''' <summary>フォルダのパスを、パンくずの階層に分ける（03 §1.1 のアドレスバー、M1-17）。</summary>
    Public NotInheritable Class Breadcrumb

        Private Sub New()
        End Sub

        ''' <summary>
        ''' <c>C:\Users\me</c> → 「C:」「Users」「me」、<c>\\server\share\a</c> → 「\\server\share」「a」。
        ''' 根元（ドライブの直下・UNC の共有）から順に並べる。絶対パスでなければ空。ドライブの一覧の印（<see cref="DriveListLocation"/>）は、
        ''' 「ドライブ／ネットワーク」の 1 階層だけ（02 §5.7。M4-266）。
        ''' </summary>
        Public Shared Function Split(path As String) As List(Of BreadcrumbSegment)
            Dim segments As New List(Of BreadcrumbSegment)()
            If DriveListLocation.IsPath(path) Then
                segments.Add(New BreadcrumbSegment(DriveListLocation.DisplayName, DriveListLocation.Path))
                Return segments
            End If
            Dim current As String = path
            ' 親をたどって、根元まで集める（FolderPath と同じ規則で、区切りや \\?\ をそろえる）
            While current IsNot Nothing
                Dim parent As String = FolderPath.GetParent(current)
                Dim name As String = FolderPath.GetName(current)
                If name Is Nothing Then
                    ' 根元。ドライブは「C:」、UNC の共有はそのまま
                    Dim root As String = RootOf(current)
                    If root Is Nothing Then Exit While
                    segments.Add(New BreadcrumbSegment(If(root.EndsWith("\", StringComparison.Ordinal), root.TrimEnd("\"c), root), root))
                    Exit While
                End If
                segments.Add(New BreadcrumbSegment(name, Normalize(current)))
                current = parent
            End While
            segments.Reverse()
            Return segments
        End Function

        ''' <summary>
        ''' パンくずが幅 available に入りきらないとき、根元の側から「«」のメニューにまとめる階層の数（03 §1.1。M1-17）。widths は階層ごと（ボタンと後ろの
        ''' 区切り）の幅、overflowWidth は「«」の幅。入りきるなら 0。今のフォルダ（最後の階層）はいつも残す（それでも入りきらなくても。階層が 1 つなら 0）。
        ''' M4-206 でエクスプローラのフォームから移した。
        ''' </summary>
        Public Shared Function HiddenCount(widths As IReadOnlyList(Of Integer), available As Integer, overflowWidth As Integer) As Integer
            Dim total As Integer = widths.Sum()
            If total <= available Then Return 0
            Dim hidden As Integer = 0
            While hidden < widths.Count - 1 AndAlso total + overflowWidth > available
                total -= widths(hidden)
                hidden += 1
            End While
            Return hidden
        End Function

        ''' <summary>根元（<c>C:\</c>、<c>\\server\share</c>）の形。根元でない・絶対パスでないときは Nothing。</summary>
        Private Shared Function RootOf(path As String) As String
            If FolderPath.GetName(path) IsNot Nothing Then Return Nothing
            Dim normalized As String = LongPath.ToNormal(path).Replace("/"c, "\"c)
            If normalized.Length >= 2 AndAlso Char.IsLetter(normalized(0)) AndAlso normalized(1) = ":"c Then
                If normalized.Length > 3 OrElse (normalized.Length = 3 AndAlso normalized(2) <> "\"c) Then Return Nothing
                Return normalized.Substring(0, 2).ToUpperInvariant() & "\"
            End If
            If normalized.StartsWith("\\", StringComparison.Ordinal) AndAlso Not normalized.StartsWith("\\.\", StringComparison.Ordinal) Then
                Dim trimmed As String = normalized.TrimEnd("\"c)
                Dim serverEnd As Integer = trimmed.IndexOf("\"c, 2)
                If serverEnd > 2 AndAlso serverEnd < trimmed.Length - 1 Then Return trimmed
            End If
            Return Nothing
        End Function

        ''' <summary>移動先として使う形（\\?\ を外し、区切りを「\」にそろえ、末尾の区切りを除く）。</summary>
        Private Shared Function Normalize(path As String) As String
            Return LongPath.ToNormal(path).Replace("/"c, "\"c).TrimEnd("\"c)
        End Function

    End Class

End Namespace
