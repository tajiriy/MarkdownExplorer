Imports System.Threading
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Preview
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウのプレビューの、OS のプレビューハンドラ（Office 等。02 §6.2・04 §8。M4-134）。ハンドラはハンドラ専用のスレッドで作り
' （PreviewHandlerHost）、表示できたら WebView2 の上にハンドラ用のパネルを出す。待つ間・出せないときは、WebView2 にファイル情報を出す。
Partial Class ExplorerForm

    ''' <summary>表示した後に、ハンドラがフォーカスを取っていないかをもう一度見て、ハンドラが入力を受けられるようにするまでの待ち（02 §6.2）。</summary>
    Private Shared ReadOnly HandlerFocusRecheck As TimeSpan = TimeSpan.FromMilliseconds(500)

    ''' <summary>ハンドラの作成と表示（最初に使うときに作る。閉じるときに解放する）。</summary>
    Private _handlerHost As PreviewHandlerHost

    ''' <summary>ハンドラに出すよう頼んでいる版（頼んでいなければ 0）。結果は、この版で、今の表示の版のときだけ使う。</summary>
    Private _handlerVersion As Integer

    ''' <summary>ハンドラに出すよう頼んでいるもの（ファイル情報に戻すときに使う）。</summary>
    Private _handlerTarget As PreviewTarget

    ''' <summary>ハンドラ用のパネルを出している。</summary>
    Private _handlerShown As Boolean

    ''' <summary>ハンドラに頼んだときにフォーカスがあったコントロール（ハンドラがフォーカスを取ったら戻す。なければ Nothing）。</summary>
    Private _handlerFocusReturn As Control

    ''' <summary>拡張子にハンドラがあるか（設定で使わないなら Nothing。<see cref="PreviewTarget.ForItem"/> に渡す）。</summary>
    Private Shared Function HandlerLookup() As Func(Of String, Boolean)
        If Not AppServices.Settings.Preview.UsePreviewHandlers Then Return Nothing
        Return AddressOf PreviewHandlerRegistry.HasHandler
    End Function

    ''' <summary>
    ''' ハンドラの表示を終え、パネルを隠す（ほかのものを出す・プレビューを隠すとき）。ハンドラの中にフォーカスがあれば、一覧へ移す（隠したパネルに残さない）。
    ''' 作っている Excel の倍率の写しを取り消し、倍率の帯を隠し（keepZoomBar なら残す。表示できなかったとき）、渡した写しを消す（M4-249）。
    ''' </summary>
    Private Sub HideHandlerPreview(Optional keepZoomBar As Boolean = False)
        CancelSheetZoom()
        _sheetZoomCurrent = Nothing
        If Not keepZoomBar Then HideSheetZoomBar()
        _handlerVersion = 0
        _handlerTarget = Nothing
        _handlerFocusReturn = Nothing
        If _handlerShown Then
            Dim hadFocus As Boolean = PreviewHandlerPanel.ContainsFocus
            _handlerShown = False
            PreviewHandlerPanel.Visible = False
            If hadFocus Then ActivePane.List.Focus()
        End If
        If _handlerHost IsNot Nothing Then _handlerHost.Clear()
        DeleteSheetZoomCopies()
    End Sub

    ''' <summary>
    ''' OS のプレビューハンドラで出す（02 §6.2）。クラウドのみなら「表示する（ダウンロードされます）」を出す。ファイル情報に「表示の準備をしています…」を出し、
    ''' 選んでから 0.5 秒たつまで待ってから、プレビューの関所を通して属性と「インターネットから来た」印を読み直し（場所の確かめとクラウドのみの見直し。
    ''' 「表示する」を押されたら、読み切ってから。UI スレッドの外で）、ハンドラに頼む。readPath は渡すファイル（zip の中のファイルは、取り出したファイル。
    ''' Nothing なら target のパス）。OOXML のブックを Excel のハンドラで出すときは倍率の帯を出し、倍率を選んでいれば、同じ関所の 1 回で確かめに続けて
    ''' 写しを作り、写しを渡す（02 §6.2・04 §8。M4-249）。
    ''' </summary>
    Private Async Sub ShowHandlerPreview(target As PreviewTarget, version As Integer, Optional readPath As String = Nothing)
        Dim path As String = If(readPath, target.Path)
        Try
            ' 「表示する（ダウンロードされます）」の許しは、最初の待ちの前に受け取る（M2-37）。取り出したファイルは手元にある
            Dim download As Boolean = readPath Is Nothing AndAlso AllowsCloudDownload(target)
            If readPath Is Nothing AndAlso target.IsCloudOnly AndAlso Not download Then
                ShowFileInfo(target, version, FileInfoView.CloudOnlyNote, canOpen:=True, canDownload:=True)
                Return
            End If
            Dim clsid As Guid? = PreviewHandlerRegistry.Find(IO.Path.GetExtension(target.Path))
            If Not clsid.HasValue Then
                ' 選んだ後に、何度試しても使えないハンドラになった（02 §6.2）
                ShowFileInfo(target, version, HandlerPreview.FailedNote(HandlerPreviewFailure.CreateFailed), canOpen:=True)
                Return
            End If
            ' Excel のブックなら、表示の準備中から倍率の帯を出す（M4-249）
            Dim zoomTarget As Boolean = SheetZoom.IsTarget(path, clsid.Value)
            If zoomTarget Then ShowSheetZoomBar("")
            ShowFileInfo(target, version, HandlerPreview.PreparingNote, canOpen:=True, completes:=False)
            ' ↑↓ で通り過ぎるだけの項目で、Office のアプリを起動しない（07 §1 の 389）
            Dim extra As TimeSpan = HandlerPreview.ExtraDelay(_previewScheduler.Delay)
            If extra > TimeSpan.Zero Then
                Await Task.Delay(extra)
                If IsDisposed OrElse version <> _preview.Version Then Return
            End If
            ' 倍率を選んでいれば、確かめに続けて写しを作る（選択が替わった・倍率を替えた・隠した・閉じたら取り消す）
            Dim percent As Integer = If(zoomTarget, AppServices.Settings.Preview.SheetZoomPercent, SheetZoom.AsSaved)
            Dim zoomCancel As CancellationTokenSource = If(percent = SheetZoom.AsSaved, Nothing, StartSheetZoom())
            Dim zoomToken As CancellationToken = If(zoomCancel Is Nothing, CancellationToken.None, zoomCancel.Token)
            Dim zoomFolder As String = AppServices.SheetZoomFolder
            Dim preparation As New HandlerPreparation()
            Dim work As Func(Of HandlerPreparation) = Function() PrepareHandlerFile(path, download, percent, zoomFolder, zoomToken, preparation)
            Dim result As GateResult(Of HandlerPreparation) =
                Await If(download, AppServices.PreviewReads.RunLongAsync(path, work, ReadGate.LongReadTimeout), AppServices.PreviewReads.RunAsync(path, work))
            If IsDisposed OrElse version <> _preview.Version Then
                AbandonPreparation(preparation)
                Return
            End If
            Dim prepared As HandlerPreparation = Nothing
            Dim zoomNote As String = ""
            Select Case result.Outcome
                Case GateOutcome.Completed
                    prepared = result.Value
                Case GateOutcome.TimedOut
                    ' 写しで時間切れになったなら、写しを取り消し、作業がすぐ返れば元のファイルを渡す（返らなければ渡さない。04 §8）
                    If zoomCancel IsNot Nothing Then
                        prepared = Await WaitAfterSheetZoomTimeout(preparation, zoomCancel, path, percent)
                        If IsDisposed OrElse version <> _preview.Version Then
                            AbandonPreparation(preparation)
                            Return
                        End If
                    End If
                    If prepared Is Nothing Then
                        AbandonPreparation(preparation)
                        EndSheetZoom(zoomCancel)
                        ShowPreviewNotice(version, "時間内に読めませんでした（ネットワークの場所が応答しません）。", retry:=True)
                        Return
                    End If
                    zoomNote = SheetZoom.ProblemText(SheetZoomProblem.TimedOut)
                Case GateOutcome.Busy
                    EndSheetZoom(zoomCancel)
                    ShowPreviewNotice(version, "確認中です（この場所への前の読み込みが、まだ終わっていません）。", retry:=True)
                    Return
            End Select
            EndSheetZoom(zoomCancel)
            ' 写しができていれば、すぐに覚える（この後で渡せなくても、次に隠す・閉じるときに消す。M4-249）
            Dim copyPath As String = If(prepared.Zoom Is Nothing, Nothing, prepared.Zoom.CopyPath)
            UseSheetZoomCopy(copyPath)
            Dim checked As HandlerFileCheck = prepared.Checked
            If checked.Entry.IsDirectory Then
                ShowPreviewNotice(version, "ファイルではないので、プレビューしません。")
                Return
            End If
            If checked.Entry.IsCloudOnly Then
                ' 一覧の後にクラウドのみになっていた・読み切ってもダウンロードできなかった（ハンドラが開くとダウンロードされる。04 §9）
                ShowFileInfo(target, version, FileInfoView.CloudOnlyNote, canOpen:=True, canDownload:=True)
                Return
            End If
            If checked.IsFromInternet Then
                AppServices.Log.Write(LogLevel.Info, "インターネットから来たファイルなので、プレビューハンドラに渡さない: " & path)
                ShowFileInfo(target, version, HandlerPreview.InternetNote, canOpen:=True)
                Return
            End If
            If _handlerHost Is Nothing Then
                ' 表示を終えたハンドラを残す時間（02 §6.2。設定を適用したら PreviewSettingsChanged で替える）
                _handlerHost = New PreviewHandlerHost(PreviewHandlerPanel, AddressOf OnHandlerCompleted) With {
                    .KeepAlive = HandlerPreview.KeepAliveFor(AppServices.Settings.Preview)}
            End If
            ' 写しができていれば写しを渡し、写せなかったわけを帯に出す（M4-249）
            If prepared.Zoom IsNot Nothing Then zoomNote = SheetZoom.ProblemText(prepared.Zoom.Problem)
            If zoomTarget Then ShowSheetZoomBar(zoomNote)
            _handlerVersion = version
            _handlerTarget = target
            _handlerFocusReturn = FocusToReturn()
            ' パネルは隠してあり、配置に加わらないので、入れ物の大きさ（倍率の帯を除く）で頼む（出したときに大きさが違えば、SizeChanged で合わせる）
            _handlerHost.Show(If(copyPath, path), clsid.Value, New Rectangle(Point.Empty, HandlerAreaSize()), version)
            WaitForHandler(version)
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            ' 見つからない・アクセス拒否・切断・印を読めないなど（想定内）
            AppServices.Log.Write(LogLevel.Info, "プレビューハンドラに渡す前に、ファイルを読み直せなかった: " & path & "（" & ex.GetType().Name & "）")
            ShowPreviewNotice(version, "読めませんでした。" & DocumentReader.FailureText(ex, path), retry:=True)
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "プレビューハンドラで出せなかった: " & path, ex)
            ShowPreviewNotice(version, "プレビューを出せませんでした（ログを確認してください）。")
        End Try
    End Sub

    ''' <summary>時間切れ（02 §6.2）: 頼んでから過ぎても出せていなければ、ファイル情報にその旨を添える（後で出せたら出す）。</summary>
    Private Async Sub WaitForHandler(version As Integer)
        Try
            Await Task.Delay(HandlerPreview.Timeout)
            If IsDisposed OrElse version <> _preview.Version OrElse version <> _handlerVersion OrElse _handlerShown Then Return
            AppServices.Log.Write(LogLevel.Info, "プレビューハンドラが時間内に表示しなかった: " & _handlerTarget.Path)
            ShowFileInfo(_handlerTarget, version, HandlerPreview.TimedOutNote, canOpen:=True)
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "プレビューハンドラの時間切れを出せなかった", ex)
        End Try
    End Sub

    ''' <summary>
    ''' ハンドラの結果（UI スレッドで受け取る）。今の版なら、出せたらパネルを出し（ハンドラがフォーカスを取っていたら戻す）、出せなかった・表示の後に
    ''' ハンドラのアプリが終わったなら、パネルを隠して、わけを添えたファイル情報を出す。
    ''' </summary>
    Private Sub OnHandlerCompleted(result As PreviewHandlerResult)
        If IsDisposed OrElse result.Version <> _preview.Version OrElse result.Version <> _handlerVersion Then Return
        If result.Failure.HasValue Then
            Dim target As PreviewTarget = _handlerTarget
            Dim wasShown As Boolean = _handlerShown
            ' 倍率の帯は残す（倍率を選び直せるように。長いパスのブックは、倍率を選ぶと短いパスの写しで出せる。M4-249）
            Dim zoomBar As Boolean = _sheetZoomBarShown
            HideHandlerPreview(keepZoomBar:=True)
            ' 表示していたハンドラのアプリが落ちると、入力のつながりが切れて、前面のままアクティブな窓もフォーカスもなくなる（キーが効かない）ことがある。
            ' 前面なら、アクティブに戻して一覧にフォーカスを置く（M4-134 のアプリでの確認）
            If wasShown AndAlso result.Failure.Value = HandlerPreviewFailure.Ended AndAlso PreviewHandlerHost.IsForeground(Handle) Then
                Activate()
                If Not ContainsFocus Then ActivePane.List.Focus()
            End If
            ' 長いパスで開けなかったなら、そのためかもしれないと添える（Office のアプリは長いパスのファイルを開けない。04 §8）。倍率を選んでいない
            ' Excel のブックなら、倍率を選ぶと出せるかもしれないと添える（07 §1 の 451）
            Dim note As String = HandlerPreview.FailedNote(result.Failure.Value, result.Path)
            If zoomBar AndAlso AppServices.Settings.Preview.SheetZoomPercent = SheetZoom.AsSaved AndAlso IsLongPathFailure(result) Then note &= SheetZoom.LongPathHint
            ShowFileInfo(target, result.Version, note, canOpen:=True)
            Return
        End If
        ' 前に渡した写しを消す（今渡しているものは残す。M4-249）
        DeleteSheetZoomCopies()
        _handlerShown = True
        PreviewHandlerPanel.Visible = True
        PreviewHandlerPanel.BringToFront()
        _preview.Complete(result.Version)
        KeepFocusFromHandler(result.Version)
    End Sub

    ''' <summary>ハンドラが長いパスのファイルを開けなかった（<see cref="HandlerPreview.FailedNote(HandlerPreviewFailure, String)"/> がそう添える）か。</summary>
    Private Shared Function IsLongPathFailure(result As PreviewHandlerResult) As Boolean
        Return (result.Failure.Value = HandlerPreviewFailure.InitializeFailed OrElse result.Failure.Value = HandlerPreviewFailure.PreviewFailed) AndAlso
               result.Path IsNot Nothing AndAlso result.Path.Length > HandlerPreview.LongPathLength
    End Function

    ''' <summary>
    ''' 表示したハンドラがフォーカスを取っていたら（利用者がクリックしていないのに）、頼んだときにフォーカスがあったところへ戻す（表示の直後と 0.5 秒後に見る）。
    ''' ハンドラは、表示してから 0.5 秒たつまで入力を受けず（フォーカスを取れない。名前の変更の欄などを閉じさせない）、その後にクリック・ホイールで操作できる
    ''' （02 §6.2）。
    ''' </summary>
    Private Async Sub KeepFocusFromHandler(version As Integer)
        Try
            ReturnFocusFromHandler()
            Await Task.Delay(HandlerFocusRecheck)
            If IsDisposed OrElse version <> _handlerVersion OrElse Not _handlerShown Then Return
            ReturnFocusFromHandler()
            _handlerFocusReturn = Nothing
            If _handlerHost IsNot Nothing Then _handlerHost.AllowInput(version)
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "プレビューハンドラからフォーカスを戻せなかった", ex)
        End Try
    End Sub

    Private Sub ReturnFocusFromHandler()
        Dim control As Control = _handlerFocusReturn
        If control Is Nothing OrElse control.IsDisposed OrElse Not control.CanFocus OrElse Not PreviewHandlerPanel.ContainsFocus Then Return
        AppServices.Log.Write(LogLevel.Debug, "プレビューハンドラがフォーカスを取ったので戻す")
        control.Focus()
    End Sub

    ''' <summary>ハンドラに頼むときにフォーカスがあるコントロール（ウィンドウの外・ハンドラ用のパネルの中なら Nothing）。</summary>
    Private Function FocusToReturn() As Control
        If Not ContainsFocus OrElse PreviewHandlerPanel.ContainsFocus Then Return Nothing
        Dim control As Control = ActiveControl
        Dim container As ContainerControl = TryCast(control, ContainerControl)
        While container IsNot Nothing AndAlso container.ActiveControl IsNot Nothing
            control = container.ActiveControl
            container = TryCast(control, ContainerControl)
        End While
        Return control
    End Function

    ''' <summary>パネルの大きさが変わった（表示中・準備中なら、ハンドラに合わせさせる）。</summary>
    Private Sub PreviewHandlerPanel_SizeChanged(sender As Object, e As EventArgs) Handles PreviewHandlerPanel.SizeChanged
        If _handlerHost Is Nothing OrElse _handlerVersion = 0 OrElse Not PreviewHandlerPanel.Visible Then Return
        _handlerHost.Resize(PreviewHandlerPanel.ClientRectangle)
    End Sub

    ''' <summary>ウィンドウを閉じるとき: ハンドラの表示を終えて、ハンドラ専用のスレッドを終える（パネルがあるうちに終えるよう、少しだけ待つ）。</summary>
    Private Sub DisposeHandlerHost()
        ' 作っている写しを取り消し、ハンドラを閉じてから（写しを開いたままにしない）、渡した写しを消す（閉じた後は消せなかったものを覚えない。
        ' 残りは次の起動で消える。M4-249）
        CancelSheetZoom()
        _sheetZoomCurrent = Nothing
        If _handlerHost IsNot Nothing Then
            _handlerVersion = 0
            _handlerFocusReturn = Nothing
            _handlerHost.Dispose()
            _handlerHost = Nothing
        End If
        DeleteSheetZoomCopies()
    End Sub

End Class
