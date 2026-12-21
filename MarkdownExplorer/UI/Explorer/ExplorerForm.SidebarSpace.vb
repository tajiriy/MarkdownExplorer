Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウのサイドバーのドライブ・共有の空き（02 §4.1。M4-260）: ドライブ／ネットワークの節のドライブ・共有の項目（デスクトップ・
' ダウンロードは除く）の空きを、アプリで 1 つの問い合わせ役（AppServices.DriveSpaces。場所ごとに 1 本まで・専用のスレッド）に頼み、届いたら
' 項目のヒントに出す（使用量の棒は、ドライブの一覧〔02 §5.7〕に描く。M4-261 の 2 段の行は 42 回目の要望でやめた。M4-265）。問い合わせ直すのは、
' ドライブの並べ直し・F5・ウィンドウがアクティブになったとき（1 分より古ければ）・アプリの中のファイル操作の後（操作したフォルダのドライブ・共有だけ）。
' XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>このウィンドウのドライブ・共有の項目に出している空き（項目のパス → 空き。取れていない項目は入れない。M4-260）。</summary>
    Private ReadOnly _driveSpaces As New Dictionary(Of String, DriveSpace)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>
    ''' 空きの問い合わせの答えが一度でも届いた項目のパス（取れなかった答えも。ドライブの一覧の行の「確認中…」と「開けません」を分ける。02 §5.7。M4-270）。
    ''' </summary>
    Private ReadOnly _driveSpaceAnswered As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>ウィンドウがアクティブになったときに問い合わせ直す、前の問い合わせからの古さ（02 §4.1）。</summary>
    Private Shared ReadOnly DriveSpaceRefreshAge As TimeSpan = TimeSpan.FromMinutes(1)

    ''' <summary>空きを出すドライブ・共有の項目（ドライブ／ネットワークの節の直下で、デスクトップ・ダウンロードでないもの）のパス。</summary>
    Private Function DriveSpaceRoots() As List(Of String)
        If _drivesNode Is Nothing Then Return New List(Of String)()
        Return _drivesNode.Nodes.Cast(Of TreeNode)().Select(Function(node) TryCast(node.Tag, String)).
            Where(Function(path) path IsNot Nothing AndAlso Not _knownFolderPaths.Contains(path)).ToList()
    End Function

    ''' <summary>パスが root のドライブ・共有の項目（なければ Nothing）。</summary>
    Private Function DriveSpaceNode(root As String) As TreeNode
        If _drivesNode Is Nothing OrElse _knownFolderPaths.Contains(root) Then Return Nothing
        For Each node As TreeNode In _drivesNode.Nodes
            If String.Equals(TryCast(node.Tag, String), root, StringComparison.OrdinalIgnoreCase) Then Return node
        Next
        Return Nothing
    End Function

    ''' <summary>
    ''' ドライブ・共有の空きを問い合わせ直し、届いたら項目に映す（02 §4.1。M4-260）。maxAge より新しい結果があれば（ほかのウィンドウの問い合わせも）、
    ''' 問い合わせずにそれを使う。問い合わせている途中の場所は重ねない。並べ直しで外れた項目の空きは忘れる。
    ''' </summary>
    Private Sub RefreshDriveSpaces(maxAge As TimeSpan)
        If IsDisposed OrElse _drivesNode Is Nothing Then Return
        Dim roots As List(Of String) = DriveSpaceRoots()
        For Each gone As String In _driveSpaces.Keys.Where(Function(key) Not roots.Contains(key, StringComparer.OrdinalIgnoreCase)).ToList()
            ForgetDriveSpace(gone)
        Next
        For Each root As String In roots
            QueryDriveSpace(root, maxAge)
        Next
    End Sub

    ''' <summary>
    ''' 外れた・空きを出さなくなった（デスクトップ・ダウンロードへ役割が替わった）項目 root の空きを忘れ、まだ並んでいれば、ヒントをパスだけに戻す。
    ''' </summary>
    Private Sub ForgetDriveSpace(root As String)
        _driveSpaces.Remove(root)
        _driveSpaceAnswered.Remove(root)
        If _drivesNode Is Nothing Then Return
        For Each node As TreeNode In _drivesNode.Nodes
            If String.Equals(TryCast(node.Tag, String), root, StringComparison.OrdinalIgnoreCase) Then
                node.ToolTipText = root
            End If
        Next
    End Sub

    ''' <summary>アプリの中のファイル操作で変えたフォルダ folders のある、ドライブ・共有の空きだけを問い合わせ直す（02 §4.1）。</summary>
    Private Sub RefreshDriveSpacesFor(folders As IEnumerable(Of String))
        If IsDisposed OrElse _drivesNode Is Nothing Then Return
        Dim changed As List(Of String) = folders.Where(Function(folder) folder IsNot Nothing).ToList()
        For Each root As String In DriveSpaceRoots()
            If changed.Any(Function(folder) FolderPath.IsSameOrUnder(folder, root)) Then QueryDriveSpace(root, TimeSpan.Zero)
        Next
    End Sub

    ''' <summary>ドライブ・共有 root の空きを問い合わせ（UI スレッドの外で）、届いたら、その時点で並んでいる同じ項目に映す。</summary>
    Private Async Sub QueryDriveSpace(root As String, maxAge As TimeSpan)
        Dim space As DriveSpace
        Try
            space = Await AppServices.DriveSpaces.GetAsync(root, maxAge)
        Catch ex As Exception
            ' 想定外（取れないときは Nothing が返る）。空きは飾りなので、記録してヒントをパスだけにする（Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ドライブの空きを問い合わせる途中で想定外のエラー: " & root, ex)
            space = Nothing
        End Try
        If IsDisposed Then Return
        ApplyDriveSpace(root, space)
    End Sub

    ''' <summary>
    ''' ドライブ・共有 root の項目に、空き space を映す（取れなければ Nothing。ヒントをパスだけに戻す）。項目がもうなければ忘れるだけ。変わらなければ何もしない。
    ''' ヒントは、パスに続けて空き。
    ''' </summary>
    Private Sub ApplyDriveSpace(root As String, space As DriveSpace)
        Dim node As TreeNode = DriveSpaceNode(root)
        If node Is Nothing Then
            _driveSpaces.Remove(root)
            _driveSpaceAnswered.Remove(root)
            Return
        End If
        ' 初めての答えなら、取れなくても（前と同じ Nothing でも）、ドライブの一覧の行を「確認中…」から替える
        Dim firstAnswer As Boolean = _driveSpaceAnswered.Add(root)
        Dim shown As DriveSpace = Nothing
        _driveSpaces.TryGetValue(root, shown)
        If Object.Equals(shown, space) Then
            If firstAnswer Then RefreshDriveListViews()
            Return
        End If
        If space Is Nothing Then
            _driveSpaces.Remove(root)
        Else
            _driveSpaces(root) = space
        End If
        node.ToolTipText = If(space Is Nothing, root, root & vbCrLf & space.Text)
        ' 出しているドライブの一覧に書き足す（並べ方が合計サイズ・空き領域なら並べ直す。02 §5.7。M4-271）
        RefreshDriveListViews()
    End Sub

End Class
