Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウのファイル操作（02 §5.4、03 §5.1。M3-13〜）。操作は OS 標準の画面（進捗・競合・確かめ）を使い（IFileOperation。自前で実装しない）、
' バックグラウンドの STA スレッドで行う（ShellFileOperation。M3-12）。一覧にフォーカスがあるときのキーだけで動く（03 §5）。XML コメントは ExplorerForm.vb の
' 側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>ファイル操作をしている（終わるまで、次のファイル操作を始めない。進捗ダイアログを重ねないため）。</summary>
    Private _fileOperationRunning As Boolean

    ''' <summary>
    ''' [再起動して更新] で確かめなしに閉じてよいか（02 §11.3 の 7。M4-67）。ファイル操作はバックグラウンドの STA スレッドで動き、プロセスが終わると途中で止まるので、
    ''' 途中なら閉じない（わけを返す。なければ Nothing）。zip の処理（圧縮など。02 §5.6。M4-105）の途中も同じ。
    ''' </summary>
    Friend Function UpdateCloseBlocker() As String
        If _zipJob IsNot Nothing Then Return "zip の処理（圧縮など）の途中のエクスプローラがあります。終わってから、もう一度押してください。"
        If FileOperationBusy() Then Return "ファイル操作（コピー・移動・削除など）の途中のエクスプローラがあります。終わってから、もう一度押してください。"
        Return Nothing
    End Function

    ''' <summary>一覧にフォーカスがあるときのファイル操作のキー（03 §5 の「一覧にフォーカスがあるときだけ」）。当てはまらなければ Nothing。</summary>
    Private Function ListFileOperationKeyAction(keyData As Keys) As MethodInvoker
        If Not ActivePane.List.Focused Then Return Nothing
        ' 候補表示では、Delete は候補から外す。ファイルを変えるキーは効かせず、わけを出す（慣れたキーで、よく使う場所を誤って変えないように。右クリックの
        ' メニューからはできる。02 §3.1。07 §4 の 12・07 §1 の 434。M4-190）
        If ActivePane.ShowingCandidates Then
            Select Case keyData
                Case Keys.Delete
                    Dim pane As ExplorerPane = ActivePane
                    Return Sub() RemoveSelectedCandidates(pane)
                Case Keys.Control Or Keys.D, Keys.Shift Or Keys.Delete, Keys.F2, Keys.Control Or Keys.X
                    Return Sub() MessageLabel.PlainText = CandidateFileKeyNotice
            End Select
        End If
        ' ドライブの一覧では、ドライブそのものを変えるキーは効かせず、わけを出す。貼り付けは、行き先のフォルダがないので断る（行の右クリックの「貼り付け」は
        ' そのドライブ・共有の直下へ貼り付ける。02 §5.7。07 §1 の 459。M4-273）
        If ActivePane.IsShowingDrives Then
            Select Case keyData
                Case Keys.Delete, Keys.Control Or Keys.D, Keys.Shift Or Keys.Delete, Keys.F2, Keys.Control Or Keys.X, Keys.Control Or Keys.C
                    Return Sub() MessageLabel.PlainText = DriveListOperationNotice
                Case Keys.Control Or Keys.V
                    Return Sub() MessageLabel.PlainText = DriveListPasteNotice
            End Select
        End If
        Select Case keyData
            Case Keys.Delete, Keys.Control Or Keys.D
                ' ごみ箱へ移動（確かめを出すかは OS の設定に従う。02 §5.4、05 §3 の Q16。M3-13）
                Return Sub() DeleteSelection(toRecycleBin:=True)
            Case Keys.Shift Or Keys.Delete
                ' 完全に削除（OS の確かめを出す。M3-13a）
                Return Sub() DeleteSelection(toRecycleBin:=False)
            Case Keys.Control Or Keys.C, Keys.Control Or Keys.X
                ' コピー・切り取り（クリップボードに入れる。M3-14）
                Return Sub() CopySelection(cut:=keyData = (Keys.Control Or Keys.X))
            Case Keys.Control Or Keys.V
                ' 貼り付け（表示中のフォルダへ。M3-15）
                Return Sub() PasteFiles()
            Case Keys.F2
                ' 名前の変更（一覧の上で編集する。M3-16）
                Return Sub() BeginRename(ActivePane)
            Case Keys.Alt Or Keys.Enter
                ' プロパティ（OS 標準の画面。M3-22）
                Return Sub() ShowProperties()
        End Select
        Return Nothing
    End Function

    ''' <summary>
    ''' 一覧で選んでいる項目のパス（見出しの行は除く）。表示中のフォルダは含めない（ファイル操作は選んだ項目だけに行う）。未接続のルートの
    ''' 項目は含めない（つながらないので、操作しても止まるだけ。02 §2.7）。検索結果でフォルダとその中の項目を一緒に選んだときは、フォルダだけにする。
    ''' </summary>
    Private Function SelectedItemsForOperation() As List(Of String)
        Dim paths As New List(Of String)()
        ' ドライブの一覧の行は、ファイル操作の対象にしない（ドライブそのものを消したり移したりしない。02 §5.7。M4-270）
        If ActivePane.IsShowingDrives Then Return paths
        For Each index As Integer In ActivePane.List.SelectedIndices
            If ActivePane.IsShowingResults Then
                If index >= ActivePane.ResultRows.Count Then Continue For
                Dim row As SearchResultRow = ActivePane.ResultRows(index)
                If row.Kind <> SearchRowKind.Item OrElse row.Status <> SearchRowStatus.Normal Then Continue For
                paths.Add(row.FullPath)
            ElseIf index < ActivePane.Contents.Entries.Count Then
                paths.Add(IO.Path.Combine(ActivePane.Contents.Path, ActivePane.Contents.Entries(index).Name))
            End If
        Next
        Return FolderPath.RemoveNested(paths)
    End Function

    ''' <summary>
    ''' 選んでいる項目を消す（02 §5.4）。toRecycleBin ならごみ箱へ（確かめを出すかは OS の設定に従う。ごみ箱に入らない項目は、OS が完全に削除する前に
    ''' 確かめる）、そうでなければ完全に削除する（OS の確かめを出す）。終わったら、結果をステータスバーに出し、表示を新しくする（索引への反映は M3-18）。
    ''' </summary>
    Private Async Function DeleteSelectionCore(toRecycleBin As Boolean) As Task
        If FileOperationBusy() OrElse IsDisposed Then Return
        ' 終えた後の直しは、始めたペインに当てる（見えていなければアクティブなペイン。04 §3）
        Dim pane As ExplorerPane = ActivePane
        If Not pane.TabShown Then Return
        ' zip の中の削除は、zip を書き直す（ごみ箱には入らない。いつも確かめる。02 §5.6。M4-111）。検索結果の zip の中の項目は消さない（M4-112）
        If InZipView(ActivePane) Then
            DeleteZipSelection()
            Return
        End If
        If ZipResultsSelected Then
            MessageLabel.PlainText = ZipResultEditNotice
            Return
        End If
        Dim paths As List(Of String) = SelectedItemsForOperation()
        If paths.Count = 0 Then Return
        ' 検索結果で、表示中のフォルダかその祖先を消すなら、先に一覧の監視を外し、消したら親へ移る（02 §4.1。M4-159）
        Dim held As List(Of String) = BeginRelocation(paths)
        Dim result As FileOperationResult = Await RunFileOperationAsync(
            If(toRecycleBin, "ごみ箱へ移動", "完全に削除"), paths, If(toRecycleBin, ShellFileOperation.FOF_ALLOWUNDO, 0UI),
            Sub(operation)
                For Each path As String In paths
                    operation.QueueDelete(path)
                Next
            End Sub,
            ItemsText(paths) & If(toRecycleBin, " をごみ箱へ移しました", " を完全に削除しました"), "削除を取り消しました", "削除できませんでした")
        FollowRelocation(held, paths.Select(Function(path) New KeyValuePair(Of String, String)(path, Nothing)))
        ' 取り消し・失敗でも直す（進捗の途中で取り消した・一部だけ失敗したときは、消えた項目がある）
        If result Is Nothing Then Return
        ReflectInIndex(paths.Select(Function(path) FolderPath.GetParent(path)))
        If Not IsDisposed Then AfterFileOperation(ShownPaneOr(pane), paths)
    End Function

    ''' <summary>削除（想定外の例外は、記録して知らせる。Async Sub の外へ出さない。B-EX-12 (c)。M4-327）。</summary>
    Private Async Sub DeleteSelection(toRecycleBin As Boolean)
        Try
            Await DeleteSelectionCore(toRecycleBin)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "削除 の途中で想定外のエラー", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "削除できませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>
    ''' クリップボードのファイルを、表示中のフォルダへ貼り付ける（02 §5.4。切り取りなら移し、コピーならコピーする。M3-15）。標準エクスプローラと同じく、
    ''' 選んでいる項目によらず表示中のフォルダへ貼り付け、同じフォルダへのコピーは名前を変えて作り、同じフォルダへの移動は何もしない。検索結果・候補の
    ''' 表示には貼り付けない（どこへ貼り付けるかが見えないため）。切り取りを貼り付け終えたら、クリップボードを空にする（もう元の場所にないため）。
    ''' クリップボードにファイルがなく、実体のないもの（メールなど）・画像があれば、そのファイルを作る（M4-157。zip の中へはファイルだけ）。
    ''' </summary>
    Private Sub PasteFiles()
        ' タブを出し直している途中（一覧は空）は、表示中の場所に書かない（M4-184）
        If FileOperationBusy() OrElse IsDisposed OrElse Not ActivePane.TabShown Then Return
        If ActivePane.IsShowingResults Then
            MessageLabel.PlainText = "検索結果には貼り付けられません"
            Return
        End If
        ' zip の中への貼り付けは、zip を書き直す（02 §5.6。M4-111）
        If InZipView(ActivePane) Then
            PasteIntoZip()
            Return
        End If
        ' 貼り付け先は、ふだんのフォルダだけ（絶対パスでない表示には貼り付けない）
        Dim target As String = ActivePane.Contents.Path
        If FolderPath.Normalize(target) Is Nothing Then
            MessageLabel.PlainText = "ここには貼り付けられません"
            Return
        End If
        PasteInto(target, Nothing)
    End Sub

    ''' <summary>
    ''' クリップボードのファイル（なければ実体のないもの・画像）を、フォルダ target へ貼り付ける（<see cref="PasteFiles"/> と、サイドバーのクイックアクセスの
    ''' フォルダの項目への貼り付け。02 §4.1・§5.4。M4-158）。matchPath は、クイックアクセスの項目なら照合用の表記（target は表示用の表記。入れる前に、今も
    ''' 同じ場所を指すかを確かめる）。
    ''' </summary>
    Private Async Sub PasteInto(target As String, matchPath As String)
        ' 終えた後の直しは、始めたペインに当てる（見えていなければアクティブなペイン。04 §3）
        Dim pane As ExplorerPane = ActivePane
        Dim data As IDataObject
        Dim files As ClipboardFiles
        Try
            data = Clipboard.GetDataObject()
            files = FileClipboard.Read(data)
        Catch ex As Runtime.InteropServices.ExternalException
            ' ほかのアプリがクリップボードを開いたまま・入れたアプリが応えない（想定内）
            AppServices.Log.Write(LogLevel.Warning, "クリップボードのファイルを読めなかった", ex)
            MessageLabel.PlainText = "貼り付けられませんでした（クリップボードを読めません）"
            Return
        End Try
        If files Is Nothing Then
            ' ファイルがなければ、実体のないもの・画像を作る（02 §5.4。M4-157）
            PasteReceived(data, target, matchPath)
            Return
        End If
        ' 移すときに外した一覧の監視（移さずに終わったら張り直す）
        Dim held As List(Of String) = Nothing
        Try
            If matchPath IsNot Nothing Then
                ' 確かめている間も、ほかのファイル操作を始めない
                _fileOperationRunning = True
                Try
                    target = Await ResolveDropFolderAsync(target, matchPath)
                Finally
                    _fileOperationRunning = False
                End Try
                If IsDisposed Then Return
            End If
            Dim plan As PastePlan = PastePlan.Create(files.Paths, target, files.Move)
            Select Case plan.Problem
                Case PasteProblem.NoItems
                    MessageLabel.PlainText = "貼り付けるファイルがありません"
                    Return
                Case PasteProblem.AlreadyThere
                    ' 標準エクスプローラと同じく、何もしない
                    MessageLabel.PlainText = "同じフォルダなので移しませんでした"
                    Return
                Case PasteProblem.IntoItself
                    MessageLabel.PlainText = "フォルダをその中には貼り付けられません"
                    Return
            End Select
            Dim sources As New List(Of String)(plan.Sources)
            Dim flags As UInteger = ShellFileOperation.FOF_ALLOWUNDO Or ShellFileOperation.FOF_NOCONFIRMMKDIR Or
                                    If(plan.RenameOnCollision, ShellFileOperation.FOF_RENAMEONCOLLISION, 0UI)
            ' 切り取った表示中のフォルダかその祖先を移すなら、先に一覧の監視を外し、移したら新しい場所へ移る（02 §4.1。M4-159）
            held = If(plan.Move, BeginRelocation(sources), Nothing)
            Dim result As FileOperationResult = Await RunFileOperationAsync(
                If(plan.Move, "移動", "コピー"), sources, flags,
                Sub(operation)
                    For Each source As String In sources
                        If plan.Move Then
                            operation.QueueMove(source, target)
                        Else
                            operation.QueueCopy(source, target)
                        End If
                    Next
                End Sub,
                ItemsText(sources) & If(plan.Move, " を移しました", " を貼り付けました"), "貼り付けを取り消しました", "貼り付けられませんでした",
                created:=sources.Select(Function(source) FolderPath.GetName(source)).Where(Function(name) name IsNot Nothing).Select(Function(name) target.TrimEnd("\"c) & "\" & name))
            FollowRelocation(held, MovedTo(sources, target))
            held = Nothing
            If result Is Nothing Then Return
            ' 貼り付け先と、移したなら元のフォルダ（取り消し・失敗でも、一部は済んでいることがある）
            ReflectInIndex(If(plan.Move, sources.Select(Function(source) FolderPath.GetParent(source)), Enumerable.Empty(Of String)()).Concat({target}))
            If IsDisposed Then Return
            AfterFileOperation(ShownPaneOr(pane), New List(Of String)())
            If plan.Move AndAlso result.Outcome = FileOperationOutcome.Completed Then
                ' 上書きの確かめで飛ばした項目は元の場所に残るので、すべて移ったときだけ空にする（UI スレッドの外で確かめる）
                Dim allMoved As Boolean = Await Task.Run(Function() sources.All(Function(source) Not ItemExists(source)))
                If Not allMoved OrElse IsDisposed Then Return
                Try
                    FileClipboard.ClearIfSame(files)
                Catch ex As Runtime.InteropServices.ExternalException
                    ' 空にできなくても、貼り付けは済んでいる（もう一度貼り付けると、見つからないと出るだけ）
                    AppServices.Log.Write(LogLevel.Warning, "切り取りを貼り付けた後に、クリップボードを空にできなかった", ex)
                End Try
            End If
        Catch ex As Exception
            ' 想定外（想定内の失敗は RunFileOperationAsync が知らせる。場所の確かめ・計画・残りの確かめの途中）。記録して知らせる（Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "貼り付けの途中で想定外のエラー: " & target, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "貼り付けられませんでした（ログを確認してください）"
        Finally
            EndRelocation(held, rewatch:=True)
        End Try
    End Sub

    ''' <summary>一覧の上で名前を編集している項目（M3-16）。</summary>
    Private NotInheritable Class RenameTarget

        ''' <summary>zipFolder・catalog は、zip の中の項目なら、項目のある zip の中のフォルダと、その目録（M4-111）。</summary>
        Friend Sub New(path As String, isFolder As Boolean, index As Integer, Optional zipFolder As ArchivePath = Nothing, Optional catalog As ZipCatalog = Nothing,
                       Optional isNewZipItem As Boolean = False)
            Me.Path = path
            Me.IsFolder = isFolder
            Me.Index = index
            Me.Name = IO.Path.GetFileName(path)
            Me.ZipFolder = zipFolder
            Me.Catalog = catalog
            Me.IsNewZipItem = isNewZipItem
        End Sub

        Friend ReadOnly Property Path As String
        Friend ReadOnly Property IsFolder As Boolean

        ''' <summary>zip の中の項目なら、項目のある zip の中のフォルダ（ふだんの項目なら Nothing。M4-111）。</summary>
        Friend ReadOnly Property ZipFolder As ArchivePath

        ''' <summary>zip の中の項目なら、編集を始めたときの zip の目録（同じ名前の確かめと、書き直す前の指紋に使う）。</summary>
        Friend ReadOnly Property Catalog As ZipCatalog

        ''' <summary>zip の中に作る、まだ zip にない仮の項目（名前が決まったら作る。02 §5.6。M4-111）。</summary>
        Friend ReadOnly Property IsNewZipItem As Boolean

        ''' <summary>一覧の行の番号。</summary>
        Friend ReadOnly Property Index As Integer

        ''' <summary>今の名前（編集の窓に出る文字と同じ）。</summary>
        Friend ReadOnly Property Name As String

    End Class

    ''' <summary>一覧の上で名前を編集している項目（編集していなければ Nothing。その間は、フォルダを読み直さない）。</summary>
    Private _renaming As RenameTarget

    ''' <summary>このウィンドウの一覧の上で名前を編集しているか（編集の窓があるときだけ。編集の印が残っていても、窓がなければ編集していない）。</summary>
    Private Function IsRenaming() As Boolean
        If _renaming Is Nothing OrElse _renamePane Is Nothing Then Return False
        Dim list As ListView = _renamePane.List
        Return list.IsHandleCreated AndAlso NativeMethods.GetListViewEditControl(list.Handle) <> IntPtr.Zero
    End Function

    ''' <summary>名前を編集しているペイン（編集している間はアクティブなペインを替えないので、ふだんはアクティブなペイン。M4-173）。</summary>
    Private _renamePane As ExplorerPane

    ''' <summary>名前を変えている項目（確定してから変え終えるまで。M4-102）。</summary>
    Private NotInheritable Class PendingRename

        Friend Sub New(oldPath As String, newName As String)
            Me.OldPath = oldPath
            Me.NewName = newName
        End Sub

        ''' <summary>元のパス。</summary>
        Friend ReadOnly Property OldPath As String

        ''' <summary>整えた新しい名前（一覧に出す名前）。</summary>
        Friend ReadOnly Property NewName As String

    End Class

    ''' <summary>
    ''' 名前を変えている項目（なければ Nothing）。確定してから変え終える（変えられなかった・やめた）までの間、一覧を読み直しても、この項目は新しい名前で
    ''' 出す（02 §5.4、07 §1 の 343。M4-102）。その間は、ファイル操作をしている間と同じに扱う（<see cref="FileOperationBusy"/>）。
    ''' </summary>
    Private _pendingRename As PendingRename

    ''' <summary>ファイル操作をしている・名前を変えている（確定してから変え終えるまで）か。この間は、次のファイル操作・名前の変更を始めない。</summary>
    Private Function FileOperationBusy() As Boolean
        Return _fileOperationRunning OrElse _pendingRename IsNot Nothing
    End Function

    ''' <summary>ファイル操作の途中で閉じようとして、終わるのを待っている（B-EX-09。M4-326）。</summary>
    Private _closingAfterFileOperation As Boolean

    ''' <summary>
    ''' コピー・移動・削除などの途中で閉じるとき: プロセスが終わると操作が途中で切れるので、閉じるのをやめて「終わってから閉じます」と出し、終えたら閉じ直す。
    ''' OS のシャットダウン・ログオフは止めない。zip の処理・ショートカットの作成は、それぞれの処理が受ける（閉じる前に取り消す）のでここでは扱わない。
    ''' </summary>
    Private Sub ExplorerForm_FileOperationFormClosing(sender As Object, e As FormClosingEventArgs) Handles MyBase.FormClosing
        If e.Cancel OrElse Not _fileOperationRunning OrElse _zipJob IsNot Nothing OrElse _shortcutCancellation IsNot Nothing Then Return
        If e.CloseReason = CloseReason.WindowsShutDown Then Return
        e.Cancel = True
        MessageLabel.PlainText = "ファイル操作が終わってから閉じます"
        AppServices.Log.Write(LogLevel.Info, "ファイル操作の途中で閉じようとしたので、終わってから閉じる")
        If _closingAfterFileOperation Then Return
        _closingAfterFileOperation = True
        CloseWhenFileOperationEnds()
    End Sub

    ''' <summary>ファイル操作が終わるのを待って、閉じ直す（閉じるのをやめている間だけ。UI スレッドで動く）。</summary>
    Private Async Sub CloseWhenFileOperationEnds()
        Try
            While Not IsDisposed AndAlso _fileOperationRunning
                Await Task.Delay(300)
            End While
            _closingAfterFileOperation = False
            If Not IsDisposed Then Close()
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            _closingAfterFileOperation = False
            AppServices.Log.Write(LogLevel.Error, "ファイル操作の終わりを待って閉じる途中で想定外のエラー", ex)
        End Try
    End Sub

    ''' <summary>path の項目の名前を変えているなら、一覧に出す新しい名前（そうでなければ Nothing）。</summary>
    Private Function PendingNameFor(path As String) As String
        Dim pending As PendingRename = _pendingRename
        If pending Is Nothing OrElse Not String.Equals(path, pending.OldPath, StringComparison.OrdinalIgnoreCase) Then Return Nothing
        Return pending.NewName
    End Function

    ''' <summary>名前を変え終えた（変えられなかった・やめた）。shown が今の印なら外し、一覧を描き直す（元の名前に戻す・差し替えた項目を出す）。</summary>
    Private Sub EndPendingRename(shown As PendingRename)
        If shown Is Nothing OrElse _pendingRename IsNot shown Then Return
        _pendingRename = Nothing
        If IsDisposed Then Return
        ' 新しい名前は、同じフォルダを出しているどのペインにも出している
        For Each pane As ExplorerPane In VisiblePanes
            pane.List.Invalidate()
        Next
    End Sub

    ''' <summary>
    ''' 名前を変え終えた項目を、フォルダ表示の一覧で新しい名前の項目に差し替える（位置はそのまま。読み直すまでの開く・プレビュー・コピー・名前の変更が、
    ''' もうない元のパスに当たらないように。アイコン・種類と並びは、変更の監視による読み直しで直す。02 §5.4。M4-102）。
    ''' </summary>
    Private Sub ReplaceRenamedEntry(pane As ExplorerPane, oldPath As String, newName As String)
        If pane.IsShowingResults OrElse pane.Contents Is Nothing Then Return
        Dim oldName As String = IO.Path.GetFileName(oldPath)
        If Not String.Equals(IO.Path.Combine(pane.Contents.Path, oldName), oldPath, StringComparison.OrdinalIgnoreCase) Then Return
        ' 変えている間に読み直して、もう新しい名前になっていれば何もしない
        Dim renamed As FolderContents = pane.Contents.WithRenamed(oldName, newName)
        If renamed Is Nothing Then Return
        ' 並べ替えの途中なら、差し替えた中身で並べ替え直す（途中の並べ替えは、中身が替わったので結果を捨てる。利用者が並べ替えを選んだので、並びは今直す）
        Dim sorting As Boolean = pane.SortingContents IsNot Nothing AndAlso pane.SortingContents Is pane.Contents
        pane.Contents = renamed
        pane.List.Invalidate()
        ScheduleSelectionUpdate()
        If sorting Then ResortCurrent(pane)
    End Sub

    ''' <summary>名前を変えた・作った項目を、読み直しの後で選ぶ期限（秒。変更の監視の読み直しは、ふつう 1 秒ほどで来る）。</summary>
    Private Const SelectAfterReloadSeconds As Integer = 10

    ''' <summary>読み直しの後で選ぶ項目（名前を変えた・作った項目。M3-16・M3-17。作ったショートカットは複数。M4-113）。</summary>
    Private NotInheritable Class ReloadSelection

        Friend Sub New(folder As String, name As String, rename As Boolean)
            Me.New(folder, New List(Of String) From {name}, rename)
        End Sub

        ''' <summary>names は選ぶ項目の名前（1 つ以上。すべて選び、フォーカスは最初の項目）。rename は 1 つのときだけ効く。</summary>
        Friend Sub New(folder As String, names As IList(Of String), rename As Boolean)
            If names Is Nothing OrElse names.Count = 0 Then Throw New ArgumentException("選ぶ項目がありません。", NameOf(names))
            Me.Folder = folder
            Me.Names = New List(Of String)(names).AsReadOnly()
            Me.Rename = rename AndAlso names.Count = 1
            Me.Expires = DateTime.UtcNow.AddSeconds(SelectAfterReloadSeconds)
        End Sub

        Friend ReadOnly Property Folder As String

        ''' <summary>選ぶ項目の名前（最初の 1 つ。フォーカスを置く項目）。</summary>
        Friend ReadOnly Property Name As String
            Get
                Return Names(0)
            End Get
        End Property

        ''' <summary>選ぶ項目の名前（すべて）。</summary>
        Friend ReadOnly Property Names As IReadOnlyList(Of String)

        ''' <summary>選んだら、続けて名前を編集する（新しいフォルダ）。</summary>
        Friend ReadOnly Property Rename As Boolean

        ''' <summary>これを過ぎたら捨てる（一覧に出ない名前のまま残って、後の読み直しで利用者の選択を奪わないように）。</summary>
        Friend ReadOnly Property Expires As DateTime

    End Class

    ''' <summary>
    ''' 読み直した path に、名前を変えた・作った項目があれば選ぶ（同じフォルダの読み直しの後に呼ぶ。新しいフォルダなら、続けて名前を編集する）。変える前に
    ''' 始めた読み直しなら、まだないので次の読み直しで選ぶ。
    ''' </summary>
    Private Sub ApplyReloadSelection(pane As ExplorerPane, path As String)
        Dim pending As ReloadSelection = pane.SelectAfterReload
        If pending Is Nothing Then Return
        If DateTime.UtcNow > pending.Expires Then
            pane.SelectAfterReload = Nothing
            Return
        End If
        If Not String.Equals(path, pending.Folder, StringComparison.OrdinalIgnoreCase) OrElse Not pane.SelectEntries(pending.Names) Then Return
        pane.SelectAfterReload = Nothing
        If pending.Rename Then
            ' 待つ間に、ほかのフォルダへ移った・ほかの項目を選んだなら始めない
            BeginInvoke(New MethodInvoker(
                Sub()
                    If String.Equals(pane.Contents.Path, pending.Folder, StringComparison.OrdinalIgnoreCase) AndAlso
                       String.Equals(pane.FocusedEntryName(), pending.Name, StringComparison.OrdinalIgnoreCase) Then BeginRename(pane)
                End Sub))
        End If
    End Sub

    ''' <summary>新しいフォルダの名前（Windows の日本語の標準エクスプローラと同じ。同じ名前があれば「 (2)」…を付ける）。</summary>
    Private Const NewFolderName As String = "新しいフォルダー"

    ''' <summary>新しいテキスト ドキュメントの名前（標準エクスプローラと同じ。同じ名前があれば、拡張子の前に「 (2)」…を付ける。M4-71）。</summary>
    Private Const NewTextName As String = "新しいテキスト ドキュメント.txt"

    ''' <summary>新しい Markdown の名前（テキストに合わせた。07 §1 の 314。M4-71）。</summary>
    Private Const NewMarkdownName As String = "新しい Markdown ドキュメント.md"

    ''' <summary>新しく作る項目の種類（右クリックの「新規作成」。02 §5.5。M4-71）。</summary>
    Private Enum NewItemKind
        Folder
        TextDocument
        MarkdownDocument
    End Enum

    ''' <summary>表示中のフォルダに新しいフォルダを作り、選んで名前の編集を始める（Ctrl+Shift+N。02 §5.4。M3-17）。</summary>
    Private Sub CreateNewFolder()
        CreateNewItem(NewItemKind.Folder)
    End Sub

    ''' <summary>
    ''' 表示中のフォルダに、新しいフォルダ・空のファイル（テキスト・Markdown）を作り、選んで名前の編集を始める（Ctrl+Shift+N と、空いた所の右クリックの
    ''' 「新規作成」。02 §5.4・§5.5、標準エクスプローラと同じ。M3-17・M4-71）。検索結果・候補の表示では作らない（どこに作るかが見えないため）。名前は、
    ''' 同じ名前の項目（隠しも）を UI スレッドの外で確かめて決める（ファイルは拡張子の前に「 (2)」…を付ける）。確かめている間にほかのフォルダへ移った・
    ''' ほかのファイル操作を始めたなら作らない。
    ''' </summary>
    Private Async Function CreateNewItemCore(kind As NewItemKind) As Task
        Dim isFolder As Boolean = kind = NewItemKind.Folder
        Dim label As String = If(isFolder, "新しいフォルダ", "新しいファイル")
        If FileOperationBusy() OrElse IsDisposed Then Return
        ' 作るのは、始めたペインの表示中のフォルダ（作り終えた後の直しも、そのペインに当てる。04 §3）
        Dim pane As ExplorerPane = ActivePane
        ' タブを出し直している途中（一覧は空）は、表示中の場所に書かない（M4-184）
        If Not pane.TabShown Then Return
        If pane.IsShowingResults Then
            MessageLabel.PlainText = "検索結果では、" & label & "を作れません"
            Return
        End If
        ' ドライブの一覧には、作るフォルダがない（02 §5.7。M4-273）
        If pane.IsShowingDrives Then
            MessageLabel.PlainText = DriveListOperationNotice
            Return
        End If
        ' zip の中の新規作成は、仮の項目で名前を決めてから zip を書き直す（02 §5.6。M4-111）
        If InZipView(pane) Then
            CreateZipItem(kind)
            Return
        End If
        Dim folder As String = pane.Contents.Path
        If FolderPath.Normalize(folder) Is Nothing Then
            MessageLabel.PlainText = "ここには" & label & "を作れません"
            Return
        End If
        Dim baseName As String = If(isFolder, NewFolderName, If(kind = NewItemKind.TextDocument, NewTextName, NewMarkdownName))
        ' 名前と、OS の長いパスの設定（作れないと決めつけてよいか）を、UI スレッドの外で確かめる
        Dim longPathsEnabled As Boolean = False
        Dim name As String = Await Task.Run(
            Function()
                longPathsEnabled = LongPathSetting.IsEnabled()
                Dim exists As Func(Of String, Boolean) = Function(candidate) ItemExists(IO.Path.Combine(folder, candidate))
                Return If(isFolder, FileNameRules.UniqueName(baseName, exists), FileNameRules.UniqueFileName(baseName, exists))
            End Function)
        ' 確かめている間に、ほかのフォルダへ移った（ペインを隠した・タブを替えたときも）・ほかのファイル操作を始めたなら作らない
        If IsDisposed OrElse FileOperationBusy() OrElse Not VisiblePanes.Contains(pane) OrElse pane.IsShowingResults OrElse
           Not String.Equals(pane.Contents.Path, folder, StringComparison.OrdinalIgnoreCase) Then Return
        If name Is Nothing Then
            MessageLabel.PlainText = label & "の名前を決められませんでした"
            Return
        End If
        ' OS が作れない長さなら、OS の画面（キャンセルだけ）を出さずに知らせて中止する（01 §7.3。OS の長いパスの設定が有効なら、OS に任せる。M3-29a）
        Dim newPath As String = IO.Path.Combine(folder, name)
        Dim tooLong As Boolean = If(isFolder, ShellPathLimit.IsTooLongForNewFolder(newPath, longPathsEnabled), ShellPathLimit.IsTooLongForNewFile(newPath, longPathsEnabled))
        If tooLong Then
            AppServices.Log.Write(LogLevel.Info, "パスが長すぎるので、" & label & "を作らなかった: " & newPath)
            MessageLabel.PlainText = label & "を作れません（" & If(isFolder, ShellPathLimit.DescribeNewFolder(newPath), ShellPathLimit.DescribeNewFile(newPath)) & "）"
            Return
        End If
        Dim result As FileOperationResult = Await RunFileOperationAsync(
            label, New List(Of String) From {newPath}, ShellFileOperation.FOF_ALLOWUNDO,
            Sub(operation)
                If isFolder Then
                    operation.QueueNewFolder(folder, name)
                Else
                    operation.QueueNewFile(folder, name)
                End If
            End Sub,
            If(isFolder, "フォルダ「", "ファイル「") & name & "」を作りました", label & "を作るのを取り消しました", label & "を作れませんでした")
        If result Is Nothing OrElse result.Outcome <> FileOperationOutcome.Completed Then Return
        ReflectInIndex({folder})
        If IsDisposed OrElse Not VisiblePanes.Contains(pane) OrElse pane.IsShowingResults OrElse
           Not String.Equals(pane.Contents.Path, folder, StringComparison.OrdinalIgnoreCase) Then Return
        ' 読み直して選び、続けて名前を編集する（監視していても、知らせを待たずに読み直す）。作っている間にほかのペインをアクティブにしたなら、選ぶだけ
        ' （フォーカスと名前の編集はアクティブなペインのもの。04 §3）
        Dim active As Boolean = pane Is ActivePane
        pane.SelectAfterReload = New ReloadSelection(folder, name, rename:=active)
        If active Then pane.List.Focus()
        LoadFolder(pane, New FolderLoad(folder) With {.Refresh = True})
    End Function

    ''' <summary>新規作成（想定外の例外は、記録して知らせる。Async Sub の外へ出さない。B-EX-12 (c)。M4-327）。</summary>
    Private Async Sub CreateNewItem(kind As NewItemKind)
        Try
            Await CreateNewItemCore(kind)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "新規作成 の途中で想定外のエラー", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "新規作成できませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>一覧の行 index の項目のパス（見出しの行・範囲の外なら Nothing）。</summary>
    Private Function ItemPathAt(pane As ExplorerPane, index As Integer) As String
        If index < 0 Then Return Nothing
        If pane.IsShowingResults Then
            If index >= pane.ResultRows.Count OrElse pane.ResultRows(index).Kind <> SearchRowKind.Item Then Return Nothing
            Return pane.ResultRows(index).FullPath
        End If
        If index >= pane.Contents.Entries.Count Then Return Nothing
        Return IO.Path.Combine(pane.Contents.Path, pane.Contents.Entries(index).Name)
    End Function

    ''' <summary>項目（ファイルかフォルダ）があるか。長いパスでも確かめられるように <c>\\?\</c> を付けて調べる（04 §4.3）。UI スレッドの外で呼ぶ。</summary>
    Private Shared Function ItemExists(path As String) As Boolean
        Dim extended As String
        Try
            extended = LongPath.ToExtended(path)
        Catch ex As ArgumentException
            ' 絶対パスでない（来ないはず）。記録して、あるものとして扱う（消えたとみなして行を消す・クリップボードを空にする・同じ名前で作る、をしない）
            AppServices.Log.Write(LogLevel.Warning, "項目の有無を確かめられなかった: " & path, ex)
            Return True
        End Try
        Return IO.File.Exists(extended) OrElse IO.Directory.Exists(extended)
    End Function

    ''' <summary>
    ''' フォーカスのある項目（選んでいる項目の中の。なければ選んでいる最初の項目）の名前を、一覧の上で編集し始める（F2・右クリックの「名前の変更」・
    ''' 新規作成の後と、選んでいる項目の名前のクリック〔M4-103〕。02 §5.4。M3-16）。複数を選んでいても、1 つだけを変える。一覧の標準のクリックの待ちでは
    ''' 始めない（編集を通すのは、ここで始めた編集だけ）。ドライブの直下・共有・見出しの行・未接続のルートの行は変えない。
    ''' </summary>
    Private Sub BeginRename(pane As ExplorerPane)
        If FileOperationBusy() OrElse IsRenaming() OrElse IsDisposed OrElse Not pane.TabShown Then Return
        Dim index As Integer = pane.FocusedSelectedIndex()
        ' 検索結果の zip の中の項目は、名前を変えない（M4-112。名前のクリックは RenameCandidateAt で始めない）
        If pane.IsShowingResults AndAlso index >= 0 AndAlso index < pane.ResultRows.Count AndAlso IsZipResultRow(pane, pane.ResultRows(index)) Then
            MessageLabel.PlainText = ZipResultEditNotice
            Return
        End If
        Dim isFolder As Boolean
        Dim path As String = RenameCandidateAt(pane, index, isFolder)
        If path Is Nothing Then Return
        If InZipView(pane) Then
            ' zip の中では、項目のある場所と目録を覚える（変えるときに zip を書き直す。M4-111）。目録を読めていなければ変えない
            If pane.ArchiveCatalog Is Nothing Then Return
            StartRename(pane, New RenameTarget(path, isFolder, index, pane.Archive, pane.ArchiveCatalog))
        Else
            StartRename(pane, New RenameTarget(path, isFolder, index))
        End If
    End Sub

    ''' <summary>target の行の名前を、一覧の上で編集し始める（始められなければ False）。</summary>
    Private Function StartRename(pane As ExplorerPane, target As RenameTarget) As Boolean
        _renaming = target
        _renamePane = pane
        pane.List.LabelEdit = True
        pane.List.EnsureVisible(target.Index)
        pane.List.Items(target.Index).BeginEdit()
        If NativeMethods.GetListViewEditControl(pane.List.Handle) = IntPtr.Zero Then
            ' 始められなかった。元に戻す
            _renaming = Nothing
            pane.List.LabelEdit = False
            Return False
        End If
        Return True
    End Function

    ''' <summary>
    ''' 一覧の行 index の項目の名前を変えられるなら、そのパス（isFolder にフォルダか）。変えられない行（範囲の外・検索結果の見出し・未接続の行・検索結果の
    ''' zip の中の項目〔M4-112〕・ドライブの直下・共有）は Nothing（F2 と右クリックの「名前の変更」。M3-16・M4-70）。
    ''' </summary>
    Private Function RenameCandidateAt(pane As ExplorerPane, index As Integer, ByRef isFolder As Boolean) As String
        isFolder = False
        If index < 0 Then Return Nothing
        Dim path As String
        If pane.IsShowingResults Then
            If index >= pane.ResultRows.Count Then Return Nothing
            Dim row As SearchResultRow = pane.ResultRows(index)
            If row.Kind <> SearchRowKind.Item OrElse row.Status <> SearchRowStatus.Normal OrElse IsZipResultRow(pane, row) Then Return Nothing
            path = row.FullPath
            isFolder = row.IsFolder
        Else
            If pane.Contents Is Nothing OrElse index >= pane.Contents.Entries.Count Then Return Nothing
            Dim entry As FileEntry = pane.Contents.Entries(index)
            path = IO.Path.Combine(pane.Contents.Path, entry.Name)
            isFolder = entry.IsDirectory
        End If
        If FolderPath.GetParent(path) Is Nothing Then Return Nothing
        Return path
    End Function

    ''' <summary>F2 で始めた編集だけを通す。名前は、拡張子の前までを選んだ状態にする（標準エクスプローラと同じ。02 §5.4）。</summary>
    Private Sub ItemList_BeforeLabelEdit(sender As Object, e As LabelEditEventArgs) Handles ItemList1.BeforeLabelEdit, ItemList2.BeforeLabelEdit, ItemList3.BeforeLabelEdit
        ' 編集を始めた一覧のペインで確かめる（M4-173）
        Dim pane As ExplorerPane = PaneOf(sender)
        BeforeListLabelEdit(pane, e)
    End Sub

    Private Sub BeforeListLabelEdit(pane As ExplorerPane, e As LabelEditEventArgs)
        Dim list As ListView = pane.List
        Dim target As RenameTarget = _renaming
        If target IsNot Nothing AndAlso _renamePane IsNot pane Then target = Nothing
        If target Is Nothing OrElse e.Item <> target.Index OrElse Not String.Equals(ItemPathAt(pane, e.Item), target.Path, StringComparison.OrdinalIgnoreCase) Then
            ' F2 で始めたものでない（編集の印が残っていて、一覧の中身が替わっていたときも。見えている項目と違うものの名前を変えない）
            e.CancelEdit = True
            If target IsNot Nothing Then
                _renaming = Nothing
                BeginInvoke(New MethodInvoker(Sub() If _renaming Is Nothing Then list.LabelEdit = False))
            End If
            Return
        End If
        ' 一覧が全体を選んだ後で選び直す
        Dim length As Integer = FileNameRules.StemLength(target.Name, target.IsFolder)
        BeginInvoke(New MethodInvoker(
            Sub()
                If _renaming Is target Then NativeMethods.SelectListViewEditText(list.Handle, length)
            End Sub))
    End Sub

    ''' <summary>
    ''' 名前の編集を終えた（Enter・ほかへ移った。Esc なら e.Label が Nothing）。整えた名前が、その場で判定できる確かめ（空・使えない文字・Windows が使う
    ''' 名前・長すぎる名前）を通れば、変え終えるのを待たずに一覧のその行に出す（02 §5.4。M4-102。一覧が編集の窓を閉じて行を描き直すときには、もう新しい
    ''' 名前が出る）。編集の通知の中では一覧の形を変えないので、名前を変えるのは通知の後。
    ''' </summary>
    Private Sub ItemList_AfterLabelEdit(sender As Object, e As LabelEditEventArgs) Handles ItemList1.AfterLabelEdit, ItemList2.AfterLabelEdit, ItemList3.AfterLabelEdit
        ' 編集したペイン（確定した後の処理は、このペインに当てる。終えた直後に、フォーカスが移ったほかのペインがアクティブになることがある。04 §3。M4-173）
        Dim pane As ExplorerPane = PaneOf(sender)
        Dim list As ListView = pane.List
        Dim target As RenameTarget = _renaming
        _renaming = Nothing
        e.CancelEdit = True
        Dim label As String = e.Label
        Dim shown As PendingRename = Nothing
        If target IsNot Nothing AndAlso target.IsNewZipItem Then
            ' zip の中に作る仮の項目は、Esc でも初めの名前で作る。決めた名前（確かめを通らなければ初めの名前）をすぐ出す（02 §5.6。M4-111）
            If Not FileOperationBusy() Then
                Dim chosen As String = If(label Is Nothing, target.Name, FileNameRules.Clean(label))
                shown = New PendingRename(target.Path, If(FileNameRules.Check(chosen) = FileNameProblem.None, chosen, target.Name))
                _pendingRename = shown
            End If
            BeginInvoke(New MethodInvoker(
                Sub()
                    If _renaming Is Nothing Then list.LabelEdit = False
                    CommitNewZipItem(pane, target, label, shown)
                End Sub))
            Return
        End If
        If target IsNot Nothing AndAlso label IsNot Nothing AndAlso Not FileOperationBusy() Then
            Dim newName As String = FileNameRules.Clean(label)
            If Not String.Equals(newName, target.Name, StringComparison.Ordinal) AndAlso FileNameRules.Check(newName) = FileNameProblem.None Then
                shown = New PendingRename(target.Path, newName)
                _pendingRename = shown
            End If
        End If
        BeginInvoke(New MethodInvoker(
            Sub()
                ' すぐに次の F2 で編集を始めていたら、その編集のために残す
                If _renaming Is Nothing Then list.LabelEdit = False
                If target IsNot Nothing AndAlso label IsNot Nothing Then
                    CommitRename(pane, target, label, shown)
                Else
                    EndPendingRename(shown)
                End If
            End Sub))
    End Sub

    ''' <summary>
    ''' 編集を終えた名前で、項目の名前を変える（M3-16）。整えた名前が元と同じなら何もしない。付けられない名前・同じ名前の項目があるときは、変えずに知らせる
    ''' （OS の上書きの確かめを出さない）。ファイルの拡張子が替わるときは確かめる（標準エクスプローラと同じ）。変えたら、フォルダ表示では項目を新しい名前の
    ''' 項目に差し替えて、読み直しの後に選び、検索結果ではその行（フォルダなら配下の行も）を新しいパスに付け替える。shown は、一覧に新しい名前を出している
    ''' 印（<see cref="ItemList_AfterLabelEdit"/> で付けた。出していなければ Nothing）で、終えたら（変えられなかった・やめたときも）外す（M4-102）。
    ''' 一覧を直すのは、名前を編集したペイン pane（確定した後に、ほかのペインがアクティブになっていても。04 §3。M4-173）。
    ''' </summary>
    Private Async Sub CommitRename(pane As ExplorerPane, target As RenameTarget, label As String, shown As PendingRename)
        Try
            If IsDisposed Then Return
            Dim newName As String = FileNameRules.Clean(label)
            If String.Equals(newName, target.Name, StringComparison.Ordinal) Then Return
            Dim problem As String = FileNameProblemText(newName)
            If problem IsNot Nothing Then
                MessageLabel.PlainText = problem
                Return
            End If
            If shown Is Nothing OrElse _fileOperationRunning Then
                ' 確定したときに、ほかのファイル操作・名前の変更をしていた（印を付けられなかった）
                MessageLabel.PlainText = "ほかのファイル操作の途中なので、名前を変えませんでした"
                Return
            End If
            If FileNameRules.ExtensionChanges(target.Name, newName, target.IsFolder) AndAlso
               MessageBox.Show(Me, "拡張子を変えると、ファイルが使えなくなることがあります。" & vbCrLf & "名前を「" & newName & "」に変えますか?", "名前の変更",
                               MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return
            If target.ZipFolder IsNot Nothing Then
                ' zip の中の項目は、zip を書き直して変える（M4-111）
                Await CommitZipRenameAsync(pane, target, newName)
                Return
            End If
            Dim parent As String = FolderPath.GetParent(target.Path)
            Dim newPath As String = IO.Path.Combine(parent, newName)
            ' 同じ名前の項目があれば変えない（大文字小文字だけを変えるときは自分なので見ない。UI スレッドの外で確かめる）
            If Not String.Equals(newName, target.Name, StringComparison.OrdinalIgnoreCase) Then
                Dim exists As Boolean = Await Task.Run(Function() ItemExists(newPath))
                If IsDisposed OrElse _fileOperationRunning Then Return
                If exists Then
                    MessageLabel.PlainText = "「" & newName & "」がもうあるので、名前を変えませんでした"
                    Return
                End If
            End If
            ' 検索結果で、表示中のフォルダかその祖先の名前を変えるなら、先に一覧の監視を外し、変えたら新しい名前の場所へ移る（02 §4.1。M4-159）
            Dim held As List(Of String) = BeginRelocation({target.Path})
            Dim result As FileOperationResult = Await RunFileOperationAsync(
                "名前の変更", New List(Of String) From {target.Path}, ShellFileOperation.FOF_ALLOWUNDO,
                Sub(operation) operation.QueueRename(target.Path, newName),
                "名前を「" & newName & "」に変えました", "名前の変更を取り消しました", "名前を変えられませんでした", created:={newPath})
            FollowRelocation(held, {New KeyValuePair(Of String, String)(target.Path, newPath)})
            If result Is Nothing Then Return
            If result.Outcome = FileOperationOutcome.Completed Then ReflectInIndex(Enumerable.Empty(Of String)(), {New KeyValuePair(Of String, String)(target.Path, newPath)})
            If IsDisposed Then Return
            Dim applied As ExplorerPane = ShownPaneOr(pane)
            If applied.IsShowingResults Then
                ' 取り消し・失敗なら、元の項目が残っているので行はそのまま
                If result.Outcome = FileOperationOutcome.Completed Then RelocateResultRows(applied, target.Path, newPath)
            Else
                If result.Outcome = FileOperationOutcome.Completed Then
                    applied.SelectAfterReload = New ReloadSelection(parent, newName, rename:=False)
                    ReplaceRenamedEntry(applied, target.Path, newName)
                End If
                AfterFileOperation(applied, New List(Of String)())
            End If
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない。B-EX-12 (c)）
            AppServices.Log.Write(LogLevel.Error, "名前の変更の途中で想定外のエラー", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "名前を変えられませんでした（ログを確認してください）"
        Finally
            EndPendingRename(shown)
        End Try
    End Sub

    ''' <summary>
    ''' 整えた名前 newName を付けられないときの知らせ（空・使えない文字・Windows が使う名前・長すぎる名前。付けられれば Nothing）。一覧とツリーの名前の変更
    ''' （M3-16・M4-159）。
    ''' </summary>
    Private Shared Function FileNameProblemText(newName As String) As String
        Select Case FileNameRules.Check(newName)
            Case FileNameProblem.Empty
                Return "名前が空なので、変えませんでした"
            Case FileNameProblem.InvalidCharacters
                Return "名前に次の文字は使えません: " & FileNameRules.InvalidCharactersText
            Case FileNameProblem.Reserved
                Return "「" & newName & "」は Windows が使う名前なので、付けられません"
            Case FileNameProblem.TooLong
                Return "名前が長すぎます（" & FileNameRules.MaxLength.ToString(Globalization.CultureInfo.InvariantCulture) & " 文字まで）"
        End Select
        Return Nothing
    End Function

    ''' <summary>出している検索結果の、oldPath の行（フォルダなら配下の行も）を newPath に付け替える（行の数と並びは変えないので、選択はそのまま）。</summary>
    Private Sub RelocateResultRows(pane As ExplorerPane, oldPath As String, newPath As String)
        If Not pane.IsShowingResults Then Return
        Dim moved As List(Of SearchResultRow) = SearchResultRows.Relocate(pane.ResultRows, oldPath, newPath)
        If moved Is Nothing Then Return
        ' 行は新しい一覧にする（履歴に残した表示は変えない）
        pane.ResultRows = moved
        pane.List.Invalidate()
        ScheduleSelectionUpdate()
    End Sub

    ''' <summary>
    ''' ファイル操作を行い（name はログ・進捗の呼び名）、結果をステータスバーに出す（終えた: done、取り消した: canceled、失敗: 「failed（理由）」）。
    ''' 始められなかったとき（項目が見つからない・アクセスできないなど）も失敗として出し、Nothing を返す。行っている間は、次のファイル操作を始めない。
    ''' 失敗が長いパスのため（paths と、操作で作られるパス created に長いパスがあり、HRESULT がパスの誤りなど）なら、理由にその旨を出す（01 §7.3。M3-29a）。
    ''' </summary>
    Private Async Function RunFileOperationAsync(name As String, paths As List(Of String), flags As UInteger, build As Action(Of ShellFileOperation),
                                                 done As String, canceled As String, failed As String,
                                                 Optional created As IEnumerable(Of String) = Nothing) As Task(Of FileOperationResult)
        Dim label As String = name & "（" & paths.Count.ToString(Globalization.CultureInfo.InvariantCulture) & " 件）"
        Dim involved As List(Of String) = paths.Concat(If(created, Enumerable.Empty(Of String)())).ToList()
        _fileOperationRunning = True
        Try
            Dim result As FileOperationResult = Await ShellFileOperation.RunAsync(label, Handle, flags, build, AppServices.Log)
            If Not IsDisposed Then
                Select Case result.Outcome
                    Case FileOperationOutcome.Completed
                        MessageLabel.PlainText = done
                    Case FileOperationOutcome.Canceled
                        MessageLabel.PlainText = canceled
                    Case Else
                        MessageLabel.PlainText = failed & "（" & If(ShellPathLimit.Describe(result.HResult, involved), result.Message) & "）"
                End Select
            End If
            Return result
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException OrElse
                                   TypeOf ex Is Runtime.InteropServices.COMException
            ' 項目が見つからない・アクセスできない・長いパスを扱えないなど（操作を始める前）
            AppServices.Log.Write(LogLevel.Warning, label & "を始められなかった: " & String.Join(", ", paths), ex)
            If Not IsDisposed Then MessageLabel.PlainText = failed & "（" & If(ShellPathLimit.Describe(ex, involved), ex.Message) & "）"
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, label & "の途中で想定外のエラー: " & String.Join(", ", paths), ex)
            If Not IsDisposed Then MessageLabel.PlainText = failed & "（ログを確認してください）"
        Finally
            _fileOperationRunning = False
        End Try
        Return Nothing
    End Function

    ''' <summary>選んだ項目をクリップボードに入れる（cut なら切り取り。貼り付けた側が移す。02 §5.4）。標準エクスプローラにも貼り付けられる。</summary>
    Private Sub CopySelection(cut As Boolean)
        If IsDisposed OrElse Not ActivePane.TabShown Then Return
        ' zip の中の項目は切り取れない。コピーは、取り出してからクリップボードに入れる（02 §5.6。M4-109。検索結果の zip の中の項目も。M4-112）
        If InZipView(ActivePane) OrElse ZipResultsSelected Then
            If cut Then
                MessageLabel.PlainText = ZipCutNotice
            Else
                CopyZipSelection()
            End If
            Return
        End If
        Dim paths As List(Of String) = SelectedItemsForOperation()
        If paths.Count = 0 Then Return
        Try
            FileClipboard.SetFiles(paths, cut)
            MessageLabel.PlainText = ItemsText(paths) & If(cut, " を切り取りました", " をコピーしました")
        Catch ex As Runtime.InteropServices.ExternalException
            ' ほかのアプリがクリップボードを開いたまま（想定内）
            AppServices.Log.Write(LogLevel.Warning, "ファイルをクリップボードに入れられなかった", ex)
            MessageLabel.PlainText = If(cut, "切り取れませんでした", "コピーできませんでした") & "（ほかのアプリがクリップボードを使っています）"
        End Try
    End Sub

    ''' <summary>
    ''' 選んでいる項目のフルパスを、文字としてクリップボードに入れる（Ctrl+Shift+C。複数なら改行で区切る。02 §5.4。M3-19）。対象の決め方はピン留めと同じ
    ''' （サイドバーにフォーカスがあればサイドバーで選んでいる項目、ほかの場所では一覧で選んでいる項目、フォルダ表示で何も選んでいなければ表示中のフォルダ）。
    ''' パスはふだんの形（<c>\\?\</c> を付けない）。サイドバーのクイックアクセスの項目は、表示用の表記（02 §4.2、07 §1 #315）。
    ''' </summary>
    Private Sub CopySelectionPaths()
        If IsDisposed Then Return
        Dim paths As New List(Of String)()
        If SidebarCommandActive() Then
            Dim entry As SidebarEntry = SidebarCommandEntry()
            If entry IsNot Nothing Then paths.Add(entry.DisplayPath)
        Else
            paths.AddRange(SelectedItemsForPin().Select(Function(item) item.Item1))
        End If
        If paths.Count = 0 Then
            ' サイドバーのグループ・節の見出し
            If SidebarCommandActive() Then
                MessageLabel.PlainText = "パスをコピーする項目を選んでください"
            ElseIf ActivePane.IsShowingDrives Then
                ' ドライブの一覧で行を選んでいない（02 §5.7。M4-273）
                MessageLabel.PlainText = DriveListSelectNotice
            End If
            Return
        End If
        Dim lines As List(Of String) = paths.Select(Function(path) LongPath.ToNormal(path)).ToList()
        Try
            Clipboard.SetDataObject(String.Join(vbCrLf, lines), True, 5, 100)
            MessageLabel.PlainText = If(lines.Count = 1, "パスをコピーしました: " & lines(0),
                                   lines.Count.ToString("N0", Globalization.CultureInfo.CurrentCulture) & " 個のパスをコピーしました")
        Catch ex As Runtime.InteropServices.ExternalException
            ' ほかのアプリがクリップボードを開いたまま（想定内）
            AppServices.Log.Write(LogLevel.Warning, "パスをクリップボードに入れられなかった", ex)
            MessageLabel.PlainText = "パスをコピーできませんでした（ほかのアプリがクリップボードを使っています）"
        End Try
    End Sub

    ''' <summary>
    ''' 選んでいる項目を、標準エクスプローラで開く（Shift+Enter。ファイルは親を開いて選んだ状態で、フォルダを 1 つだけ選んでいればそのフォルダを開く。
    ''' 02 §5.4・04 §9。M3-20）。対象は一覧で選んでいる項目（フォルダ表示で何も選んでいなければ表示中のフォルダ）。親の違う項目は、親ごとに 1 つの窓で
    ''' 開く（<see cref="ExplorerReveal.MaxWindows"/> か所まで）。シェルの呼び出しは UI スレッドの外で行う。
    ''' </summary>
    Private Async Sub RevealSelectionInExplorer()
        If IsDisposed Then Return
        ' zip の中の項目・場所は、zip ファイルを選んで開く（02 §5.6。M4-106）
        Dim items As List(Of Tuple(Of String, Boolean)) = SelectedItemsForPin().
            Select(Function(item) If(IsZipVirtual(ActivePane, item.Item1, item.Item2), Tuple.Create(ActivePane.Archive.ZipPath, False), item)).
            GroupBy(Function(item) item.Item1, StringComparer.OrdinalIgnoreCase).Select(Function(group) group.First()).ToList()
        ' ドライブの一覧で行を選んでいなければ、知らせる（表示中の場所には効かせない。02 §5.7。M4-273）
        If items.Count = 0 AndAlso ActivePane.IsShowingDrives Then
            MessageLabel.PlainText = DriveListSelectNotice
            Return
        End If
        Dim targets As List(Of RevealTarget) = ExplorerReveal.Plan(items)
        If targets.Count = 0 Then Return
        If targets.Count > ExplorerReveal.MaxWindows Then
            MessageLabel.PlainText = "開くフォルダが多すぎます（" & ExplorerReveal.MaxWindows.ToString(Globalization.CultureInfo.InvariantCulture) & " か所まで）"
            Return
        End If
        For Each target As RevealTarget In targets
            ' 窓を順に開く間に閉じられたら、残りは開かない
            If IsDisposed Then Return
            Try
                Await ShellReveal.OpenAsync(target, Handle)
            Catch ex As Exception
                ' 見つからない・つながらない・長すぎるパス・シェルの名前空間が対応しないなど（HRESULT によって例外の型が変わるので、すべて受ける。
                ' Async Sub の外へ出さない）
                AppServices.Log.Write(LogLevel.Warning, "標準エクスプローラで開けなかった: " & target.Folder, ex)
                If Not IsDisposed Then MessageLabel.PlainText = "標準エクスプローラで開けませんでした（" & If(ShellPathLimit.Describe(ex, target.Items.Concat({target.Folder})), ex.Message) & "）"
                Return
            End Try
        Next
    End Sub

    ''' <summary>ターミナルを開こうとしている（場所を確かめて起こすまで。続けて押されても重ねない）。</summary>
    Private _openingTerminal As Boolean

    ''' <summary>
    ''' ターミナルで開く項目（パスとフォルダか。02 §5.4）。サイドバーにフォーカスがあればサイドバーで選んでいる項目（見出しなら Nothing）、ほかの場所では一覧で
    ''' 選んでいる項目のうちフォーカスのある項目、何も選んでいなければ表示中のフォルダ（候補表示・検索結果では、その下のフォルダ）。
    ''' サイドバーのクイックアクセスの項目は表示用の表記で返し、照合用の表記と違えば、照合用の表記を matchingPath に入れる（開く側が、今も同じ場所を
    ''' 指すかを確かめる。02 §4.2、07 §1 #315。ほかは Nothing）。
    ''' </summary>
    Private Function TerminalTarget(Optional ByRef matchingPath As String = Nothing) As Tuple(Of String, Boolean)
        matchingPath = Nothing
        If SidebarCommandActive() Then
            Dim entry As SidebarEntry = SidebarCommandEntry()
            If entry Is Nothing Then Return Nothing
            If Not String.Equals(entry.DisplayPath, entry.Path, StringComparison.Ordinal) Then matchingPath = entry.Path
            Return Tuple.Create(entry.DisplayPath, entry.IsFolder)
        End If
        ' ドライブの一覧では、フォーカスのある行のドライブ・共有（選んでいなければ Nothing。一覧はフォルダではないので、表示中の場所には効かせない。02 §5.7）
        If ActivePane.IsShowingDrives Then
            Dim root As String = FocusedDriveRoot(ActivePane)
            Return If(root Is Nothing, Nothing, Tuple.Create(root, True))
        End If
        Dim index As Integer = ActivePane.FocusedSelectedIndex()
        If index >= 0 Then
            If ActivePane.IsShowingResults Then
                If index < ActivePane.ResultRows.Count AndAlso ActivePane.ResultRows(index).Kind = SearchRowKind.Item Then Return Tuple.Create(ActivePane.ResultRows(index).FullPath, ActivePane.ResultRows(index).IsFolder)
            ElseIf index < ActivePane.Contents.Entries.Count Then
                Return Tuple.Create(IO.Path.Combine(ActivePane.Contents.Path, ActivePane.Contents.Entries(index).Name), ActivePane.Contents.Entries(index).IsDirectory)
            End If
        End If
        Dim folder As String = PaneFolder(ActivePane)
        Return If(String.IsNullOrEmpty(folder), Nothing, Tuple.Create(folder, True))
    End Function

    ''' <summary>
    ''' ターミナルで開く（Ctrl+Shift+T。02 §5.4・07 §1 の 183。M3-21）。開くフォルダは、フォルダならそのフォルダ、ファイルなら親。開く前にフォルダがあるかを
    ''' 場所ごとの関所を通して UI スレッドの外で確かめ、未接続・見つからない・応答しないときは開かずに知らせる。設定の実行ファイルがあればそれを、なければ既定の
    ''' 候補を順に、開くフォルダを作業フォルダにしてシェルを通さずに起こす（既定は失敗したら次の候補へ。探すのも起こすのも UI スレッドの外で）。
    ''' </summary>
    Private Async Sub OpenTerminal()
        If _openingTerminal OrElse IsDisposed Then Return
        Dim matchingPath As String = Nothing
        Dim target As Tuple(Of String, Boolean) = TerminalTarget(matchingPath)
        If target Is Nothing Then
            ' ドライブの一覧で行を選んでいない（02 §5.7。M4-273）
            If Not SidebarCommandActive() AndAlso ActivePane.IsShowingDrives Then MessageLabel.PlainText = DriveListSelectNotice
            Return
        End If
        ' zip の中の場所は、ターミナルに渡せない（02 §5.6。M4-106）
        If IsZipVirtual(ActivePane, target.Item1, target.Item2) Then
            MessageLabel.PlainText = ZipUnavailableNotice
            Return
        End If
        Dim folder As String = Nothing
        _openingTerminal = True
        Try
            Dim path As String = target.Item1
            If matchingPath IsNot Nothing Then
                ' サイドバーのクイックアクセスの項目の表示用の表記が、今も同じ場所を指すかを確かめる（指さなければ照合用の表記で開いて知らせる。07 §1 #315）
                path = Await AppServices.ChooseOpenPathAsync(path, matchingPath)
                If IsDisposed Then Return
                If Not String.Equals(path, target.Item1, StringComparison.Ordinal) Then MessageLabel.PlainText = AppServices.DisplayPathFallbackNotice(path)
            End If
            folder = FolderPath.Normalize(If(target.Item2, path, FolderPath.GetParent(path)))
            If folder Is Nothing Then Return
            Dim status As LocationStatus = (Await AppServices.Locations.CheckAsync(folder, LocationProbe.OpenTimeout, readInsideUnavailableRoot:=True)).Status
            If IsDisposed Then Return
            If status = LocationStatus.Missing Then
                AppServices.Log.Write(LogLevel.Info, "ターミナルで開くフォルダが見つからないので開かなかった: " & folder)
                MessageLabel.PlainText = "フォルダが見つかりません: " & folder
                Return
            ElseIf status = LocationStatus.Unavailable Then
                AppServices.Log.Write(LogLevel.Info, "ターミナルで開くフォルダにアクセスできないので開かなかった: " & folder)
                MessageLabel.PlainText = "場所にアクセスできません（未接続）: " & folder
                Return
            End If
            Dim settings As Core.Settings.ExternalAppsSettings = AppServices.Settings.ExternalApps
            ' 空白・引用符だけの値は、設定していないものとして既定の候補を使う
            Dim configured As Boolean = TerminalCommand.CleanFileName(settings.TerminalPath).Length > 0
            Dim candidates As List(Of TerminalLaunch)
            If configured Then
                ' 名前だけの実行ファイルは起こさない（このアプリの今のフォルダなどにある同じ名前の exe が動きうる。02 §5.4。S-07）
                If ExternalEditor.NormalizeExecutablePath(settings.TerminalPath) Is Nothing Then
                    AppServices.Log.Write(LogLevel.Info, "ターミナルの実行ファイルが絶対パスでないので起こさなかった: " & settings.TerminalPath)
                    MessageLabel.PlainText = "ターミナルの実行ファイルは、フォルダから始まるパス（C:\... など）で指定してください"
                    Return
                End If
                candidates = New List(Of TerminalLaunch) From {New TerminalLaunch(settings.TerminalPath, settings.TerminalArguments)}
            Else
                candidates = Await Task.Run(Function() TerminalCommand.DefaultCandidates(AddressOf IO.File.Exists, AddressOf Environment.GetEnvironmentVariable,
                                                                                         AddressOf Environment.ExpandEnvironmentVariables))
                If IsDisposed Then Return
                If candidates.Count = 0 Then
                    MessageLabel.PlainText = "ターミナルが見つかりません（設定でターミナルを指定してください）"
                    Return
                End If
            End If
            For Each candidate As TerminalLaunch In candidates
                Dim problem As TerminalProblem
                Dim launch As TerminalLaunch = TerminalCommand.Prepare(candidate.FileName, candidate.Arguments, folder, problem)
                If problem = TerminalProblem.TooLong Then
                    MessageLabel.PlainText = "パスが長すぎるので、ターミナルで開けません: " & folder
                    Return
                ElseIf problem = TerminalProblem.UnsafePath Then
                    ' .cmd・.bat などには、cmd.exe が解釈する文字を含むパスを安全に渡せない（02 §5.4・§8）
                    AppServices.Log.Write(LogLevel.Info, "ターミナルに渡せないパスなので開かなかった: " & folder)
                    MessageLabel.PlainText = "このパスはターミナルに渡せません"
                    Return
                End If
                Try
                    Await Task.Run(
                        Sub()
                            Dim info As New ProcessStartInfo(launch.FileName, launch.Arguments) With {.UseShellExecute = False, .WorkingDirectory = launch.WorkingDirectory}
                            Using process As Process = Process.Start(info)
                            End Using
                        End Sub)
                    AppServices.Log.Write(LogLevel.Info, "ターミナルで開いた: " & folder & "（" & launch.FileName & "）")
                    Return
                Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                    ' 実行ファイルがない・起動できない・使えないパス（想定内。型は起動の失敗のしかたで変わる）。既定なら次の候補へ
                    AppServices.Log.Write(LogLevel.Warning, "ターミナルを起動できなかった: " & launch.FileName, ex)
                    If configured Then
                        If Not IsDisposed Then MessageLabel.PlainText = "ターミナルを起動できませんでした（設定を確かめてください）"
                        Return
                    End If
                End Try
            Next
            If Not IsDisposed Then MessageLabel.PlainText = "ターミナルを起動できませんでした"
        Catch ex As Exception
            ' 想定外（候補を探せない・場所を確かめられないなど）。記録して知らせる（Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ターミナルで開く途中で想定外のエラー: " & folder, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "ターミナルを開けませんでした（ログを確認してください）"
        Finally
            _openingTerminal = False
        End Try
    End Sub

    ''' <summary>
    ''' 選んでいる項目の、OS 標準のプロパティ画面を出す（Alt+Enter。02 §5.4。M3-22）。選んでいなければ、フォルダ表示では表示中のフォルダのプロパティ（標準
    ''' エクスプローラと同じ）。同じフォルダの複数の項目は、まとめたプロパティを出す。親フォルダの違う項目は、まとめて出せないので知らせる。
    ''' シェルの呼び出しは UI スレッドの外で行う。
    ''' </summary>
    Private Sub ShowProperties()
        If IsDisposed Then Return
        ' zip の中の項目・場所は、OS のプロパティ画面に渡せない（02 §5.6。M4-106）
        If RefuseInZipView() Then Return
        Dim paths As List(Of String) = SelectedItemsForOperation()
        If ActivePane.IsShowingDrives Then
            ' ドライブの一覧では、選んでいる行のドライブ・共有（選んでいなければ出さない。一覧はフォルダではない。02 §5.7。M4-270）
            paths = SelectedDriveRoots(ActivePane)
            If paths.Count = 0 Then
                MessageLabel.PlainText = DriveListSelectNotice
                Return
            End If
        ElseIf paths.Count = 0 Then
            Dim folder As String = PaneFolder(ActivePane)
            If ActivePane.IsShowingResults OrElse String.IsNullOrEmpty(folder) OrElse IsDriveListLocation(ActivePane) Then Return
            paths.Add(folder)
        End If
        ' ドライブの直下・共有（親がない）を含む複数も、まとめて出せない
        If paths.Count > 1 AndAlso (paths.Any(Function(path) FolderPath.GetParent(path) Is Nothing) OrElse
                                    paths.Select(Function(path) FolderPath.GetParent(path)).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1) Then
            MessageLabel.PlainText = "親フォルダの違う項目のプロパティは、まとめて出せません"
            Return
        End If
        ShowShellProperties(paths)
    End Sub

    ''' <summary>paths（同じフォルダの項目か、1 つ）の OS 標準のプロパティ画面を出す（シェルの呼び出しは UI スレッドの外で。M3-22・M4-159）。</summary>
    Private Async Sub ShowShellProperties(paths As List(Of String))
        Try
            Await ShellProperties.ShowAsync(paths, Handle)
        Catch ex As Exception
            ' 見つからない・つながらない・シェルが対応しないなど（HRESULT によって例外の型が変わるので、すべて受ける。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Warning, "プロパティを出せなかった: " & String.Join(", ", paths), ex)
            If Not IsDisposed Then MessageLabel.PlainText = "プロパティを出せませんでした（" & If(ShellPathLimit.Describe(ex, paths), ex.Message) & "）"
        End Try
    End Sub

    ''' <summary>
    ''' 一覧の項目をドラッグし始めた（02 §5.4 の「アプリ外へのドラッグ」・§4.2 のサイドバーへのピン留め。M1-93・M3-23）。選んだ項目をファイルの一覧
    ''' （<c>CF_HDROP</c>）として渡す。操作できる項目（見出し・未接続の行を含まない）だけなら、コピー・移動・リンクを許す（落とした先のアプリが決める。
    ''' 標準エクスプローラと同じ）。未接続の行を含むなら、リンクだけ（サイドバーへのピン留めはできる）。落とした先が移したら、索引と表示を直す。
    ''' アプリの中（一覧のフォルダの行・パンくず・ほかのエクスプローラウィンドウ）に落としたときは、受けた側が移す（ExplorerForm.Drop.vb。M4-156）。
    ''' </summary>
    Private Sub ItemList_ItemDrag(sender As Object, e As ItemDragEventArgs) Handles ItemList1.ItemDrag, ItemList2.ItemDrag, ItemList3.ItemDrag
        ' ドラッグしたら、名前のクリックでの名前の変更を始めない（M4-103）
        CancelClickRename()
        ' 渡すのは、ボタンを押したときにアクティブにしたペインの項目（ほかのペインに落とすと、そのペインがアクティブになるので、戻った後の処理は渡したペインに
        ' 当てる。04 §3。M4-173）
        Dim source As ExplorerPane = PaneOf(sender)
        If source IsNot ActivePane Then Return
        If e.Button <> MouseButtons.Left OrElse ActivePane.List.SelectedIndices.Count = 0 OrElse IsRenaming() Then Return
        ' zip の中の項目はドラッグできない（02 §5.6。M4-106）
        If RefuseInZipView(ZipCutNotice) Then Return
        ' フォルダとその中の項目を一緒に選んだときは、フォルダだけを渡す（受け取った側が、フォルダを移した後に中の項目を見つけられないため）
        Dim paths As List(Of String) = FolderPath.RemoveNested(SelectedItemsForPin().Select(Function(item) item.Item1))
        If paths.Count = 0 Then Return
        Dim operable As List(Of String) = SelectedItemsForOperation()
        Dim allowed As DragDropEffects = DragDropEffects.Link
        If Not FileOperationBusy() AndAlso operable.Count > 0 AndAlso operable.Count = paths.Count Then
            allowed = allowed Or DragDropEffects.Copy Or DragDropEffects.Move
        End If
        ' 検索結果で、表示中のフォルダかその祖先を渡すなら、移されてもよいように、渡している間は一覧の監視を外す（02 §4.1。M4-159。アプリの中に落としたら、
        ' 受けた側が移し終えてから張り直す）
        Dim held As List(Of String) = If((allowed And DragDropEffects.Move) <> 0, BeginRelocation(operable), Nothing)
        Dim effect As DragDropEffects
        Try
            effect = source.List.DoDragDrop(New DataObject(DataFormats.FileDrop, paths.ToArray()), allowed)
        Finally
            ' ドラッグが例外で終わっても、外した監視を張り直す
            If held IsNot Nothing Then PostToUi(Sub() EndRelocation(held, rewatch:=True))
        End Try
        ' 移動を許していて、結果がコピーでなければ、移ったかもしれない（標準エクスプローラは、同じボリュームの移動を自分で済ませて「なし」を返すことがあり、
        ' 取り消しと見分けられない）。元のフォルダを索引に反映し（親の直下を列挙し直すだけなので、移っていなければ何も変わらない）、表示を直す
        If (allowed And DragDropEffects.Move) = 0 OrElse effect = DragDropEffects.Copy OrElse effect = DragDropEffects.Link OrElse IsDisposed Then Return
        ReflectInIndex(operable.Select(Function(path) FolderPath.GetParent(path)))
        AfterFileOperation(ShownPaneOr(source), operable)
    End Sub

    ''' <summary>sources をフォルダ target へ移したときの、元のパスと移した先のパス（<see cref="FollowRelocation"/> に渡す）。</summary>
    Private Shared Function MovedTo(sources As IEnumerable(Of String), target As String) As List(Of KeyValuePair(Of String, String))
        Return sources.Where(Function(source) FolderPath.GetName(source) IsNot Nothing).
            Select(Function(source) New KeyValuePair(Of String, String)(source, target.TrimEnd("\"c) & "\" & FolderPath.GetName(source))).ToList()
    End Function

    ''' <summary>ステータスバーに出す項目の呼び方（1 つなら名前、複数なら「n 個の項目」）。</summary>
    Private Shared Function ItemsText(paths As List(Of String)) As String
        If paths.Count = 1 Then
            Dim trimmed As String = paths(0).TrimEnd("\"c)
            Dim name As String = IO.Path.GetFileName(trimmed)
            Return If(String.IsNullOrEmpty(name), paths(0), name)
        End If
        Return paths.Count.ToString("N0", Globalization.CultureInfo.CurrentCulture) & " 個の項目"
    End Function

    ''' <summary>
    ''' ファイル操作の結果を、索引へすぐに反映する（02 §2.5 の表の「アプリ内のファイル操作」。M3-18）。folders は項目を足した・消したフォルダ（直下を
    ''' 列挙し直す）、renames は名前の変更（配下を保って差し替える）。待たない（反映は例外を投げず、失敗は索引のサービスが記録する）。サイドバーのツリーで
    ''' 開いているフォルダのうち、folders と、名前を変えた項目の親も読み直す（02 §4.1。M4-161）。ほかのスレッドから呼んでもよい。
    ''' </summary>
    Private Sub ReflectInIndex(folders As IEnumerable(Of String), Optional renames As IEnumerable(Of KeyValuePair(Of String, String)) = Nothing)
        Dim changed As List(Of String) = folders.Where(Function(folder) folder IsNot Nothing).ToList()
        Dim renamed As List(Of KeyValuePair(Of String, String)) = If(renames Is Nothing, Nothing, renames.ToList())
        Dim service As IndexService = AppServices.Index
        If service IsNot Nothing Then
            Dim ignored As Task = service.ReflectFileOperation(changed, renamed)
        End If
        Dim treeFolders As New List(Of String)(changed)
        If renamed IsNot Nothing Then
            For Each rename As KeyValuePair(Of String, String) In renamed
                treeFolders.Add(FolderPath.GetParent(rename.Key))
                treeFolders.Add(FolderPath.GetParent(rename.Value))
            Next
        End If
        ' サイドバーの開いたフォルダと、変えたフォルダのあるドライブ・共有の空き（M4-260）を新しくする
        If IsHandleCreated AndAlso Not InvokeRequired Then
            RefreshSidebarFolders(treeFolders)
            RefreshDriveSpacesFor(treeFolders)
        Else
            ' ほかのスレッド（OS 標準のメニューの後の、遅れての反映）。閉じていく途中なら捨てる
            PostToUi(Sub()
                         RefreshSidebarFolders(treeFolders)
                         RefreshDriveSpacesFor(treeFolders)
                     End Sub)
        End If
    End Sub

    ''' <summary>
    ''' ファイル操作の後に、表示を新しくする。フォルダ表示は、変更を監視していれば監視の知らせで直る（読み直すと、選択とステータスバーの知らせが消える）ので、
    ''' 監視していないときだけ読み直す。検索結果は、なくなった項目の行を消す（UI スレッドの外で有無を確かめる）。
    ''' </summary>
    Private Async Sub AfterFileOperation(pane As ExplorerPane, paths As List(Of String))
        Try
            ' ほかの見えているペインのうち、変更を監視していないフォルダ表示も読み直す（ペインの間のコピー・移動の先など。M4-172）
            If _relocationFollows = 0 Then
                For Each other As ExplorerPane In VisiblePanes.ToList()
                    ' 監視している（張っている途中も）ペインは、監視が読み直す。ドライブの一覧は、フォルダではないので読み直さない（空きは、操作した場所の
                    ' 問い合わせ直しで届く。02 §5.7。M4-276）
                    If other Is pane OrElse other.WatchedPath IsNot Nothing OrElse other.LoadCancellation IsNot Nothing OrElse
                       String.IsNullOrEmpty(other.Contents.Path) OrElse IsRelocating(other.Contents.Path) OrElse other.IsShowingDrives Then Continue For
                    If Not other.IsShowingResults Then LoadFolder(other, New FolderLoad(other.Contents.Path) With {.Refresh = True})
                Next
            End If
            If pane.IsShowingResults Then
                ' 消えた行は、操作を終えたときのペインの検索結果から除く（確かめている間にアクティブなペインを替えても。M4-172 のレビュー）
                Dim rows As List(Of SearchResultRow) = pane.ResultRows
                Dim gone As List(Of String) = Await Task.Run(Function() paths.Where(Function(path) Not ItemExists(path)).ToList())
                If IsDisposed OrElse pane.ResultRows IsNot rows Then Return
                For Each path As String In gone
                    RemoveResultRows(pane, path)
                Next
            ElseIf pane.FolderWatcher Is Nothing AndAlso _relocationFollows = 0 AndAlso Not IsRelocating(pane.Contents.Path) AndAlso Not String.IsNullOrEmpty(pane.Contents.Path) AndAlso
                   Not pane.IsShowingDrives Then
                ' 表示中のフォルダかその祖先の名前を変えた・移した・消した後は、表示を移す側が読む（M4-159）
                LoadFolder(pane, New FolderLoad(pane.Contents.Path) With {.Refresh = True})
            End If
        Catch ex As Exception
            ' 表示を直せなかっただけ（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Warning, "ファイル操作の後に表示を直せなかった", ex)
        End Try
    End Sub

End Class
