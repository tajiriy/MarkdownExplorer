Imports System.Collections.Concurrent
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウのサイドバーのクイックアクセス（02 §4.1・§4.2、03 §1 の (3)。M1-92〜）。ピン留めの節を、グループごとに出す（よく使う・最近使ったの節は
' ExplorerForm.SidebarUsage.vb）。
' ピン・グループはデータベース（app.db）から UI スレッドの外で読み、変わったら読み直す（ほかのウィンドウで変えたときも）。
' 場所の有無（リンク切れ・未接続）は、UI スレッドの外で属性だけを読んで確かめる。XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>サイドバーの「クイックアクセス」の節（ピン留めした場所。M4-31 までは「ピン留め」）。</summary>
    Private _pinsNode As TreeNode

    ''' <summary>変わったら読み直すために見ているピンの置き場所（ウィンドウを閉じたら外す）。</summary>
    Private _watchedPins As PinStore

    ''' <summary>ピンを読み直した回数（読み直している間に、また変わったら、古い結果を出さない）。</summary>
    Private _pinsVersion As Integer

    ''' <summary>ピンの節を組み立てている間は True（そのときのグループの開閉は保存しない）。</summary>
    Private _buildingPins As Boolean

    ''' <summary>前に確かめたサイドバーの場所の有無（読み直したときに、確かめ終わるまでは前の表示を出す。ピン・よく使う・最近使ったで共通）。</summary>
    Private ReadOnly _locationStatuses As New Dictionary(Of String, LocationStatus)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>サイドバーのアイコン（種類のキー → SidebarImageList の番号）と、取りに行っている種類。</summary>
    Private ReadOnly _sidebarIcons As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _sidebarIconQueries As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>グループの開閉の保存（呼んだ順に 1 本ずつ書く）。</summary>
    Private _collapseSave As Task = Task.CompletedTask

    ''' <summary>
    ''' このスレッドでグループの開閉を保存しているウィンドウ（その保存で起きた変更の知らせでは、自分は読み直さない。表示はもう替わっているため。
    ''' ほかのウィンドウは読み直す）。
    ''' </summary>
    <ThreadStatic> Private Shared _savingCollapseFor As ExplorerForm

    ''' <summary>サイドバーの項目（ピン・よく使う・最近使った）の行き先と、移った操作の種類（利用として数える。M1-91）。</summary>
    Private NotInheritable Class SidebarEntry

        Public Sub New(path As String, isFolder As Boolean, source As NavigationSource, Optional label As String = Nothing, Optional pinId As Long = 0,
                       Optional [alias] As String = Nothing, Optional displayPath As String = Nothing)
            Me.Path = path
            Me.DisplayPath = If(String.IsNullOrEmpty(displayPath), path, displayPath)
            Me.IsFolder = isFolder
            Me.Source = source
            Me.Label = label
            Me.PinId = pinId
            Me.Alias = [alias]
        End Sub

        ''' <summary>ピンの別名（なければ Nothing。M1-94b）。</summary>
        Public ReadOnly Property [Alias] As String

        ''' <summary>ピンの番号（ピンでなければ 0）。</summary>
        Public ReadOnly Property PinId As Long

        ''' <summary>
        ''' 照合用の表記（ピン・利用の記録のパス。ドライブ／ネットワークの項目は、その場所）。場所の状態・外す・よく使うから外す・履歴から削除・付け替え・
        ''' 別名の索引の確かめ・ピン留め済みかの判定に使う（02 §4.2、07 §1 #315）。
        ''' </summary>
        Public ReadOnly Property Path As String

        ''' <summary>
        ''' 表示用の表記（使った人が使った表記。なければ <see cref="Path"/>）。出す名前・ヒント・知らせ・移る先（今も同じ場所を指すかを確かめてから）・
        ''' パスのコピーに使う（02 §4.2、07 §1 #315）。
        ''' </summary>
        Public ReadOnly Property DisplayPath As String

        Public ReadOnly Property IsFolder As Boolean
        Public ReadOnly Property Source As NavigationSource

        ''' <summary>表示する名前（別名か名前。状態の添え書きの前のもの。Nothing なら項目の文字のまま）。</summary>
        Public ReadOnly Property Label As String

    End Class

    ''' <summary>サイドバーのピンのグループの見出し。</summary>
    Private NotInheritable Class SidebarGroup

        Public Sub New(groupId As Long)
            Me.GroupId = groupId
        End Sub

        Public ReadOnly Property GroupId As Long

    End Class

    ''' <summary>サイドバーに「クイックアクセス」の節（ピン）を足し、app.db を開き終えたらピンを出す（M1-92）。</summary>
    Private Async Sub StartPins()
        _pinsNode = New TreeNode("クイックアクセス") With {.ImageIndex = 0, .SelectedImageIndex = 0}
        SidebarTree.Nodes.Insert(0, _pinsNode)
        SetSectionIcon(_pinsNode, PinsShellName)
        ' よく使う・最近使った（M1-96・M1-96a）はピン留めの下
        AddUsageSections()
        Dim startup As AppServices.QuickAccessStartup
        Try
            startup = Await AppServices.QuickAccess
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "サイドバーにピンを出せなかった", ex)
            If Not IsDisposed Then ShowQuickAccessUnavailable()
            Return
        End Try
        If IsDisposed Then Return
        If startup.Pins Is Nothing Then
            ' app.db を開けなかった（記録は開いた側が残している）
            ShowQuickAccessUnavailable()
            Return
        End If
        _watchedPins = startup.Pins
        AddHandler _watchedPins.Changed, AddressOf Pins_Changed
        LoadPins()
        StartUsageSections(startup.Usage, startup.Recent)
    End Sub

    ''' <summary>app.db を開けなかったので、ピン留め・よく使う・最近使ったの節に、その旨を出す。</summary>
    Private Sub ShowQuickAccessUnavailable()
        ShowSectionMessage(_pinsNode, "ピンを読み込めませんでした（ログを確認してください）")
        ShowSectionMessage(_frequentNode, "読み込めませんでした（ログを確認してください）")
        ShowSectionMessage(_recentNode, "読み込めませんでした（ログを確認してください）")
    End Sub

    ''' <summary>ピンの変更を見るのをやめる（ウィンドウを閉じたとき）。</summary>
    Private Sub StopPins()
        If _watchedPins IsNot Nothing Then RemoveHandler _watchedPins.Changed, AddressOf Pins_Changed
        _watchedPins = Nothing
        ' 読み直し・確かめの途中の結果を捨てる
        _pinsVersion += 1
        _editGroupAfterLoad = 0
    End Sub

    ''' <summary>ピン・グループが変わった（変えたスレッドから届く）。</summary>
    Private Sub Pins_Changed(sender As Object, e As EventArgs)
        ' 自分がグループの開閉を保存して起きた知らせなら、読み直さない（表示はもう替わっている。作り直すと選択・スクロールが失われる）
        If _savingCollapseFor Is Me Then Return
        PostToUi(AddressOf LoadPins)
        ' ピン留め済みの場所は、よく使うに出さない（02 §4.3）ので、よく使うも読み直す
        PostToUi(AddressOf LoadFrequent)
    End Sub

    ''' <summary>ピン・グループを UI スレッドの外で読み、節を作り直してから、場所の有無を確かめる。</summary>
    Private Async Sub LoadPins()
        Dim pins As PinStore = _watchedPins
        If pins Is Nothing OrElse IsDisposed Then Return
        If SidebarEditing() Then
            ' 名前を編集している間は作り直さない（打っている名前が消えるため）。編集を終えたら読み直す
            _pinsReloadPending = True
            Return
        End If
        _pinsReloadPending = False
        _pinsVersion += 1
        Dim version As Integer = _pinsVersion
        Dim groups As List(Of PinGroup)
        Try
            groups = Await Task.Run(Function() pins.GetGroups())
        Catch ex As Exception
            ' データベースを読めなかった（使用中など）。前の表示のまま
            AppServices.Log.Write(LogLevel.Warning, "ピンを読めなかった", ex)
            Return
        End Try
        If IsDisposed OrElse version <> _pinsVersion Then Return
        ShowPins(groups)
        CheckSidebarLocations(groups.SelectMany(Function(group) group.Pins).Select(Function(pin) pin.Path).ToList(), Function() version = _pinsVersion)
    End Sub

    ''' <summary>
    ''' 「ピン留め」の節を作り直す（02 §4.2）。グループを見出しにして、中のピンを並べる（別名があれば別名、なければ名前。ヒントにパス）。
    ''' グループの開閉は保存したとおりにする。ピンが 1 つもなければ、その旨を出す。残ったグループ・ピンの項目は作り直さずに使い回し、ピンの下の開いたツリーと、
    ''' 選んでいた項目（下のフォルダの項目も）を保つ（02 §4.1。M4-257）。
    ''' </summary>
    Private Sub ShowPins(groups As List(Of PinGroup))
        ' 選んでいた項目（グループ・ピン・ピンの下のフォルダ）は、作り直した後も選び直す
        Dim selectedNode As TreeNode = SidebarTree.SelectedNode
        Dim selectedKey As String = PinNodeKey(selectedNode)
        ' 作り直す前にヒントを消す（M4-225）
        _sidebarTips?.Hide()
        SidebarTree.BeginUpdate()
        _buildingPins = True
        Try
            ' 今のグループ・ピンの項目を番号で引く（同じ番号が 2 つあれば、最初のもの）
            Dim oldGroups As New Dictionary(Of Long, TreeNode)()
            Dim oldPins As New Dictionary(Of Long, TreeNode)()
            For Each groupNode As TreeNode In _pinsNode.Nodes
                Dim group As SidebarGroup = TryCast(groupNode.Tag, SidebarGroup)
                If group Is Nothing Then Continue For
                If Not oldGroups.ContainsKey(group.GroupId) Then oldGroups.Add(group.GroupId, groupNode)
                For Each child As TreeNode In groupNode.Nodes
                    Dim entry As SidebarEntry = TryCast(child.Tag, SidebarEntry)
                    If entry IsNot Nothing AndAlso entry.PinId <> 0 AndAlso Not oldPins.ContainsKey(entry.PinId) Then oldPins.Add(entry.PinId, child)
                Next
            Next
            Dim shown As List(Of PinGroup) = groups.Where(Function(group) group.Pins.Count > 0 OrElse group.Name <> PinStore.UncategorizedName).ToList()
            Dim groupNodes As New List(Of TreeNode)()
            If shown.Count = 0 Then
                groupNodes.Add(New TreeNode("（ピンはまだありません）") With {
                    .ForeColor = SystemColors.GrayText, .ImageIndex = 0, .SelectedImageIndex = 0,
                    .ToolTipText = "一覧で選んで Ctrl+Shift+P を押すか、ここへドラッグすると、ピン留めできます。右クリックで、表示中のフォルダもピン留めできます"})
            End If
            For Each group As PinGroup In shown
                Dim groupNode As TreeNode = Nothing
                If oldGroups.TryGetValue(group.Id, groupNode) Then
                    oldGroups.Remove(group.Id)
                    If groupNode.Text <> group.Name Then groupNode.Text = group.Name
                Else
                    groupNode = New TreeNode(group.Name) With {.Tag = New SidebarGroup(group.Id), .ImageIndex = 0, .SelectedImageIndex = 0}
                End If
                ArrangeSidebarNodes(groupNode, group.Pins.Select(Function(pin) PinNodeFor(pin, oldPins)).ToList())
                groupNodes.Add(groupNode)
            Next
            ArrangeSidebarNodes(_pinsNode, groupNodes)
            For k As Integer = 0 To shown.Count - 1
                If shown(k).Collapsed Then groupNodes(k).Collapse() Else groupNodes(k).Expand()
            Next
            ' 畳んだ節は、読み直しで開き直さない（B-EX-11 (e)）
            If Not _pinsCollapsed Then _pinsNode.Expand()
            If selectedNode IsNot Nothing AndAlso selectedNode.TreeView IsNot Nothing Then
                ' 残った項目（使い回した・動かしていない）。動かした項目は選択が外れているので、選び直す
                If SidebarTree.SelectedNode IsNot selectedNode Then SidebarTree.SelectedNode = selectedNode
            ElseIf selectedKey IsNot Nothing Then
                For Each groupNode As TreeNode In _pinsNode.Nodes
                    If PinNodeKey(groupNode) = selectedKey Then SidebarTree.SelectedNode = groupNode
                    For Each child As TreeNode In groupNode.Nodes
                        If PinNodeKey(child) = selectedKey Then SidebarTree.SelectedNode = child
                    Next
                Next
            End If
        Finally
            _buildingPins = False
            SidebarTree.EndUpdate()
        End Try
        ' 除いたピンの下の開いたフォルダの見張りを外し、作り直しの途中で読み直さなかった分を張り直す（M4-257）
        UpdateTreeWatchers()
        ' 作ったばかりのグループは、名前をすぐ打てるようにする（M1-94a）
        If _editGroupAfterLoad <> 0 Then
            Dim created As TreeNode = FindGroupNode(_editGroupAfterLoad)
            If created IsNot Nothing Then
                _editGroupAfterLoad = 0
                BeginSidebarEdit(created)
            End If
        End If
    End Sub

    ''' <summary>
    ''' ピン pin の項目（oldPins に同じ番号の項目があれば、それを取り出して使い回す。下の開いたツリーを保つ。場所〔表示用の表記〕が替わった〔付け替えた〕
    ''' フォルダのピンは畳み、次に開いたときに読み直す。M4-257）。名前・ヒントは表示用の表記（ピン留めしたときの表記。07 §1 #315）、場所の状態は照合用の表記で。
    ''' </summary>
    Private Function PinNodeFor(pin As Pin, oldPins As Dictionary(Of Long, TreeNode)) As TreeNode
        Dim label As String = If(pin.Alias, LocationName(pin.DisplayPath))
        Dim entry As New SidebarEntry(pin.Path, pin.IsFolder, NavigationSource.Pin, label, pin.Id, pin.Alias, pin.DisplayPath)
        Dim node As TreeNode = Nothing
        If oldPins.TryGetValue(pin.Id, node) Then
            oldPins.Remove(pin.Id)
            Dim old As SidebarEntry = DirectCast(node.Tag, SidebarEntry)
            node.Tag = entry
            If Not pin.IsFolder Then
                node.Nodes.Clear()
            ElseIf Not old.IsFolder OrElse Not String.Equals(old.DisplayPath, entry.DisplayPath, StringComparison.OrdinalIgnoreCase) Then
                ' 前の場所のツリー・リンクの印を残さない
                _linkFolderNodes.Remove(node)
                ResetSidebarFolder(node)
            End If
        Else
            node = New TreeNode(label) With {.Tag = entry}
            ' フォルダのピンは、ドライブ・共有の項目と同じく、開いてみるまで分からないので開閉の印を出す（02 §4.1）
            If pin.IsFolder Then node.Nodes.Add(NewFolderPlaceholder(FolderLoadingText))
        End If
        Dim status As LocationStatus
        ApplyLocationStatus(node, If(_locationStatuses.TryGetValue(pin.Path, status), status, LocationStatus.Available))
        SetSidebarIcon(node, IconKeyOf(pin.Path, pin.IsFolder))
        Return node
    End Function

    ''' <summary>
    ''' parent の子を wanted の項目と順にそろえる（wanted にない子は除き、並びが同じ項目は動かさない。動かす項目は、ほかの親から外して入れる。開いた下は
    ''' WinForms が付け直したときに開き直す。M4-257）。
    ''' </summary>
    Private Shared Sub ArrangeSidebarNodes(parent As TreeNode, wanted As List(Of TreeNode))
        Dim keep As New HashSet(Of TreeNode)(wanted)
        For i As Integer = parent.Nodes.Count - 1 To 0 Step -1
            If Not keep.Contains(parent.Nodes(i)) Then parent.Nodes.RemoveAt(i)
        Next
        For k As Integer = 0 To wanted.Count - 1
            Dim node As TreeNode = wanted(k)
            If k < parent.Nodes.Count AndAlso parent.Nodes(k) Is node Then Continue For
            If node.Parent IsNot Nothing OrElse node.TreeView IsNot Nothing Then node.Remove()
            parent.Nodes.Insert(k, node)
        Next
    End Sub

    ''' <summary>グループ・ピンの項目を見分けるキー（作り直した後に選び直すため。ほかは Nothing）。</summary>
    Private Shared Function PinNodeKey(node As TreeNode) As String
        If node Is Nothing Then Return Nothing
        Dim group As SidebarGroup = TryCast(node.Tag, SidebarGroup)
        If group IsNot Nothing Then Return "g" & group.GroupId.ToString(Globalization.CultureInfo.InvariantCulture)
        Dim entry As SidebarEntry = TryCast(node.Tag, SidebarEntry)
        If entry IsNot Nothing AndAlso entry.PinId <> 0 Then Return "p" & entry.PinId.ToString(Globalization.CultureInfo.InvariantCulture)
        Return Nothing
    End Function

    ''' <summary>サイドバーの節に、知らせを 1 行だけ出す（そのときの開閉は、利用者の操作として覚えない）。</summary>
    Private Sub ShowSectionMessage(section As TreeNode, message As String)
        _buildingUsageSections = True
        Try
            section.Nodes.Clear()
            section.Nodes.Add(New TreeNode(message) With {.ForeColor = SystemColors.GrayText, .ImageIndex = 0, .SelectedImageIndex = 0})
            section.Expand()
        Finally
            _buildingUsageSections = False
        End Try
    End Sub

    ''' <summary>サイドバーのピン・よく使う・最近使ったの項目（グループの中も）。</summary>
    Private Iterator Function QuickAccessEntryNodes() As IEnumerable(Of TreeNode)
        For Each section As TreeNode In {_pinsNode, _frequentNode, _recentNode}
            If section Is Nothing Then Continue For
            For Each node As TreeNode In section.Nodes
                If TypeOf node.Tag Is SidebarEntry Then Yield node
                For Each child As TreeNode In node.Nodes
                    If TypeOf child.Tag Is SidebarEntry Then Yield child
                Next
            Next
        Next
    End Function

    ''' <summary>
    ''' サイドバーの場所（ピン・よく使う・最近使った）の有無を、UI スレッドの外で並べて確かめ（属性だけを読む）、リンク切れ・見つからない・未接続を表示に映す
    ''' （02 §4.2・§2.7）。待つのは <see cref="LocationProbe.ListTimeout"/> まで（超えたら未接続）。確かめている間に読み直したら（isCurrent が False）、古い結果は出さない。
    ''' </summary>
    Private Async Sub CheckSidebarLocations(locations As List(Of String), isCurrent As Func(Of Boolean))
        If locations.Count = 0 Then Return
        Dim paths As List(Of String) = locations.Distinct(StringComparer.OrdinalIgnoreCase).ToList()
        Dim statuses As Dictionary(Of String, LocationStatus)
        Try
            statuses = Await Task.Run(Function() CheckLocations(paths))
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "サイドバーの場所を確かめられなかった", ex)
            Return
        End Try
        If IsDisposed OrElse Not isCurrent() Then Return
        For Each pair As KeyValuePair(Of String, LocationStatus) In statuses
            _locationStatuses(pair.Key) = pair.Value
        Next
        SidebarTree.BeginUpdate()
        Try
            ' 同じ場所がほかの節にもあれば、そちらにも映す
            For Each node As TreeNode In QuickAccessEntryNodes()
                Dim status As LocationStatus
                If statuses.TryGetValue(DirectCast(node.Tag, SidebarEntry).Path, status) Then ApplyLocationStatus(node, status)
            Next
        Finally
            SidebarTree.EndUpdate()
        End Try
    End Sub

    ''' <summary>
    ''' 場所の有無を並べて確かめる（UI スレッドの外で呼ぶ）。未接続の索引のルートの中の場所は、属性を読まずに未接続にする（02 §2.7 の「場所の状態」。
    ''' ピンもリンク切れにしない。M1-98a）。時間内に終わらなかった場所は未接続。
    ''' </summary>
    Private Shared Function CheckLocations(paths As List(Of String)) As Dictionary(Of String, LocationStatus)
        ' 確かめは Core の部品にまとめてある（未接続のルートの中は読まない、確かめている途中の場所は待つ、時間切れは未接続。M2-00a）
        Return AppServices.Locations.Check(paths, LocationProbe.ListTimeout).ToDictionary(
            Function(pair) pair.Key, Function(pair) pair.Value.Status, StringComparer.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' サイドバーの項目に、場所の有無を映す（見つからない・未接続は薄い色で、名前の後ろとヒントに添える）。見つからないピンは「リンク切れ」（付け替えられる）、
    ''' よく使う・最近使ったは「見つかりません」と添える。ヒントのパスは表示用の表記（07 §1 #315）。
    ''' </summary>
    Private Shared Sub ApplyLocationStatus(node As TreeNode, status As LocationStatus)
        Dim entry As SidebarEntry = DirectCast(node.Tag, SidebarEntry)
        Dim label As String = If(entry.Label, node.Text)
        Select Case status
            Case LocationStatus.Missing
                node.Text = label & If(entry.PinId <> 0, "（リンク切れ）", "（見つかりません）")
                node.ForeColor = SystemColors.GrayText
                node.ToolTipText = entry.DisplayPath & vbCrLf & "見つかりません（移動・削除された）"
            Case LocationStatus.Unavailable
                node.Text = label & "（未接続）"
                node.ForeColor = SystemColors.GrayText
                node.ToolTipText = entry.DisplayPath & vbCrLf & "未接続です（場所につながりません）"
            Case Else
                node.Text = label
                node.ForeColor = Color.Empty
                node.ToolTipText = entry.DisplayPath
        End Select
    End Sub

    ''' <summary>パスの最後の部分（ドライブの直下などは、パスのまま）。</summary>
    Private Shared Function LocationName(path As String) As String
        Dim name As String = FolderPath.GetName(path)
        Return If(String.IsNullOrEmpty(name), path, name)
    End Function

    ''' <summary>サイドバーのアイコンの種類のキー（拡張子ごと。ファイルごとに違う種類〔.exe など〕も拡張子のアイコンにする）。</summary>
    Private Shared Function IconKeyOf(path As String, isFolder As Boolean) As String
        Return If(IconKey.ForName(LocationName(path), isFolder, False), IO.Path.GetExtension(path).ToLowerInvariant())
    End Function

    ''' <summary>
    ''' サイドバーの項目に、種類のアイコンを付ける。まだ取っていない種類は、STA スレッドで取ってから付ける（取るまでは空の絵。取れなければ空のまま）。
    ''' </summary>
    Private Async Sub SetSidebarIcon(node As TreeNode, key As String)
        Dim index As Integer
        If _sidebarIcons.TryGetValue(key, index) Then
            node.ImageIndex = index
            node.SelectedImageIndex = index
            Return
        End If
        node.ImageIndex = 0
        node.SelectedImageIndex = 0
        If Not _sidebarIconQueries.Add(key) Then Return
        Dim image As Bitmap
        Try
            image = Await StaWorker.RunAsync("SidebarIcon", Function() ShellIcons.SmallImageForKey(key))
        Catch ex As Exception
            ' アイコンは飾りなので、取れなければ空の絵のまま続ける（その種類は、もう取りに行かない）
            AppServices.Log.Write(LogLevel.Warning, "サイドバーのアイコンを取れなかった: " & key, ex)
            _sidebarIcons(key) = 0
            Return
        Finally
            _sidebarIconQueries.Remove(key)
        End Try
        If image Is Nothing Then
            _sidebarIcons(key) = 0
            Return
        End If
        ' app.db を開けなかった起動でも、ツリーのフォルダのアイコンは付ける（閉じたときだけ捨てる。B-EX-11 (d)）
        If IsDisposed OrElse Disposing Then
            image.Dispose()
            Return
        End If
        ' ImageList は絵を写して持つので、渡した絵は捨てる
        SidebarImageList.Images.Add(image)
        image.Dispose()
        index = SidebarImageList.Images.Count - 1
        _sidebarIcons(key) = index
        ' 待っている間に作り直した項目にも付ける
        For Each child As TreeNode In QuickAccessEntryNodes()
            Dim entry As SidebarEntry = DirectCast(child.Tag, SidebarEntry)
            If String.Equals(IconKeyOf(entry.Path, entry.IsFolder), key, StringComparison.OrdinalIgnoreCase) Then
                child.ImageIndex = index
                child.SelectedImageIndex = index
            End If
        Next
        ' ドライブ・共有とフォルダのピンの下のフォルダの項目（M4-35・M4-257）
        If String.Equals(key, IconKey.Folder, StringComparison.OrdinalIgnoreCase) AndAlso _drivesNode IsNot Nothing Then
            Dim roots As IEnumerable(Of TreeNode) = _drivesNode.Nodes.Cast(Of TreeNode)().Concat(QuickAccessEntryNodes().Where(AddressOf IsPinNode))
            For Each root As TreeNode In roots
                For Each child As TreeNode In SidebarFolderNodes(root)
                    child.ImageIndex = index
                    child.SelectedImageIndex = index
                Next
            Next
        End If
    End Sub

    ''' <summary>
    ''' サイドバーの項目への操作（クリック・Enter・ダブルクリック・中クリック・Ctrl+Enter）を行う。何をするかは Core の <see cref="SidebarActions"/>
    ''' で決める（02 §4.1。07 §1 #265。M4-30）。フォルダへ移ったときは、節の種類で利用として数える（ピンなどから移ったフォルダはすぐ。02 §4.3、M1-91）。
    ''' ファイルはクリックでは開かずに場所を出し（利用に数えない）、ダブルクリックで開く（開いたら数える）。
    ''' 移る先は表示用の表記（今も照合用と同じ場所を指すかを確かめてから。指さなければ照合用の表記で移って知らせる。02 §4.2、07 §1 #315）。
    ''' </summary>
    Private Sub PerformSidebarAction(entry As SidebarEntry, gesture As SidebarGesture)
        ' zip は、中クリック・Ctrl+Enter ではフォルダと同じく新しいタブで中を開く（クリックは場所を出し、ダブルクリックは中へ移る。02 §5.6。M4-106）
        Dim asFolder As Boolean = entry.IsFolder OrElse (gesture = SidebarGesture.NewTab AndAlso Core.Archives.ArchivePath.IsZipName(LocationName(entry.Path)))
        ' サイドバーはアクティブなペインに効く（確かめている間にアクティブなペインを替えたら、OpenDisplayPath が版で打ち切る。02 §5.1）
        Dim pane As ExplorerPane = ActivePane
        Select Case SidebarActions.ActionFor(asFolder, IsMarkdownName(LocationName(entry.Path)), gesture)
            Case SidebarAction.Navigate
                OpenDisplayPath(pane, entry.DisplayPath, entry.Path, Sub(target, notice) LoadFolder(pane, New FolderLoad(target) With {.Usage = entry.Source, .Loaded = NoticeWhenLoaded(pane, notice)}))
            Case SidebarAction.Reveal
                OpenDisplayPath(pane, entry.DisplayPath, entry.Path, Sub(target, notice) RevealSidebarFile(pane, target, notice))
            Case SidebarAction.Open
                OpenDisplayPath(pane, entry.DisplayPath, entry.Path, Sub(target, notice) OpenItem(pane, target, New FileEntry(LocationName(target), IO.FileAttributes.Normal, 0, DateTime.MinValue)))
            Case SidebarAction.OpenInNewTab
                OpenDisplayPath(pane, entry.DisplayPath, entry.Path, (Sub(target, notice) OpenFolderInNewTab(target, entry.Source)), movesHere:=False)
            Case SidebarAction.OpenInNewViewer
                OpenDisplayPath(pane, entry.DisplayPath, entry.Path, (Sub(target, notice) OpenInViewer(target, 0, newWindow:=True)), movesHere:=False)
        End Select
    End Sub

    ''' <summary>
    ''' サイドバーのファイルの、ファイルのあるフォルダを一覧に出して、そのファイルを選ぶ（開かない。利用に数えない。02 §4.1。M4-30）。親フォルダを開けなければ、
    ''' フォルダへ移れなかったときと同じ知らせ（LoadFolder）。親は出せたがファイルが一覧にない（消えた・隠しファイルを表示していない）ときは、何も選ばずに
    ''' 知らせる（索引からは消さない）。notice があれば、出し終えたときにステータスバーに出す（表示用の表記で移れなかった。07 §1 #315）。
    ''' </summary>
    Private Sub RevealSidebarFile(pane As ExplorerPane, path As String, Optional notice As String = Nothing)
        Dim parent As String = FolderPath.GetParent(path)
        If parent Is Nothing Then Return
        Dim name As String = FolderPath.GetName(path)
        LoadFolder(pane, New FolderLoad(parent) With {.SelectName = name, .Loaded = Sub()
                               ' 知らせは出し終えたペインのもの（アクティブでなければ、アクティブにしたときに出す。M4-172 のレビュー）
                               If pane.Contents.Entries.Any(Function(item) item IsNot Nothing AndAlso String.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)) Then
                                   If notice IsNot Nothing Then ShowPaneNotice(pane, notice)
                                   Return
                               End If
                               ShowPaneNotice(pane, "一覧にありません（消えたか、隠しファイルです）: " & path)
                           End Sub})
    End Sub

    ''' <summary>
    ''' ピン留めを切り替える（Ctrl+Shift+P。02 §4.2、M1-93）。サイドバーにフォーカスがあれば、選んでいる項目（ピンなら外す）。ほかでは、一覧で選んでいる項目
    ''' （検索結果・候補なら、その行。何も選んでいなければ表示中のフォルダ）。選んだものがすべてピン留め済みなら外し、そうでなければピン留めする。
    ''' 新しいピンは、サイドバーで選んでいるグループ（なければ「未分類」）に入れる。
    ''' </summary>
    Private Async Sub TogglePinForSelection()
        Dim pins As PinStore = _watchedPins
        If pins Is Nothing Then
            MessageLabel.PlainText = "ピン留めを使えません（app.db を開けませんでした）"
            Return
        End If
        ' 確かめている間に、また押されても重ねない（ダイアログが 2 つ出る・外した後に足し直す、を防ぐ）
        If _togglingPin Then Return
        Dim items As New List(Of Tuple(Of String, Boolean))()
        ' よく使う・最近使ったの項目（新しいピンに、表示用の表記を覚えさせる。07 §1 #315）
        Dim usageEntry As SidebarEntry = Nothing
        If SidebarCommandActive() Then
            Dim entry As SidebarEntry = SidebarCommandEntry()
            If entry IsNot Nothing Then items.Add(Tuple.Create(entry.Path, entry.IsFolder))
            If entry IsNot Nothing AndAlso entry.PinId = 0 Then usageEntry = entry
        Else
            ' zip の中の項目・場所は、ピン留めできない（02 §5.6。M4-106）
            If RefuseInZipView("zip の中の項目は、クイックアクセスにピン留めできません") Then Return
            items.AddRange(SelectedItemsForPin())
        End If
        If items.Count = 0 Then
            ' サイドバーのグループ・節の見出しは、ピン留めできない（03 §5。M1-98b）
            If SidebarCommandActive() Then
                MessageLabel.PlainText = "ピン留めする項目を選んでください（見出しはピン留めできません）"
            ElseIf ActivePane.IsShowingDrives Then
                ' ドライブの一覧で行を選んでいない（表示中の場所には効かせない。02 §5.7。M4-273）
                MessageLabel.PlainText = DriveListSelectNotice
            End If
            Return
        End If
        Dim groupId As Long? = SelectedPinGroup()
        _togglingPin = True
        Try
            ' 外すピンに別名があれば、先に確かめる（別名は、もう一度ピン留めしても戻らない。02 §4.2、M1-98b）
            Dim aliased As List(Of Pin)
            Try
                ' よく使う・最近使ったの項目は、表示用の表記が今も同じ場所を指せば、その表記でピン留めする（新しいピンがその表記で出る。ピンの項目は
                ' 照合用の表記のまま外す）
                If usageEntry IsNot Nothing Then items(0) = Tuple.Create(Await AppServices.ChooseOpenPathAsync(usageEntry.DisplayPath, usageEntry.Path), usageEntry.IsFolder)
                aliased = Await Task.Run(Function() PinActions.AliasedPinsToRemove(pins, items, AddressOf AppServices.ResolveNotation))
            Catch ex As Exception
                AppServices.Log.Write(LogLevel.Warning, "ピン留め・解除の前に、ピンを読めなかった", ex)
                If Not IsDisposed Then MessageLabel.PlainText = "ピン留め・解除できませんでした（" & ex.Message & "）"
                Return
            End Try
            If IsDisposed Then Return
            If aliased.Count = 0 Then
                RunPinAction(Function(resolve) PinActions.Toggle(pins, items, groupId, resolve))
            ElseIf ConfirmUnpinAliased(aliased.Select(Function(pin) pin.Alias)) Then
                ' 確かめた後は外すだけ（確かめている間にほかのウィンドウで外していても、ピン留めには回らない）
                RunPinAction(Function(resolve) PinActions.Unpin(pins, items, resolve))
            End If
        Finally
            _togglingPin = False
        End Try
    End Sub

    ''' <summary>ピン留めの切り替えを確かめている途中（Ctrl+Shift+P を重ねない）。</summary>
    Private _togglingPin As Boolean

    ''' <summary>別名のあるピンを外す前に確かめる（既定は「いいえ」）。外してよければ True。</summary>
    Private Function ConfirmUnpinAliased(aliases As IEnumerable(Of String)) As Boolean
        Dim names As String = String.Join("、", aliases.Select(Function(name) "「" & name & "」"))
        Return MessageBox.Show(Me, "別名のあるピンのピン留めを外しますか？" & vbCrLf & "別名（" & names & "）も消えます（もう一度ピン留めしても戻りません）。",
                               "クイックアクセスからピン留めを外す", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) = DialogResult.Yes
    End Function

    ''' <summary>
    ''' 一覧で選んでいる項目（パス、フォルダか）。何も選んでいなければ、フォルダ表示では表示中のフォルダ（タブを出し直している途中は、履歴の今の項目。
    ''' <see cref="PaneFolder"/>）。
    ''' </summary>
    Private Function SelectedItemsForPin() As List(Of Tuple(Of String, Boolean))
        ' 決め方は Core の SelectionTargets（M4-353a）。ドライブの一覧では、選んでいる行のドライブ・共有（選んでいなければ空。一覧はフォルダではないので、
        ' 表示中の場所に戻らない。02 §5.7。M4-270）
        If ActivePane.IsShowingDrives Then Return SelectionTargets.PinItems(True, SelectedDriveRoots(ActivePane), Nothing, Nothing)
        Dim rows As New List(Of SelectionRow)()
        For Each index As Integer In ActivePane.List.SelectedIndices
            rows.Add(SelectionRowAt(ActivePane, index))
        Next
        Dim folder As String = PaneFolder(ActivePane)
        ' タブを出し直している途中のドライブの一覧（行をまだ作っていない）も、表示中の場所に戻らない（結果の表示でも戻らない）
        If ActivePane.IsShowingResults OrElse IsDriveListLocation(ActivePane) Then folder = Nothing
        Return SelectionTargets.PinItems(False, Nothing, rows, folder)
    End Function

    ''' <summary>サイドバーで選んでいるグループ（グループの見出しか、その中のピン）。なければ Nothing（「未分類」に入れる）。</summary>
    Private Function SelectedPinGroup() As Long?
        ' ツリーの右クリックメニューから呼んだときは、右クリックした項目で決める（ツリーの項目なら「未分類」。M4-160）
        Return PinGroupIdOf(If(_sidebarCommandNode, SidebarTree.SelectedNode))
    End Function

    ''' <summary>
    ''' node が入っているグループの見出しの項目（グループの見出しならそれ自身）。クイックアクセスの節の見出し・「ピンはまだありません」の行・ほかの節の項目なら Nothing。
    ''' </summary>
    Private Shared Function PinGroupNodeOf(node As TreeNode) As TreeNode
        If node Is Nothing Then Return Nothing
        If TryCast(node.Tag, SidebarGroup) IsNot Nothing Then Return node
        If node.Parent IsNot Nothing AndAlso TryCast(node.Parent.Tag, SidebarGroup) IsNot Nothing Then Return node.Parent
        Return Nothing
    End Function

    ''' <summary>node が入っているグループの番号（グループがなければ Nothing。新しいピンは「未分類」に入る）。</summary>
    Private Shared Function PinGroupIdOf(node As TreeNode) As Long?
        Dim groupNode As TreeNode = PinGroupNodeOf(node)
        Return If(groupNode Is Nothing, CType(Nothing, Long?), DirectCast(groupNode.Tag, SidebarGroup).GroupId)
    End Function

    ''' <summary>
    ''' ピン留め・解除を UI スレッドの外で行い、結果をステータスバーに出す（表記は利用の記録と同じくそろえる。07 §1 #71）。サイドバーは、変更の知らせで読み直す。
    ''' </summary>
    Private Async Sub RunPinAction(action As Func(Of Func(Of String, String), PinActionResult))
        Dim result As PinActionResult
        Try
            result = Await Task.Run(Function() action(AddressOf AppServices.ResolveNotation))
        Catch ex As Exception
            ' データベースに書けなかった（使用中など）・グループが消えていた。記録して知らせる
            AppServices.Log.Write(LogLevel.Warning, "ピン留め・解除できなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "ピン留め・解除できませんでした（" & ex.Message & "）"
            Return
        End Try
        If IsDisposed Then Return
        If result.Pinned > 0 Then
            MessageLabel.PlainText = String.Format(Globalization.CultureInfo.CurrentCulture, "ピン留めしました（{0:N0} 件）", result.Pinned)
        ElseIf result.Unpinned > 0 Then
            MessageLabel.PlainText = String.Format(Globalization.CultureInfo.CurrentCulture, "ピン留めを外しました（{0:N0} 件）", result.Unpinned)
        ElseIf result.Moved > 0 Then
            MessageLabel.PlainText = String.Format(Globalization.CultureInfo.CurrentCulture, "ピンをグループへ動かしました（{0:N0} 件）", result.Moved)
        Else
            MessageLabel.PlainText = "すでにピン留めしています"
        End If
    End Sub

    ''' <summary>ドロップ先として強調している項目（なければ Nothing）。</summary>
    Private _dropHighlightNode As TreeNode

    ''' <summary>node をドロップ先として強調する（Nothing なら消す。同じ項目なら何もしない。M4-99）。</summary>
    Private Sub SetSidebarDropHighlight(node As TreeNode)
        ' 作り直しで外れた項目は、OS の強調も一緒に消えているので、覚えている項目も外す
        If _dropHighlightNode IsNot Nothing AndAlso _dropHighlightNode.TreeView Is Nothing Then _dropHighlightNode = Nothing
        If node Is _dropHighlightNode Then Return
        _dropHighlightNode = node
        TreeViewStyle.SetDropHighlight(SidebarTree, node)
    End Sub

    ''' <summary>
    ''' 外からのドラッグをピン留めの節の node に落とした（M1-93。02 §4.2）。落とした場所のグループ（節の見出しなら「未分類」）にピン留めする。ピン留め済みで
    ''' 別のグループにあるものは、そのグループへ動かす。フォルダかどうかは UI スレッドの外で属性を読んで決める。
    ''' </summary>
    Private Sub PinDroppedPaths(paths As IReadOnlyList(Of String), node As TreeNode)
        Dim pins As PinStore = _watchedPins
        If pins Is Nothing OrElse paths.Count = 0 Then Return
        Dim groupId As Long? = PinGroupIdOf(node)
        Dim dropped As String() = paths.ToArray()
        RunPinAction(
            Function(resolve)
                Dim reader As New FileAttributesReader()
                Dim items As List(Of Tuple(Of String, Boolean)) = dropped.Select(Function(path) Tuple.Create(path, IsFolderPath(reader, path))).ToList()
                Return PinActions.Add(pins, items, groupId, resolve)
            End Function)
    End Sub

    ''' <summary>
    ''' サイドバーのピン・グループをドラッグし始めた（並べ替え・グループ間の移動。02 §4.2、M1-94）。サイドバーの中だけで受ける（ほかのアプリには何も渡さない）。
    ''' ツリーのフォルダ・ドライブ・共有の項目（ピンの下のフォルダも。M4-258）は、一覧の項目と同じくファイルとして渡す（M4-159。<see cref="DragTreeFolder"/>）。
    ''' </summary>
    Private Sub SidebarTree_ItemDrag(sender As Object, e As ItemDragEventArgs) Handles SidebarTree.ItemDrag
        Dim node As TreeNode = TryCast(e.Item, TreeNode)
        If e.Button <> MouseButtons.Left OrElse node Is Nothing Then Return
        Dim folder As String = DriveTreePath(node)
        If folder IsNot Nothing Then
            DragTreeFolder(node, folder)
            Return
        End If
        If _watchedPins Is Nothing Then Return
        If Not IsPinNode(node) AndAlso TryCast(node.Tag, SidebarGroup) Is Nothing Then Return
        SidebarTree.SelectedNode = node
        SidebarTree.DoDragDrop(New DataObject(GetType(SidebarDrag).FullName, New SidebarDrag(node)), DragDropEffects.Move)
    End Sub

    ''' <summary>サイドバーの中のドラッグで運ぶもの（ほかのアプリが受け取れない形にする）。</summary>
    Private NotInheritable Class SidebarDrag

        Public Sub New(node As TreeNode)
            Me.Node = node
        End Sub

        Public ReadOnly Property Node As TreeNode

    End Class

    ''' <summary>ドラッグしているサイドバーの項目（サイドバーの中のドラッグでなければ Nothing）。</summary>
    Private Shared Function DraggedSidebarNode(data As IDataObject) As TreeNode
        Dim drag As SidebarDrag = TryCast(data.GetData(GetType(SidebarDrag).FullName), SidebarDrag)
        Return If(drag Is Nothing, Nothing, drag.Node)
    End Function

    ''' <summary>node がピンの項目か。</summary>
    Private Shared Function IsPinNode(node As TreeNode) As Boolean
        Dim entry As SidebarEntry = TryCast(node.Tag, SidebarEntry)
        Return entry IsNot Nothing AndAlso entry.PinId <> 0
    End Function

    ''' <summary>
    ''' dragged を target に落としたときに入るグループの見出しの項目（落とせなければ Nothing）。ピンは、グループの見出しに落とすとその最後へ、ピンに落とすと
    ''' そのピンの位置へ入る。グループは、ほかのグループ（か、その中のピン）に落とすと、そのグループの位置へ入る。
    ''' </summary>
    Private Function SidebarMoveTarget(dragged As TreeNode, target As TreeNode) As TreeNode
        If target Is Nothing OrElse target Is dragged OrElse Not IsPinDropTarget(target) Then Return Nothing
        Dim targetGroup As TreeNode = If(TryCast(target.Tag, SidebarGroup) IsNot Nothing, target,
                                         If(IsPinNode(target) AndAlso target.Parent IsNot Nothing AndAlso TryCast(target.Parent.Tag, SidebarGroup) IsNot Nothing, target.Parent, Nothing))
        If targetGroup Is Nothing Then Return Nothing
        If TryCast(dragged.Tag, SidebarGroup) IsNot Nothing AndAlso targetGroup Is dragged Then Return Nothing
        Return targetGroup
    End Function

    ''' <summary>
    ''' ドラッグしたピン・グループを動かす（UI スレッドの外で app.db に書き、変更の知らせで読み直す）。並びの位置は、表示している並びではなく app.db の並びで
    ''' 決める（空の「未分類」は表示していないため）。
    ''' </summary>
    Private Async Sub MoveSidebarNode(dragged As TreeNode, target As TreeNode)
        Dim pins As PinStore = _watchedPins
        Dim targetGroupNode As TreeNode = SidebarMoveTarget(dragged, target)
        If pins Is Nothing OrElse targetGroupNode Is Nothing Then Return
        Dim targetGroupId As Long = DirectCast(targetGroupNode.Tag, SidebarGroup).GroupId
        Dim draggedEntry As SidebarEntry = TryCast(dragged.Tag, SidebarEntry)
        Dim draggedGroup As SidebarGroup = TryCast(dragged.Tag, SidebarGroup)
        ' ピンに落としたら、そのピンの位置（app.db の並びで探す。ほかのウィンドウの変更がまだ映っていなくても、ずれないように）。グループの見出しに落としたら、最後
        Dim targetPinId As Long = If(IsPinNode(target), DirectCast(target.Tag, SidebarEntry).PinId, 0)
        Try
            Await Task.Run(
                Sub()
                    If draggedEntry IsNot Nothing Then
                        Dim pinIndex As Integer = Integer.MaxValue
                        If targetPinId <> 0 Then
                            Dim group As PinGroup = pins.GetGroups().FirstOrDefault(Function(candidate) candidate.Id = targetGroupId)
                            Dim found As Integer = If(group Is Nothing, -1, group.Pins.ToList().FindIndex(Function(pin) pin.Id = targetPinId))
                            If found >= 0 Then pinIndex = found
                        End If
                        pins.MovePin(draggedEntry.PinId, targetGroupId, pinIndex)
                    ElseIf draggedGroup IsNot Nothing Then
                        Dim order As List(Of PinGroup) = pins.GetGroups()
                        Dim index As Integer = order.FindIndex(Function(group) group.Id = targetGroupId)
                        If index >= 0 Then pins.MoveGroup(draggedGroup.GroupId, index)
                    End If
                End Sub)
        Catch ex As Exception
            ' ほかのウィンドウで消した・データベースに書けない。記録して知らせる（読み直しで今の並びに戻る）
            AppServices.Log.Write(LogLevel.Warning, "ピン・グループを動かせなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "ピン・グループを動かせませんでした（" & ex.Message & "）"
            LoadPins()
        End Try
    End Sub

    ''' <summary>
    ''' node が「ピン留め」の節の見出し・グループ・ピン・知らせの行か（ピンの下のフォルダの項目と仮の行は、ツリーの項目なので含めない。M4-258）。
    ''' </summary>
    Private Function IsPinDropTarget(node As TreeNode) As Boolean
        If Not IsInSection(node, _pinsNode) Then Return False
        Dim current As TreeNode = node.Parent
        While current IsNot Nothing
            If IsPinNode(current) Then Return False
            current = current.Parent
        End While
        Return True
    End Function

    ''' <summary>node が section の節（見出しか、その中の項目）か。</summary>
    Private Shared Function IsInSection(node As TreeNode, section As TreeNode) As Boolean
        If section Is Nothing Then Return False
        While node IsNot Nothing
            If node Is section Then Return True
            node = node.Parent
        End While
        Return False
    End Function

    ''' <summary>path がフォルダか（属性を読む。読めなければファイルとする。UI スレッドの外で呼ぶ）。</summary>
    Private Shared Function IsFolderPath(reader As FileAttributesReader, path As String) As Boolean
        Try
            Return (reader.GetAttributes(path) And IO.FileAttributes.Directory) <> 0
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException
            AppServices.Log.Write(LogLevel.Info, "ピン留めする場所の種類が分からなかった（ファイルとして扱う）: " & path, ex)
            Return False
        End Try
    End Function

    ''' <summary>作ったばかりで、読み直したら名前を打てるようにするグループの番号（なければ 0）。</summary>
    Private _editGroupAfterLoad As Long

    ''' <summary>新しいグループの名前（同じ名前があれば番号を添える）。</summary>
    Private Const NewGroupName As String = "新しいグループ"

    ''' <summary>
    ''' サイドバーの右クリックメニューを開く（02 §4.2・§4.3・§4.4、M1-94a・M1-96・M1-96a）。ピン留め・よく使う・最近使ったの節の上だけで開き、押した項目を選ぶ。
    ''' ツリーのフォルダ・ドライブ・共有の項目（ピンの下のフォルダも。M4-258）では、このメニューの代わりにツリーの右クリックのメニューを出す（M4-160。ExplorerForm.TreeMenu.vb）。
    ''' ピン留めの節では、グループの見出しなら名前を変える・消す、ピンなら外す、を出す（「新しいグループ」はどこでも）。よく使うの節では、出す種類の切替
    ''' （どこでも）と、項目なら「よく使うから外す」を出す。最近使ったの節では、履歴の消去（どこでも）と、項目なら「履歴から削除」を出す。
    ''' </summary>
    Private Sub SidebarMenu_Opening(sender As Object, e As ComponentModel.CancelEventArgs) Handles SidebarMenu.Opening
        ' 右ボタンで押した項目。キーボード（アプリケーションキー・Shift+F10）で開いたときは、選んでいる項目
        Dim fromMouse As Boolean = _menuFromMouse
        Dim pressed As TreeNode = _menuNode
        _menuFromMouse = False
        Dim node As TreeNode = If(pressed, SidebarTree.SelectedNode)
        _menuNode = Nothing
        ' ツリーのフォルダ・ドライブ・共有の項目（ピンの下のフォルダも。M4-258）は、ツリーの右クリック（このメニューは出さない。選択は動かさない。02 §5.5。M4-160）
        Dim treePath As String = DriveTreePath(node)
        If treePath IsNot Nothing Then
            e.Cancel = True
            _menuEntry = Nothing
            ' 空いた所の右クリックでは出さない（選んでいる項目は見えていないことがあり、右クリックした項目に効く決まりなので）
            If fromMouse AndAlso pressed Is Nothing Then Return
            Dim shellMenu As Boolean = (ModifierKeys And Keys.Shift) = Keys.Shift
            Dim position As Point = If(fromMouse, Cursor.Position, TreeMenuPosition(node))
            BeginInvoke(New MethodInvoker(Sub() ShowTreeContextMenu(node, treePath, position, shellMenu)))
            Return
        End If
        ' メニューの対象（開いている間にツリーを作り直しても、押した項目の行き先で操作する。M1-98b）
        _menuEntry = If(node Is Nothing, Nothing, TryCast(node.Tag, SidebarEntry))
        Dim inPins As Boolean = _watchedPins IsNot Nothing AndAlso IsPinDropTarget(node)
        Dim inFrequent As Boolean = _watchedUsage IsNot Nothing AndAlso IsInSection(node, _frequentNode)
        Dim inRecent As Boolean = _watchedRecent IsNot Nothing AndAlso IsInSection(node, _recentNode)
        If Not inPins AndAlso Not inFrequent AndAlso Not inRecent Then
            e.Cancel = True
            Return
        End If
        SidebarTree.SelectedNode = node
        _menuTarget = node
        _menuTargetKey = PinNodeKey(node)
        Dim menuEntry As SidebarEntry = TryCast(node.Tag, SidebarEntry)
        _menuTargetPath = If(menuEntry Is Nothing, Nothing, menuEntry.Path)
        Dim sectionRoot As TreeNode = node
        While sectionRoot.Parent IsNot Nothing
            sectionRoot = sectionRoot.Parent
        End While
        _menuTargetSection = sectionRoot
        Dim isGroup As Boolean = TryCast(node.Tag, SidebarGroup) IsNot Nothing
        ' フォルダの項目への貼り付け（ピン・よく使う・最近使ったのフォルダ。リンク切れ・未接続を除く。02 §4.1。M4-158）
        Dim pasteHere As Boolean = QuickAccessFolderEntry(node) IsNot Nothing
        PasteSidebarMenuItem.Visible = pasteHere
        PasteSidebarMenuSeparator.Visible = pasteHere
        PasteSidebarMenuItem.Enabled = pasteHere AndAlso ClipboardCanPaste()
        ' 現在のフォルダのピン留めは、クイックアクセスの節のどこでも。フォルダ（Ctrl+N・Ctrl+T と同じ今のタブのフォルダ）と入れるグループ（右クリックした所）は、
        ' 開いたときに決めておく（開いている間に表示が替わっても、開いたときに見ていたフォルダを入れる。02 §4.2。M4-98）
        _menuCurrentFolder = If(inPins AndAlso Not IsDriveListLocation(ActivePane), PaneFolder(ActivePane), Nothing)
        _menuPinGroup = If(inPins, PinGroupIdOf(node), Nothing)
        PinCurrentFolderMenuItem.Visible = inPins
        ' zip の中の場所は、ピン留めできない（02 §5.6。M4-106）
        PinCurrentFolderMenuItem.Enabled = Not String.IsNullOrEmpty(_menuCurrentFolder) AndAlso Not IsZipVirtual(ActivePane, _menuCurrentFolder, isFolder:=True)
        NewGroupMenuItem.Visible = inPins
        RenameGroupMenuItem.Visible = isGroup
        DeleteGroupMenuItem.Visible = isGroup
        AliasMenuItem.Visible = IsPinNode(node)
        ' 付け替えは、リンク切れ（見つからない）のピンだけ（未接続は、つながれば戻るので出さない。M1-95）
        Dim status As LocationStatus
        RelinkMenuItem.Visible = IsPinNode(node) AndAlso _locationStatuses.TryGetValue(DirectCast(node.Tag, SidebarEntry).Path, status) AndAlso status = LocationStatus.Missing
        UnpinMenuItem.Visible = IsPinNode(node)
        ' ピンのエクスポート／インポートは、ピン留めの節のどこでも（02 §4.2。M3-46）
        PinTransferMenuSeparator.Visible = inPins
        ExportPinsMenuItem.Visible = inPins
        ImportPinsMenuItem.Visible = inPins
        ShowMoveToGroupItems(node)
        ShowUsageMenuItems(inFrequent, inRecent, node)
    End Sub

    ''' <summary>
    ''' ピンの右クリックの「グループへ移動 ▸」に、今出しているグループ（ピンのあるグループを除く）を並べる（キーボードでもグループ間を動かせるように。
    ''' 02 §4.2、M1-98b）。「未分類」を出していなければ（空のとき）、それも並べる。グループの数はデータで変わるので、ここで作る。
    ''' </summary>
    Private Sub ShowMoveToGroupItems(node As TreeNode)
        For Each old As ToolStripItem In MoveToGroupMenuItem.DropDownItems.Cast(Of ToolStripItem)().ToList()
            old.Dispose()
        Next
        MoveToGroupMenuItem.DropDownItems.Clear()
        ' Visible は、メニューが出るまで False を返すので、読み返さずに決めた値で判断する
        Dim show As Boolean = IsPinNode(node)
        MoveToGroupMenuItem.Visible = show
        If Not show Then Return
        Dim current As SidebarGroup = If(node.Parent Is Nothing, Nothing, TryCast(node.Parent.Tag, SidebarGroup))
        Dim showsUncategorized As Boolean = False
        For Each groupNode As TreeNode In _pinsNode.Nodes
            Dim group As SidebarGroup = TryCast(groupNode.Tag, SidebarGroup)
            If group Is Nothing Then Continue For
            If groupNode.Text = PinStore.UncategorizedName Then showsUncategorized = True
            If current IsNot Nothing AndAlso group.GroupId = current.GroupId Then Continue For
            ' グループ名の「&」は、アクセスキーの印にしない（B-EX-13）
            Dim item As New ToolStripMenuItem(ToolStripText.Escape(groupNode.Text)) With {.Tag = group.GroupId}
            AddHandler item.Click, AddressOf MoveToGroupItem_Click
            MoveToGroupMenuItem.DropDownItems.Add(item)
        Next
        If Not showsUncategorized Then
            Dim item As New ToolStripMenuItem(PinStore.UncategorizedName)
            AddHandler item.Click, AddressOf MoveToGroupItem_Click
            MoveToGroupMenuItem.DropDownItems.Add(item)
        End If
        MoveToGroupMenuItem.Enabled = MoveToGroupMenuItem.DropDownItems.Count > 0
    End Sub

    ''' <summary>右クリックメニューを開いた項目の行き先（ピン・よく使う・最近使った。見出しなら Nothing）。</summary>
    Private _menuEntry As SidebarEntry

    ''' <summary>右クリックメニューを開いた所のグループ（「現在のフォルダを…」で入れる。節の見出しなどなら Nothing で、「未分類」に入れる）。</summary>
    Private _menuPinGroup As Long?

    ''' <summary>右クリックメニューを開いたときの今のタブのフォルダ（「現在のフォルダを…」でピン留めする。<see cref="PaneFolder"/>）。</summary>
    Private _menuCurrentFolder As String

    ''' <summary>
    ''' 「現在のフォルダをクイックアクセスにピン留めする」（02 §4.2。M4-98）。メニューを開いたときの今のタブのフォルダ（検索結果・候補表示では下のフォルダ。
    ''' タブを切り替えて読み込んでいる途中なら切り替え先のタブのフォルダ）を、その表記のまま、右クリックした所のグループ（節の見出しなら「未分類」）に
    ''' ピン留めする。ピン留め済みで別のグループにあれば、そのグループへ動かす（サイドバーへのドラッグと同じ）。
    ''' </summary>
    Private Sub PinCurrentFolderMenuItem_Click(sender As Object, e As EventArgs) Handles PinCurrentFolderMenuItem.Click
        Dim pins As PinStore = _watchedPins
        Dim folder As String = _menuCurrentFolder
        If pins Is Nothing OrElse String.IsNullOrEmpty(folder) Then Return
        Dim groupId As Long? = _menuPinGroup
        Dim items As New List(Of Tuple(Of String, Boolean)) From {Tuple.Create(folder, True)}
        RunPinAction(Function(resolve) PinActions.Add(pins, items, groupId, resolve))
    End Sub

    ''' <summary>メニューを開いたピンを、選んだグループの最後へ動かす（UI スレッドの外で app.db に書き、変更の知らせで読み直す）。</summary>
    Private Async Sub MoveToGroupItem_Click(sender As Object, e As EventArgs)
        Dim pins As PinStore = _watchedPins
        Dim entry As SidebarEntry = _menuEntry
        If pins Is Nothing OrElse entry Is Nothing OrElse entry.PinId = 0 Then Return
        Dim pinId As Long = entry.PinId
        Dim tag As Object = DirectCast(sender, ToolStripItem).Tag
        Dim groupId As Long? = If(tag Is Nothing, CType(Nothing, Long?), CLng(tag))
        Dim name As String = DirectCast(sender, ToolStripItem).Text.Replace("&&", "&")
        Try
            Dim moved As Boolean = Await Task.Run(Function() PinActions.MoveToGroup(pins, pinId, groupId))
            If IsDisposed Then Return
            MessageLabel.PlainText = If(moved, "ピンを「" & name & "」へ動かしました", "ピンが見つからないので、動かしませんでした")
            If Not moved Then LoadPins()
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "ピンをグループへ動かせなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "ピンを動かせませんでした（" & ex.Message & "）"
            LoadPins()
        End Try
    End Sub

    ''' <summary>右ボタンで押したサイドバーの項目（右クリックメニューの対象。開いたら消す）。</summary>
    Private _menuNode As TreeNode

    ''' <summary>メニューを開いた項目（メニューの項目は、押した時点の選択ではなく、この項目に効かせる。B-EX-11 (b)。M4-326）。</summary>
    Private _menuTarget As TreeNode

    Private _menuTargetKey As String
    Private _menuTargetPath As String
    Private _menuTargetSection As TreeNode

    ''' <summary>メニューが閉じた。開いた項目を忘れる（次に開くまで、メニューの項目は効かせる先を持たない）。</summary>
    Private Sub SidebarMenu_ForgetTarget(sender As Object, e As ToolStripDropDownClosedEventArgs) Handles SidebarMenu.Closed
        _menuTarget = Nothing
        _menuTargetKey = Nothing
        _menuTargetPath = Nothing
        _menuTargetSection = Nothing
    End Sub

    ''' <summary>
    ''' メニューの項目が効かせる項目（メニューを開いた項目）。メニューを出している間にツリーを読み直して項目が外れていたら、同じピン・グループ（ID）、
    ''' よく使う・最近使ったなら同じ場所の項目を引き直す。見つからなければ、別の項目に当てずに Nothing を返し、知らせる（B-EX-11 (b)）。
    ''' メニューを開いた項目がなければ（キーボードなど）、選んでいる項目。
    ''' </summary>
    Private Function MenuTargetNode() As TreeNode
        Dim target As TreeNode = _menuTarget
        If target Is Nothing Then Return SidebarTree.SelectedNode
        If target.TreeView Is SidebarTree Then Return target
        Dim section As TreeNode = _menuTargetSection
        If section IsNot Nothing AndAlso section.TreeView Is SidebarTree Then
            Dim found As TreeNode = FindMenuTargetUnder(section)
            If found IsNot Nothing Then
                _menuTarget = found
                Return found
            End If
        End If
        MessageLabel.PlainText = "項目が変わったので、もう一度右クリックしてください"
        Return Nothing
    End Function

    Private Function FindMenuTargetUnder(parent As TreeNode) As TreeNode
        For Each child As TreeNode In parent.Nodes
            If _menuTargetKey IsNot Nothing Then
                If PinNodeKey(child) = _menuTargetKey Then Return child
            ElseIf _menuTargetPath IsNot Nothing Then
                Dim entry As SidebarEntry = TryCast(child.Tag, SidebarEntry)
                If entry IsNot Nothing AndAlso String.Equals(entry.Path, _menuTargetPath, StringComparison.OrdinalIgnoreCase) Then Return child
            End If
            Dim nested As TreeNode = FindMenuTargetUnder(child)
            If nested IsNot Nothing Then Return nested
        Next
        Return Nothing
    End Function

    ''' <summary>右ボタンで押した後か（右クリックメニューをマウスで開いた。キーを押すと消す。M4-160）。</summary>
    Private _menuFromMouse As Boolean

    Private Sub SidebarTree_MouseDown(sender As Object, e As MouseEventArgs) Handles SidebarTree.MouseDown
        If e.Button = MouseButtons.Right Then
            _menuNode = SidebarTree.GetNodeAt(e.Location)
            _menuFromMouse = True
        End If
    End Sub

    ''' <summary>キーボード（アプリケーションキー・Shift+F10）で開く右クリックメニューを、マウスで開いたものと取り違えない。</summary>
    Private Sub SidebarTree_ForgetMenuMouse(sender As Object, e As KeyEventArgs) Handles SidebarTree.KeyDown
        _menuFromMouse = False
    End Sub

    Private Sub NewGroupMenuItem_Click(sender As Object, e As EventArgs) Handles NewGroupMenuItem.Click
        CreatePinGroup()
    End Sub

    Private Sub RenameGroupMenuItem_Click(sender As Object, e As EventArgs) Handles RenameGroupMenuItem.Click
        Dim node As TreeNode = MenuTargetNode()
        ' メニューが閉じて、フォーカスがサイドバーに戻ってから始める（すぐ確定・取り消しにならないように）
        If node IsNot Nothing Then BeginInvoke(New MethodInvoker(Sub() BeginSidebarEdit(node)))
    End Sub

    Private Sub AliasMenuItem_Click(sender As Object, e As EventArgs) Handles AliasMenuItem.Click
        Dim node As TreeNode = MenuTargetNode()
        If node IsNot Nothing Then BeginInvoke(New MethodInvoker(Sub() BeginSidebarEdit(node)))
    End Sub

    Private Sub RelinkMenuItem_Click(sender As Object, e As EventArgs) Handles RelinkMenuItem.Click
        Dim node As TreeNode = MenuTargetNode()
        If node IsNot Nothing Then RelinkPin(node)
    End Sub

    ''' <summary>
    ''' リンク切れのピンを、索引の同じ名前の場所に付け替える（02 §4.2、M1-95）。候補は UI スレッドの外で索引から探し（近い順。<see cref="PinRelink"/>）、
    ''' 選ぶ画面で利用者が選んだ場所に付け替える。候補がなければ、その旨を知らせる。
    ''' </summary>
    Private Async Sub RelinkPin(node As TreeNode)
        Dim entry As SidebarEntry = TryCast(node.Tag, SidebarEntry)
        Dim pins As PinStore = _watchedPins
        ' 探している間・選んでいる間に、また頼まれても重ねない（選ぶ画面が重なって出ないように）
        If entry Is Nothing OrElse entry.PinId = 0 OrElse pins Is Nothing OrElse _relinking Then Return
        _relinking = True
        Try
            Await RelinkPinCore(entry, pins)
        Finally
            _relinking = False
        End Try
    End Sub

    ''' <summary>ピンを付け替えている途中（探す・選ぶ・付け替える）。</summary>
    Private _relinking As Boolean

    Private Async Function RelinkPinCore(entry As SidebarEntry, pins As PinStore) As Task
        Dim service As IndexService = AppServices.Index
        Dim store As IndexStore = If(service Is Nothing, Nothing, service.Store)
        If store Is Nothing Then
            MessageLabel.PlainText = "索引を読み込んでから付け替えてください"
            Return
        End If
        MessageLabel.PlainText = "付け替える先を索引から探しています…"
        Dim candidates As List(Of String)
        Dim pinnedCount As Integer = 0
        Try
            candidates = Await Task.Run(
                Function()
                    Dim found As List(Of String) = store.Read(Function(index As NameIndex) PinRelink.FindCandidates(index, entry.Path, entry.IsFolder))
                    ' もうピン留めしている場所は、付け替え先にできないので除く（同じ場所は 1 つだけピン留めできる。02 §4.2）
                    Dim free As List(Of String) = found.Where(Function(path) pins.FindPin(path) Is Nothing).ToList()
                    pinnedCount = found.Count - free.Count
                    Return free
                End Function)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "ピンの付け替え先を探せなかった: " & entry.Path, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "付け替える先を探せませんでした（" & ex.Message & "）"
            Return
        End Try
        If IsDisposed Then Return
        If candidates.Count = 0 Then
            MessageLabel.PlainText = If(pinnedCount > 0, "同じ名前の場所は、どれもピン留め済みです: ", "索引に同じ名前の場所が見つかりません: ") & LocationName(entry.DisplayPath)
            Return
        End If
        MessageLabel.PlainText = ""
        Dim target As String
        ' 元の場所は、候補（索引の表記）と見比べられるように、照合用の表記で出す（付け替えると表示用の表記は消える。07 §1 #315）
        Using dialog As New RelinkPinForm(entry.Path, candidates)
            If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
            target = dialog.SelectedPath
        End Using
        If target Is Nothing OrElse IsDisposed Then Return
        Try
            Dim changed As Boolean = Await Task.Run(Function() pins.ChangePinPath(entry.PinId, target, entry.IsFolder))
            If IsDisposed Then Return
            If changed Then
                MessageLabel.PlainText = "ピンを付け替えました: " & target
            Else
                ' ほかのウィンドウで外していた。今の並びに戻す
                MessageLabel.PlainText = "ピンが見つからないので、付け替えませんでした"
                LoadPins()
            End If
        Catch ex As PinAlreadyExistsException
            ' 選んでいる間に、ほかのウィンドウでその場所をピン留めした
            If Not IsDisposed Then MessageLabel.PlainText = "その場所は、もうピン留めしています: " & target
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "ピンを付け替えられなかった: " & entry.Path, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "ピンを付け替えられませんでした（" & ex.Message & "）"
        End Try
    End Function

    Private Sub DeleteGroupMenuItem_Click(sender As Object, e As EventArgs) Handles DeleteGroupMenuItem.Click
        Dim node As TreeNode = MenuTargetNode()
        If node IsNot Nothing Then DeletePinGroup(node)
    End Sub

    Private Sub UnpinMenuItem_Click(sender As Object, e As EventArgs) Handles UnpinMenuItem.Click
        Dim node As TreeNode = MenuTargetNode()
        If node IsNot Nothing Then UnpinNode(node)
    End Sub

    ''' <summary>サイドバーの F2（名前を変える）と Delete（グループを消す・ピン留めを外す・よく使うから外す・履歴から削除）。M1-94a・M1-96・M1-96a。</summary>
    Private Sub SidebarTree_PinKeys(sender As Object, e As KeyEventArgs) Handles SidebarTree.KeyDown
        Dim node As TreeNode = SidebarTree.SelectedNode
        If node Is Nothing OrElse e.Modifiers <> Keys.None Then Return
        ' キーごとの動きは Core の SidebarKeyActions.PinKeyAction（M4-353c）。節ごとに、その置き場所を読めているときだけ（ピンを読めなくても、
        ' よく使う・最近使ったは扱う）
        Dim key As SidebarKey
        Select Case e.KeyCode
            Case Keys.F2
                key = SidebarKey.F2
            Case Keys.Delete
                key = SidebarKey.Delete
            Case Else
                Return
        End Select
        Select Case SidebarKeyActions.PinKeyAction(SidebarKindOf(node), _watchedPins IsNot Nothing, key)
            Case SidebarKeyAction.RenameInPlace
                If BeginSidebarEdit(node) Then e.Handled = True
            Case SidebarKeyAction.HideFrequent
                ' よく使うの項目は、よく使うから外す（M1-96）
                e.Handled = True
                HideFrequent(node)
            Case SidebarKeyAction.RemoveRecent
                ' 最近使ったの項目は、履歴から削除（M1-96a）
                e.Handled = True
                RemoveRecent(node)
            Case SidebarKeyAction.DeletePinGroup
                e.Handled = True
                DeletePinGroup(node)
            Case SidebarKeyAction.Unpin
                e.Handled = True
                UnpinNode(node)
        End Select
    End Sub

    ''' <summary>node の種類（キーの振り分けの入力。Core の <see cref="SidebarKeyActions"/>。よく使う・最近使ったの項目、グループ、ピン、ツリーのフォルダ・ドライブ・共有の順に見る）。</summary>
    Private Function SidebarKindOf(node As TreeNode) As SidebarNodeKind
        If node Is Nothing Then Return SidebarNodeKind.Other
        If IsFrequentNode(node) Then Return SidebarNodeKind.Frequent
        If IsRecentNode(node) Then Return SidebarNodeKind.Recent
        If TryCast(node.Tag, SidebarGroup) IsNot Nothing Then Return SidebarNodeKind.PinGroup
        If IsPinNode(node) Then Return SidebarNodeKind.Pin
        If DriveTreePath(node) IsNot Nothing Then Return If(IsDriveTreeRoot(node), SidebarNodeKind.DriveRoot, SidebarNodeKind.TreeFolder)
        Return SidebarNodeKind.Other
    End Function

    ''' <summary>
    ''' グループの見出しの名前か、ピンの別名（M1-94b）を、その場で編集し始める（どちらでもなければ False）。ピンは、別名があれば別名、なければ名前から編集する
    ''' （状態の添え書きは外す）。
    ''' </summary>
    Private Function BeginSidebarEdit(node As TreeNode) As Boolean
        If TryCast(node.Tag, SidebarGroup) Is Nothing AndAlso Not IsPinNode(node) Then Return False
        If node.TreeView Is Nothing Then Return False
        If IsPinNode(node) Then
            Dim entry As SidebarEntry = DirectCast(node.Tag, SidebarEntry)
            node.Text = If(entry.Alias, LocationName(entry.DisplayPath))
        End If
        ' 編集は、この操作で始めたときだけ（選んだ項目をもう一度押して、思わず編集にならないように）
        SidebarTree.LabelEdit = True
        SidebarTree.SelectedNode = node
        _editingSidebar = True
        node.BeginEdit()
        If Not node.IsEditing Then
            ' 始められなかった（項目が見えないなど）。元に戻す
            _editingSidebar = False
            SidebarTree.LabelEdit = False
            RestorePinLabel(node)
            RunPendingSidebarReloads()
            Return False
        End If
        Return True
    End Function

    ''' <summary>サイドバーの名前を編集している（その間は作り直さない）。</summary>
    Private _editingSidebar As Boolean

    ''' <summary>編集している間に、読み直しを頼まれた。</summary>
    Private _pinsReloadPending As Boolean

    ''' <summary>名前の編集の間に頼まれた、サイドバーの節の読み直しをする。</summary>
    Private Sub RunPendingSidebarReloads()
        If _pinsReloadPending Then LoadPins()
        If _frequentReloadPending Then LoadFrequent()
        If _recentReloadPending Then LoadRecent()
    End Sub

    Private Sub SidebarTree_BeforeLabelEdit(sender As Object, e As NodeLabelEditEventArgs) Handles SidebarTree.BeforeLabelEdit
        ' ツリーのフォルダの項目は、F2 で始めた編集だけ（M4-159）
        If e.Node Is _treeRenaming Then Return
        If TryCast(e.Node.Tag, SidebarGroup) Is Nothing AndAlso Not IsPinNode(e.Node) Then e.CancelEdit = True
    End Sub

    ''' <summary>ピンの項目の表示（名前と状態の添え書き）を、編集の前に戻す。</summary>
    Private Sub RestorePinLabel(node As TreeNode)
        If Not IsPinNode(node) Then Return
        Dim entry As SidebarEntry = DirectCast(node.Tag, SidebarEntry)
        node.Text = entry.Label
        Dim status As LocationStatus
        ApplyLocationStatus(node, If(_locationStatuses.TryGetValue(entry.Path, status), status, LocationStatus.Available))
    End Sub

    ''' <summary>名前の編集を終えた（Enter・ほかへ移った。Esc なら e.Label が Nothing）。空なら元に戻す。app.db には UI スレッドの外で書く。</summary>
    Private Async Sub SidebarTree_AfterLabelEdit(sender As Object, e As NodeLabelEditEventArgs) Handles SidebarTree.AfterLabelEdit
        ' 編集の通知の中では、TreeView の形を変えない（終わってから戻し、編集の間に頼まれた読み直しをする）
        _editingSidebar = False
        BeginInvoke(New MethodInvoker(
            Sub()
                SidebarTree.LabelEdit = False
                RunPendingSidebarReloads()
            End Sub))
        ' 編集中に項目が外れた（祖先の読み直しなど）と、e.Node は Nothing になる。何もせずに終える（SidebarEditing が編集の印を外す。B-EX-11 (c)）
        If e.Node Is Nothing Then
            e.CancelEdit = True
            Return
        End If
        If e.Node Is _treeRenaming Then
            ' ツリーのフォルダの名前の変更（M4-159）
            _treeRenaming = Nothing
            EndTreeRenameEdit(e)
            Return
        End If
        If IsPinNode(e.Node) Then
            EndPinAliasEdit(e)
            Return
        End If
        Dim group As SidebarGroup = TryCast(e.Node.Tag, SidebarGroup)
        Dim pins As PinStore = _watchedPins
        If e.Label Is Nothing OrElse group Is Nothing OrElse pins Is Nothing Then Return
        Dim name As String = e.Label.Trim()
        If name.Length = 0 Then
            e.CancelEdit = True
            MessageLabel.PlainText = "グループの名前が空なので、変えませんでした"
            Return
        End If
        If name = PinStore.UncategorizedName AndAlso e.Node.Text <> PinStore.UncategorizedName Then
            ' 「未分類」はアプリが使う名前（空のときは出さないので、同じ名前のグループが消えて見えなくなる。02 §4.2、M1-98b）
            e.CancelEdit = True
            MessageLabel.PlainText = "「" & PinStore.UncategorizedName & "」はアプリが使う名前なので、付けられません"
            Return
        End If
        Try
            Dim renamed As Boolean = Await Task.Run(Function() pins.RenameGroup(group.GroupId, name))
            If Not renamed AndAlso Not IsDisposed Then
                ' ほかのウィンドウで消していた。今の並びに戻す
                MessageLabel.PlainText = "グループが見つからないので、名前を変えませんでした"
                LoadPins()
            End If
        Catch ex As Exception
            ' 長すぎる名前・ほかのウィンドウで消した・データベースに書けない。記録して知らせ、今の名前に戻す
            AppServices.Log.Write(LogLevel.Warning, "グループの名前を変えられなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "グループの名前を変えられませんでした（" & ex.Message & "）"
            LoadPins()
        End Try
    End Sub

    ''' <summary>
    ''' ピンの別名の編集を終えた（02 §4.2、M1-94b）。空なら別名を外す。名前のまま変えなければ何もしない。別名を付けた場所が索引になければ、別名では検索に
    ''' 出ないことを知らせる（spec-reviewer からの申し送り）。app.db・索引は UI スレッドの外で読み書きする。
    ''' </summary>
    Private Async Sub EndPinAliasEdit(e As NodeLabelEditEventArgs)
        Dim node As TreeNode = e.Node
        Dim entry As SidebarEntry = DirectCast(node.Tag, SidebarEntry)
        Dim pins As PinStore = _watchedPins
        Dim text As String = If(e.Label Is Nothing, Nothing, e.Label.Trim())
        If pins Is Nothing OrElse text Is Nothing OrElse (entry.Alias Is Nothing AndAlso (text = LocationName(entry.DisplayPath) OrElse text.Length = 0)) OrElse
           (entry.Alias IsNot Nothing AndAlso text = entry.Alias) Then
            ' 取り消した・変えていない。表示を元に戻す（編集を終えてから）
            e.CancelEdit = True
            BeginInvoke(New MethodInvoker(Sub() RestorePinLabel(node)))
            Return
        End If
        Dim changed As Boolean
        Try
            changed = Await Task.Run(Function() pins.SetAlias(entry.PinId, text))
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "ピンの別名を変えられなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "別名を変えられませんでした（" & ex.Message & "）"
            LoadPins()
            Return
        End Try
        If IsDisposed Then Return
        If Not changed Then
            ' ほかのウィンドウで外していた。今の並びに戻す
            MessageLabel.PlainText = "ピンが見つからないので、別名を変えませんでした"
            LoadPins()
            Return
        End If
        ' 別名を付けた場所が索引にあるかを確かめる（確かめられなければ、知らせを添えない）
        Dim inIndex As Boolean = True
        If text.Length > 0 Then
            Dim service As IndexService = AppServices.Index
            Dim store As IndexStore = If(service Is Nothing, Nothing, service.Store)
            If store IsNot Nothing Then
                Try
                    inIndex = Await Task.Run(
                        Function() store.Read(
                            Function(index As NameIndex)
                                Dim found As Integer = index.FindPath(entry.Path)
                                Return found >= 0 AndAlso Not index.IsDeleted(found)
                            End Function))
                Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ObjectDisposedException
                    ' 索引が使えない（壊れて作り直しを待っている・閉じる途中）。別名は付けてあるので、知らせだけ添えない
                    AppServices.Log.Write(LogLevel.Info, "別名を付けた場所が索引にあるかを確かめられなかった: " & entry.Path, ex)
                End Try
            End If
        End If
        If IsDisposed Then Return
        If text.Length = 0 Then
            MessageLabel.PlainText = "別名を外しました: " & entry.DisplayPath
        ElseIf inIndex Then
            MessageLabel.PlainText = "別名を付けました: " & text
        Else
            MessageLabel.PlainText = "別名を付けました（この場所は索引にないので、別名では検索に出ません）: " & text
        End If
    End Sub

    ''' <summary>グループを作り（最後に足す）、読み直したら名前を打てるようにする（02 §4.2、M1-94a）。</summary>
    Private Async Sub CreatePinGroup()
        Dim pins As PinStore = _watchedPins
        If pins Is Nothing Then Return
        Dim id As Long
        Try
            id = Await Task.Run(
                Function()
                    Dim names As New HashSet(Of String)(pins.GetGroups().Select(Function(group) group.Name), StringComparer.CurrentCultureIgnoreCase)
                    Dim name As String = NewGroupName
                    Dim number As Integer = 2
                    While names.Contains(name)
                        name = String.Format(Globalization.CultureInfo.CurrentCulture, "{0} ({1})", NewGroupName, number)
                        number += 1
                    End While
                    Return pins.AddGroup(name)
                End Function)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "ピンのグループを作れなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "グループを作れませんでした（" & ex.Message & "）"
            Return
        End Try
        If IsDisposed Then Return
        ' 読み直しが先に終わっていれば、すぐ編集する。まだなら読み直した後で
        Dim created As TreeNode = FindGroupNode(id)
        If created IsNot Nothing Then
            BeginSidebarEdit(created)
        Else
            _editGroupAfterLoad = id
        End If
    End Sub

    ''' <summary>
    ''' グループを消す（02 §4.2、M1-94a。07 §1 #58）。ピンがなければすぐ消す。ピンがあれば、「未分類」へ移すか一緒に消すかを確かめる（「未分類」自体を消すときは、
    ''' ピンも消してよいかだけを確かめる）。
    ''' </summary>
    Private Async Sub DeletePinGroup(node As TreeNode)
        Dim group As SidebarGroup = TryCast(node.Tag, SidebarGroup)
        Dim pins As PinStore = _watchedPins
        If group Is Nothing OrElse pins Is Nothing Then Return
        Dim name As String = node.Text
        Dim count As Integer = node.Nodes.Cast(Of TreeNode)().Where(Function(child) IsPinNode(child)).Count()
        Dim deletePins As Boolean = False
        If count > 0 Then
            If name = PinStore.UncategorizedName Then
                Dim answer As DialogResult = MessageBox.Show(Me,
                    String.Format(Globalization.CultureInfo.CurrentCulture, "「{0}」のグループを消すと、中のピン（{1:N0} 件）も消えます。消しますか？", name, count),
                    "MarkdownExplorer", MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)
                If answer <> DialogResult.OK Then Return
                deletePins = True
            Else
                Dim answer As DialogResult = MessageBox.Show(Me,
                    String.Format(Globalization.CultureInfo.CurrentCulture, "グループ「{0}」を消します。中のピン（{1:N0} 件）はどうしますか？", name, count) & vbCrLf & vbCrLf &
                    "［はい］ピンを「未分類」へ移す" & vbCrLf & "［いいえ］ピンも一緒に消す",
                    "MarkdownExplorer", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1)
                If answer = DialogResult.Cancel Then Return
                deletePins = (answer = DialogResult.No)
            End If
        End If
        Try
            Await Task.Run(Sub() pins.DeleteGroup(group.GroupId, deletePins))
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "ピンのグループを消せなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "グループを消せませんでした（" & ex.Message & "）"
        End Try
    End Sub

    ''' <summary>ピンを外す（サイドバーの右クリック・Delete。別名のあるピンは確かめる。別名がなければ、また Ctrl+Shift+P でピン留めし直せる）。</summary>
    Private Async Sub UnpinNode(node As TreeNode)
        Dim entry As SidebarEntry = TryCast(node.Tag, SidebarEntry)
        Dim pins As PinStore = _watchedPins
        If entry Is Nothing OrElse entry.PinId = 0 OrElse pins Is Nothing Then Return
        ' 別名のあるピンは、外す前に確かめる（02 §4.2、M1-98b）
        If entry.Alias IsNot Nothing AndAlso Not ConfirmUnpinAliased({entry.Alias}) Then Return
        Try
            Await Task.Run(Function() pins.RemovePin(entry.PinId))
            If Not IsDisposed Then MessageLabel.PlainText = "ピン留めを外しました: " & entry.DisplayPath
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "ピン留めを外せなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "ピン留めを外せませんでした（" & ex.Message & "）"
        End Try
    End Sub

    ''' <summary>グループの見出しの項目（なければ Nothing）。</summary>
    Private Function FindGroupNode(groupId As Long) As TreeNode
        If _pinsNode Is Nothing Then Return Nothing
        Return _pinsNode.Nodes.Cast(Of TreeNode)().FirstOrDefault(
            Function(node)
                Dim group As SidebarGroup = TryCast(node.Tag, SidebarGroup)
                Return group IsNot Nothing AndAlso group.GroupId = groupId
            End Function)
    End Function

    ''' <summary>グループを開閉した（利用者の操作のときだけ、app.db に覚える。02 §4.2）。</summary>
    Private Sub SidebarTree_AfterExpandOrCollapse(sender As Object, e As TreeViewEventArgs) Handles SidebarTree.AfterExpand, SidebarTree.AfterCollapse
        If _buildingPins Then Return
        Dim group As SidebarGroup = TryCast(e.Node.Tag, SidebarGroup)
        Dim pins As PinStore = _watchedPins
        If group Is Nothing OrElse pins Is Nothing Then Return
        Dim collapsed As Boolean = Not e.Node.IsExpanded
        ' 呼んだ順に 1 本ずつ書く（続けて開閉したときに、古い状態で上書きしない）
        _collapseSave = _collapseSave.ContinueWith(
            Sub(previous)
                _savingCollapseFor = Me
                Try
                    pins.SetGroupCollapsed(group.GroupId, collapsed)
                Catch ex As Exception
                    ' 開閉を覚えられなかっただけ（表示は変わっている）。記録して続ける
                    AppServices.Log.Write(LogLevel.Warning, "ピンのグループの開閉を覚えられなかった", ex)
                Finally
                    _savingCollapseFor = Nothing
                End Try
            End Sub, TaskScheduler.Default)
    End Sub

    ' ---- ドライブ／ネットワークのフォルダのツリー（02 §4.1。07 §1 #270。M4-35） ----
    ' ドライブ・共有の項目は、標準エクスプローラのナビゲーションウィンドウと同じく、開閉の印（▸）・→ キー・ダブルクリックでサブフォルダを展開できる。
    ' 中身は開いたときに UI スレッドの外で読み（場所ごとの関所を通す。応答しない NAS で画面を止めない）、それまでは「読み込み中…」の行を置いて
    ' 開けるようにする。開閉の印は、サブフォルダのあるフォルダにだけ出す（並べるときに、それぞれにサブフォルダがあるかも調べる。M4-36）。
    ' 開き直すたびに読み直し、増えた・消えたフォルダを反映する（開いている下のフォルダは保つ。開いているフォルダは、変更の監視・F5・Ctrl+H・アプリの中の
    ' ファイル操作の後にも読み直す。ExplorerForm.SidebarRefresh.vb。M4-161）。フォルダの項目は Tag にパスを持ち、
    ' ドライブの項目と同じく、クリック・Enter でそこへ移る（3 秒の決まりで数える）。中クリック・Ctrl+Enter は新しいタブ。

    ''' <summary>まだ読んでいない・読めなかったフォルダの中に置く仮の行の印（Tag）。</summary>
    Private Shared ReadOnly FolderPlaceholderTag As New Object()

    ''' <summary>仮の行の文字（読み込み中・読めない・時間内に読めなかった）。</summary>
    Private Const FolderLoadingText As String = "読み込み中…"
    Private Const FolderUnreadableText As String = "（開けません）"
    Private Const FolderTimedOutText As String = "（時間内に読めませんでした）"

    ''' <summary>中身を読んでいるフォルダの項目（重ねて読まない）と、読み終えたら終わる印（表示中のフォルダまで開くときに待つ。M4-161a）。</summary>
    Private ReadOnly _loadingFolderNodes As New Dictionary(Of TreeNode, TaskCompletionSource(Of Boolean))()

    ''' <summary>
    ''' リンク（ジャンクション・シンボリックリンク）のフォルダの項目。リンクの下は、ドライブの文字ではローカルに見えても、リンク先がネットワークのことが
    ''' あるので、サブフォルダの有無を調べない（M4-36a）。
    ''' </summary>
    Private ReadOnly _linkFolderNodes As New HashSet(Of TreeNode)()

    ''' <summary>フォルダのツリーの 1 段を読んだ結果（名前は一覧の名前順。リンクか・サブフォルダがあるか〔Nothing は分からない〕は同じ順。M4-36）。</summary>
    Private NotInheritable Class SidebarFolderRead

        Friend Sub New(names As List(Of String), links As Boolean(), hasSubfolders As Boolean?(), Optional isLink As Boolean = False)
            Me.Names = names
            Me.Links = links
            Me.HasSubfolders = hasSubfolders
            Me.IsLink = isLink
        End Sub

        Friend ReadOnly Property Names As List(Of String)
        Friend ReadOnly Property Links As Boolean()
        Friend ReadOnly Property HasSubfolders As Boolean?()

        ''' <summary>読んだフォルダ自身か祖先がリンクだった（ツリーの一番上の項目だけ確かめる。リンクの項目として扱う。M4-257）。</summary>
        Friend ReadOnly Property IsLink As Boolean

    End Class

    ''' <summary>
    ''' folder（ローカルの固定ドライブ）自身か、その祖先のどれかがリンク（ジャンクション・シンボリックリンク）か。属性を読めなければ True（調べない側に倒す）。
    ''' UI スレッドの外で呼ぶ（M4-257）。
    ''' </summary>
    Private Shared Function IsLinkOrUnderLink(folder As String) As Boolean
        Dim reader As New FileAttributesReader()
        Dim current As String = FolderPath.Normalize(folder)
        While current IsNot Nothing
            Try
                If (reader.GetAttributes(current) And IO.FileAttributes.ReparsePoint) <> 0 Then Return True
            Catch ex As Exception When LocationChecker.IsExpected(ex)
                AppServices.Log.Write(LogLevel.Info, "サイドバーのツリーで、リンクかを確かめられなかった（調べない）: " & current & "（" & ex.GetType().Name & "）")
                Return True
            End Try
            current = FolderPath.GetParent(current)
        End While
        Return False
    End Function

    ''' <summary>node がリンクのフォルダか、リンクの下にあるか。</summary>
    Private Function IsUnderLink(node As TreeNode) As Boolean
        Dim current As TreeNode = node
        While current IsNot Nothing
            If _linkFolderNodes.Contains(current) Then Return True
            current = current.Parent
        End While
        Return False
    End Function

    ''' <summary>
    ''' サブフォルダがあるかを調べる時間（フォルダを読み始めてから。一覧が並ぶのと、同じ場所のプレビューを待たせ過ぎないよう短く。調べ切れなかった
    ''' 項目には印を出す。M4-36）。
    ''' </summary>
    Private Shared ReadOnly SubfolderProbeBudget As TimeSpan = TimeSpan.FromMilliseconds(500)

    ''' <summary>
    ''' フォルダ（ドライブ・共有を含む）の項目。中身は開いたときに読むので、開けるもの（expandable）には仮の行を置いて開閉の印を出す。image は
    ''' サイドバーのイメージリストの絵の番号（ドライブ・共有は、取れたら <see cref="LoadDriveInfo"/> が替える）。
    ''' </summary>
    Private Shared Function NewSidebarFolderNode(path As String, text As String, Optional image As Integer = 0, Optional expandable As Boolean = True) As TreeNode
        Dim node As New TreeNode(text) With {.Tag = path, .ToolTipText = path, .ImageIndex = image, .SelectedImageIndex = image}
        If expandable Then node.Nodes.Add(NewFolderPlaceholder(FolderLoadingText))
        Return node
    End Function

    ''' <summary>
    ''' 畳んでいるフォルダの項目の開閉の印を、開けるか（サブフォルダがあるか）に合わせる（開けなければ子を除き、開けるのに子がなければ仮の行を置く。
    ''' 開いている項目と、もう読んだ子がある項目はそのまま。M4-36）。
    ''' </summary>
    Private Shared Sub SetFolderExpandable(node As TreeNode, expandable As Boolean)
        If node.IsExpanded Then Return
        If Not expandable Then
            node.Nodes.Clear()
        ElseIf node.Nodes.Count = 0 Then
            node.Nodes.Add(NewFolderPlaceholder(FolderLoadingText))
        End If
    End Sub

    Private Shared Function NewFolderPlaceholder(text As String) As TreeNode
        Return New TreeNode(text) With {.Tag = FolderPlaceholderTag, .ForeColor = SystemColors.GrayText, .ImageIndex = 0, .SelectedImageIndex = 0}
    End Function

    ''' <summary>parent の下のフォルダの項目（孫以下も。parent 自身は含めない）。</summary>
    Private Shared Iterator Function SidebarFolderNodes(parent As TreeNode) As IEnumerable(Of TreeNode)
        For Each child As TreeNode In parent.Nodes
            If TypeOf child.Tag IsNot String Then Continue For
            Yield child
            For Each descendant As TreeNode In SidebarFolderNodes(child)
                Yield descendant
            Next
        Next
    End Function

    ''' <summary>
    ''' node の下に読むフォルダ（ドライブ／ネットワークの節とピンの下のフォルダ・ドライブ・共有の項目はそのパス、フォルダのピンは表示用の表記。02 §4.1。
    ''' M4-257）。ほかの項目（見出し・グループ・ファイルのピン・よく使う・最近使った・仮の行）は Nothing。
    ''' </summary>
    Private Function SidebarFolderOf(node As TreeNode) As String
        If node Is Nothing Then Return Nothing
        Dim path As String = TryCast(node.Tag, String)
        If path IsNot Nothing Then Return If(IsInSection(node, _drivesNode) OrElse IsInSection(node, _pinsNode), path, Nothing)
        Dim entry As SidebarEntry = TryCast(node.Tag, SidebarEntry)
        Return If(entry IsNot Nothing AndAlso entry.PinId <> 0 AndAlso entry.IsFolder, entry.DisplayPath, Nothing)
    End Function

    ''' <summary>node の下に読むフォルダの、<see cref="FolderPath.Normalize(String)"/> の形（読み直し・見張りで、パスを比べるため）。</summary>
    Private Function TreeFolderPath(node As TreeNode) As String
        Return FolderPath.Normalize(SidebarFolderOf(node))
    End Function

    ''' <summary>
    ''' node が、ツリーの一番上のフォルダの項目か（ドライブ／ネットワークの節の直下と、フォルダのピン。それ自身か祖先がリンクかを、読むときに確かめる。M4-257）。
    ''' </summary>
    Private Function IsSidebarFolderRoot(node As TreeNode) As Boolean
        Return SidebarFolderOf(node) IsNot Nothing AndAlso SidebarFolderOf(node.Parent) Is Nothing
    End Function

    ''' <summary>
    ''' ドライブ・共有・フォルダ・フォルダのピンの項目を開く前に、中身を読む（読み直す）。ピンの節を作り直している間に、使い回した項目を WinForms が開き直すときは
    ''' 読まない（中身はそのまま。M4-257）。
    ''' </summary>
    Private Sub SidebarTree_BeforeExpand(sender As Object, e As TreeViewCancelEventArgs) Handles SidebarTree.BeforeExpand
        If _buildingPins Then Return
        Dim path As String = SidebarFolderOf(e.Node)
        If path IsNot Nothing Then LoadSidebarFolder(e.Node, path)
    End Sub

    ''' <summary>
    ''' folder のサブフォルダを読んで、node の下に並べる（場所ごとの関所を通して、UI スレッドの外で。隠しフォルダは一覧の表示〔Ctrl+H〕に従う）。
    ''' 開いたとき（mode が Open）に読めなければ、その旨の行を出す（もう一度開くと読み直す）。読み直し（M4-161）で読めなければ、前の並びと印を残す。
    ''' 読んでいる間に読み直しを頼まれたら、読み終えてからもう一度読む。ツリーで名前を変えている項目の親は、変え終えるまで読み直さない。
    ''' </summary>
    Private Async Sub LoadSidebarFolder(node As TreeNode, folder As String, Optional mode As SidebarFolderReadMode = SidebarFolderReadMode.Open)
        If DeferForTreeRename(node) Then Return
        If _loadingFolderNodes.ContainsKey(node) Then
            If mode <> SidebarFolderReadMode.Open Then RequestFolderReadAfterLoad(node, mode)
            Return
        End If
        Dim reading As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        _loadingFolderNodes.Add(node, reading)
        Try
            Dim showHidden As Boolean = AppServices.Settings.Explorer.ShowHidden
            Dim enumerator As IDirectoryEnumerator = _enumerator
            ' ツリーの一番上の項目（ピン・デスクトップなど）は、それ自身か祖先がリンクかを、読むたびに確かめ直す（リンクなら、リンクの下と同じく調べない。
            ' リンクを外して実のフォルダにしたら、印も外れる。M4-257）
            Dim checkLink As Boolean = IsSidebarFolderRoot(node)
            Dim probe As Boolean = checkLink OrElse Not IsUnderLink(node)
            ' 変更の監視での読み直しでは、サブフォルダの有無は増えたフォルダだけ調べる（今ある項目の印はそのまま。02 §4.1）
            Dim known As HashSet(Of String) = If(mode = SidebarFolderReadMode.Watch, SidebarChildNames(node), Nothing)
            Dim result As GateResult(Of SidebarFolderRead) =
                Await AppServices.PreviewReads.RunAsync(folder, Function() ReadSidebarFolder(enumerator, folder, showHidden, probe, known, checkLink))
            ' 待っている間にドライブを並べ直した（項目がツリーから外れた）・ウィンドウを閉じた
            If IsDisposed OrElse node.TreeView Is Nothing Then Return
            If Not String.Equals(SidebarFolderOf(node), folder, StringComparison.Ordinal) Then
                ' 読んでいる間に名前を変えた（付け替えた後のパスで読み直す）
                RequestFolderReadAfterLoad(node, SidebarFolderReadMode.Refresh)
                Return
            End If
            If result.Outcome <> GateOutcome.Completed Then
                ' 関所の時間（順番を待つ間を含めて 5 秒）に読み終わらなかった・前の読み込みがまだ返らない（応答しない NAS・遅い場所）。読み直しなら前の並びのまま
                ' （止まった NAS で F5 を押しても、開いていたツリーを壊さない）
                If mode = SidebarFolderReadMode.Open Then
                    ShowFolderPlaceholder(node, FolderTimedOutText)
                Else
                    AppServices.Log.Write(LogLevel.Info, "サイドバーのフォルダのツリーを時間内に読み直せなかった（前の並びのまま）: " & folder)
                End If
                Return
            End If
            ' 読んでいる間に、この下の項目の名前を変え始めた（変え終えてから読み直す）
            If DeferForTreeRename(node) Then Return
            If checkLink Then
                If result.Value.IsLink Then _linkFolderNodes.Add(node) Else _linkFolderNodes.Remove(node)
            End If
            MergeSidebarFolders(node, folder, result.Value, keepMarks:=mode = SidebarFolderReadMode.Watch)
            ' 開いていたフォルダが消えたら、そのドライブの見張りが要らなくなっているかもしれない
            UpdateTreeWatchers()
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            ' 見つからない・アクセス拒否・切断・入っていないドライブなど（想定内）
            AppServices.Log.Write(LogLevel.Info, "サイドバーのフォルダのツリーで読めなかった: " & folder & "（" & ex.GetType().Name & "）")
            If mode = SidebarFolderReadMode.Open AndAlso Not IsDisposed AndAlso node.TreeView IsNot Nothing Then ShowFolderPlaceholder(node, FolderUnreadableText)
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "サイドバーのフォルダのツリーを出せなかった: " & folder, ex)
            If mode = SidebarFolderReadMode.Open AndAlso Not IsDisposed AndAlso node.TreeView IsNot Nothing Then ShowFolderPlaceholder(node, FolderUnreadableText)
        Finally
            _loadingFolderNodes.Remove(node)
            reading.TrySetResult(True)
            RunPendingFolderRead(node)
        End Try
    End Sub

    ''' <summary>
    ''' folder のサブフォルダの名前（一覧の名前順）と、それぞれがリンクか、サブフォルダがあるか（Nothing は分からない。02 §4.1。M4-36）。サブフォルダの
    ''' 有無を調べるのは、ローカルの固定ドライブの下で、リンクの下でないとき（probe）だけ（ネットワーク・リムーバブルは、標準エクスプローラと
    ''' 同じく調べずに印を出す。止まった NAS で待たない）、読み始めてから <see cref="SubfolderProbeBudget"/> まで。known を渡せば、その名前（もう並べている
    ''' 項目）は調べない（変更の監視での読み直し。M4-161）。checkLink なら、ローカルの固定ドライブの folder 自身か祖先がリンクかも確かめ、リンクなら
    ''' 調べない（ツリーの一番上の項目。結果の <see cref="SidebarFolderRead.IsLink"/>。M4-257）。UI スレッドの外で呼ぶ。
    ''' </summary>
    Private Shared Function ReadSidebarFolder(enumerator As IDirectoryEnumerator, folder As String, showHidden As Boolean, probe As Boolean,
                                              known As HashSet(Of String), checkLink As Boolean) As SidebarFolderRead
        Dim watch As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
        Dim contents As FolderContents = FolderContents.Load(enumerator, folder, showHidden, Threading.CancellationToken.None)
        Dim folders As List(Of FileEntry) = contents.Entries.Where(Function(entry) entry IsNot Nothing AndAlso entry.IsDirectory).ToList()
        Dim names As List(Of String) = folders.Select(Function(entry) entry.Name).ToList()
        Dim links As Boolean() = folders.Select(Function(entry) entry.IsReparsePoint).ToArray()
        Dim localFixed As Boolean = probe AndAlso RootKinds.IsLocalFixed(folder)
        If localFixed AndAlso checkLink AndAlso IsLinkOrUnderLink(folder) Then
            Return New SidebarFolderRead(names, links, New Boolean?(names.Count - 1) {}, isLink:=True)
        End If
        ' 残りの時間で調べる（列挙の途中でも止める。ファイルの多いサブフォルダで待たない）
        Dim remaining As TimeSpan = SubfolderProbeBudget - watch.Elapsed
        If Not localFixed OrElse remaining <= TimeSpan.Zero Then
            Return New SidebarFolderRead(names, links, New Boolean?(names.Count - 1) {})
        End If
        Using budget As New Threading.CancellationTokenSource(remaining)
            If known Is Nothing Then Return New SidebarFolderRead(names, links, SubfolderProbe.Probe(enumerator, folder, folders, showHidden, budget.Token))
            ' 増えたフォルダだけ調べ、読んだ順の位置に戻す
            Dim added As List(Of Integer) = Enumerable.Range(0, folders.Count).Where(Function(k) Not known.Contains(folders(k).Name)).ToList()
            Dim probed As Boolean?() = SubfolderProbe.Probe(enumerator, folder, added.Select(Function(k) folders(k)).ToList(), showHidden, budget.Token)
            Dim hasSubfolders(names.Count - 1) As Boolean?
            For j As Integer = 0 To added.Count - 1
                hasSubfolders(added(j)) = probed(j)
            Next
            Return New SidebarFolderRead(names, links, hasSubfolders)
        End Using
    End Function

    ''' <summary>
    ''' node の下を、サブフォルダの names（読んだ順）に合わせる。なくなったフォルダと仮の行を除き、増えたフォルダを足し、読んだ順に並べる（残った
    ''' フォルダの項目は、開いている下のフォルダごと保つ）。サブフォルダがなければ、子のない項目になる（開閉の印が消える）。hasSubfolders は names と
    ''' 同じ順の、それぞれにサブフォルダがあるか（Nothing は調べ切れなかった）で、開閉の印は、ある・分からない項目にだけ出す（M4-36）。keepMarks なら、
    ''' 残った項目の印はそのまま（変更の監視での読み直しでは、増えたフォルダだけを調べるため。M4-161）。
    ''' </summary>
    Private Sub MergeSidebarFolders(node As TreeNode, folder As String, read As SidebarFolderRead, Optional keepMarks As Boolean = False)
        Dim names As List(Of String) = read.Names
        Dim hasSubfolders As Boolean?() = read.HasSubfolders
        ' 開閉の印を出すか（サブフォルダがある・調べ切れなかった。M4-36）
        Dim expandable As Func(Of Integer, Boolean) = Function(k) Not hasSubfolders(k).HasValue OrElse hasSubfolders(k).Value
        ' フォルダのアイコン（まだ取っていなければ空の絵で並べ、取れたら SetSidebarIcon がツリーのフォルダの項目すべてに付ける）
        Dim folderIcon As Integer = 0
        Dim iconKnown As Boolean = _sidebarIcons.TryGetValue(IconKey.Folder, folderIcon)
        Dim firstNew As TreeNode = Nothing
        ' 項目を除く前にヒントを消す（M4-225）
        _sidebarTips?.Hide()
        SidebarTree.BeginUpdate()
        Try
            ' 差分の計算は Core の FolderChildrenDiff（M4-353d）。なくなったフォルダと仮の行を除く（残った項目は動かさないので、開いた下を保つ）
            Dim current As New List(Of FolderChild)(node.Nodes.Count)
            For Each child As TreeNode In node.Nodes
                current.Add(New FolderChild(child.Text, TypeOf child.Tag Is String))
            Next
            Dim diff As FolderChildrenDiff = FolderChildrenDiff.Compute(current, names)
            For Each i As Integer In diff.RemoveIndices
                Dim child As TreeNode = node.Nodes(i)
                _linkFolderNodes.Remove(child)
                node.Nodes.RemoveAt(i)
            Next
            If node.Nodes.Count = 0 Then
                ' 残った項目がない（初めて開いた・読めなかった後）: まとめて足す（1 つずつ足すより速い。数万のフォルダのため。M4-35a）
                Dim children(names.Count - 1) As TreeNode
                For k As Integer = 0 To names.Count - 1
                    children(k) = NewSidebarFolderNode(IO.Path.Combine(folder, names(k)), names(k), folderIcon, expandable(k))
                    If read.Links(k) Then _linkFolderNodes.Add(children(k))
                Next
                node.Nodes.AddRange(children)
                If children.Length > 0 Then firstNew = children(0)
                Return
            End If
            ' 残った項目（除いた後の並び。大文字小文字だけ違う名前が 2 つあれば、最初のものが使われる）
            Dim remaining As New List(Of TreeNode)(node.Nodes.Count)
            For Each child As TreeNode In node.Nodes
                remaining.Add(child)
            Next
            ' 読んだ順に並べる（残った項目を使い、なければ作る。並びが同じなら動かさない）
            For k As Integer = 0 To names.Count - 1
                Dim path As String = IO.Path.Combine(folder, names(k))
                Dim child As TreeNode = Nothing
                Dim stepAt As FolderChildStep = diff.Steps(k)
                If stepAt.ExistingIndex >= 0 Then
                    child = remaining(stepAt.ExistingIndex)
                    If stepAt.Rename Then
                        ' 大文字小文字だけ変わった
                        child.Text = names(k)
                        child.Tag = path
                        child.ToolTipText = path
                    End If
                    If stepAt.Move Then
                        child.Remove()
                        node.Nodes.Insert(k, child)
                    End If
                    If Not keepMarks Then SetFolderExpandable(child, expandable(k))
                    If read.Links(k) Then _linkFolderNodes.Add(child) Else _linkFolderNodes.Remove(child)
                Else
                    child = NewSidebarFolderNode(path, names(k), folderIcon, expandable(k))
                    If read.Links(k) Then _linkFolderNodes.Add(child)
                    node.Nodes.Insert(k, child)
                    If firstNew Is Nothing Then firstNew = child
                End If
            Next
            ' 読んだフォルダより後ろに残ったもの（大文字小文字だけ違う名前の、2 つ目の古い項目）を除く
            For i As Integer = node.Nodes.Count - 1 To names.Count Step -1
                _linkFolderNodes.Remove(node.Nodes(i))
                node.Nodes.RemoveAt(i)
            Next
        Finally
            SidebarTree.EndUpdate()
            If Not iconKnown AndAlso firstNew IsNot Nothing Then SetSidebarIcon(firstNew, IconKey.Folder)
            ' ツリーから外れたリンクの項目（外した項目の下・畳んで消した子など）の印を捨てる（参照を溜めない）
            _linkFolderNodes.RemoveWhere(Function(linkNode) linkNode.TreeView Is Nothing)
        End Try
    End Sub

    ''' <summary>フォルダの項目を、まだ読んでいない状態に戻す（畳んで、仮の行だけにする。次に開いたときに読み直す。M4-35a）。</summary>
    Private Shared Sub ResetSidebarFolder(node As TreeNode)
        node.Collapse()
        ShowFolderPlaceholder(node, FolderLoadingText)
    End Sub

    ''' <summary>読めなかったことを出す（仮の行にしておくので、もう一度開くと読み直す）。</summary>
    Private Shared Sub ShowFolderPlaceholder(node As TreeNode, text As String)
        node.Nodes.Clear()
        node.Nodes.Add(NewFolderPlaceholder(text))
    End Sub

    ' ---- サイドバーの表示（02 §4.1、03 §1.1。M4-88） ----

    ''' <summary>検索バーの左端のサイドバーのボタン（Ctrl+B と同じ）。</summary>
    Private Sub SidebarButton_Click(sender As Object, e As EventArgs) Handles SidebarButton.Click
        ToggleSidebar()
    End Sub

    ''' <summary>
    ''' サイドバーの表示を切り替える（Ctrl+B・検索バーのボタン）。新しく開くウィンドウもこれに合わせるよう、設定にもすぐ書く（保存は終了時など。閉じたときは、
    ''' そのウィンドウの状態を書く。プレビューペインの Alt+P と同じ）。
    ''' </summary>
    Private Sub ToggleSidebar()
        SetSidebarVisible(Not SidebarVisible)
        AppServices.Settings.Explorer.ShowSidebar = SidebarVisible
    End Sub

    ''' <summary>サイドバーを出している。</summary>
    Private ReadOnly Property SidebarVisible As Boolean
        Get
            Return Not MainSplit.Panel1Collapsed
        End Get
    End Property

    ''' <summary>
    ''' サイドバーを出す・隠す。隠すときは、サイドバーにフォーカスがあれば先に一覧へ移す（名前の編集中なら、ほかへ移ったときと同じく確定する）。中身の更新は
    ''' 止めない（出したときに古い中身を出さないため）。出すときは、覚えている幅（96 DPI での値）に戻す（隠している間に DPI が変わっても）。フォーカスは
    ''' 動かさない。隠す・出す途中の分割の位置の変化は、利用者が変えた幅として覚えない（DPI に合わせるのを待っている間なら、その印を落とさない）。
    ''' </summary>
    Private Sub SetSidebarVisible(visible As Boolean)
        If IsDisposed OrElse SidebarVisible = visible Then Return
        ' ボタンは、出している間は押した状態（Ctrl+B・起動時に隠して始めたときも合わせる）
        SidebarButton.Checked = visible
        If Not visible AndAlso MainSplit.Panel1.ContainsFocus Then ActivePane.List.Focus()
        Dim applying As Boolean = _applyingDpiLayout
        _applyingDpiLayout = True
        Try
            MainSplit.Panel1Collapsed = Not visible
            If visible Then SetSplitterDistance(MainSplit, ToDevice(_logicalSidebarWidth))
        Finally
            _applyingDpiLayout = applying
        End Try
    End Sub

End Class
