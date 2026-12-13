Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.FullText
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウの検索（02 §3、03 §1.2。M1-84〜）。検索ボックスの入力から名前検索を走らせ、結果を受け取る。
' 検索は NameSearchRunner がバックグラウンドで索引の読み取りのロックの中で行い、ここでは UI スレッドで始め・受け取る
' （受け取ったら、今の検索かを確かめてから使う）。XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>名前検索を走らせるもの（索引の置き場所ごと。置き場所が替わったら作り直す）と、その置き場所。</summary>
    Private _searchRunner As NameSearchRunner
    Private _searchStore As IndexStore

    ''' <summary>索引の読み込みを待っている入力があるか（読み込みが終わったら同じクエリで検索する。02 §3.1）。</summary>
    Private _searchWaitingForIndex As Boolean

    ''' <summary>
    ''' 利用実績・ピンの写し（02 §3.7 のグループ 1。<see cref="QuickAccessRanking.GetSnapshot"/>）。作るときにデータベースを読むので、
    ''' UI スレッドの外で作っておき、検索ではそのときある写しを使う（Volatile で読み書きする）。
    ''' </summary>
    Private _quickAccessSnapshot As QuickAccessSnapshot

    ''' <summary>写しを作り直している最中なら 1。</summary>
    Private _quickAccessRefreshing As Integer

    ''' <summary>
    ''' 写しを作れなかった時刻（Stopwatch の Ticks。0 なら失敗していない）。失敗が続くときは、しばらく頼み直さず、記録も最初の 1 回だけにする
    ''' （入力のたびにデータベースを読み直し、ログを膨らませないため）。
    ''' </summary>
    Private _quickAccessFailedAt As Long

    ''' <summary>写しを作れなかった後、頼み直すまで待つ時間。</summary>
    Private Shared ReadOnly QuickAccessRetryInterval As TimeSpan = TimeSpan.FromSeconds(5)

    ''' <summary>検索をやめた（ウィンドウを閉じた）。閉じた後に届いた呼び出しでは検索しない。</summary>
    Private _searchStopped As Boolean

    ''' <summary>ステータスバーの知らせが、検索のもの（件数・読み込み中など）か。クエリを消したときに、検索のものだけを消すため。</summary>
    Private _showingSearchMessage As Boolean

    ''' <summary>検索モード（02 §3.2。M1-84a）。本文（全文検索）は M3 で足す。</summary>
    Private _searchMode As SearchMode = SearchMode.All

    ''' <summary>検索ボックスの入力をコードで変えている間は True（その変化では検索しない）。</summary>
    Private _suppressSearch As Boolean

    ''' <summary>一致箇所を強調する太字（一覧のフォントから作る。DPI が変わってフォントが替わったら作り直す）。</summary>
    Private _boldListFont As Font
    Private _boldListFontBase As Font

    ''' <summary>候補を作り始めた回数（作っている間に入力が始まったら、古い候補を出さない）。</summary>
    Private _candidatesVersion As Integer

    ''' <summary>検索を始め、まだ結果を受け取っていない（M1-87。検索ボックスの Enter で、今の入力の結果を待つため）。</summary>
    Private _searchPending As Boolean

    ''' <summary>検索ボックスで Enter を押したが、今の入力の結果がまだない。結果が出たら、選んだ項目（先頭）を開く（M1-87）。</summary>
    Private _openWhenReady As Boolean

    ''' <summary>利用実績・ピンの写しを初めて作り終えた（作れなかったときも。M1-87）。</summary>
    Private _quickAccessSettled As Boolean

    ''' <summary>写しを作る最初の試みを終えたら 1（そのとき 1 回だけ UI スレッドへ知らせる）。</summary>
    Private _quickAccessFirstAttemptDone As Integer

    ''' <summary>結果を待って開く Enter を押した時刻（Stopwatch のタイムスタンプ）。</summary>
    Private _openRequestedAt As Long

    ''' <summary>結果を待って開くのが「場所を開く」（Ctrl+Enter。M1-89）か。</summary>
    Private _openLocationWhenReady As Boolean

    ''' <summary>開けなかったので、索引から消すかを確かめ直している項目のパス（同じ項目を重ねて確かめない。M1-89a）。</summary>
    Private ReadOnly _checkingMissing As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>Enter の後、利用実績・ピンの写しの用意を待つ上限（超えたら、写しなしの結果で開く）。</summary>
    Private Shared ReadOnly QuickAccessWaitLimit As TimeSpan = TimeSpan.FromSeconds(2)

    ''' <summary>検索を使い始める（ウィンドウを開いたとき）。</summary>
    Private Sub StartSearch()
        Dim service As IndexService = AppServices.Index
        If service IsNot Nothing Then
            AddHandler service.Loaded, AddressOf IndexService_Loaded
            AddHandler service.ConfigurationChanged, AddressOf IndexService_ConfigurationChanged
        End If
        ' 起動時のモード（固定のモードがあればそれ、なければ最後に使ったモード。02 §3.2。M1-84b・M3-35）
        ShowSearchMode(AppServices.Settings.Search.InitialMode)
        ' 場所の列は検索結果のとき、抜粋の列は本文検索の結果のときだけ出す（列の幅は、デザイナの並びでの位置で覚えておく。M3-08）
        For Each pane As ExplorerPane In _panes
            pane.List.Columns.Remove(pane.LocationColumn)
            pane.List.Columns.Remove(pane.SnippetColumn)
            pane.ShownColumns = ListColumns.Folder
        Next
        RefreshQuickAccessSnapshot()
        ' 本文索引の進み具合（ステータスバー・本文検索の「作成中」の知らせ。M3-08）
        AddHandler AppServices.FullTextProgressChanged, AddressOf AppServices_FullTextProgressChanged
        UpdateFullTextStatus()
    End Sub

    ''' <summary>検索をやめる（ウィンドウを閉じたとき）。</summary>
    Private Sub StopSearch()
        _searchStopped = True
        SearchDelayTimer.Stop()
        Dim service As IndexService = AppServices.Index
        If service IsNot Nothing Then
            RemoveHandler service.Loaded, AddressOf IndexService_Loaded
            RemoveHandler service.ConfigurationChanged, AddressOf IndexService_ConfigurationChanged
        End If
        If _searchRunner IsNot Nothing Then _searchRunner.Dispose()
        _searchRunner = Nothing
        _searchStore = Nothing
        RemoveHandler AppServices.FullTextProgressChanged, AddressOf AppServices_FullTextProgressChanged
        SnippetTimer.Stop()
        _fullTextRunner.Dispose()
        _snippetRunner.Dispose()
        If _boldListFont IsNot Nothing Then _boldListFont.Dispose()
        _boldListFont = Nothing
    End Sub

    Private Sub AllModeButton_Click(sender As Object, e As EventArgs) Handles AllModeButton.Click
        SetSearchMode(SearchMode.All)
    End Sub

    Private Sub FolderModeButton_Click(sender As Object, e As EventArgs) Handles FolderModeButton.Click
        SetSearchMode(SearchMode.Folders)
    End Sub

    Private Sub FileModeButton_Click(sender As Object, e As EventArgs) Handles FileModeButton.Click
        SetSearchMode(SearchMode.Files)
    End Sub

    Private Sub MarkdownModeButton_Click(sender As Object, e As EventArgs) Handles MarkdownModeButton.Click
        SetSearchMode(SearchMode.Markdown)
    End Sub

    Private Sub ContentModeButton_Click(sender As Object, e As EventArgs) Handles ContentModeButton.Click
        SetSearchMode(SearchMode.Body)
    End Sub

    ''' <summary>
    ''' 検索モードを切り替える（02 §3.2）。最後に使ったモードとして設定に覚え（すべてのウィンドウで共通。保存は設定の保存で行う。M1-84b）、
    ''' 入力があれば待たずに検索し直す。入力が空なら、表示は変えない（候補表示はモードによらない。フォルダ表示のまま候補表示にもしない。M1-98）。
    ''' </summary>
    Private Sub SetSearchMode(mode As SearchMode)
        ' 条件を変えたら、Enter で待っていた項目は開かない
        _openWhenReady = False
        ShowSearchMode(mode)
        AppServices.Settings.Search.LastMode = mode
        If String.IsNullOrWhiteSpace(SearchBox.Text) Then Return
        SearchDelayTimer.Stop()
        ' 変換中なら、確定を待ってから検索する（入力の待ちと同じ）。空の入力も RunSearch が後始末する
        If NativeMethods.IsComposing(SearchBox.Handle) Then
            SearchDelayTimer.Start()
            Return
        End If
        RunSearch(ActivePane)
    End Sub

    ''' <summary>モードを、検索し直さずにボタンへ映す。</summary>
    Private Sub ShowSearchMode(mode As SearchMode)
        _searchMode = mode
        AllModeButton.Checked = mode = SearchMode.All
        FolderModeButton.Checked = mode = SearchMode.Folders
        FileModeButton.Checked = mode = SearchMode.Files
        MarkdownModeButton.Checked = mode = SearchMode.Markdown
        ContentModeButton.Checked = mode = SearchMode.Body
        ' 入力が止まってから検索するまでの待ち（名前検索は約 30 ms〔02 §3.1〕、本文検索は 200 ms〔02 §3.9。M3-08〕）
        SearchDelayTimer.Interval = If(mode = SearchMode.Body, 200, 30)
        ' 本文検索は正規表現・フルパス照合に対応しない（02 §3.9）ので、ボタンは押せないようにする（押した状態は覚えておき、名前検索に戻したら効く）
        RegexButton.Enabled = mode <> SearchMode.Body
        FullPathButton.Enabled = mode <> SearchMode.Body
    End Sub

    ''' <summary>
    ''' 正規表現のボタン（02 §3.4。M3-33）を切り替えた。ON なら ext: 以外の語を正規表現として照合する。ウィンドウごとに持ち、ウィンドウを開いたときは OFF から
    ''' 始める。検索結果を出していれば、待たずに検索し直す（範囲を切り替えたときと同じ）。
    ''' </summary>
    Private Sub RegexButton_CheckedChanged(sender As Object, e As EventArgs) Handles RegexButton.CheckedChanged
        RerunSearchAfterConditionChanged()
    End Sub

    ''' <summary>
    ''' フルパス照合のボタン（02 §3.4。M3-33a）を切り替えた。ON ならすべての語をフルパスに当てる。正規表現のボタンと同じく、ウィンドウごとに持ち、ウィンドウを
    ''' 開いたときは OFF から始め、検索結果を出していれば待たずに検索し直す。
    ''' </summary>
    Private Sub FullPathButton_CheckedChanged(sender As Object, e As EventArgs) Handles FullPathButton.CheckedChanged
        RerunSearchAfterConditionChanged()
    End Sub

    ''' <summary>
    ''' Ctrl+Shift+L: フルパス照合のボタンを切り替える（ボタンを押したのと同じく、検索結果を出していれば検索し直す）。本文モードではボタンを押せないので、
    ''' 切り替えずにわけを出す（02 §3.4。07 §4 の 11。M4-192）。
    ''' </summary>
    Private Sub ToggleFullPathMatch()
        If _searchMode = SearchMode.Body Then
            MessageLabel.Text = "本文モードでは、フルパス照合は使えません（名前の検索で切り替えられます）"
            Return
        End If
        FullPathButton.Checked = Not FullPathButton.Checked
    End Sub

    ''' <summary>フルパス照合のボタンが効いているか（名前検索で ON のとき）。</summary>
    Private ReadOnly Property FullPathMode As Boolean
        Get
            Return FullPathButton.Checked AndAlso _searchMode <> SearchMode.Body
        End Get
    End Property

    ''' <summary>正規表現のボタンが効いているか（名前検索で ON のとき）。</summary>
    Private ReadOnly Property RegexMode As Boolean
        Get
            Return RegexButton.Checked AndAlso _searchMode <> SearchMode.Body
        End Get
    End Property

    ''' <summary>
    ''' 検索の範囲（全体／このフォルダ以下／このフォルダ直下。02 §3.3、M1-88・M4-03）を切り替えた。検索結果を出していれば、待たずに検索し直す
    ''' （候補表示は範囲によらない）。利用者が選んだ範囲は、前回の範囲として設定に覚える（新しいウィンドウはその範囲から始める。履歴から戻したときは覚えない）。
    ''' </summary>
    Private Sub ScopeComboBox_SelectedIndexChanged(sender As Object, e As EventArgs) Handles ScopeComboBox.SelectedIndexChanged
        If Not _settingScope AndAlso ScopeComboBox.SelectedIndex >= 0 Then AppServices.Settings.Search.LastScope = CType(ScopeComboBox.SelectedIndex, SearchScope)
        RerunSearchAfterConditionChanged()
    End Sub

    ''' <summary>範囲の選択を、覚えずに替える（ウィンドウを開いたとき・履歴から戻したとき）。</summary>
    Private Sub SetScopeWithoutRemembering(scope As SearchScope)
        Dim index As Integer = CInt(scope)
        If index < 0 OrElse index >= ScopeComboBox.Items.Count Then index = 0
        _settingScope = True
        Try
            ScopeComboBox.SelectedIndex = index
        Finally
            _settingScope = False
        End Try
    End Sub

    ''' <summary>範囲の選択を、覚えずに替えている間 True。</summary>
    Private _settingScope As Boolean

    ''' <summary>今の範囲の選択（02 §3.3）。</summary>
    Private ReadOnly Property SelectedScope As SearchScope
        Get
            Return If(ScopeComboBox.SelectedIndex < 0, SearchScope.All, CType(ScopeComboBox.SelectedIndex, SearchScope))
        End Get
    End Property

    ''' <summary>
    ''' 検索の条件（範囲・正規表現・フルパス照合）を変えた。Enter で待っていた項目は開かず、検索結果を出していれば待たずに検索し直す（候補表示・空の入力では
    ''' 何もしない。変換中なら、確定を待ってから）。
    ''' </summary>
    Private Sub RerunSearchAfterConditionChanged()
        ' タブを切り替えて、そのタブの条件を戻している間は、検索し直さない（M4-19）
        If _restoringTab Then Return
        _openWhenReady = False
        If Not ActivePane.IsShowingResults OrElse ActivePane.ShowingCandidates OrElse String.IsNullOrWhiteSpace(SearchBox.Text) Then Return
        SearchDelayTimer.Stop()
        If NativeMethods.IsComposing(SearchBox.Handle) Then
            SearchDelayTimer.Start()
            Return
        End If
        RunSearch(ActivePane)
    End Sub

    ''' <summary>
    ''' 範囲が「このフォルダ以下」「このフォルダ直下」なら、ペインの場所（表示中のフォルダ。検索結果を出す前に表示していたフォルダ。タブを出し直している途中は
    ''' 履歴の今の項目。<see cref="PaneFolder"/>。M4-184）。「全体」なら Nothing。場所が空なのは、ウィンドウを開いて最初のフォルダを読み終えるまでの間だけ（親の
    ''' ない表示〔PC など〕は持たない）。その間は全体を探す。
    ''' </summary>
    Private Function SearchScopePath(pane As ExplorerPane, scope As SearchScope) As String
        Dim folder As String = PaneFolder(pane)
        If scope = SearchScope.All OrElse String.IsNullOrEmpty(folder) Then Return Nothing
        Return folder
    End Function

    ''' <summary>
    ''' 入力の範囲（02 §3.4、M4-05）。先頭の <c>./</c> があれば、そのクエリだけ「このフォルダ直下」（範囲の選択は変えない）。なければ範囲の選択のとおり。
    ''' </summary>
    Private Function QueryScope(text As String) As SearchScope
        Return If(ScopePrefix.HasPrefix(text, RegexMode), SearchScope.Children, SelectedScope)
    End Function

    ''' <summary>入力から先頭の <c>./</c> を外したもの（クエリの解析に渡す。M4-05）。</summary>
    Private Function QueryText(text As String) As String
        Dim rest As String = Nothing
        ScopePrefix.TryStrip(text, rest, RegexMode)
        Return rest
    End Function

    ''' <summary>索引のルートがないときの知らせ（02 §2.2、M1-103。ルートがあれば Nothing）。</summary>
    Private Shared Function NoRootsNotice() As String
        Return If(AppServices.HasNoRoots, "索引のルートがありません。設定（Ctrl+,）で追加してください。", Nothing)
    End Function

    ''' <summary>範囲の索引の状況を、結果の上に出す知らせにする（対象なら Nothing。02 §3.3、07 §1 #77）。</summary>
    Private Shared Function ScopeNotice(coverage As ScopeCoverage) As String
        Select Case coverage
            Case ScopeCoverage.NotIndexed
                Return "このフォルダは索引の対象外です。範囲を「全体」にすると、索引の中を探せます。"
            Case ScopeCoverage.Partial
                Return "このフォルダは一部だけが索引の対象です（中にあるルートの中だけを探しました）。"
            Case Else
                Return Nothing
        End Select
    End Function

    ''' <summary>入力が変わった。入力が止まってから（約 30 ms。02 §3.1）検索する。</summary>
    Private Sub SearchBox_TextChanged(sender As Object, e As EventArgs) Handles SearchBox.TextChanged
        If _suppressSearch Then Return
        ' Enter の後に打ち足したら、前の入力の結果は開かない
        _openWhenReady = False
        SearchDelayTimer.Stop()
        SearchDelayTimer.Start()
    End Sub

    Private Sub SearchDelayTimer_Tick(sender As Object, e As EventArgs) Handles SearchDelayTimer.Tick
        SearchDelayTimer.Stop()
        ' 日本語入力の変換中は検索しない。確定したときに入力の変化が届かない IME もあるので、変換が終わるまで同じ間隔で確かめ直す
        If NativeMethods.IsComposing(SearchBox.Handle) Then
            SearchDelayTimer.Start()
            Return
        End If
        RunSearch(ActivePane)
    End Sub

    ''' <summary>
    ''' 索引の設定を差し替えた（設定ウィンドウの適用。04 §4.6、M1-100a。作業のスレッドから届く）。UNC のルートが変わったら、サイドバーの
    ''' ドライブ／ネットワークを並べ直す（変わらなければ、選んでいる項目を保つため作り直さない）。検索結果を出していれば検索し直し、候補表示なら作り直す
    ''' （ステータスバーは StatusChanged で直る）。
    ''' </summary>
    Private Sub IndexService_ConfigurationChanged(sender As Object, e As EventArgs)
        PostToUi(
            Sub()
                If IsDisposed Then Return
                If _drivesNode IsNot Nothing Then
                    Dim shares As IReadOnlyList(Of String) = RootLayout.Create(AppServices.Settings.Indexing.Roots).UncPaths()
                    Dim shown As List(Of String) = _drivesNode.Nodes.Cast(Of TreeNode)().Select(Function(node) TryCast(node.Tag, String)).
                        Where(Function(tag) tag IsNot Nothing AndAlso tag.StartsWith("\\", StringComparison.Ordinal)).ToList()
                    If Not shares.SequenceEqual(shown, StringComparer.OrdinalIgnoreCase) Then LoadDrives()
                End If
                If Not ActivePane.IsShowingResults Then Return
                If ActivePane.ShowingCandidates Then
                    ' 候補表示も作り直す（「索引のルートがありません」の知らせ・未接続の印を、新しいルートに合わせる。選んでいた項目は選び直す）
                    ShowCandidates(ActivePane, SelectedResultPath(ActivePane))
                ElseIf Not String.IsNullOrWhiteSpace(SearchBox.Text) Then
                    RunSearch(ActivePane)
                End If
            End Sub)
    End Sub

    ''' <summary>索引を読み込み終えた（作業のスレッドから）。読み込みを待っている入力があれば、同じクエリで検索する（02 §3.1）。</summary>
    Private Sub IndexService_Loaded(sender As Object, e As EventArgs)
        PostToUi(
            Sub()
                ' 最初の検索の画面の側の処理を、アイドルのときに一度通しておく（M3-00d）
                ScheduleSearchWarmUp()
                If _searchWaitingForIndex Then
                    RunSearch(ActivePane)
                ElseIf ActivePane.ShowingCandidates AndAlso ActivePane.CandidatesWithoutIndex AndAlso String.IsNullOrWhiteSpace(SearchBox.Text) Then
                    ' 索引の読み込みの前に作った候補は、すべて索引の外として確かめていたので、索引の情報で作り直す（選んでいた項目は選び直す。07 §1 #83）
                    ShowCandidates(ActivePane, SelectedResultPath(ActivePane))
                End If
            End Sub)
    End Sub

    ' ---- 検索の空打ち（M3-00d。07 §4 の 6 の推奨 (b)） ----

    ''' <summary>検索の画面の側の空打ちを始めた（アプリで 1 回だけ。JIT と描画の準備はプロセスで共有する）。</summary>
    Private Shared _searchWarmUpStarted As Integer

    ''' <summary>索引を読み込んだ後の最初のアイドルのときに、検索の画面の側の空打ちをする（まだしていなければ）。</summary>
    Private Sub ScheduleSearchWarmUp()
        If Volatile.Read(_searchWarmUpStarted) <> 0 OrElse IsDisposed Then Return
        AddHandler Application.Idle, AddressOf WarmUpSearchOnIdle
    End Sub

    Private Sub WarmUpSearchOnIdle(sender As Object, e As EventArgs)
        RemoveHandler Application.Idle, AddressOf WarmUpSearchOnIdle
        WarmUpSearchUi()
    End Sub

    ''' <summary>
    ''' 起動直後の最初の検索が、JIT と最初の描画の準備の分だけ遅くならないように（M1-85 の「画面を含めて 100 ms」。07 §4 の 6 の推奨 (b)。M3-00d）、
    ''' 画面に出さずに、検索の流れ（別の検索の走らせ役で、読み取りのロックの中で行を作る）と、行の文字の整形・アイコンの引き当て・名前の強調の描画
    ''' （画面の外のビットマップに描く）を一度通しておく。一覧や表示の状態には触れない。利用者がもう検索を始めていたら、しない。失敗しても、最初の検索が
    ''' 少し遅くなるだけなので、記録だけにする。
    ''' </summary>
    Private Async Sub WarmUpSearchUi()
        If IsDisposed OrElse Interlocked.Exchange(_searchWarmUpStarted, 1) <> 0 Then Return
        Try
            Dim service As IndexService = AppServices.Index
            Dim store As IndexStore = If(service Is Nothing, Nothing, service.Store)
            If store Is Nothing OrElse ActivePane.IsShowingResults Then Return
            Dim watch As Stopwatch = Stopwatch.StartNew()
            Dim query As SearchQuery = SearchQuery.Parse("s")
            Dim options As New SearchOptions With {.Mode = SearchMode.All, .MarkdownExtensions = AppServices.Settings.General.MarkdownExtensions.ToArray(),
                                                   .QuickAccess = Volatile.Read(_quickAccessSnapshot), .SortColumn = SearchSortColumn.Relevance,
                                                   .Fuzzy = AppServices.Settings.Search.FuzzySearch}
            Dim unavailableRoots As HashSet(Of UShort) = service.GetUnavailableRootIds()
            Dim presentation As SearchPresentation
            Using runner As New NameSearchRunner(store)
                presentation = Await runner.Start(query, options,
                                                  Function(index As NameIndex, result As NameSearchResult)
                                                      Return New SearchPresentation(SearchResultRows.Create(index, result, query, options.QuickAccess, unavailableRoots:=unavailableRoots),
                                                                                    result.TotalCount, ScopeCoverage.Indexed)
                                                  End Function)
            End Using
            ' 待つ間に、利用者が検索を始めた（その検索の邪魔をしない）
            If IsDisposed OrElse ActivePane.IsShowingResults Then Return
            Dim height As Integer = LogicalToDeviceUnits(24)
            Using canvas As New Bitmap(LogicalToDeviceUnits(400), height), graphics As Graphics = Graphics.FromImage(canvas)
                Dim bounds As New Rectangle(0, 0, canvas.Width, height)
                For Each row As SearchResultRow In presentation.Rows.Take(20)
                    If row.Kind = SearchRowKind.Header Then Continue For
                    ' 行の文字の整形と、拡張子のアイコン（結果は使わない。JIT と描画の準備を通すための呼び出し。ファイルごとのアイコンは読まない。ファイルに触れない）
                    Dim text As String = FormatResultTime(row) & FolderContents.FormatSize(row.Size, row.IsFolder) & row.Location
                    Dim info As ShellIconInfo = IconForKey(If(row.ShellIconKey, IO.Path.GetExtension(row.Name).ToLowerInvariant()))
                    DrawSegments(ActivePane, graphics, row.Name, row.NameHighlights, 0, bounds, SystemColors.WindowText, SystemColors.HotTrack)
                Next
            End Using
            AppServices.Log.Write(LogLevel.Debug, String.Format(Globalization.CultureInfo.InvariantCulture, "検索の画面の側を空打ちした（{0} 件、{1:F0} ms）",
                                                                presentation.TotalCount, watch.Elapsed.TotalMilliseconds))
        Catch ex As Exception
            ' 最初の検索が少し遅くなるだけ（記録して続ける。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Warning, "検索の画面の側を空打ちできなかった（最初の検索が少し遅くなるだけ）", ex)
        End Try
    End Sub

    ''' <summary>検索ボックスの入力で検索する（UI スレッド）。結果は、今の検索のものだけを表示する。</summary>
    Private Async Sub RunSearch(pane As ExplorerPane)
        If _searchStopped OrElse IsDisposed Then Return
        Dim text As String = SearchBox.Text
        _searchWaitingForIndex = False
        If String.IsNullOrWhiteSpace(text) Then
            ' クエリを消した。検索結果ならフォルダ表示に戻る（フォーカスは検索ボックスのまま）。候補表示なら作り直す（F5 など）。フォルダ表示なら何もしない
            ' （↓ で作っている途中の候補は、そのまま出す）（02 §3.1 の表、M4-01。検索の知らせも消す）
            CancelSearches(pane)
            _searchWaitingForFullText = False
            _searchPending = False
            _openWhenReady = False
            If _showingSearchMessage Then ShowSearchMessage("")
            If pane.ShowingCandidates Then
                ShowCandidates(pane, SelectedResultPath(pane))
            ElseIf pane.IsShowingResults Then
                LeaveCandidatesToFolder(pane)
            End If
            Return
        End If
        ' 入力が始まったら、作っている途中の候補は出さない
        _candidatesVersion += 1
        If _searchMode = SearchMode.Body Then
            ' 本文モード（M3-08）
            RunFullTextSearch(pane, text)
            Return
        End If
        _searchWaitingForFullText = False
        ' 先頭の ./ は、ほかの解析より先に外す（そのクエリだけ範囲を「このフォルダ直下」にする。02 §3.4、M4-05）
        Dim scope As SearchScope = QueryScope(text)
        Dim query As SearchQuery = SearchQuery.Parse(QueryText(text), RegexMode)
        ' 語が残らない入力（`!`・`ext:` だけなど）は、直前の表示を残し、検索し直さない（02 §3.1、07 §1 #55）
        If query.IsEmpty Then Return
        ' zip の中で、範囲が「このフォルダ以下」「このフォルダ直下」なら、zip の目録から探す（索引には zip の中の項目がない。02 §5.6。M4-112）
        If scope <> SearchScope.All AndAlso IsInZip(pane) Then
            RunZipSearch(pane, text, query, scope)
            Return
        End If
        Dim service As IndexService = AppServices.Index
        Dim store As IndexStore = If(service Is Nothing, Nothing, service.Store)
        If store Is Nothing Then
            ' 索引の読み込みを待つ（02 §3.1: 入力は受け付け、一覧に「索引を読み込み中」と出す。読み込みが終わったら同じクエリで検索し、それまでは Enter で何も開かない）
            CancelSearches(pane)
            _searchPending = False
            _openWhenReady = False
            _searchWaitingForIndex = service IsNot Nothing
            ShowListMessage(pane, If(service Is Nothing, "名前索引を使えません（ログを確認してください）", "索引を読み込み中…（読み込みが終わったら検索します）"))
            Return
        End If
        If store IsNot _searchStore Then
            ' 索引を作り直した（壊れたなど）。新しい置き場所で検索する
            If _searchRunner IsNot Nothing Then _searchRunner.Dispose()
            _searchRunner = New NameSearchRunner(store)
            _searchStore = store
        End If
        Dim runner As NameSearchRunner = _searchRunner
        ' 本文検索・zip の中の検索から替えたなら、その検索と抜粋の作成はやめる（後から前の検索の結果で上書きしないように）
        _fullTextRunner.Cancel()
        CancelZipSearch()
        CancelSnippets(pane)
        ' Markdown の拡張子は、検索の途中で設定が変わっても影響しないよう写して渡す
        Dim options As New SearchOptions With {.Mode = _searchMode, .MarkdownExtensions = AppServices.Settings.General.MarkdownExtensions.ToArray(),
                                               .QuickAccess = Volatile.Read(_quickAccessSnapshot),
                                               .SortColumn = pane.ResultSortBy, .SortDescending = pane.ResultSortDescending,
                                               .ScopePath = SearchScopePath(pane, scope), .ScopeChildrenOnly = scope = SearchScope.Children,
                                               .Fuzzy = AppServices.Settings.Search.FuzzySearch, .FullPath = FullPathMode,
                                               .Limit = AppServices.Settings.Search.ResultLimit}
        ' 次の検索のために、写しを新しくしておく（変わっていなければ、作り直さずに今の写しが返る）
        RefreshQuickAccessSnapshot()
        ' 未接続のルートの項目は、グレー表示する（02 §2.7、M1-90。接続の状態は検索したときのもの。変わったら F5 か次の入力で映る）
        Dim unavailableRoots As HashSet(Of UShort) = service.GetUnavailableRootIds()
        ' 範囲が「このフォルダ直下」なら、フォルダが索引の対象外のときに絞る、読み込み済みの一覧（表示中の項目。02 §3.3、M4-04）
        Dim listing As FolderContents = If(options.ScopeChildrenOnly AndAlso options.ScopePath IsNot Nothing, pane.Contents, Nothing)
        Dim watch As Stopwatch = Stopwatch.StartNew()
        Dim started As Task(Of SearchPresentation) = Nothing
        _searchPending = True
        Try
            ' 始めるところも Try の中に置く（Async Sub の例外は、受け取り手がなくアプリを落とすため）。表示用の行は、検索と同じ読み取りのロックの中で作る
            started = runner.Start(query, options,
                                   Function(index As NameIndex, result As NameSearchResult)
                                       ' 範囲の索引の状況も、同じ読み取りのロックの中で求める（対象外・一部だけが対象を、結果の上に出す。02 §3.3）
                                       Dim coverage As ScopeCoverage = If(options.ScopePath Is Nothing, ScopeCoverage.Indexed, service.GetScopeCoverage(index, options.ScopePath))
                                       If listing IsNot Nothing AndAlso coverage <> ScopeCoverage.Indexed Then
                                           ' 直下で、フォルダが索引の対象外: 読み込み済みの一覧から作った一時の名前索引で、同じ検索をする（「対象外」とは知らせない。M4-04）
                                           Dim local As NameIndex = ListingIndexFor(listing, index.Normalizer)
                                           If local IsNot Nothing Then
                                               Dim localResult As NameSearchResult = NameSearcher.Search(local, query, options)
                                               Return New SearchPresentation(SearchResultRows.Create(local, localResult, query, options.QuickAccess, fullPathMode:=options.FullPath),
                                                                             localResult.TotalCount, ScopeCoverage.Indexed)
                                           End If
                                       End If
                                       Return New SearchPresentation(SearchResultRows.Create(index, result, query, options.QuickAccess, unavailableRoots:=unavailableRoots,
                                                                                             fullPathMode:=options.FullPath),
                                                                     result.TotalCount, coverage)
                                   End Function)
            Dim presentation As SearchPresentation = Await started
            If IsDisposed OrElse Not runner.IsCurrent(started) Then Return
            _searchPending = False
            ShowResults(pane, presentation, watch, text, options.QuickAccess Is Nothing)
        Catch ex As OperationCanceledException
            ' 次の入力で取り消した（次の検索が待ちの印を引き継ぐ）
        Catch ex As ObjectDisposedException When _searchStopped OrElse IsDisposed
            ' ウィンドウを閉じた
        Catch ex As SearchPatternException
            ' 正規表現（re:）が正しくない（打っている途中のことも多いので、記録しない。M3-32）
            If Not IsDisposed AndAlso started IsNot Nothing AndAlso runner.IsCurrent(started) Then
                SearchFailed()
                ShowSearchMessage("正規表現が正しくありません（" & If(ex.InnerException, CType(ex, Exception)).Message & "）")
            End If
        Catch ex As Text.RegularExpressions.RegexMatchTimeoutException
            ' 正規表現の照合が時間の上限を超えた（誤った入力で固まらないように、検索をやめる。M3-32）
            AppServices.Log.Write(LogLevel.Info, "正規表現の照合が時間の上限を超えたので、検索をやめた: " & text)
            If Not IsDisposed AndAlso started IsNot Nothing AndAlso runner.IsCurrent(started) Then
                SearchFailed()
                ShowSearchMessage("正規表現の照合に時間がかかりすぎるので、やめました（パターンを見直してください）")
            End If
        Catch ex As Exception
            ' 索引が使えなくなった（作り直しを待つ）など。記録して知らせ、入力は続けられるようにする
            AppServices.Log.Write(LogLevel.Error, "名前検索に失敗した: " & text, ex)
            If Not IsDisposed AndAlso (started Is Nothing OrElse runner.IsCurrent(started)) Then
                SearchFailed()
                ShowSearchMessage("検索できません（" & ex.Message & "）")
            End If
        End Try
    End Sub

    ''' <summary>
    ''' 読み込み済みの一覧から作った一時の名前索引（範囲「このフォルダ直下」で、フォルダが索引の対象外のとき。M4-04）。同じ一覧・正規化の間は使い回す
    ''' （打つたびに作り直して、本体の索引の読み取りのロックを長く持たないように）。
    ''' </summary>
    Private _listingIndex As Tuple(Of FolderContents, TextNormalizer, NameIndex)

    ''' <summary>listing の一時の名前索引（作業のスレッドから呼ぶ）。同じ一覧・正規化なら、前に作ったものを返す。ルートの形にできないパスなら Nothing。</summary>
    Private Function ListingIndexFor(listing As FolderContents, normalizer As TextNormalizer) As NameIndex
        Dim cached As Tuple(Of FolderContents, TextNormalizer, NameIndex) = Volatile.Read(_listingIndex)
        If cached IsNot Nothing AndAlso cached.Item1 Is listing AndAlso cached.Item2 Is normalizer Then Return cached.Item3
        Dim created As NameIndex = ListingIndex.Create(listing, normalizer)
        Volatile.Write(_listingIndex, Tuple.Create(listing, normalizer, created))
        Return created
    End Function

    ''' <summary>今の検索が結果を出せなかった。Enter で待っていた項目は開かない（表示は前のまま）。</summary>
    Private Sub SearchFailed()
        _searchPending = False
        _openWhenReady = False
    End Sub

    ''' <summary>
    ''' 検索の結果を一覧に出す（02 §3.1・§3.8、03 §1.2、M1-85）。先頭を選び、件数と所要時間（検索を始めてから一覧を描き終えるまで。01 §7.1）を
    ''' ステータスバーに出す。フォーカスは検索ボックスのまま（続けて入力できる）。inZip（zip の中で探した結果。M4-112）なら、索引の知らせは出さない。
    ''' </summary>
    Private Sub ShowResults(pane As ExplorerPane, presentation As SearchPresentation, watch As Stopwatch, query As String, withoutQuickAccess As Boolean, Optional inZip As Boolean = False)
        Dim notices As New List(Of SearchResultRow)()
        Dim notice As String = If(inZip, Nothing, If(NoRootsNotice(), ScopeNotice(presentation.Coverage)))
        ' 範囲が索引の対象外・一部だけが対象なら、結果の上に知らせの行を出す（「該当なし」と区別できるように。02 §3.3）
        If notice IsNot Nothing Then notices.Add(SearchResultRow.Header(notice))
        pane.ShownFullTextQuery = Nothing
        pane.FullTextProgressRow = Nothing
        ShowResultRows(pane, presentation.Rows, notices, presentation.TotalCount, watch, query, withoutQuickAccess, ListColumns.NameResults)
    End Sub

    ''' <summary>
    ''' 検索の結果の行を一覧に出す（名前検索・本文検索で共通。M3-08）。notices は結果の上に出す知らせの行。columns は一覧の列の組み合わせ。
    ''' </summary>
    Private Sub ShowResultRows(pane As ExplorerPane, items As List(Of SearchResultRow), notices As List(Of SearchResultRow), totalCount As Integer, watch As Stopwatch, query As String,
                               withoutQuickAccess As Boolean, columns As ListColumns)
        If Not pane.IsShowingResults Then EnterResults(pane)
        ApplyListColumns(pane, columns)
        CancelSnippets(pane)
        pane.ShowingCandidates = False
        pane.ShownQuery = query
        ' 結果を作ったときの条件（検索は条件を替えるたびに始め直すので、出すときの検索バーの条件。M4-179）
        pane.ShownSearch = New TabSearchState(query, _searchMode, SelectedScope, RegexButton.Checked, FullPathButton.Checked)
        pane.ShownWithoutQuickAccess = withoutQuickAccess
        UpdateTabTitle(pane)
        pane.ShownTotalCount = totalCount
        If _showingSearchMessage Then ShowSearchMessage("")
        Dim rows As List(Of SearchResultRow) = items
        ' 件数は項目の行だけ（あいまい一致の区切りの見出しは数えない。M3-31）
        Dim itemCount As Integer = rows.Where(Function(row) row.Kind = SearchRowKind.Item).Count()
        If notices.Count > 0 Then
            rows = New List(Of SearchResultRow)(rows.Count + notices.Count)
            rows.AddRange(notices)
            rows.AddRange(items)
        End If
        pane.List.BeginUpdate()
        Try
            ' 行の数を 0 にしてから行を替える（前の行の数のまま新しい行を引かれて、範囲の外を読まないように）
            pane.List.SelectedIndices.Clear()
            pane.List.VirtualListSize = 0
            pane.ResultRows = rows
            pane.List.VirtualListSize = pane.ResultRows.Count
            ' 先頭の項目を選ぶ（知らせの行は飛ばす）
            Dim first As Integer = pane.ResultRows.FindIndex(Function(row) row.Kind = SearchRowKind.Item)
            If first >= 0 Then
                pane.List.SelectedIndices.Add(first)
                pane.List.Items(first).Focused = True
            End If
            If pane.ResultRows.Count > 0 Then pane.List.EnsureVisible(0)
        Finally
            pane.List.EndUpdate()
        End Try
        UpdateResultSortArrow(pane)
        pane.List.Invalidate()
        pane.List.Update()
        ItemCountLabel.Text = String.Format(Globalization.CultureInfo.CurrentCulture, "{0:N0} / {1:N0} 件（{2:N0} ms）{3}",
                                            itemCount, totalCount, watch.Elapsed.TotalMilliseconds, ResultSortText(pane))
        ScheduleSelectionUpdate()
        If withoutQuickAccess AndAlso Volatile.Read(_quickAccessSnapshot) IsNot Nothing Then
            ' 利用実績・ピンの写しが用意できる前に始めた検索だった。写しを使って検索し直す（並びのグループ 1 と別名。起動直後に別名で打って
            ' Enter で開くときに、別の項目を開かないように。04 §5）。Enter で待っている項目は、検索し直した結果で開く
            RunSearch(pane)
            Return
        End If
        OpenWhenReadyIfFinal(pane)
    End Sub

    ''' <summary>
    ''' 一覧に出している検索結果が、今の入力の最終の結果か（M1-87）。入力の待ち・検索の途中・索引の読み込み待ちのときと、利用実績・ピンの写しが
    ''' 用意できる前に作った結果（用意できたら検索し直す）は、まだ最終ではない。
    ''' </summary>
    Private Function ResultsAreFinal(pane As ExplorerPane) As Boolean
        If SearchDelayTimer.Enabled OrElse _searchPending OrElse _searchWaitingForIndex Then Return False
        If pane.ShowingCandidates OrElse pane.ShownQuery Is Nothing OrElse Not String.Equals(pane.ShownQuery, SearchBox.Text, StringComparison.Ordinal) Then Return False
        ' 写しなしで作った結果は、写しを作り終えて、写しがない（データベースを使えない）と分かったときだけ最終。
        ' 写しを作り終えないまま Enter から上限の時間が過ぎたら、写しを待たずに最終とする
        Return Not pane.ShownWithoutQuickAccess OrElse (_quickAccessSettled AndAlso Volatile.Read(_quickAccessSnapshot) Is Nothing) OrElse
               (_openWhenReady AndAlso Not _quickAccessSettled AndAlso
                Stopwatch.GetTimestamp() - _openRequestedAt >= QuickAccessWaitLimit.TotalSeconds * Stopwatch.Frequency)
    End Function

    ''' <summary>Enter で待っていた項目を、今の入力の最終の結果が出ていれば開く。</summary>
    Private Sub OpenWhenReadyIfFinal(pane As ExplorerPane)
        If Not _openWhenReady OrElse Not ResultsAreFinal(pane) Then Return
        _openWhenReady = False
        OpenSelectedResult(pane, _openLocationWhenReady)
    End Sub

    ''' <summary>
    ''' 検索結果・候補で選んでいる項目（フォーカスのある項目。なければ選んだうちの最初）を開く。location なら「場所を開く」（M1-89）。見出しの行は開かない。
    ''' </summary>
    Private Sub OpenSelectedResult(pane As ExplorerPane, Optional location As Boolean = False)
        If Not pane.IsShowingResults OrElse pane.List.SelectedIndices.Count = 0 Then Return
        Dim focusedItem As ListViewItem = pane.List.FocusedItem
        Dim index As Integer = If(focusedItem IsNot Nothing AndAlso focusedItem.Selected, focusedItem.Index, pane.List.SelectedIndices(0))
        If index < 0 OrElse index >= pane.ResultRows.Count Then Return
        If location Then
            OpenResultLocation(pane, pane.ResultRows(index))
        Else
            OpenResult(pane, pane.ResultRows(index))
        End If
    End Sub

    ''' <summary>
    ''' 利用実績・ピンの写しを初めて作り終えた（作れなかったときも。UI スレッド）。写しなしで出した検索結果があれば、写しを使って検索し直す
    ''' （04 §5、M1-87）。そうでなければ、Enter で待っていた項目を開く。
    ''' </summary>
    Private Sub QuickAccessSettled()
        If IsDisposed OrElse _searchStopped Then Return
        _quickAccessSettled = True
        If ActivePane.ShownWithoutQuickAccess AndAlso ActivePane.ShownQuery IsNot Nothing AndAlso Not ActivePane.ShowingCandidates AndAlso Volatile.Read(_quickAccessSnapshot) IsNot Nothing AndAlso
           Not SearchDelayTimer.Enabled AndAlso Not _searchPending AndAlso Not _searchWaitingForIndex Then
            RunSearch(ActivePane)
            Return
        End If
        OpenWhenReadyIfFinal(ActivePane)
    End Sub

    ''' <summary>
    ''' 一覧に知らせを 1 行だけ出す（索引の読み込み中など。M1-87）。検索結果の形のまま、見出しの行として出す（選べず、開けない）。
    ''' </summary>
    Private Sub ShowListMessage(pane As ExplorerPane, message As String)
        If Not pane.IsShowingResults Then EnterResults(pane)
        CancelSnippets(pane)
        pane.ShowingCandidates = False
        pane.ShownQuery = Nothing
        pane.ShownSearch = Nothing
        pane.ShownWithoutQuickAccess = False
        pane.ShownFullTextQuery = Nothing
        UpdateTabTitle(pane, SearchBox.Text)
        pane.FullTextProgressRow = Nothing
        If _showingSearchMessage Then ShowSearchMessage("")
        pane.List.BeginUpdate()
        Try
            pane.List.SelectedIndices.Clear()
            pane.List.VirtualListSize = 0
            pane.ResultRows = New List(Of SearchResultRow) From {SearchResultRow.Header(message)}
            pane.List.VirtualListSize = pane.ResultRows.Count
        Finally
            pane.List.EndUpdate()
        End Try
        ListViewSortArrow.Apply(pane.List, Nothing, False)
        pane.List.Invalidate()
        ItemCountLabel.Text = ""
        ScheduleSelectionUpdate()
    End Sub

    ''' <summary>一覧を検索結果の形にする（場所の列を名前の次に出し、並べ替えの矢印を消す。関連度順。並べ替えは M1-85a）。</summary>
    Private Sub EnterResults(pane As ExplorerPane)
        pane.ResultsGeneration += 1
        ' 進めているフォルダの一覧の並べ替えは捨てる（終わっても検索結果の一覧に当てない）
        pane.SortVersion += 1
        pane.List.SelectedIndices.Clear()
        ' 場所の列を名前の次に出す（本文検索の結果は、出すときに抜粋の列の組み合わせに替える。M3-08）
        ApplyListColumns(pane, ListColumns.NameResults)
        ListViewSortArrow.Apply(pane.List, Nothing, False)
    End Sub

    ''' <summary>
    ''' 検索結果の列見出しのクリック（02 §3.7、M1-85a）。名前・場所・更新日時・サイズの列で、すべての一致からその列の順で上位を選び直す（検索し直す）。
    ''' 同じ列をもう一度押すと向きを変え、3 回目で関連度順に戻す（「関連度順に戻す」。07 §1 #74）。最初の向きはフォルダの一覧と同じく昇順
    ''' （更新日時だけは新しい順）。種類の列では並べ替えない。
    ''' </summary>
    Private Sub SortResultsBy(header As ColumnHeader)
        ' 候補表示は欄ごとの並び（よく使う・最近使った）なので、列では並べ替えない
        If ActivePane.ShowingCandidates Then Return
        _openWhenReady = False
        Dim column As SearchSortColumn
        If header Is ActivePane.NameColumn Then
            column = SearchSortColumn.Name
        ElseIf header Is ActivePane.LocationColumn Then
            column = SearchSortColumn.Location
        ElseIf header Is ActivePane.ModifiedColumn Then
            column = SearchSortColumn.Modified
        ElseIf header Is ActivePane.SizeColumn Then
            column = SearchSortColumn.Size
        Else
            Return
        End If
        Dim firstDescending As Boolean = column = SearchSortColumn.Modified
        If column <> ActivePane.ResultSortBy Then
            ActivePane.ResultSortBy = column
            ActivePane.ResultSortDescending = firstDescending
        ElseIf ActivePane.ResultSortDescending = firstDescending Then
            ActivePane.ResultSortDescending = Not firstDescending
        Else
            ActivePane.ResultSortBy = SearchSortColumn.Relevance
            ActivePane.ResultSortDescending = False
        End If
        UpdateResultSortArrow(ActivePane)
        SearchDelayTimer.Stop()
        RunSearch(ActivePane)
    End Sub

    ''' <summary>検索結果の並べ方を、列見出しの矢印に映す（関連度順なら矢印なし）。</summary>
    Private Sub UpdateResultSortArrow(pane As ExplorerPane)
        Dim header As ColumnHeader = Nothing
        Select Case pane.ResultSortBy
            Case SearchSortColumn.Name
                header = pane.NameColumn
            Case SearchSortColumn.Location
                header = pane.LocationColumn
            Case SearchSortColumn.Modified
                header = pane.ModifiedColumn
            Case SearchSortColumn.Size
                header = pane.SizeColumn
        End Select
        ListViewSortArrow.Apply(pane.List, header, pane.ResultSortDescending)
    End Sub

    ''' <summary>ステータスバーの件数の後ろに添える並べ方（関連度順なら空）。</summary>
    Private Function ResultSortText(pane As ExplorerPane) As String
        Select Case pane.ResultSortBy
            Case SearchSortColumn.Name
                Return "・名前順"
            Case SearchSortColumn.Location
                Return "・場所順"
            Case SearchSortColumn.Modified
                Return "・更新日時順"
            Case SearchSortColumn.Size
                Return "・サイズ順"
            Case Else
                Return ""
        End Select
    End Function

    ''' <summary>
    ''' 検索結果をやめて、表示中のフォルダの一覧に戻す（M1-85。候補表示は M1-86）。結果を出している間に表示中のフォルダが変わっていたら読み直す。
    ''' 検索結果の並べ方は関連度順に戻す（M1-85a）。
    ''' </summary>
    Private Sub LeaveResults(pane As ExplorerPane)
        Dim active As Boolean = pane Is ActivePane
        pane.ResultSortBy = SearchSortColumn.Relevance
        pane.ResultSortDescending = False
        pane.ShowingCandidates = False
        pane.ShownQuery = Nothing
        pane.ShownSearch = Nothing
        pane.ShownWithoutQuickAccess = False
        ' 検索の進みはウィンドウに 1 つで、アクティブなペインのもの（M4-172）
        If active Then
            _candidatesVersion += 1
            _openWhenReady = False
        End If
        UpdateTabTitle(pane)
        If active Then
            ' 前回の検索のヒットを放す（04 §5）
            If _searchRunner IsNot Nothing Then _searchRunner.Reset()
            CancelSnippets(pane)
        Else
            pane.SnippetWanted.Clear()
            ' 残した条件の入力を消す（アクティブにしたときに、結果のない入力を出さない・検索し直さない。M4-174）
            Dim saved As TabSearchState = PaneTabOf(pane).SavedSearch
            If saved IsNot Nothing AndAlso saved.Query <> "" Then PaneTabOf(pane).SavedSearch = New TabSearchState("", saved.Mode, saved.Scope, saved.Regex, saved.FullPath)
            PaneTabOf(pane).SearchAgain = False
        End If
        pane.ShownFullTextQuery = Nothing
        pane.FullTextProgressRow = Nothing
        pane.List.BeginUpdate()
        Try
            ' 行の数を 0 にしてからフォルダの項目に替える（検索結果の行の数のままフォルダの項目を引かれて、範囲の外を読まないように）
            pane.List.SelectedIndices.Clear()
            pane.List.VirtualListSize = 0
            pane.ResultRows = Nothing
            ApplyListColumns(pane, ListColumns.Folder)
            pane.List.VirtualListSize = pane.Contents.Entries.Count
        Finally
            pane.List.EndUpdate()
        End Try
        pane.List.Invalidate()
        UpdateSortArrow(pane)
        ShowCount(pane, String.Format("{0:N0} 個の項目", pane.Contents.Entries.Count))
        ScheduleSelectionUpdate()
        If pane.FolderRefreshPending Then
            pane.FolderRefreshPending = False
            ScheduleRefresh(pane, Nothing)
        End If
    End Sub

    ''' <summary>
    ''' 検索結果から別のフォルダの表示へ移る（項目を開いてフォルダへ移動したなど。02 §3.1 の表）。クエリを消し、検索結果をやめる
    ''' （フォルダは移った先を読むので、前のフォルダは読み直さない）。
    ''' </summary>
    Private Sub LeaveResultsForFolder(pane As ExplorerPane)
        ' 検索バーと検索の進みはウィンドウに 1 つで、アクティブなペインのもの。アクティブでないペイン（タブを切り替えて出し直した、ほかのペイン）では、
        ' ペインの表示だけを替える（M4-172）
        Dim active As Boolean = pane Is ActivePane
        If active Then
            _suppressSearch = True
            Try
                SearchBox.Text = ""
            Finally
                _suppressSearch = False
            End Try
            SearchDelayTimer.Stop()
            CancelSearches(pane)
            _searchPending = False
            _searchWaitingForIndex = False
            If _showingSearchMessage Then ShowSearchMessage("")
        End If
        pane.FolderRefreshPending = False
        LeaveResults(pane)
        ' 検索ボックスから飛んだなら、移った先のフォルダを続けて見られるよう、一覧へフォーカスを移す（07 §1 #76）
        If active AndAlso SearchBox.Focused Then pane.List.Focus()
    End Sub

    ''' <summary>
    ''' 検索ボックス・一覧のキー（02 §3.1 の表、03 §5。M1-87）。処理したら True。フォームの ProcessCmdKey から、ほかのキーより先に呼ぶ
    ''' （TextBox・ListView の既定の動作より先に受けるため）。日本語入力の変換中のキーは、変換に使うので受けない。
    ''' </summary>
    Private Function ProcessSearchKey(keyData As Keys) As Boolean
        If SearchBox.Focused Then
            Select Case keyData
                Case Keys.Up, Keys.Down
                    If NativeMethods.IsComposing(SearchBox.Handle) Then Return False
                    If Not ActivePane.IsShowingResults Then
                        ' フォルダ表示: 空の検索ボックスの ↓ で候補表示にする（フォーカスしただけでは出さない。02 §3.1 の表、M4-01）
                        If keyData <> Keys.Down OrElse Not String.IsNullOrWhiteSpace(SearchBox.Text) Then Return False
                        _openWhenReady = False
                        ShowCandidates(ActivePane)
                        Return True
                    End If
                    ' 一覧の選択を動かす（フォーカスは検索ボックスのまま。続けて入力できる）
                    _openWhenReady = False
                    MoveResultSelection(If(keyData = Keys.Up, -1, 1))
                    Return True
                Case Keys.Enter, Keys.Control Or Keys.Enter
                    ' IME の変換を確定する Enter では開かない。Ctrl+Enter は「場所を開く」（M1-89）
                    If NativeMethods.IsComposing(SearchBox.Handle) Then Return False
                    OpenFromSearchBox(location:=keyData <> Keys.Enter)
                    Return True
                Case Keys.Shift Or Keys.Enter
                    ' 選んでいる結果を、標準エクスプローラで開く（03 §5 の「開く操作」は検索ボックスでも効く。M3-20）
                    If NativeMethods.IsComposing(SearchBox.Handle) OrElse Not ActivePane.IsShowingResults Then Return False
                    RevealSelectionInExplorer()
                    Return True
                Case Keys.Tab
                    ' 一覧へフォーカスを移す（ファイル操作・複数選択のため。表示はそのまま）。変換中の Tab は IME に任せる
                    If NativeMethods.IsComposing(SearchBox.Handle) Then Return False
                    _openWhenReady = False
                    ActivePane.List.Focus()
                    Return True
                Case Keys.Escape
                    If NativeMethods.IsComposing(SearchBox.Handle) Then Return False
                    EscapeFromSearchBox()
                    Return True
            End Select
            Return False
        End If
        If ActivePane.List.Focused AndAlso keyData = (Keys.Control Or Keys.Enter) Then
            If ActivePane.IsShowingResults Then
                ' 一覧の Ctrl+Enter: 選んでいる項目の「場所を開く」（M1-89）
                OpenSelectedResult(ActivePane, location:=True)
            Else
                ' フォルダ表示の Ctrl+Enter: 選んでいるフォルダを新しいタブ（後ろ）で開く（M1-98・M4-20）。Markdown は新しいビューワで開く（M3-00h）
                OpenFocusedItemInNewTab()
            End If
            Return True
        End If
        If ActivePane.List.Focused AndAlso keyData = (Keys.Shift Or Keys.Enter) Then
            ' 標準エクスプローラで開く（ファイルは選んだ状態で。03 §5.1。M3-20）
            RevealSelectionInExplorer()
            Return True
        End If
        If ActivePane.List.Focused AndAlso keyData = Keys.Escape AndAlso ActivePane.IsShowingResults Then
            If ActivePane.ShowingCandidates Then
                ' 候補表示: フォルダ表示に戻る（フォーカスは一覧のまま）
                LeaveCandidatesToFolder(ActivePane)
            Else
                ' 検索結果: 検索ボックスへ戻る（クエリはそのまま。続けて打てるよう、カーソルは末尾に）
                SearchBox.Focus()
                SearchBox.Select(SearchBox.TextLength, 0)
            End If
            Return True
        End If
        Return False
    End Function

    ''' <summary>
    ''' 検索ボックスの Enter（02 §3.1 の表）。選んでいる項目を開く。今の入力の結果がまだ出ていなければ（入力の待ち・検索の途中、利用実績・ピンの写しの
    ''' 用意を待っているとき）、出てから開く。索引の読み込みを待っている間は何も開かない。
    ''' </summary>
    Private Sub OpenFromSearchBox(location As Boolean)
        _openWhenReady = False
        Dim text As String = SearchBox.Text
        If String.IsNullOrWhiteSpace(text) Then
            ' 候補表示（作っている途中で、前の検索結果が残っているときは開かない）
            If ActivePane.ShowingCandidates Then OpenSelectedResult(ActivePane, location)
            Return
        End If
        If SearchQuery.Parse(QueryText(text), RegexMode).IsEmpty Then
            ' 語が残らない入力は、直前の表示（候補表示か前回の検索結果）の行に従う（07 §1 #55）
            OpenSelectedResult(ActivePane, location)
            Return
        End If
        If _searchWaitingForIndex Then Return
        ' 一覧がまだ検索結果の形でなくても（起動直後に候補を作っている途中など）、今の入力の結果が出るのを待って開く
        If ResultsAreFinal(ActivePane) Then
            OpenSelectedResult(ActivePane, location)
            Return
        End If
        _openWhenReady = True
        _openLocationWhenReady = location
        _openRequestedAt = Stopwatch.GetTimestamp()
        ' 利用実績・ピンの写しの用意が長くかかっても（app.db が応答しないなど）待ち続けないよう、上限が来たら確かめ直す
        Task.Delay(QuickAccessWaitLimit).ContinueWith(Sub(done) PostToUi(Sub() OpenWhenReadyIfFinal(ActivePane)))
    End Sub

    ''' <summary>
    ''' 検索ボックスの Esc（02 §3.1 の表）。検索結果ならクエリを消してフォルダ表示に戻る（フォーカスは検索ボックスのまま。M4-01）。候補表示（とフォルダ表示）なら
    ''' クエリを消してフォルダ表示に戻り、一覧へフォーカスを移す。
    ''' </summary>
    Private Sub EscapeFromSearchBox()
        _openWhenReady = False
        If ActivePane.IsShowingResults AndAlso Not ActivePane.ShowingCandidates Then
            ClearSearchQuery()
            RunSearch(ActivePane)
            Return
        End If
        LeaveCandidatesToFolder(ActivePane)
        ActivePane.List.Focus()
    End Sub

    ''' <summary>候補表示（または候補を作っている途中）をやめて、表示中のフォルダの一覧に戻る。クエリも消す。</summary>
    Private Sub LeaveCandidatesToFolder(pane As ExplorerPane)
        ClearSearchQuery()
        CancelSearches(pane)
        _searchPending = False
        _searchWaitingForIndex = False
        _openWhenReady = False
        If _showingSearchMessage Then ShowSearchMessage("")
        If pane.IsShowingResults Then
            LeaveResults(pane)
        Else
            ' 作っている途中の候補は出さない
            _candidatesVersion += 1
        End If
    End Sub

    ''' <summary>
    ''' 一覧に出している検索結果・候補の表示を写す（フォルダへ移るときに履歴に残す。M1-89）。検索結果・候補を出していないとき、索引の読み込み中などの
    ''' 知らせだけの表示のときは Nothing。
    ''' </summary>
    Private Function CaptureSearchView(pane As ExplorerPane) As SearchView
        If Not pane.IsShowingResults Then Return Nothing
        If Not pane.ShowingCandidates AndAlso pane.ShownQuery Is Nothing Then Return Nothing
        Dim focusedItem As ListViewItem = If(pane.List.VirtualListSize > 0, pane.List.FocusedItem, Nothing)
        ' 条件は、検索結果なら結果を作ったときのもの（出した後で替えた条件ではない。M4-179）。候補表示は、検索バーの条件（アクティブでないペインは、離れた
        ' ときに残した条件。M4-174）。件数はアクティブなペインならステータスバー、そうでなければ残した件数
        Dim saved As TabSearchState = If(pane.ShownSearch, If(pane Is ActivePane, Nothing, PaneTabOf(pane).SavedSearch))
        Dim mode As SearchMode = If(saved Is Nothing, _searchMode, saved.Mode)
        Dim scopeIndex As Integer = If(saved Is Nothing, ScopeComboBox.SelectedIndex, CInt(saved.Scope))
        Dim regex As Boolean = If(saved Is Nothing, RegexButton.Checked, saved.Regex)
        Dim fullPath As Boolean = If(saved Is Nothing, FullPathButton.Checked, saved.FullPath)
        Dim countText As String = If(pane Is ActivePane, ItemCountLabel.Text, If(pane.CountText, ""))
        Return New SearchView(If(pane.ShowingCandidates, "", pane.ShownQuery), mode, scopeIndex, regex, fullPath, pane.ResultSortBy, pane.ResultSortDescending,
                              pane.ShowingCandidates, pane.ResultRows, If(focusedItem Is Nothing, -1, focusedItem.Index), countText,
                              If(pane.ShowingCandidates, 0, pane.ShownTotalCount))
    End Function

    ''' <summary>
    ''' 履歴の検索結果・候補の表示を出し直す（「戻る」「進む」。02 §3.8、M1-89）。入力・モード・範囲・正規表現とフルパスのボタン（M4-179）・並べ方も、
    ''' そのときのものに戻す（モードは、最後に使ったモードとしては覚え直さない）。行は残していたものをそのまま出す（検索し直さない。新しくするときは F5）。
    ''' </summary>
    Private Sub RestoreSearchView(pane As ExplorerPane, view As SearchView)
        Dim active As Boolean = pane Is ActivePane
        Dim validScope As Boolean = view.ScopeIndex >= 0 AndAlso view.ScopeIndex < ScopeComboBox.Items.Count
        If active Then
            SearchDelayTimer.Stop()
            CancelSearches(pane)
            _searchPending = False
            _searchWaitingForIndex = False
            _searchWaitingForFullText = False
            _openWhenReady = False
            ' 作っている途中の候補は出さない
            _candidatesVersion += 1
            _suppressSearch = True
            Try
                SearchBox.Text = view.Query
            Finally
                _suppressSearch = False
            End Try
            ShowSearchMode(view.Mode)
            ' 範囲を先に戻す（検索結果を出す前なので、切り替えても検索し直さない）
            If validScope Then SetScopeWithoutRemembering(CType(view.ScopeIndex, SearchScope))
            ' 正規表現・フルパスのボタンも戻す（戻すのは条件だけで、検索し直さない。M4-179）
            _restoringTab = True
            Try
                RegexButton.Checked = view.Regex
                FullPathButton.Checked = view.FullPath
            Finally
                _restoringTab = False
            End Try
        Else
            ' 検索バーはアクティブなペインのもの。アクティブでないペインは、表示の条件をペインに残し、アクティブにしたときに検索バーへ戻す（02 §5.1。
            ' M4-172 のレビュー）
            Dim saved As TabSearchState = PaneTabOf(pane).SavedSearch
            Dim scope As SearchScope = If(validScope, CType(view.ScopeIndex, SearchScope), If(saved Is Nothing, AppServices.Settings.Search.LastScope, saved.Scope))
            PaneTabOf(pane).SavedSearch = New TabSearchState(view.Query, view.Mode, scope, view.Regex, view.FullPath)
        End If
        pane.ResultSortBy = view.SortColumn
        pane.ResultSortDescending = view.SortDescending
        If view.Rows Is Nothing OrElse (view.Candidates AndAlso view.Rows.Any(Function(row) row.Status = SearchRowStatus.NotIndexed)) Then
            ' 古い履歴の表示は、行を手放している（メモリを抑えるため。07 §1 #83）。確かめ終える前に離れた候補表示も「確認中」が残っている。同じ条件で作り直す
            If Not active Then
                ' 作り直すのは検索バーの検索なので、アクティブにしたときに作り直す（それまではフォルダの一覧のまま。M4-172 のレビュー）
                pane.PendingSearchView = view
                Return
            End If
            If view.Candidates Then
                ShowCandidates(pane)
            Else
                RunSearch(pane)
            End If
            Return
        End If
        If Not pane.IsShowingResults Then EnterResults(pane)
        Dim body As Boolean = Not view.Candidates AndAlso view.Mode = SearchMode.Body
        ApplyListColumns(pane, If(body, ListColumns.Body, ListColumns.NameResults))
        ' 本文検索の結果なら、まだ抜粋のない行の抜粋を作れるようにクエリを戻す（作成中の知らせの行は、出した後で持ち直す）
        pane.ShownFullTextQuery = If(body, FullTextQuery.Parse(QueryText(view.Query), AppServices.Settings.Search.UnifyKana), Nothing)
        pane.FullTextProgressRow = Nothing
        pane.ShowingCandidates = view.Candidates
        pane.ShownQuery = If(view.Candidates, Nothing, view.Query)
        pane.ShownSearch = If(view.Candidates, Nothing, New TabSearchState(view.Query, view.Mode, If(validScope, CType(view.ScopeIndex, SearchScope), SelectedScope),
                                                                            view.Regex, view.FullPath))
        UpdateTabTitle(pane)
        pane.ShownWithoutQuickAccess = False
        pane.ShownTotalCount = view.TotalCount
        If active AndAlso _showingSearchMessage Then ShowSearchMessage("")
        pane.List.BeginUpdate()
        Try
            pane.List.SelectedIndices.Clear()
            pane.List.VirtualListSize = 0
            ' 写して出す（一覧の行を後で書き換えても、履歴の表示は変えない）
            pane.ResultRows = New List(Of SearchResultRow)(view.Rows)
            pane.List.VirtualListSize = pane.ResultRows.Count
            Dim focused As Integer = view.FocusedIndex
            If focused < 0 OrElse focused >= pane.ResultRows.Count OrElse pane.ResultRows(focused).Kind = SearchRowKind.Header Then
                focused = pane.ResultRows.FindIndex(Function(row) row.Kind = SearchRowKind.Item)
            End If
            If focused >= 0 Then
                pane.List.SelectedIndices.Add(focused)
                pane.List.Items(focused).Focused = True
                pane.List.EnsureVisible(focused)
            End If
        Finally
            pane.List.EndUpdate()
        End Try
        If view.Candidates Then
            ListViewSortArrow.Apply(pane.List, Nothing, False)
        Else
            UpdateResultSortArrow(pane)
        End If
        pane.List.Invalidate()
        ShowCount(pane, view.CountText)
        If active Then ScheduleSelectionUpdate()
        ' 本文検索の結果に「作成中」の知らせの行があれば、今の進み具合で書き直す（終わっていれば消す。M3-08）
        If body Then AdoptProgressRow(pane)
    End Sub

    ''' <summary>
    ''' 検索結果の行の「場所を開く」（Ctrl+Enter。02 §3.8、03 §5.1、M1-89）: 親フォルダへ移り、その項目を選ぶ。親のない項目（ドライブの直下・共有）は、
    ''' それ自体を開く。見出しの行は何もしない。候補の行に表示用の表記があれば、その表記で移る（今も同じ場所を指すかを確かめてから。開けなかったときに
    ''' 索引から消すのは、照合用の表記の親。02 §4.2、07 §1 #315）。
    ''' </summary>
    Private Async Sub OpenResultLocation(pane As ExplorerPane, row As SearchResultRow)
        If row.Kind = SearchRowKind.Header Then Return
        If Not Await EnsureReachableAsync(pane, row) Then Return
        Dim indexParent As String = FolderPath.GetParent(row.FullPath)
        OpenDisplayPath(pane, row.DisplayPath, row.FullPath,
                        Sub(target, notice)
                            Dim parent As String = FolderPath.GetParent(target)
                            If parent Is Nothing Then
                                If row.IsFolder Then LoadFolder(pane, New FolderLoad(target) With {.Usage = NavigationSource.SearchResult, .Loaded = NoticeWhenLoaded(pane, notice)})
                                Return
                            End If
                            ' 親フォルダを開けなかったら、見つからなければ索引から消す（M1-89a。zip の中の項目は索引にないので確かめない。M4-112）
                            ' 検索結果から移ったフォルダとして、利用として数える（M1-91）
                            Dim failurePath As String = If(indexParent, parent)
                            Dim failed As Action(Of Exception) = Nothing
                            If Not IsZipInnerPath(pane, parent) Then failed = Sub(ex) HandleSearchOpenFailure(pane, failurePath, ex)
                            LoadFolder(pane, New FolderLoad(parent) With {.SelectName = FolderPath.GetName(target), .Failed = failed, .Usage = NavigationSource.SearchResult, .Loaded = NoticeWhenLoaded(pane, notice)})
                        End Sub)
    End Sub

    ''' <summary>検索ボックスの入力を、検索せずに消す。</summary>
    Private Sub ClearSearchQuery()
        SearchDelayTimer.Stop()
        If SearchBox.TextLength = 0 Then Return
        _suppressSearch = True
        Try
            SearchBox.Text = ""
        Finally
            _suppressSearch = False
        End Try
    End Sub

    ''' <summary>
    ''' 検索結果・候補の選択を、見出しの行を飛ばして 1 つ上か下の項目へ移す（検索ボックスの ↑／↓）。端では動かさない。選んでいなければ先頭の項目を選ぶ。
    ''' </summary>
    Private Sub MoveResultSelection(direction As Integer)
        Dim current As Integer = -1
        If ActivePane.List.SelectedIndices.Count > 0 Then
            Dim focusedItem As ListViewItem = ActivePane.List.FocusedItem
            current = If(focusedItem IsNot Nothing AndAlso focusedItem.Selected, focusedItem.Index, ActivePane.List.SelectedIndices(0))
        End If
        Dim target As Integer
        If current < 0 Then
            target = ActivePane.ResultRows.FindIndex(Function(row) row.Kind = SearchRowKind.Item)
        Else
            target = current
            Do
                target += direction
                If target < 0 OrElse target >= ActivePane.ResultRows.Count Then Return
            Loop While ActivePane.ResultRows(target).Kind = SearchRowKind.Header
        End If
        If target < 0 Then Return
        ActivePane.List.SelectedIndices.Clear()
        ActivePane.List.SelectedIndices.Add(target)
        ActivePane.List.Items(target).Focused = True
        ' すぐ上が欄の見出しなら、見出しも見えるようにする
        If target > 0 AndAlso ActivePane.ResultRows(target - 1).Kind = SearchRowKind.Header Then ActivePane.List.EnsureVisible(target - 1)
        ActivePane.List.EnsureVisible(target)
    End Sub

    ''' <summary>検索結果の 1 行を作る（仮想リスト。列の並びは一覧の列の順: 名前、更新日時、種類、サイズ、場所）。</summary>
    Private Sub RetrieveResultItem(pane As ExplorerPane, e As RetrieveVirtualItemEventArgs)
        If e.ItemIndex >= pane.ResultRows.Count Then
            ' 行を替えている途中の問い合わせ（行の数を先に 0 にしているので来ないはずだが、来ても落とさない）
            e.Item = New ListViewItem("")
            Return
        End If
        Dim row As SearchResultRow = pane.ResultRows(e.ItemIndex)
        If row.Kind = SearchRowKind.Header Then
            ' 欄の見出し（名前の列に自分で描く。アイコンも、ほかの列もなし）
            Dim header As New ListViewItem(row.Name) With {.ImageIndex = -1}
            For column As Integer = 1 To pane.List.Columns.Count - 1
                header.SubItems.Add("")
            Next
            e.Item = header
            Return
        End If
        Dim typeName As String = Nothing
        ' 名前を変えている行は、新しい名前で出す（M4-102）
        Dim item As New ListViewItem(If(PendingNameFor(row.FullPath), row.Name)) With {.ImageIndex = 0, .Tag = ResultIconIndex(pane, row, typeName)}
        ' ほかの列は、一覧に出している列の並びで作る（名前検索と本文検索で列が違う。M3-08）。見つからない・未接続の場所は、更新日時の列にその旨を出す
        For column As Integer = 1 To pane.List.Columns.Count - 1
            item.SubItems.Add(ResultCellText(pane, row, pane.List.Columns(column), typeName))
        Next
        ' 隠し・システム、見つからない・未接続の場所、未接続のルートの項目（02 §2.7、M1-90）は薄く出す
        If (row.Flags And (EntryFlags.Hidden Or EntryFlags.System)) <> 0 OrElse row.Status = SearchRowStatus.Missing OrElse row.Status = SearchRowStatus.Unavailable OrElse
           row.Status = SearchRowStatus.RootUnavailable Then
            item.ForeColor = SystemColors.GrayText
        End If
        e.Item = item
    End Sub

    ''' <summary>検索結果の行のアイコンの番号と種類の名前（フォルダの一覧と同じく、拡張子ごとのキャッシュか、ファイルごとに取ったもの）。</summary>
    Private Function ResultIconIndex(pane As ExplorerPane, row As SearchResultRow, ByRef typeName As String) As Integer
        ' 確かめていない・見つからない・つながらない場所と、クラウドのみの項目は、ファイルに触れずに拡張子のアイコンにする（04 §9）。zip の中の項目も、
        ' 名前から取る（パスが実在しない。M4-112）
        Dim key As String = If(IsZipResultRow(pane, row), IconKey.ForName(row.Name, row.IsFolder, True), row.ShellIconKey)
        Dim info As ShellIconInfo = IconForKey(If(key, IO.Path.GetExtension(row.Name).ToLowerInvariant()))
        typeName = info.TypeName
        If key IsNot Nothing Then Return info.Index
        Return PerFileIconIndex(pane, row.FullPath, info)
    End Function

    ''' <summary>
    ''' 検索結果の行を開く（フォルダの一覧と同じ開き方。02 §3.8・§5.3）。候補の行に表示用の表記があれば、その表記で開く（今も同じ場所を指すかを確かめて
    ''' から。開けなかったときに索引から消すのは、照合用の表記。02 §4.2、07 §1 #315）。
    ''' </summary>
    Private Async Sub OpenResult(pane As ExplorerPane, row As SearchResultRow)
        If row.Kind = SearchRowKind.Header Then Return
        If Not Await EnsureReachableAsync(pane, row) Then Return
        Dim attributes As IO.FileAttributes = If(row.IsFolder, IO.FileAttributes.Directory, IO.FileAttributes.Normal)
        ' 本文検索の結果から開いたら、ビューワで語を強調して最初の一致へ移る（02 §3.9。M3-09）
        Dim terms As IReadOnlyList(Of String) = If(row.DocumentId > 0 AndAlso pane.ShownFullTextQuery IsNot Nothing, pane.ShownFullTextQuery.HighlightTerms.ToList(), Nothing)
        OpenDisplayPath(pane, row.DisplayPath, row.FullPath,
                        Sub(target, notice) OpenItem(pane, target, New FileEntry(row.Name, attributes, row.Size, row.LastWriteTimeUtc), fromSearch:=True, highlightTerms:=terms,
                                                     indexPath:=row.FullPath, notice:=notice))
    End Sub

    ''' <summary>
    ''' 未接続のルートの項目（グレー。M1-90）は、開く前に UI スレッドの外で、つながるかを確かめる（属性だけを読む。待つのは 5 秒まで）。つながらなければ
    ''' 開かずに、検索結果のまま知らせて False を返す（開いてから、OS の時間切れまで待たせない。07 §1 #83）。ほかの項目はすぐ True。
    ''' </summary>
    Private Async Function EnsureReachableAsync(pane As ExplorerPane, row As SearchResultRow) As Task(Of Boolean)
        If row.Status <> SearchRowStatus.RootUnavailable Then Return True
        ' 確かめている間（最大 5 秒）に、また開こうとしても重ねない（二重に開かない）
        If _checkingReach Then Return False
        Dim path As String = row.FullPath
        MessageLabel.Text = "つながるか確かめています: " & path
        Dim status As LocationStatus = LocationStatus.Unavailable
        _checkingReach = True
        Try
            ' スレッドを塞がずに待つ（確かめはサイドバー・候補表示と共有する。返らなければ、時間切れで未接続とする。M2-00a）。グレーの項目は未接続の
            ' ルートの中なので、ルートの状態を見ずに読みに行く（つながったかを確かめるため）
            status = (Await AppServices.Locations.CheckAsync(path, LocationProbe.OpenTimeout, readInsideUnavailableRoot:=True)).Status
        Finally
            _checkingReach = False
        End Try
        If IsDisposed Then Return False
        ' 待っている間に、表示が替わった（別の検索・フォルダへ移ったなど）なら開かない
        If pane.ResultRows Is Nothing OrElse Not pane.ResultRows.Contains(row) Then Return False
        If status = LocationStatus.Unavailable Then
            MessageLabel.Text = "場所にアクセスできません（未接続）: " & path
            Return False
        End If
        MessageLabel.Text = ""
        Return True
    End Function

    ''' <summary>グレーの項目がつながるかを確かめている（その間は、ほかの項目も開かない）。</summary>
    Private _checkingReach As Boolean

    ''' <summary>
    ''' 検索結果・候補の表示中の「戻る」（07 §1 #78・#83）: 表示を閉じて、下のフォルダ（検索の前に表示していたフォルダ）を出す。表示は、そのフォルダの後ろの
    ''' 履歴の項目にする（「進む」で出し直せる。それより先の履歴は、新しい移動と同じく切り捨てる）。
    ''' </summary>
    Private Sub CloseSearchViewForBack()
        Dim view As SearchView = CaptureSearchView(ActivePane)
        If view IsNot Nothing Then
            PaneTabOf(ActivePane).History.Visit(New HistoryEntry(PaneTabOf(ActivePane).History.Current.Path, Nothing, view))
            PaneTabOf(ActivePane).History.MoveTo(PaneTabOf(ActivePane).History.Index - 1)
            TrimSearchViews()
        End If
        Dim hadFocus As Boolean = SearchBox.Focused
        LeaveCandidatesToFolder(ActivePane)
        If hadFocus Then ActivePane.List.Focus()
        UpdateNavigationButtons(ActivePane)
    End Sub

    ''' <summary>
    ''' 検索結果・候補から開けなかった（M1-89a）。見つからなければ索引から消し（条件は 02 §2.7。UI スレッドの外で確かめ直す）、検索結果の一覧からも消して
    ''' 知らせる。親フォルダにアクセスできない（未接続など）ときは、その旨を知らせる。ほかの理由（アクセス拒否など）・索引にない項目は、開けなかったときの
    ''' 知らせのまま。同じ項目を確かめ直している間は、重ねて確かめない（止まった NAS では、確かめ直しが返るまで最大で接続確認の時間かかるため）。
    ''' </summary>
    Private Async Sub HandleSearchOpenFailure(pane As ExplorerPane, path As String, failure As Exception)
        Dim service As IndexService = AppServices.Index
        ' zip の中の項目は索引にない（確かめると、zip の中のパスを OS に渡してしまう。M4-112）
        If IsZipInnerPath(pane, path) Then Return
        If service Is Nothing OrElse Not _checkingMissing.Add(path) Then Return
        ' 開こうとしたペイン（確かめている間にアクティブなペインを替えても、そのペインの一覧から消す。隠れていたらアクティブなペイン。M4-176）
        Try
            Dim outcome As MissingItemOutcome
            Try
                outcome = Await service.RemoveIfMissingAsync(path, failure)
            Finally
                _checkingMissing.Remove(path)
            End Try
            If IsDisposed Then Return
            AppServices.Log.Write(LogLevel.Info, "検索結果から開けなかった項目を確かめた: " & path & "（" & outcome.ToString() & "）")
            Select Case outcome
                Case MissingItemOutcome.Removed
                    MessageLabel.Text = "見つからないので、索引から消しました: " & path
                    Dim shown As ExplorerPane = ShownPaneOr(pane)
                    RemoveResultRows(shown, path)
                Case MissingItemOutcome.ParentUnavailable
                    MessageLabel.Text = "場所にアクセスできません（未接続など）: " & path
            End Select
        Catch ex As Exception
            ' 想定外（確かめ直しは例外を投げないので、一覧の更新などで）。記録して、知らせは開けなかったときのまま（Async Sub の例外でアプリを落とさない）
            AppServices.Log.Write(LogLevel.Error, "開けなかった項目を確かめた後の処理で想定外のエラー: " & path, ex)
        End Try
    End Sub

    ''' <summary>
    ''' 索引から消した項目 path（フォルダなら配下も）を、出している検索結果・候補の一覧から消す（M1-89a）。行は新しい一覧に作り直す（履歴に残した表示は
    ''' 変えない）。選んでいた項目が残れば、それを選んだまま。消えたら、その後ろ（なければ最後）の項目を選ぶ。候補表示では、項目がなくなった欄の見出しも消す。
    ''' </summary>
    Private Sub RemoveResultRows(pane As ExplorerPane, path As String)
        If Not pane.IsShowingResults Then Return
        ' 末尾の区切りをそろえて比べる（ドライブの直下 C:\ はそのまま）
        Dim target As String = If(path.Length > 3, path.TrimEnd("\"c), path)
        Dim prefix As String = If(target.EndsWith("\", StringComparison.Ordinal), target, target & "\")
        Dim selectedIndex As Integer = If(pane.List.SelectedIndices.Count > 0, pane.List.SelectedIndices(0), -1)
        Dim kept As New List(Of SearchResultRow)(pane.ResultRows.Count)
        Dim removedItems As Integer = 0
        Dim selectRow As SearchResultRow = Nothing
        For i As Integer = 0 To pane.ResultRows.Count - 1
            Dim row As SearchResultRow = pane.ResultRows(i)
            If row.Kind = SearchRowKind.Item Then
                Dim fullPath As String = If(row.FullPath.Length > 3, row.FullPath.TrimEnd("\"c), row.FullPath)
                If String.Equals(fullPath, target, StringComparison.OrdinalIgnoreCase) OrElse fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) Then
                    removedItems += 1
                    Continue For
                End If
                ' 選んでいた項目、それが消えたなら、その後ろで最初に残る項目
                If selectRow Is Nothing AndAlso selectedIndex >= 0 AndAlso i >= selectedIndex Then selectRow = row
            End If
            kept.Add(row)
        Next
        If removedItems = 0 Then Return
        If pane.ShowingCandidates Then
            Dim sections As List(Of SearchResultRow) = kept
            kept = sections.Where(Function(row As SearchResultRow, i As Integer) row.Kind = SearchRowKind.Item OrElse
                                                                                (i + 1 < sections.Count AndAlso sections(i + 1).Kind = SearchRowKind.Item)).ToList()
        Else
            ' あいまい一致の項目がなくなったら、区切りの見出しも外す（M3-31）
            Dim withDivider As List(Of SearchResultRow) = kept
            kept = withDivider.Where(Function(row As SearchResultRow, i As Integer) Not row.IsFuzzyDivider OrElse
                                                                                    (i + 1 < withDivider.Count AndAlso withDivider(i + 1).Kind = SearchRowKind.Item)).ToList()
        End If
        pane.List.BeginUpdate()
        Try
            pane.List.SelectedIndices.Clear()
            pane.List.VirtualListSize = 0
            pane.ResultRows = kept
            pane.List.VirtualListSize = kept.Count
            Dim position As Integer = If(selectRow Is Nothing, kept.FindLastIndex(Function(row) row.Kind = SearchRowKind.Item), kept.IndexOf(selectRow))
            If position >= 0 Then
                pane.List.SelectedIndices.Add(position)
                pane.List.Items(position).Focused = True
                pane.List.EnsureVisible(position)
            End If
        Finally
            pane.List.EndUpdate()
        End Try
        pane.List.Invalidate()
        Dim items As Integer = kept.Where(Function(row) row.Kind = SearchRowKind.Item).Count()
        ' 件数は、行を除いたペインのもの（アクティブでなければ、アクティブにしたときに出す。M4-172 のレビュー）
        If pane.ShowingCandidates Then
            ShowCount(pane, String.Format(Globalization.CultureInfo.CurrentCulture, "候補 {0:N0} 件", items))
        Else
            pane.ShownTotalCount = Math.Max(items, pane.ShownTotalCount - removedItems)
            ShowCount(pane, String.Format(Globalization.CultureInfo.CurrentCulture, "{0:N0} / {1:N0} 件{2}", items, pane.ShownTotalCount, ResultSortText(pane)))
        End If
        If pane Is ActivePane Then ScheduleSelectionUpdate()
    End Sub

    ''' <summary>一覧の行を描く（列見出しは OS に任せ、行は列ごとに自分で描く。M4-34a）。</summary>
    Private Sub ItemList_DrawColumnHeader(sender As Object, e As DrawListViewColumnHeaderEventArgs) Handles ItemList1.DrawColumnHeader, ItemList2.DrawColumnHeader, ItemList3.DrawColumnHeader
        e.DrawDefault = True
    End Sub

    Private Sub ItemList_DrawItem(sender As Object, e As DrawListViewItemEventArgs) Handles ItemList1.DrawItem, ItemList2.DrawItem, ItemList3.DrawItem
        ' 列ごとに描く（行の間を空けたので、名前の列のアイコンを縦の中央に描く。ほかの列も自分で描く: OS に描かせると、OS がフォーカスの枠を
        ' OS が描いた列だけに描き、行全体の枠にならないため。M4-34a）
        e.DrawDefault = False
    End Sub

    Private Sub ItemList_DrawSubItem(sender As Object, e As DrawListViewSubItemEventArgs) Handles ItemList1.DrawSubItem, ItemList2.DrawSubItem, ItemList3.DrawSubItem
        ' その一覧のペインの行（04 §3。M4-171）
        Dim pane As ExplorerPane = PaneOf(sender)
        DrawListSubItem(pane, e)
    End Sub

    Private Sub DrawListSubItem(pane As ExplorerPane, e As DrawListViewSubItemEventArgs)
        If Not pane.IsShowingResults Then
            If e.ColumnIndex = 0 Then DrawEntryName(pane, e) Else DrawPlainSubItem(pane, e)
            Return
        End If
        If e.ItemIndex >= pane.ResultRows.Count Then
            e.DrawDefault = True
            Return
        End If
        Dim row As SearchResultRow = pane.ResultRows(e.ItemIndex)
        If row.Kind = SearchRowKind.Header Then
            DrawHeaderRow(pane, e, row)
            Return
        End If
        If e.Header Is pane.SnippetColumn Then
            ' 本文検索の抜粋（語を強調する。まだなければ作るのを頼む。M3-08）
            DrawSnippet(pane, e, row)
            Return
        End If
        If e.ColumnIndex <> 0 Then
            DrawPlainSubItem(pane, e)
            Return
        End If
        DrawResultName(pane, e, row)
    End Sub

    ''' <summary>
    ''' フォルダ表示の名前の列を描く: アイコン（行の縦の中央）と名前（入りきらなければ … で切る。隠し・システムの項目は薄く）。選んだ行は、
    ''' ほかの列と同じ色にする（M4-34a）。
    ''' </summary>
    Private Sub DrawEntryName(pane As ExplorerPane, e As DrawListViewSubItemEventArgs)
        Dim graphics As Graphics = e.Graphics
        Dim bounds As Rectangle = e.Bounds
        Dim selected As Boolean = e.Item.Selected OrElse e.ItemIndex = pane.DropHighlightRow
        Dim active As Boolean = (e.Item.Selected AndAlso pane.List.Focused) OrElse e.ItemIndex = pane.DropHighlightRow
        Dim background As Color = If(selected, If(active, SystemColors.Highlight, SystemColors.Control), pane.List.BackColor)
        Using brush As New SolidBrush(background)
            graphics.FillRectangle(brush, bounds)
        End Using
        Dim iconSize As Size = SystemInformation.SmallIconSize
        Dim x As Integer = bounds.X + LogicalToDeviceUnits(4)
        ShellIcons.DrawSmallIcon(graphics, SystemIconIndexOf(e.Item), x, bounds.Y + (bounds.Height - iconSize.Height) \ 2, active)
        x += iconSize.Width + LogicalToDeviceUnits(4)
        Dim area As New Rectangle(x, bounds.Y, Math.Max(0, bounds.Right - x - LogicalToDeviceUnits(2)), bounds.Height)
        Const flags As TextFormatFlags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPrefix Or
                                         TextFormatFlags.EndEllipsis
        TextRenderer.DrawText(graphics, e.Item.Text, pane.List.Font, area, If(active, SystemColors.HighlightText, e.Item.ForeColor), flags)
        DrawRowFocus(pane, e)
    End Sub

    ''' <summary>
    ''' 検索結果の名前の列を描く: アイコン、名前（一致箇所を太字・強調の色に。02 §3.8、03 §1.2）、ピンの別名に一致した語があれば別名を添える
    ''' （「名前 — 別名」。別名の中の一致箇所も強調する）。選んだ行は、ほかの列と同じ色にする。
    ''' </summary>
    Private Sub DrawResultName(pane As ExplorerPane, e As DrawListViewSubItemEventArgs, row As SearchResultRow)
        Dim graphics As Graphics = e.Graphics
        Dim bounds As Rectangle = e.Bounds
        Dim selected As Boolean = e.Item.Selected OrElse e.ItemIndex = pane.DropHighlightRow
        Dim active As Boolean = (e.Item.Selected AndAlso pane.List.Focused) OrElse e.ItemIndex = pane.DropHighlightRow
        Dim background As Color = If(selected, If(active, SystemColors.Highlight, SystemColors.Control), pane.List.BackColor)
        Using brush As New SolidBrush(background)
            graphics.FillRectangle(brush, bounds)
        End Using
        Dim iconSize As Size = SystemInformation.SmallIconSize
        Dim x As Integer = bounds.X + LogicalToDeviceUnits(4)
        ShellIcons.DrawSmallIcon(graphics, SystemIconIndexOf(e.Item), x, bounds.Y + (bounds.Height - iconSize.Height) \ 2, active)
        x += iconSize.Width + LogicalToDeviceUnits(4)
        Dim normal As Color = If(active, SystemColors.HighlightText, e.Item.ForeColor)
        Dim emphasis As Color = If(active, SystemColors.HighlightText, SystemColors.HotTrack)
        Dim muted As Color = If(active, SystemColors.HighlightText, SystemColors.GrayText)
        Dim state As Drawing2D.GraphicsState = graphics.Save()
        Try
            graphics.SetClip(bounds)
            Dim pendingName As String = PendingNameFor(row.FullPath)
            If pendingName IsNot Nothing Then
                ' 名前を変えている間は、新しい名前だけを出す（一致の強調と別名を外す。02 §5.4。M4-102）
                DrawSegments(pane, graphics, pendingName, Array.Empty(Of TextRange)(), x, bounds, normal, emphasis)
            Else
                x = DrawSegments(pane, graphics, row.Name, row.NameHighlights, x, bounds, normal, emphasis)
                If row.Alias IsNot Nothing Then
                    x = DrawSegments(pane, graphics, " — ", Array.Empty(Of TextRange)(), x, bounds, muted, muted)
                    DrawSegments(pane, graphics, row.Alias, row.AliasHighlights, x, bounds, muted, emphasis)
                End If
            End If
        Finally
            graphics.Restore(state)
        End Try
        DrawRowFocus(pane, e)
    End Sub

    ''' <summary>
    ''' 名前・抜粋のほかの列（更新日時・種類・サイズ・場所など）を描く（列見出しの寄せに合わせ、入りきらなければ … で切る。隠し・システムの項目は薄く）。
    ''' 選んだ行の色は名前の列と同じ（M4-34a）。
    ''' </summary>
    Private Sub DrawPlainSubItem(pane As ExplorerPane, e As DrawListViewSubItemEventArgs)
        Dim graphics As Graphics = e.Graphics
        Dim bounds As Rectangle = e.Bounds
        Dim selected As Boolean = e.Item.Selected OrElse e.ItemIndex = pane.DropHighlightRow
        Dim active As Boolean = (e.Item.Selected AndAlso pane.List.Focused) OrElse e.ItemIndex = pane.DropHighlightRow
        Dim background As Color = If(selected, If(active, SystemColors.Highlight, SystemColors.Control), pane.List.BackColor)
        Using brush As New SolidBrush(background)
            graphics.FillRectangle(brush, bounds)
        End Using
        Dim margin As Integer = LogicalToDeviceUnits(4)
        Dim area As New Rectangle(bounds.X + margin, bounds.Y, Math.Max(0, bounds.Width - margin * 2), bounds.Height)
        Dim flags As TextFormatFlags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPrefix Or
                                       TextFormatFlags.EndEllipsis
        If e.Header IsNot Nothing Then
            If e.Header.TextAlign = HorizontalAlignment.Right Then
                flags = flags Or TextFormatFlags.Right
            ElseIf e.Header.TextAlign = HorizontalAlignment.Center Then
                flags = flags Or TextFormatFlags.HorizontalCenter
            End If
        End If
        Dim text As String = If(e.SubItem Is Nothing, String.Empty, e.SubItem.Text)
        TextRenderer.DrawText(graphics, text, pane.List.Font, area, If(active, SystemColors.HighlightText, e.Item.ForeColor), flags)
        DrawRowFocus(pane, e)
    End Sub

    ''' <summary>
    ''' フォーカスのある行の枠（点線。行全体を囲む）のうち、この列にかかる分を描く。一覧にフォーカスがあり、OS がフォーカスの枠を出す状態のとき
    ''' だけ（マウスだけで操作している間は出さない）。列ごとに呼ばれるので、行全体の枠をその列の範囲で切って描く（M4-34a）。
    ''' </summary>
    Private Sub DrawRowFocus(pane As ExplorerPane, e As DrawListViewSubItemEventArgs)
        If Not e.Item.Focused OrElse Not pane.List.Focused OrElse Not NativeMethods.ShowsFocusCues(pane.List.Handle) Then Return
        Dim state As Drawing2D.GraphicsState = e.Graphics.Save()
        Try
            e.Graphics.SetClip(e.Bounds)
            ControlPaint.DrawFocusRectangle(e.Graphics, e.Item.Bounds)
        Finally
            e.Graphics.Restore(state)
        End Try
    End Sub

    ''' <summary>欄の見出しの行を描く（名前の列に太字・薄い色で見出しを出し、ほかの列は背景だけ。選んでも色を付けない）。</summary>
    Private Sub DrawHeaderRow(pane As ExplorerPane, e As DrawListViewSubItemEventArgs, row As SearchResultRow)
        Using brush As New SolidBrush(pane.List.BackColor)
            e.Graphics.FillRectangle(brush, e.Bounds)
        End Using
        ' 文字は列の境に関わらず行の幅いっぱいに描く（範囲の知らせなどの長い文も読めるように。M1-88）。列ごとに呼ばれるので、どの順で描かれても
        ' 重ならないよう、行全体に置いた文字のうち、その列の範囲だけを描く
        Dim rowBounds As Rectangle = e.Item.Bounds
        Dim left As Integer = rowBounds.X + LogicalToDeviceUnits(4)
        Dim area As New Rectangle(left, e.Bounds.Y, Math.Max(0, rowBounds.Right - left), e.Bounds.Height)
        Dim state As Drawing2D.GraphicsState = e.Graphics.Save()
        Try
            e.Graphics.SetClip(e.Bounds)
            Dim flags As TextFormatFlags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPrefix Or
                                           TextFormatFlags.EndEllipsis Or TextFormatFlags.PreserveGraphicsClipping
            TextRenderer.DrawText(e.Graphics, row.Name, BoldListFont(pane), area, SystemColors.GrayText, flags)
            If row.IsFuzzyDivider Then
                ' あいまい一致の区切り（02 §3.6 の「区切り線で区別する」。M3-31）: 文字の後ろから行の右端まで線を引く
                Dim textWidth As Integer = TextRenderer.MeasureText(e.Graphics, row.Name, BoldListFont(pane), area.Size, flags).Width
                Dim lineLeft As Integer = area.X + textWidth + LogicalToDeviceUnits(8)
                Dim lineY As Integer = area.Y + area.Height \ 2
                If lineLeft < rowBounds.Right - LogicalToDeviceUnits(4) Then
                    Using pen As New Pen(SystemColors.ControlDark, Math.Max(1, LogicalToDeviceUnits(1)))
                        e.Graphics.DrawLine(pen, lineLeft, lineY, rowBounds.Right - LogicalToDeviceUnits(4), lineY)
                    End Using
                End If
            End If
        Finally
            e.Graphics.Restore(state)
        End Try
    End Sub

    ''' <summary>検索ボックス・一覧からフォーカスが離れた。候補表示のまま、ほかの所（サイドバー・アドレスバーなど）を操作したら、フォルダ表示に戻る（02 §3.1 の表）。</summary>
    Private Sub SearchOrList_Leave(sender As Object, e As EventArgs) Handles SearchBox.Leave, ItemList1.Leave, ItemList2.Leave, ItemList3.Leave
        ' 検索ボックスを離れたら（一覧で別の項目を選ぶなど）、Enter で待っていた項目は開かない
        If sender Is SearchBox Then _openWhenReady = False
        ' フォーカスの移り先は、この後で決まる
        If ActivePane.ShowingCandidates Then BeginInvoke(New MethodInvoker(AddressOf LeaveCandidatesIfFocusMovedAway))
    End Sub

    Private Sub LeaveCandidatesIfFocusMovedAway()
        If IsDisposed OrElse Not ActivePane.ShowingCandidates Then Return
        ' ウィンドウごと離れた（ほかのアプリへ切り替えた）ときは、戻ってきたときのために候補のままにする
        If Not ContainsFocus OrElse FocusKeepsCandidates(ActivePane) Then Return
        LeaveResults(ActivePane)
    End Sub

    ''' <summary>
    ''' フォーカスが、候補表示を続ける所にあるか。検索ボックスと一覧のほか、検索バー（範囲の切替など）と、選んだ候補を見るプレビューペインでは候補のままにする
    ''' （02 §3.1 の表の「検索ボックスと一覧以外（サイドバー、アドレスバーなど）」をこう読む。07 §1 #75）。
    ''' </summary>
    Private Function FocusKeepsCandidates(pane As ExplorerPane) As Boolean
        Return SearchBarPanel.ContainsFocus OrElse pane.List.Focused OrElse PreviewPanel.ContainsFocus
    End Function

    ''' <summary>
    ''' 候補表示にする（02 §3.1・§4.3・§4.4、03 §1.3、M1-86）。「よく使う」「最近使った」の場所を、UI スレッドの外で選び、索引にない場所は有無を確かめてから、
    ''' 欄の見出しを付けて一覧に出す。作っている間に入力が始まったら出さない。候補がなければ、入力を促す案内を出す（02 §3.1）。
    ''' </summary>
    Private Async Sub ShowCandidates(pane As ExplorerPane, Optional selectPath As String = Nothing)
        If _searchStopped OrElse IsDisposed Then Return
        _candidatesVersion += 1
        Dim version As Integer = _candidatesVersion
        ' 次に打つ検索は関連度順から始める（列での並べ替えは、その検索結果の間だけ。07 §1 #75）
        pane.ResultSortBy = SearchSortColumn.Relevance
        pane.ResultSortDescending = False
        CancelSearches(pane)
        _searchWaitingForFullText = False
        ' 前回の検索のヒットを放す（04 §5）
        If _searchRunner IsNot Nothing Then _searchRunner.Reset()
        Dim service As IndexService = AppServices.Index
        Dim withoutIndex As Boolean = service Is Nothing OrElse service.Store Is Nothing
        ' 件数はサイドバーと同じ設定の値（02 §10、07 §1 #184。M3-36）
        Dim frequentCount As Integer = AppServices.Settings.QuickAccess.FrequentCount
        Dim recentCount As Integer = AppServices.Settings.QuickAccess.RecentCount
        Dim rows As List(Of SearchResultRow)
        Dim failed As Boolean = False
        Try
            rows = Await Task.Run(Function() BuildCandidateRows(service, frequentCount, recentCount))
        Catch ex As Exception
            ' データベース・索引を読めなかった。記録して、その旨を一覧に出す
            AppServices.Log.Write(LogLevel.Warning, "候補（よく使う・最近使った）を作れなかった", ex)
            rows = New List(Of SearchResultRow)()
            failed = True
        End Try
        If IsDisposed OrElse _searchStopped OrElse version <> _candidatesVersion OrElse Not String.IsNullOrWhiteSpace(SearchBox.Text) Then Return
        If ContainsFocus AndAlso Not FocusKeepsCandidates(pane) Then
            ' 作っている間に、サイドバー・アドレスバーなどへ移った（候補表示をやめる操作）。出さない。検索結果を出していたなら、フォルダ表示に戻る
            If pane.IsShowingResults Then LeaveResults(pane)
            Return
        End If
        If Not rows.Any(Function(row) row.Kind = SearchRowKind.Item) Then
            rows = New List(Of SearchResultRow) From {SearchResultRow.Header(If(failed, "「よく使う」「最近使った」を読み込めませんでした（ログを確認してください）。名前の一部を入力すると、索引から探せます。",
                                                                                  "「よく使う」「最近使った」はまだありません。名前の一部を入力すると、索引から探せます。"))}
        End If
        ' 索引のルートがなければ、先頭で知らせる（02 §2.2）
        Dim noRoots As String = NoRootsNotice()
        If noRoots IsNot Nothing Then rows.Insert(0, SearchResultRow.Header(noRoots))
        If Not pane.IsShowingResults Then EnterResults(pane)
        ApplyListColumns(pane, ListColumns.NameResults)
        pane.ShowingCandidates = True
        pane.ShownFullTextQuery = Nothing
        pane.FullTextProgressRow = Nothing
        pane.CandidatesWithoutIndex = withoutIndex
        pane.ShownQuery = Nothing
        pane.ShownSearch = Nothing
        pane.ShownWithoutQuickAccess = False
        UpdateTabTitle(pane)
        pane.List.BeginUpdate()
        Try
            pane.List.SelectedIndices.Clear()
            pane.List.VirtualListSize = 0
            pane.ResultRows = rows
            pane.List.VirtualListSize = rows.Count
            ' 最初の項目を選ぶ（02 §3.1: 候補の先頭を選んだ状態にする。見出しは飛ばす）。作り直したときは、選んでいた項目を選び直す
            Dim first As Integer = If(selectPath Is Nothing, -1,
                                      rows.FindIndex(Function(row) row.Kind = SearchRowKind.Item AndAlso String.Equals(row.FullPath, selectPath, StringComparison.OrdinalIgnoreCase)))
            If first < 0 Then first = rows.FindIndex(Function(row) row.Kind = SearchRowKind.Item)
            If first >= 0 Then
                pane.List.SelectedIndices.Add(first)
                pane.List.Items(first).Focused = True
            End If
            If first >= 0 Then pane.List.EnsureVisible(first) Else If rows.Count > 0 Then pane.List.EnsureVisible(0)
        Finally
            pane.List.EndUpdate()
        End Try
        ListViewSortArrow.Apply(pane.List, Nothing, False)
        pane.List.Invalidate()
        ItemCountLabel.Text = String.Format(Globalization.CultureInfo.CurrentCulture, "候補 {0:N0} 件", rows.Where(Function(row) row.Kind = SearchRowKind.Item).Count())
        ScheduleSelectionUpdate()
        ' 場所の有無を確かめ、確かめ終えたら行を直す（一覧は先に出しておく。待つのは 2 秒まで。07 §1 #83）。索引にある場所も確かめる（索引から消えていない
        ' 削除済みの場所も「見つかりません」にする。02 §2.7 の「場所の状態」。M1-98a）。未接続のルートの項目は、確かめずに「未接続」のまま
        Dim pending As List(Of SearchResultRow) = rows.Where(Function(row) row.Kind = SearchRowKind.Item AndAlso
                                                                     (row.Status = SearchRowStatus.NotIndexed OrElse row.Status = SearchRowStatus.Normal)).ToList()
        If pending.Count = 0 Then Return
        Dim resolved As Dictionary(Of String, SearchResultRow)
        Try
            resolved = Await Task.Run(Function() ResolveCandidateRows(pending))
        Catch ex As Exception
            ' 想定外。確かめていた索引にない行は「未接続」にする（「確認中」のまま残さない）。索引にある行は、索引の情報のまま
            AppServices.Log.Write(LogLevel.Warning, "候補の場所を確かめられなかった", ex)
            resolved = pending.Where(Function(row) row.Status = SearchRowStatus.NotIndexed).GroupBy(Function(row) row.FullPath, StringComparer.OrdinalIgnoreCase).
                ToDictionary(Function(group) group.Key, Function(group) SearchResultRow.ForPath(group.Key, group.First().IsFolder, SearchRowStatus.Unavailable), StringComparer.OrdinalIgnoreCase)
        End Try
        ' 確かめている間に、別の候補表示・入力・ほかの表示に替わったなら出さない（作り直した候補は、それ自身が確かめる）
        If IsDisposed OrElse version <> _candidatesVersion OrElse Not pane.ShowingCandidates Then Return
        ' 今の行（開けなかった行を消したなど、行が替わっていても）に、パスで当てる。行の数と並びは変えないので、選択はそのまま
        Dim current As List(Of SearchResultRow) = pane.ResultRows
        Dim updated As New List(Of SearchResultRow)(current.Count)
        For Each row As SearchResultRow In current
            Dim replacement As SearchResultRow = Nothing
            If row.Kind = SearchRowKind.Item AndAlso resolved.TryGetValue(row.FullPath, replacement) AndAlso
               (row.Status = SearchRowStatus.NotIndexed OrElse
                (row.Status = SearchRowStatus.Normal AndAlso (replacement.Status = SearchRowStatus.Missing OrElse replacement.Status = SearchRowStatus.Unavailable))) Then
                ' 索引にない行は確かめた行に替える。索引にある行は、見つからない・未接続のときだけ替える（あれば、索引の情報〔隠し属性など〕のまま）。
                ' 表示用の表記（07 §1 #315）は引き継ぐ
                updated.Add(If(row.DisplayPath Is Nothing, replacement, replacement.WithDisplayPath(row.DisplayPath)))
            Else
                updated.Add(row)
            End If
        Next
        pane.ResultRows = updated
        pane.List.Invalidate()
        ScheduleSelectionUpdate()
    End Sub

    ''' <summary>候補表示の欄の見出し（02 §3.1。Delete で外すときに、行の欄を見出しで見分ける。M4-190）。</summary>
    Private Const FrequentCandidatesHeader As String = "よく使う"
    Private Const RecentCandidatesHeader As String = "最近使った"

    ''' <summary>候補表示で、ファイルを変えるキー（Ctrl+D・Shift+Delete・F2・Ctrl+X）を押したときの知らせ（02 §3.1。M4-190）。</summary>
    Private Const CandidateFileKeyNotice As String = "候補表示では、ファイルを消す・名前を変える・切り取ることはできません（Delete は候補から外します）"

    ''' <summary>候補表示の rows の index の行が入っている欄の見出し（<see cref="FrequentCandidatesHeader"/>・<see cref="RecentCandidatesHeader"/>。どちらでもなければ Nothing）。</summary>
    Private Shared Function CandidateSectionOf(rows As List(Of SearchResultRow), index As Integer) As String
        For i As Integer = index - 1 To 0 Step -1
            If rows(i).Kind <> SearchRowKind.Header Then Continue For
            Dim title As String = rows(i).Name
            Return If(title = FrequentCandidatesHeader OrElse title = RecentCandidatesHeader, title, Nothing)
        Next
        Return Nothing
    End Function

    ''' <summary>
    ''' 候補表示で選んでいる候補を外す（Delete・右クリックの「候補から外す」。02 §3.1。07 §4 の 12。M4-190）。よく使うの欄の項目はよく使うから外し、
    ''' 最近使ったの欄の項目は履歴から消す（サイドバーの同じ節と同じ。ファイルは消さない。見つからない・未接続の行も外せる）。1 つなら確かめず、
    ''' 2 つ以上なら確かめる（既定は「いいえ」）。app.db には UI スレッドの外で書き、外した最後の項目の次の項目（なければ前の項目）を選んで候補を作り直す。
    ''' </summary>
    Private Async Sub RemoveSelectedCandidates(pane As ExplorerPane)
        If IsDisposed OrElse Not pane.ShowingCandidates Then Return
        Dim usage As UsageStore = _watchedUsage
        Dim recent As RecentStore = _watchedRecent
        Dim rows As List(Of SearchResultRow) = pane.ResultRows
        ' 外す行（よく使うの欄なら True）
        Dim targets As New List(Of Tuple(Of SearchResultRow, Boolean))()
        Dim removedIndices As New List(Of Integer)()
        For Each index As Integer In pane.List.SelectedIndices
            If index >= rows.Count OrElse rows(index).Kind <> SearchRowKind.Item Then Continue For
            Dim section As String = CandidateSectionOf(rows, index)
            Dim frequent As Boolean = section = FrequentCandidatesHeader
            If (frequent AndAlso usage Is Nothing) OrElse (Not frequent AndAlso (section Is Nothing OrElse recent Is Nothing)) Then Continue For
            targets.Add(Tuple.Create(rows(index), frequent))
            removedIndices.Add(index)
        Next
        If targets.Count = 0 Then Return
        Dim frequentCount As Integer = targets.Where(Function(target) target.Item2).Count()
        Dim recentCount As Integer = targets.Count - frequentCount
        If targets.Count >= 2 Then
            ' Ctrl+A で全部を選んで押したときに、戻せない履歴の削除をまとめて行わないように
            Dim question As String = String.Format(Globalization.CultureInfo.CurrentCulture,
                                                   "{0:N0} 件を候補から外します（よく使うから外す {1:N0} 件・最近使った履歴から削除 {2:N0} 件。ファイルは消しません）。" & vbCrLf & "よろしいですか？",
                                                   targets.Count, frequentCount, recentCount)
            If MessageBox.Show(Me, question, "候補から外す", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return
            ' 確かめている間に、ほかの表示に替わっていたら外さない（選んでいた候補が今の表示にない）
            If IsDisposed OrElse Not pane.ShowingCandidates Then Return
        End If
        ' 作り直した後に選ぶ項目: 外した最後の項目の次（見出しは飛ばす）。なければ前の項目
        Dim last As Integer = removedIndices.Max()
        Dim nextPath As String = Nothing
        For i As Integer = last + 1 To rows.Count - 1
            If rows(i).Kind = SearchRowKind.Item AndAlso Not removedIndices.Contains(i) Then
                nextPath = rows(i).FullPath
                Exit For
            End If
        Next
        If nextPath Is Nothing Then
            For i As Integer = last - 1 To 0 Step -1
                If rows(i).Kind = SearchRowKind.Item AndAlso Not removedIndices.Contains(i) Then
                    nextPath = rows(i).FullPath
                    Exit For
                End If
            Next
        End If
        Try
            Dim done As Tuple(Of Integer, Integer) = Await Task.Run(
                Function()
                    Dim hidden As Integer = 0
                    Dim deleted As Integer = 0
                    For Each target As Tuple(Of SearchResultRow, Boolean) In targets
                        If target.Item2 Then
                            If usage.SetHidden(target.Item1.FullPath, True) Then hidden += 1
                        ElseIf recent.Remove(target.Item1.FullPath) Then
                            deleted += 1
                        End If
                    Next
                    Return Tuple.Create(hidden, deleted)
                End Function)
            If IsDisposed Then Return
            If targets.Count = 1 Then
                Dim target As Tuple(Of SearchResultRow, Boolean) = targets(0)
                Dim display As String = If(target.Item1.DisplayPath, target.Item1.FullPath)
                If target.Item2 Then
                    MessageLabel.Text = If(done.Item1 > 0, "よく使うから外しました: ", "よく使うに見つからないので、外しませんでした: ") & display
                Else
                    MessageLabel.Text = If(done.Item2 > 0, "最近使ったから削除しました: ", "最近使ったに見つからないので、削除しませんでした: ") & display
                End If
            Else
                MessageLabel.Text = String.Format(Globalization.CultureInfo.CurrentCulture, "候補から {0:N0} 件を外しました（よく使うから外す {1:N0} 件・最近使った履歴から削除 {2:N0} 件）",
                                                  done.Item1 + done.Item2, done.Item1, done.Item2)
            End If
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "候補から外せなかった", ex)
            If Not IsDisposed Then MessageLabel.Text = "候補から外せませんでした（" & ex.Message & "）"
        End Try
        ' 外せなかったときも、今の並びに作り直す（ほかのウィンドウで消していたなど）。作っている間に入力が始まっていたら、ShowCandidates が出さない
        If Not IsDisposed AndAlso pane.ShowingCandidates Then ShowCandidates(pane, nextPath)
    End Sub

    ''' <summary>検索結果・候補で選んでいる項目のパス（なければ Nothing）。</summary>
    Private Function SelectedResultPath(pane As ExplorerPane) As String
        If Not pane.IsShowingResults OrElse pane.List.SelectedIndices.Count = 0 Then Return Nothing
        Dim index As Integer = pane.List.SelectedIndices(0)
        If index < 0 OrElse index >= pane.ResultRows.Count OrElse pane.ResultRows(index).Kind <> SearchRowKind.Item Then Return Nothing
        Return pane.ResultRows(index).FullPath
    End Function

    ''' <summary>
    ''' 候補の行を作る（UI スレッドの外で呼ぶ）。データベースから場所を選び（<see cref="QuickAccessCandidates"/>）、索引にある場所は索引の情報で、
    ''' ない場所は「確かめている途中」（<see cref="SearchRowStatus.NotIndexed"/>）の行にする（有無は、出した後で <see cref="ResolveCandidateRows"/> で確かめる）。
    ''' </summary>
    Private Shared Function BuildCandidateRows(service As IndexService, frequentCount As Integer, recentCount As Integer) As List(Of SearchResultRow)
        Dim startup As AppServices.QuickAccessStartup = AppServices.QuickAccess.Result
        If startup.Usage Is Nothing OrElse startup.Recent Is Nothing Then Return New List(Of SearchResultRow)()
        ' 起動している間は並びを保つ（サイドバーと同じ並び。02 §4.3、M4-07）
        Dim candidates As List(Of CandidatePath) = QuickAccessCandidates.Select(startup.Usage, startup.Recent, startup.Pins, frequentCount, recentCount,
                                                                               AppServices.QuickAccessOrders)
        Dim store As IndexStore = If(service Is Nothing, Nothing, service.Store)
        ' 未接続のルートの項目は、グレー表示する（M1-90）
        Dim unavailableRoots As HashSet(Of UShort) = If(service Is Nothing, Nothing, service.GetUnavailableRootIds())
        Dim rows As List(Of SearchResultRow) = If(store Is Nothing, SearchResultRows.FromCandidates(Nothing, candidates),
                                                  store.Read(Function(index As NameIndex) SearchResultRows.FromCandidates(index, candidates, unavailableRoots)))
        ' 欄の見出しを付けて並べる（空の欄は出さない）
        Dim result As New List(Of SearchResultRow)()
        For Each section As CandidateSection In {CandidateSection.Frequent, CandidateSection.Recent}
            Dim added As Boolean = False
            For i As Integer = 0 To rows.Count - 1
                If candidates(i).Section <> section Then Continue For
                If Not added Then
                    result.Add(SearchResultRow.Header(If(section = CandidateSection.Frequent, FrequentCandidatesHeader, RecentCandidatesHeader)))
                    added = True
                End If
                result.Add(rows(i))
            Next
        Next
        Return result
    End Function

    ''' <summary>
    ''' 候補の行の場所の有無を、並べて確かめた行にしてパスで返す（UI スレッドの外で呼ぶ）。
    ''' 中身は読まないので、クラウドのみのファイルもダウンロードしない。待つのは <see cref="LocationProbe.ListTimeout"/> まで（時間切れは「未接続」）。
    ''' 確かめている途中の場所は、重ねて確かめずに前の確かめを待つ（止まった場所で、塞がれるスレッドを積み上げない）。
    ''' </summary>
    Private Shared Function ResolveCandidateRows(rows As List(Of SearchResultRow)) As Dictionary(Of String, SearchResultRow)
        ' 確かめは Core の部品にまとめてある（未接続のルートの中は読まない、確かめている途中の場所は待つ。M2-00a）
        Dim results As Dictionary(Of String, LocationProbeResult) = AppServices.Locations.Check(rows.Select(Function(row) row.FullPath), LocationProbe.ListTimeout)
        Dim result As New Dictionary(Of String, SearchResultRow)(StringComparer.OrdinalIgnoreCase)
        For Each row As SearchResultRow In rows
            Dim probe As LocationProbeResult = Nothing
            If result.ContainsKey(row.FullPath) OrElse Not results.TryGetValue(row.FullPath, probe) Then Continue For
            ' 索引にある行は、時間切れなら索引の情報のまま残す（確かめを足したことで、あるのに「未接続」に替えない）
            If probe.TimedOut AndAlso row.Status <> SearchRowStatus.NotIndexed Then Continue For
            result(row.FullPath) = CandidateRowOf(row.FullPath, row.IsFolder, probe)
        Next
        Return result
    End Function

    ''' <summary>検索結果・候補の行の更新日時の表示（分からなければ空）。</summary>
    Private Shared Function FormatResultTime(row As SearchResultRow) As String
        Return If(row.LastWriteTimeUtc = DateTime.MinValue, "", row.LastWriteTimeUtc.ToLocalTime().ToString("yyyy/MM/dd HH:mm"))
    End Function

    ''' <summary>
    ''' 候補の場所の確かめの結果（<see cref="LocationProbe"/>。02 §2.7 の「場所の状態」）を、候補の行にする。読めたら属性・大きさ・更新日時も入れる
    ''' （アクセスを拒否された場所は、あるが属性は分からない）。
    ''' </summary>
    Private Shared Function CandidateRowOf(path As String, isFolder As Boolean, probe As LocationProbeResult) As SearchResultRow
        Select Case probe.Status
            Case LocationStatus.Available
                ' 読んだ属性（クラウドのみなど）を行に持たせる（アイコンを取るときに、クラウドのみのファイルに触れないように）。アクセスを拒否された
                ' 場所は、あるが属性は分からない
                Return If(probe.Entry IsNot Nothing, SearchResultRow.ForEntry(path, probe.Entry), SearchResultRow.ForPath(path, isFolder, SearchRowStatus.Normal))
            Case LocationStatus.Missing
                Return SearchResultRow.ForPath(path, isFolder, SearchRowStatus.Missing)
            Case Else
                Return SearchResultRow.ForPath(path, isFolder, SearchRowStatus.Unavailable)
        End Select
    End Function

    ''' <summary>
    ''' text を、強調する範囲だけ太字・強調の色で、x から左詰めに描く。描き終えた右端を返す。graphics が Nothing なら描かずに測るだけ（名前のクリックで
    ''' 名前の変更を始める範囲を、描くのと同じ幅で決めるため。M4-103）。
    ''' </summary>
    Private Function DrawSegments(pane As ExplorerPane, graphics As Graphics, text As String, highlights As IReadOnlyList(Of TextRange), x As Integer, bounds As Rectangle,
                                  normal As Color, emphasis As Color) As Integer
        Const flags As TextFormatFlags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPrefix
        Dim bold As Font = BoldListFont(pane)
        Dim position As Integer = 0
        Dim index As Integer = 0
        While position < text.Length AndAlso x < bounds.Right
            Dim isHighlight As Boolean = index < highlights.Count AndAlso highlights(index).Start <= position
            Dim [end] As Integer = If(isHighlight, Math.Min(text.Length, highlights(index).Start + highlights(index).Length),
                                     If(index < highlights.Count, Math.Min(text.Length, highlights(index).Start), text.Length))
            If [end] <= position Then
                index += 1
                Continue While
            End If
            Dim segment As String = text.Substring(position, [end] - position)
            Dim font As Font = If(isHighlight, bold, pane.List.Font)
            Dim area As New Rectangle(x, bounds.Y, Math.Max(0, bounds.Right - x), bounds.Height)
            If graphics IsNot Nothing Then
                TextRenderer.DrawText(graphics, segment, font, area, If(isHighlight, emphasis, normal), flags)
                x += TextRenderer.MeasureText(graphics, segment, font, New Size(Integer.MaxValue, bounds.Height), flags).Width
            Else
                x += TextRenderer.MeasureText(segment, font, New Size(Integer.MaxValue, bounds.Height), flags).Width
            End If
            position = [end]
            If isHighlight Then index += 1
        End While
        Return x
    End Function

    ''' <summary>一致箇所を強調する太字（一覧のフォントが替わったら作り直す）。</summary>
    Private Function BoldListFont(pane As ExplorerPane) As Font
        If _boldListFont Is Nothing OrElse _boldListFontBase IsNot pane.List.Font Then
            If _boldListFont IsNot Nothing Then _boldListFont.Dispose()
            _boldListFont = New Font(pane.List.Font, FontStyle.Bold)
            _boldListFontBase = pane.List.Font
        End If
        Return _boldListFont
    End Function

    ''' <summary>ステータスバーに検索の知らせを出す（空なら消す）。</summary>
    Private Sub ShowSearchMessage(message As String)
        MessageLabel.Text = message
        _showingSearchMessage = message.Length > 0
    End Sub

    ''' <summary>
    ''' 利用実績・ピンの写しを、UI スレッドの外で新しくする（データベースを読むことがあるため）。作り直している最中なら何もしない。
    ''' クイックアクセスのデータベースを開けなかったときは、写しなし（並びは一致の質だけで決める）。
    ''' </summary>
    Private Sub RefreshQuickAccessSnapshot()
        Dim failedAt As Long = Interlocked.Read(_quickAccessFailedAt)
        If failedAt <> 0 AndAlso Stopwatch.GetTimestamp() - failedAt < QuickAccessRetryInterval.TotalSeconds * Stopwatch.Frequency Then Return
        If Interlocked.Exchange(_quickAccessRefreshing, 1) <> 0 Then Return
        Task.Run(
            Async Function()
                Dim firstSnapshot As Boolean = False
                Try
                    Dim startup As AppServices.QuickAccessStartup = Await AppServices.QuickAccess
                    If startup.Ranking IsNot Nothing Then
                        Dim snapshot As QuickAccessSnapshot = startup.Ranking.GetSnapshot()
                        firstSnapshot = Interlocked.Exchange(_quickAccessSnapshot, snapshot) Is Nothing
                    End If
                    Interlocked.Exchange(_quickAccessFailedAt, 0)
                Catch ex As Exception
                    ' データベースを読めなかった（使用中など）。前の写しのまま検索し、しばらくしてからもう一度作る（続けて失敗したら記録しない）
                    If Interlocked.Exchange(_quickAccessFailedAt, Stopwatch.GetTimestamp()) = 0 Then
                        AppServices.Log.Write(LogLevel.Warning, "検索の並びに使う利用実績・ピンを読めなかった", ex)
                    End If
                Finally
                    Interlocked.Exchange(_quickAccessRefreshing, 0)
                    ' 最初の試みを終えたとき（作れなかったときも）と、写しが初めてできたときに知らせる（写しなしで出した検索結果を検索し直す。M1-87）
                    Dim firstAttempt As Boolean = Interlocked.Exchange(_quickAccessFirstAttemptDone, 1) = 0
                    If firstAttempt OrElse firstSnapshot Then PostToUi(AddressOf QuickAccessSettled)
                End Try
            End Function)
    End Sub

    ' ---- 検索ボックスの枠（03 §1.1。07 §1 #268。M4-33） ----
    ' 1 行の TextBox は文字の高さより高くできないので、検索バーの高さの枠（SearchBoxFrame）を置き、枠なしの検索ボックスをその縦の中央に入れる。
    ' 枠の線は自前で描き、フォーカスがあるときは Windows 11 のテキストボックスと同じく下に線を引く。

    ''' <summary>検索ボックスを、枠の縦の中央に置く（枠の大きさ・画面のフォントが変わったとき）。</summary>
    Private Sub CenterSearchBox()
        Dim horizontal As Integer = LogicalToDeviceUnits(6)
        Dim spare As Integer = Math.Max(0, SearchBoxFrame.ClientSize.Height - SearchBox.PreferredHeight)
        Dim top As Integer = spare \ 2
        Dim inset As New Padding(horizontal, top, horizontal, 0)
        If SearchBoxFrame.Padding <> inset Then SearchBoxFrame.Padding = inset
    End Sub

    Private Sub SearchBoxFrame_Resize(sender As Object, e As EventArgs) Handles SearchBoxFrame.Resize
        CenterSearchBox()
        SearchBoxFrame.Invalidate()
    End Sub

    Private Sub SearchBox_FontChanged(sender As Object, e As EventArgs) Handles SearchBox.FontChanged
        CenterSearchBox()
    End Sub

    ''' <summary>枠の線（ふだんは灰色の 1 本、フォーカスがあるときは下に強調の色の 2 本分の線）。</summary>
    Private Sub SearchBoxFrame_Paint(sender As Object, e As PaintEventArgs) Handles SearchBoxFrame.Paint
        Dim bounds As Rectangle = SearchBoxFrame.ClientRectangle
        If bounds.Width <= 0 OrElse bounds.Height <= 0 Then Return
        ControlPaint.DrawBorder(e.Graphics, bounds, SystemColors.ControlDark, ButtonBorderStyle.Solid)
        If SearchBox.Focused Then
            Dim thickness As Integer = Math.Max(2, LogicalToDeviceUnits(2))
            Using brush As New SolidBrush(SystemColors.Highlight)
                e.Graphics.FillRectangle(brush, bounds.Left, bounds.Bottom - thickness, bounds.Width, thickness)
            End Using
        End If
    End Sub

    Private Sub SearchBox_FocusChanged(sender As Object, e As EventArgs) Handles SearchBox.GotFocus, SearchBox.LostFocus
        SearchBoxFrame.Invalidate()
    End Sub

    ''' <summary>枠の余白（検索ボックスの外）を押しても、検索ボックスにフォーカスを置く。</summary>
    Private Sub SearchBoxFrame_MouseDown(sender As Object, e As MouseEventArgs) Handles SearchBoxFrame.MouseDown
        If e.Button = MouseButtons.Left Then SearchBox.Focus()
    End Sub

    ''' <summary>検索の結果のうち、表示に使うもの（索引の読み取りのロックの中で作る。項目の番号はロックの外へ持ち越さない）。</summary>
    Private NotInheritable Class SearchPresentation

        Public Sub New(rows As List(Of SearchResultRow), totalCount As Integer, coverage As ScopeCoverage)
            Me.Rows = rows
            Me.TotalCount = totalCount
            Me.Coverage = coverage
        End Sub

        ''' <summary>表示する行（並べた順。表示の上限まで）。</summary>
        Public ReadOnly Property Rows As List(Of SearchResultRow)

        ''' <summary>一致した項目の総数。</summary>
        Public ReadOnly Property TotalCount As Integer

        ''' <summary>範囲（「このフォルダ以下」）の索引の状況（範囲が「全体」なら Indexed。M1-88）。</summary>
        Public ReadOnly Property Coverage As ScopeCoverage

    End Class

    ''' <summary>
    ''' 履歴に残す、検索結果・候補の表示（「戻る」で出し直す。02 §3.8、M1-89）。行は表示していたもの（上限 1,000 件まで）をそのまま持つ
    ''' （検索し直さない。見ていた表示に戻る）。
    ''' </summary>
    Private NotInheritable Class SearchView

        Public Sub New(query As String, mode As SearchMode, scopeIndex As Integer, regex As Boolean, fullPath As Boolean, sortColumn As SearchSortColumn,
                       sortDescending As Boolean, candidates As Boolean, rows As List(Of SearchResultRow), focusedIndex As Integer, countText As String,
                       totalCount As Integer)
            Me.TotalCount = totalCount
            Me.Query = query
            Me.Mode = mode
            Me.ScopeIndex = scopeIndex
            Me.Regex = regex
            Me.FullPath = fullPath
            Me.SortColumn = sortColumn
            Me.SortDescending = sortDescending
            Me.Candidates = candidates
            _rows = rows
            Me.FocusedIndex = focusedIndex
            Me.CountText = countText
        End Sub

        Public ReadOnly Property Query As String
        Public ReadOnly Property Mode As SearchMode
        Public ReadOnly Property ScopeIndex As Integer

        ''' <summary>正規表現のボタンが ON だったか（M4-179）。</summary>
        Public ReadOnly Property Regex As Boolean

        ''' <summary>フルパスのボタンが ON だったか（M4-179）。</summary>
        Public ReadOnly Property FullPath As Boolean

        Public ReadOnly Property SortColumn As SearchSortColumn
        Public ReadOnly Property SortDescending As Boolean

        ''' <summary>候補表示か（検索結果なら False）。</summary>
        Public ReadOnly Property Candidates As Boolean

        Private _rows As List(Of SearchResultRow)

        ''' <summary>表示していた行（手放した後は Nothing。出し直すときに作り直す）。</summary>
        Public ReadOnly Property Rows As List(Of SearchResultRow)
            Get
                Return _rows
            End Get
        End Property

        ''' <summary>写し（行の一覧は同じものを持つ。出し直すときに写して使うので、行は書き換えない。タブの複製。M4-21）。</summary>
        Public Function Copy() As SearchView
            Return New SearchView(Query, Mode, ScopeIndex, Regex, FullPath, SortColumn, SortDescending, Candidates, _rows, FocusedIndex, CountText, TotalCount)
        End Function

        ''' <summary>行を手放す（履歴の古い表示。<see cref="TrimSearchViews"/>）。</summary>
        Public Sub DropRows()
            _rows = Nothing
        End Sub

        ''' <summary>フォーカスのあった行（なければ -1）。</summary>
        Public ReadOnly Property FocusedIndex As Integer

        ''' <summary>ステータスバーの件数の表示。</summary>
        Public ReadOnly Property CountText As String

        ''' <summary>一致した項目の総数（候補表示では 0）。</summary>
        Public ReadOnly Property TotalCount As Integer

    End Class

End Class
