Namespace Editing

    ''' <summary>
    ''' 右クリックメニューの、足す項目の出し方（02 §7.7 の表、03 §2.3。M4-125）。「段落を追加」「Markdown を追加」の足す所（文書の直下のブロック）と、
    ''' 上・下・最後に足せるか、サブメニューの名前（文書の直下のブロックがリスト・引用・アラート・表なら「リストの上に」など）と、「項目を追加」で足す
    ''' リストの項目を決める。
    ''' </summary>
    Public NotInheritable Class InsertMenu

        Private Sub New(place As Integer, above As Boolean, below As Boolean, atEnd As Boolean, container As String, item As Integer)
            Me.Place = place
            Me.Above = above
            Me.Below = below
            Me.AtEnd = atEnd
            AboveText = If(container Is Nothing, "上に", container & "の上に")
            BelowText = If(container Is Nothing, "下に", container & "の下に")
            Me.Item = item
        End Sub

        ''' <summary>段落・Markdown を足す所（対象を含む、文書の直下のブロックの番号）。対象がなければ -1。</summary>
        Public ReadOnly Property Place As Integer

        ''' <summary>「上に」を出すか（フロントマターと脚注では出さない）。</summary>
        Public ReadOnly Property Above As Boolean

        ''' <summary>「下に」を出すか（閉じていないコードブロック・図・数式〔文書の最後まで続く〕と脚注では出さない）。</summary>
        Public ReadOnly Property Below As Boolean

        ''' <summary>「最後に段落を追加」「最後に Markdown を追加」を出すか（対象がなく、文書の最後が閉じているとき）。</summary>
        Public ReadOnly Property AtEnd As Boolean

        ''' <summary>「上に」のサブメニューの名前（「上に」・「リストの上に」など。アクセスキーは付けない）。</summary>
        Public ReadOnly Property AboveText As String

        ''' <summary>「下に」のサブメニューの名前。</summary>
        Public ReadOnly Property BelowText As String

        ''' <summary>「項目を追加」で足す所（対象を含む、いちばん内側のリストの項目のブロックの番号）。リストの項目の中でなければ -1。</summary>
        Public ReadOnly Property Item As Integer

        ''' <summary>
        ''' map の blockIndex のブロック（メニューの対象。-1 は対象がない所〔本文の余白・空の文書・本文の直下の生の HTML〕）を右クリックしたときの出し方。
        ''' </summary>
        Public Shared Function [For](map As EditMap, blockIndex As Integer) As InsertMenu
            If map Is Nothing Then Throw New ArgumentNullException(NameOf(map))
            If blockIndex < 0 OrElse blockIndex >= map.Blocks.Count Then
                ' 文書の最後が閉じていなければ、足すとその中身になる
                Return New InsertMenu(-1, False, False, Not map.EndsOpen, Nothing, -1)
            End If
            Dim item As Integer = ItemOf(map, blockIndex)
            Dim top As EditBlock = map.Blocks(map.Blocks(blockIndex).Top)
            ' 脚注は文書の最後にまとめて表示されるので、足す所が表示とソースで離れる（脚注の段落は、脚注の「ソースを編集」で足す）
            If top.Kind = EditBlockKind.Footnote Then Return New InsertMenu(top.Index, False, False, False, Nothing, item)
            Dim container As String = Nothing
            Select Case top.Kind
                Case EditBlockKind.List, EditBlockKind.Quote, EditBlockKind.Alert, EditBlockKind.Table
                    container = top.Name
            End Select
            Return New InsertMenu(top.Index, top.Kind <> EditBlockKind.FrontMatter, Not top.OpenEnded, False, container, item)
        End Function

        ''' <summary>blockIndex のブロックを含む、いちばん内側のリストの項目（なければ -1）。</summary>
        Private Shared Function ItemOf(map As EditMap, blockIndex As Integer) As Integer
            Dim index As Integer = blockIndex
            While index >= 0
                Dim block As EditBlock = map.Blocks(index)
                If block.Kind = EditBlockKind.ListItem Then Return index
                index = block.Parent
            End While
            Return -1
        End Function

    End Class

End Namespace
