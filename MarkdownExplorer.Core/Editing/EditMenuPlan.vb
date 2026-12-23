Imports MarkdownExplorer.Core.Documents

Namespace Editing

    ''' <summary>
    ''' 編集モードの右クリックメニューの、項目の出し分け（02 §7.7 の表、03 §2.3。M4-56・M4-125・M4-126・M4-128・M4-227・M4-231。M4-363a）。ページが知らせた
    ''' 右クリックした所（<see cref="PageEditMenu"/>）と今の対応（<see cref="EditMap"/>）から、各項目を出すか・選べるか・名前を決める。画面の側は、この結果を
    ''' 項目に写すだけにする（項目の並びと区切りの位置は、デザイナの項目の順。区切り線は <see cref="SeparatorsAvailable"/>）。
    ''' </summary>
    Public NotInheritable Class EditMenuPlan

        ''' <summary>「ブロックを削除」の名前の後ろ（前は消すブロックの名前）。</summary>
        Public Const DeleteTextSuffix As String = "を削除(&D)"

        ''' <summary>リンクの項目の名前（リンクの文字の上では「リンクを編集...」。03 §2.3。M4-231）。</summary>
        Public Const SetLinkText As String = "リンクを設定(&H)..."
        Public Const EditLinkText As String = "リンクを編集(&H)..."

        Private Sub New()
        End Sub

        ''' <summary>元に戻す・やり直す・保存を選べるか。</summary>
        Public Property UndoEnabled As Boolean
        Public Property RedoEnabled As Boolean
        Public Property SaveEnabled As Boolean

        ''' <summary>図を編集（図のとき。M4-128）。</summary>
        Public Property DiagramVisible As Boolean

        ''' <summary>ソースを編集（対象のブロックがあるとき）。</summary>
        Public Property SourceVisible As Boolean

        ''' <summary>ブロックを削除。出すとき（<see cref="DeleteVisible"/>）の名前は <see cref="DeleteText"/>、出さないときは Nothing（名前は変えない）。</summary>
        Public Property DeleteVisible As Boolean
        Public Property DeleteText As String

        ''' <summary>表の行の削除（本文の行だけ。見出しの行〔0〕では出さない）。</summary>
        Public Property DeleteRowVisible As Boolean

        ''' <summary>段落の中の行の削除（2 行以上の段落だけ）。</summary>
        Public Property DeleteLineVisible As Boolean

        ''' <summary>リンクを設定・編集（ランの上。リンクの中でない行の中のコードでは出さない）と、その名前。</summary>
        Public Property LinkVisible As Boolean
        Public Property LinkText As String

        ''' <summary>リンクを外す（リンクの文字の上）。</summary>
        Public Property UnlinkVisible As Boolean

        ''' <summary>「段落を追加」「Markdown を追加」（上・下に足せるとき）と、「最後に…を追加」（対象がなく文書の最後が閉じているとき）。</summary>
        Public Property AddParagraphVisible As Boolean
        Public Property AddParagraphEndVisible As Boolean
        Public Property AddMarkdownVisible As Boolean
        Public Property AddMarkdownEndVisible As Boolean

        ''' <summary>
        ''' 足す所が決まるか（<see cref="InsertMenu"/> がある。対象がなく、文書の対応もないときは False。False のときは、上・下の項目の出し方と名前を
        ''' 変えない）。
        ''' </summary>
        Public Property HasInsert As Boolean

        ''' <summary>段落・Markdown を足す、上・下の項目を出すかと名前（「上に(&amp;A)」「リストの上に(&amp;A)」など）。<see cref="HasInsert"/> のときだけ意味がある。</summary>
        Public Property InsertAboveVisible As Boolean
        Public Property InsertAboveText As String
        Public Property InsertBelowVisible As Boolean
        Public Property InsertBelowText As String

        ''' <summary>項目を追加（リストの項目の中）。</summary>
        Public Property AddItemVisible As Boolean

        ''' <summary>段落の中の行を追加（見出し・表のセルの中では出さない）。</summary>
        Public Property AddLineVisible As Boolean

        ''' <summary>表の行を追加（見出しの行では「下に」だけ）と、その「上に」。</summary>
        Public Property AddRowVisible As Boolean
        Public Property AddRowAboveVisible As Boolean

        ''' <summary>列の寄せ・列を折り返さない（表のセルの上）。</summary>
        Public Property AlignVisible As Boolean
        Public Property NoWrapVisible As Boolean

        ''' <summary>この列に「折り返さない」の印が付いているか（出すときだけ意味がある。画面の側は、出している項目にだけ印を付ける。M4-227）。</summary>
        Public Property NoWrapChecked As Boolean

        ''' <summary>数値の列を右寄せ（表の中）。</summary>
        Public Property NumericVisible As Boolean

        ''' <summary>
        ''' 対象のブロック・表・段落・ランに合わせて、項目の出し方を決める。
        ''' </summary>
        ''' <param name="map">今の対応（Nothing なら、対象のブロックなどはなしとして扱う）。</param>
        ''' <param name="menu">ページが知らせた、右クリックした所。</param>
        ''' <param name="canUndo">元に戻せるか。</param>
        ''' <param name="canRedo">やり直せるか。</param>
        ''' <param name="canSave">保存を選べるか（未保存の変更があり、保存の最中でない）。</param>
        Public Shared Function Build(map As EditMap, menu As PageEditMenu, canUndo As Boolean, canRedo As Boolean, canSave As Boolean) As EditMenuPlan
            If menu Is Nothing Then Throw New ArgumentNullException(NameOf(menu))
            Dim block As EditBlock = Nothing
            If map IsNot Nothing AndAlso menu.Block >= 0 AndAlso menu.Block < map.Blocks.Count Then block = map.Blocks(menu.Block)
            Dim table As EditBlock = Nothing
            If map IsNot Nothing AndAlso menu.Table >= 0 AndAlso menu.Table < map.Blocks.Count Then table = map.Blocks(menu.Table)
            Dim inTable As Boolean = table IsNot Nothing AndAlso table.Kind = EditBlockKind.Table AndAlso table.Table IsNot Nothing
            ' 段落の中の行（ページが data-break の目印から求めたもの。M4-124）
            Dim paragraph As EditParagraph = Nothing
            If map IsNot Nothing AndAlso menu.Paragraph >= 0 AndAlso menu.Paragraph < map.Blocks.Count Then paragraph = map.Blocks(menu.Paragraph).Paragraph
            If paragraph IsNot Nothing AndAlso menu.Line >= paragraph.LineCount Then paragraph = Nothing

            Dim plan As New EditMenuPlan()
            plan.UndoEnabled = canUndo
            plan.RedoEnabled = canRedo
            ' 図を編集（図のとき。M4-128）
            plan.DiagramVisible = block IsNot Nothing AndAlso block.Kind = EditBlockKind.Diagram
            plan.SourceVisible = block IsNot Nothing
            plan.DeleteVisible = block IsNot Nothing
            If block IsNot Nothing Then plan.DeleteText = map.Blocks(block.DeleteTarget).Name & DeleteTextSuffix
            ' 行の削除は本文の行だけ（見出しの行〔0〕では出さない）
            plan.DeleteRowVisible = inTable AndAlso menu.Row >= 1
            ' 段落の中の行の削除は 2 行以上の段落だけ（1 行の段落は「段落を削除」と同じ。02 §7.7）
            plan.DeleteLineVisible = Not inTable AndAlso paragraph IsNot Nothing AndAlso paragraph.LineCount >= 2
            ' リンク（ランの上で出す。リンクの中でない行の中のコードでは出さない。リンクの文字の上では「リンクを編集...」にして「リンクを外す」も出す。M4-231）
            Dim selection As PageEditSelection = menu.Selection
            Dim run As EditRun = If(map IsNot Nothing AndAlso selection.Run >= 0 AndAlso selection.Run < map.Runs.Count, map.Runs(selection.Run), Nothing)
            Dim inLink As Boolean = run IsNot Nothing AndAlso run.Link IsNot Nothing
            plan.LinkVisible = run IsNot Nothing AndAlso (inLink OrElse run.Kind <> EditRunKind.Code)
            plan.LinkText = If(inLink, EditLinkText, SetLinkText)
            plan.UnlinkVisible = inLink
            ' 足す項目（02 §7.7 の表、03 §2.3。M4-125）。段落は文書の直下のブロックの上・下に（入れ物なら名前に種類を付ける）、対象がなければ最後に
            Dim insert As InsertMenu = If(map Is Nothing, Nothing, InsertMenu.For(map, If(block Is Nothing, -1, block.Index)))
            ' Markdown を追加は、段落を追加と同じ所・同じ名前（M4-127）
            Dim around As Boolean = insert IsNot Nothing AndAlso (insert.Above OrElse insert.Below)
            Dim atEnd As Boolean = insert IsNot Nothing AndAlso insert.AtEnd
            plan.AddParagraphVisible = around
            plan.AddParagraphEndVisible = atEnd
            plan.AddMarkdownVisible = around
            plan.AddMarkdownEndVisible = atEnd
            If insert IsNot Nothing Then
                plan.HasInsert = True
                plan.InsertAboveVisible = insert.Above
                plan.InsertAboveText = insert.AboveText & "(&A)"
                plan.InsertBelowVisible = insert.Below
                plan.InsertBelowText = insert.BelowText & "(&B)"
            End If
            plan.AddItemVisible = insert IsNot Nothing AndAlso insert.Item >= 0
            ' 段落の中の行（見出し・表のセルの中では出さない）
            plan.AddLineVisible = Not inTable AndAlso paragraph IsNot Nothing
            ' 表の行（見出しの行では「下に」だけ。M4-126）
            plan.AddRowVisible = inTable AndAlso menu.Row >= 0
            plan.AddRowAboveVisible = menu.Row >= 1
            plan.AlignVisible = inTable AndAlso menu.Column >= 0
            ' 列を折り返さない（見出しのセルに印があれば、印を付けて出す。M4-227）
            plan.NoWrapVisible = inTable AndAlso menu.Column >= 0
            plan.NoWrapChecked = plan.NoWrapVisible AndAlso TableAlignment.NoWrapColumns(table).Contains(menu.Column)
            plan.NumericVisible = inTable
            plan.SaveEnabled = canSave
            Return plan
        End Function

        ''' <summary>
        ''' 区切り線を出すか（出す項目のない群は、区切り線も出さない。03 §2.3）。項目を上から並べた順に、区切り線か（isSeparator）と、出す項目か（available。
        ''' 区切り線では見ない）を渡す。返すのは、並びごとに「区切り線を出すか」（項目の所は available のまま）。区切り線は、前に出す項目があり、後ろにも出す項目が
        ''' あるときだけ出す（続く区切り線は、いちばん後ろの 1 本だけ）。
        ''' </summary>
        Public Shared Function SeparatorsAvailable(isSeparator As IList(Of Boolean), available As IList(Of Boolean)) As Boolean()
            If isSeparator Is Nothing Then Throw New ArgumentNullException(NameOf(isSeparator))
            If available Is Nothing Then Throw New ArgumentNullException(NameOf(available))
            If isSeparator.Count <> available.Count Then Throw New ArgumentException("項目の数が合いません。", NameOf(available))
            Dim result(isSeparator.Count - 1) As Boolean
            Dim pending As Integer = -1
            Dim seen As Boolean = False
            For i As Integer = 0 To isSeparator.Count - 1
                If isSeparator(i) Then
                    result(i) = False
                    If seen Then pending = i
                ElseIf available(i) Then
                    result(i) = True
                    If pending >= 0 Then
                        result(pending) = True
                        pending = -1
                    End If
                    seen = True
                End If
            Next
            Return result
        End Function

    End Class

End Namespace
