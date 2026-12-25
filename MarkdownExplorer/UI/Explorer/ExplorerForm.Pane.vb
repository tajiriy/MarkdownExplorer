Imports System.Threading
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.FullText
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Tabs
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウのペイン（04 §3。M4-166）。XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>
    ''' 一覧 1 つ分の表示の状態（04 §3。M4-166）: 一覧のコントロールとその列・フック・強調、表示中の場所（zip の中も）、読み込み・並べ替え・監視、
    ''' 検索結果・候補の表示。ウィンドウに 1 つずつのもの（検索バーと検索の進み・アドレスバー・プレビュー・サイドバー・ステータスバー・名前の変更・
    ''' ファイル操作の印・移動の版・キャッシュ）はフォームが持つ。フォームの処理は、相手のペインを引数で受け取って読み書きする（M4-181）。ペインの中で
    ''' 閉じる処理（選択・一覧の位置）は、ペインのメソッドにする（M4-204）。
    ''' </summary>
    Private NotInheritable Class ExplorerPane

        Friend Sub New(list As ListView, header As Label, host As Panel)
            Me.List = list
            Me.Header = header
            Me.Host = host
            ' 列はデザイナの並び（名前・更新日時・種類・サイズ・場所・抜粋・合計サイズ・空き領域）。表示によって足し外しするので、ここで取っておく（M4-171。
            ' 合計サイズ・空き領域はドライブの一覧の列で、末尾に足した〔前の版で覚えた列の幅の位置を変えないため〕。02 §5.7。M4-269）
            NameColumn = list.Columns(0)
            ModifiedColumn = list.Columns(1)
            TypeColumn = list.Columns(2)
            SizeColumn = list.Columns(3)
            LocationColumn = list.Columns(4)
            SnippetColumn = list.Columns(5)
            TotalColumn = list.Columns(6)
            FreeColumn = list.Columns(7)
        End Sub

        ''' <summary>このペインの一覧。</summary>
        Friend ReadOnly Property List As ListView

        ''' <summary>ペインの上の見出し（ペインが 2 つ以上のときだけ出す。02 §5.1。M4-171）。</summary>
        Friend ReadOnly Property Header As Label

        ''' <summary>見出しと一覧を入れたパネル（入れ替えでは、これの親を入れ替える。M4-171）。</summary>
        Friend ReadOnly Property Host As Panel

        ''' <summary>見出しのヒント（表示中の場所のパス。タブのヒントと同じ。M4-172）。</summary>
        Friend HeaderTip As String

        ''' <summary>
        ''' 見出しの文字の部品（番号・場所・印。場所はフォルダ〔zip の中も〕ならフルパスで、幅に合わせて縮める。02 §5.1。M4-235）。まだ書いていなければ
        ''' Nothing。
        ''' </summary>
        Friend HeaderParts As PaneHeaderText

        ''' <summary>見出しの大きさが変わり、文字を幅に合わせ直すのを待っている（並べ直しを終えてから書く。M4-235）。</summary>
        Friend HeaderFitPending As Boolean

        ''' <summary>見出しの名前の後ろに付ける印（アクティブでない間に開けなかったときの「（開けません）」。読み込めたら消す。M4-172）。</summary>
        Friend HeaderNote As String

        ''' <summary>
        ''' アクティブでない間に開けなかったときの知らせ（アクティブにしたときにステータスバーに出す。読み込めたら、<see cref="HeaderNote"/> と一緒に消す。
        ''' <see cref="PendingNotice"/> とは分ける〔あちらは、開けなかった後で別のフォルダを出し終えたときの知らせ〕。M4-172 のレビュー）。
        ''' </summary>
        Friend ErrorNotice As String

        ''' <summary>
        ''' ステータスバーの件数（アクティブでない間に書いたものと、アクティブでなくなったときに出していたもの。アクティブにしたときに出す。M4-172 のレビュー）。
        ''' </summary>
        Friend CountText As String = ""

        ''' <summary>アクティブでなくなるたびに上げる（3 秒の決まりの利用は、その間アクティブのままだったときだけ数える。02 §5.1。M4-172）。</summary>
        Friend ActiveVersion As Integer

        ''' <summary>
        ''' アクティブでない間に戻った、行を手放した履歴の検索結果・候補の表示（作り直すのは検索バーの検索なので、アクティブにしたときに作り直す。それまでは
        ''' フォルダの一覧を出す。ほかの所へ移ったら捨てる。M4-172 のレビュー）。
        ''' </summary>
        Friend PendingSearchView As SearchView

        Friend ReadOnly Property NameColumn As ColumnHeader
        Friend ReadOnly Property ModifiedColumn As ColumnHeader
        Friend ReadOnly Property TypeColumn As ColumnHeader
        Friend ReadOnly Property SizeColumn As ColumnHeader
        Friend ReadOnly Property LocationColumn As ColumnHeader
        Friend ReadOnly Property SnippetColumn As ColumnHeader
        Friend ReadOnly Property TotalColumn As ColumnHeader
        Friend ReadOnly Property FreeColumn As ColumnHeader

        ''' <summary>表示中の場所の一覧（zip の中も。ドライブの一覧では、印の場所の空の一覧）。</summary>
        Friend Contents As New FolderContents("", New List(Of FileEntry)())

        ''' <summary>
        ''' 表示中の場所がドライブの一覧（<see cref="DriveListLocation"/>）なら、その行（今の並べ方の順。ほかの場所なら Nothing）。一覧の上に検索結果を出して
        ''' いる間も残す（検索結果をやめたら作り直す）。行はフォルダの中身（<see cref="Contents"/>）に入れない（項目のパスを前提にしたファイル操作が、
        ''' ドライブそのものに効かないように。02 §5.7。M4-270）。
        ''' </summary>
        Friend DriveRows As List(Of DriveListRow)

        ''' <summary>ドライブの一覧を出しているか（検索結果・候補を出している間は False）。</summary>
        Friend ReadOnly Property IsShowingDrives As Boolean
            Get
                Return DriveRows IsNot Nothing AndAlso Not IsShowingResults
            End Get
        End Property

        ''' <summary>ドライブの一覧の並べ方（フォルダの一覧の並べ方〔<see cref="SortBy"/>〕と同じ持ち方で、別に持つ。設定には覚えない。02 §5.7）。</summary>
        Friend DriveSortBy As DriveListColumn = DriveListColumn.Name

        Friend DriveSortDescending As Boolean

        ''' <summary>
        ''' 右クリックメニューを出している、ドライブの一覧の行のドライブ・共有（出していなければ Nothing）。メニューを出している間に行を作り直しても、この行を
        ''' 強調し続ける（02 §5.7。M4-273）。
        ''' </summary>
        Friend DriveMenuRoot As String

        ''' <summary>
        ''' 移動の版（移動のたびと、アクティブでなくなったときに上げる。待っている間に利用者が別の所へ移った・ペインを替えたら、古い結果で移らない。04 §3。M4-172）。
        ''' </summary>
        Friend NavigationVersion As Integer

        ''' <summary>変更の監視の知らせを受け、読み直しを待っている（<see cref="WatchRefreshTimer"/> の Tick で読み直す。M4-172）。</summary>
        Friend RefreshPending As Boolean

        ''' <summary>
        ''' 変更の監視の知らせを UI スレッドへ回してある（まだ処理していない）監視。同じ監視からの続きの知らせは、スレッドプールの側で捨てる（知らせが
        ''' 多いフォルダで、UI スレッドの待ち行列を埋めない。B-EX-07。M4-327）。スレッドプールと UI スレッドから、Interlocked で読み書きする。
        ''' </summary>
        Friend PostedWatcher As Object

        ''' <summary>
        ''' ほかのアプリで表示中のフォルダ（かその上）の名前が変わり、追うのを待っているもの（名前の編集中・右クリックメニューの間・利用者の移動の途中に来た。
        ''' <see cref="WatchRefreshTimer"/> の Tick で追う。なければ Nothing。02 §5.2。M4-219）。
        ''' </summary>
        Friend PendingRename As WatchedFolderRename

        ''' <summary>表示中の場所を監視できないときの知らせ（アクティブなペインのものをステータスバーに出す。M4-172）。</summary>
        Friend WatchNotice As String

        ''' <summary>読み込み中の移動の取り消し（読み込んでいなければ Nothing）。</summary>
        Friend LoadCancellation As CancellationTokenSource

        ''' <summary>読み込み中のものが、表示中のフォルダの読み直し（F5・監視・ファイル操作の後など）か（利用者の移動でない。M4-217）。</summary>
        Friend LoadIsRefresh As Boolean

        ''' <summary>一覧（Contents）が、読んでいる途中のもの（時間のかかるフォルダ。02 §5.2。M4-385）。</summary>
        Friend ContentsIncomplete As Boolean

        ''' <summary>途中まで出している間に、変更の知らせか読み直しの頼みがあった（読み終えた後に読み直す）。</summary>
        Friend ChangedWhileLoading As Boolean

        ''' <summary>移ったときに選ぶ項目が、まだ読めていない（出たときに選ぶ。なければ Nothing）。</summary>
        Friend SelectWhenLoaded As String

        ''' <summary>出している検索結果が、読み込み中の一覧から作ったもの（読み終えたら探し直す。M4-385）。</summary>
        Friend ResultsFromPartialListing As Boolean

        ''' <summary>一覧のマウスのボタンを最後に押してからの時間（押していなければ Nothing。途中まで出している一覧の行を動かすかを決める）。</summary>
        Friend SinceMouseDown As Stopwatch

        ''' <summary>途中まで出している状態を終える（全部を出した・別の中身に替えた・読み切れなかった）。</summary>
        Friend Sub ClearIncomplete()
            ContentsIncomplete = False
            ChangedWhileLoading = False
            SelectWhenLoaded = Nothing
        End Sub

        ' PendingHistoryIndex は、戻る／進むで読み込んでいる先の位置（続けて押したときに、その先から数えるため。読み込んでいなければ -1。履歴はタブのペインごとの状態〔PaneTab〕が持つ）
        Friend PendingHistoryIndex As Integer = -1

        ''' <summary>次にフォルダを表示し終えたときにステータスバーに出す知らせ（最初のフォルダを開けなかった理由。M1-25a）。</summary>
        Friend PendingNotice As String

        ' 表示中のフォルダの変更の監視（M1-22）。WatchedPath は監視しているフォルダ（張れなかったら Nothing）
        Friend FolderWatcher As IO.FileSystemWatcher

        ''' <summary>表示中のフォルダ自身の名前の変更を受ける、親の監視（張らなかった・張れなかったら Nothing。02 §5.2。M4-217）。</summary>
        Friend FolderNameWatcher As IO.FileSystemWatcher

        Friend WatchedPath As String

        ''' <summary>WatchedPath が zip ファイルで、zip のあるフォルダを監視している（02 §5.6。M4-106）。</summary>
        Friend WatchedIsZip As Boolean

        ' 並べ替え（M1-13）。SortVersion は、列見出しを続けてクリックしたときに古い並べ替えの結果を捨てるためのもの
        Friend SortBy As SortColumn = SortColumn.Name

        Friend SortDescending As Boolean

        Friend SortVersion As Integer

        ' 一覧の列の幅の 96 DPI での値（デザイナの値と、利用者が変えた後の値。WinForms は列の幅を DPI に合わせて広げないので、起動時と DPI が変わったときに
        ' 合わせ直す。M1-01b）
        Friend LogicalColumnWidths As Integer()

        ' デザイナの並びの列（LogicalColumnWidths の位置。一覧の列は、表示〔フォルダ・名前検索・本文検索〕によって足し外しする。M3-08）
        Friend DesignerColumns As ColumnHeader()

        ''' <summary>別のフォルダを表示した回数（利用の 3 秒の判定に使う。M1-91）。</summary>
        Friend FolderShownVersion As Integer

        ''' <summary>一覧の行の高さを決める空白の絵のイメージリスト（M4-34a）。</summary>
        Friend ListRows As ListRowSpacer

        ''' <summary>今の一覧のアイコンの絵を作ったときの、アイコンの大きさと文字の高さ（同じなら作り直さない）。</summary>
        Friend ListIconKey As String

        ''' <summary>並べ替えている中身（並べ替えの途中でなければ Nothing。名前を変え終えて中身を差し替えたら、並べ替え直すため。M4-102）。</summary>
        Friend SortingContents As FolderContents

        ''' <summary>読み直しの後で選ぶ項目（読み直して見つかるまで残す。ほかへ移ったとき・期限を過ぎたら捨てる）。なければ Nothing。</summary>
        Friend SelectAfterReload As ReloadSelection

        ''' <summary>今の一覧の列。</summary>
        Friend ShownColumns As ListColumns = ListColumns.Folder

        ''' <summary>表示中の場所が zip の中なら、その場所（zip の根も。ふだんのフォルダなら Nothing）。一覧（Contents）と一緒に替える。</summary>
        Friend Archive As ArchivePath

        ''' <summary>表示中の zip の目録（読めていなければ Nothing。読み込めなかったタブを出したときなど）。</summary>
        Friend ArchiveCatalog As ZipCatalog

        ''' <summary>
        ''' 今のタブの表示を出し終えたか（タブを切り替えて、そのタブの表示を読み込んでいる間は False。その間の一覧・検索結果は前のタブのものなので、
        ''' 離れるときに今のタブの履歴へ書かない）。
        ''' </summary>
        Friend TabShown As Boolean = True

        ''' <summary>一覧のマウス・キー・フォーカスのメッセージを受ける差し込み（一覧の窓を作り直したら、差し込み直す）。</summary>
        Friend ClickRenameHook As ListClickRenameHook

        ''' <summary>一覧の WM_CONTEXTMENU を受ける差し込み（一覧の窓を作り直したら、差し込み直す）。</summary>
        Friend ContextMenuHook As ListContextMenuHook

        ''' <summary>ドラッグの間、入る先として強調する一覧の行（なければ -1。行の描画が見る）。</summary>
        Friend DropHighlightRow As Integer = -1

        ' ---- 検索結果・候補の表示（M4-167） ----

        ''' <summary>一覧に出している検索結果の行（フォルダ表示のときは Nothing。M1-85）。</summary>
        Friend ResultRows As List(Of SearchResultRow)

        ''' <summary>検索結果を出している間に、表示中のフォルダが変わった（フォルダ表示に戻ったら読み直す。M1-85）。</summary>
        Friend FolderRefreshPending As Boolean

        ''' <summary>検索結果の並べ方（関連度順か、列の順。M1-85a）。検索結果の表示をやめたら関連度順に戻す。</summary>
        Friend ResultSortBy As SearchSortColumn = SearchSortColumn.Relevance

        Friend ResultSortDescending As Boolean

        ''' <summary>検索結果に入った回数（検索結果に入る前に始めたフォルダの読み込みを見分ける。M1-85）。</summary>
        Friend ResultsGeneration As Integer

        ''' <summary>一覧に出しているのが、検索結果ではなく候補（「よく使う」「最近使った」）か（M1-86。行の扱いは検索結果と同じ）。</summary>
        Friend ShowingCandidates As Boolean

        ''' <summary>検索結果を出しているか（M1-85。候補表示・知らせだけの表示も含む。M4-181）。</summary>
        Friend ReadOnly Property IsShowingResults As Boolean
            Get
                Return ResultRows IsNot Nothing
            End Get
        End Property

        ''' <summary>一覧に出している検索結果を作った入力（検索ボックスの文字。検索結果を出していなければ Nothing。M1-87）。</summary>
        Friend ShownQuery As String

        ''' <summary>
        ''' 一覧に出している検索結果を作ったときの検索の条件（入力・モード・範囲・正規表現・フルパス。検索結果を出していなければ Nothing。履歴に残す表示の条件。
        ''' 出した後で検索バーの条件を替えても変わらない。M4-179）。
        ''' </summary>
        Friend ShownSearch As TabSearchState

        ''' <summary>一覧に出している検索結果を、利用実績・ピンの写しなしで作ったか（写しが用意できたら検索し直す。04 §5、M1-87）。</summary>
        Friend ShownWithoutQuickAccess As Boolean

        ''' <summary>一覧に出している検索結果の、一致した項目の総数（索引から消した項目を一覧から消したときに減らす。M1-89a）。</summary>
        Friend ShownTotalCount As Integer

        ''' <summary>候補表示を、索引を読み込む前に作った（読み込みが終わったら作り直す）。</summary>
        Friend CandidatesWithoutIndex As Boolean

        ''' <summary>一覧に出している本文検索の結果のクエリ（抜粋を作るのに使う。本文検索の結果を出していなければ Nothing）。</summary>
        Friend ShownFullTextQuery As FullTextQuery

        ''' <summary>抜粋がまだなく、一覧が描こうとした行（抜粋を作るのを待っている行）。</summary>
        Friend ReadOnly SnippetWanted As New HashSet(Of SearchResultRow)()

        ''' <summary>本文検索の結果の上に出した「本文索引を作成中」の知らせの行（取り込みが進んだら書き直し、終われば消す。なければ Nothing）。</summary>
        Friend FullTextProgressRow As SearchResultRow

        ' ---- 選択と一覧の位置（M4-204 でフォームから移した） ----

        ''' <summary>
        ''' 一覧の行 index の見分け（フォルダの一覧では項目の名前、ドライブの一覧ではドライブ・共有の場所。範囲の外・検索結果なら Nothing）。履歴の
        ''' フォーカスのあった項目・読み直しの前後の選択は、これで覚える（02 §5.7。M4-270）。
        ''' </summary>
        Friend Function RowKeyAt(index As Integer) As String
            If IsShowingResults OrElse index < 0 Then Return Nothing
            If DriveRows IsNot Nothing Then Return If(index < DriveRows.Count, DriveRows(index).Root, Nothing)
            Return If(index < Contents.Entries.Count, Contents.Entries(index).Name, Nothing)
        End Function

        ''' <summary>見分けが key の行（<see cref="RowKeyAt"/>。なければ -1。大文字小文字を区別しない）。</summary>
        Friend Function IndexOfRowKey(key As String) As Integer
            If key Is Nothing OrElse IsShowingResults Then Return -1
            If DriveRows IsNot Nothing Then Return DriveRows.FindIndex(Function(row) String.Equals(row.Root, key, StringComparison.OrdinalIgnoreCase))
            Return Contents.IndexOf(key)
        End Function

        ''' <summary>一覧の行の数（検索結果・候補の行、ドライブの一覧の行、フォルダの項目）。</summary>
        Friend ReadOnly Property RowCount As Integer
            Get
                If IsShowingResults Then Return ResultRows.Count
                If DriveRows IsNot Nothing Then Return DriveRows.Count
                Return Contents.Entries.Count
            End Get
        End Property

        ''' <summary>フォーカスのある項目の名前（なければ Nothing。検索結果の行は、表示中のフォルダの項目ではないので Nothing。ドライブの一覧では、行の場所）。</summary>
        Friend Function FocusedEntryName() As String
            If IsShowingResults Then Return Nothing
            Dim focusedItem As ListViewItem = List.FocusedItem
            If focusedItem Is Nothing Then Return Nothing
            Return RowKeyAt(focusedItem.Index)
        End Function

        ''' <summary>一覧で選んでいる項目のうち、フォーカスのある項目の行（フォーカスのある項目を選んでいなければ、選んでいる最初の行。選んでいなければ -1）。</summary>
        Friend Function FocusedSelectedIndex() As Integer
            Dim focused As ListViewItem = List.FocusedItem
            If focused IsNot Nothing AndAlso List.SelectedIndices.Contains(focused.Index) Then Return focused.Index
            If List.SelectedIndices.Count > 0 Then Return List.SelectedIndices(0)
            Return -1
        End Function

        ''' <summary>名前の項目を選び、フォーカスを置いて見える位置へ動かす（選んだら True）。ない（消えた）ときは何もしない。</summary>
        Friend Function SelectEntry(name As String) As Boolean
            If name Is Nothing OrElse IsShowingResults Then Return False
            Dim index As Integer = IndexOfRowKey(name)
            If index < 0 Then Return False
            List.SelectedIndices.Clear()
            List.SelectedIndices.Add(index)
            List.Items(index).Focused = True
            List.EnsureVisible(index)
            Return True
        End Function

        ''' <summary>
        ''' 名前の項目をすべて選び、一覧の並びで最初の項目にフォーカスを置いて見える位置へ動かす（すべて選んだら True。作ったショートカット。M4-113）。1 つでも
        ''' 一覧になければ（まだ読み直しに出ていない）、何もせずに False（次の読み直しで選ぶ）。
        ''' </summary>
        Friend Function SelectEntries(names As IReadOnlyList(Of String)) As Boolean
            If names Is Nothing OrElse names.Count = 0 OrElse IsShowingResults Then Return False
            If names.Count = 1 Then Return SelectEntry(names(0))
            Dim indexes As New List(Of Integer)()
            For Each name As String In names
                Dim found As Integer = IndexOfRowKey(name)
                If found < 0 Then Return False
                indexes.Add(found)
            Next
            List.SelectedIndices.Clear()
            For Each index As Integer In indexes
                List.SelectedIndices.Add(index)
            Next
            Dim first As Integer = indexes.Min()
            List.Items(first).Focused = True
            List.EnsureVisible(first)
            Return True
        End Function

        ''' <summary>読み直しの前の一覧の状態（選ばれていた項目の名前、フォーカスのある項目、一番上に見えていた項目）。</summary>
        Friend Function CaptureListViewState() As ListViewState
            Dim state As New ListViewState() With {.FocusedName = FocusedEntryName()}
            ' 検索結果の行は、表示中のフォルダの項目ではない
            If IsShowingResults Then Return state
            For Each index As Integer In List.SelectedIndices
                Dim key As String = RowKeyAt(index)
                If key IsNot Nothing Then state.SelectedNames.Add(key)
            Next
            Dim top As ListViewItem = If(RowCount > 0, List.TopItem, Nothing)
            If top IsNot Nothing Then state.TopName = RowKeyAt(top.Index)
            Return state
        End Function

        ''' <summary>読み直した一覧に、前の状態を戻す（消えた項目は飛ばす）。</summary>
        Friend Sub RestoreListViewState(state As ListViewState)
            If IsShowingResults Then Return
            Dim topIndex As Integer = -1
            Dim focusedIndex As Integer = -1
            ' すべて選んでいたなら、1 回のメッセージで選び直す（1 件ずつ選ぶと、大きなフォルダで選択の変更の知らせが件数だけ起きる。B-EX-12 (h)。M4-327）。
            ' 半分より多く選んでいたら、すべて選んでから、選んでいなかった行だけを外す（読み足して行が増えたときも、知らせを少なくする。M4-385）
            Dim allSelected As Boolean = RowCount > 0 AndAlso state.SelectedNames.Count >= RowCount
            Dim mostSelected As Boolean = RowCount > 0 AndAlso state.SelectedNames.Count > RowCount \ 2
            If mostSelected Then NativeMethods.SetListViewSelection(List.Handle, -1, True)
            List.BeginUpdate()
            Try
                For index As Integer = 0 To RowCount - 1
                    Dim name As String = RowKeyAt(index)
                    If mostSelected Then
                        If Not allSelected AndAlso Not state.SelectedNames.Contains(name) Then NativeMethods.SetListViewSelection(List.Handle, index, False)
                    ElseIf state.SelectedNames.Contains(name) Then
                        List.SelectedIndices.Add(index)
                    End If
                    If String.Equals(name, state.FocusedName, StringComparison.OrdinalIgnoreCase) Then focusedIndex = index
                    If String.Equals(name, state.TopName, StringComparison.OrdinalIgnoreCase) Then topIndex = index
                Next
                If focusedIndex >= 0 Then List.Items(focusedIndex).Focused = True
            Finally
                List.EndUpdate()
            End Try
            If topIndex >= 0 Then List.TopItem = List.Items(topIndex)
        End Sub

        ' ---- 並べ替えと行の高さ（M4-205 でフォームから移した） ----

        ''' <summary>
        ''' 一覧の行の間を空ける（M4-34・M4-34a）。spacing は空ける高さ（画素。サイドバーと同じだけ）。詳細表示の行の高さは、小さいアイコンのイメージリストの
        ''' 絵の高さと文字の高さで決まるので、一覧には、行の高さにしたい高さの空白の絵のイメージリスト（ListRowSpacer）を貼り、名前の列のアイコンはフォームが
        ''' 自分で縦の中央に描く（DrawEntryName・DrawResultName）。OS が決める行の高さは、絵が文字より高いかどうかで足し方が変わるので、アイコンの高さの絵で
        ''' 既定の行の高さを読み、それに spacing を足した高さになるよう、絵の高さを読み直して合わせる。画面のフォント・DPI が変わったら呼び直す。イメージ
        ''' リストはペインの一覧ごと（ペイン 2・3 の一覧にも、ペイン 1 のイメージリストの絵の高さを当てていて、行が空かなかった。M4-185b）。
        ''' </summary>
        Friend Sub ApplyRowSpacing(spacing As Integer)
            If ListRows Is Nothing Then ListRows = New ListRowSpacer(List.SmallImageList)
            ' ウィンドウの DPI の大きさ（システムの DPI のままだと、拡大率の違うモニターで行が高くなる。M4-370）
            Dim iconSize As Size = ShellIcons.SmallIconSize(List.DeviceDpi)
            Dim key As String = iconSize.ToString() & "/" & List.Font.Height.ToString(Globalization.CultureInfo.InvariantCulture)
            If key = ListIconKey Then Return
            ListIconKey = key
            ListRows.Reset(iconSize.Width, iconSize.Height)
            Dim natural As Integer = ListRowSpacer.RowHeight(List)
            Dim height As Integer = Math.Max(iconSize.Height, List.Font.Height) + spacing
            ListRows.Reset(iconSize.Width, height)
            If natural > 0 Then
                Dim actual As Integer = ListRowSpacer.RowHeight(List)
                Dim target As Integer = natural + spacing
                If actual > 0 AndAlso actual <> target Then ListRows.Reset(iconSize.Width, height + target - actual)
            End If
            List.Invalidate()
        End Sub

        ''' <summary>
        ''' 列の見出し header で並べ替える状態にする（M1-13）。同じ列なら向きを変える。別の列は昇順から（更新日時だけは、新しいものを探すことが多いので新しい
        ''' 順から）。見出しの矢印も合わせる。並べ直すのは呼ぶ側。
        ''' </summary>
        Friend Sub SortByHeader(header As ColumnHeader)
            Dim column As SortColumn = SortColumnOf(header)
            If column = SortBy Then
                SortDescending = Not SortDescending
            Else
                SortBy = column
                SortDescending = column = SortColumn.Modified
            End If
            UpdateSortArrow()
        End Sub

        ''' <summary>
        ''' ドライブの一覧を列の見出し header で並べ替える状態にする（02 §5.7。M4-271）。同じ列なら向きを変え、別の列は昇順から。見出しの矢印も合わせる。
        ''' 並べ直すのは呼ぶ側。
        ''' </summary>
        Friend Sub SortDrivesByHeader(header As ColumnHeader)
            Dim column As DriveListColumn = DriveColumnOf(header)
            If column = DriveSortBy Then
                DriveSortDescending = Not DriveSortDescending
            Else
                DriveSortBy = column
                DriveSortDescending = False
            End If
            UpdateSortArrow()
        End Sub

        ''' <summary>見出しの矢印を、今の並べ替えの列と向きに合わせる（ドライブの一覧なら、その並べ方。02 §5.7）。</summary>
        Friend Sub UpdateSortArrow()
            If IsShowingDrives Then
                ListViewSortArrow.Apply(List, DriveHeaderOf(DriveSortBy), DriveSortDescending)
            Else
                ListViewSortArrow.Apply(List, HeaderOf(SortBy), SortDescending)
            End If
        End Sub

        Private Function DriveHeaderOf(column As DriveListColumn) As ColumnHeader
            Select Case column
                Case DriveListColumn.Type
                    Return TypeColumn
                Case DriveListColumn.Total
                    Return TotalColumn
                Case DriveListColumn.Free
                    Return FreeColumn
                Case Else
                    Return NameColumn
            End Select
        End Function

        Private Function DriveColumnOf(header As ColumnHeader) As DriveListColumn
            If header Is TypeColumn Then Return DriveListColumn.Type
            If header Is TotalColumn Then Return DriveListColumn.Total
            If header Is FreeColumn Then Return DriveListColumn.Free
            Return DriveListColumn.Name
        End Function

        Private Function SortColumnOf(header As ColumnHeader) As SortColumn
            If header Is ModifiedColumn Then Return SortColumn.Modified
            If header Is TypeColumn Then Return SortColumn.Type
            If header Is SizeColumn Then Return SortColumn.Size
            Return SortColumn.Name
        End Function

        Private Function HeaderOf(column As SortColumn) As ColumnHeader
            Select Case column
                Case SortColumn.Modified
                    Return ModifiedColumn
                Case SortColumn.Type
                    Return TypeColumn
                Case SortColumn.Size
                    Return SizeColumn
                Case Else
                    Return NameColumn
            End Select
        End Function

        ''' <summary>並べ替えた一覧 sorted を出す（元は contents。フォームの ResortCurrent の続き。選択とフォーカスは同じ項目に残す）。</summary>
        Friend Sub ShowResorted(contents As FolderContents, sorted As FolderContents)
            Dim selected As New List(Of FileEntry)()
            For Each index As Integer In List.SelectedIndices
                selected.Add(contents.Entries(index))
            Next
            Dim focusedItem As ListViewItem = List.FocusedItem
            Dim focused As FileEntry = If(focusedItem IsNot Nothing, contents.Entries(focusedItem.Index), Nothing)
            Me.Contents = sorted
            Dim positions As New Dictionary(Of FileEntry, Integer)(sorted.Entries.Count)
            For index As Integer = 0 To sorted.Entries.Count - 1
                positions(sorted.Entries(index)) = index
            Next
            List.BeginUpdate()
            Try
                If selected.Count > 0 AndAlso selected.Count = sorted.Entries.Count Then
                    ' すべて選んでいたら、1 回で選び直す（10 万件で 1 件ずつ送って固まらないように。M1-98）
                    NativeMethods.SetListViewSelection(List.Handle, -1, True)
                Else
                    List.SelectedIndices.Clear()
                    For Each entry As FileEntry In selected
                        List.SelectedIndices.Add(positions(entry))
                    Next
                End If
                If focused IsNot Nothing Then
                    Dim focusedIndex As Integer = positions(focused)
                    List.Items(focusedIndex).Focused = True
                    List.EnsureVisible(focusedIndex)
                End If
            Finally
                List.EndUpdate()
            End Try
            List.Invalidate()
        End Sub

    End Class

    ''' <summary>読み直しの前の一覧の状態（選ばれていた項目の名前、フォーカスのある項目、一番上に見えていた項目。<see cref="ExplorerPane.CaptureListViewState"/>）。</summary>
    Private NotInheritable Class ListViewState
        Friend ReadOnly Property SelectedNames As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Friend Property FocusedName As String
        Friend Property TopName As String
    End Class

    ''' <summary>
    ''' 仮想リストの行を入れ替える間の、決まった前後の処理（検索結果・候補・知らせの 1 行・フォルダの一覧へ替えるとき）。<c>Using</c> で囲むと、描画を止め
    ''' （BeginUpdate）、選択を消し、行の数を 0 にする（前の行の数のまま新しい行を引かれて、範囲の外を読まないように）。行を替えたら <see cref="Publish"/> で
    ''' 新しい行の数を伝え、終わりに描画を戻す（EndUpdate）。何を選び・どこを見せるか（選ばない・先頭を選ぶ・複数を戻す・位置を保つ）は、所ごとに違うので、
    ''' 呼び出し側が書く（<see cref="SelectAndFocus"/> は、1 つを選んでフォーカスを置く所だけ）。値型なので、割り当てを足さない。
    ''' </summary>
    Private Structure ListRowSwap
        Implements IDisposable

        Private ReadOnly _list As ListView

        Friend Sub New(list As ListView)
            _list = list
            _list.BeginUpdate()
            Try
                _list.SelectedIndices.Clear()
                _list.VirtualListSize = 0
            Catch
                ' ここで失敗すると、Using はまだ Dispose を呼べない（値が渡る前）。描画を止めたままにしないよう、ここで戻してから投げ直す
                _list.EndUpdate()
                Throw
            End Try
        End Sub

        ''' <summary>新しい行の数にする（行を替えた後で呼ぶ）。</summary>
        Friend Sub Publish(count As Integer)
            _list.VirtualListSize = count
        End Sub

        ''' <summary>index の行を選び、フォーカスを置く（見える位置へ動かすかは、呼び出し側が決める）。</summary>
        Friend Sub SelectAndFocus(index As Integer)
            _list.SelectedIndices.Add(index)
            _list.Items(index).Focused = True
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            _list.EndUpdate()
        End Sub

    End Structure

End Class
