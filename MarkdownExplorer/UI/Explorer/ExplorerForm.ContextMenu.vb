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
            ' キーボードから（Shift+F10・アプリケーションキー。03 §5.1。M3-29）。フォーカスのある項目（選んでいる項目の中の）の位置に出す
            position = KeyboardMenuPosition()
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
    ''' 項目だけ。親フォルダの違う複数など、OS 標準のメニューを出せない選択では、アプリの項目だけのメニュー（<see cref="ShowAppOnlyMenu"/>。M3-27）に回す。
    ''' 何も選んでいなければ出さない。選ばれた項目のうち、アプリで受け持つ動詞（開く・名前の変更・削除・切り取り・
    ''' コピー）はアプリの処理に回し（Enter・F2・Delete・Ctrl+X・Ctrl+C と同じ。名前の変更はシェルのメニューからは働かないため）、ほかはシェルで実行する。
    ''' </summary>
    Private Sub ShowItemContextMenu(position As Point)
        If IsDisposed OrElse IsRenaming() OrElse _showingContextMenu Then Return
        If ItemList.SelectedIndices.Count = 0 Then Return
        ' paths はファイル操作の対象（見出し・未接続の行を除き、入れ子はフォルダだけ）、selected はピン留め・パスのコピーの対象（見出しを除いた、選んだ行の
        ' すべて）
        Dim paths As List(Of String) = SelectedItemsForOperation()
        Dim pinItems As List(Of Tuple(Of String, Boolean)) = SelectedItemsForPin()
        Dim selected As List(Of String) = pinItems.Select(Function(item) item.Item1).ToList()
        ' シェルの項目を実行した後に索引へ反映するフォルダ（選んだフォルダ。中身が変わることがある。M3-56）
        Dim selectedFolders As List(Of String) = pinItems.Where(Function(item) item.Item2).Select(Function(item) item.Item1).ToList()
        ' OS 標準のメニューを出せない選択（親フォルダの違う複数。フォルダとその中の項目、未接続の行を含むときも、選んだ行がそのまま対象にならないので
        ' 同じ扱い）では、アプリの項目だけのメニューを出す（02 §5.5。M3-27）
        If paths.Count = 0 OrElse selected.Count <> paths.Count OrElse
           selected.Select(Function(path) If(FolderPath.GetParent(path), "")).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1 Then
            ShowAppOnlyMenu(position, selected, paths)
            Return
        End If
        ' 親フォルダに直近に届いていなければ、OS 標準のメニューは出さない（UI スレッドで作るので、つながらない場所で画面が止まらないように）。アプリの項目
        ' だけを出し、裏で確かめて、届いたら次の右クリックから OS 標準のメニューを出す（04 §14。M3-28）
        ' 親のない項目（ドライブの直下・共有）は、項目そのものを確かめる
        Dim parent As String = If(FolderPath.GetParent(paths(0)), paths(0))
        If Not IsReachableNow(parent) Then
            MessageLabel.Text = "場所を確かめています（確かめ終えたら、右クリックで OS のメニューを出します）"
            CheckReachabilityLater(parent)
            ShowAppOnlyMenu(position, selected, paths)
            Return
        End If
        Dim folder As String = CurrentFolder
        ' 作っている間（シェル拡張がメッセージを回すことがある）も、2 つ目を作らない
        _showingContextMenu = True
        Dim menu As ShellContextMenu = Nothing
        Dim command As Integer = 0
        Dim appItems As List(Of AppMenuItem) = AppMenuItems(paths)
        Dim showAppOnly As Boolean = False
        Try
            Try
                menu = New ShellContextMenu(Handle, paths, canRename:=paths.Count = 1)
                AppServices.Log.Write(LogLevel.Debug, String.Format(Globalization.CultureInfo.InvariantCulture,
                    "右クリックメニューを作った（{0} 件。IContextMenu {1:F0} ms、QueryContextMenu {2:F0} ms）", paths.Count, menu.CreateMilliseconds, menu.QueryMilliseconds))
                ' アプリの項目を先頭に足す（シェルの「パスのコピー」はアプリの項目と重なるので外す。M3-26）
                menu.RemoveVerb("copyaspath")
                menu.InsertTopItems(appItems.Select(Function(item, order) New KeyValuePair(Of Integer, String)(AppCommandBase + order, item.Text)).ToList())
                _activeContextMenu = menu
                command = menu.Track(Handle, position.X, position.Y)
            Catch ex As Exception
                ' 見つからない・つながらない・長いパスを扱えない・シェル拡張の失敗など（HRESULT によって例外の型が変わるので、すべて受ける）
                AppServices.Log.Write(LogLevel.Warning, "右クリックメニューを出せなかった: " & String.Join(", ", paths), ex)
                If IsDisposed Then Return
                Dim longPathReason As String = ShellPathLimit.Describe(ex, paths)
                If longPathReason IsNot Nothing AndAlso menu Is Nothing Then
                    ' 長いパスで OS 標準のメニューを作れなかった。その旨を知らせて、アプリの項目だけを出す（01 §7.3。M3-29a）
                    MessageLabel.Text = "OS の右クリックメニューを出せません（" & longPathReason & "）"
                    showAppOnly = True
                Else
                    MessageLabel.Text = "右クリックメニューを出せませんでした（" & If(longPathReason, ex.Message) & "）"
                    Return
                End If
            Finally
                _activeContextMenu = Nothing
            End Try
            If showAppOnly Then
                ShowAppOnlyMenu(position, selected, paths)
                Return
            End If
            If command <= 0 OrElse IsDisposed Then Return
            Try
                If command >= AppCommandBase Then
                    ' アプリの項目は、今の選択に効く
                    If Not SelectionUnchanged(paths, folder) Then Return
                    appItems(command - AppCommandBase).Action.Invoke()
                    Return
                End If
                RunShellMenuCommand(menu, command, position, paths, folder, selectedFolders)
            Catch ex As Exception
                AppServices.Log.Write(LogLevel.Warning, "右クリックメニューの項目を実行できなかった: " & String.Join(", ", paths), ex)
                If Not IsDisposed Then MessageLabel.Text = "項目を実行できませんでした（" & If(ShellPathLimit.Describe(ex, paths), ex.Message) & "）"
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
    ''' （メニューを出した項目と違うものを消さないため）。シェルの項目は、メニューを作った項目に効く。実行したら、変わったかもしれないフォルダを索引に
    ''' 反映する（<see cref="ReflectShellCommand"/>）。
    ''' </summary>
    Private Sub RunShellMenuCommand(menu As ShellContextMenu, command As Integer, position As Point, paths As List(Of String), folder As String,
                                    selectedFolders As List(Of String))
        Dim verb As String = menu.VerbOf(command)
        Dim appVerbs As String() = {"open", "rename", "delete", "cut", "copy"}
        If appVerbs.Contains(verb.ToLowerInvariant()) AndAlso Not SelectionUnchanged(paths, folder) Then Return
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
                    ' 何も変えない項目（プロパティ・プログラムから開く）では、フォルダを列挙し直さない
                    If Not {"properties", "openas"}.Contains(verb.ToLowerInvariant()) Then ReflectShellCommand(paths, selectedFolders)
                Catch ex As Exception When IsUserCancel(ex)
                    ' 利用者が取り消した（シェルの確かめで「いいえ」など）
                    AppServices.Log.Write(LogLevel.Info, "右クリックメニューの項目を取り消した: " & name)
                End Try
        End Select
    End Sub

    ''' <summary>
    ''' OS 標準のメニューの項目（貼り付け・送る・圧縮・展開・シェル拡張など）を実行した後に、変わったかもしれないフォルダ（項目の親と、選んだフォルダ）を
    ''' 索引に反映し、表示を新しくする（02 §5.4 の「操作の結果は索引に即時反映する」。監視していないルートでも。M3-56）。シェルが裏で続ける項目（圧縮・
    ''' 展開など）は終わるのが後になるので、3 秒待ってもう一度反映する（それより遅いもの、ほかで切り取った項目を貼り付けたときの移動元のフォルダは、変更の
    ''' 監視・閲覧時補正・スキャンで拾う。07 §1 #250）。
    ''' </summary>
    Private Sub ReflectShellCommand(paths As List(Of String), selectedFolders As List(Of String))
        If paths.Count = 0 Then Return
        Dim folders As New List(Of String) From {If(FolderPath.GetParent(paths(0)), paths(0))}
        folders.AddRange(selectedFolders)
        ReflectInIndex(folders)
        AfterFileOperation(paths)
        Dim later As Task = Task.Delay(TimeSpan.FromSeconds(3)).ContinueWith(Sub(previous) ReflectInIndex(folders), TaskScheduler.Default)
    End Sub

    ''' <summary>
    ''' folder に今、UI スレッドから触れても止まらないとみなせるか（04 §14。M3-28）。固定ドライブ（ローカルのディスク）は止まらないので、いつもよい。
    ''' ネットワーク・取り外せるドライブ・共有は、直近 30 秒以内にバックグラウンドで届いたときだけ（<see cref="AppServices.Reachability"/>。ドライブの種類を
    ''' 見るだけで、ネットワークには触れない）。
    ''' </summary>
    Private Shared Function IsReachableNow(folder As String) As Boolean
        If Not folder.StartsWith("\\", StringComparison.Ordinal) Then
            Try
                If New IO.DriveInfo(folder.Substring(0, 1)).DriveType = IO.DriveType.Fixed Then Return True
            Catch ex As ArgumentException
                Return False
            End Try
        End If
        Return AppServices.Reachability.IsFresh(folder)
    End Function

    ''' <summary>folder に届くかを、場所ごとの関所を通して裏で確かめ、届けば記録する（次の右クリックから OS 標準のメニューを出す。M3-28）。</summary>
    Private Async Sub CheckReachabilityLater(folder As String)
        Try
            Dim result As LocationProbeResult = Await AppServices.Locations.CheckAsync(folder, LocationProbe.OpenTimeout, readInsideUnavailableRoot:=True)
            If result.Status = LocationStatus.Available Then AppServices.Reachability.Record(folder)
            If Not IsDisposed AndAlso MessageLabel.Text.StartsWith("場所を確かめています", StringComparison.Ordinal) Then
                MessageLabel.Text = If(result.Status = LocationStatus.Available, "場所を確かめました（右クリックで OS のメニューを出せます）", "場所にアクセスできません: " & folder)
            End If
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Warning, "右クリックメニューのために場所を確かめられなかった: " & folder, ex)
        End Try
    End Sub

    ''' <summary>
    ''' アプリの項目だけの右クリックメニュー（親フォルダの違う複数など、OS 標準のメニューを出せない選択。02 §5.5。M3-27）。項目はコピー・切り取り・削除・
    ''' パスのコピー・ピン留め／解除で、キーと同じ処理を呼ぶ（コピー・切り取り・削除は見出し・未接続の行を除き、フォルダとその中の項目ならフォルダだけ。
    ''' 操作できる項目がなければ薄く出す）。選ばれたら、メニューを出したときから選択と表示中のフォルダが替わっていないことを確かめてから呼ぶ。
    ''' </summary>
    Private Sub ShowAppOnlyMenu(position As Point, selected As List(Of String), paths As List(Of String))
        If selected.Count = 0 Then Return
        Dim folder As String = CurrentFolder
        Dim pinned As Boolean? = AllPinned(selected)
        Dim actions As New List(Of MethodInvoker) From {
            Sub() CopySelection(cut:=False), Sub() CopySelection(cut:=True), Sub() DeleteSelection(toRecycleBin:=True),
            AddressOf CopySelectionPaths, AddressOf TogglePinForSelection}
        Dim command As Integer
        _showingContextMenu = True
        Try
            Using menu As New PopupMenu()
                menu.Add(1, "コピー" & vbTab & "Ctrl+C", enabled:=paths.Count > 0)
                menu.Add(2, "切り取り" & vbTab & "Ctrl+X", enabled:=paths.Count > 0)
                menu.Add(3, "削除" & vbTab & "Delete", enabled:=paths.Count > 0)
                menu.AddSeparator()
                menu.Add(4, "パスのコピー" & vbTab & "Ctrl+Shift+C")
                menu.Add(5, If(Not pinned.HasValue, "クイックアクセスにピン留め／外す", If(pinned.Value, "クイックアクセスからピン留めを外す", "クイックアクセスにピン留めする")) & vbTab & "Ctrl+Shift+P")
                command = menu.Track(Handle, position.X, position.Y)
            End Using
            If command <= 0 OrElse IsDisposed Then Return
            ' 選択が替わっていたら実行しない（キーと同じ処理は、今の選択に効く）
            Dim current As List(Of String) = SelectedItemsForPin().Select(Function(item) item.Item1).ToList()
            If Not String.Equals(CurrentFolder, folder, StringComparison.OrdinalIgnoreCase) OrElse current.Count <> selected.Count OrElse
               current.Except(selected, StringComparer.OrdinalIgnoreCase).Any() Then
                MessageLabel.Text = "選んでいる項目が替わったので、実行しませんでした"
                Return
            End If
            actions(command - 1).Invoke()
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "右クリックメニュー（アプリの項目だけ）を出せなかった・実行できなかった", ex)
            If Not IsDisposed Then MessageLabel.Text = "右クリックメニューの項目を実行できませんでした（" & ex.Message & "）"
        Finally
            _showingContextMenu = False
        End Try
    End Sub

    ''' <summary>
    ''' メニューを出したときから、選択と表示中のフォルダが替わっていないか（替わっていたら、ステータスバーで知らせて False。アプリの処理は今の選択に効くので、
    ''' メニューを出した項目と違うものに効かせない）。
    ''' </summary>
    Private Function SelectionUnchanged(paths As List(Of String), folder As String) As Boolean
        Dim current As List(Of String) = SelectedItemsForOperation()
        If String.Equals(CurrentFolder, folder, StringComparison.OrdinalIgnoreCase) AndAlso current.Count = paths.Count AndAlso
           Not current.Except(paths, StringComparer.OrdinalIgnoreCase).Any() Then Return True
        MessageLabel.Text = "選んでいる項目が替わったので、実行しませんでした"
        Return False
    End Function

    ''' <summary>アプリの項目の番号の始まり（シェルの項目の範囲の後ろ。M3-26）。</summary>
    Private Const AppCommandBase As Integer = CInt(ShellContextMenu.LastCommandId) + 1

    ''' <summary>右クリックメニューのアプリの項目（表示の文字と、呼ぶ処理。M3-26）。</summary>
    Private NotInheritable Class AppMenuItem

        Friend Sub New(text As String, action As MethodInvoker)
            Me.Text = text
            Me.Action = action
        End Sub

        Friend ReadOnly Property Text As String
        Friend ReadOnly Property Action As MethodInvoker

    End Class

    ''' <summary>
    ''' 右クリックメニューの先頭に足すアプリの項目（02 §5.5。M3-26）。既にある処理（ショートカットキーと同じ）を呼ぶだけの項目: ピン留め／解除、パスのコピー、
    ''' ビューワで開く（Markdown 1 つ）、外部エディタで開く（ファイル 1 つ）、ターミナルで開く、場所を開く（検索結果の 1 つ）、新しいタブで開く（フォルダ 1 つ。
    ''' M4-20）、新しいウィンドウで開く（フォルダ・Markdown 1 つ）。キーがあるものは、表示の文字の後ろに出す。
    ''' </summary>
    Private Function AppMenuItems(paths As List(Of String)) As List(Of AppMenuItem)
        Dim items As New List(Of AppMenuItem)()
        Dim one As Boolean = paths.Count = 1
        Dim target As Tuple(Of String, Boolean) = If(one, TerminalTarget(), Nothing)
        Dim isFolder As Boolean = target IsNot Nothing AndAlso target.Item2
        Dim isMarkdown As Boolean = target IsNot Nothing AndAlso Not target.Item2 AndAlso IsMarkdownName(IO.Path.GetFileName(target.Item1))
        Dim pinned As Boolean? = AllPinned(paths)
        items.Add(New AppMenuItem(If(Not pinned.HasValue, "クイックアクセスにピン留め／外す", If(pinned.Value, "クイックアクセスからピン留めを外す", "クイックアクセスにピン留めする")) & vbTab & "Ctrl+Shift+P", AddressOf TogglePinForSelection))
        items.Add(New AppMenuItem("パスのコピー" & vbTab & "Ctrl+Shift+C", AddressOf CopySelectionPaths))
        If one AndAlso isMarkdown Then
            items.Add(New AppMenuItem("ビューワで開く" & vbTab & "Enter", AddressOf OpenFocusedSelection))
            ' OS のメニューの「開く」はビューワに回すので、関連付けたアプリで開く項目を別に置く（02 §5.3・§5.5。M3-52）
            Dim markdown As String = target.Item1
            items.Add(New AppMenuItem("関連付けられたアプリで開く", Sub() OpenWithAssociatedApp(markdown)))
        End If
        If one AndAlso target IsNot Nothing AndAlso Not isFolder Then items.Add(New AppMenuItem("外部エディタで開く" & vbTab & "Ctrl+Shift+E", AddressOf OpenSelectionInEditor))
        items.Add(New AppMenuItem("ターミナルで開く" & vbTab & "Ctrl+Shift+T", AddressOf OpenTerminal))
        If one AndAlso IsShowingResults Then items.Add(New AppMenuItem("場所を開く" & vbTab & "Ctrl+Enter", Sub() OpenSelectedResult(location:=True)))
        ' 行の番号は、実行するときに引き直す（メニューを出している間に並びが替わっても、選んでいる項目を開く）。フォルダ表示の Ctrl+Enter は、フォルダなら
        ' 新しいタブ、Markdown なら新しいビューワ
        Dim newPlaceKey As String = If(IsShowingResults, "", vbTab & "Ctrl+Enter")
        If one AndAlso isFolder Then items.Add(New AppMenuItem("新しいタブで開く" & newPlaceKey, Sub() OpenIndexElsewhere(FocusedSelectedIndex(), newTab:=True)))
        If one AndAlso (isFolder OrElse isMarkdown) Then
            items.Add(New AppMenuItem("新しいウィンドウで開く" & If(isMarkdown, newPlaceKey, ""), Sub() OpenIndexElsewhere(FocusedSelectedIndex(), newTab:=False)))
        End If
        ' 索引のルートの中のフォルダ 1 つ（M3-26a）
        Dim service As Core.Index.IndexService = AppServices.Index
        If one AndAlso isFolder AndAlso service IsNot Nothing AndAlso service.IsInsideRoot(target.Item1) Then
            Dim folder As String = target.Item1
            items.Add(New AppMenuItem("このフォルダ以下を再スキャン", Sub() RescanFolderInIndex(folder)))
        End If
        ' 索引のルートの中の項目 1 つ（ルートそのものは除く。ルートは設定の「ルート」で外す。設定を保存できない起動では出さない。M3-26b）
        If one AndAlso target IsNot Nothing AndAlso service IsNot Nothing AndAlso AppServices.CanSaveSettings Then
            Dim parent As String = FolderPath.GetParent(target.Item1)
            If parent IsNot Nothing AndAlso service.IsInsideRoot(parent) Then
                Dim path As String = target.Item1
                items.Add(New AppMenuItem("索引から除外...", Sub() DraftExcludeRule(path)))
            End If
        End If
        Return items
    End Function

    ''' <summary>
    ''' Markdown を、Windows でその拡張子に関連付けたアプリで開く（右クリックの「関連付けられたアプリで開く」。02 §5.3・§5.5。M3-52）。開いたら利用として
    ''' 数える。関連付けがこのアプリなら、2 つ目の起動が動いているこのアプリに渡し、ビューワで開く。開けなければ、その旨をステータスバーに出す。
    ''' </summary>
    Private Async Sub OpenWithAssociatedApp(path As String)
        Try
            Await ShellLauncher.OpenAsync(path, Handle)
            AppServices.RecordUsage(path, False)
        Catch ex As Exception
            ' Win32Exception は想定内（ない・アクセス拒否・関連付けの失敗など）
            AppServices.Log.Write(If(TypeOf ex Is ComponentModel.Win32Exception, LogLevel.Warning, LogLevel.Error), "関連付けられたアプリで開けなかった: " & path, ex)
            If Not IsDisposed Then MessageLabel.Text = "開けません: " & IO.Path.GetFileName(path) & "（" & If(ShellPathLimit.Describe(ex, {path}), ex.Message) & "）"
        End Try
    End Sub

    ''' <summary>
    ''' 設定ウィンドウの索引のページの「除外ルール」タブを開き、path を完全除外のルールとして入力した状態にする（右クリックの「索引から除外...」。02 §5.5。
    ''' M3-26b）。種類（中身を除外など）は利用者が選び直せる。足すのは「追加」、当てるのは OK・適用（ふだんのルールの追加と同じく、その場で確かめ、影響を
    ''' 受けるルートの再スキャンを確かめる）。
    ''' </summary>
    Private Sub DraftExcludeRule(path As String)
        Dim host As HostForm = My.Application.Host
        If host IsNot Nothing Then host.OpenSettingsWindow(ruleTarget:=path)
    End Sub

    ''' <summary>
    ''' フォルダ folder の配下を、索引で再スキャンする（右クリックの「このフォルダ以下を再スキャン」。02 §2.5。M3-26a）。索引のサービスの作業のスレッドで行い、
    ''' 終わったら結果をステータスバーに出し、本文索引に突き合わせを頼む（ルートのスキャンの後と同じ）。ルートそのものなら、ルートの再スキャンを予約する。
    ''' </summary>
    Private Async Sub RescanFolderInIndex(folder As String)
        Dim service As Core.Index.IndexService = AppServices.Index
        If service Is Nothing OrElse IsDisposed Then Return
        MessageLabel.Text = "このフォルダ以下を再スキャンしています: " & folder
        Try
            Dim result As Core.Index.FolderRescanResult = Await service.RescanFolderAsync(folder)
            If IsDisposed Then Return
            Select Case result.Outcome
                Case Core.Index.FolderRescanOutcome.Rescanned
                    MessageLabel.Text = String.Format(Globalization.CultureInfo.CurrentCulture, "再スキャンしました（追加 {0:N0}・更新 {1:N0}・削除 {2:N0}）: {3}",
                                                      result.Scan.EntryCount, result.Scan.UpdatedCount, result.Scan.RemovedCount, folder)
                    If result.Scan.EntryCount + result.Scan.UpdatedCount + result.Scan.RemovedCount > 0 AndAlso AppServices.FullText IsNot Nothing Then AppServices.FullText.RequestReconcile()
                Case Core.Index.FolderRescanOutcome.RootQueued
                    MessageLabel.Text = "ルートの再スキャンを予約しました: " & folder
                Case Else
                    MessageLabel.Text = "再スキャンできませんでした（索引の外・未接続・列挙できないなど）: " & folder
            End Select
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "このフォルダ以下を再スキャンできなかった: " & folder, ex)
            If Not IsDisposed Then MessageLabel.Text = "再スキャンできませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>
    ''' paths がすべてピン留めされているか（サイドバーに出しているピンで見る。ファイルには触れない）。割り当てたドライブ・共有の項目は、ピンの表記が索引の
    ''' ルートの表記にそろえてあり（07 §1 #71）、そろえるにはネットワークを引くので UI スレッドでは比べられない。そのときは Nothing（「ピン留め／解除」と出す）。
    ''' </summary>
    Private Function AllPinned(paths As List(Of String)) As Boolean?
        If _pinsNode Is Nothing OrElse paths.Count = 0 Then Return False
        If paths.Any(AddressOf IsNetworkLocation) Then Return Nothing
        Dim pinned As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        CollectPinnedPaths(_pinsNode, pinned)
        Return paths.All(Function(path) pinned.Contains(If(FolderPath.Normalize(path), path)))
    End Function

    ''' <summary>path が共有か、割り当てたネットワークのドライブにあるか（ドライブの種類だけを見る。ネットワークには触れない）。</summary>
    Private Shared Function IsNetworkLocation(path As String) As Boolean
        If path.StartsWith("\\", StringComparison.Ordinal) Then Return True
        Try
            Return New IO.DriveInfo(path.Substring(0, 1)).DriveType = IO.DriveType.Network
        Catch ex As ArgumentException
            Return True
        End Try
    End Function

    Private Sub CollectPinnedPaths(node As TreeNode, pinned As HashSet(Of String))
        For Each child As TreeNode In node.Nodes
            If IsPinNode(child) Then
                Dim entry As SidebarEntry = DirectCast(child.Tag, SidebarEntry)
                pinned.Add(If(FolderPath.Normalize(entry.Path), entry.Path))
            End If
            CollectPinnedPaths(child, pinned)
        Next
    End Sub

    ''' <summary>右クリックメニューの空打ちを始めた（プロセスで 1 回だけ。シェル拡張の DLL はプロセスで共有するため）。</summary>
    Private Shared _contextMenuWarmedUp As Integer

    ''' <summary>
    ''' 最初の右クリックは、シェル拡張の読み込みで 0.6〜0.8 秒かかる（2 回目からは 0.15〜0.2 秒。技術検証 T5 の M0-21、M3-24 で測った）。起動して最初に
    ''' フォルダを出したら、少し待ってから、そのフォルダの最初のファイル（クラウドのみのものは除く。なければフォルダ自身）の右クリックメニューを、呼ぶたびに
    ''' 作る STA スレッドで作って捨てる（UI スレッドで行うと、その間画面が止まるため）。失敗は記録するだけ。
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
        ' 利用者の操作でないので、クラウドのみのファイルは使わない（シェル拡張が中身を読んでダウンロードさせないように。M3-54）
        Dim file As FileEntry = contents.FirstLocalFile()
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

    ''' <summary>
    ''' キーボードから右クリックメニューを出す位置（スクリーン座標）。フォーカスのある項目（選んでいる項目の中の。なければ選んでいる最初の項目）の名前の
    ''' 少し右下（標準エクスプローラと同じ）。見えていなければ見える位置へ動かす。選んでいなければ一覧の左上。
    ''' </summary>
    Private Function KeyboardMenuPosition() As Point
        Dim index As Integer = FocusedSelectedIndex()
        If index < 0 Then Return ItemList.PointToScreen(New Point(LogicalToDeviceUnits(8), LogicalToDeviceUnits(8)))
        ItemList.EnsureVisible(index)
        Dim bounds As Rectangle = ItemList.GetItemRect(index, ItemBoundsPortion.Label)
        Return ItemList.PointToScreen(New Point(bounds.Left + LogicalToDeviceUnits(16), bounds.Bottom))
    End Function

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
