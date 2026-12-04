Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウのファイル操作（02 §5.4、03 §5.1。M3-13〜）。操作は OS 標準の画面（進捗・競合・確かめ）を使い（IFileOperation。自前で実装しない）、
' バックグラウンドの STA スレッドで行う（ShellFileOperation。M3-12）。一覧にフォーカスがあるときのキーだけで動く（03 §5）。XML コメントは ExplorerForm.vb の
' 側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>ファイル操作をしている（終わるまで、次のファイル操作を始めない。進捗ダイアログを重ねないため）。</summary>
    Private _fileOperationRunning As Boolean

    ''' <summary>一覧にフォーカスがあるときのファイル操作のキー（03 §5 の「一覧にフォーカスがあるときだけ」）。当てはまらなければ Nothing。</summary>
    Private Function ListFileOperationKeyAction(keyData As Keys) As MethodInvoker
        If Not ItemList.Focused Then Return Nothing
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
        End Select
        Return Nothing
    End Function

    ''' <summary>
    ''' 一覧で選んでいる項目のパス（見出しの行は除く）。表示中のフォルダは含めない（ファイル操作は選んだ項目だけに行う）。未接続のルートの
    ''' 項目は含めない（つながらないので、操作しても止まるだけ。02 §2.7）。検索結果でフォルダとその中の項目を一緒に選んだときは、フォルダだけにする。
    ''' </summary>
    Private Function SelectedItemsForOperation() As List(Of String)
        Dim paths As New List(Of String)()
        For Each index As Integer In ItemList.SelectedIndices
            If IsShowingResults Then
                If index >= _resultRows.Count Then Continue For
                Dim row As SearchResultRow = _resultRows(index)
                If row.Kind <> SearchRowKind.Item OrElse row.Status <> SearchRowStatus.Normal Then Continue For
                paths.Add(row.FullPath)
            ElseIf index < _contents.Entries.Count Then
                paths.Add(IO.Path.Combine(_contents.Path, _contents.Entries(index).Name))
            End If
        Next
        Return FolderPath.RemoveNested(paths)
    End Function

    ''' <summary>
    ''' 選んでいる項目を消す（02 §5.4）。toRecycleBin ならごみ箱へ（確かめを出すかは OS の設定に従う。ごみ箱に入らない項目は、OS が完全に削除する前に
    ''' 確かめる）、そうでなければ完全に削除する（OS の確かめを出す）。終わったら、結果をステータスバーに出し、表示を新しくする（索引への反映は M3-18）。
    ''' </summary>
    Private Async Sub DeleteSelection(toRecycleBin As Boolean)
        If _fileOperationRunning OrElse IsDisposed Then Return
        Dim paths As List(Of String) = SelectedItemsForOperation()
        If paths.Count = 0 Then Return
        Dim result As FileOperationResult = Await RunFileOperationAsync(
            If(toRecycleBin, "ごみ箱へ移動", "完全に削除"), paths, If(toRecycleBin, ShellFileOperation.FOF_ALLOWUNDO, 0UI),
            Sub(operation)
                For Each path As String In paths
                    operation.QueueDelete(path)
                Next
            End Sub,
            ItemsText(paths) & If(toRecycleBin, " をごみ箱へ移しました", " を完全に削除しました"), "削除を取り消しました", "削除できませんでした")
        ' 取り消し・失敗でも直す（進捗の途中で取り消した・一部だけ失敗したときは、消えた項目がある）
        If result IsNot Nothing AndAlso Not IsDisposed Then AfterFileOperation(paths)
    End Sub

    ''' <summary>
    ''' クリップボードのファイルを、表示中のフォルダへ貼り付ける（02 §5.4。切り取りなら移し、コピーならコピーする。M3-15）。標準エクスプローラと同じく、
    ''' 選んでいる項目によらず表示中のフォルダへ貼り付け、同じフォルダへのコピーは名前を変えて作り、同じフォルダへの移動は何もしない。検索結果・候補の
    ''' 表示には貼り付けない（どこへ貼り付けるかが見えないため）。切り取りを貼り付け終えたら、クリップボードを空にする（もう元の場所にないため）。
    ''' </summary>
    Private Async Sub PasteFiles()
        If _fileOperationRunning OrElse IsDisposed Then Return
        If IsShowingResults Then
            MessageLabel.Text = "検索結果には貼り付けられません"
            Return
        End If
        ' 貼り付け先は、ふだんのフォルダだけ（絶対パスでない表示には貼り付けない）
        Dim target As String = CurrentFolder
        If FolderPath.Normalize(target) Is Nothing Then
            MessageLabel.Text = "ここには貼り付けられません"
            Return
        End If
        Dim files As ClipboardFiles
        Try
            files = FileClipboard.GetFiles()
        Catch ex As Runtime.InteropServices.ExternalException
            ' ほかのアプリがクリップボードを開いたまま・入れたアプリが応えない（想定内）
            AppServices.Log.Write(LogLevel.Warning, "クリップボードのファイルを読めなかった", ex)
            MessageLabel.Text = "貼り付けられませんでした（クリップボードを読めません）"
            Return
        End Try
        If files Is Nothing Then
            MessageLabel.Text = "貼り付けるファイルがありません"
            Return
        End If
        Dim plan As PastePlan = PastePlan.Create(files.Paths, target, files.Move)
        Select Case plan.Problem
            Case PasteProblem.NoItems
                MessageLabel.Text = "貼り付けるファイルがありません"
                Return
            Case PasteProblem.AlreadyThere
                ' 標準エクスプローラと同じく、何もしない
                MessageLabel.Text = "同じフォルダなので移しませんでした"
                Return
            Case PasteProblem.IntoItself
                MessageLabel.Text = "フォルダをその中には貼り付けられません"
                Return
        End Select
        Dim sources As New List(Of String)(plan.Sources)
        Dim flags As UInteger = ShellFileOperation.FOF_ALLOWUNDO Or ShellFileOperation.FOF_NOCONFIRMMKDIR Or
                                If(plan.RenameOnCollision, ShellFileOperation.FOF_RENAMEONCOLLISION, 0UI)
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
            ItemsText(sources) & If(plan.Move, " を移しました", " を貼り付けました"), "貼り付けを取り消しました", "貼り付けられませんでした")
        If result Is Nothing OrElse IsDisposed Then Return
        AfterFileOperation(New List(Of String)())
        If plan.Move AndAlso result.Outcome = FileOperationOutcome.Completed Then
            ' 上書きの確かめで飛ばした項目は元の場所に残るので、すべて移ったときだけ空にする（UI スレッドの外で確かめる）
            Dim allMoved As Boolean = Await Task.Run(Function() sources.All(Function(source) Not IO.File.Exists(source) AndAlso Not IO.Directory.Exists(source)))
            If Not allMoved OrElse IsDisposed Then Return
            Try
                FileClipboard.ClearIfSame(files)
            Catch ex As Runtime.InteropServices.ExternalException
                ' 空にできなくても、貼り付けは済んでいる（もう一度貼り付けると、見つからないと出るだけ）
                AppServices.Log.Write(LogLevel.Warning, "切り取りを貼り付けた後に、クリップボードを空にできなかった", ex)
            End Try
        End If
    End Sub

    ''' <summary>
    ''' ファイル操作を行い（name はログ・進捗の呼び名）、結果をステータスバーに出す（終えた: done、取り消した: canceled、失敗: 「failed（理由）」）。
    ''' 始められなかったとき（項目が見つからない・アクセスできないなど）も失敗として出し、Nothing を返す。行っている間は、次のファイル操作を始めない。
    ''' </summary>
    Private Async Function RunFileOperationAsync(name As String, paths As List(Of String), flags As UInteger, build As Action(Of ShellFileOperation),
                                                 done As String, canceled As String, failed As String) As Task(Of FileOperationResult)
        Dim label As String = name & "（" & paths.Count.ToString(Globalization.CultureInfo.InvariantCulture) & " 件）"
        _fileOperationRunning = True
        Try
            Dim result As FileOperationResult = Await ShellFileOperation.RunAsync(label, Handle, flags, build, AppServices.Log)
            If Not IsDisposed Then
                Select Case result.Outcome
                    Case FileOperationOutcome.Completed
                        MessageLabel.Text = done
                    Case FileOperationOutcome.Canceled
                        MessageLabel.Text = canceled
                    Case Else
                        MessageLabel.Text = failed & "（" & result.Message & "）"
                End Select
            End If
            Return result
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException OrElse
                                   TypeOf ex Is Runtime.InteropServices.COMException
            ' 項目が見つからない・アクセスできないなど（操作を始める前）
            AppServices.Log.Write(LogLevel.Warning, label & "を始められなかった: " & String.Join(", ", paths), ex)
            If Not IsDisposed Then MessageLabel.Text = failed & "（" & ex.Message & "）"
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, label & "の途中で想定外のエラー: " & String.Join(", ", paths), ex)
            If Not IsDisposed Then MessageLabel.Text = failed & "（ログを確認してください）"
        Finally
            _fileOperationRunning = False
        End Try
        Return Nothing
    End Function

    ''' <summary>選んだ項目をクリップボードに入れる（cut なら切り取り。貼り付けた側が移す。02 §5.4）。標準エクスプローラにも貼り付けられる。</summary>
    Private Sub CopySelection(cut As Boolean)
        If IsDisposed Then Return
        Dim paths As List(Of String) = SelectedItemsForOperation()
        If paths.Count = 0 Then Return
        Try
            FileClipboard.SetFiles(paths, cut)
            MessageLabel.Text = ItemsText(paths) & If(cut, " を切り取りました", " をコピーしました")
        Catch ex As Runtime.InteropServices.ExternalException
            ' ほかのアプリがクリップボードを開いたまま（想定内）
            AppServices.Log.Write(LogLevel.Warning, "ファイルをクリップボードに入れられなかった", ex)
            MessageLabel.Text = If(cut, "切り取れませんでした", "コピーできませんでした") & "（ほかのアプリがクリップボードを使っています）"
        End Try
    End Sub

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
    ''' ファイル操作の後に、表示を新しくする。フォルダ表示は、変更を監視していれば監視の知らせで直る（読み直すと、選択とステータスバーの知らせが消える）ので、
    ''' 監視していないときだけ読み直す。検索結果は、なくなった項目の行を消す（UI スレッドの外で有無を確かめる）。
    ''' </summary>
    Private Async Sub AfterFileOperation(paths As List(Of String))
        Try
            If IsShowingResults Then
                Dim rows As List(Of SearchResultRow) = _resultRows
                Dim gone As List(Of String) = Await Task.Run(Function() paths.Where(Function(path) Not IO.File.Exists(path) AndAlso Not IO.Directory.Exists(path)).ToList())
                If IsDisposed OrElse _resultRows IsNot rows Then Return
                For Each path As String In gone
                    RemoveResultRows(path)
                Next
            ElseIf _folderWatcher Is Nothing AndAlso Not String.IsNullOrEmpty(CurrentFolder) Then
                LoadFolder(CurrentFolder, -1, Nothing, refresh:=True)
            End If
        Catch ex As Exception
            ' 表示を直せなかっただけ（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Warning, "ファイル操作の後に表示を直せなかった", ex)
        End Try
    End Sub

End Class
