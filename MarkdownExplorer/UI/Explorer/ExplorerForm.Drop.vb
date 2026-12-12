Imports System.Threading
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウへのドロップ（02 §5.4 の「アプリへのドロップ」・§5.1・§5.6。04 §9・§14。M4-156）: 一覧（表示中のフォルダ・フォルダの行・zip の中の
' 表示）と、アドレスバーのパンくずの階層が、ほかのアプリ・アプリの中からのドラッグを、コピー・移動・ショートカットの作成として受ける。実体のないもの（メール
' など）と画像も受ける（一時フォルダに書き出してから、OS のファイル操作でコピーする）。サイドバー（M4-158）も同じ決まりを使う。XML コメントは ExplorerForm.vb の
' 側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>一覧の上下の端へ寄せている間に、1 行ずつ送る間隔（ミリ秒）。</summary>
    Private Const DropScrollInterval As Integer = 80

    ''' <summary>右ボタンでドラッグしたときのメニューの「キャンセル」の番号（ほかの項目の番号は、動き〔DragDropEffects〕の値）。</summary>
    Private Const DropMenuCancel As Integer = 100

    ''' <summary>ドラッグの間、入る先として強調する一覧の行（なければ -1。行の描画が見る）。</summary>
    Private _dropHighlightRow As Integer = -1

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

    ''' <summary>端へ寄せて最後に 1 行送った時刻（UTC）。</summary>
    Private _dropScrollTime As DateTime

    ''' <summary>落とすと入る先（ふだんのフォルダか、表示中の zip の中のフォルダ）。</summary>
    Private NotInheritable Class DropPlace

        Friend Sub New(folder As String, zipFolder As ArchivePath)
            Me.Folder = folder
            Me.ZipFolder = zipFolder
        End Sub

        ''' <summary>ふだんのフォルダ（整えたパス。zip の中なら Nothing）。</summary>
        Friend ReadOnly Property Folder As String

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

    Private Sub ItemList_DragEnter(sender As Object, e As DragEventArgs) Handles ItemList.DragEnter
        _dropPayload = InspectDrop(e.Data)
        ItemList_DragOver(sender, e)
    End Sub

    ''' <summary>一覧の上をドラッグしている。入る先の行を強調し、動きの印と添え書きを出し、上下の端ではスクロールする（02 §5.4）。</summary>
    Private Sub ItemList_DragOver(sender As Object, e As DragEventArgs) Handles ItemList.DragOver
        Dim point As Point = ItemList.PointToClient(New Point(e.X, e.Y))
        ScrollListAtEdge(point)
        Dim row As Integer
        Dim place As DropPlace = ListDropPlace(point, row)
        e.Effect = DropEffectAt(place, e)
        SetListDropHighlight(If(e.Effect = DragDropEffects.None, -1, row))
        DescribeDrop(place, e.Effect)
    End Sub

    Private Sub ItemList_DragLeave(sender As Object, e As EventArgs) Handles ItemList.DragLeave
        EndDropOver()
    End Sub

    Private Sub ItemList_DragDrop(sender As Object, e As DragEventArgs) Handles ItemList.DragDrop
        Dim row As Integer
        AcceptDrop(ListDropPlace(ItemList.PointToClient(New Point(e.X, e.Y)), row), e)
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
    End Sub

    Private Sub BreadcrumbToolStrip_DragLeave(sender As Object, e As EventArgs) Handles BreadcrumbToolStrip.DragLeave
        EndDropOver()
    End Sub

    Private Sub BreadcrumbToolStrip_DragDrop(sender As Object, e As DragEventArgs) Handles BreadcrumbToolStrip.DragDrop
        Dim button As ToolStripButton = Nothing
        AcceptDrop(BreadcrumbDropPlace(BreadcrumbToolStrip.PointToClient(New Point(e.X, e.Y)), button), e)
    End Sub

    ''' <summary>
    ''' 一覧の point（クライアントの座標）に落とすと入る先（02 §5.4 の表）。row には強調する行を返す（表示中のフォルダに入るときは -1）。名前の編集中・
    ''' ファイル操作の途中・検索結果と候補の表示のフォルダの行の外（見出し・未接続・リンク切れ・zip の中の行を含む）・フォルダを表示していないときは Nothing。
    ''' </summary>
    Private Function ListDropPlace(point As Point, ByRef row As Integer) As DropPlace
        row = -1
        If IsDisposed OrElse IsRenaming() OrElse FileOperationBusy() Then Return Nothing
        Dim hit As ListViewHitTestInfo = ItemList.HitTest(point)
        Dim index As Integer = If(hit.Item Is Nothing, -1, hit.Item.Index)
        If IsShowingResults Then
            If index < 0 OrElse index >= _resultRows.Count Then Return Nothing
            Dim result As SearchResultRow = _resultRows(index)
            If result.Kind <> SearchRowKind.Item OrElse Not result.IsFolder OrElse result.Status <> SearchRowStatus.Normal OrElse IsZipResultRow(result) Then Return Nothing
            Dim found As String = FolderPath.Normalize(result.FullPath)
            If found Is Nothing Then Return Nothing
            row = index
            Return New DropPlace(found, Nothing)
        End If
        Dim entry As FileEntry = If(index >= 0 AndAlso index < _contents.Entries.Count, _contents.Entries(index), Nothing)
        If InZipView Then
            ' zip の中の表示: 中のフォルダの行ならそのフォルダ、ほかは表示中の zip の中のフォルダ（02 §5.6）
            If _archiveCatalog Is Nothing Then Return Nothing
            Dim inner As ArchivePath = If(entry IsNot Nothing AndAlso entry.IsDirectory, ArchiveLocationOf(ItemPathAt(index)), Nothing)
            If inner IsNot Nothing Then
                row = index
                Return New DropPlace(Nothing, inner)
            End If
            Return New DropPlace(Nothing, _archive)
        End If
        If entry IsNot Nothing AndAlso entry.IsDirectory Then
            Dim folder As String = FolderPath.Normalize(ItemPathAt(index))
            If folder IsNot Nothing Then
                row = index
                Return New DropPlace(folder, Nothing)
            End If
        End If
        Dim current As String = FolderPath.Normalize(CurrentFolder)
        Return If(current Is Nothing, Nothing, New DropPlace(current, Nothing))
    End Function

    ''' <summary>
    ''' パンくずの point（クライアントの座標）に落とすと入る先（その階層のフォルダ。02 §5.1）。button には押した見た目にする階層を返す。「«」・▸ のメニュー・
    ''' zip とその中の階層・名前の編集中・ファイル操作の途中は Nothing。
    ''' </summary>
    Private Function BreadcrumbDropPlace(point As Point, ByRef button As ToolStripButton) As DropPlace
        button = Nothing
        If IsDisposed OrElse IsRenaming() OrElse FileOperationBusy() Then Return Nothing
        Dim item As ToolStripButton = TryCast(BreadcrumbToolStrip.GetItemAt(point), ToolStripButton)
        Dim path As String = If(item Is Nothing, Nothing, TryCast(item.Tag, String))
        If path Is Nothing OrElse IsZipVirtual(path, isFolder:=True) Then Return Nothing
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
        Return ChooseDropEffect(CurrentDropPayload(e), place, CType(e.KeyState, DropKeys), e.AllowedEffect)
    End Function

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
    ''' place へ落とした（一覧・パンくず。サイドバーも M4-158 で使う。02 §5.4）。右ボタンでドラッグしたなら、動きをメニューで選ぶ。ファイルのコピー・移動・
    ''' ショートカットは、ドラッグを終えてから始める（DoDragDrop の中で始めない）。移動は、元のアプリが原本を消さないように「なし」を返して
    ''' <c>Performed DropEffect</c> にも「なし」を入れる（最適化した移動）。実体のないもの・画像は、元のアプリが落とした間にしか渡さないことがあるので、
    ''' ここで（UI スレッドで）読み取ってから、コピーを始める（いつもコピーと返す）。
    ''' </summary>
    Private Sub AcceptDrop(place As DropPlace, e As DragEventArgs)
        Dim payload As DropPayload = CurrentDropPayload(e)
        Dim rightButton As Boolean = _dropRightButton
        EndDropOver()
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
                        BeginInvoke(New MethodInvoker(Sub() AddFilesToZip(sources, zipFolder, moveRequested:=False)))
                    ElseIf effect = DragDropEffects.Move Then
                        DropPayload.ReportPerformedEffect(e.Data, DragDropEffects.None, AppServices.Log)
                        BeginInvoke(New MethodInvoker(Sub() DropFiles(sources, place.Folder, move:=True)))
                    ElseIf effect = DragDropEffects.Copy Then
                        e.Effect = DragDropEffects.Copy
                        BeginInvoke(New MethodInvoker(Sub() DropFiles(sources, place.Folder, move:=False)))
                    Else
                        e.Effect = DragDropEffects.Link
                        BeginInvoke(New MethodInvoker(Sub() DropShortcuts(sources, place.Folder)))
                    End If
                Case DropPayloadKind.Virtual
                    e.Effect = DragDropEffects.Copy
                    DropVirtual(payload, place.Folder)
                Case DropPayloadKind.Image
                    e.Effect = DragDropEffects.Copy
                    DropImage(payload, place.Folder)
            End Select
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "落とした項目を受ける途中で想定外のエラー", ex)
            If Not IsDisposed Then MessageLabel.Text = "落とした項目を受け取れませんでした（ログを確認してください）"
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
    ''' 届かなければ（場所ごとの関所を通して UI スレッドの外で確かめる）何もせずに知らせる。
    ''' </summary>
    Private Async Sub DropFiles(sources As List(Of String), target As String, move As Boolean)
        Dim holding As Boolean = False
        Try
            If IsDisposed Then Return
            If FileOperationBusy() Then
                MessageLabel.Text = "ほかのファイル操作の途中なので、落とした項目を" & If(move, "移しませんでした", "コピーしませんでした")
                Return
            End If
            ' 確かめている間も、ほかのファイル操作を始めない
            _fileOperationRunning = True
            holding = True
            If Not Await CheckShortcutFolderAsync(target, CancellationToken.None) Then Return
            Dim plan As PastePlan = PastePlan.Create(sources, target, move)
            Select Case plan.Problem
                Case PasteProblem.NoItems
                    MessageLabel.Text = "落とした項目を入れられません"
                    Return
                Case PasteProblem.AlreadyThere
                    MessageLabel.Text = "同じフォルダなので移しませんでした"
                    Return
                Case PasteProblem.IntoItself
                    MessageLabel.Text = "フォルダをその中には入れられません"
                    Return
            End Select
            Dim items As New List(Of String)(plan.Sources)
            Dim flags As UInteger = ShellFileOperation.FOF_ALLOWUNDO Or ShellFileOperation.FOF_NOCONFIRMMKDIR Or
                                    If(plan.RenameOnCollision, ShellFileOperation.FOF_RENAMEONCOLLISION, 0UI)
            _fileOperationRunning = False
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
            If result Is Nothing Then Return
            ' 入る先と、移したなら元のフォルダ（取り消し・失敗でも、一部は済んでいることがある）
            ReflectInIndex(If(move, items.Select(Function(source) FolderPath.GetParent(source)), Enumerable.Empty(Of String)()).Concat({target}))
            If IsDisposed Then Return
            AfterFileOperation(If(move, items, New List(Of String)()))
        Catch ex As Exception
            ' 想定外（想定内の失敗は RunFileOperationAsync が知らせる）。記録して知らせる（Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "落とした項目のコピー・移動で想定外のエラー: " & target, ex)
            If Not IsDisposed Then MessageLabel.Text = "落とした項目を入れられませんでした（ログを確認してください）"
        Finally
            If holding Then _fileOperationRunning = False
        End Try
    End Sub

    ''' <summary>
    ''' 落としたファイル・フォルダ sources のショートカットを、フォルダ target に作る（02 §5.4。項目の「ショートカットの作成」と同じ作り方。書けなくても
    ''' デスクトップには回さない）。フォルダかどうかは、UI スレッドの外で確かめる。
    ''' </summary>
    Private Async Sub DropShortcuts(sources As List(Of String), target As String)
        Try
            Dim items As List(Of ShortcutSource) = Await Task.Run(Function() sources.Select(Function(source) New ShortcutSource(source, IsExistingFolder(source))).ToList())
            If IsDisposed Then Return
            CreateShortcuts(items, target, offerDesktop:=False)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "落とした項目のショートカットを作る途中で想定外のエラー: " & target, ex)
            If Not IsDisposed Then MessageLabel.Text = "ショートカットを作れませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>path がフォルダか（長いパスでも確かめられるように <c>\\?\</c> を付けて調べる。絶対パスでなければ False）。UI スレッドの外で呼ぶ。</summary>
    Private Shared Function IsExistingFolder(path As String) As Boolean
        Try
            Return IO.Directory.Exists(LongPath.ToExtended(path))
        Catch ex As ArgumentException
            Return False
        End Try
    End Function

    ''' <summary>
    ''' 落とした実体のないもの（メール・添付ファイル・ブラウザの画像など）を、一時フォルダへ書き出してから、フォルダ target へのコピーを始める（02 §5.4）。
    ''' 書き出しは、元のアプリが落とした間にしか渡さないことがあるので、ここ（DragDrop の中。UI スレッド）で行い、その間は待ちのカーソルを出す（04 §14）。
    ''' </summary>
    Private Sub DropVirtual(payload As DropPayload, target As String)
        Dim runTemp As String = AppServices.RunTempFolder
        If runTemp Is Nothing Then Return
        Dim temp As String = DropPayload.NewTempFolder(runTemp)
        Dim written As VirtualWriteResult
        Dim savedCursor As Cursor = Cursor.Current
        Cursor.Current = Cursors.WaitCursor
        Try
            written = payload.WriteVirtual(temp, AppServices.Log)
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
            ' 一時フォルダを作れない（項目ごとの失敗は結果に入る）
            AppServices.Log.Write(LogLevel.Warning, "落とした中身を書き出す一時フォルダを作れなかった: " & temp, ex)
            MessageLabel.Text = "落とした項目を受け取れませんでした（" & ex.Message & "）"
            DropPayload.DeleteTempLater(temp, AppServices.Log)
            Return
        Catch ex As Exception
            ' 想定外（元のアプリの応えが壊れているなど）。書き出した分を消してから、記録して知らせる
            AppServices.Log.Write(LogLevel.Error, "落とした中身を書き出す途中で想定外のエラー: " & temp, ex)
            MessageLabel.Text = "落とした項目を受け取れませんでした（ログを確認してください）"
            DropPayload.DeleteTempLater(temp, AppServices.Log)
            Return
        Finally
            Cursor.Current = savedCursor
        End Try
        Dim skipped As Integer = written.Refused.Count + written.Failed.Count
        If written.TopLevel.Count = 0 Then
            MessageLabel.Text = "落とした項目を受け取れませんでした（" &
                                If(written.Failed.Count = 0, "入る先の外を指す名前です", "元のアプリが中身を渡しませんでした。ログを確認してください") & "）"
            DropPayload.DeleteTempLater(temp, AppServices.Log)
            Return
        End If
        Dim items As New List(Of String)(written.TopLevel)
        Try
            BeginInvoke(New MethodInvoker(Sub() CopyReceivedItems(items, target, temp, skipped)))
        Catch ex As InvalidOperationException
            ' ウィンドウのハンドルがない（閉じた）。書き出した分を消す
            AppServices.Log.Write(LogLevel.Info, "閉じたので、受け取った項目をコピーしなかった: " & temp, ex)
            DropPayload.DeleteTempLater(temp, AppServices.Log)
        End Try
    End Sub

    ''' <summary>
    ''' 落とした画像（名前のないもの）を、「yyyyMMdd-HHmmss.png」（落とした時刻）でフォルダ target に作る（02 §5.4）。画像のデータは、ここ（DragDrop の中）で
    ''' 読み取る。名前を決めて PNG に書くのと、入る先へのコピーは、ドラッグを終えてから。
    ''' </summary>
    Private Sub DropImage(payload As DropPayload, target As String)
        Dim time As DateTime = DateTime.Now
        Dim image As DroppedImage
        Try
            image = payload.ReadImage()
        Catch ex As Runtime.InteropServices.ExternalException
            AppServices.Log.Write(LogLevel.Warning, "落とした画像を読めなかった", ex)
            MessageLabel.Text = "落とした画像を受け取れませんでした"
            Return
        End Try
        If image Is Nothing Then
            AppServices.Log.Write(LogLevel.Warning, "落とした画像が読める形でなかった")
            MessageLabel.Text = "落とした画像を受け取れませんでした"
            Return
        End If
        BeginInvoke(New MethodInvoker(Sub() SaveReceivedImage(image, target, time)))
    End Sub

    ''' <summary>
    ''' 受け取った画像 image を PNG にして、フォルダ target に「yyyyMMdd-HHmmss.png」（time の日時。同じ名前があれば「 (2)」…）で作る（02 §5.4）。一時フォルダに
    ''' 書いてから、OS のファイル操作でコピーする。名前を決めるのと PNG にするのは UI スレッドの外で。入る先に届かなければ何もせずに知らせる。
    ''' </summary>
    Private Async Sub SaveReceivedImage(image As DroppedImage, target As String, time As DateTime)
        Dim runTemp As String = AppServices.RunTempFolder
        If runTemp Is Nothing OrElse IsDisposed Then Return
        Dim temp As String = DropPayload.NewTempFolder(runTemp)
        Dim holding As Boolean = False
        Try
            If FileOperationBusy() Then
                MessageLabel.Text = "ほかのファイル操作の途中なので、画像を作りませんでした"
                Return
            End If
            _fileOperationRunning = True
            holding = True
            If Not Await CheckShortcutFolderAsync(target, CancellationToken.None) Then Return
            Dim file As String = Await Task.Run(
                Function()
                    Dim name As String = FileNameRules.UniqueFileName(DroppedNames.ImageName(time), Function(candidate) ItemExists(IO.Path.Combine(target, candidate)))
                    If name Is Nothing Then Return Nothing
                    IO.Directory.CreateDirectory(LongPath.ToExtended(temp))
                    Dim path As String = IO.Path.Combine(temp, name)
                    image.SavePng(path)
                    Return path
                End Function)
            If IsDisposed Then Return
            If file Is Nothing Then
                MessageLabel.Text = "同じ名前の画像が多すぎるので、作りませんでした"
                Return
            End If
            _fileOperationRunning = False
            holding = False
            Await CopyFromTempAsync(New List(Of String) From {file}, target, 0)
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
            ' PNG にできない・一時フォルダに書けない
            AppServices.Log.Write(LogLevel.Warning, "受け取った画像を書き出せなかった: " & temp, ex)
            If Not IsDisposed Then MessageLabel.Text = "画像を作れませんでした（" & ex.Message & "）"
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "受け取った画像を作る途中で想定外のエラー: " & target, ex)
            If Not IsDisposed Then MessageLabel.Text = "画像を作れませんでした（ログを確認してください）"
        Finally
            If holding Then _fileOperationRunning = False
            DropPayload.DeleteTempLater(temp, AppServices.Log)
        End Try
    End Sub

    ''' <summary>
    ''' 受け取って一時フォルダ temp に書き出した items を、フォルダ target へコピーする（02 §5.4）。skipped は受け取れなかった項目の数（知らせに足す）。入る先に
    ''' 届かなければ何もせずに知らせる。コピーを終えたら（取り消し・失敗でも）一時フォルダを消す。
    ''' </summary>
    Private Async Sub CopyReceivedItems(items As List(Of String), target As String, temp As String, skipped As Integer)
        Dim holding As Boolean = False
        Try
            If IsDisposed Then Return
            If FileOperationBusy() Then
                MessageLabel.Text = "ほかのファイル操作の途中なので、落とした項目を作りませんでした"
                Return
            End If
            _fileOperationRunning = True
            holding = True
            If Not Await CheckShortcutFolderAsync(target, CancellationToken.None) Then Return
            _fileOperationRunning = False
            holding = False
            Await CopyFromTempAsync(items, target, skipped)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "受け取った項目をコピーする途中で想定外のエラー: " & target, ex)
            If Not IsDisposed Then MessageLabel.Text = "落とした項目を作れませんでした（ログを確認してください）"
        Finally
            If holding Then _fileOperationRunning = False
            DropPayload.DeleteTempLater(temp, AppServices.Log)
        End Try
    End Sub

    ''' <summary>
    ''' 一時フォルダの items を、フォルダ target へ OS のファイル操作でコピーし（同じ名前があれば OS の競合の確かめ）、索引に反映する（02 §5.4）。skipped が
    ''' あれば、終えた知らせに受け取れなかった数を足す。
    ''' </summary>
    Private Async Function CopyFromTempAsync(items As List(Of String), target As String, skipped As Integer) As Task
        Dim done As String = ItemsText(items) & " を作りました"
        If skipped > 0 Then done &= "。" & skipped.ToString("N0", Globalization.CultureInfo.CurrentCulture) & " 個は受け取れませんでした（ログを確認してください）"
        Dim result As FileOperationResult = Await RunFileOperationAsync(
            "コピー", items, ShellFileOperation.FOF_ALLOWUNDO Or ShellFileOperation.FOF_NOCONFIRMMKDIR,
            Sub(operation)
                For Each item As String In items
                    operation.QueueCopy(item, target)
                Next
            End Sub,
            done, "コピーを取り消しました", "作れませんでした",
            created:=items.Select(Function(item) target.TrimEnd("\"c) & "\" & IO.Path.GetFileName(item)))
        If result Is Nothing Then Return
        ReflectInIndex({target})
        If IsDisposed Then Return
        AfterFileOperation(New List(Of String)())
    End Function

    ''' <summary>
    ''' 一覧の上下の端（見出しのすぐ下・下端から 1 行分）へ寄せている間、<see cref="DropScrollInterval"/> ごとに 1 行ずつ送る（02 §5.4。OLE はマウスを
    ''' 止めていても DragOver を呼び続ける）。
    ''' </summary>
    Private Sub ScrollListAtEdge(point As Point)
        If Not ItemList.IsHandleCreated OrElse ItemList.VirtualListSize = 0 Then Return
        Dim now As DateTime = DateTime.UtcNow
        If Math.Abs((now - _dropScrollTime).TotalMilliseconds) < DropScrollInterval Then Return
        Dim top As ListViewItem = ItemList.TopItem
        If top Is Nothing Then Return
        Dim rowHeight As Integer = Math.Max(top.Bounds.Height, 1)
        Dim down As Boolean
        If point.Y >= top.Bounds.Top AndAlso point.Y < top.Bounds.Top + rowHeight Then
            down = False
        ElseIf point.Y < ItemList.ClientSize.Height AndAlso point.Y >= ItemList.ClientSize.Height - rowHeight Then
            down = True
        Else
            Return
        End If
        _dropScrollTime = now
        NativeMethods.ScrollLine(ItemList.Handle, down)
    End Sub

    ''' <summary>一覧で入る先として強調する行を row にする（-1 で外す。前の行と新しい行を描き直す）。</summary>
    Private Sub SetListDropHighlight(row As Integer)
        If row = _dropHighlightRow Then Return
        Dim previous As Integer = _dropHighlightRow
        _dropHighlightRow = row
        If IsDisposed OrElse Not ItemList.IsHandleCreated Then Return
        For Each index As Integer In {previous, row}
            If index >= 0 AndAlso index < ItemList.VirtualListSize Then ItemList.Invalidate(ItemList.GetItemRect(index))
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
        If _dropDescription Is Nothing Then _dropSavedMessage = MessageLabel.Text
        _dropDescription = text
        If MessageLabel.Text <> text Then MessageLabel.Text = text
    End Sub

    ''' <summary>ステータスバーの添え書きを、出す前の知らせに戻す（その間にほかの知らせに変わっていれば、そのまま）。</summary>
    Private Sub RestoreDropMessage()
        If _dropDescription Is Nothing Then Return
        If Not IsDisposed AndAlso MessageLabel.Text = _dropDescription Then MessageLabel.Text = _dropSavedMessage
        _dropDescription = Nothing
        _dropSavedMessage = Nothing
    End Sub

    ''' <summary>落とす所を出た・落とした（強調と添え書きを外し、調べた中身を捨てる）。</summary>
    Private Sub EndDropOver()
        SetListDropHighlight(-1)
        SetBreadcrumbDropHighlight(Nothing)
        RestoreDropMessage()
        _dropPayload = Nothing
    End Sub

End Class
