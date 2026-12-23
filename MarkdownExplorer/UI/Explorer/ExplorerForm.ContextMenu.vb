Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Notices
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウの右クリックメニュー（02 §5.5、04 §9・§14。M3-24〜）。一覧の右クリック（とキーボードのメニューのキー）で一覧が受ける
' WM_CONTEXTMENU を、一覧の窓プロシージャに差し込んで受ける（一覧は設計画面の ListView のままにする。フォームへ回ってくる WM_CONTEXTMENU は、途中の
' 親の窓に置き換わっていて、一覧からのものと見分けられない）。OS 標準のメニューは COM のオブジェクトなので、UI スレッドで作って出す（04 §14）。
' XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    Private Const WM_CONTEXTMENU As Integer = &H7B

    ''' <summary>出している OS 標準のメニュー（出している間だけ。フォームの WndProc から、サブメニューのメッセージを渡す。M3-25）。</summary>
    Private _activeContextMenu As ShellContextMenu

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

    Private Sub HookListContextMenu(sender As Object, e As EventArgs) Handles ItemList1.HandleCreated, ItemList2.HandleCreated, ItemList3.HandleCreated
        Dim pane As ExplorerPane = PaneOf(sender)
        pane.ContextMenuHook = New ListContextMenuHook(Me, pane.List)
    End Sub

    ''' <summary>
    ''' 一覧の WM_CONTEXTMENU（m.WParam が一覧）なら、右クリックメニューを出して True。lParam はスクリーン座標（キーボードからなら -1）。
    ''' 受けたときに Shift が押されていれば OS 標準のメニュー（Shift+右クリック・Shift+F10・Shift+アプリケーションキー）、押されていなければアプリのメニュー
    ''' （Windows 11 のエクスプローラと同じ。02 §5.5。M4-70）。Shift+F10 とアプリケーションキーは、どちらも座標が -1 で届くので、Shift で見分ける。
    ''' </summary>
    Private Function HandleListContextMenu(ByRef m As Message) As Boolean
        If m.Msg <> WM_CONTEXTMENU OrElse Not ActivePane.List.IsHandleCreated OrElse m.WParam <> ActivePane.List.Handle Then Return False
        ' タブを出し直している途中（一覧は空）は、メニューを出さない（表示中の場所に書く操作をさせない。M4-184）
        If Not ActivePane.TabShown Then Return True
        Dim started As Stopwatch = Stopwatch.StartNew()
        Dim shellMenu As Boolean = (ModifierKeys And Keys.Shift) = Keys.Shift
        Dim value As Long = m.LParam.ToInt64()
        Dim position As Point
        ' 空いた所（項目のない所の右クリック・何も選んでいないときのキー）なら、空いた所のメニュー（Shift でも同じ。02 §5.5。M4-71）
        Dim blank As Boolean = False
        ' メニューの行（キーボードからはフォーカスのある行、マウスからは右クリックした行。ドライブの一覧で使う）
        Dim menuIndex As Integer = -1
        If value = -1 OrElse value = &HFFFFFFFFL Then
            ' キーボードから（Shift+F10・アプリケーションキー。03 §5.1。M3-29）。フォーカスのある項目（選んでいる項目の中の）の位置に出す
            position = KeyboardMenuPosition()
            blank = ActivePane.List.SelectedIndices.Count = 0
            menuIndex = ActivePane.FocusedSelectedIndex()
        Else
            ' 座標は符号付きの 16 ビット（左・上のモニターでは負になる）
            position = New Point(SignedWord(value And &HFFFFL), SignedWord((value >> 16) And &HFFFFL))
            Dim hit As ListViewHitTestInfo = ActivePane.List.HitTest(ActivePane.List.PointToClient(position))
            If hit.Item Is Nothing Then
                ' 空いた所: 検索結果・候補の表示では何も出さない。フォルダの表示では、選択を外してから出す（前に選んだ項目のメニューを、関係のない所に
                ' 出さない。標準エクスプローラと同じ）
                If ActivePane.IsShowingResults Then Return True
                ActivePane.List.SelectedIndices.Clear()
                blank = True
            ElseIf Not ActivePane.List.SelectedIndices.Contains(hit.Item.Index) Then
                ' 選んでいない項目の上（Ctrl+右クリックなど）では出さない（一覧は、ふだんは右クリックした項目を選ぶ）
                Return True
            End If
            If hit.Item IsNot Nothing Then menuIndex = hit.Item.Index
        End If
        If ActivePane.IsShowingDrives Then
            ' ドライブの一覧の行は、サイドバーのドライブ・共有の項目と同じメニュー（何もない所には何も出さない。02 §5.7。M4-273）
            If Not blank Then ShowDriveRowMenu(ActivePane, menuIndex, position, shellMenu)
            Return True
        End If
        If InZipView(ActivePane) OrElse ZipResultsSelected Then
            ' zip の中は、zip の中のメニュー（OS 標準のメニューは出さない。Shift でも同じ。02 §5.5。M4-106）。検索結果の zip の中の項目も（M4-112。
            ' 検索結果の空いた所は、上で何も出さずに戻っている）
            If blank Then ShowZipBackgroundMenu(position) Else ShowZipItemMenu(position)
        ElseIf blank Then
            ShowBackgroundMenu(position)
        ElseIf shellMenu Then
            ShowItemContextMenu(position, extendedVerbs:=True, fromAppMenu:=False)
        Else
            ShowAppMenu(position, started)
        End If
        Return True
    End Function

    ''' <summary>
    ''' 選んでいる項目の、OS 標準の右クリックメニューを出す（02 §5.5。M3-24。M4-70 から、Shift+右クリック・Shift+F10 と、アプリのメニューの「その他の
    ''' オプションを確認」から）。対象は削除と同じ選び方（見出し・未接続の行は除く）で、同じフォルダの中の項目だけ。OS 標準のメニューを出せない選択
    ''' （親フォルダの違う複数など）・直近に届いていない場所・長いパスでは、Shift で来たならアプリのメニュー（<see cref="ShowAppMenu"/>）に回し、アプリの
    ''' メニューから来た（fromAppMenu）ならステータスバーで知らせるだけ。extendedVerbs なら Shift のときの拡張の動詞も問い合わせる。何も選んでいなければ
    ''' 出さない。選ばれた項目のうち、アプリで受け持つ動詞（開く・名前の変更・削除・切り取り・コピー）はアプリの処理に回し（Enter・F2・Delete・Ctrl+X・
    ''' Ctrl+C と同じ。名前の変更はシェルのメニューからは働かないため）、ほかはシェルで実行する。
    ''' </summary>
    Private Sub ShowItemContextMenu(position As Point, extendedVerbs As Boolean, fromAppMenu As Boolean)
        If IsDisposed OrElse IsRenaming() OrElse _showingContextMenu Then Return
        If ActivePane.List.SelectedIndices.Count = 0 Then Return
        ' paths はファイル操作の対象（見出し・未接続の行を除き、入れ子はフォルダだけ）、selected はピン留め・パスのコピーの対象（見出しを除いた、選んだ行の
        ' すべて）
        Dim paths As List(Of String) = SelectedItemsForOperation()
        Dim pinItems As List(Of Tuple(Of String, Boolean)) = SelectedItemsForPin()
        Dim selected As List(Of String) = pinItems.Select(Function(item) item.Item1).ToList()
        ' シェルの項目を実行した後に索引へ反映するフォルダ（選んだフォルダ。中身が変わることがある。M3-56）
        Dim selectedFolders As List(Of String) = pinItems.Where(Function(item) item.Item2).Select(Function(item) item.Item1).ToList()
        ' OS 標準のメニューを出せない選択（親フォルダの違う複数。フォルダとその中の項目、未接続の行を含むときも、選んだ行がそのまま対象にならないので
        ' 同じ扱い）では、アプリの項目だけのメニューを出す（02 §5.5。M3-27）
        If Not CanShowShellMenu(paths, selected) Then
            If fromAppMenu Then
                MessageLabel.PlainText = "この選択には、OS の右クリックメニューを出せません（親フォルダの違う項目・未接続の行を含む）"
            Else
                ShowAppMenu(position, Nothing)
            End If
            Return
        End If
        ' 親フォルダに直近に届いていなければ、OS 標準のメニューは出さない（UI スレッドで作るので、つながらない場所で画面が止まらないように）。アプリの項目
        ' だけを出し、裏で確かめて、届いたら次の右クリックから OS 標準のメニューを出す（04 §14。M3-28）
        ' 親のない項目（ドライブの直下・共有）は、項目そのものを確かめる
        Dim parent As String = If(FolderPath.GetParent(paths(0)), paths(0))
        If Not IsReachableNow(parent) Then
            MessageLabel.ShowOwned("場所を確かめています（確かめ終えたら、OS のメニューを出せます）", StatusNoticeOwner.LocationCheck)
            CheckReachabilityLater(parent)
            If Not fromAppMenu Then ShowAppMenu(position, Nothing)
            Return
        End If
        ' .lnk を含む選択は、OS のメニューがリンク先の情報を読むので、リンク先の場所にも届く（固定ドライブか、直近に届いた）ときだけ出す（つながらない
        ' 場所を指す .lnk で、UI スレッドが待たされないように。B-PF-09。M4-321）。アプリの項目だけを出し、裏で確かめて、届いたら次の右クリックから出す
        If Not ShortcutTargetsReachableNow(paths) Then
            MessageLabel.ShowOwned("場所を確かめています（ショートカットのリンク先。確かめ終えたら、OS のメニューを出せます）", StatusNoticeOwner.LocationCheck)
            If Not fromAppMenu Then ShowAppMenu(position, Nothing)
            Return
        End If
        Dim folder As String = ActivePane.Contents.Path
        ' アプリの項目は、印を立てる前に組み立てる（ここで失敗しても、印が残って右クリックが効かなくならないように）
        Dim appItems As List(Of AppMenuItem) = AppMenuItems(paths)
        ' 作っている間（シェル拡張がメッセージを回すことがある）も、2 つ目を作らない
        _showingContextMenu = True
        Dim menu As ShellContextMenu = Nothing
        Dim command As Integer = 0
        Dim showAppOnly As Boolean = False
        ' 長いパスで作れず、アプリのメニューに回す（このメニューの後始末を済ませてから出す）
        Dim showAppMenuAfter As Boolean = False
        Try
            Try
                menu = New ShellContextMenu(Handle, paths, canRename:=paths.Count = 1, extendedVerbs:=extendedVerbs)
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
                    MessageLabel.PlainText = "OS の右クリックメニューを出せません（" & longPathReason & "）"
                    showAppOnly = True
                Else
                    MessageLabel.PlainText = "右クリックメニューを出せませんでした（" & If(longPathReason, ex.Message) & "）"
                    Return
                End If
            Finally
                _activeContextMenu = Nothing
            End Try
            If showAppOnly Then
                ' アプリのメニューから来たなら、知らせ（上）だけ。Shift で来たなら、後始末の後でアプリのメニューを出す
                If Not fromAppMenu Then showAppMenuAfter = True
                Exit Try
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
                If Not IsDisposed Then MessageLabel.PlainText = "項目を実行できませんでした（" & If(ShellPathLimit.Describe(ex, paths), ex.Message) & "）"
            End Try
        Finally
            _showingContextMenu = False
            If menu IsNot Nothing Then menu.Dispose()
        End Try
        If showAppMenuAfter AndAlso Not IsDisposed Then ShowAppMenu(position, Nothing)
    End Sub

    ''' <summary>
    ''' OS 標準のメニューを出せる選択か（操作の対象〔paths〕が選んだ行〔selected〕のすべてで、同じフォルダの中にある。親フォルダの違う複数・フォルダと
    ''' その中の項目・未接続の行を含む選択では出せない。02 §5.5。07 §1 の 218）。
    ''' </summary>
    Private Shared Function CanShowShellMenu(paths As List(Of String), selected As List(Of String)) As Boolean
        If paths.Count = 0 OrElse selected.Count <> paths.Count Then Return False
        Return selected.Select(Function(path) If(FolderPath.GetParent(path), "")).Distinct(StringComparer.OrdinalIgnoreCase).Count() <= 1
    End Function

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
                BeginInvoke(New MethodInvoker(Sub() BeginRename(ActivePane)))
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
        AfterFileOperation(ActivePane, paths)
        Dim later As Task = Task.Delay(TimeSpan.FromSeconds(3)).ContinueWith(Sub(previous) ReflectInIndex(folders), TaskScheduler.Default)
    End Sub

    ''' <summary>
    ''' folder に今、UI スレッドから触れても止まらないとみなせるか（04 §14。M3-28）。固定ドライブ（ローカルのディスク）は止まらないので、いつもよい。
    ''' ネットワーク・取り外せるドライブ・共有は、直近 30 秒以内にバックグラウンドで届いたときだけ（<see cref="AppServices.Reachability"/>。ドライブの種類を
    ''' 見るだけで、ネットワークには触れない）。
    ''' </summary>
    Private Shared Function IsReachableNow(folder As String) As Boolean
        Return IsOnFixedDrive(folder) OrElse AppServices.Reachability.IsFresh(folder)
    End Function

    ''' <summary>
    ''' 確かめた .lnk の、リンク先の場所（リンク先のフォルダ。固定ドライブ・ファイルシステムでないものは空）と、確かめた時刻。UI スレッドだけで触る。
    ''' .lnk が書き換えられたかは UI スレッドでは見られないので、直近 30 秒（<see cref="IsReachableNow"/> の「直近」と同じ）の記録だけを使い、古ければ裏で読み直す。
    ''' </summary>
    Private ReadOnly _shortcutPlaces As New Dictionary(Of String, Tuple(Of DateTime, String))(StringComparer.OrdinalIgnoreCase)

    ''' <summary>.lnk のリンク先の場所の記録を使う時間。</summary>
    Private Shared ReadOnly ShortcutPlaceAge As TimeSpan = TimeSpan.FromSeconds(30)

    ''' <summary>
    ''' paths のうち .lnk のリンク先の場所すべてに、今、UI スレッドから触れても止まらないとみなせるか（<see cref="IsReachableNow"/> と同じ決まりを、記録された
    ''' リンク先に当てる）。まだ読んでいない .lnk があれば、裏で読み始めて False を返す。届いていない場所は、裏で確かめ始めて False を返す。
    ''' </summary>
    Private Function ShortcutTargetsReachableNow(paths As IEnumerable(Of String)) As Boolean
        Dim reachable As Boolean = True
        For Each path As String In paths
            If Not path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) Then Continue For
            Dim known As Tuple(Of DateTime, String) = Nothing
            If Not _shortcutPlaces.TryGetValue(path, known) OrElse DateTime.UtcNow - known.Item1 > ShortcutPlaceAge Then
                CheckShortcutTargetLater(path)
                reachable = False
            ElseIf known.Item2.Length > 0 AndAlso Not IsReachableNow(known.Item2) Then
                CheckReachabilityLater(known.Item2)
                reachable = False
            End If
        Next
        Return reachable
    End Function

    ''' <summary>
    ''' linkPath に記録されたリンク先を、解決せずに裏で読み、リンク先の場所（固定ドライブの外なら）に届くかを確かめる（<see cref="ShortcutTargetsReachableNow"/>）。
    ''' 読めない .lnk は、リンク先なしとして記録する（リンク先へつながらないので、OS のメニューを出してよい）。
    ''' </summary>
    Private Async Sub CheckShortcutTargetLater(linkPath As String)
        Try
            Dim place As String = ""
            Try
                Dim target As String = Await ShellLinkResolver.ReadTargetPathAsync(linkPath)
                If Not String.IsNullOrEmpty(target) AndAlso Not IsOnFixedDrive(target) Then place = If(FolderPath.GetParent(target), target)
            Catch ex As Exception
                ' 壊れている・アクセス拒否・COM の失敗（HRESULT はいろいろな例外になる）。リンク先なしとして扱う
                AppServices.Log.Write(LogLevel.Info, "ショートカットのリンク先を読めなかった: " & linkPath, ex)
            End Try
            If IsDisposed Then Return
            If _shortcutPlaces.Count >= 256 Then _shortcutPlaces.Clear()
            _shortcutPlaces(linkPath) = Tuple.Create(DateTime.UtcNow, place)
            If place.Length > 0 Then
                CheckReachabilityLater(place)
            ElseIf MessageLabel.IsOwnedBy(StatusNoticeOwner.LocationCheck) Then
                MessageLabel.PlainText = "場所を確かめました（右クリックで OS のメニューを出せます）"
            End If
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Warning, "ショートカットのリンク先を確かめられなかった: " & linkPath, ex)
        End Try
    End Sub

    ''' <summary>
    ''' folder に届くかを、場所ごとの関所を通して裏で確かめ、届けば記録する（次の右クリックから OS 標準のメニューを出す。M3-28）。届かなければ記録を忘れる
    ''' （M4-191）。
    ''' </summary>
    Private Async Sub CheckReachabilityLater(folder As String)
        Try
            Dim started As DateTime = AppServices.Reachability.CurrentTime()
            Dim result As LocationProbeResult = Await AppServices.Locations.CheckAsync(folder, LocationProbe.OpenTimeout, readInsideUnavailableRoot:=True)
            If result.Status = LocationStatus.Available Then AppServices.Reachability.Record(folder) Else AppServices.Reachability.Forget(folder, started)
            If Not IsDisposed AndAlso MessageLabel.IsOwnedBy(StatusNoticeOwner.LocationCheck) Then
                MessageLabel.PlainText = If(result.Status = LocationStatus.Available, "場所を確かめました（右クリックで OS のメニューを出せます）", "場所にアクセスできません: " & folder)
            End If
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Warning, "右クリックメニューのために場所を確かめられなかった: " & folder, ex)
        End Try
    End Sub

    ''' <summary>
    ''' ウィンドウがアクティブになった: 表示中のフォルダにすぐ届くかを確かめ、アクティブな間は 20 秒ごとに確かめ直す（右クリックの「直近 30 秒」が切れて、
    ''' NAS などで OS 標準のメニューを出せなくならないように。02 §5.5。04 §14。07 §4 の 10・07 §1 の 436。M4-191）。
    ''' </summary>
    Private Sub ExplorerForm_Activated(sender As Object, e As EventArgs) Handles MyBase.Activated
        RefreshShownFolderReachability()
        ReachabilityTimer.Start()
        ' ほかのアプリでの空きの変化を映す（前の問い合わせから 1 分より古ければ。02 §4.1。M4-260）
        RefreshDriveSpaces(DriveSpaceRefreshAge)
    End Sub

    Private Sub ExplorerForm_Deactivate(sender As Object, e As EventArgs) Handles MyBase.Deactivate
        ReachabilityTimer.Stop()
    End Sub

    Private Sub ReachabilityTimer_Tick(sender As Object, e As EventArgs) Handles ReachabilityTimer.Tick
        RefreshShownFolderReachability()
    End Sub

    ''' <summary>
    ''' 見えているペインの表示中のフォルダ（zip の中なら zip のあるフォルダ）に届くかを、場所ごとの関所を通して裏で確かめ、届けば記録し、届かなければ忘れる
    ''' （04 §14）。固定ドライブ（右クリックでいつも OS のメニューを出せる）と、検索結果・候補の表示（項目の親がまちまち）では確かめない。届かないと
    ''' 分かっているルートの中は読まない（つながらない NAS を 20 秒ごとに待たない）。確かめている途中の場所は、関所が重ねない。
    ''' </summary>
    Private Sub RefreshShownFolderReachability()
        If IsDisposed Then Return
        Dim folders As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each pane As ExplorerPane In VisiblePanes
            If pane.IsShowingResults Then Continue For
            Dim folder As String = If(pane.Archive Is Nothing, pane.Contents.Path, FolderPath.GetParent(pane.Archive.ZipPath))
            ' ドライブの一覧は場所ではない（02 §5.7）
            If String.IsNullOrEmpty(folder) OrElse DriveListLocation.IsPath(folder) OrElse IsOnFixedDrive(folder) Then Continue For
            folders.Add(folder)
        Next
        For Each folder As String In folders
            RefreshReachability(folder)
        Next
    End Sub

    ''' <summary>folder が固定ドライブの上か（UNC・ドライブの種類が分からないものは False）。</summary>
    Private Shared Function IsOnFixedDrive(folder As String) As Boolean
        ' ドライブの種類の判定は 1 か所（RootKinds）に置く（B-PF-08。M4-322）
        Return RootKinds.IsLocalFixed(folder)
    End Function

    ''' <summary>folder に届くかを裏で確かめ、記録するか忘れる（<see cref="RefreshShownFolderReachability"/>。ステータスバーには出さない）。</summary>
    Private Async Sub RefreshReachability(folder As String)
        Try
            ' 確かめている間にフォルダを読み込めて記録したなら、時間切れでもその記録は残す（Forget に始めた時刻を渡す）
            Dim started As DateTime = AppServices.Reachability.CurrentTime()
            Dim result As LocationProbeResult = Await AppServices.Locations.CheckAsync(folder, LocationProbe.OpenTimeout, readInsideUnavailableRoot:=False)
            If result.Status = LocationStatus.Available Then AppServices.Reachability.Record(folder) Else AppServices.Reachability.Forget(folder, started)
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Warning, "表示中のフォルダに届くかを確かめられなかった: " & folder, ex)
        End Try
    End Sub

    ''' <summary>
    ''' 選んでいる項目の、アプリの右クリックメニューを出す（Windows 11 のエクスプローラと同じく、OS 標準のメニューを作らずにすぐ出す。02 §5.5。M4-70）。
    ''' 項目は 02 §5.5 の 1〜5 の群（<see cref="AppMenuGroups"/>）と、一番下の「その他のオプションを確認」（OS 標準のメニュー。出せない選択では薄く、直近に
    ''' 届いていない場所では「場所を確かめています」と薄く出し、裏で確かめ始める）。選ばれたら、メニューを出したときから選択と表示中のフォルダが
    ''' 替わっていないことを確かめてから、キーと同じ処理を呼ぶ。started は右クリックを受けたときから測る時計（メニューを出すまでの時間をログに出す）。
    ''' </summary>
    Private Sub ShowAppMenu(position As Point, started As Stopwatch)
        If IsDisposed OrElse IsRenaming() OrElse _showingContextMenu Then Return
        If ActivePane.List.SelectedIndices.Count = 0 Then Return
        ' paths はファイル操作の対象（見出し・未接続の行を除き、入れ子はフォルダだけ）、selected はピン留め・パスのコピーの対象（見出しを除いた、選んだ行の
        ' すべて）
        Dim paths As List(Of String) = SelectedItemsForOperation()
        Dim selected As List(Of String) = SelectedItemsForPin().Select(Function(item) item.Item1).ToList()
        If selected.Count = 0 Then Return
        Dim folder As String = ActivePane.Contents.Path
        ' 「その他のオプションを確認」: OS 標準のメニューを出せる選択で、親フォルダに直近に届いているときだけ選べる（UI スレッドで NAS を待たない。M3-28）
        Dim moreText As String = "その他のオプションを確認"
        Dim moreEnabled As Boolean = CanShowShellMenu(paths, selected)
        If moreEnabled Then
            Dim parent As String = If(FolderPath.GetParent(paths(0)), paths(0))
            If Not IsReachableNow(parent) Then
                moreText = "その他のオプションを確認（場所を確かめています）"
                moreEnabled = False
                CheckReachabilityLater(parent)
            End If
        End If
        Dim items As List(Of AppMenuItem) = AppMenuGroups(paths, selected)
        Dim command As Integer
        Dim showShellMenu As Boolean = False
        _showingContextMenu = True
        Try
            ' 選べる項目（サブメニューの中の項目を含む）。番号は 1 から、この並びの順
            Dim commands As New List(Of AppMenuItem)()
            Using menu As New PopupMenu()
                For Each item As AppMenuItem In items
                    If item Is Nothing Then
                        ' 区切り
                        menu.AddSeparator()
                    ElseIf item.Children IsNot Nothing Then
                        ' サブメニュー（ほかのペインへコピー・移動。M4-175）
                        Dim submenu As PopupMenu = menu.AddSubmenu(item.Text)
                        For Each child As AppMenuItem In item.Children
                            commands.Add(child)
                            submenu.Add(commands.Count, child.Text, child.Enabled)
                        Next
                    Else
                        commands.Add(item)
                        menu.Add(commands.Count, item.Text, item.Enabled)
                    End If
                Next
                menu.AddSeparator()
                menu.Add(MoreOptionsCommand, moreText & vbTab & "Shift+F10", moreEnabled)
                If started IsNot Nothing Then
                    AppServices.Log.Write(LogLevel.Debug, String.Format(Globalization.CultureInfo.InvariantCulture,
                        "アプリの右クリックメニューを出す（{0} 件。右クリックから {1:F1} ms）", selected.Count, started.Elapsed.TotalMilliseconds))
                End If
                command = menu.Track(Handle, position.X, position.Y)
            End Using
            If command <= 0 OrElse IsDisposed Then Return
            ' 選択が替わっていたら実行しない（キーと同じ処理は、今の選択に効く。OS 標準のメニューも、今の選択で作るので同じ）
            Dim current As List(Of String) = SelectedItemsForPin().Select(Function(item) item.Item1).ToList()
            If Not String.Equals(ActivePane.Contents.Path, folder, StringComparison.OrdinalIgnoreCase) OrElse current.Count <> selected.Count OrElse
               current.Except(selected, StringComparer.OrdinalIgnoreCase).Any() Then
                MessageLabel.PlainText = "選んでいる項目が替わったので、実行しませんでした"
                Return
            End If
            If command = MoreOptionsCommand Then
                ' このメニューの後始末を済ませてから出す
                showShellMenu = True
            Else
                commands(command - 1).Action.Invoke()
            End If
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "アプリの右クリックメニューを出せなかった・実行できなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "右クリックメニューの項目を実行できませんでした（" & ex.Message & "）"
        Finally
            _showingContextMenu = False
        End Try
        If showShellMenu AndAlso Not IsDisposed Then ShowItemContextMenu(position, extendedVerbs:=False, fromAppMenu:=True)
    End Sub

    ''' <summary>
    ''' 一覧の空いた所の右クリック（何も選んでいないときのアプリケーションキーも）で、アプリのメニューを出す（02 §5.5。07 §1 の 314。M4-71）: 新規作成 ▸
    ''' （フォルダー・ショートカット〔OS のウィザード。M4-114〕・テキスト ドキュメント・Markdown）、貼り付け、最新の情報に更新、ビューワで開く（M4-101）・VS Code で開く（VS Code が見つからなければ出さない。
    ''' M4-97）・ターミナルで開く・ピン留め・パスのコピー・プロパティ（どれも表示中のフォルダ。キーと同じ処理で、何も選んでいないときは表示中のフォルダに効く）。検索結果・候補の表示（どこに作るかが見えない）と、ふだんのフォルダで
    ''' ない表示では出さない。OS 標準の背景のメニューは出さない（07 §4 の 8）。選ばれたら、表示中のフォルダが替わっていない・項目を選んでいないことを
    ''' 確かめてから呼ぶ。
    ''' </summary>
    Private Sub ShowBackgroundMenu(position As Point)
        If IsDisposed OrElse IsRenaming() OrElse _showingContextMenu OrElse ActivePane.IsShowingResults Then Return
        Dim folder As String = ActivePane.Contents.Path
        If FolderPath.Normalize(folder) Is Nothing Then Return
        Dim pinned As Boolean? = AllPinned(New List(Of String) From {folder})
        Dim pinText As String = If(Not pinned.HasValue, "クイックアクセスにピン留め／外す", If(pinned.Value, "クイックアクセスからピン留めを外す", "クイックアクセスにピン留めする"))
        Dim actions As New Dictionary(Of Integer, MethodInvoker) From {
            {1, Sub() CreateNewItem(NewItemKind.Folder)},
            {2, Sub() CreateNewItem(NewItemKind.TextDocument)},
            {3, Sub() CreateNewItem(NewItemKind.MarkdownDocument)},
            {4, AddressOf PasteFiles},
            {5, AddressOf Reload},
            {6, AddressOf OpenTerminal},
            {7, AddressOf TogglePinForSelection},
            {8, AddressOf CopySelectionPaths},
            {9, AddressOf ShowProperties},
            {10, Sub() OpenFolderInVsCode(folder, Nothing)},
            {11, Sub() OpenFolderInViewer(folder, Nothing)},
            {12, AddressOf CreateShortcutWithWizard}}
        Dim command As Integer
        _showingContextMenu = True
        Try
            Using menu As New PopupMenu()
                Dim create As PopupMenu = menu.AddSubmenu("新規作成")
                create.Add(1, "フォルダー" & vbTab & "Ctrl+Shift+N")
                create.Add(12, "ショートカット")
                create.AddSeparator()
                create.Add(2, "テキスト ドキュメント")
                create.Add(3, "Markdown")
                menu.AddSeparator()
                menu.Add(4, "貼り付け" & vbTab & "Ctrl+V", ClipboardCanPaste())
                menu.Add(5, "最新の情報に更新" & vbTab & "F5")
                menu.AddSeparator()
                menu.Add(11, "ビューワで開く")
                If MayHaveVsCode() Then menu.Add(10, "VS Code で開く")
                menu.Add(6, "ターミナルで開く" & vbTab & "Ctrl+Shift+T")
                menu.Add(7, pinText & vbTab & "Ctrl+Shift+P")
                menu.Add(8, "パスのコピー" & vbTab & "Ctrl+Shift+C")
                menu.AddSeparator()
                menu.Add(9, "プロパティ" & vbTab & "Alt+Enter")
                command = menu.Track(Handle, position.X, position.Y)
            End Using
            If command <= 0 OrElse IsDisposed OrElse Not actions.ContainsKey(command) Then Return
            ' キーと同じ処理は、何も選んでいないときに表示中のフォルダに効く。替わっていたら実行しない
            If ActivePane.IsShowingResults OrElse Not String.Equals(ActivePane.Contents.Path, folder, StringComparison.OrdinalIgnoreCase) OrElse ActivePane.List.SelectedIndices.Count > 0 Then
                MessageLabel.PlainText = "表示中のフォルダか選んでいる項目が替わったので、実行しませんでした"
                Return
            End If
            actions(command).Invoke()
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "空いた所の右クリックメニューを出せなかった・実行できなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "右クリックメニューの項目を実行できませんでした（" & ex.Message & "）"
        Finally
            _showingContextMenu = False
        End Try
    End Sub

    ''' <summary>
    ''' クリップボードにファイルがあるか（zip の中の表示の空いた所のメニューの「貼り付け」を薄く出すか。M4-71。zip の中へはファイルだけ。フォルダの表示は
    ''' <see cref="ClipboardCanPaste"/>）。ほかのアプリがクリップボードを開いたままで確かめられない
    ''' ときは True（貼り付けの処理で改めて確かめ、知らせる）。
    ''' </summary>
    Private Shared Function ClipboardHasFiles() As Boolean
        Try
            Return Clipboard.ContainsFileDropList()
        Catch ex As Runtime.InteropServices.ExternalException
            Return True
        End Try
    End Function

    ''' <summary>アプリのメニューの「その他のオプションを確認」の番号（項目の番号と重ならない所）。</summary>
    Private Const MoreOptionsCommand As Integer = 10000

    ''' <summary>
    ''' メニューを出したときから、選択と表示中のフォルダが替わっていないか（替わっていたら、ステータスバーで知らせて False。アプリの処理は今の選択に効くので、
    ''' メニューを出した項目と違うものに効かせない）。
    ''' </summary>
    Private Function SelectionUnchanged(paths As List(Of String), folder As String) As Boolean
        Dim current As List(Of String) = SelectedItemsForOperation()
        If String.Equals(ActivePane.Contents.Path, folder, StringComparison.OrdinalIgnoreCase) AndAlso current.Count = paths.Count AndAlso
           Not current.Except(paths, StringComparer.OrdinalIgnoreCase).Any() Then Return True
        MessageLabel.PlainText = "選んでいる項目が替わったので、実行しませんでした"
        Return False
    End Function

    ''' <summary>アプリの項目の番号の始まり（シェルの項目の範囲の後ろ。M3-26）。</summary>
    Private Const AppCommandBase As Integer = CInt(ShellContextMenu.LastCommandId) + 1

    ''' <summary>右クリックメニューのアプリの項目（表示の文字と、呼ぶ処理と、選べるか。サブメニューなら中の項目。M3-26・M4-70・M4-175）。</summary>
    Private NotInheritable Class AppMenuItem

        Friend Sub New(text As String, action As MethodInvoker, Optional enabled As Boolean = True)
            Me.Text = text
            Me.Action = action
            Me.Enabled = enabled
        End Sub

        ''' <summary>サブメニュー（children は中の項目。アプリのメニューでだけ使う）。</summary>
        Friend Sub New(text As String, children As List(Of AppMenuItem))
            Me.Text = text
            Me.Children = children
            Me.Enabled = True
        End Sub

        Friend ReadOnly Property Text As String
        Friend ReadOnly Property Action As MethodInvoker
        Friend ReadOnly Property Enabled As Boolean

        ''' <summary>サブメニューの中の項目（サブメニューでなければ Nothing）。</summary>
        Friend ReadOnly Property Children As List(Of AppMenuItem)

    End Class

    ''' <summary>
    ''' 右クリックメニュー（選んだ項目）の項目を作る入力（M4-353b）: Core の <see cref="ItemMenuPlan"/> に渡す選択の特徴と、項目の処理を作るときに使う値。
    ''' </summary>
    Private NotInheritable Class ItemMenuInput

        Friend ReadOnly Context As New ItemMenuContext()

        ''' <summary>ファイル操作の対象。</summary>
        Friend Paths As List(Of String)

        ''' <summary>1 つだけ選んでいるときの対象（開く群。なければ Nothing）。</summary>
        Friend OpenTarget As Tuple(Of String, Boolean)

        ''' <summary>OpenTarget が Markdown のファイルか。</summary>
        Friend OpenIsMarkdown As Boolean

        ''' <summary>索引の群の対象（なければ Nothing）。</summary>
        Friend IndexTarget As Tuple(Of String, Boolean)

    End Class

    ''' <summary>
    ''' 選んでいる項目の特徴を集める（paths はファイル操作の対象、selected はピン留め・パスのコピーの対象。forAppMenu はアプリのメニュー〔OS 標準のメニューの
    ''' 先頭に足す項目では、ZIP の群・編集の群を使わない〕）。どの項目を出すかは Core の <see cref="ItemMenuPlan"/> が決める。
    ''' </summary>
    Private Function CollectItemMenuInput(paths As List(Of String), selected As List(Of String), forAppMenu As Boolean) As ItemMenuInput
        Dim input As New ItemMenuInput()
        input.Paths = paths
        Dim context As ItemMenuContext = input.Context
        context.PathCount = paths.Count
        context.SelectedRowCount = ActivePane.List.SelectedIndices.Count
        context.SelectedCount = selected.Count
        context.ShowingResults = ActivePane.IsShowingResults
        context.ShowingCandidates = ActivePane.ShowingCandidates
        context.MayHaveVsCode = AddressOf MayHaveVsCode
        ' 開く群: 「1 つ」は、選んでいる項目の数で決める（操作できる項目だけを数えると、2 つ選んで 1 つが操作できないとき、1 つ選んだことになる。B-EX-12 (a)。M4-327）
        If paths.Count = 1 AndAlso ActivePane.List.SelectedIndices.Count = 1 Then
            Dim target As Tuple(Of String, Boolean) = TerminalTarget()
            If target IsNot Nothing Then
                input.OpenTarget = target
                context.HasTarget = True
                context.TargetIsFolder = target.Item2
                input.OpenIsMarkdown = Not target.Item2 AndAlso IsMarkdownName(IO.Path.GetFileName(target.Item1))
                context.TargetIsMarkdown = input.OpenIsMarkdown
            End If
        End If
        ' 索引の群
        Dim service As Core.Index.IndexService = AppServices.Index
        If paths.Count = 1 AndAlso service IsNot Nothing Then
            Dim target As Tuple(Of String, Boolean) = TerminalTarget()
            If target IsNot Nothing Then
                input.IndexTarget = target
                context.CanRescan = target.Item2 AndAlso service.IsInsideRoot(target.Item1)
                If AppServices.CanSaveSettings Then
                    Dim parent As String = FolderPath.GetParent(target.Item1)
                    context.CanExcludeFromIndex = parent IsNot Nothing AndAlso service.IsInsideRoot(parent)
                End If
            End If
        End If
        If Not forAppMenu Then Return input
        context.SameParent = IsSameParentSelection(paths, selected)
        Dim selectedItems As List(Of Tuple(Of String, Boolean)) = SelectedItemsForPin()
        context.CanExtractAll = paths.Count = 1 AndAlso CanExtractAll(selectedItems) AndAlso String.Equals(paths(0), selectedItems(0).Item1, StringComparison.OrdinalIgnoreCase)
        context.HasOtherPane = CurrentTab.Panes.Count >= 2
        If selected.Count = 1 Then
            Dim isFolder As Boolean
            context.CanRename = RenameCandidateAt(ActivePane, ActivePane.FocusedSelectedIndex(), isFolder) IsNot Nothing
        End If
        Return input
    End Function

    ''' <summary>
    ''' OS 標準のメニューの先頭に足すアプリの項目（02 §5.5。M3-26）: 開く群から「開く」「プログラムから開く」を除いたもの（OS の項目と重なる）と、パスのコピー・
    ''' ピン留めの群、索引の群。区切りは入れない（シェルの項目との間に 1 本入る）。どの項目を出すかは <see cref="ItemMenuPlan.ForShellMenuTop"/>。
    ''' </summary>
    Private Function AppMenuItems(paths As List(Of String)) As List(Of AppMenuItem)
        Dim input As ItemMenuInput = CollectItemMenuInput(paths, paths, forAppMenu:=False)
        Return MenuItemsFromPlan(ItemMenuPlan.ForShellMenuTop(input.Context), input, paths)
    End Function

    ''' <summary>
    ''' アプリのメニュー（<see cref="ShowAppMenu"/>）の項目を、02 §5.5 の 1〜5 の群の順に並べる（群の間の区切りは Nothing。空の群は飛ばす）。
    ''' 「その他のオプションを確認」は呼び出し側が足す。どの項目を出すかは <see cref="ItemMenuPlan.ForAppMenu"/>。
    ''' </summary>
    Private Function AppMenuGroups(paths As List(Of String), selected As List(Of String)) As List(Of AppMenuItem)
        Dim input As ItemMenuInput = CollectItemMenuInput(paths, selected, forAppMenu:=True)
        Return MenuItemsFromPlan(ItemMenuPlan.ForAppMenu(input.Context), input, selected)
    End Function

    ''' <summary>
    ''' Core が決めた項目の並び（Nothing は区切り）のとおりに、項目の文字と処理を付ける。キーがあるものは、表示の文字の後ろに出す。pinTargets は、ピン留めの
    ''' 文字（選んだものがすべてピン留め済みかで替える。M4-31）を決めるパス。
    ''' </summary>
    Private Function MenuItemsFromPlan(plan As List(Of ItemMenuEntry), input As ItemMenuInput, pinTargets As List(Of String)) As List(Of AppMenuItem)
        Dim items As New List(Of AppMenuItem)()
        For Each entry As ItemMenuEntry In plan
            If entry Is Nothing Then
                items.Add(Nothing)
            Else
                items.Add(CreateMenuItem(entry, input, pinTargets))
            End If
        Next
        Return items
    End Function

    ''' <summary>メニューの項目 1 つ（種類ごとの文字と処理。行の番号は、実行するときに引き直す。メニューを出している間に並びが替わっても、選んでいる項目に効く）。</summary>
    Private Function CreateMenuItem(entry As ItemMenuEntry, input As ItemMenuInput, pinTargets As List(Of String)) As AppMenuItem
        ' 候補表示では、キーの効かない削除・名前の変更・切り取りにはキーを添えない（02 §5.5。07 §1 の 434。M4-190）
        Dim candidates As Boolean = ActivePane.ShowingCandidates
        ' フォルダ表示の Ctrl+Enter は、フォルダなら新しいタブ、Markdown なら新しいビューワ
        Dim newPlaceKey As String = If(ActivePane.IsShowingResults, "", vbTab & "Ctrl+Enter")
        Select Case entry.Command
            Case ItemMenuCommand.CompressZip
                ' 親フォルダが同じ 1 つ以上（OS 標準のメニューには足さない〔「送る」と重なる〕。02 §5.5・§5.6。M4-105）
                Return New AppMenuItem("ZIP ファイルに圧縮する", AddressOf CompressSelection)
            Case ItemMenuCommand.ExtractAll
                Dim zipPath As String = input.Paths(0)
                Return New AppMenuItem("すべて展開", Sub() ExtractAll(zipPath))
            Case ItemMenuCommand.CopyPath
                Return New AppMenuItem("パスのコピー" & vbTab & "Ctrl+Shift+C", AddressOf CopySelectionPaths)
            Case ItemMenuCommand.TogglePin
                Dim pinned As Boolean? = AllPinned(pinTargets)
                Return New AppMenuItem(If(Not pinned.HasValue, "クイックアクセスにピン留め／外す", If(pinned.Value, "クイックアクセスからピン留めを外す", "クイックアクセスにピン留めする")) & vbTab & "Ctrl+Shift+P", AddressOf TogglePinForSelection)
            Case ItemMenuCommand.Open
                Return New AppMenuItem("開く" & vbTab & "Enter", AddressOf OpenFocusedSelection)
            Case ItemMenuCommand.OpenMarkdownInViewer
                Return New AppMenuItem("ビューワで開く" & vbTab & "Enter", AddressOf OpenFocusedSelection)
            Case ItemMenuCommand.OpenWithAssociated
                ' OS のメニューの「開く」はビューワに回すので、関連付けたアプリで開く項目を別に置く（02 §5.3・§5.5。M3-52）
                Dim markdown As String = input.OpenTarget.Item1
                Return New AppMenuItem("関連付けられたアプリで開く", Sub() OpenWithAssociatedApp(markdown))
            Case ItemMenuCommand.OpenWithChosen
                Dim file As String = input.OpenTarget.Item1
                ' OS が画面のために項目の情報を UI スレッドで読む（つながらない場所で止まりうる）ので、OS のメニューと同じ決まりで、届くと分かるまで薄く出す（B-PF-03。M4-322）
                Dim parent As String = If(FolderPath.GetParent(file), file)
                Dim reachable As Boolean = IsReachableNow(parent) AndAlso ShortcutTargetsReachableNow({file})
                If Not IsReachableNow(parent) Then CheckReachabilityLater(parent)
                Return New AppMenuItem("プログラムから開く...", Sub() OpenWithChosenApp(file), reachable)
            Case ItemMenuCommand.OpenInEditor
                Return New AppMenuItem("外部エディタで開く" & vbTab & "Ctrl+Shift+E", AddressOf OpenSelectionInEditor)
            Case ItemMenuCommand.OpenLocation
                Return New AppMenuItem("場所を開く" & vbTab & "Ctrl+Enter", Sub() OpenSelectedResult(ActivePane, location:=True))
            Case ItemMenuCommand.OpenNewTab
                Return New AppMenuItem("新しいタブで開く" & newPlaceKey, Sub() OpenIndexElsewhere(ActivePane.FocusedSelectedIndex(), newTab:=True))
            Case ItemMenuCommand.OpenNewWindow
                Return New AppMenuItem("新しいウィンドウで開く" & If(input.OpenIsMarkdown, newPlaceKey, ""), Sub() OpenIndexElsewhere(ActivePane.FocusedSelectedIndex(), newTab:=False))
            Case ItemMenuCommand.OpenFolderInViewer
                ' フォルダをビューワで開く（02 §7.3。M4-101）。OS のメニューに同じ項目はないので、OS 標準のメニューの先頭にも出す
                Dim viewerFolder As Tuple(Of String, String) = FolderToOpen(input.OpenTarget.Item1)
                Return New AppMenuItem("ビューワで開く", Sub() OpenFolderInViewer(viewerFolder.Item1, viewerFolder.Item2))
            Case ItemMenuCommand.OpenFolderInVsCode
                ' OS のメニューには、VS Code を入れるときに選べる「Code で開く」が入りうるので、アプリのメニューにだけ出す（M4-97）
                Dim vsCodeFolder As Tuple(Of String, String) = FolderToOpen(input.OpenTarget.Item1)
                Return New AppMenuItem("VS Code で開く", Sub() OpenFolderInVsCode(vsCodeFolder.Item1, vsCodeFolder.Item2))
            Case ItemMenuCommand.OpenTerminal
                Return New AppMenuItem("ターミナルで開く" & vbTab & "Ctrl+Shift+T", AddressOf OpenTerminal)
            Case ItemMenuCommand.RemoveCandidate
                Dim pane As ExplorerPane = ActivePane
                Return New AppMenuItem("候補から外す" & vbTab & "Delete", Sub() RemoveSelectedCandidates(pane), entry.Enabled)
            Case ItemMenuCommand.Cut
                Return New AppMenuItem("切り取り" & If(candidates, "", vbTab & "Ctrl+X"), Sub() CopySelection(cut:=True), entry.Enabled)
            Case ItemMenuCommand.Copy
                Return New AppMenuItem("コピー" & vbTab & "Ctrl+C", Sub() CopySelection(cut:=False), entry.Enabled)
            Case ItemMenuCommand.CopyToOtherPane
                Return New AppMenuItem("ほかのペインへコピー", OtherPaneMenuItems(input.Paths, move:=False))
            Case ItemMenuCommand.MoveToOtherPane
                Return New AppMenuItem("ほかのペインへ移動", OtherPaneMenuItems(input.Paths, move:=True))
            Case ItemMenuCommand.CreateShortcut
                Return New AppMenuItem("ショートカットの作成", AddressOf CreateShortcutsForSelection)
            Case ItemMenuCommand.Delete
                Return New AppMenuItem("削除" & If(candidates, "", vbTab & "Delete"), Sub() DeleteSelection(toRecycleBin:=True), entry.Enabled)
            Case ItemMenuCommand.Rename
                ' メニューが閉じてから編集を始める
                Return New AppMenuItem("名前の変更" & If(candidates, "", vbTab & "F2"), Sub() BeginInvoke(New MethodInvoker(Sub() BeginRename(ActivePane))), entry.Enabled)
            Case ItemMenuCommand.Rescan
                Dim folder As String = input.IndexTarget.Item1
                Return New AppMenuItem("このフォルダ以下を再スキャン", Sub() RescanFolderInIndex(folder))
            Case ItemMenuCommand.ExcludeFromIndex
                Dim path As String = input.IndexTarget.Item1
                Return New AppMenuItem("索引から除外...", Sub() DraftExcludeRule(path))
            Case ItemMenuCommand.Properties
                Return New AppMenuItem("プロパティ" & vbTab & "Alt+Enter", AddressOf ShowProperties)
            Case Else
                Throw New ArgumentOutOfRangeException(NameOf(entry))
        End Select
    End Function

    ''' <summary>「ほかのペインへコピー」「ほかのペインへ移動」の項目のパスの長さの上限（超えたら縮める。メニューが画面の幅に入るように。02 §5.1。M4-235）。</summary>
    Private Const PaneMenuPathLength As Integer = 100

    ''' <summary>
    ''' 「ほかのペインへコピー」「ほかのペインへ移動」のサブメニューの項目（02 §5.1。07 §1 の 431。M4-175）: pane のほかの見えているペインごとに
    ''' ペインの見出しの、幅で縮めない文字（「番号: フルパス」。パスが <see cref="PaneMenuPathLength"/> 文字を超えるときだけ縮める。M4-235）。フォルダを出していないペイン（検索結果・候補表示・zip の中・出し直している途中・開けなかった場所）と、
    ''' 選んだ項目と同じフォルダのペインは淡くする。行き先は、メニューを作ったときにそのペインが出しているフォルダ。
    ''' </summary>
    Private Function OtherPaneMenuItems(paths As List(Of String), move As Boolean) As List(Of AppMenuItem)
        Dim parents As List(Of String) = paths.Select(Function(path) FolderPath.GetParent(path)).Where(Function(parent) parent IsNot Nothing).ToList()
        Dim items As New List(Of AppMenuItem)()
        For Each pane As ExplorerPane In VisiblePanes.ToList()
            If pane Is ActivePane Then Continue For
            Dim folder As String = PaneFolderForCopy(pane)
            Dim enabled As Boolean = paths.Count > 0 AndAlso Core.Tabs.PaneLayouts.CanCopyInto(parents, folder)
            ' メニューの「&」は、続く文字の下線にならないよう重ねる
            Dim text As String = If(pane.HeaderParts Is Nothing, pane.Header.Text, pane.HeaderParts.Within(PaneMenuPathLength))
            items.Add(New AppMenuItem(text.Replace("&", "&&"), Sub() CopySelectionToFolder(folder, move), enabled))
        Next
        Return items
    End Function

    ''' <summary>
    ''' pane が出しているふだんのフォルダ（検索結果・候補表示・zip の中・出し直している途中・開けなかった場所〔見出しに「開けません」〕・絶対パスでない表示なら
    ''' Nothing。M4-175）。
    ''' </summary>
    Private Shared Function PaneFolderForCopy(pane As ExplorerPane) As String
        If Not pane.TabShown OrElse pane.ResultRows IsNot Nothing OrElse pane.Archive IsNot Nothing OrElse pane.HeaderNote IsNot Nothing Then Return Nothing
        Return FolderPath.Normalize(pane.Contents.Path)
    End Function

    ''' <summary>
    ''' 選んでいる項目を、フォルダ folder（ほかのペインが出しているフォルダ）へコピー・移動する（右クリックの「ほかのペインへコピー」「ほかのペインへ移動」。
    ''' 02 §5.1。確かめ・競合は貼り付けと同じく OS 標準。アクティブなペインは替えず、行き先のペインは監視していなければ読み直し、項目は選ばない。07 §1 の 431。
    ''' M4-175）。
    ''' </summary>
    Private Sub CopySelectionToFolder(folder As String, move As Boolean)
        Dim sources As List(Of String) = SelectedItemsForOperation()
        If sources.Count = 0 OrElse folder Is Nothing Then Return
        DropFiles(ActivePane, sources, folder, Nothing, move, what:="選んだ項目")
    End Sub

    ''' <summary>
    ''' ファイルを、OS の「プログラムから開く」の画面で選んだアプリで開く（右クリックのアプリのメニュー。02 §5.5。M4-70）。開いたら利用として数える。
    ''' 取り消したら何もしない。開けなければ、その旨をステータスバーに出す。
    ''' </summary>
    Private Sub OpenWithChosenApp(path As String)
        Try
            If ShellOpenWith.Show(Handle, path) Then AppServices.RecordUsage(path, False)
        Catch ex As Exception When TypeOf ex Is Runtime.InteropServices.COMException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                   TypeOf ex Is IO.IOException OrElse TypeOf ex Is ArgumentException
            AppServices.Log.Write(LogLevel.Warning, "「プログラムから開く」で開けなかった: " & path, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "開けません: " & IO.Path.GetFileName(path) & "（" & If(ShellPathLimit.Describe(ex, {path}), ex.Message) & "）"
        End Try
    End Sub

    ''' <summary>
    ''' 右クリックの「VS Code で開く」を出すか（02 §5.4。M4-97）。外部エディタの設定が VS Code でなく、VS Code を探し終えて見つからなかった（探せなかった）
    ''' ときだけ False。探している間は True（選ばれたら、探し終えるのを待つ）。ファイルには触れない。
    ''' </summary>
    Private Shared Function MayHaveVsCode() As Boolean
        Dim search As Task(Of String) = AppServices.FindVsCodeAsync()
        Return Not search.IsCompleted OrElse (search.Status = TaskStatus.RanToCompletion AndAlso search.Result IsNot Nothing)
    End Function

    ''' <summary>VS Code で開こうとしている（VS Code を探し終えるのを待ち、場所を確かめて起こすまで。続けて選ばれても重ねない。M4-97）。</summary>
    Private _openingVsCode As Boolean

    ''' <summary>
    ''' フォルダ folder を VS Code で開く（右クリックの「VS Code で開く」。02 §5.4。M4-97）。VS Code（<see cref="AppServices.FindVsCodeAsync"/>）を探し終える
    ''' のを待ち（「探しています」と出して 5 秒まで。過ぎたら開かずに、選び直すよう知らせる。探せなかったときは見つからないのと同じ）、開く前にフォルダが
    ''' あるかを場所ごとの関所を通して UI スレッドの外で確かめ（ターミナルと同じ。未接続・見つからない・応答しないときは開かずに知らせる）、<c>Code.exe</c> に
    ''' フォルダを 1 つの引数で渡して、シェルを通さずに UI スレッドの外で起こす（作業フォルダは指定しない）。起こせたら利用として数える。matchingPath は、
    ''' folder が候補表示の行の表示用の表記のときの照合用の表記（folder が今も同じ場所を指すかを確かめ、指さなければ照合用の表記で開いて知らせる。02 §4.2。
    ''' ほかは Nothing）。
    ''' </summary>
    Private Async Sub OpenFolderInVsCode(folder As String, matchingPath As String)
        If _openingVsCode OrElse IsDisposed OrElse FolderPath.Normalize(folder) Is Nothing Then Return
        _openingVsCode = True
        Try
            Dim search As Task(Of String) = AppServices.FindVsCodeAsync()
            If Not search.IsCompleted Then
                ' PATH のネットワークの場所などで探すのが長引いているときは、待っていることを出す（終わったら消す）
                MessageLabel.ShowOwned("VS Code を探しています...", StatusNoticeOwner.ToolSearch)
                Await Task.WhenAny(search, Task.Delay(LocationProbe.OpenTimeout))
                If IsDisposed Then Return
                MessageLabel.ClearIfOwnedBy(StatusNoticeOwner.ToolSearch)
                If Not search.IsCompleted Then
                    ' 探すのは裏で続け、結果を覚える（次に選んだときに使う）
                    MessageLabel.PlainText = "VS Code を探しています（しばらくしてから選び直してください）"
                    Return
                End If
            End If
            ' 探せなかった（想定外の例外。AppServices が記録した）ときは、見つからないのと同じ
            Dim code As String = If(search.Status = TaskStatus.RanToCompletion, search.Result, Nothing)
            If code Is Nothing Then
                MessageLabel.PlainText = "VS Code が見つかりません（設定の外部エディタに Code.exe を指定すると使えます）"
                Return
            End If
            Dim target As String = Await PrepareFolderToOpenAsync(folder, matchingPath, "VS Code で開く")
            If target Is Nothing OrElse IsDisposed Then Return
            Dim launch As EditorLaunch = ExternalEditor.PrepareVsCodeFolder(code, target)
            ' 実行ファイルのパスが相対だと、今のフォルダから探すことになる。起こさない（ほかの外部のプログラムと同じく、絶対のパスだけ）
            If Not IO.Path.IsPathRooted(launch.FileName) Then
                AppServices.Log.Write(LogLevel.Warning, "VS Code の実行ファイルのパスが絶対のパスでないので、起動しなかった: " & launch.FileName)
                MessageLabel.PlainText = "VS Code の実行ファイルのパスが絶対のパスでないので、起動しませんでした（設定の外部エディタに Code.exe のフルパスを指定してください）"
                Return
            End If
            Try
                ' 実行ファイルがネットワークの場所にあっても画面を止めないよう、起動は UI スレッドの外で行う
                ' 作業フォルダは実行ファイルのフォルダ（今のフォルダに置かれたファイルを読み込ませない。M4-327）
                Await Platform.ExternalProgram.StartAsync(launch.FileName, launch.Arguments, IO.Path.GetDirectoryName(launch.FileName))
            Catch ex As Exception When TypeOf ex Is ComponentModel.Win32Exception OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is InvalidOperationException
                ' 実行ファイルがない・起動できない（想定内）
                AppServices.Log.Write(LogLevel.Warning, "VS Code を起動できなかった: " & launch.FileName, ex)
                If Not IsDisposed Then MessageLabel.PlainText = "VS Code を起動できませんでした（" & ex.Message & "）"
                Return
            End Try
            AppServices.Log.Write(LogLevel.Info, "VS Code で開いた: " & target & "（" & launch.FileName & "）")
            AppServices.RecordUsage(target, True)
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "VS Code で開く途中で想定外のエラー: " & folder, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "VS Code で開けませんでした（ログを確認してください）"
        Finally
            _openingVsCode = False
        End Try
    End Sub

    ''' <summary>ビューワでフォルダを開こうとしている（場所を確かめている間。続けて選ばれても重ねない。M4-101）。</summary>
    Private _openingViewerFolder As Boolean

    ''' <summary>
    ''' フォルダ folder をビューワで開く（右クリックの「ビューワで開く」。02 §7.3。M4-101）。開く前に、VS Code で開くと同じく開くフォルダを決めて確かめ
    ''' （<see cref="PrepareFolderToOpenAsync"/>）、ビューワで開く（使い回しは文書と同じ。ビューワがパネルの根をそのフォルダにして、README.md か先頭の
    ''' Markdown を出し、そのフォルダを利用として数える。編集モードの確かめでやめたら数えない）。matchingPath は <see cref="OpenFolderInVsCode"/> と同じ。
    ''' </summary>
    Private Async Sub OpenFolderInViewer(folder As String, matchingPath As String)
        If _openingViewerFolder OrElse IsDisposed OrElse FolderPath.Normalize(folder) Is Nothing Then Return
        _openingViewerFolder = True
        Try
            Dim target As String = Await PrepareFolderToOpenAsync(folder, matchingPath, "ビューワで開く")
            If target Is Nothing OrElse IsDisposed Then Return
            Dim host As HostForm = My.Application.Host
            If host Is Nothing Then Return
            host.OpenViewerFolder(target)
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワでフォルダを開く途中で想定外のエラー: " & folder, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "ビューワで開けませんでした（ログを確認してください）"
        Finally
            _openingViewerFolder = False
        End Try
    End Sub

    ''' <summary>
    ''' 項目の右クリックでフォルダを開くときの表記（02 §4.2。M4-97・M4-101）。候補表示の行で表示用の表記（割り当てたドライブなど）があれば、表示用の表記と
    ''' 照合用の表記（「場所を開く」と同じく、表示用の表記で開く）。ほかは folder と Nothing。
    ''' </summary>
    Private Function FolderToOpen(folder As String) As Tuple(Of String, String)
        Dim rowIndex As Integer = ActivePane.FocusedSelectedIndex()
        Dim row As SearchResultRow = If(ActivePane.IsShowingResults AndAlso rowIndex >= 0 AndAlso rowIndex < ActivePane.ResultRows.Count, ActivePane.ResultRows(rowIndex), Nothing)
        If row IsNot Nothing AndAlso Not String.IsNullOrEmpty(row.DisplayPath) AndAlso Not String.Equals(row.DisplayPath, row.FullPath, StringComparison.Ordinal) Then
            Return Tuple.Create(row.DisplayPath, row.FullPath)
        End If
        Return Tuple.Create(folder, CType(Nothing, String))
    End Function

    ''' <summary>
    ''' 右クリックの項目でフォルダをほかのもの（ビューワ・VS Code）で開く前に、開くフォルダを決めて確かめる（02 §5.4・§7.3。M4-97・M4-101）。matchingPath が
    ''' あれば（folder が候補表示の行の表示用の表記）、folder が今も同じ場所を指すかを確かめ、指さなければ照合用の表記にして知らせる（07 §1 #315）。続けて、
    ''' フォルダがあるかを場所ごとの関所を通して UI スレッドの外で確かめ（ターミナルと同じ）、見つからない・未接続（応答しないときを含む）なら、記録して
    ''' ステータスバーに出し、Nothing を返す。開けるなら開くフォルダ（正規化したもの）。what は記録に使う操作の名前（「VS Code で開く」など）。
    ''' </summary>
    Private Async Function PrepareFolderToOpenAsync(folder As String, matchingPath As String, what As String) As Task(Of String)
        Dim target As String = FolderPath.Normalize(folder)
        If target Is Nothing Then Return Nothing
        If matchingPath IsNot Nothing AndAlso Not String.Equals(target, matchingPath, StringComparison.Ordinal) Then
            Dim chosen As String = FolderPath.Normalize(Await AppServices.ChooseOpenPathAsync(target, matchingPath))
            If IsDisposed OrElse chosen Is Nothing Then Return Nothing
            If Not String.Equals(chosen, target, StringComparison.Ordinal) Then MessageLabel.PlainText = AppServices.DisplayPathFallbackNotice(chosen)
            target = chosen
        End If
        Dim status As LocationStatus = (Await AppServices.Locations.CheckAsync(target, LocationProbe.OpenTimeout, readInsideUnavailableRoot:=True)).Status
        If IsDisposed Then Return Nothing
        If Not AllowsFolderStatus(status, target, what) Then Return Nothing
        Return target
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
            If Not IsDisposed Then MessageLabel.PlainText = "開けません: " & IO.Path.GetFileName(path) & "（" & If(ShellPathLimit.Describe(ex, {path}), ex.Message) & "）"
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
        MessageLabel.PlainText = "このフォルダ以下を再スキャンしています: " & folder
        Try
            Dim result As Core.Index.FolderRescanResult = Await service.RescanFolderAsync(folder)
            If IsDisposed Then Return
            Select Case result.Outcome
                Case Core.Index.FolderRescanOutcome.Rescanned
                    MessageLabel.PlainText = String.Format(Globalization.CultureInfo.CurrentCulture, "再スキャンしました（追加 {0:N0}・更新 {1:N0}・削除 {2:N0}）: {3}",
                                                      result.Scan.EntryCount, result.Scan.UpdatedCount, result.Scan.RemovedCount, folder)
                    If result.Scan.EntryCount + result.Scan.UpdatedCount + result.Scan.RemovedCount > 0 AndAlso AppServices.FullText IsNot Nothing Then AppServices.FullText.RequestReconcile()
                Case Core.Index.FolderRescanOutcome.RootQueued
                    MessageLabel.PlainText = "ルートの再スキャンを予約しました: " & folder
                Case Else
                    MessageLabel.PlainText = "再スキャンできませんでした（索引の外・未接続・列挙できないなど）: " & folder
            End Select
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "このフォルダ以下を再スキャンできなかった: " & folder, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "再スキャンできませんでした（ログを確認してください）"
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
    ''' フォルダを出したら、少し待ってから、アプリ自身の無害なファイル（exe の隣の <c>THIRDPARTY-NOTICES.txt</c>。なければ exe 自身）の右クリックメニューを、
    ''' 呼ぶたびに作る STA スレッドで作って捨てる（UI スレッドで行うと、その間画面が止まるため）。表示中のフォルダのファイルは使わない（利用者の操作なしに、
    ''' 名前順で先頭の <c>.lnk</c> など、リンク先を持つファイルをシェルに読ませないため。S-25。M4-321）。失敗は記録するだけ。
    ''' </summary>
    Private Sub WarmUpContextMenu(contents As FolderContents)
        If contents Is Nothing OrElse String.IsNullOrEmpty(contents.Path) Then Return
        If Threading.Interlocked.Exchange(_contextMenuWarmedUp, 1) <> 0 Then Return
        Dim appFolder As String = AppDomain.CurrentDomain.BaseDirectory
        ' アプリのフォルダが固定ドライブにあるときだけ（ネットワークの場所に置いたときは、裏のスレッドでも長く待つことがあるので、空打ちしない）
        If Not IsOnFixedDrive(appFolder) Then Return
        Dim notices As String = IO.Path.Combine(appFolder, "THIRDPARTY-NOTICES.txt")
        Dim exe As String = Application.ExecutablePath
        Task.Delay(1000).ContinueWith(
            Function(previous) StaWorker.RunAsync("ShellContextMenuWarmUp",
                Function()
                    Dim target As String = If(IO.File.Exists(notices), notices, exe)
                    Dim watch As Stopwatch = Stopwatch.StartNew()
                    Using menu As New ShellContextMenu(IntPtr.Zero, {target}, canRename:=False)
                    End Using
                    Return watch.Elapsed.TotalMilliseconds
                End Function).ContinueWith(
                    Sub(done)
                        If done.IsFaulted Then
                            AppServices.Log.Write(LogLevel.Info, "右クリックメニューの空打ちができなかった", done.Exception.GetBaseException())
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
        Dim index As Integer = ActivePane.FocusedSelectedIndex()
        If index < 0 Then Return ActivePane.List.PointToScreen(New Point(LogicalToDeviceUnits(8), LogicalToDeviceUnits(8)))
        ActivePane.List.EnsureVisible(index)
        Dim bounds As Rectangle = ActivePane.List.GetItemRect(index, ItemBoundsPortion.Label)
        Return ActivePane.List.PointToScreen(New Point(bounds.Left + LogicalToDeviceUnits(16), bounds.Bottom))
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
