Imports System.IO

Namespace FileSystem

    ''' <summary>
    ''' フォルダの変更を、どのフォルダに監視を張って受けるか（表示中のフォルダの監視〔02 §5.2。M1-22〕と、ビューワ・プレビューの自動リロード〔02 §7.4。M2-44〕。
    ''' 04 §4.4）。.NET Framework の <c>FileSystemWatcher</c> は、長いパスのフォルダには張れない（パスのままでは「ディレクトリ名が無効」、<c>\\?\</c> を付けると
    ''' 「パスのフォーマットはサポートされていない」。アプリと同じ設定で確かめた）が、配下ごとの監視では、深い項目の長いパスも知らせる（M1-51）。そこで、
    ''' <see cref="MaxWatchPath"/> 文字以上のフォルダは、いちばん近い短い祖先に配下ごと張り、知らせをそのフォルダに関わるもの（直下の項目の変更と、フォルダ自身・
    ''' その上のフォルダがなくなる削除・名前の変更）に絞る。短いフォルダは、そのフォルダの直下だけに張る（すべての知らせが関わる）。
    ''' </summary>
    Public NotInheritable Class FolderWatchScope

        ''' <summary>監視を張れるフォルダのパスの長さの上限（この文字数以上には張らない。フォルダのパスの決まり〔MAX_PATH − 12〕に合わせて、余裕を持たせる）。</summary>
        Public Const MaxWatchPath As Integer = 248

        Private Sub New(folder As String, watchPath As String)
            Me.Folder = folder
            Me.WatchPath = watchPath
            IncludeSubdirectories = Not String.Equals(folder, watchPath, StringComparison.OrdinalIgnoreCase)
        End Sub

        ''' <summary>変更を受けたいフォルダ（ふだんの形）。</summary>
        Public ReadOnly Property Folder As String

        ''' <summary>監視を張るフォルダ（ふだんの形。<see cref="Folder"/> か、その祖先）。</summary>
        Public ReadOnly Property WatchPath As String

        ''' <summary>配下ごと張るか（祖先に張るとき）。</summary>
        Public ReadOnly Property IncludeSubdirectories As Boolean

        ''' <summary>
        ''' folder（絶対パス。<c>\\?\</c> 付きでもよい）の監視の範囲。絶対パスでない・張れる祖先がドライブの直下か共有しかない（ドライブ・共有の全体を配下ごと監視
        ''' しない）ときは Nothing。
        ''' </summary>
        Public Shared Function Create(folder As String) As FolderWatchScope
            Dim normalized As String = FolderPath.Normalize(folder)
            If normalized Is Nothing Then Return Nothing
            If normalized.Length < MaxWatchPath Then Return New FolderWatchScope(normalized, normalized)
            Dim ancestor As String = FolderPath.GetParent(normalized)
            While ancestor IsNot Nothing AndAlso ancestor.Length >= MaxWatchPath
                ancestor = FolderPath.GetParent(ancestor)
            End While
            If ancestor Is Nothing OrElse FolderPath.GetParent(ancestor) Is Nothing Then Return Nothing
            Return New FolderWatchScope(normalized, ancestor)
        End Function

        ''' <summary>
        ''' 知らせ（変わり方、変わった項目のパス、名前の変更なら前のパス）が、このフォルダに関わるか。直下だけを張っていれば、いつも True。祖先に張っていれば、
        ''' 直下の項目の変更（名前の変更は前か後のどちらかが直下）と、フォルダ自身・その上のフォルダの削除・名前の変更（前のパス）だけ（上のフォルダの更新日時の
        ''' 変化や、隣に項目ができたことでは読み直さない）。
        ''' </summary>
        Public Function Touches(changeType As WatcherChangeTypes, changedPath As String, oldPath As String) As Boolean
            If Not IncludeSubdirectories Then Return True
            If IsChild(changedPath) OrElse IsChild(oldPath) Then Return True
            If changeType = WatcherChangeTypes.Deleted Then Return IsSelfOrAncestor(changedPath)
            If changeType = WatcherChangeTypes.Renamed Then Return IsSelfOrAncestor(oldPath)
            Return False
        End Function

        ''' <summary>
        ''' zip を表示しているときの監視（zip のあるフォルダに張る。02 §5.6。M4-106）で、知らせ（変わった項目のパス、名前の変更なら前のパス）がそのファイル
        ''' filePath の変化か。zip のあるフォルダのほかの項目の変化では読み直さない。M4-208 でエクスプローラのフォームから移した。
        ''' </summary>
        Public Shared Function TouchesFile(filePath As String, changedPath As String, oldPath As String) As Boolean
            Return String.Equals(changedPath, filePath, StringComparison.OrdinalIgnoreCase) OrElse String.Equals(oldPath, filePath, StringComparison.OrdinalIgnoreCase)
        End Function

        ''' <summary>path が、このフォルダの直下の項目か。</summary>
        Private Function IsChild(path As String) As Boolean
            Dim normalized As String = FolderPath.Normalize(path)
            Return normalized IsNot Nothing AndAlso String.Equals(FolderPath.GetParent(normalized), Folder, StringComparison.OrdinalIgnoreCase)
        End Function

        ''' <summary>path が、このフォルダ自身か、その上のフォルダか。</summary>
        Private Function IsSelfOrAncestor(path As String) As Boolean
            Dim normalized As String = FolderPath.Normalize(path)
            If normalized Is Nothing Then Return False
            Return String.Equals(normalized, Folder, StringComparison.OrdinalIgnoreCase) OrElse
                   Folder.StartsWith(normalized.TrimEnd("\"c) & "\", StringComparison.OrdinalIgnoreCase)
        End Function

    End Class

End Namespace
