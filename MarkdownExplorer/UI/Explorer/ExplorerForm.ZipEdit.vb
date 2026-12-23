Imports System.Threading
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウで zip の中を変える（削除・名前の変更・新規作成・貼り付け。02 §5.6。04 §15。M4-111）。zip の処理（ExplorerForm.Zip.vb）と同じく、
' UI スレッドの外で行い、0.5 秒で終わらなければ進み具合の窓を出す。書き直しは Core の ZipRewriter。XML コメントは ExplorerForm.vb の側にだけ書く
' （部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>
    ''' 表示中の zip（folder はその中のフォルダ、catalog は一覧を出したときの目録）を書き直す（02 §5.6）。prepare が変更を作る（尋ねる・数えるなど。
    ''' Nothing ならやめる。やめるわけは prepare が出す）。zip の書き直しを待ち合わせて（04 §15）、場所を確かめ、クラウドのみの zip は断ってから書き直す。
    ''' 置き換えを始めたら、進み具合の窓のキャンセルを押せなくする。書き直したら索引に反映し、succeeded を呼ぶ。書き直しを始めようとしたら（場所を確かめられない・
    ''' クラウドのみの zip で断った・失敗したときも）、同じ zip を表示していれば一覧を読み直す（変わっていたとき・仮の項目を消すため）。ウィンドウを閉じる途中
    ''' （閉じ直しを待っている）なら、succeeded と読み直しはしない。operation は進み具合の窓の 1 行目、failed・canceled は知らせ。succeeded と読み直しは、
    ''' 始めたペイン pane（見えていなければアクティブなペイン）に当てる（succeeded にはそのペインを渡す。書き直している間に、ほかのペインがアクティブに
    ''' なることがある。04 §3。M4-173）。
    ''' </summary>
    ''' <returns>書き直したら True。</returns>
    Private Async Function RunZipEditAsync(pane As ExplorerPane, operation As String, failed As String, canceled As String, folder As ArchivePath, catalog As ZipCatalog,
                                           prepare As Func(Of ZipJob, Task(Of ZipChanges)), succeeded As Action(Of ExplorerPane)) As Task(Of Boolean)
        Dim zipPath As String = folder.ZipPath
        Dim job As New ZipJob(operation & "（" & FolderPath.GetName(zipPath) & "）")
        Dim attempted As Boolean = False
        Dim rewritten As Boolean = False
        Dim closing As Boolean = False
        BeginZipJob(job)
        Try
            Dim changes As ZipChanges = Await prepare(job)
            If changes Is Nothing OrElse IsDisposed Then Return False
            attempted = True
            Dim token As CancellationToken = job.Cancellation.Token
            ' 断ったときも、仮の項目を消す読み直しを通るように、途中で Return しない
            Using lease As IDisposable = Await EnterZipLockAsync(zipPath, forWrite:=True, token)
                If Await CheckZipLocationAsync(zipPath, token) Then
                    Dim zip As FileEntry = Await RunZipWorkAsync(job, Function(workToken, progress) New FileAttributesReader().GetEntry(zipPath))
                    If IsDisposed Then
                        ' 閉じた（書き直さない）
                    ElseIf zip.IsCloudOnly Then
                        ' クラウドのみの zip は、書き直すとダウンロードされるので変えない（04 §9。02 §5.6）
                        MessageLabel.PlainText = failed & "（zip がクラウドにだけあります）"
                    Else
                        ' 置き換えを始めたら取り消せないので、窓のキャンセルを押せなくする（作業のスレッドから、UI スレッドへ渡す）
                        Dim replacing As IProgress(Of Boolean) = New Progress(Of Boolean)(Sub(value) job.ShowReplacing())
                        Dim rewriter As New ZipRewriter(AppServices.Log, AppServices.ZipNameEncoding)
                        Dim fingerprint As String = catalog.Fingerprint
                        Await RunZipWorkAsync(job, Function(workToken, progress)
                                                       rewriter.Rewrite(zipPath, fingerprint, changes, progress, workToken,
                                                                        Sub()
                                                                            job.Replacing = True
                                                                            replacing.Report(True)
                                                                        End Sub)
                                                       Return True
                                                   End Function)
                        rewritten = True
                    End If
                End If
            End Using
            If rewritten Then
                AppServices.Log.Write(LogLevel.Info, "zip の中を変えた（" & operation & "）: " & zipPath & "（" &
                                      changes.Count.ToString(Globalization.CultureInfo.InvariantCulture) & " 件の変更）")
            End If
        Catch ex As OperationCanceledException
            AppServices.Log.Write(LogLevel.Info, "zip の中を変えるのを取り消した（" & operation & "）: " & zipPath)
            If Not IsDisposed Then MessageLabel.PlainText = canceled
        Catch ex As ZipRewriteException
            AppServices.Log.Write(LogLevel.Info, "zip の中を変えなかった（" & operation & "）: " & zipPath, ex)
            If Not IsDisposed Then MessageLabel.PlainText = failed & "（" & ZipEditReason(ex) & "）"
        Catch ex As ZipSourceException
            AppServices.Log.Write(LogLevel.Warning, "zip に入れる項目を読めなかった: " & ex.SourcePath, ex)
            If Not IsDisposed Then MessageLabel.PlainText = failed & "（「" & If(FolderPath.GetName(ex.SourcePath), ex.SourcePath) & "」を読めません: " & ex.Message & "）"
        Catch ex As IO.InvalidDataException
            AppServices.Log.Write(LogLevel.Warning, "zip の中を変えられなかった（zip が壊れている）: " & zipPath, ex)
            If Not IsDisposed Then MessageLabel.PlainText = failed & "（zip が壊れています）"
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppServices.Log.Write(LogLevel.Warning, "zip の中を変えられなかった（" & operation & "）: " & zipPath, ex)
            If Not IsDisposed Then MessageLabel.PlainText = failed & "（" & ex.Message & "）"
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "zip の中を変える途中で想定外のエラー（" & operation & "）: " & zipPath, ex)
            If Not IsDisposed Then MessageLabel.PlainText = failed & "（ログを確認してください）"
        Finally
            ' 閉じようとして待っていたか（EndZipJob が閉じ直す。閉じる前に一覧を直しても無駄なので、succeeded と読み直しはしない）
            closing = _closeAfterZipJob
            EndZipJob(job)
        End Try
        If rewritten Then
            ' zip の大きさ・更新日時を索引に反映する（02 §5.6）
            ReflectInIndex({FolderPath.GetParent(zipPath)})
        End If
        ' 一覧を直すのは、始めたペイン（書き直している間に、ほかのペインがアクティブになることがある。04 §3。M4-173）
        Dim shown As ExplorerPane = ShownPaneOr(pane)
        If rewritten AndAlso Not IsDisposed AndAlso Not closing AndAlso succeeded IsNot Nothing Then succeeded(shown)
        If attempted AndAlso Not closing Then ReloadZipFolder(shown, zipPath)
        Return rewritten
    End Function

    ''' <summary>書き直さなかったわけ（知らせに使う。項目にかかわるわけには、その項目の zip の中のパスを添える）。</summary>
    Private Shared Function ZipEditReason(ex As ZipRewriteException) As String
        Dim reason As String = ZipRewriteException.ReasonOf(ex.Problem)
        If (ex.Problem = ZipRewriteProblem.NotFound OrElse ex.Problem = ZipRewriteProblem.NameExists) AndAlso Not String.IsNullOrEmpty(ex.ItemPath) Then
            reason &= ": " & ex.ItemPath.Replace("/"c, "\"c)
        End If
        Return reason
    End Function

    ''' <summary>zipPath の zip の中を表示していれば、一覧を読み直す（変えた後。選択は名前で戻し、読み直しの後に選ぶ項目があれば選ぶ）。</summary>
    Private Sub ReloadZipFolder(pane As ExplorerPane, zipPath As String)
        If IsDisposed OrElse Not pane.TabShown OrElse Not InZipView(pane) OrElse Not String.Equals(pane.Archive.ZipPath, zipPath, StringComparison.OrdinalIgnoreCase) Then Return
        LoadFolder(pane, New FolderLoad(pane.Contents.Path) With {.Refresh = True})
    End Sub

    ''' <summary>zip の中の folder に、name（大文字小文字は区別しない）のファイルかフォルダがあるか（一覧を出したときの目録で見る）。</summary>
    Private Shared Function ZipNameTaken(catalog As ZipCatalog, folder As ArchivePath, name As String) As Boolean
        Dim innerPath As String = folder.Child(name).InnerPath
        Return catalog.FindFile(innerPath) IsNot Nothing OrElse catalog.FolderExists(innerPath)
    End Function

    ''' <summary>
    ''' 一覧で選んでいる zip の中の項目を消す（Delete・Shift+Delete・Ctrl+D・右クリックの「削除」。02 §5.6。M4-111）。ごみ箱には入らないので、いつも確かめる
    ''' （既定は「いいえ」）。フォルダは配下ごと、Windows のパスとして同じになる項目はまとめて消す（Core が当てる）。
    ''' </summary>
    Private Async Sub DeleteZipSelection()
        Dim folder As ArchivePath = ActivePane.Archive
        Dim catalog As ZipCatalog = ActivePane.ArchiveCatalog
        If folder Is Nothing OrElse catalog Is Nothing Then Return
        Dim names As List(Of String) = SelectedItemsForOperation().Select(Function(path) FolderPath.GetName(path)).Where(Function(name) name IsNot Nothing).ToList()
        If names.Count = 0 Then Return
        Dim what As String = If(names.Count = 1, "「" & names(0) & "」", names.Count.ToString("N0", Globalization.CultureInfo.CurrentCulture) & " 個の項目")
        Dim answer As DialogResult = MessageBox.Show(Me, "zip の中から" & what & "を削除します。ごみ箱には入らず、元に戻せません。", "削除",
                                                     MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
        If IsDisposed OrElse answer <> DialogResult.Yes Then Return
        ' 確かめている間に、ほかのファイル操作を始めた・表示中の場所が替わったなら消さない
        If FileOperationBusy() Then
            MessageLabel.PlainText = "ほかのファイル操作の途中なので、削除しませんでした"
            Return
        End If
        If Not InZipView(ActivePane) OrElse Not String.Equals(ActivePane.Archive.FullPath, folder.FullPath, StringComparison.OrdinalIgnoreCase) Then
            MessageLabel.PlainText = "表示中の場所が替わったので、削除しませんでした"
            Return
        End If
        Await RunZipEditAsync(ActivePane, "削除しています", "削除できませんでした", "削除を取り消しました", folder, catalog,
                              Function(job)
                                  Dim changes As New ZipChanges()
                                  For Each name As String In names
                                      changes.Delete(folder.Child(name).InnerPath)
                                  Next
                                  Return Task.FromResult(changes)
                              End Function,
                              Sub(shown) MessageLabel.PlainText = what & "を zip の中から削除しました")
    End Sub

    ''' <summary>
    ''' zip の中の項目の名前を変える（F2・名前のクリック・右クリックの「名前の変更」で確定した後。02 §5.6。M4-111）。名前の確かめと拡張子の確かめは、呼び出し側
    ''' （<see cref="CommitRename"/>）がフォルダ表示と同じに済ませている。同じ名前の項目は、編集を始めたときの目録で見る。変えたら、一覧の項目を新しい名前に
    ''' 差し替え、読み直しの後に選ぶ。フォルダは、配下の項目の名前もまとめて変わる（Core が当てる）。
    ''' </summary>
    Private Async Function CommitZipRenameAsync(pane As ExplorerPane, target As RenameTarget, newName As String) As Task
        Dim folder As ArchivePath = target.ZipFolder
        Dim catalog As ZipCatalog = target.Catalog
        ' 同じ名前の項目があれば変えない（大文字小文字だけを変えるときは自分なので見ない）
        If Not String.Equals(newName, target.Name, StringComparison.OrdinalIgnoreCase) AndAlso ZipNameTaken(catalog, folder, newName) Then
            MessageLabel.PlainText = "「" & newName & "」がもうあるので、名前を変えませんでした"
            Return
        End If
        Dim oldInner As String = folder.Child(target.Name).InnerPath
        Await RunZipEditAsync(pane, "名前を変えています", "名前を変えられませんでした", "名前の変更を取り消しました", folder, catalog,
                              Function(job)
                                  Dim changes As New ZipChanges()
                                  changes.Rename(oldInner, newName)
                                  Return Task.FromResult(changes)
                              End Function,
                              Sub(shown)
                                  MessageLabel.PlainText = "名前を「" & newName & "」に変えました"
                                  shown.SelectAfterReload = New ReloadSelection(folder.FullPath, newName, rename:=False)
                                  ReplaceRenamedEntry(shown, target.Path, newName)
                              End Sub)
    End Function

    ''' <summary>
    ''' zip の中に、新しいフォルダ・空のファイル（テキスト・Markdown）を作る（Ctrl+Shift+N・空いた所の右クリックの「新規作成」。02 §5.6。M4-111）。名前は
    ''' フォルダ表示と同じに決め（同じ名前の項目は目録で見る）、まだ zip にない仮の項目を一覧の終わりに足して、名前の編集を始める。名前が決まったら
    ''' （<see cref="CommitNewZipItem"/>）1 回だけ書き直す。
    ''' </summary>
    Private Sub CreateZipItem(kind As NewItemKind)
        Dim isFolder As Boolean = kind = NewItemKind.Folder
        Dim label As String = If(isFolder, "新しいフォルダ", "新しいファイル")
        Dim folder As ArchivePath = ActivePane.Archive
        Dim catalog As ZipCatalog = ActivePane.ArchiveCatalog
        If folder Is Nothing OrElse catalog Is Nothing Then
            MessageLabel.PlainText = "zip の中を読めていないので、" & label & "を作れません"
            Return
        End If
        If IsRenaming() Then Return
        Dim baseName As String = If(isFolder, NewFolderName, If(kind = NewItemKind.TextDocument, NewTextName, NewMarkdownName))
        Dim taken As Func(Of String, Boolean) = Function(candidate) ZipNameTaken(catalog, folder, candidate)
        Dim name As String = If(isFolder, FileNameRules.UniqueName(baseName, taken), FileNameRules.UniqueFileName(baseName, taken))
        If name Is Nothing Then
            MessageLabel.PlainText = label & "の名前を決められませんでした"
            Return
        End If
        ' 仮の項目を一覧の終わりに足して選ぶ（読み直すと消える。作ったら読み直して、並びの中で選ぶ）
        Dim entries As New List(Of FileEntry)(ActivePane.Contents.Entries) From {
            New FileEntry(name, If(isFolder, IO.FileAttributes.Directory, IO.FileAttributes.Normal), 0, DateTime.UtcNow)}
        ShowContents(ActivePane, New FolderContents(ActivePane.Contents.Path, entries))
        ActivePane.List.Focus()
        If Not ActivePane.SelectEntry(name) OrElse Not StartRename(ActivePane, New RenameTarget(IO.Path.Combine(ActivePane.Contents.Path, name), isFolder, ActivePane.FocusedSelectedIndex(), folder, catalog,
                                                                          isNewZipItem:=True)) Then
            ' 編集を始められなかった（来ないはず）。仮の項目を消す
            ReloadZipFolder(ActivePane, folder.ZipPath)
        End If
    End Sub

    ''' <summary>
    ''' zip の中に作る仮の項目の名前が決まった（Enter・ほかへ移った・Esc。Esc〔label が Nothing〕なら初めの名前）。付けられない名前・同じ名前の項目があれば、
    ''' 初めの名前で作って、わけを添えて知らせる（フォルダ表示で、作った後の名前の変更が通らないときと同じ結果。07 §1 の 357）。拡張子が替わっても確かめない
    ''' （まだない空の項目なので）。shown は、一覧に決めた名前を出している印で、終えたら外す。
    ''' </summary>
    Private Async Sub CommitNewZipItem(pane As ExplorerPane, target As RenameTarget, label As String, shown As PendingRename)
        Dim folder As ArchivePath = target.ZipFolder
        Dim kindText As String = If(target.IsFolder, "フォルダ", "ファイル")
        Try
            If IsDisposed Then Return
            If shown Is Nothing OrElse _fileOperationRunning Then
                ' 確定したときに、ほかのファイル操作・名前の変更をしていた（来ないはず）。仮の項目を消す
                MessageLabel.PlainText = "ほかのファイル操作の途中なので、" & kindText & "を作りませんでした"
                ReloadZipFolder(pane, folder.ZipPath)
                Return
            End If
            Dim name As String = target.Name
            Dim notice As String = Nothing
            If label IsNot Nothing Then
                Dim chosen As String = FileNameRules.Clean(label)
                notice = NewNameProblem(chosen)
                If notice Is Nothing AndAlso Not String.Equals(chosen, target.Name, StringComparison.OrdinalIgnoreCase) AndAlso ZipNameTaken(target.Catalog, folder, chosen) Then
                    notice = "「" & chosen & "」がもうあります"
                End If
                If notice Is Nothing Then name = chosen
            End If
            ' 仮の項目を決めた名前にする（書き直している間も、決めた名前で出す。名前を編集したペインで。M4-173）
            ReplaceRenamedEntry(pane, target.Path, name)
            Dim innerPath As String = folder.Child(name).InnerPath
            Dim isFolder As Boolean = target.IsFolder
            Await RunZipEditAsync(pane, If(isFolder, "フォルダを作っています", "ファイルを作っています"), kindText & "を作れませんでした", kindText & "を作るのを取り消しました",
                                  folder, target.Catalog,
                                  Function(job)
                                      Dim changes As New ZipChanges()
                                      If isFolder Then
                                          changes.AddFolder(innerPath)
                                      Else
                                          changes.AddEmptyFile(innerPath)
                                      End If
                                      Return Task.FromResult(changes)
                                  End Function,
                                  Sub(applied)
                                      MessageLabel.PlainText = kindText & "「" & name & "」を作りました" & If(notice Is Nothing, "", "（" & notice & "。初めの名前にしました）")
                                      applied.SelectAfterReload = New ReloadSelection(folder.FullPath, name, rename:=False)
                                  End Sub)
        Finally
            EndPendingRename(shown)
        End Try
    End Sub

    ''' <summary>name を付けられないわけ（付けられれば Nothing。02 §5.4 の確かめ）。</summary>
    Private Shared Function NewNameProblem(name As String) As String
        Select Case FileNameRules.Check(name)
            Case FileNameProblem.Empty
                Return "名前が空です"
            Case FileNameProblem.InvalidCharacters
                Return "名前に次の文字は使えません: " & FileNameRules.InvalidCharactersText
            Case FileNameProblem.Reserved
                Return "「" & name & "」は Windows が使う名前です"
            Case FileNameProblem.TooLong
                Return "名前が長すぎます（" & FileNameRules.MaxLength.ToString(Globalization.CultureInfo.InvariantCulture) & " 文字まで）"
        End Select
        Return Nothing
    End Function

    ''' <summary>
    ''' クリップボードのファイル・フォルダを、表示中の zip の中のフォルダへ入れる（Ctrl+V・空いた所の右クリックの「貼り付け」。02 §5.6。M4-111）。中身の
    ''' 決まりは圧縮と同じ（配下をすべて。クラウドのみのファイルは確かめる）。表示中の zip そのものは入れない。同じ名前のファイルがあれば、置き換えるか・
    ''' とばすか・やめるかを尋ねる。ファイルとフォルダの名前がぶつかる・zip に付けられない名前があれば、貼り付けない。切り取りでも元のファイルは消さない。
    ''' </summary>
    Private Sub PasteIntoZip()
        Dim folder As ArchivePath = ActivePane.Archive
        If folder Is Nothing OrElse ActivePane.ArchiveCatalog Is Nothing Then
            MessageLabel.PlainText = "zip の中を読めていないので、貼り付けられません"
            Return
        End If
        Dim files As ClipboardFiles
        Try
            files = FileClipboard.GetFiles()
        Catch ex As Runtime.InteropServices.ExternalException
            ' ほかのアプリがクリップボードを開いたまま・入れたアプリが応えない（想定内）
            AppServices.Log.Write(LogLevel.Warning, "クリップボードのファイルを読めなかった", ex)
            MessageLabel.PlainText = "貼り付けられませんでした（クリップボードを読めません）"
            Return
        End Try
        If files Is Nothing OrElse files.Paths.Count = 0 Then
            MessageLabel.PlainText = "貼り付けるファイルがありません"
            Return
        End If
        AddFilesToZip(ActivePane, files.Paths.ToList(), folder, files.Move)
    End Sub

    ''' <summary>
    ''' sources（ファイル・フォルダ）を、表示中の zip の中のフォルダ folder へ入れる（貼り付けと、zip の中の表示へのドロップ。02 §5.6。M4-111・M4-156）。
    ''' 中身の決まり・確かめは <see cref="PasteIntoZip"/> と同じ。moveRequested（切り取りの貼り付け）でも元のファイルは消さず、そう知らせる。
    ''' </summary>
    Private Async Sub AddFilesToZip(pane As ExplorerPane, sources As List(Of String), folder As ArchivePath, moveRequested As Boolean)
        Dim catalog As ZipCatalog = pane.ArchiveCatalog
        If folder Is Nothing OrElse catalog Is Nothing OrElse pane.Archive Is Nothing OrElse
           Not String.Equals(folder.ZipPath, pane.Archive.ZipPath, StringComparison.OrdinalIgnoreCase) Then
            MessageLabel.PlainText = "zip の中を読めていないので、貼り付けられません"
            Return
        End If
        If sources.Any(Function(source) String.IsNullOrEmpty(FolderPath.GetName(source))) Then
            MessageLabel.PlainText = "ドライブ・共有そのものは zip に貼り付けられません"
            Return
        End If
        Dim paste As ZipPastePlan = Nothing
        Await RunZipEditAsync(pane, "貼り付けています", "貼り付けられませんでした", "貼り付けを取り消しました", folder, catalog,
                              Async Function(job)
                                  Dim plan As ZipCreationPlan = Await RunZipWorkAsync(job, Function(token, progress) ZipCreator.Plan(sources, New FileAttributesReader(),
                                                                                                                                         New Win32DirectoryEnumerator(), progress, token))
                                  If IsDisposed Then Return Nothing
                                  paste = New ZipPastePlan(catalog, folder, plan)
                                  If paste.Count = 0 Then
                                      MessageLabel.PlainText = If(paste.ExcludesZipItself, "表示中の zip は、その中に貼り付けられません", "貼り付けるファイルがありません")
                                      Return Nothing
                                  End If
                                  If paste.InvalidName IsNot Nothing Then
                                      MessageLabel.PlainText = "「" & If(FolderPath.GetName(paste.InvalidName), paste.InvalidName) & "」は zip の中の名前に使えないので、貼り付けませんでした"
                                      Return Nothing
                                  End If
                                  If paste.BlockedPath IsNot Nothing Then
                                      MessageLabel.PlainText = "zip の中の「" & paste.BlockedPath.Replace("/"c, "\"c) & "」と、ファイルとフォルダの名前がぶつかるので、貼り付けませんでした"
                                      Return Nothing
                                  End If
                                  ' クラウドのみのファイルは、読むとダウンロードされるので確かめる（04 §9。圧縮と同じ）
                                  If plan.CloudOnlyCount > 0 Then
                                      Dim download As DialogResult = MessageBox.Show(Me, "クラウドにだけある " & plan.CloudOnlyCount.ToString("N0", Globalization.CultureInfo.CurrentCulture) &
                                                                                     " 個のファイルをダウンロードして貼り付けます。続けますか？", "貼り付け",
                                                                                     MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)
                                      If IsDisposed Then Return Nothing
                                      If download <> DialogResult.Yes Then
                                          MessageLabel.PlainText = "貼り付けをやめました"
                                          Return Nothing
                                      End If
                                  End If
                                  Dim mode As ZipPasteMode = ZipPasteMode.Replace
                                  If paste.ConflictCount > 0 Then
                                      Dim answer As DialogResult = MessageBox.Show(
                                          Me, "zip の中に、同じ名前のファイルが " & paste.ConflictCount.ToString("N0", Globalization.CultureInfo.CurrentCulture) & " 個あります。" & vbCrLf & vbCrLf &
                                          "[はい] 置き換える" & vbCrLf & "[いいえ] 同じ名前のファイルをとばす" & vbCrLf & "[キャンセル] 貼り付けをやめる", "貼り付け",
                                          MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button3)
                                      If IsDisposed Then Return Nothing
                                      If answer = DialogResult.Yes Then
                                          mode = ZipPasteMode.Replace
                                      ElseIf answer = DialogResult.No Then
                                          mode = ZipPasteMode.Skip
                                      Else
                                          MessageLabel.PlainText = "貼り付けをやめました"
                                          Return Nothing
                                      End If
                                  End If
                                  Dim changes As ZipChanges = paste.Changes(mode)
                                  If changes.Count = 0 Then
                                      MessageLabel.PlainText = "貼り付ける項目がありません（同じ名前の項目が、もう zip にあります）"
                                      Return Nothing
                                  End If
                                  Return changes
                              End Function,
                              Sub(shown)
                                  ' 切り取りでも元のファイルは消さない（02 §5.6）
                                  Dim text As String = If(moveRequested, "zip へはコピーしました（元のファイルは残しています）", ItemsText(sources) & " を zip に貼り付けました")
                                  If paste IsNot Nothing AndAlso paste.ExcludesZipItself Then text &= "。表示中の zip は入れませんでした"
                                  MessageLabel.PlainText = text
                              End Sub)
    End Sub

End Class
