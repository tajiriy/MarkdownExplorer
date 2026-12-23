Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウが、実体のないもの（メール・添付ファイル・ブラウザの画像など）と画像（名前のないもの）を受け取る（02 §5.4 の「アプリへのドロップ」と
' 貼り付け。04 §14。M4-156・M4-157）: 元のアプリから読み取って一時フォルダ（04 §11）に書き、OS のファイル操作で入る先へコピーする。ドロップ
' （ExplorerForm.Drop.vb）と貼り付け（Ctrl+V・空いた所のメニューの「貼り付け」）が使う。XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>
    ''' クリップボードに、ファイル・実体のないもの・画像（文字もあるものを除く）のどれかの形があるか（空いた所のメニューの「貼り付け」を選べるか。02 §5.4。
    ''' M4-157）。形があるかだけを見る（中身は貼り付けを押してから読む）。ほかのアプリがクリップボードを開いたまま・入れたアプリが応えないときは、押してから
    ''' 知らせるので True。
    ''' </summary>
    Private Shared Function ClipboardCanPaste() As Boolean
        Try
            Return Clipboard.ContainsFileDropList() OrElse DropPayload.HasReceivableFormat(Clipboard.GetDataObject())
        Catch ex As Runtime.InteropServices.ExternalException
            Return True
        End Try
    End Function

    ''' <summary>
    ''' クリップボードにファイルがないときの貼り付け（02 §5.4。M4-157）: data（クリップボードの中身）の実体のないもの・画像を、フォルダ target に作る。文字も
    ''' あるときは画像として扱わない（Excel のセルのコピーなど。07 §1 の 419）。matchPath はクイックアクセスの項目の照合用の表記（M4-158）。
    ''' </summary>
    Private Sub PasteReceived(data As IDataObject, target As String, matchPath As String)
        Dim folder As String = FolderPath.Normalize(target)
        If folder Is Nothing Then
            MessageLabel.PlainText = "ここには貼り付けられません"
            Return
        End If
        ' クリップボードの中身は、入れたアプリの作りしだい。想定外の例外は記録して知らせる（貼り付けの Async Sub の外へ出さない）
        Try
            Dim payload As DropPayload = InspectDrop(data)
            If payload.Kind = DropPayloadKind.Virtual Then
                ReceiveVirtual(ActivePane, payload, folder, matchPath, fromClipboard:=True)
            ElseIf payload.Kind = DropPayloadKind.Image AndAlso Not payload.HasText Then
                ReceiveImage(ActivePane, payload, folder, matchPath, fromClipboard:=True)
            Else
                MessageLabel.PlainText = "貼り付けるファイルがありません"
            End If
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "クリップボードの中身を貼り付ける途中で想定外のエラー: " & folder, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "貼り付けられませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>
    ''' 実体のないもの（メール・添付ファイル・ブラウザの画像など）を、一時フォルダへ書き出してから、フォルダ target へのコピーを始める（02 §5.4）。書き出しは、
    ''' 元のアプリが落とした間にしか渡さないことがあるので、DragDrop・貼り付けの中（UI スレッド）で行い、その間は待ちのカーソルを出す（04 §14）。
    ''' fromClipboard は貼り付けか（クリップボードからは中身を渡さないことがある〔技術検証 T12〕ので、どれも読めなければ「クリップボードの中身を読めませんでした」）。
    ''' matchPath はクイックアクセスの項目の照合用の表記（M4-158）。
    ''' </summary>
    Private Sub ReceiveVirtual(pane As ExplorerPane, payload As DropPayload, target As String, matchPath As String, fromClipboard As Boolean)
        Dim runTemp As String = AppServices.RunTempFolder
        If runTemp Is Nothing Then Return
        Dim what As String = If(fromClipboard, "クリップボードの項目", "落とした項目")
        Dim temp As String = DropPayload.NewTempFolder(runTemp)
        Dim written As VirtualWriteResult
        Dim savedCursor As Cursor = Cursor.Current
        Cursor.Current = Cursors.WaitCursor
        Try
            written = payload.WriteVirtual(temp, AppServices.Log)
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
            ' 一時フォルダを作れない（項目ごとの失敗は結果に入る）
            AppServices.Log.Write(LogLevel.Warning, "受け取った中身を書き出す一時フォルダを作れなかった: " & temp, ex)
            MessageLabel.PlainText = what & "を受け取れませんでした（" & ex.Message & "）"
            DropPayload.DeleteTempLater(temp, AppServices.Log)
            Return
        Catch ex As Exception
            ' 想定外（元のアプリの応えが壊れているなど）。書き出した分を消してから、記録して知らせる
            AppServices.Log.Write(LogLevel.Error, "受け取った中身を書き出す途中で想定外のエラー: " & temp, ex)
            MessageLabel.PlainText = what & "を受け取れませんでした（ログを確認してください）"
            DropPayload.DeleteTempLater(temp, AppServices.Log)
            Return
        Finally
            Cursor.Current = savedCursor
        End Try
        Dim skipped As Integer = written.Refused.Count + written.Failed.Count
        If written.TopLevel.Count = 0 Then
            If written.Failed.Count = 0 Then
                MessageLabel.PlainText = what & "を受け取れませんでした（入る先の外を指す名前です）"
            ElseIf fromClipboard Then
                MessageLabel.PlainText = "クリップボードの中身を読めませんでした"
            Else
                MessageLabel.PlainText = what & "を受け取れませんでした（元のアプリが中身を渡しませんでした。ログを確認してください）"
            End If
            DropPayload.DeleteTempLater(temp, AppServices.Log)
            Return
        End If
        Dim items As New List(Of String)(written.TopLevel)
        Try
            ' ドロップでは、DoDragDrop の中で始めない
            BeginInvoke(New MethodInvoker(Sub() CopyReceivedItems(pane, items, target, matchPath, temp, skipped)))
        Catch ex As InvalidOperationException
            ' ウィンドウのハンドルがない（閉じた）。書き出した分を消す
            AppServices.Log.Write(LogLevel.Info, "閉じたので、受け取った項目をコピーしなかった: " & temp, ex)
            DropPayload.DeleteTempLater(temp, AppServices.Log)
        End Try
    End Sub

    ''' <summary>
    ''' 画像（名前のないもの）を、「yyyyMMdd-HHmmss.png」（落とした・貼り付けた時刻）でフォルダ target に作る（02 §5.4）。画像のデータは、ここ（DragDrop・
    ''' 貼り付けの中）で読み取る。名前を決めて PNG に書くのと、入る先へのコピーは後から。fromClipboard は貼り付けか（知らせの言い方だけ）。matchPath は
    ''' クイックアクセスの項目の照合用の表記（M4-158）。
    ''' </summary>
    Private Sub ReceiveImage(pane As ExplorerPane, payload As DropPayload, target As String, matchPath As String, fromClipboard As Boolean)
        Dim time As DateTime = DateTime.Now
        Dim failed As String = If(fromClipboard, "クリップボードの画像を読めませんでした", "落とした画像を受け取れませんでした")
        Dim image As DroppedImage
        Try
            image = payload.ReadImage()
        Catch ex As Runtime.InteropServices.ExternalException
            AppServices.Log.Write(LogLevel.Warning, "受け取った画像を読めなかった", ex)
            MessageLabel.PlainText = failed
            Return
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidCastException OrElse
                                   TypeOf ex Is OutOfMemoryException
            ' 元のアプリの渡した中身が壊れている・大きすぎる（想定内。記録して知らせる）
            AppServices.Log.Write(LogLevel.Warning, "受け取った画像の中身を読めなかった", ex)
            MessageLabel.PlainText = failed
            Return
        End Try
        If image Is Nothing Then
            AppServices.Log.Write(LogLevel.Warning, "受け取った画像が読める形でなかった")
            MessageLabel.PlainText = failed
            Return
        End If
        BeginInvoke(New MethodInvoker(Sub() SaveReceivedImage(pane, image, target, matchPath, time)))
    End Sub

    ''' <summary>
    ''' 受け取った画像 image を PNG にして、フォルダ target に「yyyyMMdd-HHmmss.png」（time の日時。同じ名前があれば「 (2)」…）で作る（02 §5.4）。一時フォルダに
    ''' 書いてから、OS のファイル操作でコピーする。名前を決めるのと PNG にするのは UI スレッドの外で。入る先に届かなければ何もせずに知らせる。
    ''' </summary>
    Private Async Sub SaveReceivedImage(pane As ExplorerPane, image As DroppedImage, target As String, matchPath As String, time As DateTime)
        Dim runTemp As String = AppServices.RunTempFolder
        If runTemp Is Nothing OrElse IsDisposed Then Return
        Dim temp As String = DropPayload.NewTempFolder(runTemp)
        Dim holding As Boolean = False
        Try
            If FileOperationBusy() Then
                MessageLabel.PlainText = "ほかのファイル操作の途中なので、画像を作りませんでした"
                Return
            End If
            _operations.Begin(OperationKind.Checking)
            holding = True
            target = Await ResolveDropFolderAsync(target, matchPath)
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
                MessageLabel.PlainText = "同じ名前の画像が多すぎるので、作りませんでした"
                Return
            End If
            _operations.Finish(OperationKind.Checking)
            holding = False
            Await CopyFromTempAsync(pane, New List(Of String) From {file}, target, 0)
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
            ' PNG にできない・一時フォルダに書けない
            AppServices.Log.Write(LogLevel.Warning, "受け取った画像を書き出せなかった: " & temp, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "画像を作れませんでした（" & ex.Message & "）"
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "受け取った画像を作る途中で想定外のエラー: " & target, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "画像を作れませんでした（ログを確認してください）"
        Finally
            If holding Then _operations.Finish(OperationKind.Checking)
            DropPayload.DeleteTempLater(temp, AppServices.Log)
        End Try
    End Sub

    ''' <summary>
    ''' 受け取って一時フォルダ temp に書き出した items を、フォルダ target へコピーする（02 §5.4）。skipped は受け取れなかった項目の数（知らせに足す）。入る先に
    ''' 届かなければ何もせずに知らせる。コピーを終えたら（取り消し・失敗でも）一時フォルダを消す。
    ''' </summary>
    Private Async Sub CopyReceivedItems(pane As ExplorerPane, items As List(Of String), target As String, matchPath As String, temp As String, skipped As Integer)
        Dim holding As Boolean = False
        Try
            If IsDisposed Then Return
            If FileOperationBusy() Then
                MessageLabel.PlainText = "ほかのファイル操作の途中なので、受け取った項目を作りませんでした"
                Return
            End If
            _operations.Begin(OperationKind.Checking)
            holding = True
            target = Await ResolveDropFolderAsync(target, matchPath)
            If Not Await CheckShortcutFolderAsync(target, CancellationToken.None) Then Return
            _operations.Finish(OperationKind.Checking)
            holding = False
            Await CopyFromTempAsync(pane, items, target, skipped)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "受け取った項目をコピーする途中で想定外のエラー: " & target, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "受け取った項目を作れませんでした（ログを確認してください）"
        Finally
            If holding Then _operations.Finish(OperationKind.Checking)
            DropPayload.DeleteTempLater(temp, AppServices.Log)
        End Try
    End Sub

    ''' <summary>
    ''' 一時フォルダの items を、フォルダ target へ OS のファイル操作でコピーし（同じ名前があれば OS の競合の確かめ）、索引に反映する（02 §5.4）。skipped が
    ''' あれば、終えた知らせに受け取れなかった数を足す。
    ''' </summary>
    Private Async Function CopyFromTempAsync(pane As ExplorerPane, items As List(Of String), target As String, skipped As Integer) As Task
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
        AfterFileOperation(ShownPaneOr(pane), New List(Of String)())
    End Function

End Class
