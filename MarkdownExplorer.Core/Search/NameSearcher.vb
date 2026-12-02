Imports System.Threading
Imports MarkdownExplorer.Core.Index

Namespace Search

    ''' <summary>検索で一致した項目（M1-65）。</summary>
    Public Structure SearchHit

        Public Sub New(entryIndex As Integer, quality As MatchQuality)
            Me.EntryIndex = entryIndex
            Me.Quality = quality
        End Sub

        ''' <summary>
        ''' 項目の番号（<see cref="NameIndex"/> の中）。詰め直しで変わるので、検索したのと同じ読み取りのロックの中で使い、ロックの外へ持ち越さない。
        ''' </summary>
        Public ReadOnly Property EntryIndex As Integer

        ''' <summary>一致の質。</summary>
        Public ReadOnly Property Quality As MatchQuality

        Public Overrides Function ToString() As String
            Return EntryIndex.ToString(Globalization.CultureInfo.InvariantCulture) & ":" & Quality.ToString()
        End Function

    End Structure

    ''' <summary>
    ''' 名前索引の検索（04 §5、M1-65）。エントリの列を塊ごとに読み（<see cref="NameIndex.GetEntryChunk"/>）、削除済みの項目を飛ばして、
    ''' クエリを満たす項目を集める。読み取りのロックの中で呼ぶ（<see cref="IndexStore.Read"/>）。
    ''' </summary>
    Public NotInheritable Class NameSearcher

        Private Sub New()
        End Sub

        ''' <summary>
        ''' query を満たす項目を、番号の小さい順に返す。空のクエリ（<see cref="SearchQuery.IsEmpty"/>）なら空。cancellationToken は塊ごとに見る。
        ''' </summary>
        ''' <exception cref="NotSupportedException">まだ扱えない種類の語がある。</exception>
        ''' <exception cref="OperationCanceledException">取り消された。</exception>
        Public Shared Function Search(index As NameIndex, query As SearchQuery, Optional cancellationToken As CancellationToken = Nothing) As List(Of SearchHit)
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            If query Is Nothing Then Throw New ArgumentNullException(NameOf(query))
            Dim hits As New List(Of SearchHit)()
            If query.IsEmpty Then Return hits
            Dim matcher As New QueryMatcher(query, index.Normalizer)
            matcher.Prepare(index, cancellationToken)
            Dim cursor As New EntryCursor(index)
            For chunk As Integer = 0 To index.EntryChunkCount - 1
                cancellationToken.ThrowIfCancellationRequested()
                Dim entries As EntryChunk = index.GetEntryChunk(chunk)
                cursor.SetChunk(entries)
                Dim flags As EntryFlags() = entries.Flags
                For position As Integer = 0 To entries.Count - 1
                    If (flags(position) And EntryFlags.Deleted) <> 0 Then Continue For
                    cursor.MoveTo(position)
                    Dim quality As MatchQuality = matcher.Match(cursor)
                    If quality <> MatchQuality.None Then hits.Add(New SearchHit(entries.Start + position, quality))
                Next
            Next
            Return hits
        End Function

    End Class

End Namespace
