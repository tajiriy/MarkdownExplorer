Imports MarkdownExplorer.Core.Editing
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Namespace Documents

    ''' <summary>
    ''' 簡易編集のページとホストの間のメッセージ（02 §7.7、04 §7.4。M4-52・M4-53）。ホストからは <c>editsource</c>（ソースの編集の入力欄を出す）・
    ''' <c>editrevert</c>（ランを指定の文字に戻す）・<c>editsync</c>（打った分を送り切ったかを確かめる）・<c>editcaret</c>（ページ内検索の今の一致にカーソルを
    ''' 置く）を送り、本文の <c>render</c> に目印（<c>edit</c>）と行のずれ（<c>lineShift</c>）を足す（<see cref="PageMessages.Render"/>）。ページからは
    ''' <c>editrun</c>・<c>editstate</c>・<c>editmenu</c>・<c>editsourcecommit</c>・<c>editsynced</c>・<c>editdenied</c> が届く。ページは信頼しないので、
    ''' 読むときは形・番号・長さを確かめ、目印が今のものかは受け取った側（<see cref="EditSession"/>）が確かめる。
    ''' </summary>
    Public NotInheritable Class PageEditMessages

        Private Sub New()
        End Sub

        ''' <summary>ソースの編集の入力欄の文字の長さの上限（編集できる文書の大きさと同じ）。</summary>
        Public Const MaxSourceText As Integer = CInt(EditableFile.MaxBytes)

        ''' <summary>目印の長さの上限（ページは信頼しない）。</summary>
        Private Const MaxToken As Integer = 64

        ''' <summary>ソースの編集の入力欄を出す（block はブロックの番号、text はブロックのソースの行）。</summary>
        Public Shared Function EditSource(token As String, block As Integer, text As String) As String
            If String.IsNullOrEmpty(token) Then Throw New ArgumentException("目印が空です。", NameOf(token))
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            Return Serialize(New JObject From {{"type", "editsource"}, {"token", token}, {"block", block}, {"text", text}})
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
            Dim message As JObject = Parse(json, "editrun")
            If message Is Nothing Then Return Nothing
            Dim token As String = Text(message, "token", MaxToken)
            Dim run As Integer? = Index(message, "run")
            Dim value As String = Text(message, "text", EditSession.MaxRunText)
            Dim group As Integer? = Index(message, "group")
            If token Is Nothing OrElse Not run.HasValue OrElse value Is Nothing OrElse Not group.HasValue Then Return Nothing
            Return New PageEditRun(token, run.Value, value, group.Value)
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
        ''' ページが送った右クリック（<c>editmenu</c>）を読む。ブロック・表・行・列は、なければ -1。位置は CSS の px（ページの左上から）。形が崩れているときは Nothing。
        ''' </summary>
        Public Shared Function ReadMenu(json As String) As PageEditMenu
            Dim message As JObject = Parse(json, "editmenu")
            If message Is Nothing Then Return Nothing
            Dim token As String = Text(message, "token", MaxToken)
            If token Is Nothing Then Return Nothing
            Dim keyboard As JValue = TryCast(message("keyboard"), JValue)
            Dim x As Double? = Number(message, "x")
            Dim y As Double? = Number(message, "y")
            If keyboard Is Nothing OrElse keyboard.Type <> JTokenType.Boolean OrElse Not x.HasValue OrElse Not y.HasValue Then Return Nothing
            Return New PageEditMenu(token, OptionalIndex(message, "block"), OptionalIndex(message, "table"), OptionalIndex(message, "row"),
                                    OptionalIndex(message, "column"), CBool(keyboard.Value), x.Value, y.Value)
        End Function

        ''' <summary>ページが送ったソースの編集の確定（<c>editsourcecommit</c>）を読む。形が崩れている・文字が長すぎるときは Nothing。</summary>
        Public Shared Function ReadSourceCommit(json As String) As PageEditSource
            Dim message As JObject = Parse(json, "editsourcecommit")
            If message Is Nothing Then Return Nothing
            Dim token As String = Text(message, "token", MaxToken)
            Dim block As Integer? = Index(message, "block")
            Dim value As String = Text(message, "text", MaxSourceText)
            If token Is Nothing OrElse Not block.HasValue OrElse value Is Nothing Then Return Nothing
            Return New PageEditSource(token, block.Value, value)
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
            Return DirectCast(JToken.Parse(json), JObject)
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

        Friend Sub New(token As String, block As Integer, table As Integer, row As Integer, column As Integer, keyboard As Boolean, x As Double, y As Double)
            Me.Token = token
            Me.Block = block
            Me.Table = table
            Me.Row = row
            Me.Column = column
            Me.Keyboard = keyboard
            Me.X = x
            Me.Y = y
        End Sub

        Public ReadOnly Property Token As String

        ''' <summary>対象のブロック（いちばん内側の、目印の合う data-block。なければ -1）。</summary>
        Public ReadOnly Property Block As Integer

        ''' <summary>表の中なら表のブロック（なければ -1）。</summary>
        Public ReadOnly Property Table As Integer

        ''' <summary>表の中の行（見出しの行が 0。表の外は -1）。</summary>
        Public ReadOnly Property Row As Integer

        ''' <summary>表の中の列（0 から。表の外は -1）。</summary>
        Public ReadOnly Property Column As Integer

        ''' <summary>キー（Shift+F10・アプリケーションキー）で出した。</summary>
        Public ReadOnly Property Keyboard As Boolean

        ''' <summary>
        ''' メニューを出す位置（本文の WebView2 の左上からの物理的な px。ページが CSS の px に devicePixelRatio を掛けたもの。キーなら文字のカーソルの位置。
        ''' マウスのときは、ホストはカーソルの位置に出す）。
        ''' </summary>
        Public ReadOnly Property X As Double
        Public ReadOnly Property Y As Double

    End Class

    ''' <summary>ページが送ったソースの編集の確定（<see cref="PageEditMessages.ReadSourceCommit"/>）。</summary>
    Public NotInheritable Class PageEditSource

        Friend Sub New(token As String, block As Integer, text As String)
            Me.Token = token
            Me.Block = block
            Me.Text = text
        End Sub

        Public ReadOnly Property Token As String
        Public ReadOnly Property Block As Integer
        Public ReadOnly Property Text As String

    End Class

End Namespace
