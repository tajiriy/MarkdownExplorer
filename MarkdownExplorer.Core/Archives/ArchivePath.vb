Imports MarkdownExplorer.Core.FileSystem

Namespace Archives

    ''' <summary>zip の中の項目を取り出せない（書けない）わけ（<see cref="ArchivePath.CheckExtractable"/>）。</summary>
    Public Enum ArchiveNameProblem
        ''' <summary>取り出せる。</summary>
        None
        ''' <summary>zip の外へ出るパス（<c>..</c>・<c>/</c> や <c>\</c> で始まる・ドライブ名）。</summary>
        OutsidePath
        ''' <summary>Windows で使えない名前（使えない文字・Windows が使う名前・末尾のピリオドや空白・空）。</summary>
        InvalidName
    End Enum

    ''' <summary>
    ''' zip の中のパスの形（02 §5.6。04 §15。M4-104）: <c>C:\work\a.zip\docs\a.md</c> を、zip のパス（<c>C:\work\a.zip</c>）と中のパス（<c>docs/a.md</c>。
    ''' 区切りは <c>/</c>、根は空）に分けて持つ。アドレスバー・タブ・戻る／進む・ビューワの題は <see cref="FullPath"/>（標準エクスプローラと同じ形）を使う。
    ''' </summary>
    Public NotInheritable Class ArchivePath

        ''' <summary>zip の拡張子。</summary>
        Public Const ZipExtension As String = ".zip"

        Private Sub New(zipPath As String, innerPath As String)
            Me.ZipPath = zipPath
            Me.InnerPath = innerPath
        End Sub

        ''' <summary>zip ファイルのパス（ふだんの形）。</summary>
        Public ReadOnly Property ZipPath As String

        ''' <summary>zip の中のパス（区切りは <c>/</c>。根は空。末尾に <c>/</c> は付けない）。</summary>
        Public ReadOnly Property InnerPath As String

        ''' <summary>zip の根か。</summary>
        Public ReadOnly Property IsRoot As Boolean
            Get
                Return InnerPath.Length = 0
            End Get
        End Property

        ''' <summary>表示・履歴に使う形（<c>C:\work\a.zip\docs\a.md</c>。根は zip のパス）。</summary>
        Public ReadOnly Property FullPath As String
            Get
                Return Combine(ZipPath, InnerPath)
            End Get
        End Property

        ''' <summary>名前（中のパスの最後の要素。根なら zip のファイルの名前）。</summary>
        Public ReadOnly Property Name As String
            Get
                If IsRoot Then Return IO.Path.GetFileName(ZipPath)
                Dim slash As Integer = InnerPath.LastIndexOf("/"c)
                Return InnerPath.Substring(slash + 1)
            End Get
        End Property

        ''' <summary>親（根の親は Nothing。zip のあるフォルダへ移るのは呼び出し側が決める）。</summary>
        Public ReadOnly Property Parent As ArchivePath
            Get
                If IsRoot Then Return Nothing
                Dim slash As Integer = InnerPath.LastIndexOf("/"c)
                Return New ArchivePath(ZipPath, If(slash < 0, "", InnerPath.Substring(0, slash)))
            End Get
        End Property

        ''' <summary>中の name（1 つの要素）のパス。</summary>
        Public Function Child(name As String) As ArchivePath
            If String.IsNullOrEmpty(name) OrElse name.IndexOf("/"c) >= 0 OrElse name.IndexOf("\"c) >= 0 Then Throw New ArgumentException("1 つの名前ではありません。", NameOf(name))
            Return New ArchivePath(ZipPath, If(IsRoot, name, InnerPath & "/" & name))
        End Function

        ''' <summary>zip のパスと中のパス（区切りは <c>/</c> か <c>\</c>。前後の区切りは除く）から作る。</summary>
        Public Shared Function Create(zipPath As String, innerPath As String) As ArchivePath
            If String.IsNullOrEmpty(zipPath) Then Throw New ArgumentException("zip のパスが空です。", NameOf(zipPath))
            Return New ArchivePath(zipPath, NormalizeInner(innerPath))
        End Function

        ''' <summary>名前が zip の拡張子で終わるか（大文字小文字は区別しない）。</summary>
        Public Shared Function IsZipName(name As String) As Boolean
            Return name IsNot Nothing AndAlso name.Length >= ZipExtension.Length AndAlso name.EndsWith(ZipExtension, StringComparison.OrdinalIgnoreCase)
        End Function

        ''' <summary>zip のパスと中のパスを、表示の形（<c>C:\work\a.zip\docs</c>）にする。</summary>
        Public Shared Function Combine(zipPath As String, innerPath As String) As String
            Dim inner As String = NormalizeInner(innerPath)
            If inner.Length = 0 Then Return zipPath
            Return zipPath.TrimEnd("\"c) & "\" & inner.Replace("/"c, "\"c)
        End Function

        ''' <summary>
        ''' path が zip の中（zip 自身を含む）を指していれば、zip のパスと中のパスに分ける（そうでなければ Nothing）。途中の要素のうち、名前が <c>.zip</c> で
        ''' 終わり、isFile がファイルと答えたもの（先頭に近いもの）を zip とみなす（<c>x.zip</c> という名前のフォルダもあるため）。isFile はファイルに触れるので、
        ''' UI スレッドの外で呼ぶ。名前が <c>.zip</c> で終わる要素がなければ、isFile を呼ばない。
        ''' </summary>
        Public Shared Function TrySplit(path As String, isFile As Func(Of String, Boolean)) As ArchivePath
            If isFile Is Nothing Then Throw New ArgumentNullException(NameOf(isFile))
            For Each candidate As String In ZipCandidates(path)
                If isFile(candidate) Then Return New ArchivePath(candidate, NormalizeInner(path.Substring(candidate.Length)))
            Next
            Return Nothing
        End Function

        ''' <summary>path の途中の要素のうち、名前が <c>.zip</c> で終わるものまでのパス（先頭に近い順）。根（<c>C:\</c>・共有の名前まで）は含めない。</summary>
        Public Shared Function ZipCandidates(path As String) As IReadOnlyList(Of String)
            Dim result As New List(Of String)()
            If String.IsNullOrEmpty(path) Then Return result
            Dim start As Integer = RootLength(path)
            If start < 0 Then Return result
            Dim index As Integer = start
            Do While index < path.Length
                Dim separator As Integer = path.IndexOf("\"c, index)
                Dim segmentEnd As Integer = If(separator < 0, path.Length, separator)
                Dim segment As String = path.Substring(index, segmentEnd - index)
                If IsZipName(segment) Then result.Add(path.Substring(0, segmentEnd))
                If separator < 0 Then Exit Do
                index = separator + 1
            Loop
            Return result
        End Function

        ''' <summary>
        ''' 中のパスの項目を、取り出せる（Windows に書ける）か（Zip Slip を防ぐ。02 §5.6 の「取り出しの決まり」）。空の要素と <c>.</c> は無視する。
        ''' </summary>
        Public Shared Function CheckExtractable(innerPath As String) As ArchiveNameProblem
            If String.IsNullOrEmpty(innerPath) Then Return ArchiveNameProblem.InvalidName
            Dim text As String = innerPath.Replace("\"c, "/"c)
            If text.StartsWith("/", StringComparison.Ordinal) Then Return ArchiveNameProblem.OutsidePath
            If text.Length >= 2 AndAlso text(1) = ":"c Then Return ArchiveNameProblem.OutsidePath
            Dim count As Integer = 0
            For Each segment As String In text.Split("/"c)
                If segment.Length = 0 OrElse segment = "." Then Continue For
                If segment = ".." Then Return ArchiveNameProblem.OutsidePath
                If FileNameRules.Check(segment) <> FileNameProblem.None Then Return ArchiveNameProblem.InvalidName
                If segment.TrimEnd("."c, " "c).Length <> segment.Length Then Return ArchiveNameProblem.InvalidName
                count += 1
            Next
            Return If(count = 0, ArchiveNameProblem.InvalidName, ArchiveNameProblem.None)
        End Function

        ''' <summary>中のパスを、区切り <c>/</c>・前後の区切りなし・空の要素と <c>.</c> なしにそろえる。</summary>
        Friend Shared Function NormalizeInner(innerPath As String) As String
            If String.IsNullOrEmpty(innerPath) Then Return ""
            Dim segments As New List(Of String)()
            For Each segment As String In innerPath.Replace("\"c, "/"c).Split("/"c)
                If segment.Length = 0 OrElse segment = "." Then Continue For
                segments.Add(segment)
            Next
            Return String.Join("/", segments)
        End Function

        ''' <summary>根（<c>C:\</c>・<c>\\server\share\</c>）の長さ。形が違えば -1。</summary>
        Private Shared Function RootLength(path As String) As Integer
            If path.Length >= 3 AndAlso Char.IsLetter(path(0)) AndAlso path(1) = ":"c AndAlso path(2) = "\"c Then Return 3
            If path.StartsWith("\\", StringComparison.Ordinal) AndAlso Not path.StartsWith("\\?\", StringComparison.Ordinal) AndAlso Not path.StartsWith("\\.\", StringComparison.Ordinal) Then
                Dim server As Integer = path.IndexOf("\"c, 2)
                If server <= 2 Then Return -1
                Dim share As Integer = path.IndexOf("\"c, server + 1)
                If share < 0 Then Return -1
                If share = server + 1 Then Return -1
                Return share + 1
            End If
            Return -1
        End Function

    End Class

End Namespace
