Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Core.Viewer
Imports MarkdownExplorer.Platform

' ビューワの文書の読み込み（04 §7。M2-57）。読み込みと変換（UI スレッドの外）、先読みの結果の受け取り、時間切れの後の読み直し、失敗の扱いと知らせ。
' 初期化子のあるフィールド（RecoverCheckInterval・RecoverWaitLimit）は、初期化の順を変えないよう ViewerForm.vb に置く。
Partial Class ViewerForm

    ''' <summary>
    ''' 文書を読み（場所ごとの関所を通して、UI スレッドの外で）、変換・URL の書き換え・サニタイズ（UI スレッドの外で）をして、本文に出す（04 §7）。
    ''' ビューワは、利用者が開いたので、クラウドのみの文書も読む（04 §9）。大きさは 256MB まで（10MB を超えるものは、開く前に確かめている）。
    ''' 読み込みの途中で別の文書を開いたら、結果は出さない。出したら、文書のフォルダの監視を始める（自動リロード。M2-44）。
    ''' reloading は自動リロードの読み込み（クラウドのみになっていたら読まない。読めなくても前の表示を残す。<see cref="LoadFailed"/>）。
    ''' </summary>
    Private Async Sub LoadDocument(path As String, Optional keepScroll As Boolean = False, Optional fragment As String = Nothing, Optional reloading As Boolean = False)
        _loadVersion += 1
        Dim version As Integer = _loadVersion
        ' 利用者の読み込み（開く・F5）の間は、自動リロードを待たせる（F5 でクラウドのみのファイルを読んでいる途中に、読まない読み込みで取り消さないように）
        If Not reloading Then _userLoadVersion = version
        ' 前の読み込みの変換は、まだ始めていなければ始めない（読み込み〔関所の中〕は止められないので、終わった後に版を確かめて捨てる）
        If _loadCancellation IsNot Nothing Then _loadCancellation.Cancel()
        Dim cancellation As New Threading.CancellationTokenSource()
        _loadCancellation = cancellation
        Dim token As Threading.CancellationToken = cancellation.Token
        Try
            Dim prepared As PreparedDocument = Await TakePrepared(path, reloading, token)
            ' 読む間に編集モードに入った（編集の本文を、閲覧モードの本文・知らせで上書きしない。編集を始めるときに版も進める）
            If IsDisposed OrElse version <> _loadVersion OrElse _edit IsNot Nothing Then Return
            ' zip の中かが分かったら覚える（ボタン・ファイルパネルが使う。M4-108a）
            If prepared.Archive IsNot Nothing OrElse prepared.Result.Outcome = GateOutcome.Completed Then
                _preparedPath = path
                _preparedArchive = prepared.Archive
                UpdateEditUi()
            End If
            Dim result As GateResult(Of DocumentRead) = prepared.Result
            Select Case result.Outcome
                Case GateOutcome.TimedOut
                    LoadFailed(version, path, reloading, "時間内に読めませんでした（ネットワークの場所が応答しない、ダウンロードに時間がかかっているなど）。F5 で読み直せます。", Nothing)
                    ' 利用者が開いた文書は、場所が止まっていなくなったら、1 回だけ読み直す（M3-00a。その読み直しも時間切れなら、もう待たない）
                    If Not reloading AndAlso Not String.Equals(path, _recoveredPath, StringComparison.OrdinalIgnoreCase) Then
                        ReloadWhenPlaceRecovers(version, path, fragment)
                    End If
                    Return
                Case GateOutcome.Busy
                    LoadFailed(version, path, reloading, "確認中です（この場所への前の読み込みが、まだ終わっていません）。", ReloadFailureKind.Retry)
                    Return
            End Select
            Dim read As DocumentRead = result.Value
            token.ThrowIfCancellationRequested()
            Select Case read.Kind
                Case DocumentReadKind.TooLarge
                    LoadFailed(version, path, reloading, ViewerDocument.TooLargeText(read.Size), ReloadFailureKind.Keep)
                    Return
                Case DocumentReadKind.NotText
                    LoadFailed(version, path, reloading, "文字のファイルではないので、表示できません。", ReloadFailureKind.Keep)
                    Return
                Case DocumentReadKind.NotFile
                    LoadFailed(version, path, reloading, "ファイルではないので、表示できません。", ReloadFailureKind.Gone)
                    Return
                Case DocumentReadKind.CloudOnly
                    ' 自動リロードでだけ起きる（利用者が開いたときは、クラウドのみでも読む）。勝手にダウンロードさせない（04 §9）
                    LoadFailed(version, path, reloading, "クラウドのみのファイルです。F5 で読み込みます。", ReloadFailureKind.Keep)
                    Return
            End Select
            Dim converted As SafeDocument = prepared.Converted
            ' 本文が参照する画像の判定（UNC の共有）に使うので、ページに出す前に設定する
            _files.DocumentPath = path
            _page.Show(converted.Html, New RenderTiming(path, prepared.Started, prepared.ReadMilliseconds, prepared.ConvertMilliseconds), keepScroll, fragment)
            ' PDF 出力の写しに使う（02 §7.6。M4-45）
            _shownHtml = converted.Html
            _shownPath = path
            _shownArchive = prepared.Archive
            ShowOutline(converted.Outline)
            ShowFilePanelFor(path, prepared.Archive)
            ShowStatus(ViewerStatus.For(read.EncodingName, read.Size, read.LastWriteTimeUtc))
            ClearReloadNotice()
            If prepared.Archive Is Nothing Then
                If AutoReloadLabel.PlainText = ArchiveDocument.AutoReloadText Then SetStatusLabel(AutoReloadLabel, "")
                WatchDocument(path)
            Else
                ' zip の中の文書は見張らない（F5 で zip から取り出し直す。02 §5.6。M4-108a）
                StopWatchingDocument()
                SetStatusLabel(AutoReloadLabel, ArchiveDocument.AutoReloadText)
            End If
            _showingDocument = True
            UpdateEditUi()
            ' 出せたので、時間切れの後の読み直しの印を外す（次に時間切れになったら、また 1 回読み直す）
            _recoveredPath = Nothing
            RefreshFind(reloading OrElse keepScroll)
            ' 本文検索の語で強調する（開いたときは最初の一致へ。自動リロード・F5 で描き直したときは、同じ語で強調し直してスクロールは保つ。M3-09）
            RefreshBodyHighlight(scroll:=Not (reloading OrElse keepScroll))
        Catch ex As OperationCanceledException
            ' 別の文書を開いた・案内を出した（この読み込みの結果は出さない）
        Catch ex As DocumentTooComplexException
            LoadFailed(version, path, reloading, "入れ子が深すぎるので、表示できません。", ReloadFailureKind.Keep)
        Catch ex As ZipExtractException
            ' zip の中の取り出さない項目（パスワード付きなど。02 §5.6。M4-108a）
            AppServices.Log.Write(LogLevel.Info, "ビューワで zip の中の文書を取り出さなかった: " & path & "（" & ZipExtractor.ReasonOf(ex.Problem) & "）")
            LoadFailed(version, path, reloading, If(Core.Preview.ArchivePreview.RefusedNote(ex.Problem), "zip から取り出せませんでした。"), ReloadFailureKind.Keep)
        Catch ex As IO.InvalidDataException
            AppServices.Log.Write(LogLevel.Info, "ビューワで zip の中の文書を取り出せなかった（zip が壊れている）: " & path)
            LoadFailed(version, path, reloading, "zip から取り出せませんでした（zip が壊れています）。", ReloadFailureKind.Keep)
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            ' 見つからない・アクセス拒否・切断など（想定内）
            AppServices.Log.Write(LogLevel.Info, If(reloading, "ビューワの自動リロードで読めなかった: ", "ビューワで読めなかった: ") & path & "（" & ex.GetType().Name & "）")
            LoadFailed(version, path, reloading, "読めませんでした。" & DocumentReader.FailureText(ex, path), AutoReload.Classify(ex))
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワで表示できなかった: " & path, ex)
            LoadFailed(version, path, reloading, "表示できませんでした（ログを確認してください）。", ReloadFailureKind.Keep)
        Finally
            If _userLoadVersion = version Then _userLoadVersion = 0
        End Try
    End Sub

    ''' <summary>文書の読み込みと変換の結果（<see cref="PrepareAsync"/>。M2-57）。</summary>
    Private NotInheritable Class PreparedDocument

        Friend Sub New(started As Long, result As GateResult(Of DocumentRead), readMilliseconds As Double, converted As SafeDocument, convertMilliseconds As Double,
                       archive As ArchivePath)
            Me.Started = started
            Me.Result = result
            Me.ReadMilliseconds = readMilliseconds
            Me.Converted = converted
            Me.ConvertMilliseconds = convertMilliseconds
            Me.Archive = archive
        End Sub

        ''' <summary>読み込みを始めた時刻（Stopwatch の値。表示の時間の始点）。</summary>
        Friend ReadOnly Property Started As Long
        Friend ReadOnly Property Result As GateResult(Of DocumentRead)
        Friend ReadOnly Property ReadMilliseconds As Double
        ''' <summary>変換した本文（読めて、文字のファイルだったときだけ。それ以外は Nothing）。</summary>
        Friend ReadOnly Property Converted As SafeDocument
        Friend ReadOnly Property ConvertMilliseconds As Double
        ''' <summary>zip の中の文書なら、その場所（zip の中でない・分からなかった〔確かめが時間切れ〕なら Nothing。M4-108a）。</summary>
        Friend ReadOnly Property Archive As ArchivePath

    End Class

    ''' <summary>
    ''' path を読み（場所ごとの関所を通して、UI スレッドの外で）、読めたら変換・URL の書き換え・サニタイズをする（UI スレッドの外で）。ページには出さないので、
    ''' 本文の WebView2 を用意する前に始めてよい（M2-57）。外部の画像の扱いは <see cref="_externalImages"/>（Load で決める）に従う。UI スレッドで呼ぶ。
    ''' 変換できない（入れ子が深すぎるなど）・読めない（想定内・想定外）ときの例外は、そのまま返す（受け取った <see cref="LoadDocument"/> が扱う）。
    ''' </summary>
    Private Async Function PrepareAsync(path As String, reloading As Boolean, token As Threading.CancellationToken) As Task(Of PreparedDocument)
        Dim started As Long = Stopwatch.GetTimestamp()
        Dim reader As New FileAttributesReader()
        Dim archive As ArchivePath = Nothing
        Dim result As GateResult(Of DocumentRead) = Nothing
        If ArchiveDocument.MayBeInZip(path) AndAlso Not _archiveRefused.Contains(path) Then
            ' 途中の .zip がファイルか（zip の中か）を、場所ごとの関所で確かめる。zip の中なら、取り出して読む（02 §5.6。M4-108a。起動の引数で
            ' 渡されたパスは読まない。ここは最初の Await の前なので、UI スレッドで見る）
            Dim split As GateResult(Of ArchivePath) =
                Await AppServices.PreviewReads.RunAsync(path, Function() New ZipBrowser(AppServices.ZipCatalogs, reader).Split(path), token)
            If split.Outcome <> GateOutcome.Completed Then
                result = split.WithValue(Of DocumentRead)(Nothing)
            ElseIf split.Value IsNot Nothing AndAlso Not split.Value.IsRoot Then
                archive = split.Value
                result = Await ReadArchiveDocumentAsync(archive, reader, reloading, token)
            End If
        End If
        If result Is Nothing Then
            result = Await AppServices.PreviewReads.RunLongAsync(path, Function() DocumentReader.Read(path, reader, ViewerDocument.MaxBytes, allowCloudDownload:=Not reloading),
                                                                 ReadGate.LongReadTimeout, turnCancellation:=token)
        End If
        Dim readMilliseconds As Double = RenderTiming.Since(started)
        If result.Outcome <> GateOutcome.Completed OrElse result.Value.Kind <> DocumentReadKind.Read Then
            Return New PreparedDocument(started, result, readMilliseconds, Nothing, 0, archive)
        End If
        token.ThrowIfCancellationRequested()
        Dim hardLineBreaks As Boolean = AppServices.Settings.Viewer.HardLineBreaks
        Dim externalImages As Boolean = _externalImages
        Dim converting As Long = Stopwatch.GetTimestamp()
        Dim text As String = result.Value.Text
        Dim converted As SafeDocument = Await Task.Run(Function() MarkdownConverter.ToSafeDocument(text, path, allowExternalImages:=externalImages, hardLineBreaks:=hardLineBreaks, cancellation:=token), token)
        Return New PreparedDocument(started, result, readMilliseconds, converted, RenderTiming.Since(converting), archive)
    End Function

    ''' <summary>
    ''' zip の中の文書 location を、zip の共有の待ち合わせを取ってから、場所ごとの関所（長い順番）で取り出して読む（02 §5.6。04 §15。M4-108a）。利用者が開いた
    ''' 読み込みなので、クラウドのみの zip も読む（自動リロードはしないので、reloading は来ない）。変換の基準は zip の中のパス（呼び出し側）。
    ''' </summary>
    Private Shared Function ReadArchiveDocumentAsync(location As ArchivePath, reader As IFileEntryReader, reloading As Boolean,
                                                     token As Threading.CancellationToken) As Task(Of GateResult(Of DocumentRead))
        Dim fetcher As ZipItemFetcher = AppServices.ZipItems
        If fetcher Is Nothing Then Throw New InvalidOperationException("保存先を用意する前に、zip から取り出そうとしました。")
        Dim zipPath As String = location.ZipPath
        Dim allowCloud As Boolean = Not reloading
        Return ZipReads.RunLockedAsync(zipPath, Function() ArchiveDocument.Read(fetcher, location, reader, ViewerDocument.MaxBytes, allowCloud, token),
                                       Function(work) AppServices.PreviewReads.RunLongAsync(zipPath, work, ReadGate.LongReadTimeout, turnCancellation:=token),
                                       token)
    End Function

    ''' <summary>
    ''' path の読み込みと変換の結果を待つ Task。先に始めておいた最初の文書の読み込み（<see cref="_prefetch"/>）が同じ文書なら、それを使う（自動リロードでは
    ''' 使わない）。使わなかった先の読み込みは捨てる。
    ''' </summary>
    Private Function TakePrepared(path As String, reloading As Boolean, token As Threading.CancellationToken) As Task(Of PreparedDocument)
        Dim prefetch As Task(Of PreparedDocument) = _prefetch
        _prefetch = Nothing
        If prefetch IsNot Nothing Then
            If Not reloading AndAlso String.Equals(_prefetchPath, path, StringComparison.OrdinalIgnoreCase) Then Return prefetch
            DiscardPrefetch(prefetch)
        End If
        Return PrepareAsync(path, reloading, token)
    End Function

    ''' <summary>
    ''' 使わなかった先の読み込みを捨てる（出す前に別の文書を開いた・閉じた）。失敗していたら、Debug の記録だけにする（その文書は出さないので、知らせない。
    ''' 例外を観測しないまま残さない）。
    ''' </summary>
    Private Shared Sub DiscardPrefetch(prefetch As Task(Of PreparedDocument))
        If prefetch Is Nothing Then Return
        prefetch.ContinueWith(
            Sub(done) AppServices.Log.Write(LogLevel.Debug, "ビューワ: 使わなかった先の読み込みが失敗していた", done.Exception),
            Threading.CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted Or TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default)
    End Sub

    ''' <summary>時間切れの後に読み直した文書（その読み直しも時間切れなら、もう読み直さない。出せたら Nothing に戻す）。</summary>
    Private _recoveredPath As String

    ''' <summary>
    ''' 利用者が開いた文書の読み込みが時間切れになったら、関所の場所が止まっていなくなる（時間切れの読み込みが返る。順番待ちの時間切れなら、すぐ）のを待ち、
    ''' 同じ文書を出したままなら 1 回だけ読み直す（M3-00a。ダウンロードが 2 分を超えて終わったときなど）。見出しの位置（fragment）も引き継ぐ。別の文書を開いた・
    ''' ほかの読み込みが始まった・閉じた・5 分たったら、やめる。
    ''' </summary>
    Private Async Sub ReloadWhenPlaceRecovers(version As Integer, path As String, fragment As String)
        Try
            Dim waited As TimeSpan = TimeSpan.Zero
            Do
                Await Task.Delay(RecoverCheckInterval)
                waited += RecoverCheckInterval
                If IsDisposed OrElse version <> _loadVersion OrElse Not _viewerReady Then Return
                If Not AppServices.PreviewReads.IsStalled(path) Then Exit Do
                If waited >= RecoverWaitLimit Then Return
            Loop
            AppServices.Log.Write(LogLevel.Info, "ビューワ: 時間切れの読み込みが返ったので、読み直す: " & path)
            _recoveredPath = path
            LoadDocument(path, keepScroll:=False, fragment:=fragment)
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 時間切れの後の読み直しの途中で想定外のエラー", ex)
        End Try
    End Sub

    ''' <summary>
    ''' 読み込みに失敗した（今の読み込みのときだけ扱う）。利用者が開いた読み込みなら、本文の代わりに知らせを出し、自動リロードをやめる。自動リロードの読み込みなら、
    ''' 前の表示を残す（02 §7.4）。kind が Gone（削除・移動された）ならその旨を、Keep ならステータスバーに理由を出し、Retry（共有違反など）なら間を置いてやり直す。
    ''' Nothing なら何も出さない（応答しない場所。次の保存の知らせで読み直す）。
    ''' </summary>
    Private Sub LoadFailed(version As Integer, path As String, reloading As Boolean, text As String, kind As ReloadFailureKind?)
        If IsDisposed OrElse version <> _loadVersion Then Return
        If Not reloading Then
            ShowNotice(version, text)
            Return
        End If
        If Not kind.HasValue Then
            AppServices.Log.Write(LogLevel.Info, "ビューワの自動リロードで読めなかったので、前の表示を残す: " & path & "（" & text & "）")
            Return
        End If
        Select Case kind.Value
            Case ReloadFailureKind.Gone
                AppServices.Log.Write(LogLevel.Info, "ビューワ: 表示中のファイルがなくなった（前の表示を残す）: " & path)
                ShowReloadNotice("このファイルは削除されたか、移動されました（前の表示のままです）。")
            Case ReloadFailureKind.Retry
                RetryAutoReload(version, path)
            Case Else
                ShowReloadNotice("更新を表示できませんでした（前の表示のままです）: " & text)
        End Select
    End Sub

    ''' <summary>今の読み込みのときだけ、知らせを出す（本文の画像の判定の基準は外す）。自動リロードはやめる（次に文書を出したら始め直す）。</summary>
    Private Sub ShowNotice(version As Integer, text As String)
        If IsDisposed OrElse version <> _loadVersion OrElse _page Is Nothing Then Return
        _files.DocumentPath = Nothing
        _page.ShowNotice(text)
        ShowStatus(ViewerStatus.Empty)
        ShowOutline(Nothing)
        ClearReloadNotice()
        StopWatchingDocument()
        _showingDocument = False
        _shownHtml = Nothing
        UpdateEditUi()
        RefreshFind(False)
        RefreshBodyHighlight(scroll:=False)
    End Sub

End Class
