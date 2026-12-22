Imports MarkdownExplorer.Core.Editing
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Namespace Documents

    ''' <summary>
    ''' 簡易編集のページとホストの間のメッセージ（02 §7.7、04 §7.4。M4-52・M4-53）。ホストからは <c>editsource</c>（ソースの編集の入力欄を出す）・
    ''' <c>editrevert</c>（ランを指定の文字に戻す）・<c>editsync</c>（打った分を送り切ったかを確かめる）・<c>editcaret</c>（ページ内検索の今の一致にカーソルを
    ''' 置く）・<c>editinsert</c>（足す入力欄を出す）・<c>editdiagram</c>（図の編集を出す）・<c>editmenuclose</c>（右クリックメニューを閉じた）を送り、
    ''' 本文の <c>render</c> に目印（<c>edit</c>）と行のずれ（<c>lineShift</c>）を足す（<see cref="PageMessages.Render"/>）。ページからは
    ''' <c>editrun</c>・<c>editstate</c>・<c>editmenu</c>・<c>editsourcecommit</c>・<c>editinsertcommit</c>・<c>editdiagramcommit</c>・
    ''' <c>editdiagramopen</c>・<c>editsynced</c>・<c>editdenied</c>・<c>editlink</c>（Ctrl+K。M4-231）・<c>editmenudismiss</c>・<c>editmenukey</c>
    ''' （右クリックメニューを閉じる・キーを回す。M4-239）が届く（足す・図の編集は M4-123）。ページは信頼しないので、読むときは形・番号・長さを
    ''' 確かめ、目印が今のものかは受け取った側（<see cref="EditSession"/>）が確かめる。
    ''' </summary>
    Public NotInheritable Class PageEditMessages

        Private Sub New()
        End Sub

        ''' <summary>ソースの編集の入力欄の文字の長さの上限（編集できる文書の大きさと同じ）。</summary>
        Public Const MaxSourceText As Integer = CInt(EditableFile.MaxBytes)

        ''' <summary>足す入力欄の 1 つの入力欄（表はセル）の文字の長さの上限（M4-123）。</summary>
        Public Const MaxInsertText As Integer = 1024 * 1024

        ''' <summary>足す入力欄の入力欄（表は行。1 行のセルも）の数の上限（M4-123）。</summary>
        Public Const MaxInsertInputs As Integer = 1000

        ''' <summary>足す入力欄の、文字の長さの合計の上限（ソースの編集と同じ。M4-123）。</summary>
        Public Const MaxInsertTotal As Integer = MaxSourceText

        ''' <summary>目印の長さの上限（ページは信頼しない）。</summary>
        Private Const MaxToken As Integer = 64

        ''' <summary>ソースの編集の入力欄を出す（block はブロックの番号、text はブロックのソースの行）。</summary>
        Public Shared Function EditSource(token As String, block As Integer, text As String) As String
            If String.IsNullOrEmpty(token) Then Throw New ArgumentException("目印が空です。", NameOf(token))
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            Return Serialize(New JObject From {{"type", "editsource"}, {"token", token}, {"block", block}, {"text", text}})
        End Function

        ''' <summary>
        ''' Markdown を追加の空の入力欄を出す（<c>editsource</c> に <c>insert</c>〔上か下か〕を付けたもの。block は足す所のブロック〔文書の直下のブロック。
        ''' 文書の最後は -1〕。M4-123）。確定は、同じ <c>insert</c> を付けた <c>editsourcecommit</c> で届く。
        ''' </summary>
        Public Shared Function EditInsertSource(token As String, block As Integer, below As Boolean) As String
            If String.IsNullOrEmpty(token) Then Throw New ArgumentException("目印が空です。", NameOf(token))
            If block < -1 Then Throw New ArgumentOutOfRangeException(NameOf(block), "ブロックの番号は -1 以上です。")
            Return Serialize(New JObject From {{"type", "editsource"}, {"token", token}, {"block", block}, {"text", ""},
                                               {"insert", New JObject From {{"below", below}}}})
        End Function

        ''' <summary>段落・項目・段落の行・表の行を足す入力欄を出す（<c>editinsert</c>。M4-123）。</summary>
        Public Shared Function EditInsert(request As PageEditInsert) As String
            If request Is Nothing Then Throw New ArgumentNullException(NameOf(request))
            Dim message As New JObject From {{"type", "editinsert"}, {"token", request.Token}, {"id", request.Id}, {"kind", KindName(request.Kind)},
                                             {"block", request.Block}, {"below", request.Below}}
            Select Case request.Kind
                Case PageInsertKind.Item
                    message("task") = request.Task
                Case PageInsertKind.Line
                    message("line") = request.Line
                Case PageInsertKind.Row
                    message("row") = request.Row
                    message("columns") = request.Aligns.Count
                    message("aligns") = New JArray(request.Aligns.Select(Function(align) AlignName(align)).ToArray())
            End Select
            Return Serialize(message)
        End Function

        ''' <summary>図の編集を出す（<c>editdiagram</c>。block は図のブロック、text は図の中身。M4-123）。</summary>
        Public Shared Function EditDiagram(token As String, block As Integer, text As String) As String
            If String.IsNullOrEmpty(token) Then Throw New ArgumentException("目印が空です。", NameOf(token))
            If block < 0 Then Throw New ArgumentOutOfRangeException(NameOf(block), "ブロックの番号は 0 以上です。")
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            Return Serialize(New JObject From {{"type", "editdiagram"}, {"token", token}, {"block", block}, {"text", text}})
        End Function

        ''' <summary>
        ''' 右クリックメニューを閉じた（<c>editmenuclose</c>。id はページが付けたメニューの番号。ページは、今のメニューの番号のときだけ行の強調を消し、
        ''' メニューを出している間を終える。M4-123・M4-239）。
        ''' </summary>
        Public Shared Function EditMenuClose(id As Integer) As String
            If id < 1 Then Throw New ArgumentOutOfRangeException(NameOf(id), "番号は 1 以上です。")
            Return Serialize(New JObject From {{"type", "editmenuclose"}, {"id", id}})
        End Function

        ''' <summary>
        ''' 右クリックメニューを出している間に、メニューへ回すキー（Windows の仮想キーの番号）か: ↑↓←→・Home・End・Enter・Esc と、項目の下線の英字（A〜Z）。
        ''' 本文の WebView2 のキーはメニューに届かないので、ページ・ホストがこれらをメニューへ回し、ほかのキーではメニューを閉じる（02 §7.7、04 §7.4。M4-239）。
        ''' </summary>
        Public Shared Function IsMenuKey(virtualKey As Integer) As Boolean
            Select Case virtualKey
                Case &HD, &H1B, &H23, &H24, &H25, &H26, &H27, &H28
                    ' Enter・Esc・End・Home・←↑→↓
                    Return True
                Case &H41 To &H5A
                    ' A〜Z
                    Return True
                Case Else
                    Return False
            End Select
        End Function

        ''' <summary>ランを text に戻す（書けない文字を打ったとき。カーソルは終わりへ）。</summary>
        Public Shared Function EditRevert(token As String, run As Integer, text As String) As String
            If String.IsNullOrEmpty(token) Then Throw New ArgumentException("目印が空です。", NameOf(token))
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            Return Serialize(New JObject From {{"type", "editrevert"}, {"token", token}, {"run", run}, {"text", text}})
        End Function

        ''' <summary>打った分を送り切ったかを確かめる（ページは、ソースの編集の入力欄を出していれば確定してから、同じ番号の <c>editsynced</c> を返す）。</summary>
        Public Shared Function EditSync(id As Integer) As String
            If id < 1 Then Throw New ArgumentOutOfRangeException(NameOf(id), "番号は 1 以上です。")
            Return Serialize(New JObject From {{"type", "editsync"}, {"id", id}})
        End Function

        ''' <summary>ページ内検索の今の一致がランの中なら、そこに文字のカーソルを置く（検索のバーを閉じたとき。02 §7.7）。</summary>
        Public Shared Function EditCaret() As String
            Return Serialize(New JObject From {{"type", "editcaret"}})
        End Function

        ''' <summary>本文のメッセージに足す、行のずれ（<see cref="PageMessages.Render"/>）。</summary>
        Friend Shared Function ShiftObject(shift As LineShift) As JObject
            Return New JObject From {{"first", shift.First}, {"last", shift.Last}, {"target", shift.Target}, {"delta", shift.Delta}}
        End Function

        ''' <summary>ページが送ったランの今の文字（<c>editrun</c>）を読む。形が崩れている・文字が長すぎるときは Nothing。</summary>
        Public Shared Function ReadRun(json As String) As PageEditRun
            Dim result As PageEditRun = Nothing
            TryReadRun(json, result)
            Return result
        End Function

        ''' <summary>
        ''' <see cref="ReadRun"/> と同じに読み、結果の種類を返す（記録に、上限を超えた分と形の崩れを分けて書くため。M4-285 のレビュー）。
        ''' 種類が <c>editrun</c> でないときは <see cref="RunReadResult.NotRun"/>。
        ''' </summary>
        Public Shared Function TryReadRun(json As String, ByRef run As PageEditRun) As RunReadResult
            run = Nothing
            Dim message As JObject = Parse(json, "editrun")
            If message Is Nothing Then Return RunReadResult.NotRun
            Dim textValue As JValue = TryCast(message("text"), JValue)
            If textValue IsNot Nothing AndAlso textValue.Type = JTokenType.String AndAlso CStr(textValue.Value).Length > EditSession.MaxRunText Then Return RunReadResult.TooLong
            Dim token As String = Text(message, "token", MaxToken)
            Dim runIndex As Integer? = Index(message, "run")
            Dim value As String = Text(message, "text", EditSession.MaxRunText)
            Dim group As Integer? = Index(message, "group")
            If token Is Nothing OrElse Not runIndex.HasValue OrElse value Is Nothing OrElse Not group.HasValue Then Return RunReadResult.Malformed
            run = New PageEditRun(token, runIndex.Value, value, group.Value)
            Return RunReadResult.Read
        End Function

        ''' <summary>
        ''' ページが送った、文字を直しているか（<c>editstate</c>）を読む。<c>kind</c> は <c>run</c>（ランを直している。<c>run</c>・<c>group</c> がある）・
        ''' <c>source</c>（ソースの編集の入力欄を出している）・<c>none</c>（どちらでもない。直し終えたランがあれば <c>run</c> がある）。
        ''' </summary>
        Public Shared Function ReadState(json As String) As PageEditState
            Dim message As JObject = Parse(json, "editstate")
            If message Is Nothing Then Return Nothing
            Dim kind As String = Text(message, "kind", 16)
            Dim token As String = Text(message, "token", MaxToken)
            If kind Is Nothing OrElse token Is Nothing Then Return Nothing
            Dim state As PageEditStateKind
            Select Case kind
                Case "run"
                    state = PageEditStateKind.Run
                Case "source"
                    state = PageEditStateKind.Source
                Case "none"
                    state = PageEditStateKind.None
                Case Else
                    Return Nothing
            End Select
            Dim run As Integer? = Index(message, "run")
            Dim group As Integer? = Index(message, "group")
            If state = PageEditStateKind.Run AndAlso (Not run.HasValue OrElse Not group.HasValue) Then Return Nothing
            Return New PageEditState(state, token, If(run, -1), If(group, -1))
        End Function

        ''' <summary>
        ''' ページが送った右クリック（<c>editmenu</c>）を読む。ブロック・表・行・列・段落・段落の行は、なければ -1。位置は CSS の px（ページの左上から）。
        ''' 形が崩れている・メニューの番号（<c>id</c>。1 以上。M4-239）がないときは Nothing。
        ''' </summary>
        Public Shared Function ReadMenu(json As String) As PageEditMenu
            Dim message As JObject = Parse(json, "editmenu")
            If message Is Nothing Then Return Nothing
            Dim token As String = Text(message, "token", MaxToken)
            Dim id As Integer? = Index(message, "id")
            If token Is Nothing OrElse Not id.HasValue OrElse id.Value < 1 Then Return Nothing
            Dim keyboard As Boolean? = Flag(message, "keyboard")
            Dim x As Double? = Number(message, "x")
            Dim y As Double? = Number(message, "y")
            If Not keyboard.HasValue OrElse Not x.HasValue OrElse Not y.HasValue Then Return Nothing
            ' 段落の行は、段落と行の両方があるときだけ
            Dim paragraph As Integer = OptionalIndex(message, "paragraph")
            Dim line As Integer = OptionalIndex(message, "line")
            If paragraph < 0 OrElse line < 0 Then
                paragraph = -1
                line = -1
            End If
            Return New PageEditMenu(token, id.Value, OptionalIndex(message, "block"), OptionalIndex(message, "table"), OptionalIndex(message, "row"),
                                    OptionalIndex(message, "column"), paragraph, line, keyboard.Value, x.Value, y.Value, ReadSelection(message))
        End Function

        ''' <summary>
        ''' ページが送った、右クリックメニューを閉じる頼み（<c>editmenudismiss</c>。メニューを出している間の本文のクリック・ホイール・メニューのキーでないキー。
        ''' M4-239）のメニューの番号を読む（1 以上の整数だけ。ほかは Nothing）。
        ''' </summary>
        Public Shared Function ReadMenuDismiss(json As String) As Integer?
            Dim message As JObject = Parse(json, "editmenudismiss")
            If message Is Nothing Then Return Nothing
            Dim id As Integer? = Index(message, "id")
            If Not id.HasValue OrElse id.Value < 1 Then Return Nothing
            Return id
        End Function

        ''' <summary>
        ''' ページが送った、右クリックメニューへ回すキー（<c>editmenukey</c>。メニューの番号と、キーの番号〔<c>key</c>。Windows の仮想キー〕。M4-239）を読む。
        ''' 形が崩れている・メニューへ回すキー（<see cref="IsMenuKey"/>）でないときは Nothing。
        ''' </summary>
        Public Shared Function ReadMenuKey(json As String) As PageEditMenuKey
            Dim message As JObject = Parse(json, "editmenukey")
            If message Is Nothing Then Return Nothing
            Dim id As Integer? = Index(message, "id")
            Dim key As Integer? = Index(message, "key")
            If Not id.HasValue OrElse id.Value < 1 OrElse Not key.HasValue OrElse Not IsMenuKey(key.Value) Then Return Nothing
            Return New PageEditMenuKey(id.Value, key.Value)
        End Function

        ''' <summary>
        ''' ページが送った Ctrl+K（<c>editlink</c>。目印と、カーソル・選んだ範囲のあるラン。M4-231）を読む。形が崩れているときは Nothing。
        ''' </summary>
        Public Shared Function ReadLink(json As String) As PageEditLink
            Dim message As JObject = Parse(json, "editlink")
            If message Is Nothing Then Return Nothing
            Dim token As String = Text(message, "token", MaxToken)
            If token Is Nothing Then Return Nothing
            Return New PageEditLink(token, ReadSelection(message))
        End Function

        ''' <summary>
        ''' カーソル・選んだ範囲のあるラン（<c>run</c>・<c>start</c>・<c>end</c>。ランの見えている文字の中の位置）と、ランの外で選んでいるか
        ''' （<c>selecting</c>）。ランと位置がそろわなければ、ランの外とする（M4-231）。
        ''' </summary>
        Private Shared Function ReadSelection(message As JObject) As PageEditSelection
            Dim run As Integer? = Index(message, "run")
            Dim start As Integer? = Index(message, "start")
            Dim [end] As Integer? = Index(message, "end")
            Dim selecting As Boolean = If(Flag(message, "selecting"), False)
            If Not run.HasValue OrElse Not start.HasValue OrElse Not [end].HasValue Then Return New PageEditSelection(-1, 0, 0, selecting)
            Return New PageEditSelection(run.Value, start.Value, [end].Value, selecting)
        End Function

        ''' <summary>
        ''' ページが送ったソースの編集の確定（<c>editsourcecommit</c>）を読む。<c>insert</c>（上か下か）があれば Markdown を追加の確定で、ブロックは -1
        ''' （文書の最後）でもよい（M4-123）。形が崩れている・文字が長すぎるときは Nothing。
        ''' </summary>
        Public Shared Function ReadSourceCommit(json As String) As PageEditSource
            Dim message As JObject = Parse(json, "editsourcecommit")
            If message Is Nothing Then Return Nothing
            Dim token As String = Text(message, "token", MaxToken)
            Dim value As String = Text(message, "text", MaxSourceText)
            If token Is Nothing OrElse value Is Nothing Then Return Nothing
            Dim insert As JToken = message("insert")
            If insert Is Nothing Then
                Dim block As Integer? = Index(message, "block")
                If Not block.HasValue Then Return Nothing
                Return New PageEditSource(token, block.Value, value, False, False)
            End If
            Dim options As JObject = TryCast(insert, JObject)
            If options Is Nothing Then Return Nothing
            Dim below As Boolean? = Flag(options, "below")
            Dim target As Integer? = Place(message, "block")
            If Not below.HasValue OrElse Not target.HasValue Then Return Nothing
            Return New PageEditSource(token, target.Value, value, True, below.Value)
        End Function

        ''' <summary>
        ''' ページが送った足す入力欄の確定（<c>editinsertcommit</c>。目印・番号・種類・ブロック、表の行は <c>rows</c>〔行ごとのセルの文字の並び〕、
        ''' ほかは <c>texts</c>〔入力欄ごとの文字〕）を読む。形が崩れている・上限（1 つの文字 <see cref="MaxInsertText"/>・合計
        ''' <see cref="MaxInsertTotal"/>・入力欄〔行〕と 1 行のセルの数 <see cref="MaxInsertInputs"/>）を超えるときは Nothing（M4-123）。
        ''' </summary>
        Public Shared Function ReadInsertCommit(json As String) As PageEditInsertCommit
            Dim message As JObject = Parse(json, "editinsertcommit")
            If message Is Nothing Then Return Nothing
            Dim token As String = Text(message, "token", MaxToken)
            Dim id As Integer? = Index(message, "id")
            Dim kind As PageInsertKind? = KindOf(Text(message, "kind", 16))
            Dim block As Integer? = Place(message, "block")
            If token Is Nothing OrElse Not id.HasValue OrElse id.Value < 1 OrElse Not kind.HasValue OrElse Not block.HasValue Then Return Nothing
            ' 文書の最後（-1）に足すのは段落だけ
            If block.Value < 0 AndAlso kind.Value <> PageInsertKind.Paragraph Then Return Nothing
            Dim total As Long = 0
            If kind.Value = PageInsertKind.Row Then
                Dim list As JArray = TryCast(message("rows"), JArray)
                If list Is Nothing OrElse list.Count > MaxInsertInputs Then Return Nothing
                Dim rows As New List(Of String())()
                For Each item As JToken In list
                    Dim cells As List(Of String) = Texts(item, total)
                    If cells Is Nothing Then Return Nothing
                    rows.Add(cells.ToArray())
                Next
                Return New PageEditInsertCommit(token, id.Value, kind.Value, block.Value, Array.Empty(Of String)(), rows)
            End If
            Dim values As List(Of String) = Texts(message("texts"), total)
            If values Is Nothing Then Return Nothing
            Return New PageEditInsertCommit(token, id.Value, kind.Value, block.Value, values, Array.Empty(Of String())())
        End Function

        ''' <summary>ページが送った図の編集の確定（<c>editdiagramcommit</c>。目印・ブロック・中身）を読む。形が崩れている・長すぎるときは Nothing（M4-123）。</summary>
        Public Shared Function ReadDiagramCommit(json As String) As PageEditDiagram
            Dim message As JObject = Parse(json, "editdiagramcommit")
            If message Is Nothing Then Return Nothing
            Dim token As String = Text(message, "token", MaxToken)
            Dim block As Integer? = Index(message, "block")
            Dim value As String = Text(message, "text", MaxSourceText)
            If token Is Nothing OrElse Not block.HasValue OrElse value Is Nothing Then Return Nothing
            Return New PageEditDiagram(token, block.Value, value)
        End Function

        ''' <summary>
        ''' ページが送った図の編集の頼み（<c>editdiagramopen</c>。図のダブルクリック。目印・ブロック）を読む。中身は持たない（<see cref="PageEditDiagram.Text"/>
        ''' は Nothing）。形が崩れているときは Nothing（M4-123）。
        ''' </summary>
        Public Shared Function ReadDiagramOpen(json As String) As PageEditDiagram
            Dim message As JObject = Parse(json, "editdiagramopen")
            If message Is Nothing Then Return Nothing
            Dim token As String = Text(message, "token", MaxToken)
            Dim block As Integer? = Index(message, "block")
            If token Is Nothing OrElse Not block.HasValue Then Return Nothing
            Return New PageEditDiagram(token, block.Value, Nothing)
        End Function

        ''' <summary>ページが返した <c>editsynced</c> の番号を読む（1 以上の整数だけ。ほかは Nothing）。</summary>
        Public Shared Function ReadSynced(json As String) As Integer?
            Dim message As JObject = Parse(json, "editsynced")
            If message Is Nothing Then Return Nothing
            Dim id As Integer? = Index(message, "id")
            If Not id.HasValue OrElse id.Value < 1 Then Return Nothing
            Return id
        End Function

        ''' <summary>種類が kind の JSON のオブジェクト（違う・崩れているときは Nothing）。</summary>
        Private Shared Function Parse(json As String, kind As String) As JObject
            If PageMessages.KindOf(json) <> kind Then Return Nothing
            Return PageMessages.ParseObject(json)
        End Function

        ''' <summary>文字列の項目（ない・文字列でない・maxLength より長いときは Nothing）。</summary>
        Private Shared Function Text(message As JObject, name As String, maxLength As Integer) As String
            Dim value As JValue = TryCast(message(name), JValue)
            If value Is Nothing OrElse value.Type <> JTokenType.String Then Return Nothing
            Dim result As String = CStr(value.Value)
            If result.Length > maxLength Then Return Nothing
            Return result
        End Function

        ''' <summary>0 以上の整数の項目（ない・整数でない・負・大きすぎるときは Nothing）。</summary>
        Private Shared Function Index(message As JObject, name As String) As Integer?
            Dim value As JValue = TryCast(message(name), JValue)
            If value Is Nothing OrElse Not TypeOf value.Value Is Long Then Return Nothing
            Dim number As Long = DirectCast(value.Value, Long)
            If number < 0 OrElse number > Integer.MaxValue Then Return Nothing
            Return CInt(number)
        End Function

        ''' <summary>番号の項目（ないときは -1。0 以上の整数でなければ -1）。</summary>
        Private Shared Function OptionalIndex(message As JObject, name As String) As Integer
            Return If(Index(message, name), -1)
        End Function

        ''' <summary>足す所のブロックの番号の項目（-1〔文書の最後〕以上の整数。ない・整数でない・-1 より小さい・大きすぎるときは Nothing）。</summary>
        Private Shared Function Place(message As JObject, name As String) As Integer?
            Dim value As JValue = TryCast(message(name), JValue)
            If value Is Nothing OrElse Not TypeOf value.Value Is Long Then Return Nothing
            Dim number As Long = DirectCast(value.Value, Long)
            If number < -1 OrElse number > Integer.MaxValue Then Return Nothing
            Return CInt(number)
        End Function

        ''' <summary>真偽の項目（ない・真偽でないときは Nothing）。</summary>
        Private Shared Function Flag(message As JObject, name As String) As Boolean?
            Dim value As JValue = TryCast(message(name), JValue)
            If value Is Nothing OrElse value.Type <> JTokenType.Boolean Then Return Nothing
            Return CBool(value.Value)
        End Function

        ''' <summary>
        ''' 文字列の配列（足す入力欄の文字・表の 1 行のセル）。配列でない・文字列でない要素がある・<see cref="MaxInsertInputs"/> より多い・1 つが
        ''' <see cref="MaxInsertText"/> より長い・total に足した合計が <see cref="MaxInsertTotal"/> を超えるときは Nothing。
        ''' </summary>
        Private Shared Function Texts(token As JToken, ByRef total As Long) As List(Of String)
            Dim list As JArray = TryCast(token, JArray)
            If list Is Nothing OrElse list.Count > MaxInsertInputs Then Return Nothing
            Dim result As New List(Of String)()
            For Each item As JToken In list
                Dim value As JValue = TryCast(item, JValue)
                If value Is Nothing OrElse value.Type <> JTokenType.String Then Return Nothing
                Dim text As String = CStr(value.Value)
                If text.Length > MaxInsertText Then Return Nothing
                total += text.Length
                If total > MaxInsertTotal Then Return Nothing
                result.Add(text)
            Next
            Return result
        End Function

        ''' <summary>足す入力欄の種類の名前（メッセージの <c>kind</c>）。</summary>
        Private Shared Function KindName(kind As PageInsertKind) As String
            Select Case kind
                Case PageInsertKind.Paragraph : Return "paragraph"
                Case PageInsertKind.Item : Return "item"
                Case PageInsertKind.Line : Return "line"
                Case PageInsertKind.Row : Return "row"
                Case Else : Throw New ArgumentOutOfRangeException(NameOf(kind))
            End Select
        End Function

        ''' <summary>メッセージの <c>kind</c> の足す入力欄の種類（知らない名前・Nothing なら Nothing）。</summary>
        Private Shared Function KindOf(name As String) As PageInsertKind?
            Select Case name
                Case "paragraph" : Return PageInsertKind.Paragraph
                Case "item" : Return PageInsertKind.Item
                Case "line" : Return PageInsertKind.Line
                Case "row" : Return PageInsertKind.Row
                Case Else : Return Nothing
            End Select
        End Function

        ''' <summary>列の寄せの名前（ページが <c>text-align</c> に使う。指定なしは空）。</summary>
        Private Shared Function AlignName(align As ColumnAlignment) As String
            Select Case align
                Case ColumnAlignment.Left : Return "left"
                Case ColumnAlignment.Center : Return "center"
                Case ColumnAlignment.Right : Return "right"
                Case Else : Return ""
            End Select
        End Function

        ''' <summary>有限の数の項目（ない・数でない・有限でないときは Nothing）。</summary>
        Private Shared Function Number(message As JObject, name As String) As Double?
            Dim value As JValue = TryCast(message(name), JValue)
            If value Is Nothing Then Return Nothing
            Dim result As Double
            If TypeOf value.Value Is Double Then
                result = DirectCast(value.Value, Double)
            ElseIf TypeOf value.Value Is Long Then
                result = DirectCast(value.Value, Long)
            Else
                Return Nothing
            End If
            If Double.IsNaN(result) OrElse Double.IsInfinity(result) Then Return Nothing
            Return result
        End Function

        Private Shared Function Serialize(message As JObject) As String
            Return message.ToString(Formatting.None)
        End Function

    End Class

    ''' <summary><see cref="PageEditMessages.TryReadRun"/> の結果。</summary>
    Public Enum RunReadResult
        ''' <summary>読めた。</summary>
        Read
        ''' <summary>種類が <c>editrun</c> ではない（形の崩れた JSON も含む）。</summary>
        NotRun
        ''' <summary>文字が <see cref="EditSession.MaxRunText"/> を超えている。</summary>
        TooLong
        ''' <summary>形が崩れている（目印・番号・文字が正しくない）。</summary>
        Malformed
    End Enum

    ''' <summary>ページが送ったランの今の文字（<see cref="PageEditMessages.ReadRun"/>）。</summary>
    Public NotInheritable Class PageEditRun

        Friend Sub New(token As String, run As Integer, text As String, group As Integer)
            Me.Token = token
            Me.Run = run
            Me.Text = text
            Me.Group = group
        End Sub

        Public ReadOnly Property Token As String
        Public ReadOnly Property Run As Integer
        Public ReadOnly Property Text As String

        ''' <summary>ランのフォーカスごとの番号（同じ番号の続けての打鍵を、元に戻すの 1 組にまとめる）。</summary>
        Public ReadOnly Property Group As Integer

    End Class

    ''' <summary>ページで直しているもの（<see cref="PageEditState"/>）。</summary>
    Public Enum PageEditStateKind
        ''' <summary>どちらも直していない。</summary>
        None
        ''' <summary>ランを直している。</summary>
        Run
        ''' <summary>ソースの編集の入力欄を出している。</summary>
        Source
    End Enum

    ''' <summary>ページで文字を直しているか（<see cref="PageEditMessages.ReadState"/>）。</summary>
    Public NotInheritable Class PageEditState

        Friend Sub New(kind As PageEditStateKind, token As String, run As Integer, group As Integer)
            Me.Kind = kind
            Me.Token = token
            Me.Run = run
            Me.Group = group
        End Sub

        Public ReadOnly Property Kind As PageEditStateKind
        Public ReadOnly Property Token As String

        ''' <summary>直している（None なら、直し終えた）ランの番号（なければ -1）。</summary>
        Public ReadOnly Property Run As Integer

        ''' <summary>ランのフォーカスごとの番号（なければ -1）。</summary>
        Public ReadOnly Property Group As Integer

    End Class

    ''' <summary>ページが送った右クリック（<see cref="PageEditMessages.ReadMenu"/>）。</summary>
    Public NotInheritable Class PageEditMenu

        Friend Sub New(token As String, id As Integer, block As Integer, table As Integer, row As Integer, column As Integer, paragraph As Integer, line As Integer,
                       keyboard As Boolean, x As Double, y As Double, selection As PageEditSelection)
            Me.Selection = selection
            Me.Token = token
            Me.Id = id
            Me.Block = block
            Me.Table = table
            Me.Row = row
            Me.Column = column
            Me.Paragraph = paragraph
            Me.Line = line
            Me.Keyboard = keyboard
            Me.X = x
            Me.Y = y
        End Sub

        Public ReadOnly Property Token As String

        ''' <summary>
        ''' メニューの番号（ページが右クリックごとに 1 から数える。閉じたこと〔<c>editmenuclose</c>〕・閉じる頼み〔<c>editmenudismiss</c>〕・キー
        ''' 〔<c>editmenukey</c>〕を、どのメニューのものか合わせる。M4-239）。
        ''' </summary>
        Public ReadOnly Property Id As Integer

        ''' <summary>対象のブロック（いちばん内側の、目印の合う data-block。なければ -1）。</summary>
        Public ReadOnly Property Block As Integer

        ''' <summary>表の中なら表のブロック（なければ -1）。</summary>
        Public ReadOnly Property Table As Integer

        ''' <summary>表の中の行（見出しの行が 0。表の外は -1）。</summary>
        Public ReadOnly Property Row As Integer

        ''' <summary>表の中の列（0 から。表の外は -1）。</summary>
        Public ReadOnly Property Column As Integer

        ''' <summary>段落の中なら段落のブロック（ページが data-break の目印から求めたもの。なければ -1。M4-123）。</summary>
        Public ReadOnly Property Paragraph As Integer

        ''' <summary>段落の中の行（0 から。段落の外は -1。M4-123）。</summary>
        Public ReadOnly Property Line As Integer

        ''' <summary>キー（Shift+F10・アプリケーションキー）で出した。</summary>
        Public ReadOnly Property Keyboard As Boolean

        ''' <summary>
        ''' メニューを出す位置（本文の WebView2 の左上からの物理的な px。ページが CSS の px に devicePixelRatio を掛けたもの。キーなら文字のカーソルの位置。
        ''' マウスのときは、ホストはカーソルの位置に出す）。
        ''' </summary>
        Public ReadOnly Property X As Double
        Public ReadOnly Property Y As Double

        ''' <summary>ランの上（キーではカーソルのあるラン）ならランと選んだ範囲、ランの外なら選んでいるか（リンクの項目に使う。M4-231）。</summary>
        Public ReadOnly Property Selection As PageEditSelection

    End Class

    ''' <summary>ページが送った、右クリックメニューへ回すキー（<see cref="PageEditMessages.ReadMenuKey"/>。M4-239）。</summary>
    Public NotInheritable Class PageEditMenuKey

        Friend Sub New(id As Integer, key As Integer)
            Me.Id = id
            Me.Key = key
        End Sub

        ''' <summary>メニューの番号（<see cref="PageEditMenu.Id"/>）。</summary>
        Public ReadOnly Property Id As Integer

        ''' <summary>キー（Windows の仮想キーの番号。<see cref="PageEditMessages.IsMenuKey"/> のもの）。</summary>
        Public ReadOnly Property Key As Integer

    End Class

    ''' <summary>カーソル・選んだ範囲のあるラン（<c>editmenu</c>・<c>editlink</c>。M4-231）。</summary>
    Public NotInheritable Class PageEditSelection

        Friend Sub New(run As Integer, start As Integer, [end] As Integer, selecting As Boolean)
            Me.Run = run
            Me.Start = start
            Me.End = [end]
            Me.Selecting = selecting
        End Sub

        ''' <summary>ランの番号（範囲の両端が 1 つのランの中になければ -1）。</summary>
        Public ReadOnly Property Run As Integer

        ''' <summary>選んだ範囲の始め（ランの見えている文字の中の位置。表のセルの中の改行は 1 文字）。</summary>
        Public ReadOnly Property Start As Integer

        ''' <summary>選んだ範囲の終わり（カーソルだけなら <see cref="Start"/> と同じ）。</summary>
        Public ReadOnly Property [End] As Integer

        ''' <summary>ランの外で文字を選んでいるか（<see cref="Run"/> が -1 のときだけ意味がある）。</summary>
        Public ReadOnly Property Selecting As Boolean

    End Class

    ''' <summary>ページが送った Ctrl+K（<see cref="PageEditMessages.ReadLink"/>。M4-231）。</summary>
    Public NotInheritable Class PageEditLink

        Friend Sub New(token As String, selection As PageEditSelection)
            Me.Token = token
            Me.Selection = selection
        End Sub

        Public ReadOnly Property Token As String
        Public ReadOnly Property Selection As PageEditSelection

    End Class

    ''' <summary>ページが送ったソースの編集の確定（<see cref="PageEditMessages.ReadSourceCommit"/>）。</summary>
    Public NotInheritable Class PageEditSource

        Friend Sub New(token As String, block As Integer, text As String, insert As Boolean, below As Boolean)
            Me.Token = token
            Me.Block = block
            Me.Text = text
            Me.Insert = insert
            Me.Below = below
        End Sub

        Public ReadOnly Property Token As String

        ''' <summary>ソースを直したブロック（Markdown を追加なら足す所のブロック。文書の最後は -1）。</summary>
        Public ReadOnly Property Block As Integer

        Public ReadOnly Property Text As String

        ''' <summary>Markdown を追加の確定か（M4-123）。</summary>
        Public ReadOnly Property Insert As Boolean

        ''' <summary>Markdown を追加で、ブロックの下に足すか（上なら False）。</summary>
        Public ReadOnly Property Below As Boolean

    End Class

    ''' <summary>足す入力欄の種類（02 §7.7 の「段落・行・項目を足す」。M4-123）。</summary>
    Public Enum PageInsertKind
        ''' <summary>段落（ブロックの上・下。文書の最後にも）。</summary>
        Paragraph
        ''' <summary>リストの項目。</summary>
        Item
        ''' <summary>段落の中の行。</summary>
        Line
        ''' <summary>表の行。</summary>
        Row
    End Enum

    ''' <summary>
    ''' ホストが出す足す入力欄（<see cref="PageEditMessages.EditInsert"/>。M4-123）。ホストは出した入力欄を覚えておき、確定（<see cref="PageEditInsertCommit"/>）
    ''' が、これと目印・番号・種類・ブロックの合うものだけを受ける（<see cref="Matches"/>）。
    ''' </summary>
    Public NotInheritable Class PageEditInsert

        Private Sub New(token As String, id As Integer, kind As PageInsertKind, block As Integer, below As Boolean, line As Integer, row As Integer,
                        aligns As IReadOnlyList(Of ColumnAlignment), task As Boolean)
            If String.IsNullOrEmpty(token) Then Throw New ArgumentException("目印が空です。", NameOf(token))
            If id < 1 Then Throw New ArgumentOutOfRangeException(NameOf(id), "番号は 1 以上です。")
            Me.Token = token
            Me.Id = id
            Me.Kind = kind
            Me.Block = block
            Me.Below = below
            Me.Line = line
            Me.Row = row
            Me.Aligns = aligns
            Me.Task = task
        End Sub

        ''' <summary>段落を足す入力欄（block は文書の直下のブロック。文書の最後は -1）。</summary>
        Public Shared Function ForParagraph(token As String, id As Integer, block As Integer, below As Boolean) As PageEditInsert
            If block < -1 Then Throw New ArgumentOutOfRangeException(NameOf(block), "ブロックの番号は -1 以上です。")
            Return New PageEditInsert(token, id, PageInsertKind.Paragraph, block, below, -1, -1, Array.Empty(Of ColumnAlignment)(), False)
        End Function

        ''' <summary>リストの項目を足す入力欄（block は項目のブロック。task はチェックボックスの項目か）。</summary>
        Public Shared Function ForItem(token As String, id As Integer, block As Integer, below As Boolean, task As Boolean) As PageEditInsert
            If block < 0 Then Throw New ArgumentOutOfRangeException(NameOf(block), "ブロックの番号は 0 以上です。")
            Return New PageEditInsert(token, id, PageInsertKind.Item, block, below, -1, -1, Array.Empty(Of ColumnAlignment)(), task)
        End Function

        ''' <summary>段落の中の行を足す入力欄（block は段落のブロック、line は行〔0 から〕）。</summary>
        Public Shared Function ForLine(token As String, id As Integer, block As Integer, line As Integer, below As Boolean) As PageEditInsert
            If block < 0 Then Throw New ArgumentOutOfRangeException(NameOf(block), "ブロックの番号は 0 以上です。")
            If line < 0 Then Throw New ArgumentOutOfRangeException(NameOf(line), "行は 0 以上です。")
            Return New PageEditInsert(token, id, PageInsertKind.Line, block, below, line, -1, Array.Empty(Of ColumnAlignment)(), False)
        End Function

        ''' <summary>表の行を足す入力欄（table は表のブロック、row は DOM の行〔見出しの行が 0〕、aligns は列ごとの寄せ）。</summary>
        Public Shared Function ForRow(token As String, id As Integer, table As Integer, row As Integer, below As Boolean, aligns As IEnumerable(Of ColumnAlignment)) As PageEditInsert
            If table < 0 Then Throw New ArgumentOutOfRangeException(NameOf(table), "ブロックの番号は 0 以上です。")
            If row < 0 Then Throw New ArgumentOutOfRangeException(NameOf(row), "行は 0 以上です。")
            If aligns Is Nothing Then Throw New ArgumentNullException(NameOf(aligns))
            Dim columns As ColumnAlignment() = aligns.ToArray()
            If columns.Length = 0 Then Throw New ArgumentException("列がありません。", NameOf(aligns))
            Return New PageEditInsert(token, id, PageInsertKind.Row, table, below, -1, row, columns, False)
        End Function

        Public ReadOnly Property Token As String

        ''' <summary>入力欄ごとの番号（1 以上）。</summary>
        Public ReadOnly Property Id As Integer

        Public ReadOnly Property Kind As PageInsertKind

        ''' <summary>足す所のブロック（段落は文書の直下のブロックで、文書の最後は -1。項目は項目、段落の行は段落、表の行は表）。</summary>
        Public ReadOnly Property Block As Integer

        ''' <summary>下に足すか（上なら False）。</summary>
        Public ReadOnly Property Below As Boolean

        ''' <summary>段落の中の行（段落の行のときだけ。ほかは -1）。</summary>
        Public ReadOnly Property Line As Integer

        ''' <summary>表の DOM の行（表の行のときだけ。見出しの行が 0。ほかは -1）。</summary>
        Public ReadOnly Property Row As Integer

        ''' <summary>表の列ごとの寄せ（表の行のときだけ。ほかは空）。</summary>
        Public ReadOnly Property Aligns As IReadOnlyList(Of ColumnAlignment)

        ''' <summary>チェックボックスの項目か（項目のときだけ）。</summary>
        Public ReadOnly Property Task As Boolean

        ''' <summary>確定が、この入力欄のもの（目印・番号・種類・ブロックが合う）か。</summary>
        Public Function Matches(commit As PageEditInsertCommit) As Boolean
            Return commit IsNot Nothing AndAlso String.Equals(commit.Token, Token, StringComparison.Ordinal) AndAlso commit.Id = Id AndAlso
                commit.Kind = Kind AndAlso commit.Block = Block
        End Function

    End Class

    ''' <summary>ページが送った足す入力欄の確定（<see cref="PageEditMessages.ReadInsertCommit"/>。M4-123）。</summary>
    Public NotInheritable Class PageEditInsertCommit

        Friend Sub New(token As String, id As Integer, kind As PageInsertKind, block As Integer, texts As IReadOnlyList(Of String), rows As IReadOnlyList(Of String()))
            Me.Token = token
            Me.Id = id
            Me.Kind = kind
            Me.Block = block
            Me.Texts = texts
            Me.Rows = rows
        End Sub

        Public ReadOnly Property Token As String
        Public ReadOnly Property Id As Integer
        Public ReadOnly Property Kind As PageInsertKind
        Public ReadOnly Property Block As Integer

        ''' <summary>入力欄ごとの文字（表の行のときは空）。</summary>
        Public ReadOnly Property Texts As IReadOnlyList(Of String)

        ''' <summary>行ごとのセルの文字（表の行のときだけ。ほかは空）。</summary>
        Public ReadOnly Property Rows As IReadOnlyList(Of String())

    End Class

    ''' <summary>ページが送った図の編集の確定・頼み（<see cref="PageEditMessages.ReadDiagramCommit"/>・<see cref="PageEditMessages.ReadDiagramOpen"/>。M4-123）。</summary>
    Public NotInheritable Class PageEditDiagram

        Friend Sub New(token As String, block As Integer, text As String)
            Me.Token = token
            Me.Block = block
            Me.Text = text
        End Sub

        Public ReadOnly Property Token As String

        ''' <summary>図のブロック。</summary>
        Public ReadOnly Property Block As Integer

        ''' <summary>確定した図の中身（頼み〔editdiagramopen〕では Nothing）。</summary>
        Public ReadOnly Property Text As String

    End Class

End Namespace
