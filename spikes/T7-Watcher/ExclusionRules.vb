Imports System.IO

''' <summary>
''' 02 §2.3 の推奨プリセットの除外ルールを、変更監視の負荷を見積もるために簡略化したもの（T7）。
''' 完全除外のパス、AppData の階層制限（AppData の下 2 階層より深いもの）、中身を除外する名前（そのフォルダの配下）だけを扱う。
''' 例外のパスや隠し属性の扱いは省く。
''' </summary>
Friend NotInheritable Class ExclusionRules

    Private ReadOnly _excludedPrefixes As New List(Of String)()
    Private ReadOnly _appData As String
    Private ReadOnly _contentExcludedNames As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        "node_modules", ".git", ".svn", ".hg", ".vs", "bin", "obj", "packages", "__pycache__", ".venv", "venv",
        ".tox", ".mypy_cache", ".pytest_cache", "target", ".gradle", ".idea"}

    Friend Sub New()
        Dim windows As String = Environment.GetFolderPath(Environment.SpecialFolder.Windows)
        _excludedPrefixes.Add(windows & "\")
        For Each drive As DriveInfo In DriveInfo.GetDrives()
            _excludedPrefixes.Add(Path.Combine(drive.Name, "$Recycle.Bin") & "\")
            _excludedPrefixes.Add(Path.Combine(drive.Name, "System Volume Information") & "\")
        Next
        For Each name As String In {"Recovery", "PerfLogs", "$WinREAgent", "Config.Msi"}
            _excludedPrefixes.Add(Path.Combine(Path.GetPathRoot(windows), name) & "\")
        Next
        _excludedPrefixes.Add(Path.GetTempPath())
        _appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData") & "\"
    End Sub

    Friend Function IsExcluded(fullPath As String) As Boolean
        For Each prefix As String In _excludedPrefixes
            If fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) Then Return True
        Next
        Dim root As String = Path.GetPathRoot(fullPath)
        If root IsNot Nothing AndAlso {"pagefile.sys", "hiberfil.sys", "swapfile.sys"}.Any(
            Function(name) String.Equals(fullPath, Path.Combine(root, name), StringComparison.OrdinalIgnoreCase)) Then Return True
        ' AppData は 2 階層まで（AppData\Roaming\Code は対象、その配下は対象外）
        If fullPath.StartsWith(_appData, StringComparison.OrdinalIgnoreCase) Then
            If fullPath.Substring(_appData.Length).Split("\"c).Length > 2 Then Return True
        End If
        ' 中身を除外する名前のフォルダの配下（フォルダ自体は対象）
        Dim parts As String() = fullPath.Split("\"c)
        For i As Integer = 0 To parts.Length - 2
            If _contentExcludedNames.Contains(parts(i)) Then Return True
        Next
        Return False
    End Function

End Class
