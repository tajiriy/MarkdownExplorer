Imports System.Threading
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports Microsoft.Data.Sqlite

Namespace FullText

    ''' <summary>本文検索の条件（<see cref="FullTextSearch.Run"/>。M3-08）。</summary>
    Public NotInheritable Class FullTextSearchRequest

        Public Sub New(query As FullTextQuery)
            If query Is Nothing Then Throw New ArgumentNullException(NameOf(query))
            Me.Query = query
        End Sub

        Public ReadOnly Property Query As FullTextQuery

        ''' <summary>範囲「このフォルダ以下」のフォルダ（名前索引の表記。「全体」なら Nothing）。</summary>
        Public Property Scope As String

        ''' <summary>範囲を「このフォルダ直下」にする（<see cref="Scope"/> の直下の文書だけ。02 §3.3、M4-02）。</summary>
        Public Property ScopeChildrenOnly As Boolean

        ''' <summary>並べ方（関連度順か、列の順）。</summary>
        Public Property SortColumn As SearchSortColumn = SearchSortColumn.Relevance
        Public Property SortDescending As Boolean

        ''' <summary>出す件数の上限（02 §10 の最大表示件数）。</summary>
        Public Property Limit As Integer = 1000

        ''' <summary>利用実績・ピンの写し（Nothing ならグループ 1 はない）。</summary>
        Public Property QuickAccess As QuickAccessSnapshot

        ''' <summary>未接続のルートの番号（その中の文書はグレーで出す。02 §2.7）。</summary>
        Public Property UnavailableRoots As ICollection(Of UShort)

        ''' <summary>取り込む対象の判定（範囲が本文索引の対象かを決めるのに使う）。</summary>
        Public Property Target As FullTextTarget

        ''' <summary>範囲のフォルダの、名前索引での対象の状況（読み取りのロックの中で呼ぶ。範囲がないときは使わない）。</summary>
        Public Property NameCoverage As Func(Of NameIndex, ScopeCoverage)

    End Class

    ''' <summary>本文検索の結果（<see cref="FullTextSearch.Run"/>）。</summary>
    Public NotInheritable Class FullTextSearchResult

        Public Sub New(rows As List(Of SearchResultRow), totalCount As Integer, coverage As ScopeCoverage)
            Me.Rows = rows
            Me.TotalCount = totalCount
            Me.Coverage = coverage
        End Sub

        ''' <summary>表示する行（並べた順。名前索引にない文書〔消えた・移った直後で、本文索引がまだ追いついていない〕は出さない）。</summary>
        Public ReadOnly Property Rows As List(Of SearchResultRow)

        ''' <summary>一致したすべての文書の数。</summary>
        Public ReadOnly Property TotalCount As Integer

        ''' <summary>範囲の本文索引の対象の状況（範囲がなければ <see cref="ScopeCoverage.Indexed"/>）。</summary>
        Public ReadOnly Property Coverage As ScopeCoverage

    End Class

    ''' <summary>
    ''' 本文検索の一連の流れ（02 §3.9、04 §6。M3-08）: 本文索引を別の接続で読み（<see cref="FullTextSearcher"/>。すべての一致）、名前索引の読み取りのロックの中で
    ''' 並べて上位を選び（<see cref="FullTextRanker"/>）、表示用の行にする（名前・場所・属性・大きさ・更新日時は名前索引のもの。抜粋は後から作る）。
    ''' UI スレッドの外で呼ぶ。
    ''' </summary>
    Public NotInheritable Class FullTextSearch

        Private Sub New()
        End Sub

        Public Shared Function Run(database As FullTextDatabase, store As IndexStore, request As FullTextSearchRequest, cancellation As CancellationToken) As FullTextSearchResult
            If database Is Nothing Then Throw New ArgumentNullException(NameOf(database))
            If store Is Nothing Then Throw New ArgumentNullException(NameOf(store))
            If request Is Nothing Then Throw New ArgumentNullException(NameOf(request))
            Dim hits As List(Of FullTextHit)
            ' 読むための接続を使い回す（メモリマップで、全件の照合が速い。M3-10）
            Using connection As SqliteConnection = database.OpenReadConnection()
                hits = FullTextSearcher.Search(connection, request.Query, request.Scope, cancellation, request.ScopeChildrenOnly)
            End Using
            cancellation.ThrowIfCancellationRequested()
            Return store.Read(
                Function(index As NameIndex) As FullTextSearchResult
                    Dim roots As List(Of String) = index.Roots.Where(Function(root) Not index.IsDeleted(root)).Select(Function(root) index.GetName(root)).ToList()
                    Dim ranker As New FullTextRanker(request.QuickAccess, roots)
                    Dim top As List(Of FullTextHit) = ranker.SelectTop(hits, request.Limit, request.SortColumn, request.SortDescending, index, cancellation)
                    Dim rows As New List(Of SearchResultRow)(top.Count)
                    For i As Integer = 0 To top.Count - 1
                        If (i And 255) = 0 Then cancellation.ThrowIfCancellationRequested()
                        Dim entry As Integer = index.FindPath(top(i).Path)
                        If entry < 0 OrElse index.IsDeleted(entry) OrElse index.IsDirectory(entry) Then Continue For
                        Dim row As SearchResultRow = SearchResultRows.ForEntry(index, entry, request.UnavailableRoots)
                        row.DocumentId = top(i).Id
                        rows.Add(row)
                    Next
                    Dim coverage As ScopeCoverage = ScopeCoverage.Indexed
                    If request.Scope IsNot Nothing AndAlso request.Target IsNot Nothing Then
                        Dim nameCoverage As ScopeCoverage = If(request.NameCoverage Is Nothing, ScopeCoverage.Indexed, request.NameCoverage(index))
                        coverage = FullTextCoverage.Compute(index, request.Scope, nameCoverage, request.Target)
                    End If
                    Return New FullTextSearchResult(rows, hits.Count, coverage)
                End Function)
        End Function

    End Class

    ''' <summary>
    ''' 範囲「このフォルダ以下」が本文索引の対象か（02 §3.9。M3-08）: 範囲のフォルダが名前索引の対象で、それを含むいちばん内側のルートの本文索引が ON なら
    ''' 対象。そうでなく（本文索引が OFF のルートの中・名前索引の対象外）、中に本文索引が ON のルートがあれば「一部だけが対象」、なければ対象外。
    ''' </summary>
    Public NotInheritable Class FullTextCoverage

        Private Sub New()
        End Sub

        ''' <summary>読み取りのロックの中で呼ぶ。nameCoverage は、範囲のフォルダの名前索引での状況（<c>IndexService.GetScopeCoverage</c>）。</summary>
        Public Shared Function Compute(index As NameIndex, scope As String, nameCoverage As ScopeCoverage, target As FullTextTarget) As ScopeCoverage
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            If target Is Nothing Then Throw New ArgumentNullException(NameOf(target))
            If String.IsNullOrEmpty(scope) Then Return If(target.HasRoots, ScopeCoverage.Indexed, ScopeCoverage.NotIndexed)
            Dim innermost As Integer = -1
            Dim innermostLength As Integer = -1
            Dim innerOn As Boolean = False
            For Each root As Integer In index.Roots
                If index.IsDeleted(root) Then Continue For
                Dim path As String = index.GetName(root)
                If RootPath.IsSameOrInside(scope, path) AndAlso path.Length > innermostLength Then
                    innermost = root
                    innermostLength = path.Length
                End If
                If RootPath.IsSameOrInside(path, scope) AndAlso target.IncludesRoot(index.GetRootId(root)) Then innerOn = True
            Next
            If nameCoverage <> ScopeCoverage.NotIndexed AndAlso innermost >= 0 AndAlso target.IncludesRoot(index.GetRootId(innermost)) Then Return ScopeCoverage.Indexed
            Return If(innerOn, ScopeCoverage.Partial, ScopeCoverage.NotIndexed)
        End Function

    End Class

End Namespace
