Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess

Namespace Search

    ''' <summary>ピンの別名を、索引の項目の番号に引いたもの（M1-80）。</summary>
    Friend NotInheritable Class PinAlias

        Public Sub New(entry As Integer, normalized As Char())
            Me.Entry = entry
            Me.Normalized = normalized
        End Sub

        ''' <summary>ピンの項目の番号（引いたのと同じ読み取りのロックの中で使う）。</summary>
        Public ReadOnly Property Entry As Integer

        ''' <summary>別名（索引と同じ正規化をかけたもの。<see cref="NameIndex.Normalizer"/>）。</summary>
        Public ReadOnly Property Normalized As Char()

    End Class

    ''' <summary>
    ''' ピンの別名（02 §4.2「別名も検索の対象になる」、M1-80）を、検索ごとに項目の番号へ引く。利用実績・ピンの写し（M1-78）にある別名つきのピン
    ''' （数件から数十件）だけを、検索と同じ読み取りのロックの中でパスから引く（<see cref="NameIndex.FindPath"/>）。
    ''' </summary>
    Friend NotInheritable Class PinAliases

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 写しにある別名つきのピンを、パスから項目の番号に引き、別名に索引と同じ正規化をかける。索引にない・削除済みの項目は除く。
        ''' 別の表記のパスが同じ項目に当たれば（大文字小文字だけが違う、など）、どちらの別名も残す。写しが Nothing なら Nothing。
        ''' </summary>
        Public Shared Function Resolve(index As NameIndex, quickAccess As QuickAccessSnapshot) As IReadOnlyList(Of PinAlias)
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            If quickAccess Is Nothing Then Return Nothing
            Dim aliases As New List(Of PinAlias)()
            For Each entry As QuickAccessEntry In quickAccess.Entries.Values
                If Not entry.IsPinned OrElse String.IsNullOrWhiteSpace(entry.Alias) Then Continue For
                Dim found As Integer = index.FindPath(entry.Path)
                If found < 0 OrElse index.IsDeleted(found) Then Continue For
                aliases.Add(New PinAlias(found, index.Normalizer.Normalize(entry.Alias).ToCharArray()))
            Next
            Return aliases
        End Function

    End Class

End Namespace
