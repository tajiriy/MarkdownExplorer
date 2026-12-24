Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Notices
Imports MarkdownExplorer.Core.QuickAccess

' エクスプローラウィンドウのアドレスバー（03 §1.1。02 §5.1）: パンくず（M1-17）と階層の後ろの区切りのメニュー（M1-18）・入りきらない階層の「«」、
' 階層のクリック・中クリック・ドラッグ（M4-99）、テキストの入力（M1-19）、パスの補完（M1-97。入力中のパスの候補を、索引から UI スレッドの外で探し、
' アドレスバーの下に一覧で出す。ファイルシステムには触れない〔索引にない場所は候補を出さない〕）。M4-206 で ExplorerForm.vb と
' ExplorerForm.AddressCompletion.vb から移した（入りきらない階層の数は Core の Breadcrumb.HiddenCount）。XML コメントは ExplorerForm.vb の側にだけ書く
' （部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ' パンくず（M1-17）。表示中のフォルダの階層
    Private _breadcrumbSegments As New List(Of BreadcrumbSegment)()
    ' 区切りのドロップダウン（M1-18）で、中のフォルダを読んでいる途中のものと、その区切り（開いたまま並べ直した・閉じたら取り消す）
    Private _breadcrumbMenuCancellation As CancellationTokenSource
    Private _breadcrumbMenuOwner As ToolStripDropDownButton
    ''' <summary>区切りのドロップダウンに並べるフォルダの数の上限（07 §1 #14）。</summary>
    Private Const MaxBreadcrumbMenuItems As Integer = 500

    ''' <summary>
    ''' アドレスバーにパンくずを並べる（03 §1.1、M1-17）。各階層のボタンのクリックでそこへ移動し、後ろの区切り（▸）で
    ''' その階層の中のフォルダを選べる（M1-18。今のフォルダの後ろにも付ける）。
    ''' 入りきらないときは、根元の側の階層から「«」のメニューにまとめる（今のフォルダはいつも見せる）。
    ''' 階層の数はフォルダによって変わるので、項目は実行時に作る。
    ''' </summary>
    Private Sub LayoutBreadcrumb(pane As ExplorerPane)
        If _breadcrumbMenuCancellation IsNot Nothing Then _breadcrumbMenuCancellation.Cancel()
        BreadcrumbToolStrip.SuspendLayout()
        Try
            For Each item As ToolStripItem In BreadcrumbToolStrip.Items.Cast(Of ToolStripItem)().ToList()
                item.Dispose()
            Next
            BreadcrumbToolStrip.Items.Clear()
            If _breadcrumbSegments.Count = 0 Then Return
            ' 階層ごとに、ボタンと後ろの区切りを 1 組にして並べる。幅は ToolStrip に入れてから測る（ToolStrip のフォントで測るため）
            Dim groups As New List(Of ToolStripItem())()
            For index As Integer = 0 To _breadcrumbSegments.Count - 1
                Dim nextName As String = If(index + 1 < _breadcrumbSegments.Count, _breadcrumbSegments(index + 1).Name, Nothing)
                ' ドライブの一覧の段には ▸ を付けない（中のフォルダはない。02 §5.7。M4-270）
                Dim group As ToolStripItem() = If(DriveListLocation.IsPath(_breadcrumbSegments(index).Path),
                                                  New ToolStripItem() {CreateBreadcrumbButton(_breadcrumbSegments(index))},
                                                  New ToolStripItem() {CreateBreadcrumbButton(_breadcrumbSegments(index)), CreateBreadcrumbSeparator(pane, _breadcrumbSegments(index), nextName)})
                BreadcrumbToolStrip.Items.AddRange(group)
                groups.Add(group)
            Next
            Dim available As Integer = BreadcrumbToolStrip.DisplayRectangle.Width
            Dim widths As List(Of Integer) = groups.Select(Function(group) group.Sum(Function(item) ItemWidth(item))).ToList()
            If widths.Sum() <= available Then Return
            ' 入りきらない。根元から隠して「«」のメニューにまとめる。今のフォルダ（最後の階層）は残す
            Dim overflow As New ToolStripDropDownButton("«") With {.AccessibleName = "上の階層", .ShowDropDownArrow = False, .ToolTipText = "上の階層"}
            BreadcrumbToolStrip.Items.Insert(0, overflow)
            Dim hidden As Integer = Breadcrumb.HiddenCount(widths, available, ItemWidth(overflow))
            If hidden = 0 Then
                ' 階層が 1 つだけで狭いときなど。隠すものがなければ「«」は出さない
                overflow.Dispose()
                Return
            End If
            ' 隠した階層は、近いものを上にしてメニューに並べ、ボタンと区切りは捨てる
            For index As Integer = hidden - 1 To 0 Step -1
                Dim segment As BreadcrumbSegment = _breadcrumbSegments(index)
                Dim menuItem As New ToolStripMenuItem(ToolStripText.Escape(segment.Name)) With {.Tag = segment.Path, .ToolTipText = segment.Path}
                AddHandler menuItem.Click, AddressOf BreadcrumbItem_Click
                overflow.DropDownItems.Add(menuItem)
                For Each item As ToolStripItem In groups(index)
                    item.Dispose()
                Next
            Next
        Finally
            BreadcrumbToolStrip.ResumeLayout()
        End Try
    End Sub

    ''' <summary>
    ''' 階層の後ろの区切り（▸）。開くと、その階層の中のフォルダを並べる（M1-18）。nextName は、表示中のフォルダへ続く次の階層の名前
    ''' （チェックの印を付ける。今のフォルダの後ろなら Nothing）。中身は開くたびに読み直す。
    ''' </summary>
    Private Function CreateBreadcrumbSeparator(pane As ExplorerPane, segment As BreadcrumbSegment, nextName As String) As ToolStripDropDownButton
        Dim separator As New ToolStripDropDownButton("▸") With {
            .AccessibleName = segment.Name & " の中のフォルダ",
            .ShowDropDownArrow = False,
            .ToolTipText = segment.Name & " の中のフォルダ"}
        ' 項目がないとドロップダウンが開かないので、読み込み中の表示を入れておく
        separator.DropDownItems.Add(New ToolStripMenuItem("読み込み中…") With {.Enabled = False})
        AddHandler separator.DropDownOpening, Sub(sender, e) LoadBreadcrumbMenu(pane, separator, segment.Path, nextName)
        AddHandler separator.DropDownClosed,
            Sub(sender, e)
                ' 隣の区切りを続けて開いたとき、新しい読み込みを取り消さないように、自分のものだけを取り消す
                If _breadcrumbMenuOwner Is separator AndAlso _breadcrumbMenuCancellation IsNot Nothing Then _breadcrumbMenuCancellation.Cancel()
            End Sub
        Return separator
    End Function

    ''' <summary>
    ''' 区切りのドロップダウンに、path の中のフォルダを並べる。列挙は UI スレッドの外で行う（遅い NAS でも画面を止めない）。
    ''' 隠し・システムのフォルダは、一覧と同じく出さない。多いときは <see cref="MaxBreadcrumbMenuItems"/> 個までにする。
    ''' </summary>
    Private Async Sub LoadBreadcrumbMenu(pane As ExplorerPane, separator As ToolStripDropDownButton, path As String, nextName As String)
        If _breadcrumbMenuCancellation IsNot Nothing Then _breadcrumbMenuCancellation.Cancel()
        ' zip とその中の階層は、目録から並べる（02 §5.6。M4-106）
        If IsZipVirtual(pane, path, isFolder:=True) Then
            ShowArchiveBreadcrumbMenu(pane, separator, path, nextName)
            Return
        End If
        Dim source As New CancellationTokenSource()
        _breadcrumbMenuCancellation = source
        _breadcrumbMenuOwner = separator
        Dim showHidden As Boolean = AppServices.Settings.Explorer.ShowHidden
        SetBreadcrumbMenuMessage(separator, "読み込み中…")
        Try
            Dim contents As FolderContents = Await Task.Run(Function() FolderContents.Load(_enumerator, path, showHidden, source.Token))
            If source.IsCancellationRequested OrElse separator.IsDisposed Then Return
            FillBreadcrumbMenu(separator, path, contents.Entries.Where(Function(entry) entry.IsDirectory).ToList(), nextName)
        Catch ex As OperationCanceledException
            ' 閉じた・並べ直した
        Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is ArgumentException
            ' 想定内（アクセス拒否・ない・切断）。メニューに出す
            AppServices.Log.Write(LogLevel.Warning, "区切りのメニューでフォルダを読めなかった: " & path, ex)
            If Not source.IsCancellationRequested AndAlso Not separator.IsDisposed Then SetBreadcrumbMenuMessage(separator, "開けません（" & ex.Message & "）")
        Catch ex As Exception
            ' 想定外。記録してメニューに出す（利用者の操作なので、アプリは止めない）
            AppServices.Log.Write(LogLevel.Error, "区切りのメニューを作る途中で想定外のエラー: " & path, ex)
            If Not source.IsCancellationRequested AndAlso Not separator.IsDisposed Then SetBreadcrumbMenuMessage(separator, "開けません（" & ex.Message & "）")
        Finally
            If _breadcrumbMenuCancellation Is source Then
                _breadcrumbMenuCancellation = Nothing
                _breadcrumbMenuOwner = Nothing
            End If
            source.Dispose()
        End Try
    End Sub

    ''' <summary>
    ''' 区切りのドロップダウンに、path の中のフォルダ folders を並べる（多いときは <see cref="MaxBreadcrumbMenuItems"/> 個まで。表示中のフォルダへ続く
    ''' 階層 nextName に印を付ける）。
    ''' </summary>
    Private Sub FillBreadcrumbMenu(separator As ToolStripDropDownButton, path As String, folders As List(Of FileEntry), nextName As String)
        If folders.Count = 0 Then
            SetBreadcrumbMenuMessage(separator, "（フォルダはありません）")
            Return
        End If
        Dim items As New List(Of ToolStripItem)()
        For Each folder As FileEntry In folders.Take(MaxBreadcrumbMenuItems)
            Dim folderPath As String = IO.Path.Combine(path, folder.Name)
            Dim menuItem As New ToolStripMenuItem(ToolStripText.Escape(folder.Name)) With {.Tag = folderPath, .ToolTipText = folderPath}
            ' 表示中のフォルダへ続く階層に印を付ける（標準エクスプローラは太字。フォントを作らずに済む印にした）
            menuItem.Checked = String.Equals(folder.Name, nextName, StringComparison.OrdinalIgnoreCase)
            AddHandler menuItem.Click, AddressOf BreadcrumbItem_Click
            items.Add(menuItem)
        Next
        If folders.Count > MaxBreadcrumbMenuItems Then
            items.Add(New ToolStripMenuItem(String.Format("ほか {0:N0} 個（フォルダを開いて見てください）", folders.Count - MaxBreadcrumbMenuItems)) With {.Enabled = False})
        End If
        ReplaceBreadcrumbMenuItems(separator, items)
    End Sub

    ''' <summary>ドロップダウンの中身を、押せない 1 行の知らせにする。</summary>
    Private Shared Sub SetBreadcrumbMenuMessage(separator As ToolStripDropDownButton, message As String)
        ReplaceBreadcrumbMenuItems(separator, {New ToolStripMenuItem(message) With {.Enabled = False}})
    End Sub

    Private Shared Sub ReplaceBreadcrumbMenuItems(separator As ToolStripDropDownButton, items As IEnumerable(Of ToolStripItem))
        Dim oldItems As List(Of ToolStripItem) = separator.DropDownItems.Cast(Of ToolStripItem)().ToList()
        separator.DropDown.SuspendLayout()
        Try
            separator.DropDownItems.Clear()
            separator.DropDownItems.AddRange(items.ToArray())
        Finally
            separator.DropDown.ResumeLayout()
        End Try
        For Each item As ToolStripItem In oldItems
            item.Dispose()
        Next
    End Sub

    Private Function CreateBreadcrumbButton(segment As BreadcrumbSegment) As ToolStripButton
        ' 名前の & は、ToolStrip がアクセスキーの印として消すので、2 つにして出す（「R&D」が「RD」と出ていた。B-EX-13 と同じ。M4-374）
        Dim button As New ToolStripButton(ToolStripText.Escape(segment.Name)) With {
            .DisplayStyle = ToolStripItemDisplayStyle.Text,
            .AccessibleName = segment.Name,
            .Tag = segment.Path,
            .ToolTipText = LocationTip(segment.Path)}
        AddHandler button.Click, AddressOf BreadcrumbButton_Click
        AddHandler button.MouseDown, AddressOf BreadcrumbButton_MouseDown
        AddHandler button.MouseMove, AddressOf BreadcrumbButton_MouseMove
        AddHandler button.MouseUp, AddressOf BreadcrumbItem_MouseUp
        Return button
    End Function

    ''' <summary>パンくずの階層の中クリックで、その階層を新しいタブ（後ろ）で開く（M1-24・M4-20）。</summary>
    Private Sub BreadcrumbItem_MouseUp(sender As Object, e As MouseEventArgs)
        If e.Button = MouseButtons.Left Then _breadcrumbDragPath = Nothing
        Dim path As String = TryCast(DirectCast(sender, ToolStripItem).Tag, String)
        If e.Button = MouseButtons.Middle AndAlso path IsNot Nothing Then OpenFolderInNewTab(path, NavigationSource.None)
    End Sub

    ''' <summary>パンくずの階層のボタンを左ボタンで押した位置（スクリーンの座標。ドラッグを始めるかを決める。M4-99）。</summary>
    Private _breadcrumbDragStart As Point

    ''' <summary>
    ''' 左ボタンで押しているパンくずの階層のパス（離したら・ドラッグを始めたら Nothing。M4-99）。パンくずは読み直し・幅の変化で作り直されるので、
    ''' ボタンではなくここに持つ。
    ''' </summary>
    Private _breadcrumbDragPath As String

    ''' <summary>パンくずの階層をドラッグした（その後のクリックで、その階層へ移らない。次に押したとき・ドラッグの後にパンくずを作り直すときに消す。M4-99）。</summary>
    Private _breadcrumbDragged As Boolean

    ''' <summary>パンくずの階層のボタンを押した。左ボタンなら、ドラッグを始められるように、押した位置と階層のパスを覚える（M4-99）。</summary>
    Private Sub BreadcrumbButton_MouseDown(sender As Object, e As MouseEventArgs)
        _breadcrumbDragged = False
        _breadcrumbDragPath = If(e.Button = MouseButtons.Left, TryCast(DirectCast(sender, ToolStripItem).Tag, String), Nothing)
        ' zip とその中の階層はドラッグできない（クイックアクセスにピン留めできない。02 §5.6。M4-106）。ドライブの一覧の段も（場所ではない。02 §5.7）
        If _breadcrumbDragPath IsNot Nothing AndAlso (IsZipVirtual(ActivePane, _breadcrumbDragPath, isFolder:=True) OrElse DriveListLocation.IsPath(_breadcrumbDragPath)) Then
            _breadcrumbDragPath = Nothing
        End If
        _breadcrumbDragStart = Control.MousePosition
    End Sub

    Private Sub BreadcrumbButton_MouseMove(sender As Object, e As MouseEventArgs)
        StartBreadcrumbDragIfMoved()
    End Sub

    ''' <summary>押したボタンの外へ出た後の動き（ToolStrip がマウスを捕まえているので、ToolStrip に来る。M4-99）。</summary>
    Private Sub BreadcrumbToolStrip_MouseMove(sender As Object, e As MouseEventArgs) Handles BreadcrumbToolStrip.MouseMove
        StartBreadcrumbDragIfMoved()
    End Sub

    ''' <summary>押したボタンの外で離した（ドラッグを始めずに終わった。M4-99）。</summary>
    Private Sub BreadcrumbToolStrip_MouseUp(sender As Object, e As MouseEventArgs) Handles BreadcrumbToolStrip.MouseUp
        If e.Button = MouseButtons.Left Then _breadcrumbDragPath = Nothing
    End Sub

    ''' <summary>
    ''' パンくずの階層を押したまま、OS のドラッグの距離を超えて動かしたら、その階層のフォルダをドラッグで渡す（02 §5.1。M4-99）。ファイルドロップ形式の
    ''' リンクだけを許す（ほかのアプリに落としてもフォルダはコピー・移動しない。標準エクスプローラのアドレスバーと同じ）。サイドバーのクイックアクセスの節に
    ''' 落とすとピン留めする（ピン留めはサイドバーが受けて行う）。一覧・パンくずに落とすと、入る先にショートカットを作る（アプリへのドロップ。M4-115・M4-156）。
    ''' ドラッグした後は、どこで離しても（Esc でやめても）その階層へ移らない（パンくずを作り直して、ボタンを押した状態も捨てる）。
    ''' </summary>
    Private Sub StartBreadcrumbDragIfMoved()
        Dim path As String = _breadcrumbDragPath
        If path Is Nothing Then Return
        If (Control.MouseButtons And MouseButtons.Left) = 0 Then
            _breadcrumbDragPath = Nothing
            Return
        End If
        Dim dragSize As Size = SystemInformation.DragSize
        Dim area As New Rectangle(_breadcrumbDragStart.X - dragSize.Width \ 2, _breadcrumbDragStart.Y - dragSize.Height \ 2, dragSize.Width, dragSize.Height)
        If area.Contains(Control.MousePosition) Then Return
        _breadcrumbDragPath = Nothing
        _breadcrumbDragged = True
        BreadcrumbToolStrip.DoDragDrop(New DataObject(DataFormats.FileDrop, New String() {path}), DragDropEffects.Link)
        If IsDisposed Then Return
        ' ボタンのイベントの中なので、作り直すのは後で（Esc でやめて、まだ押しているときも、離す前に作り直すので、クリックにならない）
        BeginInvoke(New MethodInvoker(
            Sub()
                _breadcrumbDragged = False
                LayoutBreadcrumb(ActivePane)
            End Sub))
    End Sub

    ''' <summary>パンくずの階層のボタンのクリック。ドラッグした後なら移らない（M4-99）。</summary>
    Private Sub BreadcrumbButton_Click(sender As Object, e As EventArgs)
        _breadcrumbDragPath = Nothing
        If _breadcrumbDragged Then
            _breadcrumbDragged = False
            Return
        End If
        BreadcrumbItem_Click(sender, e)
    End Sub

    Private Shared Function ItemWidth(item As ToolStripItem) As Integer
        Return item.GetPreferredSize(Size.Empty).Width + item.Margin.Horizontal
    End Function

    ''' <summary>
    ''' パンくずの階層・メニューの項目のクリック。移動するとパンくずを作り直す（開いているメニューも捨てる）ので、
    ''' クリックの処理とメニューが閉じ終わってから移動する。
    ''' </summary>
    Private Sub BreadcrumbItem_Click(sender As Object, e As EventArgs)
        Dim path As String = TryCast(DirectCast(sender, ToolStripItem).Tag, String)
        If path IsNot Nothing Then BeginInvoke(New Action(Of String)(Sub(target) NavigateTo(ActivePane, target)), path)
    End Sub

    ''' <summary>パンくずの空いた所（階層のボタンや区切りのない所）をクリックしたら、テキストで入力できるようにする（M1-19）。</summary>
    Private Sub BreadcrumbToolStrip_MouseDown(sender As Object, e As MouseEventArgs) Handles BreadcrumbToolStrip.MouseDown
        If e.Button = MouseButtons.Left AndAlso BreadcrumbToolStrip.GetItemAt(e.Location) Is Nothing Then BeginAddressEdit()
    End Sub

    ''' <summary>
    ''' アドレスバーをテキストの入力に切り替える（M1-19。Alt+D・Ctrl+L・F4 は M1-98）。表示中のフォルダのパスを入れて全体を選ぶ。
    ''' もう入力しているなら、打った文字は残して全体を選ぶ（標準エクスプローラと同じ）。
    ''' </summary>
    Friend Sub BeginAddressEdit()
        If AddressTextBox.Visible Then
            AddressTextBox.Focus()
            AddressTextBox.SelectAll()
            Return
        End If
        ' ドライブの一覧では空にする（印は見せない。02 §5.7。M4-270）
        AddressTextBox.Text = AddressBaseFolder()
        BreadcrumbToolStrip.Visible = False
        ' 見せる前に置く（前に見せたときの位置のまま、一瞬出ないように）
        PlaceAddressTextBox()
        AddressTextBox.Visible = True
        AddressTextBox.Focus()
        AddressTextBox.SelectAll()
    End Sub

    ''' <summary>アドレスの入力欄の、枠からの左右の余白（96 DPI での値）。</summary>
    Private Const AddressTextInset As Integer = 4

    ''' <summary>
    ''' アドレスの入力欄を、アドレスバーの枠の中に置く（左右に余白を取り、上下は中央。幅は枠に合わせる）。入力欄は Anchor で伸ばさず、ここで置く（04 §1。M4-381。
    ''' デザイナで Anchor を付け直さない）。左右の両側に Anchor を付けていた間は、入力欄が枠の左へ大きくはみ出して置かれ、クリックしてもパスが見えなかった
    ''' （入力欄にはパスが入り、全体を選んでいた）。WinForms（.NET Framework）は、部品の位置を覚え直すときに、部品の右端が入れ物の幅を超えていると、両側に
    ''' Anchor を付けた部品の左の位置を「右の余白 − 幅」に書き換える。アドレスバーの枠は、フォームを作っている間（<c>InitializeComponent</c> の中）に、両隣の
    ''' ツールバーの幅の分だけ、デザイナの値より狭くなる（デザイナの値は、ツールバーのボタンを足す前のまま。拡大率が 100% でなければ、ツールバーが文字の
    ''' 大きさで、さらに広がる）ので、入力欄がデザイナの大きさのままの所で、これに当たっていた。
    ''' </summary>
    Private Sub PlaceAddressTextBox()
        Dim inset As Integer = LogicalToDeviceUnits(AddressTextInset)
        Dim area As Size = AddressBarPanel.ClientSize
        AddressTextBox.SetBounds(inset, Math.Max(0, (area.Height - AddressTextBox.Height) \ 2), Math.Max(0, area.Width - inset * 2), AddressTextBox.Height)
    End Sub

    ''' <summary>
    ''' アドレスバーの枠を並べ直す（枠の大きさが変わった・DPI が変わった・入力欄の高さがフォントで変わった）たびに、入力欄を置き直す。入力欄を隠している間も
    ''' 置く（入力しているかを <c>Visible</c> で見ると、ウィンドウを隠している間は False が返り、置き直しが抜ける。同じ位置なら何も起きない）。
    ''' </summary>
    Private Sub AddressBarPanel_Layout(sender As Object, e As LayoutEventArgs) Handles AddressBarPanel.Layout
        ' フォームを作っている途中（InitializeComponent の中。入力欄を作る前）にも来る
        If AddressTextBox Is Nothing Then Return
        PlaceAddressTextBox()
    End Sub

    ''' <summary>
    ''' アドレスバーの入力の元にするフォルダ（入力を始めたときに入れる・相対の入力を数える。アクティブなペインの場所。ドライブの一覧なら空〔相対の入力は、フォルダが
    ''' ないので断る〕。02 §5.7。M4-270）。
    ''' </summary>
    Private Function AddressBaseFolder() As String
        Return If(IsDriveListLocation(ActivePane), "", PaneFolder(ActivePane))
    End Function

    ''' <summary>テキストの入力をやめて、パンくずに戻す（候補も閉じる）。</summary>
    Private Sub EndAddressEdit(pane As ExplorerPane)
        HideAddressCompletions(pane)
        If Not AddressTextBox.Visible Then Return
        ' フォーカスのある入力欄を隠すと、次のコントロール（検索ボックス）へ移って候補表示が出るので、先に一覧へ移す
        If AddressTextBox.Focused Then pane.List.Focus()
        AddressTextBox.Visible = False
        BreadcrumbToolStrip.Visible = True
    End Sub

    Private Sub AddressTextBox_KeyDown(sender As Object, e As KeyEventArgs) Handles AddressTextBox.KeyDown
        Select Case e.KeyCode
            Case Keys.Enter
                e.SuppressKeyPress = True
                CommitAddress()
            Case Keys.Escape
                e.SuppressKeyPress = True
                EndAddressEdit(ActivePane)
                ActivePane.List.Focus()
        End Select
    End Sub

    ''' <summary>ほかの所をクリックしたら、入力をやめる（標準エクスプローラと同じ。候補を押したときは続ける。M1-97）。</summary>
    Private Sub AddressTextBox_Leave(sender As Object, e As EventArgs) Handles AddressTextBox.Leave
        If AddressCompletionList.Focused Then Return
        EndAddressEdit(ActivePane)
    End Sub

    ''' <summary>
    ''' 入力したパスへ移る。環境変数を展開し、相対パスは表示中のフォルダから数える（Core の AddressInput）。パスとして読めないときは、入力を続けられるようにする。
    ''' </summary>
    Private Sub CommitAddress()
        HideAddressCompletions(ActivePane)
        Dim text As String = AddressTextBox.Text
        Dim folder As String = AddressBaseFolder()
        Dim path As String = AddressInput.Resolve(text, If(String.IsNullOrEmpty(folder), Nothing, folder))
        If path Is Nothing Then
            MessageLabel.PlainText = "パスとして読めません: " & text
            Return
        End If
        EndAddressEdit(ActivePane)
        ActivePane.List.Focus()
        OpenAddress(path)
    End Sub

    ''' <summary>
    ''' 入力したパスを開く。フォルダならそこへ移り、ファイルならそのフォルダを開いてファイルを選ぶ。あるかどうかは UI スレッドの外で確かめる
    ''' （属性を見るだけなので、クラウドのみのファイルもダウンロードされない）。どちらでもなければステータスバーに出す。
    ''' </summary>
    Private Async Sub OpenAddress(path As String)
        Dim pane As ExplorerPane = ActivePane
        Dim version As Integer = pane.NavigationVersion
        Dim kind As AddressTarget
        Dim checking As StatusNoticeTag = MessageLabel.ShowOwned("場所を確かめています: " & path, StatusNoticeOwner.LocationCheck)
        Try
            ' 場所の確かめ（時間の上限つき。サイドバー・候補表示と共有する）。応答しない場所で待ち続けない（B-EX-05。M4-325）
            Dim probe As LocationProbeResult = Await AppServices.Locations.CheckAsync(path, LocationProbe.OpenTimeout)
            If IsDisposed Then Return
            If probe.TimedOut Then
                If version = pane.NavigationVersion Then
                    MessageLabel.PlainText = "時間内に確かめられませんでした（この場所が応答しません）: " & path
                Else
                    MessageLabel.ClearIfSame(checking)
                End If
                Return
            End If
            kind = If(probe.Status <> LocationStatus.Available OrElse probe.Entry Is Nothing, AddressTarget.Missing, If(probe.Entry.IsDirectory, AddressTarget.Folder, AddressTarget.File))
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "アドレスを確かめる途中で想定外のエラー: " & path, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "開けません: " & path & "（" & ex.Message & "）"
            Return
        End Try
        ' 確かめている間に、利用者が別のフォルダへ移った・ペインを替えたら何もしない
        If IsDisposed Then Return
        If version <> pane.NavigationVersion Then
            ' 別の移動が始まっていた。自分の「確かめています」がまだ出ていれば消す
            MessageLabel.ClearIfSame(checking)
            Return
        End If
        MessageLabel.PlainText = ""
        ' 移すのは、確かめ始めたペイン（版を確かめたので、ふだんはアクティブなペインのまま。M4-172 のレビュー）
        OpenCheckedAddress(pane, path, kind)
    End Sub

    ''' <summary>確かめたアドレスをペイン pane で開く（<see cref="OpenAddress"/> の続き）。</summary>
    Private Sub OpenCheckedAddress(pane As ExplorerPane, path As String, kind As AddressTarget)
        ' アドレスバーへの入力から移ったフォルダは、利用として数える（02 §4.3、M1-91。ファイルを入れたときは、そのファイルのあるフォルダ）
        Select Case kind
            Case AddressTarget.Folder
                NavigateTo(pane, path, NavigationSource.AddressBar)
            Case AddressTarget.File
                ' zip は、フォルダと同じく中へ移る（02 §5.6。M4-106）
                If Core.Archives.ArchivePath.IsZipName(path) Then
                    NavigateTo(pane, path, NavigationSource.AddressBar)
                    Return
                End If
                Dim parent As String = FolderPath.GetParent(path)
                If parent IsNot Nothing Then LoadFolder(pane, New FolderLoad(parent) With {.SelectName = IO.Path.GetFileName(path), .Usage = NavigationSource.AddressBar})
            Case Else
                ' ない・切断・アクセス拒否のときも、フォルダとして開いてみて、その結果（理由）をステータスバーに出す（zip の中のパスも、ここから移る）
                NavigateTo(pane, path, NavigationSource.AddressBar)
        End Select
    End Sub

    Private Enum AddressTarget
        ''' <summary>ない・読めない。</summary>
        Missing
        Folder
        File
    End Enum

    ''' <summary>アドレスバーの幅が変わったら、入りきる階層を並べ直す。</summary>
    Private Sub BreadcrumbToolStrip_Resize(sender As Object, e As EventArgs) Handles BreadcrumbToolStrip.Resize
        ' フォームを作っている途中（InitializeComponent の中。ペインはまだない）にも来る（M4-181 の退行。M4-185a）
        If _panes Is Nothing Then Return
        LayoutBreadcrumb(ActivePane)
    End Sub

    ' ---- パスの補完（02 §5.1、M1-97） ----

    ''' <summary>候補を探した回数（探している間に、また打ったら、古い結果を出さない）。</summary>
    Private _completionVersion As Integer

    ''' <summary>候補の一覧に一度に見せる行の数（それより多ければスクロールする）。</summary>
    Private Const CompletionRows As Integer = 12

    ''' <summary>打った・貼り付けた・消したら、少し待ってから候補を探す（入力を始めたときに入れたパスや、候補を入れたときには、ここでは探さない）。</summary>
    Private Sub AddressTextBox_TextChanged(sender As Object, e As EventArgs) Handles AddressTextBox.TextChanged
        If Not AddressTextBox.Visible OrElse Not AddressTextBox.Modified Then Return
        AddressCompletionTimer.Stop()
        AddressCompletionTimer.Start()
    End Sub

    Private Sub AddressCompletionTimer_Tick(sender As Object, e As EventArgs) Handles AddressCompletionTimer.Tick
        AddressCompletionTimer.Stop()
        UpdateAddressCompletions()
    End Sub

    ''' <summary>
    ''' 入力中のパスの候補を、索引から UI スレッドの外で探して出す（環境変数を展開し、相対の入力は表示中のフォルダから数える。隠し・システムの項目は、
    ''' 一覧で出す設定〔Ctrl+H〕のときだけ）。候補がない・索引がまだない・補完できない形なら閉じる。
    ''' </summary>
    Private Async Sub UpdateAddressCompletions()
        _completionVersion += 1
        Dim version As Integer = _completionVersion
        Dim service As IndexService = AppServices.Index
        Dim store As IndexStore = If(service Is Nothing, Nothing, service.Store)
        Dim folder As String = AddressBaseFolder()
        Dim prefix As String = PathCompletion.ToAbsolutePrefix(AddressTextBox.Text, If(String.IsNullOrEmpty(folder), Nothing, folder))
        If store Is Nothing OrElse prefix Is Nothing OrElse Not AddressTextBox.Visible Then
            HideAddressCompletions(ActivePane)
            Return
        End If
        Dim includeHidden As Boolean = AppServices.Settings.Explorer.ShowHidden
        Dim items As List(Of PathCompletionItem)
        Try
            ' 索引のロックの中では集めるだけにし、並べ替えはロックの外で行う（直下が多いフォルダで、スキャン・変更の反映を待たせない）
            items = Await Task.Run(Function() store.Read(Function(index As NameIndex) PathCompletion.Collect(index, prefix, includeHidden)).Order())
        Catch ex As Exception
            ' 補完は手助けなので、探せなければ記録して、入力はそのまま続けられるようにする
            AppServices.Log.Write(LogLevel.Warning, "アドレスの候補を探せなかった: " & prefix, ex)
            Return
        End Try
        If IsDisposed OrElse version <> _completionVersion OrElse Not AddressTextBox.Visible Then Return
        ShowAddressCompletions(items)
    End Sub

    ''' <summary>候補を、アドレスバーのすぐ下に、入力欄と同じ幅で出す（何も選ばない。↓ で選ぶ）。</summary>
    Private Sub ShowAddressCompletions(items As List(Of PathCompletionItem))
        If items.Count = 0 Then
            HideAddressCompletions(ActivePane)
            Return
        End If
        AddressCompletionList.BeginUpdate()
        Try
            AddressCompletionList.Items.Clear()
            For Each item As PathCompletionItem In items
                AddressCompletionList.Items.Add(item)
            Next
        Finally
            AddressCompletionList.EndUpdate()
        End Try
        Dim origin As Point = PointToClient(AddressBarPanel.PointToScreen(New Point(0, AddressBarPanel.Height)))
        Dim border As Integer = AddressCompletionList.Height - AddressCompletionList.ClientSize.Height
        Dim height As Integer = Math.Min(items.Count, CompletionRows) * AddressCompletionList.ItemHeight + border
        AddressCompletionList.SetBounds(origin.X, origin.Y, AddressBarPanel.Width, height)
        AddressCompletionList.Visible = True
        AddressCompletionList.BringToFront()
    End Sub

    ''' <summary>候補を閉じる（探している途中の結果も出さない）。</summary>
    Private Sub HideAddressCompletions(pane As ExplorerPane)
        AddressCompletionTimer.Stop()
        _completionVersion += 1
        If AddressCompletionList.Visible Then
            ' 候補を押してフォーカスがあるまま隠すと、次のコントロール（検索ボックスなど）へ移るので、先に入力欄（入力をやめたなら一覧）へ戻す
            If AddressCompletionList.Focused Then
                If AddressTextBox.Visible Then AddressTextBox.Focus() Else pane.List.Focus()
            End If
            AddressCompletionList.Visible = False
            AddressCompletionList.Items.Clear()
        End If
    End Sub

    ''' <summary>
    ''' 候補を出しているときの、アドレスバーのキー（02 §5.1）。↑／↓ で候補を選び、Tab で選んだ候補（なければ先頭）を入力欄に入れて続けて打てるようにし
    ''' （フォルダなら「\」を足して、その中の候補を出す）、Enter で選んだ候補へ移り、Esc で候補だけを閉じる。処理したら True。
    ''' 候補の一覧にフォーカスが残ったとき（スクロールバーを押したなど）も、同じキーで扱う（入力欄へ戻す）。
    ''' </summary>
    Private Function ProcessAddressCompletionKey(keyData As Keys) As Boolean
        Dim listFocused As Boolean = AddressCompletionList.Focused
        If Not (AddressTextBox.Focused OrElse listFocused) OrElse Not AddressCompletionList.Visible OrElse AddressCompletionList.Items.Count = 0 Then Return False
        Select Case keyData
            Case Keys.Down
                AddressCompletionList.SelectedIndex = Math.Min(AddressCompletionList.SelectedIndex + 1, AddressCompletionList.Items.Count - 1)
                Return True
            Case Keys.Up
                ' 先頭より上は、選ばない（打った入力のまま）
                AddressCompletionList.SelectedIndex = Math.Max(AddressCompletionList.SelectedIndex - 1, -1)
                Return True
            Case Keys.Tab
                Dim item As PathCompletionItem = TryCast(If(AddressCompletionList.SelectedItem, AddressCompletionList.Items(0)), PathCompletionItem)
                If listFocused Then AddressTextBox.Focus()
                AcceptAddressCompletion(item)
                Return True
            Case Keys.Enter
                Dim selected As PathCompletionItem = TryCast(AddressCompletionList.SelectedItem, PathCompletionItem)
                If selected Is Nothing Then
                    ' 入力欄なら、打ったパスへ（入力欄の Enter に任せる）。一覧なら、ここで移る
                    If Not listFocused Then Return False
                Else
                    AddressTextBox.Text = selected.Path
                End If
                CommitAddress()
                Return True
            Case Keys.Escape
                HideAddressCompletions(ActivePane)
                Return True
        End Select
        Return False
    End Function

    ''' <summary>候補を入力欄に入れ、続けて打てるようにする（フォルダなら「\」を足して、その中の候補を出す）。</summary>
    Private Sub AcceptAddressCompletion(item As PathCompletionItem)
        If item Is Nothing Then Return
        AddressTextBox.Text = If(item.IsFolder, item.Path.TrimEnd("\"c) & "\", item.Path)
        AddressTextBox.SelectionStart = AddressTextBox.TextLength
        AddressTextBox.SelectionLength = 0
        If item.IsFolder Then
            UpdateAddressCompletions()
        Else
            HideAddressCompletions(ActivePane)
        End If
    End Sub

    ''' <summary>候補を押したら、そこへ移る（ファイルなら、そのフォルダを開いてファイルを選ぶ。アドレスバーで Enter を押したときと同じ）。</summary>
    Private Sub AddressCompletionList_MouseClick(sender As Object, e As MouseEventArgs) Handles AddressCompletionList.MouseClick
        Dim index As Integer = AddressCompletionList.IndexFromPoint(e.Location)
        Dim item As PathCompletionItem = If(index >= 0, TryCast(AddressCompletionList.Items(index), PathCompletionItem), Nothing)
        If item Is Nothing Then
            AddressTextBox.Focus()
            Return
        End If
        AddressTextBox.Text = item.Path
        CommitAddress()
    End Sub

    ''' <summary>候補の一覧からほかの所へ移ったら（入力欄に戻ったときを除く）、入力をやめる。</summary>
    Private Sub AddressCompletionList_Leave(sender As Object, e As EventArgs) Handles AddressCompletionList.Leave
        If Not AddressTextBox.Focused Then EndAddressEdit(ActivePane)
    End Sub

    ''' <summary>ウィンドウの大きさが変わったら、候補を閉じる（アドレスバーの位置・幅が変わるため）。</summary>
    Private Sub ExplorerForm_ResizeCompletions(sender As Object, e As EventArgs) Handles MyBase.Resize
        If AddressCompletionList IsNot Nothing AndAlso AddressCompletionList.Visible Then HideAddressCompletions(ActivePane)
    End Sub

End Class
