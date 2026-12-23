Imports System.Threading
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウの zip の取り出し（すべて展開・zip の中の項目のコピー。02 §5.6。04 §15。M4-109）。zip の処理（ExplorerForm.Zip.vb）と同じく、
' UI スレッドの外で行い、0.5 秒で終わらなければ進み具合の窓を出す。XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>すべて展開できる選択か（zip ファイル 1 つ。02 §5.5）。selected は選んだ行（パスとフォルダか）。</summary>
    Private Shared Function CanExtractAll(selected As List(Of Tuple(Of String, Boolean))) As Boolean
        Return selected.Count = 1 AndAlso Not selected(0).Item2 AndAlso selected(0).Item1.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) AndAlso
               FolderPath.GetParent(selected(0).Item1) IsNot Nothing
    End Function

    ''' <summary>
    ''' zipPath の zip を、zip のあるフォルダの zip の名前（<c>.zip</c> を除く。あれば「 (2)」…）のフォルダへすべて取り出す（右クリックの「すべて展開」。
    ''' 02 §5.6。07 §1 の 347 の (6)。M4-109）。zip を書き直している間は待ち、場所を確かめ、zip がクラウドのみなら確かめ、空き容量を比べてから取り出す。
    ''' 取り出せない項目は飛ばして、終えたときに数とわけを出す。取り消し・失敗では、作ったフォルダを消す。終えたら索引に反映し、zip のあるフォルダを
    ''' 表示していれば、作ったフォルダを選ぶ。
    ''' </summary>
    Private Async Sub ExtractAll(zipPath As String)
        If IsDisposed OrElse String.IsNullOrEmpty(zipPath) Then Return
        If FileOperationBusy() Then
            MessageLabel.PlainText = "ほかのファイル操作の途中なので、展開しませんでした"
            Return
        End If
        Dim folder As String = FolderPath.GetParent(zipPath)
        If folder Is Nothing Then Return
        ' 展開した項目を選ぶのは、始めたペイン（見えていなければアクティブなペイン。04 §3）
        Dim pane As ExplorerPane = ActivePane
        Dim zipName As String = FolderPath.GetName(zipPath)
        Dim job As New ZipJob("展開しています（" & zipName & "）")
        Dim created As String = Nothing
        Dim plan As ZipExpansionPlan = Nothing
        BeginZipJob(job)
        Try
            Dim token As CancellationToken = job.Cancellation.Token
            ' zip を書き直している間は待つ（04 §15）
            Using lease As IDisposable = Await EnterZipLockAsync(zipPath, forWrite:=False, token)
                If Not Await CheckZipLocationAsync(zipPath, token) Then Return
                Dim zip As FileEntry = Await RunZipWorkAsync(job, Function(workToken, progress) New FileAttributesReader().GetEntry(zipPath))
                If IsDisposed Then Return
                ' クラウドのみの zip は、読むとダウンロードされるので確かめる（04 §9。圧縮のクラウドのみのファイルと同じ）
                If zip.IsCloudOnly Then
                    Dim answer As DialogResult = MessageBox.Show(Me, "「" & zipName & "」はクラウドにだけあります。ダウンロードして展開します。続けますか？", "すべて展開",
                                                                 MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)
                    If IsDisposed Then Return
                    If answer <> DialogResult.Yes Then
                        MessageLabel.PlainText = "展開するのを取り消しました"
                        Return
                    End If
                End If
                Dim prepared As Tuple(Of ZipExpansionPlan, Long?) =
                    Await RunZipWorkAsync(job, Function(workToken, progress)
                                                   Dim catalog As ZipCatalog = AppServices.ZipCatalogs.GetOrRead(zipPath, zip.Size, zip.LastWriteTimeUtc)
                                                   Return Tuple.Create(ZipExpander.PlanAll(catalog), DiskSpace.FreeBytes(folder))
                                               End Function)
                If IsDisposed Then Return
                plan = prepared.Item1
                Dim space As String = ZipExpander.SpaceNotice(plan.TotalBytes, prepared.Item2)
                If space IsNot Nothing Then
                    AppServices.Log.Write(LogLevel.Info, "空き容量が足りないので展開しない: " & zipPath & "（" & space & "）")
                    MessageLabel.PlainText = "展開しませんでした（" & space & "）"
                    Return
                End If
                Dim expander As New ZipExpander(AppServices.Log)
                created = Await RunZipWorkAsync(job, Function(workToken, progress)
                                                         Dim afterExtract As Action(Of String) = MarkCopier(zipPath)
                                                         Dim target As String = expander.CreateFolder(folder, ZipExpander.FolderNameFor(zipName))
                                                         expander.Expand(zipPath, plan, target, progress, workToken, afterExtract)
                                                         Return target
                                                     End Function)
                AppServices.Log.Write(LogLevel.Info, "zip を展開した: " & zipPath & " → " & created & "（" & plan.Files.Count.ToString(Globalization.CultureInfo.InvariantCulture) &
                                      " 個のファイル。取り出さなかった項目 " & plan.SkippedTotal.ToString(Globalization.CultureInfo.InvariantCulture) & " 個）")
            End Using
        Catch ex As OperationCanceledException
            AppServices.Log.Write(LogLevel.Info, "展開するのを取り消した: " & zipPath)
            If Not IsDisposed Then MessageLabel.PlainText = "展開するのを取り消しました"
        Catch ex As IO.InvalidDataException
            AppServices.Log.Write(LogLevel.Warning, "展開できなかった（zip が壊れている）: " & zipPath, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "展開できませんでした（zip が壊れています）"
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppServices.Log.Write(LogLevel.Warning, "展開できなかった: " & zipPath, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "展開できませんでした（" & ex.Message & "）"
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "展開する途中で想定外のエラー: " & zipPath, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "展開できませんでした（ログを確認してください）"
        Finally
            EndZipJob(job)
        End Try
        If created Is Nothing Then Return
        ReflectInIndex({folder})
        If IsDisposed Then Return
        Dim name As String = FolderPath.GetName(created)
        Dim notice As String = ZipExpander.SkipNotice(plan)
        MessageLabel.PlainText = "「" & name & "」に展開しました" & If(notice Is Nothing, "", "。" & notice)
        ' ほかの場所へ移った・検索結果・zip の中を出しているとき、取り消した（閉じようとした）が書き終えていたときは選ばない（02 §5.6）
        Dim shown As ExplorerPane = ShownPaneOr(pane)
        If job.Cancellation.IsCancellationRequested OrElse shown.IsShowingResults OrElse IsInZip(shown) OrElse
           Not String.Equals(shown.Contents.Path, folder, StringComparison.OrdinalIgnoreCase) Then Return
        shown.SelectAfterReload = New ReloadSelection(folder, name, rename:=False)
        LoadFolder(shown, New FolderLoad(folder) With {.Refresh = True})
    End Sub

    ''' <summary>
    ''' 一覧で選んでいる zip の中の項目を、起動ごとの一時フォルダの <c>copy\&lt;乱数&gt;\</c> へ取り出して、コピーとしてクリップボードに入れる（Ctrl+C・右クリックの
    ''' 「コピー」。02 §5.6。07 §1 の 347 の (7)。M4-109）。Ctrl+C の時点のクリップボードの順番の番号を覚え、取り出し終えたときに変わっていれば（利用者が
    ''' ほかの所でクリップボードを替えた）入れずに知らせ、取り出したものを消す。利用者の操作なので、クラウドのみの zip も読む（開くと同じ）。検索結果で選んだ
    ''' zip の中の項目（M4-112）は、別々のフォルダにあっても、それぞれの名前で取り出す（同じ名前の 2 つ目は取り出さず、知らせる）。
    ''' </summary>
    Private Async Sub CopyZipSelection()
        If IsDisposed OrElse Not (InZipView(ActivePane) OrElse ZipResultsSelected) Then Return
        If FileOperationBusy() Then
            MessageLabel.PlainText = "ほかのファイル操作の途中なので、コピーしませんでした"
            Return
        End If
        Dim location As ArchivePath = ActivePane.Archive
        ' 選んだ項目の zip の中のパス（フォルダとその中の項目を一緒に選んだときは、フォルダだけ）
        Dim innerPaths As List(Of String) = FolderPath.RemoveNested(SelectedItemsForPin().Select(Function(item) item.Item1)).
            Select(Function(path) ArchiveLocationOf(ActivePane, path)).Where(Function(item) item IsNot Nothing AndAlso Not item.IsRoot).Select(Function(item) item.InnerPath).ToList()
        Dim runTemp As String = AppServices.RunTempFolder
        If innerPaths.Count = 0 OrElse runTemp Is Nothing Then Return
        Dim sequence As UInteger = FileClipboard.SequenceNumber()
        Dim zipPath As String = location.ZipPath
        Dim job As New ZipJob("取り出しています（" & FolderPath.GetName(zipPath) & "）")
        Dim plan As ZipExpansionPlan = Nothing
        Dim target As String = Nothing
        Dim copied As List(Of String) = Nothing
        BeginZipJob(job)
        Try
            Dim token As CancellationToken = job.Cancellation.Token
            Using lease As IDisposable = Await EnterZipLockAsync(zipPath, forWrite:=False, token)
                If Not Await CheckZipLocationAsync(zipPath, token) Then Return
                Dim copyFolder As String = IO.Path.Combine(runTemp, "copy")
                Dim prepared As Tuple(Of ZipExpansionPlan, Long?) =
                    Await RunZipWorkAsync(job, Function(workToken, progress)
                                                   Dim zip As FileEntry = New FileAttributesReader().GetEntry(zipPath)
                                                   Dim catalog As ZipCatalog = AppServices.ZipCatalogs.GetOrRead(zipPath, zip.Size, zip.LastWriteTimeUtc)
                                                   Return Tuple.Create(ZipExpander.PlanPaths(catalog, innerPaths), DiskSpace.FreeBytes(runTemp))
                                               End Function)
                If IsDisposed Then Return
                plan = prepared.Item1
                If plan.TopLevel.Count = 0 Then
                    Dim reason As String = ZipExpander.SkipNotice(plan)
                    MessageLabel.PlainText = "コピーできる項目がありません" & If(reason Is Nothing, "", "（" & reason & "）")
                    Return
                End If
                Dim space As String = ZipExpander.SpaceNotice(plan.TotalBytes, prepared.Item2)
                If space IsNot Nothing Then
                    AppServices.Log.Write(LogLevel.Info, "空き容量が足りないので zip から取り出さない: " & zipPath & "（" & space & "）")
                    MessageLabel.PlainText = "コピーしませんでした（" & space & "）"
                    Return
                End If
                target = IO.Path.Combine(copyFolder, Guid.NewGuid().ToString("N").Substring(0, 8))
                Dim expander As New ZipExpander(AppServices.Log)
                Dim destination As String = target
                Await RunZipWorkAsync(job, Function(workToken, progress)
                                               expander.Expand(zipPath, plan, destination, progress, workToken, MarkCopier(zipPath))
                                               Return True
                                           End Function)
                copied = plan.TopLevel.Select(Function(name) IO.Path.Combine(destination, name.Replace("/"c, "\"c))).ToList()
            End Using
        Catch ex As OperationCanceledException
            AppServices.Log.Write(LogLevel.Info, "zip から取り出すのを取り消した（コピー）: " & location.FullPath)
            If Not IsDisposed Then MessageLabel.PlainText = "コピーを取り消しました"
        Catch ex As IO.InvalidDataException
            AppServices.Log.Write(LogLevel.Warning, "zip から取り出せなかった（コピー。zip が壊れている）: " & location.FullPath, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "コピーできませんでした（zip が壊れています）"
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppServices.Log.Write(LogLevel.Warning, "zip から取り出せなかった（コピー）: " & location.FullPath, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "コピーできませんでした（" & ex.Message & "）"
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "zip から取り出す途中で想定外のエラー（コピー）: " & location.FullPath, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "コピーできませんでした（ログを確認してください）"
        Finally
            EndZipJob(job)
        End Try
        If copied Is Nothing Then Return
        ' 取り出している間に閉じようとした・クリップボードが替わったなら入れない（取り出したものは、ほかで使われないので消す）
        If IsDisposed OrElse job.Cancellation.IsCancellationRequested OrElse FileClipboard.SequenceNumber() <> sequence Then
            DeleteCopyLater(target)
            If Not IsDisposed AndAlso Not job.Cancellation.IsCancellationRequested Then
                AppServices.Log.Write(LogLevel.Info, "zip から取り出している間にクリップボードが替わったので、入れない: " & location.FullPath)
                MessageLabel.PlainText = "取り出している間にクリップボードが替わったので、コピーしませんでした"
            End If
            Return
        End If
        Dim notice As String = ZipExpander.SkipNotice(plan)
        Try
            FileClipboard.SetFiles(copied, cut:=False)
            MessageLabel.PlainText = ItemsText(copied) & " をコピーしました" & If(notice Is Nothing, "", "。" & notice)
        Catch ex As Runtime.InteropServices.ExternalException
            ' ほかのアプリがクリップボードを開いたまま（想定内）
            AppServices.Log.Write(LogLevel.Warning, "zip から取り出したファイルをクリップボードに入れられなかった", ex)
            MessageLabel.PlainText = "コピーできませんでした（ほかのアプリがクリップボードを使っています）"
            DeleteCopyLater(target)
        End Try
    End Sub

    ''' <summary>zipPath の場所（フォルダのときは missingLabel を「フォルダ」にする）を確かめる（つながらなければ知らせて False。04 §15）。確かめている間に取り消されたら、待たずに取り消す。</summary>
    Private Async Function CheckZipLocationAsync(zipPath As String, token As CancellationToken, Optional missingLabel As String = "zip") As Task(Of Boolean)
        Dim status As LocationStatus = (Await WaitOrCancelAsync(AppServices.Locations.CheckAsync(zipPath, LocationProbe.OpenTimeout, readInsideUnavailableRoot:=True),
                                                                token)).Status
        If IsDisposed Then Return False
        If status = LocationStatus.Missing Then
            MessageLabel.PlainText = missingLabel & "が見つかりません: " & zipPath
            Return False
        ElseIf status <> LocationStatus.Available Then
            MessageLabel.PlainText = "場所にアクセスできません（未接続）: " & zipPath
            Return False
        End If
        Return True
    End Function

    ''' <summary>
    ''' 取り出したファイルに zipPath の「インターネットから来た」印を写す口（作業のスレッドで呼ぶ。印は 1 回だけ読む。印がなければ Nothing。02 §5.6）。
    ''' 印を読めなければ <see cref="IO.IOException"/>（取り出しは失敗にする。07 §1 の 353 の (6)）。
    ''' </summary>
    Private Shared Function MarkCopier(zipPath As String) As Action(Of String)
        Dim mark As Byte() = ZoneIdentifier.ReadMark(zipPath)
        If mark Is Nothing Then Return Nothing
        Return Sub(path) ZoneIdentifier.WriteMark(path, mark)
    End Function

    ''' <summary>クリップボードに入れなかった取り出し（<c>copy\&lt;乱数&gt;</c>）を、UI スレッドの外で消す（消せなければ記録する。次の起動でも消える）。</summary>
    Private Shared Sub DeleteCopyLater(folder As String)
        If folder Is Nothing Then Return
        Task.Run(Sub()
                     Try
                         Dim extended As String = LongPath.ToExtended(folder)
                         If IO.Directory.Exists(extended) Then IO.Directory.Delete(extended, True)
                     Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                         AppServices.Log.Write(LogLevel.Warning, "クリップボードに入れなかった取り出しを消せなかった: " & folder, ex)
                     Catch ex As Exception
                         AppServices.Log.Write(LogLevel.Error, "クリップボードに入れなかった取り出しを消す途中で想定外のエラー: " & folder, ex)
                     End Try
                 End Sub)
    End Sub

End Class
