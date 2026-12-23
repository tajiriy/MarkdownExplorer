Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウのサイドバーの組み立てと、ドライブ／ネットワークの節（02 §4.1、03 §1 の (3)・§4。M1-23）: 節の見出しとそのアイコン、字下げと
' 行の高さ、先頭のデスクトップ・ダウンロード（M4-259）とドライブ（割り当てたネットワークドライブと、索引のルートの UNC の場所も）の並べ直しと、表示名・アイコンの問い合わせ（UI スレッドの外）、
' サイドバーの項目のクリック・ダブルクリック・中クリック・Enter。ピンの節は ExplorerForm.Sidebar.vb、よく使う・最近使ったは ExplorerForm.SidebarUsage.vb、
' フォルダのツリーの読み直しは ExplorerForm.SidebarRefresh.vb。M4-209 で ExplorerForm.vb から移した。XML コメントは ExplorerForm.vb の側にだけ書く
' （部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>サイドバーの「ドライブ／ネットワーク」の節（M1-23）。</summary>
    Private _drivesNode As TreeNode

    ''' <summary>表示名とアイコンを問い合わせ中のドライブ（同じドライブに重ねて問い合わせないため）。</summary>
    Private ReadOnly _driveQueries As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>
    ''' ドライブ・共有の項目の種類の名前・アイコンの番号・CD・DVD か（項目のパス → 種類。問い合わせの答えが届いた項目だけ。問い合わせ直している間は前の値のまま。
    ''' ドライブの一覧の行。02 §5.7。M4-268）。
    ''' </summary>
    Private ReadOnly _driveKinds As New Dictionary(Of String, DriveKind)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>ドライブ・共有の種類の名前（取れなければ Nothing か空）・システムのイメージリストのアイコンの番号（取れなければ -1）・CD・DVD のドライブか（M4-268）。</summary>
    Private NotInheritable Class DriveKind

        Friend Sub New(typeName As String, iconIndex As Integer, optical As Boolean)
            Me.TypeName = typeName
            Me.IconIndex = iconIndex
            IsOptical = optical
        End Sub

        Friend ReadOnly Property TypeName As String
        Friend ReadOnly Property IconIndex As Integer
        Friend ReadOnly Property IsOptical As Boolean

    End Class

    ''' <summary>ドライブ／ネットワークの節の先頭に置いた、既知のフォルダ（デスクトップ・ダウンロード）の場所（ドライブを並べ直すたびに取り直す。M4-259）。</summary>
    Private ReadOnly _knownFolderPaths As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>節の先頭に置く既知のフォルダと、表示名を取れるまでの名前（この順に並べる。02 §4.1。M4-259）。</summary>
    Private Shared ReadOnly SidebarKnownFolderIds As Guid() = {KnownFolders.Desktop, KnownFolders.Downloads}
    Private Shared ReadOnly SidebarKnownFolderNames As String() = {"デスクトップ", "ダウンロード"}

    ''' <summary>サイドバーの項目のヒント（パス）が消えずに残らないようにする見張り（M4-225）。</summary>
    Private _sidebarTips As TreeToolTipGuard

    ''' <summary>
    ''' サイドバーを用意する（02 §4.1）。ドライブの節を置き、その上にピン留め・よく使う・最近使ったの節を足す（M1-92〜）。
    ''' アイコンは OS の小さいアイコンの大きさにする。0 番は空の絵（アイコンを取るまでと、知らせの行）。節の見出しも、ほかの項目と同じくツリーの
    ''' 開閉の印で開閉し、アイコンを付ける（子が見出しより一段右に下がる。03 §4。M4-37）。
    ''' </summary>
    Private Sub InitializeSidebar()
        SidebarImageList.ImageSize = ShellIcons.SmallIconSize(DeviceDpi)
        ' ImageList は絵を写して持つので、渡した絵は捨てる
        Using blank As New Bitmap(SidebarImageList.ImageSize.Width, SidebarImageList.ImageSize.Height)
            SidebarImageList.Images.Add(blank)
        End Using
        ' 字下げを詰める（96 DPI で 12px。デザイナの値は DPI に合わせて広がらないので、ここで決める。03 §4、M4-08）
        SidebarTree.Indent = LogicalToDeviceUnits(SidebarIndent)
        TreeViewStyle.Apply(SidebarTree)
        _sidebarTips = New TreeToolTipGuard(SidebarTree, Me)
        _drivesNode = New TreeNode("ドライブ／ネットワーク") With {.ImageIndex = 0, .SelectedImageIndex = 0}
        SidebarTree.Nodes.Add(_drivesNode)
        SetSectionIcon(_drivesNode, ThisPcShellName)
        LoadDrives()
        ' ピン留めの節（M1-92）を一番上に、その下によく使う・最近使った（M1-96・M1-96a）を足す
        StartPins()
        TreeViewStyle.SetRowSpacing(SidebarTree, LogicalToDeviceUnits(RowSpacing))
    End Sub

    ''' <summary>
    ''' サイドバーのイメージリストの大きさを、今の DPI の小さいアイコンの大きさに合わせる（DPI が変わったとき。拡大率の違うモニターへ窓を移した後。M4-370）。
    ''' ImageList は大きさを変えると入っている絵を失うので、絵を取り出して、新しい大きさに合わせて同じ順番・同じキーで入れ直す（番号で絵を持つ項目の
    ''' 番号を変えないため）。取り直さないので、拡大した絵は少しぼやける（アイコンは飾り。ドライブなどは問い合わせ直したときに新しい絵になる）。
    ''' </summary>
    Private Sub FitSidebarImageSize()
        Dim wanted As Size = ShellIcons.SmallIconSize(DeviceDpi)
        If SidebarImageList.ImageSize = wanted Then Return
        Dim keys As New List(Of String)
        Dim copies As New List(Of Bitmap)
        Try
            For i As Integer = 0 To SidebarImageList.Images.Count - 1
                keys.Add(SidebarImageList.Images.Keys(i))
                Using original As Image = SidebarImageList.Images(i)
                    copies.Add(New Bitmap(original, wanted))
                End Using
            Next
            SidebarImageList.Images.Clear()
            SidebarImageList.ImageSize = wanted
            For i As Integer = 0 To copies.Count - 1
                If String.IsNullOrEmpty(keys(i)) Then SidebarImageList.Images.Add(copies(i)) Else SidebarImageList.Images.Add(keys(i), copies(i))
            Next
        Finally
            For Each copy As Bitmap In copies
                copy.Dispose()
            Next
        End Try
    End Sub

    Private Sub SidebarTree_FontChanged(sender As Object, e As EventArgs) Handles SidebarTree.FontChanged
        If IsHandleCreated Then BeginInvoke(New MethodInvoker(Sub() If Not IsDisposed Then TreeViewStyle.SetRowSpacing(SidebarTree, LogicalToDeviceUnits(RowSpacing))))
    End Sub

    ''' <summary>サイドバーの字下げ（96 DPI での値。03 §4、M4-08）。</summary>
    Private Const SidebarIndent As Integer = 12

    ''' <summary>ハンドルを作り直したら（DPI の変更など）、テーマを当て直す。</summary>
    Private Sub SidebarTree_HandleCreated(sender As Object, e As EventArgs) Handles SidebarTree.HandleCreated
        TreeViewStyle.Apply(SidebarTree)
        TreeViewStyle.SetRowSpacing(SidebarTree, LogicalToDeviceUnits(RowSpacing))
    End Sub

    ' 節の見出しのアイコン（シェルの名前。標準エクスプローラと同じ絵を、その Windows から取る。03 §4。M4-37）
    ''' <summary>クイックアクセス: お気に入りの星。</summary>
    Private Const PinsShellName As String = "shell:::{323CA680-C24D-4099-B94D-446DD2D7249E}"
    ''' <summary>よく使う: よく使うフォルダー。</summary>
    Private Const FrequentShellName As String = "shell:::{3936E9E4-D92C-4EEE-A85A-BC16D5EA0819}"
    ''' <summary>ドライブ／ネットワーク: PC。</summary>
    Private Const ThisPcShellName As String = "shell:::{20D04FE0-3AEA-1069-A2D8-08002B30309D}"

    ''' <summary>最近使った: 最近使った項目のフォルダ（そのフォルダのアイコン）。</summary>
    Private Shared Function RecentShellName() As String
        Return Environment.GetFolderPath(Environment.SpecialFolder.Recent)
    End Function

    ''' <summary>
    ''' 節の見出しに、シェルの項目 shellName のアイコンを付ける（STA スレッドで取って、サイドバーのイメージリストに名前で足す。取れなければ空の絵のまま。
    ''' 03 §4。M4-37）。
    ''' </summary>
    Private Async Sub SetSectionIcon(node As TreeNode, shellName As String)
        If String.IsNullOrEmpty(shellName) Then Return
        Dim key As String = "section:" & shellName
        If SidebarImageList.Images.ContainsKey(key) Then
            node.ImageKey = key
            node.SelectedImageKey = key
            Return
        End If
        Dim image As Bitmap
        Try
            image = Await StaWorker.RunAsync("SectionIcon", Function() ShellIcons.SmallImageForShellName(shellName))
        Catch ex As Exception
            ' アイコンは飾りなので、取れなければ空の絵のまま続ける（その Windows にない項目など）
            AppServices.Log.Write(LogLevel.Warning, "サイドバーの見出しのアイコンを取れなかった: " & shellName, ex)
            Return
        End Try
        If image Is Nothing Then Return
        Try
            If IsDisposed Then Return
            ' 番号ではなく名前で付ける（ほかの絵を足しても、ずれない）
            If Not SidebarImageList.Images.ContainsKey(key) Then SidebarImageList.Images.Add(key, image)
            node.ImageKey = key
            node.SelectedImageKey = key
        Catch ex As Exception
            ' 想定外。飾りなので、記録して空の絵のまま続ける（Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "サイドバーの見出しのアイコンを付ける途中で想定外のエラー: " & shellName, ex)
        Finally
            image.Dispose()
        End Try
    End Sub

    ''' <summary>
    ''' ドライブの節を並べ直す（M1-23）。割り当てたネットワークドライブもここに並ぶ。ドライブの文字はすぐに並べ（問い合わせない）、
    ''' 表示名とアイコンは、ドライブごとに UI スレッドの外で取って入れ替える（切断したネットワークドライブで画面を止めない）。
    ''' ドライブの後に、索引のルートにした UNC の場所（<c>\\nas\share</c>。M1-34）を並べる。こちらは表示名を取らず、パスのまま出す
    ''' （シェルの表示名は共有の名前だけで、どのサーバーか分からないため）。ドライブの前に、デスクトップ・ダウンロードを並べる（場所は登録を読むだけで、
    ''' フォルダに触れない。表示名とアイコンは、ドライブと同じく UI スレッドの外で取る。M4-259）。並べ直しても残った項目は作り直さない（開いた
    ''' フォルダのツリーを保つ。M4-35a）。メディアを入れ替えうるドライブのツリーは畳む。
    ''' </summary>
    Private Sub LoadDrives()
        LoadDrives(keepRemovableTrees:=False)
    End Sub

    ''' <summary>
    ''' ドライブの節を並べ直す（<see cref="LoadDrives()"/>）。keepRemovableTrees が True なら、メディアを入れ替えうるドライブの開いたツリーも畳まない（ドライブの
    ''' 一覧での F5。開いているフォルダは F5 が読み直す。02 §5.7。M4-271）。
    ''' </summary>
    Private Sub LoadDrives(keepRemovableTrees As Boolean)
        ' 閉じる途中に、ドライブの抜き差しの知らせから呼ばれたとき
        If IsDisposed Then Return
        Dim drives As List(Of String) = Environment.GetLogicalDrives().Concat(RootLayout.Create(AppServices.Settings.Indexing.Roots).UncPaths()).
            Distinct(StringComparer.OrdinalIgnoreCase).ToList()
        ' デスクトップ・ダウンロードがドライブ・共有と同じ場所なら、ドライブ・共有の項目だけを出す（空きを出せるため）。2 つが同じ場所なら、デスクトップだけ
        ' （下の Distinct が先のものを残す）。場所が変わった項目は、パスが替わるので作り直して畳む（02 §4.1。M4-259）
        Dim driveKeys As New HashSet(Of String)(drives.Select(Function(drive) If(FolderPath.Normalize(drive), drive)), StringComparer.OrdinalIgnoreCase)
        Dim known As List(Of KeyValuePair(Of String, String)) = SidebarKnownFolders().Where(Function(pair) Not driveKeys.Contains(pair.Key)).ToList()
        _knownFolderPaths.Clear()
        _knownFolderPaths.UnionWith(known.Select(Function(pair) pair.Key))
        Dim roots As List(Of String) = known.Select(Function(pair) pair.Key).Concat(drives).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
        Dim wanted As New HashSet(Of String)(roots, StringComparer.OrdinalIgnoreCase)
        ' 項目を除く前にヒントを消す（M4-225）
        _sidebarTips?.Hide()
        SidebarTree.BeginUpdate()
        Try
            ' 外れたドライブ・共有の項目を除く（種類も忘れる）
            For i As Integer = _drivesNode.Nodes.Count - 1 To 0 Step -1
                Dim path As String = TryCast(_drivesNode.Nodes(i).Tag, String)
                If path Is Nothing OrElse Not wanted.Contains(path) Then _drivesNode.Nodes.RemoveAt(i)
            Next
            For Each gone As String In _driveKinds.Keys.Where(Function(key) Not wanted.Contains(key)).ToList()
                _driveKinds.Remove(gone)
            Next
            ' 並べる順にそろえる（残った項目を使い、なければ作る）。表示名とアイコンは、残った項目も取り直す（メディアの出し入れで替わるため）
            For k As Integer = 0 To roots.Count - 1
                Dim root As String = roots(k)
                Dim at As Integer = -1
                For j As Integer = k To _drivesNode.Nodes.Count - 1
                    If String.Equals(TryCast(_drivesNode.Nodes(j).Tag, String), root, StringComparison.OrdinalIgnoreCase) Then
                        at = j
                        Exit For
                    End If
                Next
                If at < 0 Then
                    Dim text As String = known.Where(Function(pair) String.Equals(pair.Key, root, StringComparison.OrdinalIgnoreCase)).Select(Function(pair) pair.Value).FirstOrDefault()
                    _drivesNode.Nodes.Insert(k, NewSidebarFolderNode(root, If(text, If(RootPath.IsUnc(root), root, root.TrimEnd("\"c)))))
                Else
                    If at <> k Then
                        Dim moved As TreeNode = _drivesNode.Nodes(at)
                        moved.Remove()
                        _drivesNode.Nodes.Insert(k, moved)
                    End If
                    ' メディアを入れ替えうるドライブは、前のメディアのツリーを残さない（畳んで、次に開いたときに読み直す）
                    If Not keepRemovableTrees AndAlso RootKinds.IsRemovableMedia(root) Then ResetSidebarFolder(_drivesNode.Nodes(k))
                    ' UNC の場所へ移したデスクトップ・ダウンロードを共有のルートにした（役割が替わった）ときは、共有の決まりどおりパスに戻す（逆向きは、
                    ' 下の LoadDriveInfo が表示名を入れる。M4-259）
                    If RootPath.IsUnc(root) AndAlso Not _knownFolderPaths.Contains(root) AndAlso Not String.Equals(_drivesNode.Nodes(k).Text, root, StringComparison.Ordinal) Then
                        _drivesNode.Nodes(k).Text = root
                    End If
                End If
                LoadDriveInfo(root)
            Next
            If Not _drivesCollapsed Then _drivesNode.Expand()
        Finally
            SidebarTree.EndUpdate()
        End Try
        ' ツリーの見張りを、残ったドライブに合わせる（差したドライブも、ローカルの固定ドライブか確かめ直す。M4-161）
        ResetTreeWatchers()
        ' ドライブ・共有の空きを問い合わせ直す（メディアの出し入れで替わるため。M4-260）
        RefreshDriveSpaces(TimeSpan.Zero)
        ' 出しているドライブの一覧も並べ直す（選んでいた行・フォーカス・スクロールは、残った行で保つ。02 §5.7。M4-271）
        RefreshDriveListViews()
    End Sub

    ''' <summary>
    ''' 節の先頭に置く既知のフォルダ（デスクトップ・ダウンロード）の、場所（<see cref="FolderPath.Normalize(String)"/> の形）と表示名を取れるまでの名前（この順）。
    ''' 場所を取れなかったものは除く（02 §4.1。M4-259）。
    ''' </summary>
    Private Shared Function SidebarKnownFolders() As List(Of KeyValuePair(Of String, String))
        Dim result As New List(Of KeyValuePair(Of String, String))()
        For k As Integer = 0 To SidebarKnownFolderIds.Length - 1
            Dim path As String = FolderPath.Normalize(KnownFolders.PathOf(SidebarKnownFolderIds(k)))
            If path Is Nothing Then
                AppServices.Log.Write(LogLevel.Info, "サイドバーに出す既知のフォルダの場所を取れなかった: " & SidebarKnownFolderNames(k))
                Continue For
            End If
            result.Add(New KeyValuePair(Of String, String)(path, SidebarKnownFolderNames(k)))
        Next
        Return result
    End Function

    ''' <summary>
    ''' ドライブの表示名とアイコン、種類の名前・アイコンの番号・CD・DVD か（ドライブの一覧。M4-268）を問い合わせて、その時点で並んでいる同じドライブの項目に
    ''' 入れる。問い合わせ中なら重ねて問い合わせない（切断したネットワークドライブは数十秒返らないことがあり、抜き差しのたびに待つスレッドが増えないように）。
    ''' アイコンの大きさはシステムの DPI のもの（モニターを移っても変えない）。
    ''' </summary>
    Private Async Sub LoadDriveInfo(root As String)
        If Not _driveQueries.Add(root) Then Return
        Dim info As ShellDriveInfo
        Dim optical As Boolean
        Try
            ' 種類を先に見る（後で例外になって、取ったアイコンを捨てそこねないように）
            Dim answer As Tuple(Of ShellDriveInfo, Boolean) = Await StaWorker.RunAsync("DriveInfo",
                Function()
                    Dim isOptical As Boolean = RootKinds.IsOptical(root)
                    Return Tuple.Create(ShellIcons.ForDrive(root), isOptical)
                End Function)
            info = answer.Item1
            optical = answer.Item2
        Catch ex As Exception
            ' 表示名とアイコンは飾りなので、取れなければドライブの文字のまま続ける。初めての問い合わせなら、種類は分からないまま確かめ終えたことにする
            ' （ドライブの一覧の行を「確認中…」のままにしないため。CD・DVD かも分からないので、そうでないものとして扱う）。前に取れていれば、その値のまま
            AppServices.Log.Write(LogLevel.Warning, "ドライブの表示名とアイコンを取れなかった: " & root, ex)
            If Not IsDisposed AndAlso Not _driveKinds.ContainsKey(root) AndAlso DriveSidebarNode(root) IsNot Nothing Then
                _driveKinds(root) = New DriveKind(Nothing, -1, False)
                RefreshDriveListViews()
            End If
            Return
        Finally
            _driveQueries.Remove(root)
        End Try
        If IsDisposed Then
            If info?.Image IsNot Nothing Then info.Image.Dispose()
            Return
        End If
        ' 待っている間に並べ直したら、今の項目に入れる。ドライブが外されていたら捨てる
        Dim node As TreeNode = DriveSidebarNode(root)
        If node Is Nothing Then
            If info?.Image IsNot Nothing Then info.Image.Dispose()
            Return
        End If
        _driveKinds(root) = New DriveKind(info?.TypeName, If(info Is Nothing, -1, info.IconIndex), optical)
        If info Is Nothing Then
            RefreshDriveListViews()
            Return
        End If
        Try
            If info.Image IsNot Nothing Then
                Dim at As Integer = SidebarImageList.Images.IndexOfKey(root)
                If at >= 0 Then
                    ' 同じ番号のまま差し替える（外して足し直すと後ろの絵の番号がずれ、番号で絵を持つほかの項目〔クイックアクセス・フォルダのツリー〕が
                    ' 別の絵になる。M4-35a）。差し替えは大きさをそろえない（足すときはそろえる）ので、イメージリストの大きさにする
                    Using sized As New Bitmap(info.Image, SidebarImageList.ImageSize)
                        SidebarImageList.Images(at) = sized
                    End Using
                Else
                    SidebarImageList.Images.Add(root, info.Image)
                End If
                node.ImageKey = root
                node.SelectedImageKey = root
            End If
            ' 共有は表示名を使わない（どのサーバーか分からないため）。デスクトップ・ダウンロードは、UNC の場所へ移していても表示名にする（M4-259）
            If Not String.IsNullOrEmpty(info.DisplayName) AndAlso (Not RootPath.IsUnc(root) OrElse _knownFolderPaths.Contains(root)) Then node.Text = info.DisplayName
        Catch ex As Exception
            ' 想定外。飾りなので、記録してドライブの文字のまま続ける
            AppServices.Log.Write(LogLevel.Error, "ドライブの表示名とアイコンを入れる途中で想定外のエラー: " & root, ex)
        Finally
            If info.Image IsNot Nothing Then info.Image.Dispose()
        End Try
        ' 出しているドライブの一覧に、表示名・アイコン・種類を映す（02 §5.7。M4-271）
        RefreshDriveListViews()
    End Sub

    ''' <summary>ドライブ／ネットワークの節の直下で、パスが root の項目（デスクトップ・ダウンロードも。なければ Nothing）。</summary>
    Private Function DriveSidebarNode(root As String) As TreeNode
        If _drivesNode Is Nothing Then Return Nothing
        Return _drivesNode.Nodes.Cast(Of TreeNode)().FirstOrDefault(Function(candidate) String.Equals(TryCast(candidate.Tag, String), root, StringComparison.OrdinalIgnoreCase))
    End Function

    ''' <summary>
    ''' サイドバーの項目のクリック（フォルダはそこへ移り、ファイルは開かずに場所を出して選ぶ。02 §4.1。M4-30。節・グループの見出しは何もしない。ただし、
    ''' ドライブ／ネットワークの節の見出しはドライブの一覧を出す。02 §5.7。M4-272）。ドライブ／ネットワークの項目は Tag がパス、ピンなどは
    ''' <see cref="SidebarEntry"/>（移った操作の種類も持つ。M1-91・M1-92）。中クリックは <see cref="SidebarTree_MouseUp"/>。
    ''' </summary>
    Private Sub SidebarTree_NodeMouseClick(sender As Object, e As TreeNodeMouseClickEventArgs) Handles SidebarTree.NodeMouseClick
        ' 開閉の印（▸。ピンのグループ・ドライブ・フォルダ）のクリックは、TreeView が開閉するだけにする（そこへ移らない。NodeMouseClick は印の
        ' クリックでも起きる。M4-35a）
        If SidebarTree.HitTest(e.Location).Location = TreeViewHitTestLocations.PlusMinus Then Return
        ' 文字の右（と左の空き）のクリックでも、その行を選ぶ。TreeView は文字・アイコンのクリックでしか選択を動かさないが、NodeMouseClick は行のどこでも
        ' 起きるので、選ばないと移った先と選択の色がずれる（03 §4。M4-79）
        If e.Button = MouseButtons.Left AndAlso SidebarTree.SelectedNode IsNot e.Node Then SidebarTree.SelectedNode = e.Node
        ' ドライブ／ネットワークの節の見出しは、アクティブなペインにドライブの一覧を出す（標準エクスプローラの「PC」と同じ。文字のダブルクリックでは、
        ' 1 回目で出して、TreeView が開閉もする。02 §4.1・§5.7。M4-272）
        If e.Node Is _drivesNode Then
            If e.Button = MouseButtons.Left Then ShowDriveList(ActivePane)
            Return
        End If
        Dim entry As SidebarEntry = SidebarEntryOf(e.Node)
        If entry Is Nothing Then Return
        If e.Button = MouseButtons.Left Then PerformSidebarAction(entry, SidebarGesture.Click)
    End Sub

    ''' <summary>
    ''' サイドバーの項目のダブルクリック（ファイルは開く。1 回目のクリックで場所を出した後。フォルダは何もしない。02 §4.1。M4-30）。見出しの開閉は TreeView に任せる。
    ''' </summary>
    Private Sub SidebarTree_NodeMouseDoubleClick(sender As Object, e As TreeNodeMouseClickEventArgs) Handles SidebarTree.NodeMouseDoubleClick
        If e.Button <> MouseButtons.Left Then Return
        Dim entry As SidebarEntry = SidebarEntryOf(e.Node)
        If entry IsNot Nothing Then PerformSidebarAction(entry, SidebarGesture.DoubleClick)
    End Sub

    ''' <summary>
    ''' サイドバーの項目の中クリック。フォルダは新しいタブ（後ろ。M4-20）、Markdown は新しいビューワで開く（M1-24・M2-50）。TreeView の NodeMouseClick は
    ''' 左・右のクリックでしか起きないので、マウスのボタンを離したときに、その位置の項目を見る。
    ''' </summary>
    Private Sub SidebarTree_MouseUp(sender As Object, e As MouseEventArgs) Handles SidebarTree.MouseUp
        If e.Button <> MouseButtons.Middle Then Return
        Dim node As TreeNode = SidebarTree.GetNodeAt(e.Location)
        ' ドライブ／ネットワークの節の見出しは、新しいタブ（後ろ）にドライブの一覧を出す（02 §5.7。M4-272）
        If node IsNot Nothing AndAlso node Is _drivesNode Then
            OpenFolderInNewTab(DriveListLocation.Path, NavigationSource.None)
            Return
        End If
        Dim entry As SidebarEntry = If(node Is Nothing, Nothing, SidebarEntryOf(node))
        If entry IsNot Nothing Then PerformSidebarAction(entry, SidebarGesture.NewTab)
    End Sub

    ''' <summary>
    ''' サイドバーの Enter（クリックと同じ。フォルダはそこへ移り、ファイルはそのファイルのあるフォルダを出して選ぶ。M4-30。Ctrl+Enter は ProcessCmdKey で受ける。
    ''' M1-98b。Shift+Enter も、前どおり同じ）。
    ''' </summary>
    Private Sub SidebarTree_KeyDown(sender As Object, e As KeyEventArgs) Handles SidebarTree.KeyDown
        If e.KeyCode <> Keys.Enter OrElse e.Control OrElse e.Alt OrElse SidebarTree.SelectedNode Is Nothing Then Return
        ' ドライブ／ネットワークの節の見出しは、ドライブの一覧を出す（クリックと同じ。02 §5.7。M4-272）
        If SidebarTree.SelectedNode Is _drivesNode Then
            e.SuppressKeyPress = True
            ShowDriveList(ActivePane)
            Return
        End If
        Dim entry As SidebarEntry = SidebarEntryOf(SidebarTree.SelectedNode)
        If entry Is Nothing Then Return
        e.SuppressKeyPress = True
        PerformSidebarAction(entry, SidebarGesture.Click)
    End Sub

    ''' <summary>
    ''' サイドバーで選んでいる項目を、新しいタブ・ビューワで開く（Ctrl+Enter。中クリックと同じ）。フォルダは新しいタブ（後ろ。M4-20）、Markdown は新しい
    ''' ビューワで開く（M3-00h）。ほかのファイル・見出しには何もしない（ドライブ／ネットワークの節の見出しは、新しいタブにドライブの一覧を出す。02 §5.7。M4-272）。
    ''' </summary>
    Private Sub OpenSidebarSelectionInNewTab()
        If SidebarTree.SelectedNode Is Nothing Then Return
        If SidebarTree.SelectedNode Is _drivesNode Then
            OpenFolderInNewTab(DriveListLocation.Path, NavigationSource.None)
            Return
        End If
        Dim entry As SidebarEntry = SidebarEntryOf(SidebarTree.SelectedNode)
        If entry IsNot Nothing Then PerformSidebarAction(entry, SidebarGesture.NewTab)
    End Sub

    ''' <summary>サイドバーの項目の行き先（見出しなら Nothing）。ドライブ／ネットワークの項目は、Tag のパスから作る。</summary>
    Private Shared Function SidebarEntryOf(node As TreeNode) As SidebarEntry
        Dim entry As SidebarEntry = TryCast(node.Tag, SidebarEntry)
        If entry IsNot Nothing Then Return entry
        Dim path As String = TryCast(node.Tag, String)
        Return If(path Is Nothing, Nothing, New SidebarEntry(path, True, NavigationSource.Drive))
    End Function

End Class
