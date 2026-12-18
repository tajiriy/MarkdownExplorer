Imports System.Globalization
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Preview
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウの、Excel のプレビューの倍率（02 §6.2・04 §8。M4-249）。OOXML のブックを Excel のハンドラで出すときに、プレビューの上に倍率の帯を
' 出す。倍率を選んでいれば、ハンドラに渡す前の確かめに続けて（同じ関所の 1 回で）、シートの倍率を書き換えた写しを作り、写しを渡す。写しはウィンドウごとに覚え、
' 使わなくなったら UI スレッドの外で消す。
Partial Class ExplorerForm

    ''' <summary>時間切れの後に、取り消した写しの作業が返るのを待つ時間（返れば元のファイルを渡す。返らなければ時間切れを出す。04 §8）。</summary>
    Private Shared ReadOnly SheetZoomGrace As TimeSpan = TimeSpan.FromMilliseconds(500)

    ''' <summary>作っている写しの取り消し（作っていなければ Nothing）。選択が替わった・倍率を替えた・隠した・閉じたときに取り消す。</summary>
    Private _sheetZoomCancel As CancellationTokenSource

    ''' <summary>このウィンドウがハンドラに渡した写しのフォルダのうち、まだ消していないもの（UI スレッドで使う）。</summary>
    Private ReadOnly _sheetZoomCopies As New List(Of String)()

    ''' <summary>いまハンドラに渡している写しのフォルダ（元のファイルを渡していれば Nothing）。消さずに残す。</summary>
    Private _sheetZoomCurrent As String

    ''' <summary>
    ''' 倍率の帯を出している（ブックを出している・出そうとしている）か。帯の Visible は、プレビュー欄を畳んでいる・ウィンドウを出す前は False を返すので、
    ''' 自分で覚える。
    ''' </summary>
    Private _sheetZoomBarShown As Boolean

    ''' <summary>ハンドラに渡す前の作業（確かめと写し）の結果。作業のスレッドで書き、<see cref="Done"/> の後か、関所の結果を受けた後に UI スレッドで読む。</summary>
    Private NotInheritable Class HandlerPreparation

        ''' <summary>確かめの結果（確かめを終える前に止まったら Nothing）。</summary>
        Public Property Checked As HandlerFileCheck

        ''' <summary>写しを作った結果（写しに行かなかった・取り消したら Nothing）。</summary>
        Public Property Zoom As SheetZoomResult

        ''' <summary>作業が例外で終わったときの例外（関所の時間切れの後に返ったときに、時間切れと見分けて記録する）。</summary>
        Public Property Failure As Exception

        ''' <summary>作業が返った（例外でも）。</summary>
        Public ReadOnly Property Done As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)

    End Class

    ''' <summary>
    ''' ハンドラに渡す前の作業（UI スレッドの外。プレビューの関所の中）: 属性と印を読み直し、percent（0 なら写さない）の倍率を選んでいて、渡せるファイルなら、
    ''' folder に写しを作る（覚えたわけがあれば写さない）。写しの取り消しは、確かめの結果を残したまま返る（元のファイルを渡すかは画面が決める）。
    ''' </summary>
    Private Shared Function PrepareHandlerFile(path As String, download As Boolean, percent As Integer, folder As String, token As CancellationToken,
                                               preparation As HandlerPreparation) As HandlerPreparation
        Try
            Dim checked As HandlerFileCheck = PreviewHandlerFiles.Check(path, download)
            preparation.Checked = checked
            If percent <> SheetZoom.AsSaved AndAlso folder IsNot Nothing AndAlso Not checked.Entry.IsDirectory AndAlso Not checked.Entry.IsCloudOnly AndAlso
               Not checked.IsFromInternet Then
                Try
                    preparation.Zoom = AppServices.SheetZoom.Prepare(path, checked.Entry.Size, checked.Entry.LastWriteTimeUtc, folder, percent, token)
                Catch ex As OperationCanceledException
                    ' 取り消した（選択が替わった・時間切れなど。書きかけは消してある）
                    AppServices.Log.Write(LogLevel.Debug, "Excel のプレビューの倍率の写しを取り消した: " & path)
                End Try
            End If
            Return preparation
        Catch ex As Exception
            ' 関所に返す（時間切れの後に返ったときは、関所が結果を捨てるので、ここで覚えて画面が記録する）
            preparation.Failure = ex
            Throw
        Finally
            preparation.Done.TrySetResult(True)
        End Try
    End Function

    ''' <summary>
    ''' 関所が時間切れを返した後: 写しを取り消し、作業が <see cref="SheetZoomGrace"/> の内に返って確かめを終えていれば、その結果を返す（時間切れを覚える）。
    ''' 返らなければ Nothing（ほかの読み込みと同じく時間切れにし、ハンドラには渡さない）。
    ''' </summary>
    Private Async Function WaitAfterSheetZoomTimeout(preparation As HandlerPreparation, cancel As CancellationTokenSource, path As String,
                                                     percent As Integer) As Task(Of HandlerPreparation)
        cancel.Cancel()
        Dim finished As Task = Await Task.WhenAny(preparation.Done.Task, Task.Delay(SheetZoomGrace))
        If finished IsNot preparation.Done.Task Then Return Nothing
        Dim failure As Exception = preparation.Failure
        If failure IsNot Nothing Then
            ' 時間切れの後に例外で返った（切断・アクセス拒否など。時間切れとしては覚えない。ほかの読み込みと同じく時間切れを出す）
            If LocationChecker.IsExpected(failure) Then
                AppServices.Log.Write(LogLevel.Info, "プレビューハンドラに渡す前の作業が、時間切れの後に失敗した: " & path & "（" & failure.GetType().Name & "）")
            Else
                AppServices.Log.Write(LogLevel.Error, "プレビューハンドラに渡す前の作業が、時間切れの後に想定外の失敗をした: " & path, failure)
            End If
            Return Nothing
        End If
        If preparation.Checked Is Nothing Then Return Nothing
        If preparation.Zoom Is Nothing OrElse preparation.Zoom.CopyPath Is Nothing Then
            AppServices.SheetZoom.Remember(path, preparation.Checked.Entry.Size, preparation.Checked.Entry.LastWriteTimeUtc, percent, SheetZoomProblem.TimedOut)
            AppServices.Log.Write(LogLevel.Info, "Excel のプレビューの倍率の写しが時間内にできなかったので、元のファイルを渡す: " & path)
        End If
        Return preparation
    End Function

    ''' <summary>使わない作業の写しを、作業が返ったときに消す（時間切れで待たなかった・選択が替わった。UI スレッドの外で）。</summary>
    Private Shared Sub AbandonPreparation(preparation As HandlerPreparation)
        Dim log As ILog = AppServices.Log
        preparation.Done.Task.ContinueWith(
            Sub(done)
                Try
                    Dim zoom As SheetZoomResult = preparation.Zoom
                    If zoom Is Nothing OrElse zoom.CopyPath Is Nothing Then Return
                    SheetZoom.DeleteCopyFolders({SheetZoom.CopyFolderOf(zoom.CopyPath)}, log)
                Catch ex As Exception
                    ' 想定外（記録する。残った写しは次の起動で消える）
                    log.Write(LogLevel.Error, "使わない Excel のプレビューの倍率の写しを消せなかった", ex)
                End Try
            End Sub, TaskScheduler.Default)
    End Sub

    ''' <summary>作っている写しを取り消す。</summary>
    Private Sub CancelSheetZoom()
        If _sheetZoomCancel Is Nothing Then Return
        _sheetZoomCancel.Cancel()
        ' 作業がまだ取り消しの印を見ることがあるので、Dispose しない（待ちの印は使っていない）
        _sheetZoomCancel = Nothing
    End Sub

    ''' <summary>写しの取り消しを用意する（前の写しは取り消す）。</summary>
    Private Function StartSheetZoom() As CancellationTokenSource
        CancelSheetZoom()
        _sheetZoomCancel = New CancellationTokenSource()
        Return _sheetZoomCancel
    End Function

    ''' <summary>写しの作業を終えた（今の取り消しなら外す）。</summary>
    Private Sub EndSheetZoom(cancel As CancellationTokenSource)
        If cancel IsNot Nothing AndAlso _sheetZoomCancel Is cancel Then _sheetZoomCancel = Nothing
    End Sub

    ''' <summary>ハンドラに渡す写しを覚える（今渡しているものにする）。copyPath が Nothing なら元のファイルを渡す。</summary>
    Private Sub UseSheetZoomCopy(copyPath As String)
        If copyPath Is Nothing Then
            _sheetZoomCurrent = Nothing
            Return
        End If
        Dim folder As String = SheetZoom.CopyFolderOf(copyPath)
        If Not _sheetZoomCopies.Contains(folder, StringComparer.OrdinalIgnoreCase) Then _sheetZoomCopies.Add(folder)
        _sheetZoomCurrent = folder
    End Sub

    ''' <summary>
    ''' 今渡している写し以外の写しを、UI スレッドの外で消す（表示の結果を受けたとき・ハンドラの表示を終えるとき・閉じるとき）。消せなかったものは覚えたまま
    ''' 次に試す（閉じた後は試さない。残ったものは次の起動で消える）。
    ''' </summary>
    Private Async Sub DeleteSheetZoomCopies()
        Try
            Dim current As String = _sheetZoomCurrent
            Dim folders As List(Of String) = _sheetZoomCopies.Where(Function(folder) Not String.Equals(folder, current, StringComparison.OrdinalIgnoreCase)).ToList()
            If folders.Count = 0 Then Return
            _sheetZoomCopies.RemoveAll(Function(folder) folders.Contains(folder))
            Dim log As ILog = AppServices.Log
            Dim failed As List(Of String) = Await Task.Run(Function() SheetZoom.DeleteCopyFolders(folders, log))
            If IsDisposed Then Return
            For Each folder As String In failed
                If Not _sheetZoomCopies.Contains(folder, StringComparer.OrdinalIgnoreCase) Then _sheetZoomCopies.Add(folder)
            Next
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない。残った写しは次の起動で消える）
            AppServices.Log.Write(LogLevel.Error, "Excel のプレビューの倍率の写しを消せなかった", ex)
        End Try
    End Sub

    ''' <summary>ハンドラに頼む大きさ（プレビューの入れ物から、倍率の帯を除いたもの）。</summary>
    Private Function HandlerAreaSize() As Size
        Dim area As Size = PreviewPanel.DisplayRectangle.Size
        If _sheetZoomBarShown Then area.Height = Math.Max(0, area.Height - SheetZoomToolStrip.Height)
        Return area
    End Function

    ''' <summary>倍率の帯を出す（今の倍率の表示と一覧の印、わけ〔空ならなし〕。03 §1.1 の (5)）。</summary>
    Private Sub ShowSheetZoomBar(note As String)
        Dim percent As Integer = AppServices.Settings.Preview.SheetZoomPercent
        SheetZoomButton.Text = SheetZoom.Label(percent)
        For Each item As ToolStripMenuItem In SheetZoomButton.DropDownItems.OfType(Of ToolStripMenuItem)()
            item.Checked = PercentOf(item) = percent
        Next
        SheetZoomNoteLabel.Text = note
        SheetZoomNoteLabel.ToolTipText = note
        SheetZoomToolStrip.Visible = True
        _sheetZoomBarShown = True
    End Sub

    ''' <summary>倍率の帯を隠す（ほかのものを出す・プレビューを隠すとき）。</summary>
    Private Sub HideSheetZoomBar()
        If SheetZoomDropDownOpen() Then SheetZoomButton.HideDropDown()
        SheetZoomToolStrip.Visible = False
        _sheetZoomBarShown = False
        SheetZoomNoteLabel.Text = ""
        SheetZoomNoteLabel.ToolTipText = ""
    End Sub

    Private Function SheetZoomDropDownOpen() As Boolean
        Return SheetZoomButton.DropDown IsNot Nothing AndAlso SheetZoomButton.DropDown.Visible
    End Function

    ''' <summary>一覧の項目の倍率（デザイナの Tag）。</summary>
    Private Shared Function PercentOf(item As ToolStripItem) As Integer
        Return Integer.Parse(CStr(item.Tag), NumberStyles.None, CultureInfo.InvariantCulture)
    End Function

    Private Sub SheetZoomButton_DropDownItemClicked(sender As Object, e As ToolStripItemClickedEventArgs) Handles SheetZoomButton.DropDownItemClicked
        Try
            ChooseSheetZoom(PercentOf(e.ClickedItem))
        Catch ex As Exception
            ' 想定外（記録する）
            AppServices.Log.Write(LogLevel.Error, "Excel のプレビューの倍率を替えられなかった", ex)
        End Try
    End Sub

    ''' <summary>
    ''' 倍率を選んだ（02 §6.2）: 替わったら、設定（メモリ。保存は終了のときなど）に書き、開いているエクスプローラウィンドウのすべてで帯を合わせ、ブックを
    ''' 出していれば、その倍率で出し直す。
    ''' </summary>
    Private Sub ChooseSheetZoom(percent As Integer)
        Dim preview As Core.Settings.PreviewSettings = AppServices.Settings.Preview
        If preview.SheetZoomPercent = SheetZoom.Normalize(percent) Then Return
        preview.SheetZoomPercent = percent
        AppServices.Log.Write(LogLevel.Info, "Excel のプレビューの倍率を替えた: " & SheetZoom.Label(preview.SheetZoomPercent))
        For Each window As ExplorerForm In Application.OpenForms.OfType(Of ExplorerForm)().ToList()
            Try
                window.SheetZoomChanged()
            Catch ex As Exception
                ' 想定外（記録して、ほかのウィンドウには効かせる。次に選んだブックから効く）
                AppServices.Log.Write(LogLevel.Error, "Excel のプレビューの倍率を、開いているウィンドウへ渡せなかった", ex)
            End Try
        Next
    End Sub

    ''' <summary>倍率が替わった（このウィンドウか、ほかのウィンドウで選んだ）: 帯を出していれば（ブックを出している・出そうとしている）、出し直す。</summary>
    Friend Sub SheetZoomChanged()
        If IsDisposed OrElse Not _sheetZoomBarShown Then Return
        ShowSheetZoomBar("")
        ReloadPreview()
    End Sub

End Class
