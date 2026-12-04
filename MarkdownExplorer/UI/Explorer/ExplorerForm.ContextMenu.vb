Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウの右クリックメニュー（02 §5.5、04 §9・§14。M3-24〜）。一覧の右クリック（とキーボードのメニューのキー）で一覧が受ける
' WM_CONTEXTMENU を、一覧の窓プロシージャに差し込んで受ける（一覧は設計画面の ListView のままにする。フォームへ回ってくる WM_CONTEXTMENU は、途中の
' 親の窓に置き換わっていて、一覧からのものと見分けられない）。OS 標準のメニューは COM のオブジェクトなので、UI スレッドで作って出す（04 §14）。
' XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    Private Const WM_CONTEXTMENU As Integer = &H7B

    ''' <summary>出している OS 標準のメニュー（出している間だけ。フォームの WndProc から、サブメニューのメッセージを渡す。M3-25）。</summary>
    Private _activeContextMenu As ShellContextMenu

    ''' <summary>一覧の WM_CONTEXTMENU を受ける差し込み（一覧の窓を作り直したら、差し込み直す）。</summary>
    Private _listContextMenuHook As ListContextMenuHook

    ''' <summary>一覧の窓プロシージャに差し込んで、WM_CONTEXTMENU だけを受ける（ほかはそのまま一覧へ）。</summary>
    Private NotInheritable Class ListContextMenuHook
        Inherits NativeWindow

        Private ReadOnly _owner As ExplorerForm

        Public Sub New(owner As ExplorerForm, list As ListView)
            _owner = owner
            AssignHandle(list.Handle)
        End Sub

        Protected Overrides Sub WndProc(ByRef m As Message)
            If m.Msg = WM_CONTEXTMENU AndAlso _owner.HandleListContextMenu(m) Then Return
            MyBase.WndProc(m)
        End Sub

    End Class

    Private Sub HookListContextMenu(sender As Object, e As EventArgs) Handles ItemList.HandleCreated
        _listContextMenuHook = New ListContextMenuHook(Me, ItemList)
    End Sub

    ''' <summary>
    ''' 一覧の WM_CONTEXTMENU（m.WParam が一覧）なら、右クリックメニューを出して True。lParam はスクリーン座標（キーボードからなら -1）。
    ''' </summary>
    Private Function HandleListContextMenu(ByRef m As Message) As Boolean
        If m.Msg <> WM_CONTEXTMENU OrElse Not ItemList.IsHandleCreated OrElse m.WParam <> ItemList.Handle Then Return False
        Dim value As Long = m.LParam.ToInt64()
        Dim position As Point
        If value = -1 OrElse value = &HFFFFFFFFL Then
            ' キーボードから（M3-29 で、フォーカスのある項目の位置に出す）
            position = Cursor.Position
        Else
            ' 座標は符号付きの 16 ビット（左・上のモニターでは負になる）
            position = New Point(SignedWord(value And &HFFFFL), SignedWord((value >> 16) And &HFFFFL))
            ' 右クリックした所が、選んでいる項目の上でなければ出さない（空いた所では、前に選んだ項目のメニューを出さない。一覧は右クリックした項目を選ぶ）
            Dim hit As ListViewHitTestInfo = ItemList.HitTest(ItemList.PointToClient(position))
            If hit.Item Is Nothing OrElse Not ItemList.SelectedIndices.Contains(hit.Item.Index) Then Return True
        End If
        ShowItemContextMenu(position)
        Return True
    End Function

    ''' <summary>
    ''' 選んでいる項目の、OS 標準の右クリックメニューを出す（02 §5.5。M3-24）。対象は削除と同じ選び方（見出し・未接続の行は除く）で、同じフォルダの中の
    ''' 項目だけ（親フォルダの違う複数は M3-27）。何も選んでいなければ出さない。選ばれた項目のうち、アプリで受け持つ動詞（開く・名前の変更・削除・切り取り・
    ''' コピー）はアプリの処理に回し（Enter・F2・Delete・Ctrl+X・Ctrl+C と同じ。名前の変更はシェルのメニューからは働かないため）、ほかはシェルで実行する。
    ''' </summary>
    Private Sub ShowItemContextMenu(position As Point)
        If IsDisposed OrElse IsRenaming() OrElse _showingContextMenu Then Return
        Dim paths As List(Of String) = SelectedItemsForOperation()
        If paths.Count = 0 Then Return
        If paths.Select(Function(path) If(FolderPath.GetParent(path), "")).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1 Then Return
        Dim folder As String = CurrentFolder
        ' 作っている間（シェル拡張がメッセージを回すことがある）も、2 つ目を作らない
        _showingContextMenu = True
        Dim menu As ShellContextMenu = Nothing
        Dim command As Integer = 0
        Try
            Try
                menu = New ShellContextMenu(Handle, paths, canRename:=paths.Count = 1)
                AppServices.Log.Write(LogLevel.Debug, String.Format(Globalization.CultureInfo.InvariantCulture,
                    "右クリックメニューを作った（{0} 件。IContextMenu {1:F0} ms、QueryContextMenu {2:F0} ms）", paths.Count, menu.CreateMilliseconds, menu.QueryMilliseconds))
                _activeContextMenu = menu
                command = menu.Track(Handle, position.X, position.Y)
            Catch ex As Exception
                ' 見つからない・つながらない・シェル拡張の失敗など（HRESULT によって例外の型が変わるので、すべて受ける）
                AppServices.Log.Write(LogLevel.Warning, "右クリックメニューを出せなかった: " & String.Join(", ", paths), ex)
                If Not IsDisposed Then MessageLabel.Text = "右クリックメニューを出せませんでした（" & ex.Message & "）"
                Return
            Finally
                _activeContextMenu = Nothing
            End Try
            If command <= 0 OrElse IsDisposed Then Return
            Try
                RunShellMenuCommand(menu, command, position, paths, folder)
            Catch ex As Exception
                AppServices.Log.Write(LogLevel.Warning, "右クリックメニューの項目を実行できなかった: " & String.Join(", ", paths), ex)
                If Not IsDisposed Then MessageLabel.Text = "項目を実行できませんでした（" & ex.Message & "）"
            End Try
        Finally
            _showingContextMenu = False
            If menu IsNot Nothing Then menu.Dispose()
        End Try
    End Sub

    ''' <summary>右クリックメニューを作って出している（作る前から、選ばれた項目を実行し終えるまで）。</summary>
    Private _showingContextMenu As Boolean

    ''' <summary>
    ''' OS 標準のメニューで選ばれた項目を実行する。アプリで受け持つ動詞はアプリの処理に回し、ほかはシェルで実行する（利用者が取り消したときは何もしない）。
    ''' アプリの処理は今の選択に効くので、メニューを出している間に選択・表示中のフォルダが替わっていたら（変更の監視による読み直しなど）、実行せずに知らせる
    ''' （メニューを出した項目と違うものを消さないため）。シェルの項目は、メニューを作った項目に効く。
    ''' </summary>
    Private Sub RunShellMenuCommand(menu As ShellContextMenu, command As Integer, position As Point, paths As List(Of String), folder As String)
        Dim verb As String = menu.VerbOf(command)
        Dim appVerbs As String() = {"open", "rename", "delete", "cut", "copy"}
        If appVerbs.Contains(verb.ToLowerInvariant()) Then
            Dim current As List(Of String) = SelectedItemsForOperation()
            If Not String.Equals(CurrentFolder, folder, StringComparison.OrdinalIgnoreCase) OrElse current.Count <> paths.Count OrElse
               current.Except(paths, StringComparer.OrdinalIgnoreCase).Any() Then
                MessageLabel.Text = "選んでいる項目が替わったので、実行しませんでした"
                Return
            End If
        End If
        Select Case verb.ToLowerInvariant()
            Case "open"
                OpenFocusedSelection()
            Case "rename"
                ' メニューが閉じてから編集を始める
                BeginInvoke(New MethodInvoker(AddressOf BeginRename))
            Case "delete"
                DeleteSelection(toRecycleBin:=True)
            Case "cut"
                CopySelection(cut:=True)
            Case "copy"
                CopySelection(cut:=False)
            Case Else
                Dim name As String = If(verb.Length = 0, "（動詞なし " & command.ToString(Globalization.CultureInfo.InvariantCulture) & "）", verb)
                Try
                    menu.Invoke(Handle, command, position.X, position.Y)
                    AppServices.Log.Write(LogLevel.Info, "右クリックメニューの項目を実行した: " & name)
                Catch ex As Exception When IsUserCancel(ex)
                    ' 利用者が取り消した（シェルの確かめで「いいえ」など）
                    AppServices.Log.Write(LogLevel.Info, "右クリックメニューの項目を取り消した: " & name)
                End Try
        End Select
    End Sub

    ''' <summary>右クリックメニューの空打ちを始めた（プロセスで 1 回だけ。シェル拡張の DLL はプロセスで共有するため）。</summary>
    Private Shared _contextMenuWarmedUp As Integer

    ''' <summary>
    ''' 最初の右クリックは、シェル拡張の読み込みで 0.6〜0.8 秒かかる（2 回目からは 0.15〜0.2 秒。技術検証 T5 の M0-21、M3-24 で測った）。起動して最初に
    ''' フォルダを出したら、少し待ってから、そのフォルダの最初のファイル（なければフォルダ自身）の右クリックメニューを、呼ぶたびに作る STA スレッドで作って
    ''' 捨てる（UI スレッドで行うと、その間画面が止まるため）。失敗は記録するだけ。
    ''' </summary>
    Private Sub WarmUpContextMenu(contents As FolderContents)
        If contents Is Nothing OrElse String.IsNullOrEmpty(contents.Path) Then Return
        If Threading.Interlocked.Exchange(_contextMenuWarmedUp, 1) <> 0 Then Return
        ' 固定ドライブのフォルダだけ（ネットワーク・取り外せるドライブでは、裏のスレッドでも長く待つことがあるので、空打ちしない。次の起動に回す）
        If contents.Path.StartsWith("\\", StringComparison.Ordinal) Then
            Threading.Interlocked.Exchange(_contextMenuWarmedUp, 0)
            Return
        End If
        Try
            If New IO.DriveInfo(contents.Path.Substring(0, 1)).DriveType <> IO.DriveType.Fixed Then
                Threading.Interlocked.Exchange(_contextMenuWarmedUp, 0)
                Return
            End If
        Catch ex As ArgumentException
            Return
        End Try
        Dim file As FileEntry = contents.Entries.FirstOrDefault(Function(entry) Not entry.IsDirectory)
        Dim target As String = If(file Is Nothing, contents.Path, IO.Path.Combine(contents.Path, file.Name))
        If FolderPath.GetParent(target) Is Nothing Then Return
        Task.Delay(1000).ContinueWith(
            Function(previous) StaWorker.RunAsync("ShellContextMenuWarmUp",
                Function()
                    Dim watch As Stopwatch = Stopwatch.StartNew()
                    Using menu As New ShellContextMenu(IntPtr.Zero, {target}, canRename:=False)
                    End Using
                    Return watch.Elapsed.TotalMilliseconds
                End Function).ContinueWith(
                    Sub(done)
                        If done.IsFaulted Then
                            AppServices.Log.Write(LogLevel.Info, "右クリックメニューの空打ちができなかった: " & target, done.Exception.GetBaseException())
                        Else
                            AppServices.Log.Write(LogLevel.Debug, String.Format(Globalization.CultureInfo.InvariantCulture, "右クリックメニューを空打ちした（{0:F0} ms）", done.Result))
                        End If
                    End Sub), TaskScheduler.Default)
    End Sub

    ''' <summary>16 ビットの値を、符号付きとして読む。</summary>
    Private Shared Function SignedWord(word As Long) As Integer
        Return If(word > &H7FFFL, CInt(word - &H10000L), CInt(word))
    End Function

    ''' <summary>ex が、利用者の取り消し（ERROR_CANCELLED・E_ABORT・COPYENGINE_E_USER_CANCELLED）か。</summary>
    Private Shared Function IsUserCancel(ex As Exception) As Boolean
        Dim result As Integer = ex.HResult
        Return result = &H800704C7 OrElse result = &H80004004 OrElse result = &H80270000
    End Function

End Class
