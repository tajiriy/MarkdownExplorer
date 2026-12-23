Imports System.Threading
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Preview
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウで zip の中のファイルをプレビューする・開く（02 §5.6。04 §15。M4-108）。プレビューは、zip の書き直しを待ってから（ZipLocks）
' プレビューの関所を通して置き場へ取り出し、取り出したファイルを今までの種類ごとの表示に渡す（表示の名前・変換の基準は zip の中のパス）。開くのは、
' zip の処理と同じく（0.5 秒で進み具合の窓）取り出してから、Markdown はビューワ、ほかは既定のアプリで開く。XML コメントは ExplorerForm.vb の側にだけ書く
' （部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>取り出しているプレビューの取り消し（選択が替わった・別のものを出す・プレビューを隠す・閉じるときに取り消す。なければ Nothing）。</summary>
    Private _archivePreviewCancel As CancellationTokenSource

    ''' <summary>開くために取り出すときの、進み具合を知らせる間隔（バイト）。</summary>
    Private Const ArchiveProgressStep As Long = 1024L * 1024

    ''' <summary>取り出しているプレビューを取り消す（裏の取り出しは、取り消しを受けて止まる）。</summary>
    Private Sub CancelArchivePreview()
        Dim cancel As CancellationTokenSource = _archivePreviewCancel
        _archivePreviewCancel = Nothing
        ' 裏の作業が token を使い続けうるので、Dispose はしない（時計を持たないので放っておいてよい）
        If cancel IsNot Nothing Then cancel.Cancel()
    End Sub

    ''' <summary>zip の中の項目のプレビューを始める（前のものを取り消し、新しい取り消しを置く）。返す token は、選択が替わったら取り消される。</summary>
    Private Function BeginArchivePreview() As CancellationToken
        CancelArchivePreview()
        Dim cancel As New CancellationTokenSource()
        _archivePreviewCancel = cancel
        Return cancel.Token
    End Function

    ''' <summary>path が表示中の zip の中の項目なら、その場所（そうでなければ Nothing）。</summary>
    Private Function ArchiveLocationOf(pane As ExplorerPane, path As String) As ArchivePath
        If Not IsZipInnerPath(pane, path) Then Return Nothing
        Return ArchivePath.Create(pane.Archive.ZipPath, path.Substring(pane.Archive.ZipPath.TrimEnd("\"c).Length))
    End Function

    ''' <summary>
    ''' プレビューで、zip の中のファイル location を取り出す（04 §15）: zip の書き直しを待ち（待つ前に、書き直しの最中なら waiting を呼ぶ）、プレビューの関所を
    ''' 通して取り出す（allowCloud〔利用者が「表示する」を押した〕なら長い順番で、クラウドのみの zip も読む）。取り消したら <see cref="OperationCanceledException"/>。
    ''' 待ち合わせは、関所の中の取り出しが終えるまで持つ（関所が時間切れで待つのをやめても、取り出している間は放さない）。
    ''' </summary>
    Private Shared Async Function FetchForPreviewAsync(location As ArchivePath, maxBytes As Long, allowCloud As Boolean, token As CancellationToken,
                                                       waiting As Action) As Task(Of GateResult(Of ZipFetchResult))
        Dim fetcher As ZipItemFetcher = AppServices.ZipItems
        If fetcher Is Nothing Then Throw New InvalidOperationException("保存先を用意する前に、zip から取り出そうとしました。")
        Dim zipPath As String = location.ZipPath
        Return Await ZipReads.RunLockedAsync(zipPath, Function() fetcher.Fetch(location, maxBytes, allowCloud, token),
                                             Function(work)
                                                 If allowCloud Then Return AppServices.PreviewReads.RunLongAsync(zipPath, work, ReadGate.LongReadTimeout, token)
                                                 Return AppServices.PreviewReads.RunAsync(zipPath, work, token)
                                             End Function,
                                             token, waiting)
    End Function

    ''' <summary>
    ''' zip の中の Markdown・テキスト・画像・PDF・OS のプレビューハンドラで出すファイル（M4-134）をプレビューする（02 §5.6）。種類ごとの上限（<see cref="ArchivePreview.LimitFor"/>）以下なら取り出して、取り出した
    ''' ファイルを今までの表示に渡す。zip がクラウドのみ・大きい・パスワード付きなどは、わけを添えてファイル情報を出す。
    ''' </summary>
    Private Async Sub ShowArchivePreview(target As PreviewTarget, version As Integer, keepScroll As Boolean)
        Dim token As CancellationToken = BeginArchivePreview()
        ' 「表示する（ダウンロードされます）」の許しは、最初の待ちの前に受け取る（M2-37）
        Dim allowCloud As Boolean = AllowsCloudDownload(target)
        Dim limit As Long = ArchivePreview.LimitFor(target.Kind, AppServices.Settings.Preview.DisplayLimitBytes)
        Try
            Dim result As GateResult(Of ZipFetchResult) =
                Await FetchForPreviewAsync(target.Archive, limit, allowCloud, token, Sub() ShowPreviewNotice(version, "zip を書き直しています…"))
            If IsDisposed OrElse version <> _previewVersion Then Return
            Select Case result.Outcome
                Case GateOutcome.TimedOut
                    ShowPreviewNotice(version, "時間内に zip から取り出せませんでした（ネットワークの場所が応答しません）。", retry:=True)
                    Return
                Case GateOutcome.Busy
                    ShowPreviewNotice(version, "確認中です（この場所への前の読み込みが、まだ終わっていません）。", retry:=True)
                    Return
            End Select
            Dim fetched As ZipFetchResult = result.Value
            Select Case fetched.Kind
                Case ZipFetchKind.CloudOnly
                    ShowFileInfo(target, version, ArchivePreview.CloudOnlyNote, canOpen:=True, canDownload:=target.CanShowCloudOnly)
                Case ZipFetchKind.TooLarge
                    ShowFileInfo(target, version, ArchivePreview.TooLargeNote(fetched.Entry.UncompressedSize, limit), canOpen:=True,
                                 canOpenInViewer:=target.Kind = PreviewKind.Markdown)
                Case ZipFetchKind.Refused
                    ShowFileInfo(target, version, ArchivePreview.RefusedNote(fetched.Problem), canOpen:=False)
                Case Else
                    Select Case target.Kind
                        Case PreviewKind.Markdown
                            LoadPreview(target, version, keepScroll, fetched.Path)
                        Case PreviewKind.Text
                            LoadTextPreview(target, version, keepScroll, fetched.Path)
                        Case PreviewKind.Image
                            ShowImagePreview(target, version, fetched.Path)
                        Case PreviewKind.Pdf
                            ShowPdfPreview(target, version, fetched.Path)
                        Case PreviewKind.Handler
                            ShowHandlerPreview(target, version, fetched.Path)
                    End Select
            End Select
        Catch ex As OperationCanceledException
            ' 選択が替わった・プレビューを隠した（新しい表示が出す）
        Catch ex As IO.InvalidDataException
            AppServices.Log.Write(LogLevel.Info, "プレビューで zip から取り出せなかった（壊れている）: " & target.Path & "（" & ex.Message & "）")
            ShowPreviewNotice(version, "zip から取り出せませんでした（zip が壊れています）。")
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            ' zip・項目が見つからない・アクセス拒否・切断・空きがないなど（想定内）
            AppServices.Log.Write(LogLevel.Info, "プレビューで zip から取り出せなかった: " & target.Path & "（" & ex.GetType().Name & "）")
            ShowPreviewNotice(version, "zip から取り出せませんでした。" & DocumentReader.FailureText(ex, target.Path), retry:=True)
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "プレビューで zip から取り出せなかった: " & target.Path, ex)
            ShowPreviewNotice(version, "プレビューを出せませんでした（ログを確認してください）。")
        End Try
    End Sub

    ''' <summary>
    ''' zip の中のフォルダの README（02 §5.6。<see cref="FolderPreview.FindReadme"/> で目録の一覧から選んだもの）を取り出して読む。取り出さない（zip がクラウドのみ・
    ''' 大きい・パスワード付き）・読めないときは Nothing（呼び出し側は中身の一覧を出す）。取り消したら <see cref="OperationCanceledException"/>。
    ''' </summary>
    Private Shared Async Function ReadArchiveReadmeAsync(location As ArchivePath, token As CancellationToken) As Task(Of DocumentRead)
        Try
            Dim limit As Long = ArchivePreview.LimitFor(PreviewKind.Markdown, AppServices.Settings.Preview.DisplayLimitBytes)
            Dim result As GateResult(Of ZipFetchResult) = Await FetchForPreviewAsync(location, limit, allowCloud:=False, token, waiting:=Nothing)
            If result.Outcome <> GateOutcome.Completed OrElse result.Value.Kind <> ZipFetchKind.Extracted Then Return Nothing
            Return Await ReadReadmeAsync(result.Value.Path)
        Catch ex As Exception When TypeOf ex Is IO.InvalidDataException OrElse LocationChecker.IsExpected(ex)
            AppServices.Log.Write(LogLevel.Info, "プレビューで zip の中の README を読めなかった: " & location.FullPath & "（" & ex.GetType().Name & "）")
            Return Nothing
        End Try
    End Function

    ''' <summary>
    ''' zip の中のフォルダ location の中身（プレビュー。関所の中で呼ぶ）。目録は、覚えたときと zip が同じなら覚えたものを使う。クラウドのみの zip は、目録を
    ''' 覚えていなければ読まない（読むとダウンロードされる。04 §9）。
    ''' </summary>
    Private Shared Function ListArchiveFolder(location As ArchivePath, reader As IFileEntryReader) As FolderContents
        Return New ZipBrowser(AppServices.ZipCatalogs, reader).List(location, Sub() Throw New IO.IOException("zip がクラウドにだけあるので、プレビューでは読みません")).Contents
    End Function

    ''' <summary>zip の中のファイル（そのほかの種類）を出すときに添える、取り出さないわけ（目録で見る。取り出せる項目なら Nothing）。</summary>
    Private Function ArchiveRefusedNote(target As PreviewTarget) As String
        Dim catalog As ZipCatalog = ActivePane.ArchiveCatalog
        If catalog Is Nothing OrElse ActivePane.Archive Is Nothing OrElse Not String.Equals(ActivePane.Archive.ZipPath, target.Archive.ZipPath, StringComparison.OrdinalIgnoreCase) Then Return Nothing
        Dim entry As ZipEntryInfo = catalog.FindFile(target.Archive.InnerPath)
        If entry Is Nothing Then Return Nothing
        Return ArchivePreview.RefusedNote(ZipExtractor.CheckEntry(entry))
    End Function

    ''' <summary>
    ''' zip の中のファイル location（展開後の大きさ size）を開く（02 §5.6）。zip の処理と同じく（0.5 秒たっても終わらなければ進み具合の窓）、zip の書き直しを
    ''' 待ち、場所を確かめてから置き場へ取り出す（利用者の操作なので、クラウドのみの zip も読む。大きさの上限はない）。inViewer なら取り出した Markdown を
    ''' ビューワで（newWindow なら新しいビューワで。fragment はその見出しへ）、そうでなければ既定のアプリで開く（取り出したファイルを変えても zip には戻らない）。
    ''' 利用としては数えない（02 §4.3）。
    ''' </summary>
    Private Async Sub OpenArchiveFile(location As ArchivePath, size As Long, inViewer As Boolean, Optional newWindow As Boolean = False, Optional fragment As String = Nothing)
        If IsDisposed Then Return
        Dim fetcher As ZipItemFetcher = AppServices.ZipItems
        If fetcher Is Nothing Then Return
        If FileOperationBusy() Then
            MessageLabel.PlainText = "ほかのファイル操作の途中なので、zip から取り出しませんでした"
            Return
        End If
        ' 大きい文書（10MB を超える）は、取り出す前に確かめる（02 §6.1。ほかの開き方と同じ）。確かめている間に始まったファイル操作も見る
        If inViewer AndAlso (Not HostForm.ConfirmLargeDocument(Me, location.FullPath, size) OrElse IsDisposed) Then Return
        ' 実行できる種類のファイルは、本当の拡張子を示して確かめる（既定は「いいえ」。印のない zip でも。S-06）
        If Not inViewer AndAlso RiskyFileTypes.IsExecutableType(location.Name) Then
            Dim answer As DialogResult = MessageBox.Show(Me, RiskyFileTypes.ConfirmOpenText(location.Name), "zip の中のファイルを開く",
                                                         MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
            If IsDisposed Then Return
            If answer <> DialogResult.Yes Then
                MessageLabel.PlainText = "開くのを取り消しました"
                Return
            End If
        End If
        ' 1GB 以上は、取り出す前に尋ねる（ビューワで開くものは、上で大きい文書として尋ねている。B-ZP-03）
        If Not inViewer AndAlso ZipOpenChecks.NeedsSizeConfirmation(size) Then
            Dim answer As DialogResult = MessageBox.Show(Me, ZipOpenChecks.ConfirmSizeText(location.Name, size), "zip から取り出す",
                                                         MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)
            If IsDisposed Then Return
            If answer <> DialogResult.Yes Then
                MessageLabel.PlainText = "zip から取り出すのを取り消しました"
                Return
            End If
        End If
        If FileOperationBusy() Then
            MessageLabel.PlainText = "ほかのファイル操作の途中なので、zip から取り出しませんでした"
            Return
        End If
        Dim name As String = location.Name
        Dim job As New ZipJob("zip から取り出しています（" & name & "）")
        Dim extracted As String = Nothing
        BeginZipJob(job)
        Try
            Dim token As CancellationToken = job.Cancellation.Token
            ' zip を書き直している間は待つ（04 §15）
            Using lease As IDisposable = Await EnterZipLockAsync(location.ZipPath, forWrite:=False, token)
                ' つながらない場所では始めない（04 §15）。確かめている間に閉じようとしたら、確かめを待たずに取り消す
                Dim status As LocationStatus = (Await WaitOrCancelAsync(AppServices.Locations.CheckAsync(location.ZipPath, LocationProbe.OpenTimeout, readInsideUnavailableRoot:=True),
                                                                        token)).Status
                If IsDisposed Then Return
                If status = LocationStatus.Missing Then
                    MessageLabel.PlainText = "zip が見つかりません: " & location.ZipPath
                    Return
                ElseIf status <> LocationStatus.Available Then
                    MessageLabel.PlainText = "場所にアクセスできません（未接続）: " & location.ZipPath
                    Return
                End If
                ' 取り出す前に、取り出し先の空き容量と展開後の大きさを比べる（B-ZP-03）
                Dim runTemp As String = AppServices.RunTempFolder
                Dim free As Long? = Await RunZipWorkAsync(job, Function(workToken, progress) DiskSpace.FreeBytes(runTemp))
                If IsDisposed Then Return
                Dim space As String = ZipOpenChecks.SpaceNotice(size, free)
                If space IsNot Nothing Then
                    AppServices.Log.Write(LogLevel.Info, "空き容量が足りないので zip から取り出さない: " & location.FullPath & "（" & space & "）")
                    MessageLabel.PlainText = "「" & name & "」を取り出しませんでした（" & space & "）"
                    Return
                End If
                Dim fetched As ZipFetchResult = Await RunZipWorkAsync(job, Function(workToken, progress) FetchWithProgress(fetcher, location, size, workToken, progress, markReadOnly:=Not inViewer))
                If IsDisposed Then Return
                If fetched.Kind <> ZipFetchKind.Extracted Then
                    MessageLabel.PlainText = "「" & name & "」は取り出せません（" & ZipExtractor.ReasonOf(fetched.Problem) & "）"
                    Return
                End If
                extracted = fetched.Path
            End Using
        Catch ex As OperationCanceledException
            AppServices.Log.Write(LogLevel.Info, "zip から取り出すのを取り消した: " & location.FullPath)
            If Not IsDisposed Then MessageLabel.PlainText = "zip から取り出すのを取り消しました"
        Catch ex As IO.InvalidDataException
            AppServices.Log.Write(LogLevel.Warning, "zip から取り出せなかった（壊れている）: " & location.FullPath, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "「" & name & "」を取り出せませんでした（zip が壊れています）"
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppServices.Log.Write(LogLevel.Warning, "zip から取り出せなかった: " & location.FullPath, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "「" & name & "」を取り出せませんでした（" & ex.Message & "）"
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "zip から取り出す途中で想定外のエラー: " & location.FullPath, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "「" & name & "」を取り出せませんでした（ログを確認してください）"
        Finally
            EndZipJob(job)
        End Try
        ' 取り出している間に閉じようとした（取り消した）なら開かない
        If extracted Is Nothing OrElse IsDisposed OrElse job.Cancellation.IsCancellationRequested Then Return
        If inViewer Then
            ' ビューワは zip の中のパスで持つ（読むのは、いま取り出したファイル。利用としては数えない。02 §5.6。M4-108a）
            Dim host As HostForm = My.Application.Host
            If host IsNot Nothing Then host.OpenViewer(location.FullPath, newWindow, fragment)
            Return
        End If
        Try
            Await ShellLauncher.OpenAsync(extracted, Handle)
            ' 取り出した写しを開いたこと（変えても zip には戻らない。読み取り専用）を知らせる（B-ZP-02）
            If Not IsDisposed Then MessageLabel.PlainText = ZipOpenChecks.OpenedCopyNotice(name)
        Catch ex As Exception
            ' Win32Exception は想定内（関連付けの失敗など。OS がダイアログを出すこともある）
            If TypeOf ex Is ComponentModel.Win32Exception Then
                AppServices.Log.Write(LogLevel.Warning, "zip から取り出したファイルを開けなかった: " & extracted, ex)
            Else
                AppServices.Log.Write(LogLevel.Error, "zip から取り出したファイルを開く途中で想定外のエラー: " & extracted, ex)
            End If
            If Not IsDisposed Then MessageLabel.PlainText = "開けません: " & name & "（" & If(ShellPathLimit.Describe(ex, {extracted}), ex.Message) & "）"
        End Try
    End Sub

    ''' <summary>開くための取り出し（作業のスレッドで）。進み具合を、ArchiveProgressStep ごとに知らせる。</summary>
    Private Shared Function FetchWithProgress(fetcher As ZipItemFetcher, location As ArchivePath, total As Long, token As CancellationToken,
                                              progress As IProgress(Of ZipProgress), Optional markReadOnly As Boolean = False) As ZipFetchResult
        Dim done As Long = 0
        Dim reported As Long = 0
        progress.Report(New ZipProgress(location.InnerPath, 0, total))
        Return fetcher.Fetch(location, Long.MaxValue, allowCloudOnly:=True, token,
                             Sub(count)
                                 done += count
                                 If done - reported >= ArchiveProgressStep OrElse done >= total Then
                                     reported = done
                                     progress.Report(New ZipProgress(location.InnerPath, done, total))
                                 End If
                             End Sub, markReadOnly)
    End Function

End Class
