Imports MarkdownExplorer.Core.FileSystem

Namespace QuickAccess

    ''' <summary>
    ''' 「この場所の履歴を記録しない」（02 §4.5、07 §1 #182。M3-37）: 記録しない場所とその配下（フォルダ・ファイル）を見分ける。
    ''' 割り当てたドライブ（<c>Z:\x</c>）と共有（<c>\\server\share\x</c>）の表記は同じ場所として扱う（作るときに、記録しない場所のほかの表記も並べておく）。
    ''' alternatives はネットワークを引くことがあるので、UI スレッドで作らない。
    ''' </summary>
    Public NotInheritable Class UsageExclusion

        Private ReadOnly _locations As New List(Of String)()

        ''' <param name="locations">記録しない場所（設定の値。絶対パスでないもの・使えない形のものは飛ばす）。</param>
        ''' <param name="alternatives">ほかの表記（割り当てたドライブと共有）を返す。Nothing なら書いた表記だけ。</param>
        Public Sub New(locations As IEnumerable(Of String), Optional alternatives As Func(Of String, IEnumerable(Of String)) = Nothing)
            If locations Is Nothing Then Throw New ArgumentNullException(NameOf(locations))
            For Each location As String In locations
                Dim normalized As String = Normalize(location)
                If normalized Is Nothing Then Continue For
                Add(normalized)
                If alternatives Is Nothing Then Continue For
                For Each alternative As String In alternatives(normalized)
                    Dim other As String = Normalize(alternative)
                    If other IsNot Nothing Then Add(other)
                Next
            Next
        End Sub

        ''' <summary>記録しない場所（ほかの表記も含めて、そろえた形。重なりはない）。</summary>
        Public ReadOnly Property Locations As IReadOnlyList(Of String)
            Get
                Return _locations
            End Get
        End Property

        ''' <summary>記録しない場所がない。</summary>
        Public ReadOnly Property IsEmpty As Boolean
            Get
                Return _locations.Count = 0
            End Get
        End Property

        ''' <summary>
        ''' path が、記録しない場所そのものか、その配下か（大文字小文字は区別しない。<c>\\?\</c> の付いた長いパスも、付けない形で比べる）。
        ''' 絶対パスでなければ False。
        ''' </summary>
        Public Function Covers(path As String) As Boolean
            If String.IsNullOrWhiteSpace(path) Then Return False
            Dim normalized As String = FolderPath.Normalize(path.Trim())
            If normalized Is Nothing Then Return False
            Return _locations.Any(Function(location) IsSameOrUnder(normalized, location))
        End Function

        ''' <summary>
        ''' path が folder そのものか、その配下か（どちらも <see cref="FolderPath.Normalize(String)"/> した形。大文字小文字は区別しない。
        ''' <c>C:\work2</c> は <c>C:\work</c> の配下ではない）。
        ''' </summary>
        Public Shared Function IsSameOrUnder(path As String, folder As String) As Boolean
            If path Is Nothing Then Throw New ArgumentNullException(NameOf(path))
            If folder Is Nothing Then Throw New ArgumentNullException(NameOf(folder))
            ' 既存の記録を消すときのキー（AppDatabase.PathKey。大文字にそろえる）と同じ比べ方にする
            Dim pathKey As String = AppDatabase.PathKey(path)
            Dim folderKey As String = AppDatabase.PathKey(folder)
            If String.Equals(pathKey, folderKey, StringComparison.Ordinal) Then Return True
            Dim prefix As String = If(folderKey.EndsWith("\", StringComparison.Ordinal), folderKey, folderKey & "\")
            Return pathKey.StartsWith(prefix, StringComparison.Ordinal)
        End Function

        ''' <summary>記録しない場所にできる形にそろえる（<c>\\?\</c>・<c>\\.\</c> の形と、絶対パスでないものは Nothing）。</summary>
        Public Shared Function Normalize(path As String) As String
            If String.IsNullOrWhiteSpace(path) Then Return Nothing
            Dim trimmed As String = path.Trim()
            If trimmed.StartsWith("\\?\", StringComparison.Ordinal) OrElse trimmed.StartsWith("\\.\", StringComparison.Ordinal) Then Return Nothing
            Return FolderPath.Normalize(trimmed)
        End Function

        ''' <summary>重なりを除いて足す（同じ場所はもう 1 度足さない）。</summary>
        Private Sub Add(location As String)
            If _locations.Any(Function(existing) String.Equals(existing, location, StringComparison.OrdinalIgnoreCase)) Then Return
            _locations.Add(location)
        End Sub

        ''' <summary>
        ''' location とその配下の行に当てる SQL の条件（<see cref="UnderCondition"/>）の引数を足す（<c>path_key</c> の列。キーは <see cref="AppDatabase.PathKey"/> の形）。
        ''' 配下は「場所＋\」で始まるキーで、範囲（「場所＋\」以上、「場所＋]」未満。キーの比べ方は UTF-8 のバイトの順）で引く（文字数で切り出すと、
        ''' サロゲートペアで .NET と SQLite の数え方がずれるため）。
        ''' </summary>
        Friend Shared Sub AddUnderParameters(command As Microsoft.Data.Sqlite.SqliteCommand, location As String)
            Dim key As String = AppDatabase.PathKey(location)
            Dim prefix As String = If(key.EndsWith("\", StringComparison.Ordinal), key, key & "\")
            command.Parameters.AddWithValue("$key", key)
            command.Parameters.AddWithValue("$prefix", prefix)
            command.Parameters.AddWithValue("$end", prefix.Substring(0, prefix.Length - 1) & "]")
        End Sub

        ''' <summary><see cref="AddUnderParameters"/> の引数を使う条件（<c>path_key</c> が場所そのものか、その配下）。</summary>
        Friend Const UnderCondition As String = "(path_key = $key OR (path_key >= $prefix AND path_key < $end))"

    End Class

End Namespace
