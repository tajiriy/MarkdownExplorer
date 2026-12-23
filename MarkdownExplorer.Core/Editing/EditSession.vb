Imports MarkdownExplorer.Core.Documents

Namespace Editing

    ''' <summary>ソースの 1 つの置き換え（始め・消した文字・入れた文字。元に戻すの 1 組。04 §7.4）。</summary>
    Public NotInheritable Class TextEdit

        Public Sub New(start As Integer, removed As String, inserted As String)
            If start < 0 Then Throw New ArgumentOutOfRangeException(NameOf(start))
            Me.Start = start
            Me.Removed = If(removed, "")
            Me.Inserted = If(inserted, "")
        End Sub

        Public ReadOnly Property Start As Integer
        Public ReadOnly Property Removed As String
        Public ReadOnly Property Inserted As String

        ''' <summary>逆の置き換え（元に戻すときに当てるもの）。</summary>
        Public Function Inverse() As TextEdit
            Return New TextEdit(Start, Inserted, Removed)
        End Function

    End Class

    ''' <summary>打った文字の書き戻しの結果（<see cref="EditSession.ApplyRunText"/>）。</summary>
    Public Enum RunEditOutcome
        ''' <summary>書き戻した。</summary>
        Applied
        ''' <summary>前と同じ文字か、ソースが変わらない（表示されない空白だけを打った）ので、何もしなかった。</summary>
        NoChange
        ''' <summary>書けない文字なので書き戻さなかった（ページのランを、今の文字に戻す。わけは <see cref="RunEditResult.Refusal"/>）。</summary>
        Rejected
        ''' <summary>目印・番号が今のものと合わない（描き直しの前の古いメッセージ。捨てる）。</summary>
        Stale
    End Enum

    ''' <summary><see cref="EditSession.ApplyRunText"/> の結果。</summary>
    Public NotInheritable Class RunEditResult

        Friend Sub New(outcome As RunEditOutcome, Optional refusal As String = Nothing, Optional text As String = Nothing)
            Me.Outcome = outcome
            Me.Refusal = refusal
            Me.Text = text
        End Sub

        Public ReadOnly Property Outcome As RunEditOutcome

        ''' <summary>書き戻さなかったわけ（<see cref="RunEditOutcome.Rejected"/> のとき）。</summary>
        Public ReadOnly Property Refusal As String

        ''' <summary>ランの今の見えている文字（<see cref="RunEditOutcome.Rejected"/> のとき。ページのランをこれに戻す）。</summary>
        Public ReadOnly Property Text As String

    End Class

    ''' <summary>元に戻す・やり直すの結果（<see cref="EditSession.Undo"/>・<see cref="EditSession.Redo"/>）。</summary>
    Public Enum HistoryOutcome
        ''' <summary>当てた（<see cref="EditSession.LastChange"/> が、当てた置き換え）。</summary>
        Applied
        ''' <summary>戻す・やり直すものがない。</summary>
        Empty
        ''' <summary>当てる所の中身が履歴と合わないので、当てずに履歴を捨てた（呼び出し側が知らせる）。</summary>
        Mismatch
    End Enum

    ''' <summary>
    ''' 簡易編集の状態（02 §7.7、04 §7.4。M4-50a）。編集中のソース・文字コード・中身の印・ブロックとランの対応と、元に戻す履歴（置き換えの組）を持つ。
    ''' UI スレッドからだけ使う（打った文字の書き戻しは文字列の置き換えとランの位置のずらしで、10MB の文書でも数 ms）。
    ''' </summary>
    Public NotInheritable Class EditSession

        ''' <summary>元に戻す履歴の上限（超えたら古いものから捨てる）。</summary>
        Public Const MaxHistory As Integer = 1000

        ''' <summary>ランの文字として受ける長さの上限（ページは信頼しない）。</summary>
        Public Const MaxRunText As Integer = 1024 * 1024

        Private _text As String
        Private _map As EditMap
        ''' <summary>元に戻す履歴（組の並びと、当てている位置・保存した位置。M4-290）。</summary>
        Private ReadOnly _history As New EditHistory(MaxHistory)
        ''' <summary>ソースを替えるたびに進める番号（確かめの変換の結果が古いかを見る）。</summary>
        Private _version As Integer

        ''' <summary>ファイルから読んだ中身で始める（履歴は空、未保存の変更はない）。</summary>
        Public Sub New(text As String, encoding As TextEncodingKind, stamp As FileStamp)
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            _text = text
            Me.Encoding = encoding
            Me.Stamp = stamp
        End Sub

        ''' <summary>今のソース（未保存の変更を含む）。</summary>
        Public ReadOnly Property Text As String
            Get
                Return _text
            End Get
        End Property

        ''' <summary>保存する文字コード（読んだときのもの）。</summary>
        Public ReadOnly Property Encoding As TextEncodingKind

        ''' <summary>読んだとき・最後に保存したときの中身の印（保存の前に比べる）。</summary>
        Public Property Stamp As FileStamp

        ''' <summary>今の対応（描き直している間は Nothing。そのときはランの書き戻しを受けない）。</summary>
        Public ReadOnly Property Map As EditMap
            Get
                Return _map
            End Get
        End Property

        ''' <summary>ソースを替えるたびに進む番号。</summary>
        Public ReadOnly Property Version As Integer
            Get
                Return _version
            End Get
        End Property

        ''' <summary>未保存の変更があるか。</summary>
        Public ReadOnly Property IsDirty As Boolean
            Get
                Return _history.IsDirty
            End Get
        End Property

        Public ReadOnly Property CanUndo As Boolean
            Get
                Return _history.CanUndo
            End Get
        End Property

        Public ReadOnly Property CanRedo As Boolean
            Get
                Return _history.CanRedo
            End Get
        End Property

        ''' <summary>最後に当てた置き換え（元に戻す・やり直す・ブロックの操作。描き直しの位置のずれに使う）。</summary>
        Public ReadOnly Property LastChange As TextEdit

        ''' <summary>描いた（確かめた）対応にする。</summary>
        Public Sub SetMap(map As EditMap)
            _map = map
            _needsCheck = False
        End Sub

        ''' <summary>対応を外す（描き直すまで、ランの書き戻しを受けない）。</summary>
        Public Sub ClearMap()
            _map = Nothing
            EndMerge()
        End Sub

        ''' <summary>続けて打った分をまとめるのをやめる（ランからフォーカスが外れた・ほかの操作をした）。</summary>
        Public Sub EndMerge()
            _history.EndMerge()
        End Sub

        ''' <summary>
        ''' ページが送ったランの今の文字（pageText）を書き戻す（04 §7.4）。ホストが持つランの見えている文字と比べ、前と後ろの同じ部分を除いた所だけを、
        ''' <see cref="InlineEscaper"/> で書いた文字に置き換える（前後の文字で記号になる文字が打っていない所にあれば、その文字まで書き直す）。group は
        ''' ページがランのフォーカスごとに付ける番号（同じランの同じ番号の書き戻しは、元に戻すの 1 組にまとめる）。
        ''' </summary>
        Public Function ApplyRunText(token As String, runIndex As Integer, pageText As String, group As Integer) As RunEditResult
            If _map Is Nothing OrElse Not String.Equals(token, _map.Token, StringComparison.Ordinal) OrElse runIndex < 0 OrElse runIndex >= _map.Runs.Count OrElse
                pageText Is Nothing Then Return New RunEditResult(RunEditOutcome.Stale)
            Dim run As EditRun = _map.Runs(runIndex)
            If pageText.Length > MaxRunText Then Return New RunEditResult(RunEditOutcome.Rejected, "文字が長すぎます。", run.Text)
            Dim old As String = run.Text
            If String.Equals(old, pageText, StringComparison.Ordinal) Then Return New RunEditResult(RunEditOutcome.NoChange)
            Dim prefix As Integer = 0
            While prefix < old.Length AndAlso prefix < pageText.Length AndAlso old(prefix) = pageText(prefix)
                prefix += 1
            End While
            Dim suffix As Integer = 0
            While suffix < old.Length - prefix AndAlso suffix < pageText.Length - prefix AndAlso old(old.Length - 1 - suffix) = pageText(pageText.Length - 1 - suffix)
                suffix += 1
            End While
            Dim regionStart As Integer = prefix
            Dim regionEnd As Integer = pageText.Length - suffix
            Dim written As EscapedText
            If run.Kind = EditRunKind.Code Then
                Dim refusal As String = InlineEscaper.CodeRefusal(pageText.Substring(regionStart, regionEnd - regionStart), run.InTable)
                If refusal IsNot Nothing Then Return New RunEditResult(RunEditOutcome.Rejected, refusal, old)
                Dim plain(pageText.Length - 1) As EscapeNeed
                written = InlineEscaper.Write(pageText, regionStart, regionEnd, plain, False, False)
            Else
                Dim afterRun As Integer = run.Start + run.Length
                Dim nextSource As Char? = If(afterRun < _text.Length, _text(afterRun), CType(Nothing, Char?))
                Dim needs As EscapeNeed() = InlineEscaper.Needs(pageText, run.InTable, run.InHeading, run.AtLineStart, run.AtLineEnd, nextSource)
                ' 打っていない所の、前後の文字で記号になる文字（\ が付いていないもの）まで、書き直す範囲を広げる
                For i As Integer = 0 To regionStart - 1
                    If needs(i) = EscapeNeed.Context AndAlso Width(run, i) = 1 Then
                        regionStart = i
                        Exit For
                    End If
                Next
                Dim shift As Integer = old.Length - pageText.Length
                For j As Integer = pageText.Length - 1 To regionEnd Step -1
                    If needs(j) = EscapeNeed.Context AndAlso Width(run, j + shift) = 1 Then
                        regionEnd = j + 1
                        Exit For
                    End If
                Next
                ' 表のセルの中身の終わりの改行と空白は書かない（打った所の前にある改行も、ランの終わりに残るなら書き直す範囲に含めて除く。セルの
                ' 終わりで Shift+Enter を押して打った文字を消したとき、前の改行を <br> のまま残さない。M4-229）。後ろに見えない印（<!-- nowrap --> など）
                ' だけがあるときは、終わりの改行だけを除く（印の前の空白は、ソースのまま残す。M4-232）
                If run.InTable AndAlso run.AtCellEnd AndAlso regionEnd = pageText.Length Then
                    While regionStart > 0 AndAlso If(run.AtContentEnd, Char.IsWhiteSpace(pageText(regionStart - 1)), pageText(regionStart - 1) = vbLf)
                        regionStart -= 1
                    End While
                End If
                ' 表のセルの文字のランの改行は <br> にする（M4-228）
                written = InlineEscaper.Write(pageText, regionStart, regionEnd, needs, run.AtContentStart, run.AtContentEnd, inTableCell:=run.InTable,
                                              trimEndBreaks:=run.InTable AndAlso run.AtCellEnd)
            End If
            Dim oldStart As Integer = regionStart
            Dim oldEnd As Integer = old.Length - (pageText.Length - regionEnd)
            Dim sourceStart As Integer = run.SourceIndex(oldStart)
            Dim sourceEnd As Integer = run.SourceIndex(oldEnd)
            Dim delta As Integer = written.Source.Length - (sourceEnd - sourceStart)
            ' ランの見えている文字と対応を作り直す
            Dim offsets As New List(Of Integer)(old.Length + written.Visible.Length + 1)
            For i As Integer = 0 To oldStart - 1
                offsets.Add(run.Offsets(i))
            Next
            Dim position As Integer = run.Offsets(oldStart)
            For Each width As Integer In written.Widths
                offsets.Add(position)
                position += width
            Next
            For i As Integer = oldEnd To old.Length
                offsets.Add(run.Offsets(i) + delta)
            Next
            Dim runBefore As String = _text.Substring(run.Start, run.Length)
            ' 先頭の | がない表の行の最初のセルを空にすると、残った | が行頭の | に読めて、2 列目が 1 列目に移る。行頭に | を足して列を保つ（B-ED-04）
            Dim pipe As String = ""
            ' （中身を空白だけにしたときも、書く文字は空になる。ランの全体が空になるかで決める）
            If run.InTable AndAlso written.Source.Length = 0 AndAlso oldStart = 0 AndAlso oldEnd = old.Length AndAlso run.AtContentStart AndAlso run.AtContentEnd AndAlso
                OnlyBlankBefore(sourceStart) Then pipe = "| "
            _text = _text.Substring(0, sourceStart) & pipe & written.Source & _text.Substring(sourceEnd)
            Dim runStart As Integer = run.Start
            ' 足した | はランの前に置く（ランの始めは | の後ろ）。ほかのランは、足した分もずらす
            run.Update(runStart + pipe.Length, run.Length + delta, old.Substring(0, oldStart) & written.Visible & old.Substring(oldEnd), offsets.ToArray())
            For Each other As EditRun In _map.Runs
                If other IsNot run AndAlso other.Start > runStart Then other.Shift(delta + pipe.Length)
            Next
            Dim runAfter As String = _text.Substring(runStart, run.Length + pipe.Length)
            ' 表示されない空白だけを打ったときなど、ソースが変わらなければ履歴に残さない（未保存にしない。ランの見えている文字はソースから作り直したもの
            ' なので、確かめの比べには響かない）
            If String.Equals(runBefore, runAfter, StringComparison.Ordinal) Then Return New RunEditResult(RunEditOutcome.NoChange)
            Record(New TextEdit(runStart, runBefore, runAfter), runIndex, group)
            _needsCheck = True
            Return New RunEditResult(RunEditOutcome.Applied)
        End Function

        ''' <summary>行頭の、空白・引用の印（<c>&gt;</c>）・リストの印（<c>-</c>・<c>*</c>・<c>+</c>・<c>数字.</c>・<c>数字)</c>。後ろに空白）だけの並び。</summary>
        Private Shared ReadOnly LinePrefixOnly As New System.Text.RegularExpressions.Regex("^(?:\s|>|[-*+](?=\s)|\d{1,9}[.)](?=\s))*$", System.Text.RegularExpressions.RegexOptions.CultureInvariant)

        ''' <summary>ソースの位置 position の前に、その行の中で空白・引用の印・リストの印だけがあるか（行の最初のセルか。B-ED-04）。</summary>
        Private Function OnlyBlankBefore(position As Integer) As Boolean
            Dim lineStart As Integer = position
            While lineStart > 0 AndAlso _text(lineStart - 1) <> vbLf AndAlso _text(lineStart - 1) <> vbCr
                lineStart -= 1
            End While
            Return LinePrefixOnly.IsMatch(_text.Substring(lineStart, position - lineStart))
        End Function

        ''' <summary>
        ''' ランを包む記号として消してよい文字だけか（強調・取り消し線・コードの区切りと、リンクの <c>[</c>・<c>](リンク先)</c>。改行は含まない）。リンクの後ろ側
        ''' （closing）は、記号の後ろに <c>]</c> で始まる 1 行のリンク先が続いてよい。
        ''' </summary>
        Private Shared Function IsMarkOnly(text As String, closing As Boolean) As Boolean
            Dim i As Integer = 0
            While i < text.Length AndAlso "*_~`[ !".IndexOf(text(i)) >= 0
                i += 1
            End While
            If i = text.Length Then Return True
            If Not closing OrElse text(i) <> "]"c Then Return False
            For j As Integer = i To text.Length - 1
                If text(j) = vbLf OrElse text(j) = vbCr Then Return False
            Next
            Return True
        End Function

        ''' <summary>ランの見えている文字 index の、ソースの文字数（\ を付けたものは 2）。</summary>
        Private Shared Function Width(run As EditRun, index As Integer) As Integer
            Return run.Offsets(index + 1) - run.Offsets(index)
        End Function

        ' ---- 文字の編集を終えたとき（M4-50b） ----

        ''' <summary>ランを書き戻してから、まだ変換し直して確かめていないか（文字の編集を終えたときに確かめる）。</summary>
        Public ReadOnly Property NeedsCheck As Boolean
            Get
                Return _needsCheck
            End Get
        End Property
        Private _needsCheck As Boolean

        ''' <summary>
        ''' 文字の編集を終えた（ページが、ランからフォーカスが外れたと知らせた。04 §7.4）。打った分のまとめを終え、ランが空になっていて、ランだけを包む
        ''' 強調・リンク・コードの記号があれば、その記号も消す（<c>**太字**</c> の中を消したら <c>****</c> を残さない。<c>****</c> だけの行は区切り線になるため）。
        ''' 記号を消したら True（対応を外すので、呼び出し側が描き直す）。消した記号は、そのランを打った組とまとめる（1 回の元に戻すで、記号と文字が戻る）。
        ''' </summary>
        Public Function FinishRun(token As String, runIndex As Integer) As Boolean
            Dim merging As Boolean = _history.IsMergingRun(runIndex)
            EndMerge()
            If _map Is Nothing OrElse Not String.Equals(token, _map.Token, StringComparison.Ordinal) OrElse runIndex < 0 OrElse runIndex >= _map.Runs.Count Then Return False
            Dim run As EditRun = _map.Runs(runIndex)
            If run.Text.Length > 0 OrElse run.Length > 0 OrElse run.RemoveBefore + run.RemoveAfter = 0 Then Return False
            Dim start As Integer = run.Start - run.RemoveBefore
            If start < 0 OrElse run.Start + run.RemoveAfter > _text.Length Then Return False
            Dim before As String = _text.Substring(start, run.RemoveBefore)
            Dim after As String = _text.Substring(run.Start, run.RemoveAfter)
            ' 消す範囲が記号だけでなければ（位置の計算が合わないとき）消さない。確かめの変換で、描き直すかを決める（B-ED-09）
            If Not IsMarkOnly(before, False) OrElse Not IsMarkOnly(after, True) Then Return False
            Dim edit As TextEdit = New TextEdit(start, before & after, "")
            Dim lastEntry As HistoryEntry = _history.Last
            Dim last As TextEdit = If(lastEntry IsNot Nothing, lastEntry.Edit, Nothing)
            _text = _text.Remove(start, edit.Removed.Length)
            If merging AndAlso last IsNot Nothing AndAlso last.Start = run.Start AndAlso last.Inserted.Length = 0 Then
                ' ランの文字を消した組とまとめる（描き直しの位置のずれも、まとめた置き換えで見る）
                edit = New TextEdit(start, before & last.Removed & after, "")
                _history.ReplaceLast(New HistoryEntry(edit, Nothing, Nothing))
            Else
                _history.Push(New HistoryEntry(edit, Nothing, Nothing))
            End If
            _version += 1
            _LastChange = edit
            _needsCheck = False
            ClearMap()
            Return True
        End Function

        ''' <summary>
        ''' 確かめを始める（UI スレッドの外で <see cref="EditRendering.Check"/> に渡す中身と目印と番号）。対応がないときは Nothing。
        ''' </summary>
        Public Function BeginCheck() As CheckRequest
            If _map Is Nothing Then Return Nothing
            Return New CheckRequest(_text, _map.Token, _version)
        End Function

        ''' <summary>
        ''' 確かめを終える。確かめの間にソースが替わっていれば <see cref="CheckOutcome.Stale"/>（結果を捨て、終えたときにもう一度確かめる）。形が同じなら、
        ''' 新しい対応に替えて <see cref="CheckOutcome.Same"/>（目印は同じ）。違えば対応を外して <see cref="CheckOutcome.Different"/>（呼び出し側が今の
        ''' ソースから描き直し、<see cref="SetMap"/> する）。
        ''' </summary>
        Public Function CompleteCheck(request As CheckRequest, map As EditMap) As CheckOutcome
            If request Is Nothing Then Throw New ArgumentNullException(NameOf(request))
            If _map Is Nothing OrElse request.Version <> _version OrElse Not String.Equals(request.Token, _map.Token, StringComparison.Ordinal) Then Return CheckOutcome.Stale
            _needsCheck = False
            If map IsNot Nothing AndAlso _map.SameShape(map) Then
                _map = map
                Return CheckOutcome.Same
            End If
            ' 描き直すまで、古い対応へのランの書き戻しを受けない（描き直しは今のソースから作る）
            ClearMap()
            Return CheckOutcome.Different
        End Function

        ' ---- ブロックの操作（M4-51。02 §7.7 の右クリックメニュー） ----

        ''' <summary>目印が今のもので、ブロックの番号が範囲の中か。</summary>
        Private Function ValidBlock(token As String, blockIndex As Integer) As Boolean
            Return _map IsNot Nothing AndAlso String.Equals(token, _map.Token, StringComparison.Ordinal) AndAlso blockIndex >= 0 AndAlso blockIndex < _map.Blocks.Count
        End Function

        ''' <summary>置き換えがあれば当てる（当てたら True。呼び出し側が描き直す）。</summary>
        Private Function ApplyIfAny(edit As TextEdit) As Boolean
            If edit Is Nothing Then Return False
            Apply(edit)
            Return True
        End Function

        ''' <summary>ブロックのソースの行（ソースの編集の入力欄に出す）。目印・番号が合わなければ Nothing。</summary>
        Public Function BlockSource(token As String, blockIndex As Integer) As String
            If Not ValidBlock(token, blockIndex) Then Return Nothing
            Return BlockRemoval.SourceOf(_text, _map.Blocks(blockIndex))
        End Function

        ''' <summary>ブロックを削除する（削除の対象は外側へたどる。<see cref="BlockRemoval.Delete"/>）。</summary>
        Public Function DeleteBlock(token As String, blockIndex As Integer) As Boolean
            If Not ValidBlock(token, blockIndex) Then Return False
            Return ApplyIfAny(BlockRemoval.Delete(_text, _map, blockIndex))
        End Function

        ''' <summary>ソースの編集を確定する（空なら削除。変わらなければ何もしない）。</summary>
        Public Function ReplaceBlockSource(token As String, blockIndex As Integer, edited As String) As Boolean
            If Not ValidBlock(token, blockIndex) OrElse edited Is Nothing Then Return False
            Return ApplyIfAny(BlockRemoval.ReplaceSource(_text, _map, blockIndex, edited))
        End Function

        ''' <summary>表の列（0 から）の寄せを替える。</summary>
        Public Function SetColumnAlignment(token As String, tableIndex As Integer, column As Integer, alignment As ColumnAlignment) As Boolean
            If Not ValidBlock(token, tableIndex) Then Return False
            Return ApplyIfAny(TableAlignment.SetAlignment(_text, _map.Blocks(tableIndex), column, alignment))
        End Function

        ''' <summary>
        ''' 表の列（0 から）を折り返さない印を付ける・外す（<see cref="TableAlignment.SetNoWrap"/>。02 §7.7。M4-227）。目印・番号が合わない・すでにその
        ''' 状態なら何もしない。
        ''' </summary>
        Public Function SetColumnNoWrap(token As String, tableIndex As Integer, column As Integer, noWrap As Boolean) As EditAttempt
            If Not ValidBlock(token, tableIndex) Then Return EditAttempt.None
            Return ApplyAttempt(TableAlignment.SetNoWrap(_text, _map.Blocks(tableIndex), column, noWrap))
        End Function

        ' ---- リンク（M4-230。02 §7.7 の「リンクを設定する」） ----

        ''' <summary>
        ''' リンクのダイアログを出すか（<see cref="LinkEditing.Target"/>。runIndex が -1 ならランの外）。目印が合わなければ Nothing（呼び出し側が、描き直した
        ''' わけを出す）。
        ''' </summary>
        Public Function LinkTargetOf(token As String, runIndex As Integer, start As Integer, [end] As Integer, selecting As Boolean) As EditLinkTarget
            If _map Is Nothing OrElse Not String.Equals(token, _map.Token, StringComparison.Ordinal) Then Return Nothing
            Return LinkEditing.Target(_map, runIndex, start, [end], selecting)
        End Function

        ''' <summary>
        ''' リンクを設定する（ダイアログの OK）。ランがリンクの中ならリンク先を替え（空なら外す）、そうでなければ、ランの見えている位置 start〜end の文字を
        ''' リンクにする（空なら何もしない）。目印・番号が合わなければ何もしない。
        ''' </summary>
        Public Function SetLink(token As String, runIndex As Integer, start As Integer, [end] As Integer, url As String) As EditAttempt
            Dim run As EditRun = RunOf(token, runIndex)
            If run Is Nothing Then Return EditAttempt.None
            If run.Link IsNot Nothing Then Return ApplyAttempt(LinkEditing.Change(_text, run, url))
            Return ApplyAttempt(LinkEditing.Wrap(_text, run, start, [end], url))
        End Function

        ''' <summary>ランを含むリンクを外して、文字だけを残す。目印・番号が合わなければ何もしない。</summary>
        Public Function RemoveLink(token As String, runIndex As Integer) As EditAttempt
            Dim run As EditRun = RunOf(token, runIndex)
            If run Is Nothing Then Return EditAttempt.None
            Return ApplyAttempt(LinkEditing.Unwrap(_text, run))
        End Function

        ''' <summary>目印が今のもので、ランの番号が範囲の中なら、そのラン。</summary>
        Private Function RunOf(token As String, runIndex As Integer) As EditRun
            If _map Is Nothing OrElse Not String.Equals(token, _map.Token, StringComparison.Ordinal) OrElse runIndex < 0 OrElse runIndex >= _map.Runs.Count Then Return Nothing
            Return _map.Runs(runIndex)
        End Function

        ''' <summary>表の数値の列をすべて右寄せにする（数値の列がなければ False）。</summary>
        Public Function RightAlignNumericColumns(token As String, tableIndex As Integer) As Boolean
            If Not ValidBlock(token, tableIndex) Then Return False
            Return ApplyIfAny(TableAlignment.RightAlignNumericColumns(_text, _map.Blocks(tableIndex)))
        End Function

        ''' <summary>表の本文の行（0 から。見出しの行は含めない）を削除する。</summary>
        Public Function DeleteTableRow(token As String, tableIndex As Integer, bodyIndex As Integer) As Boolean
            If Not ValidBlock(token, tableIndex) Then Return False
            Return ApplyIfAny(TableAlignment.DeleteRow(_text, _map.Blocks(tableIndex), bodyIndex))
        End Function

        ' ---- 足す（M4-118。02 §7.7 の「段落・行・項目を足す」） ----

        ''' <summary>目印が今のもので、ブロックの番号が範囲の中か（-1 は文書の最後）。</summary>
        Private Function ValidPlace(token As String, blockIndex As Integer) As Boolean
            Return _map IsNot Nothing AndAlso String.Equals(token, _map.Token, StringComparison.Ordinal) AndAlso blockIndex >= -1 AndAlso blockIndex < _map.Blocks.Count
        End Function

        ''' <summary>結果に置き換えがあれば当てる（呼び出し側は、置き換えがあれば描き直し、わけがあれば知らせる）。</summary>
        Private Function ApplyAttempt(attempt As EditAttempt) As EditAttempt
            If attempt.Edit IsNot Nothing Then Apply(attempt.Edit)
            Return attempt
        End Function

        ''' <summary>
        ''' 段落を足す（<see cref="BlockInsertion.Paragraphs"/>。blockIndex は対象のブロック、-1 は文書の最後）。目印・番号が合わなければ何もしない。
        ''' </summary>
        Public Function InsertParagraphs(token As String, blockIndex As Integer, below As Boolean, texts As IEnumerable(Of String)) As EditAttempt
            If Not ValidPlace(token, blockIndex) OrElse texts Is Nothing Then Return EditAttempt.None
            Return ApplyAttempt(BlockInsertion.Paragraphs(_text, _map, blockIndex, below, texts))
        End Function

        ''' <summary>書いた Markdown を足す（<see cref="BlockInsertion.Markdown"/>）。目印・番号が合わなければ何もしない。</summary>
        Public Function InsertMarkdown(token As String, blockIndex As Integer, below As Boolean, source As String) As EditAttempt
            If Not ValidPlace(token, blockIndex) OrElse source Is Nothing Then Return EditAttempt.None
            Return ApplyAttempt(BlockInsertion.Markdown(_text, _map, blockIndex, below, source))
        End Function

        ''' <summary>
        ''' リストの項目を足す（<see cref="BlockInsertion.ListItems"/>。M4-119。blockIndex は対象のブロック）。目印・番号が合わなければ何もしない。
        ''' </summary>
        Public Function InsertListItems(token As String, blockIndex As Integer, below As Boolean, texts As IEnumerable(Of String)) As EditAttempt
            If Not ValidPlace(token, blockIndex) OrElse blockIndex < 0 OrElse texts Is Nothing Then Return EditAttempt.None
            Return ApplyAttempt(BlockInsertion.ListItems(_text, _map, blockIndex, below, texts))
        End Function

        ''' <summary>
        ''' 表の行を足す（<see cref="BlockInsertion.TableRows"/>。M4-119。row は見出しが 0、本文の行が 1 から）。目印・番号が合わなければ何もしない。
        ''' </summary>
        Public Function InsertTableRows(token As String, tableIndex As Integer, row As Integer, below As Boolean, rows As IEnumerable(Of String())) As EditAttempt
            If Not ValidPlace(token, tableIndex) OrElse tableIndex < 0 OrElse rows Is Nothing Then Return EditAttempt.None
            Return ApplyAttempt(BlockInsertion.TableRows(_text, _map, tableIndex, row, below, rows))
        End Function

        ''' <summary>
        ''' 段落の中の行を消す（<see cref="ParagraphLines.Delete"/>。M4-121。line は 0 から）。目印・番号が合わなければ何もしない。行の番号と列で求めるので、
        ''' ランに打った後（確かめの前）でも、今のソースの位置で消す。
        ''' </summary>
        Public Function DeleteParagraphLine(token As String, blockIndex As Integer, line As Integer) As EditAttempt
            If Not ValidPlace(token, blockIndex) OrElse blockIndex < 0 Then Return EditAttempt.None
            Return ApplyAttempt(ParagraphLines.Delete(_text, _map, blockIndex, line))
        End Function

        ''' <summary>段落の中の行の上・下に、行を足す（<see cref="ParagraphLines.Insert"/>。M4-121）。目印・番号が合わなければ何もしない。</summary>
        Public Function InsertParagraphLines(token As String, blockIndex As Integer, line As Integer, below As Boolean, texts As IEnumerable(Of String)) As EditAttempt
            If Not ValidPlace(token, blockIndex) OrElse blockIndex < 0 OrElse texts Is Nothing Then Return EditAttempt.None
            Return ApplyAttempt(ParagraphLines.Insert(_text, _map, blockIndex, line, below, texts))
        End Function

        ''' <summary>
        ''' 図の中身（<see cref="Editing.DiagramSource.Read"/>。M4-122）。目印・番号が合わない・図を扱えない（閉じていない・行頭の印がそろわない）ときは
        ''' Nothing。
        ''' </summary>
        Public Function DiagramSource(token As String, blockIndex As Integer) As String
            If Not ValidPlace(token, blockIndex) OrElse blockIndex < 0 Then Return Nothing
            Return Global.MarkdownExplorer.Core.Editing.DiagramSource.Read(_text, _map, blockIndex)
        End Function

        ''' <summary>
        ''' 図の中身を content にする（<see cref="Editing.DiagramSource.Replace"/>。空なら図を削除する。M4-122）。変えたら True（呼び出し側が描き直す）。
        ''' 目印・番号が合わない・図を扱えない・変わらないときは何もせず False。
        ''' </summary>
        Public Function ReplaceDiagramSource(token As String, blockIndex As Integer, content As String) As Boolean
            If Not ValidPlace(token, blockIndex) OrElse blockIndex < 0 OrElse content Is Nothing Then Return False
            Dim edit As TextEdit = Global.MarkdownExplorer.Core.Editing.DiagramSource.Replace(_text, _map, blockIndex, content)
            If edit Is Nothing Then Return False
            Apply(edit)
            Return True
        End Function

        ''' <summary>履歴に足す（まとめ方は <see cref="EditHistory.Record"/>）。</summary>
        Private Sub Record(edit As TextEdit, runIndex As Integer, group As Integer)
            _version += 1
            _history.Record(edit, runIndex, group)
        End Sub

        ''' <summary>
        ''' ブロックの操作（削除・ソースの編集・表の操作）の置き換えを当てる（M4-51）。当てたら対応を外す（呼び出し側が描き直す）。edit の消す文字が、今の
        ''' ソースのその位置の文字と違うときは例外。行のずれは、当てる前と後のソースで求めて組と一緒に持つ（保存した中身の行に直すときに、ソースを作り直さずに
        ''' 済むように）。
        ''' </summary>
        Public Sub Apply(edit As TextEdit)
            If edit Is Nothing Then Throw New ArgumentNullException(NameOf(edit))
            If Not Matches(edit.Start, edit.Removed) Then Throw New ArgumentException("消す文字が、今のソースと合いません。", NameOf(edit))
            EndMerge()
            Dim forward As LineShift = Nothing
            Dim backward As LineShift = Nothing
            If HasBreak(edit.Removed) OrElse HasBreak(edit.Inserted) Then forward = LineShift.For(_text, edit)
            Replace(edit)
            If forward IsNot Nothing Then backward = LineShift.For(_text, edit.Inverse())
            _history.Push(New HistoryEntry(edit, forward, backward))
            _version += 1
            _LastChange = edit
            ClearMap()
        End Sub

        Private Shared Function HasBreak(text As String) As Boolean
            Return text.IndexOf(vbLf) >= 0 OrElse text.IndexOf(vbCr) >= 0
        End Function

        ''' <summary>元に戻す。当てたら対応を外す（呼び出し側が描き直す）。</summary>
        Public Function Undo() As HistoryOutcome
            EndMerge()
            If Not _history.CanUndo Then Return HistoryOutcome.Empty
            Dim edit As TextEdit = _history.Last.Edit
            If Not Matches(edit.Start, edit.Inserted) Then
                _history.Clear()
                Return HistoryOutcome.Mismatch
            End If
            Dim inverse As TextEdit = edit.Inverse()
            Replace(inverse)
            _history.StepBack()
            _version += 1
            _LastChange = inverse
            ClearMap()
            Return HistoryOutcome.Applied
        End Function

        ''' <summary>やり直す。当てたら対応を外す（呼び出し側が描き直す）。</summary>
        Public Function Redo() As HistoryOutcome
            EndMerge()
            If Not _history.CanRedo Then Return HistoryOutcome.Empty
            Dim edit As TextEdit = _history.Next.Edit
            If Not Matches(edit.Start, edit.Removed) Then
                _history.Clear()
                Return HistoryOutcome.Mismatch
            End If
            Replace(edit)
            _history.StepForward()
            _version += 1
            _LastChange = edit
            ClearMap()
            Return HistoryOutcome.Applied
        End Function

        ''' <summary>ソースの start の位置の文字が text か。</summary>
        Private Function Matches(start As Integer, text As String) As Boolean
            Return start >= 0 AndAlso start + text.Length <= _text.Length AndAlso String.CompareOrdinal(_text, start, text, 0, text.Length) = 0
        End Function

        Private Sub Replace(edit As TextEdit)
            _text = _text.Substring(0, edit.Start) & edit.Inserted & _text.Substring(edit.Start + edit.Removed.Length)
        End Sub

        ''' <summary>
        ''' 保存を始める: 書く中身と、その時点の履歴の最後の組を返す（未保存の基準点は、書く中身を取った時点。04 §7.4）。書き終えたら
        ''' <see cref="CompleteSave"/> を呼ぶ。
        ''' </summary>
        Public Function BeginSave() As SavePoint
            EndMerge()
            Return New SavePoint(_text, _history.Last, _history.Dropped)
        End Function

        ''' <summary>
        ''' 保存を終える。書けたら、保存を始めたときの組の位置を保存した位置にし、中身の印を替える（書けなかったら何もしない）。保存の間に、元に戻してから
        ''' 打ち直した・上限を超えて古い組を捨てたなどで、その組が履歴にないときは、保存した中身へはたどれない（保存するまで未保存のまま）。位置の番号では
        ''' なく組そのもので探すのは、保存の間の打鍵で番号の指す組が替わるため。
        ''' </summary>
        Public Sub CompleteSave(point As SavePoint, saved As Boolean, stamp As FileStamp)
            If point Is Nothing Then Throw New ArgumentNullException(NameOf(point))
            If Not saved Then Return
            Me.Stamp = stamp
            _history.MarkSaved(point.Last, point.Dropped)
        End Sub

        ''' <summary>
        ''' 今のソースの行（1 から）を、保存した（読んだ）中身の行に直す（外部エディタを保存せずに開くとき。04 §7.4）。保存した位置へ履歴をたどり、組ごとに
        ''' 持っている行のずれを当てる（置き換えた範囲の中の行は、範囲の始めを含む行にする。打った文字の組は改行を含まないので、行はずれない）。保存した
        ''' 位置へたどれないときは、そのままの行を返す。
        ''' </summary>
        Public Function SavedLineOf(line As Integer) As Integer
            Return _history.SavedLineOf(line)
        End Function

    End Class

    ''' <summary>保存を始めたときの中身と、履歴の最後の組（<see cref="EditSession.BeginSave"/>）。</summary>
    Public NotInheritable Class SavePoint

        Friend Sub New(text As String, last As HistoryEntry, dropped As Integer)
            Me.Text = text
            Me.Last = last
            Me.Dropped = dropped
        End Sub

        ''' <summary>書く中身。</summary>
        Public ReadOnly Property Text As String

        ''' <summary>保存を始めたときの履歴の最後の組（なければ Nothing）。</summary>
        Friend ReadOnly Property Last As HistoryEntry

        ''' <summary>保存を始めたときまでに捨てた組の数（履歴が空のときの保存位置を確かめる）。</summary>
        Friend ReadOnly Property Dropped As Integer

    End Class


    ''' <summary>確かめの変換に渡すもの（<see cref="EditSession.BeginCheck"/>）。</summary>
    Public NotInheritable Class CheckRequest

        Friend Sub New(text As String, token As String, version As Integer)
            Me.Text = text
            Me.Token = token
            Me.Version = version
        End Sub

        ''' <summary>変換し直すソース。</summary>
        Public ReadOnly Property Text As String

        ''' <summary>今の目印（同じ形なら、この目印の対応にする）。</summary>
        Public ReadOnly Property Token As String

        Friend ReadOnly Property Version As Integer

    End Class

    ''' <summary>確かめの結果（<see cref="EditSession.CompleteCheck"/>）。</summary>
    Public Enum CheckOutcome
        ''' <summary>確かめの間にソースが替わった（結果を捨てる）。</summary>
        Stale
        ''' <summary>形が同じ（新しい対応に替えた。描き直さない）。</summary>
        Same
        ''' <summary>形が違う（描き直す）。</summary>
        Different
    End Enum

End Namespace
