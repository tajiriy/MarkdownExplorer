Imports System.Threading
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Notices
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウへのドロップ（02 §5.4 の「アプリへのドロップ」・§5.1・§5.6。04 §9・§14。M4-156）: 一覧（表示中のフォルダ・フォルダの行・zip の中の
' 表示）と、アドレスバーのパンくずの階層が、ほかのアプリ・アプリの中からのドラッグを、コピー・移動・ショートカットの作成として受ける。実体のないもの（メール
' など）と画像も受ける（受け取りは ExplorerForm.Receive.vb）。サイドバー（ExplorerForm.SidebarDrop.vb。M4-158）も同じ決まりを使う。元のアプリがドラッグの絵を
' 渡すときは、絵と添え書きを出す（Platform.DropTargetHelper。M4-162）。XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>一覧の上下の端へ寄せている間に、1 行ずつ送る間隔（ミリ秒）。</summary>
    Private Const DropScrollInterval As Integer = 80

    ''' <summary>右ボタンでドラッグしたときのメニューの「キャンセル」の番号（ほかの項目の番号は、動き〔DragDropEffects〕の値）。</summary>
    Private Const DropMenuCancel As Integer = 100

    ''' <summary>ドラッグの間、入る先として押した見た目にしているパンくずの階層（なければ Nothing）。</summary>
    Private _dropHighlightButton As ToolStripButton

    ''' <summary>
    ''' 落とす所に入ったときに調べた中身（落とす所を出たら・落としたら Nothing）。ファイルの一覧は、入ったときに 1 回だけ読む（ドラッグの間に何度も求めない。
    ''' 02 §5.4）。
    ''' </summary>
    Private _dropPayload As DropPayload

    ''' <summary>右ボタンでドラッグしているか（落としたときにはボタンを放しているので、ドラッグの間に覚える）。</summary>
    Private _dropRightButton As Boolean

    ''' <summary>ステータスバーに出している添え書き（出していなければ Nothing）。</summary>
    Private _dropDescription As String

    ''' <summary>添え書きを出す前のステータスバーの知らせ（離れたら戻す）。</summary>
    Private _dropSavedMessage As String

    ''' <summary>添え書きを出す前のステータスバーの知らせの持ち主の札（戻すときに一緒に戻す。前の知らせの持ち主が消えないように）。</summary>
    Private _dropSavedTag As StatusNoticeTag

    ''' <summary>端へ寄せて最後に 1 行送った時刻（UTC）。</summary>
    Private _dropScrollTime As DateTime

    ''' <summary>元のアプリが渡すドラッグの絵と添え書きを出す OS の部品（最初のドラッグで作る。M4-162）。</summary>
    Private _dropImage As DropTargetHelper

    ''' <summary>ドラッグの絵に入ったと知らせた落とす所（出た・落としたら Nothing）と、そのときのデータ、最後に知らせた動き。</summary>
    Private _dropImageTarget As Control
    Private _dropImageData As IDataObject
    Private _dropImageEffect As DragDropEffects

    ''' <summary>落とすと入る先（ふだんのフォルダか、表示中の zip の中のフォルダ）。</summary>
    Private NotInheritable Class DropPlace

        ''' <summary>matchPath は、クイックアクセスの項目なら照合用の表記（folder は表示用の表記。M4-158）。</summary>
        Friend Sub New(folder As String, zipFolder As ArchivePath, Optional matchPath As String = Nothing)
            Me.Folder = folder
            Me.ZipFolder = zipFolder
            Me.MatchPath = matchPath
        End Sub

        ''' <summary>ふだんのフォルダ（整えたパス。zip の中なら Nothing）。</summary>
        Friend ReadOnly Property Folder As String

        ''' <summary>
        ''' クイックアクセス（ピン・よく使う・最近使った）の項目なら、照合用の表記（入れる前に、<see cref="Folder"/>〔表示用の表記〕が今も同じ場所を指すかを
        ''' 確かめ、指さなければこちらへ入れる。02 §4.2、07 §1 #315）。ほかは Nothing。
        ''' </summary>
        Friend ReadOnly Property MatchPath As String

        ''' <summary>表示中の zip の中のフォルダ（ふだんのフォルダなら Nothing）。</summary>
        Friend ReadOnly Property ZipFolder As ArchivePath

        ''' <summary>添え書きに出す名前（フォルダの名前。ドライブ・共有はそのパス）。</summary>
        Friend ReadOnly Property Label As String
            Get
                If ZipFolder IsNot Nothing Then Return ZipFolder.Name
                Return If(FolderPath.GetName(Folder), Folder)
            End Get
        End Property

    End Class

    Private Sub ItemList_DragEnter(sender As Object, e As DragEventArgs) Handles ItemList1.DragEnter, ItemList2.DragEnter, ItemList3.DragEnter
        _dropPayload = InspectDrop(e.Data)
        ItemList_DragOver(sender, e)
    End Sub

    ''' <summary>一覧の上をドラッグしている。入る先の行を強調し、動きの印と添え書きを出し、上下の端ではスクロールする（02 §5.4）。</summary>
    Private Sub ItemList_DragOver(sender As Object, e As DragEventArgs) Handles ItemList1.DragOver, ItemList2.DragOver, ItemList3.DragOver
        ' 上をドラッグしている一覧のペインで決める（アクティブなペインは替えない。M4-173）
        Dim pane As ExplorerPane = PaneOf(sender)
        Dim point As Point = pane.List.PointToClient(New Point(e.X, e.Y))
        ScrollListAtEdge(pane, point)
        Dim row As Integer
        Dim place As DropPlace = ListDropPlace(pane, point, row)
        e.Effect = DropEffectAt(place, e)
        SetListDropHighlight(pane, If(e.Effect = DragDropEffects.None, -1, row))
        DescribeDrop(place, e.Effect)
        TrackDropImage(pane.List, e, place)
    End Sub

    Private Sub ItemList_DragLeave(sender As Object, e As EventArgs) Handles ItemList1.DragLeave, ItemList2.DragLeave, ItemList3.DragLeave
        Dim pane As ExplorerPane = PaneOf(sender)
        EndDropOver(pane)
    End Sub

    Private Sub ItemList_DragDrop(sender As Object, e As DragEventArgs) Handles ItemList1.DragDrop, ItemList2.DragDrop, ItemList3.DragDrop
        ' 入る先は、落としたときに見えている行で決める（アクティブにすると、検索し直し・表示の作り直しで一覧の中身が替わることがある）。それから落とした
        ' ペインをアクティブにして受ける（替えられない〔名前を変えている〕ときは受けない。02 §5.1。M4-173）。受ける処理には、そのペインを渡す。
        ' フォーカスがほかのペイン（ドラッグの元の一覧など）にあれば、落とした一覧へ移す（見出しのクリックと同じ。残すと、操作の後にフォーカスが戻った
        ' 元の一覧が、そのペインをアクティブに戻す。M4-215）
        Dim pane As ExplorerPane = PaneOf(sender)
        Dim place As DropPlace
        Dim row As Integer
        place = ListDropPlace(pane, pane.List.PointToClient(New Point(e.X, e.Y)), row)
        If Not ActivatePane(pane, focusList:=_panes.Any(Function(other) other IsNot pane AndAlso other.Host.ContainsFocus)) Then place = Nothing
        DropDragImage(e)
        AcceptDrop(pane, place, e)
    End Sub

    Private Sub BreadcrumbToolStrip_DragEnter(sender As Object, e As DragEventArgs) Handles BreadcrumbToolStrip.DragEnter
        _dropPayload = InspectDrop(e.Data)
        BreadcrumbToolStrip_DragOver(sender, e)
    End Sub

    ''' <summary>パンくずの上をドラッグしている。入る階層を押した見た目にし、動きの印と添え書きを出す（02 §5.1）。</summary>
    Private Sub BreadcrumbToolStrip_DragOver(sender As Object, e As DragEventArgs) Handles BreadcrumbToolStrip.DragOver
        Dim button As ToolStripButton = Nothing
        Dim place As DropPlace = BreadcrumbDropPlace(BreadcrumbToolStrip.PointToClient(New Point(e.X, e.Y)), button)
        e.Effect = DropEffectAt(place, e)
        SetBreadcrumbDropHighlight(If(e.Effect = DragDropEffects.None, Nothing, button))
        DescribeDrop(place, e.Effect)
        TrackDropImage(BreadcrumbToolStrip, e, place)
    End Sub

    Private Sub BreadcrumbToolStrip_DragLeave(sender As Object, e As EventArgs) Handles BreadcrumbToolStrip.DragLeave
        EndDropOver(ActivePane)
    End Sub

    Private Sub BreadcrumbToolStrip_DragDrop(sender As Object, e As DragEventArgs) Handles BreadcrumbToolStrip.DragDrop
        DropDragImage(e)
        Dim button As ToolStripButton = Nothing
        AcceptDrop(ActivePane, BreadcrumbDropPlace(BreadcrumbToolStrip.PointToClient(New Point(e.X, e.Y)), button), e)
    End Sub

    ''' <summary>
    ''' 一覧の point（クライアントの座標）に落とすと入る先（02 §5.4 の表）。row には強調する行を返す（表示中のフォルダに入るときは -1）。名前の編集中・
    ''' ファイル操作の途中・検索結果と候補の表示のフォルダの行の外（見出し・未接続・リンク切れ・zip の中の行を含む）・フォルダを表示していないとき・タブを
    ''' 出し直している途中（M4-184）は Nothing。ドライブの一覧では、行の上ならそのドライブ・共有の直下で、何もない所は Nothing（02 §5.7。M4-273）。
    ''' </summary>
    Private Function ListDropPlace(pane As ExplorerPane, point As Point, ByRef row As Integer) As DropPlace
        row = -1
        ' 読み込み中の一覧にも落とさない（02 §5.2）
        If IsDisposed OrElse IsRenaming() OrElse FileOperationBusy() OrElse Not pane.TabShown OrElse (pane.ContentsIncomplete AndAlso Not pane.IsShowingResults) Then Return Nothing
        Dim hit As ListViewHitTestInfo = pane.List.HitTest(point)
        Dim index As Integer = If(hit.Item Is Nothing, -1, hit.Item.Index)
        If pane.IsShowingResults Then
            If index < 0 OrElse index >= pane.ResultRows.Count Then Return Nothing
            Dim result As SearchResultRow = pane.ResultRows(index)
            If result.Kind <> SearchRowKind.Item OrElse Not result.IsFolder OrElse result.Status <> SearchRowStatus.Normal OrElse IsZipResultRow(pane, result) Then Return Nothing
            Dim found As String = FolderPath.Normalize(result.FullPath)
            If found Is Nothing Then Return Nothing
            row = index
            Return New DropPlace(found, Nothing)
        End If
        If pane.IsShowingDrives Then
            If index < 0 OrElse index >= pane.DriveRows.Count Then Return Nothing
            Dim root As String = FolderPath.Normalize(pane.DriveRows(index).Root)
            If root Is Nothing Then Return Nothing
            row = index
            Return New DropPlace(root, Nothing)
        End If
        Dim entry As FileEntry = If(index >= 0 AndAlso index < pane.Contents.Entries.Count, pane.Contents.Entries(index), Nothing)
        If InZipView(pane) Then
            ' zip の中の表示: 中のフォルダの行ならそのフォルダ、ほかは表示中の zip の中のフォルダ（02 §5.6）
            If pane.ArchiveCatalog Is Nothing Then Return Nothing
            Dim inner As ArchivePath = If(entry IsNot Nothing AndAlso entry.IsDirectory, ArchiveLocationOf(pane, ItemPathAt(pane, index)), Nothing)
            If inner IsNot Nothing Then
                row = index
                Return New DropPlace(Nothing, inner)
            End If
            Return New DropPlace(Nothing, pane.Archive)
        End If
        If entry IsNot Nothing AndAlso entry.IsDirectory Then
            Dim folder As String = FolderPath.Normalize(ItemPathAt(pane, index))
            If folder IsNot Nothing Then
                row = index
                Return New DropPlace(folder, Nothing)
            End If
        End If
        Dim current As String = FolderPath.Normalize(pane.Contents.Path)
        Return If(current Is Nothing, Nothing, New DropPlace(current, Nothing))
    End Function

    ''' <summary>
    ''' パンくずの point（クライアントの座標）に落とすと入る先（その階層のフォルダ。02 §5.1）。button には押した見た目にする階層を返す。「«」・▸ のメニュー・
    ''' zip とその中の階層・名前の編集中・ファイル操作の途中・タブを出し直している途中（M4-184）は Nothing。
    ''' </summary>
    Private Function BreadcrumbDropPlace(point As Point, ByRef button As ToolStripButton) As DropPlace
        button = Nothing
        If IsDisposed OrElse IsRenaming() OrElse FileOperationBusy() OrElse Not ActivePane.TabShown OrElse ActivePane.ContentsIncomplete Then Return Nothing
        Dim item As ToolStripButton = TryCast(BreadcrumbToolStrip.GetItemAt(point), ToolStripButton)
        Dim path As String = If(item Is Nothing, Nothing, TryCast(item.Tag, String))
        If path Is Nothing OrElse IsZipVirtual(ActivePane, path, isFolder:=True) Then Return Nothing
        Dim folder As String = FolderPath.Normalize(path)
        If folder Is Nothing Then Return Nothing
        button = item
        Return New DropPlace(folder, Nothing)
    End Function

    ''' <summary>ドラッグの中身を調べる（元のアプリが応えない・形が壊れているときは、受け取れるものがないとする）。</summary>
    Private Shared Function InspectDrop(data As IDataObject) As DropPayload
        Try
            Return DropPayload.Inspect(data)
        Catch ex As Exception When TypeOf ex Is Runtime.InteropServices.ExternalException OrElse TypeOf ex Is InvalidCastException OrElse
                                   TypeOf ex Is ArgumentException OrElse TypeOf ex Is IO.IOException
            AppServices.Log.Write(LogLevel.Warning, "ドラッグの中身を調べられなかった", ex)
            Return DropPayload.Empty
        End Try
    End Function

    ''' <summary>落とす所に入ったときに調べた中身（調べていなければ、ここで調べる）。</summary>
    Private Function CurrentDropPayload(e As DragEventArgs) As DropPayload
        If _dropPayload Is Nothing Then _dropPayload = InspectDrop(e.Data)
        Return _dropPayload
    End Function

    ''' <summary>ドラッグの間の、place へ落とすときの動き（右ボタンでドラッグしているかも覚える。落とせなければ「なし」）。</summary>
    Private Function DropEffectAt(place As DropPlace, e As DragEventArgs) As DragDropEffects
        _dropRightButton = (CType(e.KeyState, DropKeys) And DropKeys.RightButton) <> 0
        If place Is Nothing Then Return DragDropEffects.None
        ' 動かすたびに、すべてのパスを整え直さない（payload・落とす先・キー・許す動きが前と同じなら、前の答えを使う。B-EX-12 (d)。M4-327）
        Dim payload As DropPayload = CurrentDropPayload(e)
        Dim keys As DropKeys = CType(e.KeyState, DropKeys)
        If _lastDropEffectPayload Is payload AndAlso _lastDropEffectPlace IsNot Nothing AndAlso _lastDropEffectKeys = keys AndAlso _lastDropEffectAllowed = e.AllowedEffect AndAlso
           String.Equals(_lastDropEffectPlace.Folder, place.Folder, StringComparison.OrdinalIgnoreCase) AndAlso
           String.Equals(_lastDropEffectPlace.ZipFolder?.FullPath, place.ZipFolder?.FullPath, StringComparison.Ordinal) Then Return _lastDropEffect
        Dim effect As DragDropEffects = ChooseDropEffect(payload, place, keys, e.AllowedEffect)
        _lastDropEffectPayload = payload
        _lastDropEffectPlace = place
        _lastDropEffectKeys = keys
        _lastDropEffectAllowed = e.AllowedEffect
        _lastDropEffect = effect
        Return effect
    End Function

    Private _lastDropEffectPayload As DropPayload
    Private _lastDropEffectPlace As DropPlace
    Private _lastDropEffectKeys As DropKeys
    Private _lastDropEffectAllowed As DragDropEffects
    Private _lastDropEffect As DragDropEffects

    ''' <summary>
    ''' payload を place へ落とすときの動き（02 §5.4）。keys はドラッグの間のキー、allowed は元のアプリが許す動き。ファイルは決まり（<see cref="DropRules"/>）で
    ''' 選び、落とせない（自分の中・同じフォルダへの移動・自分自身の上のショートカット）なら「なし」。実体のないもの・画像と、zip の中へは、キーによらずコピー
    ''' （zip の中へは実体のあるファイル・フォルダだけ）。
    ''' </summary>
    Private Shared Function ChooseDropEffect(payload As DropPayload, place As DropPlace, keys As DropKeys, allowed As DragDropEffects) As DragDropEffects
        Dim permitted As DropEffects = CType(CInt(allowed) And CInt(DropEffects.Copy Or DropEffects.Move Or DropEffects.Link), DropEffects)
        Select Case payload.Kind
            Case DropPayloadKind.Files
                If place.ZipFolder IsNot Nothing Then Return If((permitted And DropEffects.Copy) <> 0, DragDropEffects.Copy, DragDropEffects.None)
                Dim effect As DropEffects = DropRules.Choose(payload.Paths, place.Folder, keys, permitted)
                If effect = DropEffects.None OrElse DropRules.Problem(payload.Paths, place.Folder, effect) <> PasteProblem.None Then Return DragDropEffects.None
                Return CType(CInt(effect), DragDropEffects)
            Case DropPayloadKind.Virtual, DropPayloadKind.Image
                If place.ZipFolder IsNot Nothing Then Return DragDropEffects.None
                Return If((permitted And DropEffects.Copy) <> 0, DragDropEffects.Copy, DragDropEffects.None)
        End Select
        Return DragDropEffects.None
    End Function

    ''' <summary>右ボタンでドラッグしたときのメニューに出す動き（元のアプリが許し、落とせるもの。コピー・移動・ショートカットの順）。</summary>
    Private Shared Function FeasibleDropEffects(payload As DropPayload, place As DropPlace, allowed As DragDropEffects) As List(Of DragDropEffects)
        Dim result As New List(Of DragDropEffects)()
        For Each effect As DragDropEffects In {DragDropEffects.Copy, DragDropEffects.Move, DragDropEffects.Link}
            If ChooseDropEffect(payload, place, DropKeys.None, allowed And effect) = effect Then result.Add(effect)
        Next
        Return result
    End Function

    ''' <summary>
    ''' place へ落とした（一覧・パンくず・サイドバー〔M4-158〕。02 §5.4）。右ボタンでドラッグしたなら、動きをメニューで選ぶ。ファイルのコピー・移動・
    ''' ショートカットは、ドラッグを終えてから始める（DoDragDrop の中で始めない）。移動は、元のアプリが原本を消さないように「なし」を返して
    ''' <c>Performed DropEffect</c> にも「なし」を入れる（最適化した移動）。実体のないもの・画像は、元のアプリが落とした間にしか渡さないことがあるので、
    ''' ここで（UI スレッドで）読み取ってから、コピーを始める（いつもコピーと返す）。
    ''' </summary>
    Private Sub AcceptDrop(pane As ExplorerPane, place As DropPlace, e As DragEventArgs)
        Dim payload As DropPayload = CurrentDropPayload(e)
        Dim rightButton As Boolean = _dropRightButton
        EndDropOver(pane)
        e.Effect = DragDropEffects.None
        If place Is Nothing OrElse payload.Kind = DropPayloadKind.None Then Return
        ' OLE の呼び出しの中なので、想定外の例外は外へ出さない（出すと元のアプリへ失敗が返るだけで、記録されない）
        Try
            Dim keys As DropKeys = CType(e.KeyState, DropKeys) And Not (DropKeys.LeftButton Or DropKeys.RightButton Or DropKeys.MiddleButton)
            Dim effect As DragDropEffects = If(rightButton, ChooseDropFromMenu(payload, place, keys, e.AllowedEffect),
                                               ChooseDropEffect(payload, place, keys, e.AllowedEffect))
            If effect = DragDropEffects.None Then Return
            Select Case payload.Kind
                Case DropPayloadKind.Files
                    Dim sources As New List(Of String)(payload.Paths)
                    If place.ZipFolder IsNot Nothing Then
                        e.Effect = DragDropEffects.Copy
                        Dim zipFolder As ArchivePath = place.ZipFolder
                        BeginInvoke(New MethodInvoker(Sub() AddFilesToZip(pane, sources, zipFolder, moveRequested:=False)))
                    ElseIf effect = DragDropEffects.Move Then
                        DropPayload.ReportPerformedEffect(e.Data, DragDropEffects.None, AppServices.Log)
                        BeginInvoke(New MethodInvoker(Sub() DropFiles(pane, sources, place.Folder, place.MatchPath, move:=True)))
                    ElseIf effect = DragDropEffects.Copy Then
                        e.Effect = DragDropEffects.Copy
                        BeginInvoke(New MethodInvoker(Sub() DropFiles(pane, sources, place.Folder, place.MatchPath, move:=False)))
                    Else
                        e.Effect = DragDropEffects.Link
                        BeginInvoke(New MethodInvoker(Sub() DropShortcuts(pane, sources, place.Folder, place.MatchPath)))
                    End If
                Case DropPayloadKind.Virtual
                    e.Effect = DragDropEffects.Copy
                    ReceiveVirtual(pane, payload, place.Folder, place.MatchPath, fromClipboard:=False)
                Case DropPayloadKind.Image
                    e.Effect = DragDropEffects.Copy
                    ReceiveImage(pane, payload, place.Folder, place.MatchPath, fromClipboard:=False)
            End Select
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "落とした項目を受ける途中で想定外のエラー", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "落とした項目を受け取れませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>
    ''' 右ボタンでドラッグして落とした所で、動きをメニューで選ぶ（02 §5.4）。キーで選ぶ動き（なければ既定の動き）を太字にする。キャンセル・メニューの外で
    ''' 「なし」。
    ''' </summary>
    Private Function ChooseDropFromMenu(payload As DropPayload, place As DropPlace, keys As DropKeys, allowed As DragDropEffects) As DragDropEffects
        Dim feasible As List(Of DragDropEffects) = FeasibleDropEffects(payload, place, allowed)
        If feasible.Count = 0 Then Return DragDropEffects.None
        Dim preferred As DragDropEffects = ChooseDropEffect(payload, place, keys, allowed)
        Using menu As New PopupMenu()
            For Each effect As DragDropEffects In feasible
                Select Case effect
                    Case DragDropEffects.Copy
                        menu.Add(CInt(effect), "ここにコピー")
                    Case DragDropEffects.Move
                        menu.Add(CInt(effect), "ここに移動")
                    Case Else
                        menu.Add(CInt(effect), "ここにショートカットを作成")
                End Select
            Next
            menu.AddSeparator()
            menu.Add(DropMenuCancel, "キャンセル")
            menu.SetDefault(CInt(If(feasible.Contains(preferred), preferred, feasible(0))))
            Dim position As Point = Cursor.Position
            Dim chosen As Integer = menu.Track(Handle, position.X, position.Y)
            For Each effect As DragDropEffects In feasible
                If chosen = CInt(effect) Then Return effect
            Next
        End Using
        Return DragDropEffects.None
    End Function

    ''' <summary>
    ''' 落としたファイル・フォルダ sources を、フォルダ target へコピー・移動する（02 §5.4。貼り付けと同じく OS のファイル操作で、索引に反映する）。入る先に
    ''' 届かなければ（場所ごとの関所を通して UI スレッドの外で確かめる）何もせずに知らせる。matchPath はクイックアクセスの項目の照合用の表記
    ''' （<see cref="ResolveDropFolderAsync"/>）。what は知らせでの項目の呼び名（右クリックの「ほかのペインへコピー・移動」では「選んだ項目」。M4-175）。
    ''' </summary>
    Private Async Sub DropFiles(pane As ExplorerPane, sources As List(Of String), target As String, matchPath As String, move As Boolean, Optional what As String = "落とした項目")
        Dim holding As Boolean = False
        ' 表示中のフォルダかその祖先を移すなら、確かめる前から一覧の監視を外しておき、移したら新しい場所へ移る（02 §4.1。M4-159。ツリーからのドラッグで、
        ' 渡した側が監視を張り直す前に外す）
        Dim held As List(Of String) = If(move AndAlso Not IsDisposed, BeginRelocation(sources), Nothing)
        Try
            If IsDisposed Then Return
            If FileOperationBusy() Then
                MessageLabel.PlainText = "ほかのファイル操作の途中なので、" & what & "を" & If(move, "移しませんでした", "コピーしませんでした")
                Return
            End If
            ' 確かめている間も、ほかのファイル操作を始めない
            _operations.Begin(OperationKind.Checking)
            holding = True
            target = Await ResolveDropFolderAsync(target, matchPath)
            If Not Await CheckShortcutFolderAsync(target, CancellationToken.None) Then Return
            Dim plan As PastePlan = PastePlan.Create(sources, target, move)
            Select Case plan.Problem
                Case PasteProblem.NoItems
                    MessageLabel.PlainText = what & "を入れられません"
                    Return
                Case PasteProblem.AlreadyThere
                    MessageLabel.PlainText = "同じフォルダなので移しませんでした"
                    Return
                Case PasteProblem.IntoItself
                    MessageLabel.PlainText = "フォルダをその中には入れられません"
                    Return
            End Select
            Dim items As New List(Of String)(plan.Sources)
            Dim flags As UInteger = ShellFileOperation.FOF_ALLOWUNDO Or ShellFileOperation.FOF_NOCONFIRMMKDIR Or
                                    If(plan.RenameOnCollision, ShellFileOperation.FOF_RENAMEONCOLLISION, 0UI)
            _operations.Finish(OperationKind.Checking)
            holding = False
            Dim result As FileOperationResult = Await RunFileOperationAsync(
                If(move, "移動", "コピー"), items, flags,
                Sub(operation)
                    For Each source As String In items
                        If move Then
                            operation.QueueMove(source, target)
                        Else
                            operation.QueueCopy(source, target)
                        End If
                    Next
                End Sub,
                ItemsText(items) & If(move, " を移しました", " をコピーしました"), If(move, "移動を取り消しました", "コピーを取り消しました"),
                If(move, "移せませんでした", "コピーできませんでした"),
                created:=items.Select(Function(source) FolderPath.GetName(source)).Where(Function(name) name IsNot Nothing).Select(Function(name) target.TrimEnd("\"c) & "\" & name))
            FollowRelocation(held, MovedTo(items, target))
            held = Nothing
            If result Is Nothing Then Return
            ' 入る先と、移したなら元のフォルダ（取り消し・失敗でも、一部は済んでいることがある）
            ReflectInIndex(If(move, items.Select(Function(source) FolderPath.GetParent(source)), Enumerable.Empty(Of String)()).Concat({target}))
            If IsDisposed Then Return
            ' 表示を直すのは、始めたペイン（操作している間に、ほかのペインがアクティブになることがある。04 §3。M4-175）
            Dim shown As ExplorerPane = ShownPaneOr(pane)
            AfterFileOperation(shown, If(move, items, New List(Of String)()))
        Catch ex As Exception
            ' 想定外（想定内の失敗は RunFileOperationAsync が知らせる）。記録して知らせる（Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, what & "のコピー・移動で想定外のエラー: " & target, ex)
            If Not IsDisposed Then MessageLabel.PlainText = what & "を入れられませんでした（ログを確認してください）"
        Finally
            If holding Then _operations.Finish(OperationKind.Checking)
            ' 移さなかった（確かめで止めた・想定外のエラー）なら、外した監視を張り直す
            EndRelocation(held, rewatch:=True)
        End Try
    End Sub

    ''' <summary>
    ''' 落としたファイル・フォルダ sources のショートカットを、フォルダ target に作る（02 §5.4。項目の「ショートカットの作成」と同じ作り方。書けなくても
    ''' デスクトップには回さない）。フォルダかどうかは、UI スレッドの外で確かめる。
    ''' </summary>
    Private Async Sub DropShortcuts(pane As ExplorerPane, sources As List(Of String), target As String, matchPath As String)
        Try
            Dim items As List(Of ShortcutSource) = Await Task.Run(Function() sources.Select(Function(source) New ShortcutSource(source, IsExistingFolder(source))).ToList())
            Dim folder As String = Await ResolveDropFolderAsync(target, matchPath)
            If IsDisposed Then Return
            CreateShortcuts(pane, items, folder, offerDesktop:=False)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "落とした項目のショートカットを作る途中で想定外のエラー: " & target, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "ショートカットを作れませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>
    ''' 入る先 target（クイックアクセスの項目なら表示用の表記）を決める（02 §4.2: 移るときと同じく、今も照合用の表記 matchPath と同じ場所を指すかを確かめ、
    ''' 指さなければ matchPath。確かめは UI スレッドの外で）。matchPath が Nothing なら target のまま。
    ''' </summary>
    Private Shared Async Function ResolveDropFolderAsync(target As String, matchPath As String) As Task(Of String)
        If matchPath Is Nothing Then Return target
        Dim chosen As String = FolderPath.Normalize(Await AppServices.ChooseOpenPathAsync(target, matchPath))
        If chosen Is Nothing Then Return target
        If Not String.Equals(chosen, target, StringComparison.OrdinalIgnoreCase) Then
            AppServices.Log.Write(LogLevel.Info, "表示用の表記が別の場所を指すので、照合用の表記へ入れる: " & target & " → " & chosen)
        End If
        Return chosen
    End Function

    ''' <summary>path がフォルダか（長いパスでも確かめられるように <c>\\?\</c> を付けて調べる。絶対パスでなければ False）。UI スレッドの外で呼ぶ。</summary>
    Private Shared Function IsExistingFolder(path As String) As Boolean
        Try
            Return IO.Directory.Exists(LongPath.ToExtended(path))
        Catch ex As ArgumentException
            Return False
        End Try
    End Function

    ''' <summary>
    ''' 一覧の上下の端（見出しのすぐ下・下端から 1 行分）へ寄せている間、<see cref="DropScrollInterval"/> ごとに 1 行ずつ送る（02 §5.4。OLE はマウスを
    ''' 止めていても DragOver を呼び続ける）。
    ''' </summary>
    Private Sub ScrollListAtEdge(pane As ExplorerPane, point As Point)
        If Not pane.List.IsHandleCreated OrElse pane.List.VirtualListSize = 0 Then Return
        Dim top As ListViewItem = pane.List.TopItem
        If top Is Nothing Then Return
        ScrollAtEdge(pane.List, point, top.Bounds.Top, top.Bounds.Height)
    End Sub

    ''' <summary>
    ''' control（一覧・サイドバー）の上端（top から）・下端の margin の中へ寄せている間、<see cref="DropScrollInterval"/> ごとに 1 行ずつ送る（WM_VSCROLL。
    ''' 02 §4.1・§5.4）。
    ''' </summary>
    Private Sub ScrollAtEdge(control As Control, point As Point, top As Integer, margin As Integer)
        If Not control.IsHandleCreated OrElse margin <= 0 Then Return
        Dim down As Boolean
        If point.Y >= top AndAlso point.Y < top + margin Then
            down = False
        ElseIf point.Y < control.ClientSize.Height AndAlso point.Y >= control.ClientSize.Height - margin Then
            down = True
        Else
            Return
        End If
        Dim now As DateTime = DateTime.UtcNow
        If Math.Abs((now - _dropScrollTime).TotalMilliseconds) < DropScrollInterval Then Return
        _dropScrollTime = now
        NativeMethods.ScrollLine(control.Handle, down)
    End Sub

    ''' <summary>一覧で入る先として強調する行を row にする（-1 で外す。前の行と新しい行を描き直す）。</summary>
    Private Sub SetListDropHighlight(pane As ExplorerPane, row As Integer)
        If row = pane.DropHighlightRow Then Return
        Dim previous As Integer = pane.DropHighlightRow
        pane.DropHighlightRow = row
        If IsDisposed OrElse Not pane.List.IsHandleCreated Then Return
        For Each index As Integer In {previous, row}
            If index >= 0 AndAlso index < pane.List.VirtualListSize Then pane.List.Invalidate(pane.List.GetItemRect(index))
        Next
    End Sub

    ''' <summary>パンくずで入る先として押した見た目にする階層を button にする（Nothing で外す）。</summary>
    Private Sub SetBreadcrumbDropHighlight(button As ToolStripButton)
        If button Is _dropHighlightButton Then Return
        If _dropHighlightButton IsNot Nothing AndAlso Not _dropHighlightButton.IsDisposed Then _dropHighlightButton.Checked = False
        _dropHighlightButton = button
        If button IsNot Nothing Then button.Checked = True
    End Sub

    ''' <summary>
    ''' 入る先 place の上にいる間、ステータスバーに何が起きるかを出す（「&lt;名前&gt; へ移動」「&lt;名前&gt; へコピー」「&lt;名前&gt; にリンクを作成」。02 §5.4）。
    ''' 落とせない所では、出す前の知らせに戻す。
    ''' </summary>
    Private Sub DescribeDrop(place As DropPlace, effect As DragDropEffects)
        Dim text As String = Nothing
        If place IsNot Nothing Then
            Select Case effect
                Case DragDropEffects.Move
                    text = place.Label & " へ移動"
                Case DragDropEffects.Copy
                    text = place.Label & " へコピー"
                Case DragDropEffects.Link
                    text = place.Label & " にリンクを作成"
            End Select
        End If
        If text Is Nothing Then
            RestoreDropMessage()
            Return
        End If
        If _dropDescription Is Nothing Then
            _dropSavedMessage = MessageLabel.PlainText
            _dropSavedTag = MessageLabel.NoticeTag
        End If
        _dropDescription = text
        ' 同じ文を入れ直さない（ちらつきを避ける）。ただし、同じ文でも添え書きの持ち主でなければ（別の機能の知らせなら）出し直す
        If MessageLabel.PlainText <> text OrElse Not MessageLabel.IsOwnedBy(StatusNoticeOwner.DropDescription) Then MessageLabel.ShowOwned(text, StatusNoticeOwner.DropDescription)
    End Sub

    ''' <summary>ステータスバーの添え書きを、出す前の知らせに戻す（その間にほかの知らせに変わっていれば、そのまま）。</summary>
    Private Sub RestoreDropMessage()
        If _dropDescription Is Nothing Then Return
        If Not IsDisposed AndAlso MessageLabel.IsOwnedBy(StatusNoticeOwner.DropDescription) Then MessageLabel.Restore(_dropSavedMessage, _dropSavedTag)
        _dropDescription = Nothing
        _dropSavedMessage = Nothing
        _dropSavedTag = Nothing
    End Sub

    ''' <summary>落とす所を出た・落とした（強調と添え書きを外し、調べた中身を捨てる）。</summary>
    Private Sub EndDropOver(pane As ExplorerPane)
        SetListDropHighlight(pane, -1)
        SetBreadcrumbDropHighlight(Nothing)
        SetSidebarDropHighlight(Nothing)
        _dropHoverNode = Nothing
        RestoreDropMessage()
        LeaveDropImage()
        _dropPayload = Nothing
    End Sub

    ' ---- ドラッグの絵と添え書き（02 §5.4。M4-162） ----

    ''' <summary>
    ''' 落とす所 target の上をドラッグしている（DragOver の終わりに呼ぶ。e.Effect は決めた動き）。元のアプリがドラッグの絵を渡していれば、絵を出し、その下に
    ''' 「&lt;入る先の名前&gt; へ移動」などの添え書きを出す（落とせない・入る先のない所では消す）。落とす所を移ったら、入ったと知らせ直す。
    ''' </summary>
    Private Sub TrackDropImage(target As Control, e As DragEventArgs, place As DropPlace)
        Try
            If _dropImage Is Nothing Then _dropImage = New DropTargetHelper(AppServices.Log)
            _dropImage.Describe(e.Data, e.Effect, If(place Is Nothing OrElse e.Effect = DragDropEffects.None, Nothing, place.Label))
            Dim point As New Point(e.X, e.Y)
            If _dropImageTarget IsNot target Then
                If _dropImageTarget IsNot Nothing Then _dropImage.DragLeave()
                _dropImage.DragEnter(target, e.Data, point, e.Effect)
                _dropImageTarget = target
                _dropImageData = e.Data
            Else
                _dropImage.DragOver(point, e.Effect)
            End If
            _dropImageEffect = e.Effect
        Catch ex As Exception When IsDropImageFailure(ex)
            ' 絵が出ないだけ（OLE の呼び出しの中なので、外へ出さない）
            AppServices.Log.Write(LogLevel.Debug, "ドラッグの絵を出せなかった", ex)
        End Try
    End Sub

    ''' <summary>ドラッグの絵と添え書きを出す OS の部品・元のデータの呼び出しの失敗（絵が出ないだけ。記録して続ける）。</summary>
    Private Shared Function IsDropImageFailure(ex As Exception) As Boolean
        Return TypeOf ex Is Runtime.InteropServices.ExternalException OrElse TypeOf ex Is Runtime.InteropServices.MarshalDirectiveException OrElse
               TypeOf ex Is InvalidCastException OrElse TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is NotImplementedException OrElse
               TypeOf ex Is ArgumentException
    End Function

    ''' <summary>落とした（DragDrop の初めに呼ぶ。ドラッグの絵を消す。右ボタンのメニューを出す前に消えるように）。</summary>
    Private Sub DropDragImage(e As DragEventArgs)
        If _dropImageTarget Is Nothing Then Return
        _dropImageTarget = Nothing
        _dropImageData = Nothing
        Try
            _dropImage.Drop(e.Data, New Point(e.X, e.Y), _dropImageEffect)
        Catch ex As Exception When IsDropImageFailure(ex)
            AppServices.Log.Write(LogLevel.Debug, "ドラッグの絵を消せなかった", ex)
        End Try
    End Sub

    ''' <summary>落とす所を出た（添え書きを消してから、ドラッグの絵に出たと知らせる。ほかのアプリの上で、こちらの添え書きが残らないように）。</summary>
    Private Sub LeaveDropImage()
        If _dropImageTarget Is Nothing Then Return
        Dim data As IDataObject = _dropImageData
        _dropImageTarget = Nothing
        _dropImageData = Nothing
        Try
            _dropImage.ClearDescription(data)
        Catch ex As Exception When IsDropImageFailure(ex)
            AppServices.Log.Write(LogLevel.Debug, "ドラッグの添え書きを消せなかった", ex)
        End Try
        ' 添え書きを消せなくても、絵は消す
        Try
            _dropImage.DragLeave()
        Catch ex As Exception When IsDropImageFailure(ex)
            AppServices.Log.Write(LogLevel.Debug, "ドラッグの絵を消せなかった", ex)
        End Try
    End Sub

End Class
