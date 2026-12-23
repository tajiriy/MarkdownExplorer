Imports MarkdownExplorer.Core.Search

Namespace FileSystem

    ''' <summary>
    ''' 一覧で選んでいる 1 行（ファイル一覧の行か、検索結果の行）。「選んだ行 → 対象のパス」を決める入力（<see cref="SelectionTargets"/>。M4-353a）。
    ''' 一覧の範囲の外の行は、画面の側が渡さない（Nothing にする）。
    ''' </summary>
    Public NotInheritable Class SelectionRow

        Private Sub New(path As String, isFolder As Boolean, fromResults As Boolean, isHeader As Boolean, status As SearchRowStatus)
            Me.Path = path
            Me.IsFolder = isFolder
            Me.FromResults = fromResults
            Me.IsHeader = isHeader
            Me.Status = status
        End Sub

        ''' <summary>フォルダの中身の一覧の行（表示中のフォルダと名前をつないだパス。zip の中も同じ）。</summary>
        Public Shared Function ForEntry(path As String, isDirectory As Boolean) As SelectionRow
            Return New SelectionRow(path, isDirectory, False, False, SearchRowStatus.Normal)
        End Function

        ''' <summary>検索結果の一覧の行。</summary>
        Public Shared Function ForResult(row As SearchResultRow) As SelectionRow
            If row Is Nothing Then Throw New ArgumentNullException(NameOf(row))
            Return New SelectionRow(row.FullPath, row.IsFolder, True, row.Kind <> SearchRowKind.Item, row.Status)
        End Function

        Public ReadOnly Property Path As String
        Public ReadOnly Property IsFolder As Boolean

        ''' <summary>検索結果の行か。</summary>
        Public ReadOnly Property FromResults As Boolean

        ''' <summary>検索結果の見出しの行か（項目ではない）。</summary>
        Public ReadOnly Property IsHeader As Boolean

        ''' <summary>検索結果の行の状態（ファイル一覧の行は <see cref="SearchRowStatus.Normal"/>）。</summary>
        Public ReadOnly Property Status As SearchRowStatus

    End Class

    ''' <summary>
    ''' 「選んだ行 → 対象のパス」の決め方（M4-353a。RF-07）。操作の種類によって、どの行を対象に入れる・外すかが違う。違いは今の動きのまま保つ
    ''' （そろえると、削除・コピーなどの対象が変わる）:
    ''' <list type="table">
    ''' <listheader><term>決め方</term><description>ドライブの一覧 ／ 見出しの行 ／ 状態が Normal でない結果の行 ／ 何も選んでいないとき</description></listheader>
    ''' <item><term><see cref="OperationPaths"/>（削除・コピー・プロパティ・ドラッグ・ショートカット・zip）</term><description>対象なし ／ 外す ／ 外す（未接続・つながらない・見つからない）／ 空。入れ子は外側だけ</description></item>
    ''' <item><term><see cref="PinItems"/>（ピン留め・パスのコピー・標準エクスプローラで開く・zip の取り出しなど）</term><description>選んだ行のドライブ・共有 ／ 外す ／ 入れる（状態は見ない）／ 表示中のフォルダ（結果・ドライブの一覧では空）</description></item>
    ''' <item><term><see cref="ItemPath"/>（編集中の行が同じか・ドロップ先・zip の貼り付け先）</term><description>範囲の外は Nothing ／ Nothing ／ 入れる（状態は見ない）／ -</description></item>
    ''' <item><term><see cref="RenameCandidate"/>（名前の変更）</term><description>- ／ 外す ／ 外す ／ -。さらに、検索結果の zip の中・ドライブの直下・共有は外す</description></item>
    ''' </list>
    ''' </summary>
    Public NotInheritable Class SelectionTargets

        Private Sub New()
        End Sub

        ''' <summary>
        ''' ファイル操作（削除・コピー・切り取りなど）の対象のパス。ドライブの一覧の行は対象にしない（ドライブそのものを消したり移したりしない。02 §5.7）。
        ''' 見出しの行・状態が Normal でない結果の行（未接続のルートなど。操作しても止まるだけ。02 §2.7）は外す。表示中のフォルダは含めない。
        ''' フォルダとその中の項目を一緒に選んだときは、フォルダだけにする。rows の Nothing（一覧の範囲の外）は飛ばす。
        ''' </summary>
        Public Shared Function OperationPaths(showingDrives As Boolean, rows As IEnumerable(Of SelectionRow)) As List(Of String)
            Dim paths As New List(Of String)()
            If showingDrives Then Return paths
            For Each row As SelectionRow In rows
                If row Is Nothing Then Continue For
                If row.FromResults AndAlso (row.IsHeader OrElse row.Status <> SearchRowStatus.Normal) Then Continue For
                paths.Add(row.Path)
            Next
            Return FolderPath.RemoveNested(paths)
        End Function

        ''' <summary>
        ''' 一覧で選んでいる項目（パス、フォルダか）。ドライブの一覧では、選んでいる行のドライブ・共有（driveRoots。選んでいなければ空。表示中の場所に戻らない。
        ''' 02 §5.7）。結果の見出しの行は外す（状態は見ない）。何も選んでいなければ fallbackFolder（表示中のフォルダ。使えないとき〔検索結果・ドライブの一覧〕は
        ''' 画面の側が Nothing にする）。
        ''' </summary>
        Public Shared Function PinItems(showingDrives As Boolean, driveRoots As IEnumerable(Of String), rows As IEnumerable(Of SelectionRow),
                                        fallbackFolder As String) As List(Of Tuple(Of String, Boolean))
            Dim items As New List(Of Tuple(Of String, Boolean))()
            If showingDrives Then
                For Each root As String In driveRoots
                    items.Add(Tuple.Create(root, True))
                Next
                Return items
            End If
            For Each row As SelectionRow In rows
                If row Is Nothing Then Continue For
                If row.FromResults AndAlso row.IsHeader Then Continue For
                items.Add(Tuple.Create(row.Path, row.IsFolder))
            Next
            If items.Count = 0 AndAlso Not String.IsNullOrEmpty(fallbackFolder) Then items.Add(Tuple.Create(fallbackFolder, True))
            Return items
        End Function

        ''' <summary>一覧の 1 行の項目のパス（行が範囲の外〔Nothing〕・結果の見出しの行なら Nothing。状態は見ない）。</summary>
        Public Shared Function ItemPath(row As SelectionRow) As String
            If row Is Nothing Then Return Nothing
            If row.FromResults AndAlso row.IsHeader Then Return Nothing
            Return row.Path
        End Function

        ''' <summary>
        ''' 一覧の 1 行の項目の名前を変えられるなら、そのパス（isFolder にフォルダか）。変えられない行（範囲の外・結果の見出し・状態が Normal でない行・
        ''' 検索結果の zip の中の項目 isZipResult・ドライブの直下・共有）は Nothing。
        ''' </summary>
        Public Shared Function RenameCandidate(row As SelectionRow, isZipResult As Boolean, ByRef isFolder As Boolean) As String
            isFolder = False
            If row Is Nothing Then Return Nothing
            If row.FromResults AndAlso (row.IsHeader OrElse row.Status <> SearchRowStatus.Normal OrElse isZipResult) Then Return Nothing
            isFolder = row.IsFolder
            If FolderPath.GetParent(row.Path) Is Nothing Then Return Nothing
            Return row.Path
        End Function

    End Class

End Namespace
