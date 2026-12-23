Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Settings
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Namespace Documents

    ''' <summary>
    ''' プレビュー・ビューワのページ（<c>Assets/web/app.js</c>）とホストの間のメッセージ（JSON。04 §7、M2-19）。ホストからは <c>render</c>（本文の HTML）・
    ''' <c>notice</c>（知らせの文字）・<c>clear</c>、ページからは <c>ready</c>（準備ができた）・<c>csp</c>（CSP で止めたもの。M2-21）・<c>painted</c>・
    ''' <c>diagrams</c>（表示の時間。M2-19a）・<c>link</c>（リンクのクリック）・<c>navigate</c>（マウスのサイドボタン。M2-26）・<c>open</c>（ファイル情報の
    ''' 「開く」。M2-30）・<c>heading</c>（目次の今の位置。M2-42）・<c>download</c>（ファイル情報の「表示する〔ダウンロードされます〕」。M2-37）・<c>viewer</c>（ファイル情報の「ビューワで開く」。M2-39）を送る。ホストからは、ほかに <c>fileinfo</c>（ファイル情報。M2-30）・<c>text</c>（テキスト・コード。M2-32）・<c>image</c>（画像。M2-33）・<c>folder</c>（フォルダの中身。M2-36）・<c>scrollto</c>（見出しへのスクロール。M2-41）、ページ内検索の <c>findtext</c>・<c>find</c>・<c>findmove</c>・<c>findclear</c>（M2-47。ページは <c>findtext</c> に本文の文字を返す）を送る。
    ''' </summary>
    Public NotInheritable Class PageMessages

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 本文（サニタイズ済みの HTML）を出す。sequence（1 以上）を付けると、ページは描いた後に同じ番号で <c>painted</c>（図を描き終えたら <c>diagrams</c>）を
        ''' 返す（表示の時間を測るため。M2-19a）。keepScroll は、同じ文書を描き直すとき True（ページは見えている位置を保つ。M2-25）。False なら先頭から出す。
        ''' edit は簡易編集の目印（編集モードの描画。M4-52）、shift は置き換えで行がずれる分（keepScroll のときだけ送る）。
        ''' </summary>
        Public Shared Function Render(html As String, Optional sequence As Integer = 0, Optional keepScroll As Boolean = False, Optional fragment As String = Nothing,
                                      Optional edit As String = Nothing, Optional shift As Editing.LineShift = Nothing) As String
            If html Is Nothing Then Throw New ArgumentNullException(NameOf(html))
            Dim message As New JObject From {{"type", "render"}, {"html", html}}
            If sequence > 0 Then message("sequence") = sequence
            If keepScroll Then message("keepScroll") = True
            ' リンクの # の後（他の文書の見出しへのリンク。ページは描いた後に、その見出しへスクロールする。M2-40）
            If Not keepScroll AndAlso Not String.IsNullOrEmpty(fragment) Then message("fragment") = fragment
            ' 簡易編集の目印（ページは、目印の合うランを直せるようにする）と、置き換えで行がずれる分（位置を保つ目印の行を直す。04 §7.4。M4-52）
            If Not String.IsNullOrEmpty(edit) Then message("edit") = edit
            If keepScroll AndAlso shift IsNot Nothing Then message("lineShift") = PageEditMessages.ShiftObject(shift)
            Return Serialize(message)
        End Function

        ''' <summary>
        ''' ページからの表示の時間の報告（<c>painted</c>・<c>diagrams</c>。M2-19a）と、画像を読み込めなかった知らせ（<c>imagefailed</c>。M2-33）を読む。種類が違う・形が崩れている・番号がないときは Nothing。
        ''' ページは信頼しないので、時間は有限の 0 以上の数だけを受け（ほかは 0）、数は 0 以上の整数だけを受ける。
        ''' </summary>
        Public Shared Function ReadReport(json As String) As PageReport
            Dim kind As String = KindOf(json)
            If kind <> "painted" AndAlso kind <> "diagrams" AndAlso kind <> "imagefailed" Then Return Nothing
            Dim message As JObject = ParseObject(json)
            Dim sequence As JValue = TryCast(message("sequence"), JValue)
            If sequence Is Nothing OrElse Not TypeOf sequence.Value Is Long Then Return Nothing
            Dim number As Long = DirectCast(sequence.Value, Long)
            If number < 1 OrElse number > Integer.MaxValue Then Return Nothing
            Return New PageReport(kind, CInt(number), Milliseconds(message, "pageMs"), Milliseconds(message, "bodyMs"), Milliseconds(message, "mathMs"), Count(message, "count"))
        End Function

        ''' <summary>時間の項目（ミリ秒）。数でない・有限でない・負のときは 0。</summary>
        Private Shared Function Milliseconds(message As JObject, name As String) As Double
            Dim value As JValue = TryCast(message(name), JValue)
            If value Is Nothing Then Return 0
            Dim result As Double
            If TypeOf value.Value Is Double Then
                result = DirectCast(value.Value, Double)
            ElseIf TypeOf value.Value Is Long Then
                result = DirectCast(value.Value, Long)
            Else
                Return 0
            End If
            If Double.IsNaN(result) OrElse Double.IsInfinity(result) OrElse result < 0 Then Return 0
            Return result
        End Function

        ''' <summary>数の項目。0 以上の整数（Integer に収まるもの）でないときは 0。</summary>
        Private Shared Function Count(message As JObject, name As String) As Integer
            Dim value As JValue = TryCast(message(name), JValue)
            If value Is Nothing OrElse Not TypeOf value.Value Is Long Then Return 0
            Dim number As Long = DirectCast(value.Value, Long)
            If number < 0 OrElse number > Integer.MaxValue Then Return 0
            Return CInt(number)
        End Function

        ''' <summary>表示できないときの知らせ（文字だけ。ページは HTML として解釈しない）を出す。</summary>
        Public Shared Function Notice(text As String) As String
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            Return Serialize(New JObject From {{"type", "notice"}, {"text", text}})
        End Function

        ''' <summary>
        ''' ファイル情報を出す（02 §6.1。M2-30）。ページは項目を文字として出し、アイコンは PNG の data: URL のときだけ出す。「開く」を押すと、ページは
        ''' <c>open</c> を、「表示する（ダウンロードされます）」を押すと <c>download</c> を、「ビューワで開く」を押すと <c>viewer</c> を返す（M2-37・M2-39）。
        ''' </summary>
        Public Shared Function FileInfo(view As Preview.FileInfoView) As String
            If view Is Nothing Then Throw New ArgumentNullException(NameOf(view))
            Return Serialize(New JObject From {
                {"type", "fileinfo"}, {"name", view.Name}, {"typeName", view.TypeName}, {"size", view.SizeLabel}, {"modified", view.Modified},
                {"location", view.Location}, {"linkTarget", view.LinkTarget}, {"icon", view.Icon}, {"note", view.Note}, {"canOpen", view.CanOpen},
                {"canDownload", view.CanDownload}, {"canView", view.CanOpenInViewer}})
        End Function

        ''' <summary>
        ''' テキスト・コードを出す（02 §6.1・§6.2。M2-32）。content は改行を LF にそろえたもの。language は強調表示の言語（Nothing なら色を付けない。ページは
        ''' highlight.js が知っている言語・256KB までのときだけ色を付ける）。info は見出しの文（文字コードと行の数）、note は添える文（先頭だけを出したなど。
        ''' なければ Nothing）。sequence・keepScroll は <see cref="Render"/> と同じ。
        ''' </summary>
        Public Shared Function Text(content As String, language As String, info As String, note As String, Optional sequence As Integer = 0,
                                    Optional keepScroll As Boolean = False) As String
            If content Is Nothing Then Throw New ArgumentNullException(NameOf(content))
            Dim message As New JObject From {
                {"type", "text"}, {"text", content}, {"language", If(language, "")}, {"info", If(info, "")}, {"note", If(note, "")}}
            If sequence > 0 Then message("sequence") = sequence
            If keepScroll Then message("keepScroll") = True
            Return Serialize(message)
        End Function

        ''' <summary>
        ''' 画像を出す（02 §6.2。M2-33）。url は表示中のファイル自体の URL（<see cref="ViewTarget.Issue"/>。それ以外は受けない）、info は見出しの文
        ''' （種類と大きさ）。pixelSize が True なら、ページが読み込んだ後に幅と高さを足す（SVG は False）。sequence は <see cref="Render"/> と同じ。
        ''' 読み込めなかったとき、ページは <c>imagefailed</c> を返す。
        ''' </summary>
        Public Shared Function Image(url As String, info As String, pixelSize As Boolean, Optional sequence As Integer = 0) As String
            If url Is Nothing OrElse Not url.StartsWith(VirtualHosts.ViewOrigin, StringComparison.OrdinalIgnoreCase) Then
                Throw New ArgumentException("表示中のファイル自体の URL ではありません。", NameOf(url))
            End If
            Dim message As New JObject From {{"type", "image"}, {"url", url}, {"info", If(info, "")}, {"pixelSize", pixelSize}}
            If sequence > 0 Then message("sequence") = sequence
            Return Serialize(message)
        End Function

        ''' <summary>
        ''' フォルダの中身の一覧を出す（02 §6.1。M2-36）。ページは項目を文字として出す。sequence・keepScroll は <see cref="Render"/> と同じ。
        ''' </summary>
        Public Shared Function Folder(view As Preview.FolderPreview, Optional sequence As Integer = 0, Optional keepScroll As Boolean = False) As String
            If view Is Nothing Then Throw New ArgumentNullException(NameOf(view))
            Dim items As New JArray()
            For Each item As Preview.FolderPreviewItem In view.Items
                items.Add(New JObject From {{"name", item.Name}, {"folder", item.IsFolder}, {"size", item.SizeLabel}, {"modified", item.Modified}})
            Next
            Dim message As New JObject From {{"type", "folder"}, {"name", view.Name}, {"info", view.Info}, {"items", items}, {"more", view.More}}
            If sequence > 0 Then message("sequence") = sequence
            If keepScroll Then message("keepScroll") = True
            Return Serialize(message)
        End Function

        ''' <summary>
        ''' 出している本文の見出しへスクロールする（目次パネルのクリック。M2-41）。id は見出しの <c>id</c>（接頭辞 <see cref="MarkdownConverter.IdPrefix"/> 付き。
        ''' 本文の外の要素には飛ばない）。本文は変えない。
        ''' </summary>
        Public Shared Function ScrollTo(id As String) As String
            If String.IsNullOrEmpty(id) Then Throw New ArgumentException("見出しの id が空です。", NameOf(id))
            Return Serialize(New JObject From {{"type", "scrollto"}, {"id", id}})
        End Function

        ''' <summary>
        ''' 本文のスタイル（02 §7.4。07 §1 #260。M4-14）。ページは、読みやすさ重視（<c>readable</c>）なら &lt;html&gt; に <c>look-readable</c> を付け、
        ''' GitHub（<c>github</c>）なら外す。
        ''' </summary>
        Public Shared Function Look(style As MarkdownStyle) As String
            Return Serialize(New JObject From {{"type", "look"}, {"look", If(style = MarkdownStyle.GitHub, "github", "readable")}})
        End Function

        ''' <summary>
        ''' 独自 CSS（02 §7.4。M2-46）。ページは <c>&lt;style&gt;</c> の中身として差し込む（文字として入れるので、HTML としては解釈されない。CSP の下で効く）。
        ''' 空なら外す。
        ''' </summary>
        Public Shared Function Style(css As String) As String
            Return Serialize(New JObject From {{"type", "style"}, {"css", If(css, "")}})
        End Function

        ''' <summary>
        ''' PDF 用の CSS（PDF 出力の印刷元だけ。02 §7.6・04 §7.3。M4-42）。ページは <c>&lt;style id="print-style"&gt;</c> の中身として差し込み、head の最後
        ''' （独自 CSS より後ろ）に置く。空なら中身を空にする。
        ''' </summary>
        Public Shared Function PrintStyle(css As String) As String
            Return Serialize(New JObject From {{"type", "printstyle"}, {"css", If(css, "")}})
        End Function

        ''' <summary>
        ''' PDF を作る前の準備（M4-42）。ページは、図・画像を待ち、数式をすべて描き、expandDetails なら閉じた折りたたみを開き（でなければ開いたものを戻し）、
        ''' splitImages なら画像・図を分けられる箱で包み（でなければ戻し）、アプリの中だけのリンクを外し、題を title（空なら替えない）にしてから、
        ''' <c>printready</c> で id を返す。id は 1 以上。
        ''' </summary>
        Public Shared Function PrintPrep(id As Integer, expandDetails As Boolean, splitImages As Boolean, title As String) As String
            If id < 1 Then Throw New ArgumentOutOfRangeException(NameOf(id), "番号は 1 以上です。")
            Return Serialize(New JObject From {{"type", "printprep"}, {"id", id}, {"expandDetails", expandDetails}, {"splitImages", splitImages}, {"title", If(title, "")}})
        End Function

        ''' <summary>
        ''' ページが返した PDF の準備の終わり（<c>printready</c>。M4-42）の番号を読む。1 以上の整数だけを受け、種類が違う・形が崩れているときは Nothing。
        ''' </summary>
        Public Shared Function ReadPrintReady(json As String) As Integer?
            If KindOf(json) <> "printready" Then Return Nothing
            Dim message As JObject = ParseObject(json)
            Dim id As JValue = TryCast(message("id"), JValue)
            If id Is Nothing OrElse Not TypeOf id.Value Is Long Then Return Nothing
            Dim number As Long = DirectCast(id.Value, Long)
            If number < 1 OrElse number > Integer.MaxValue Then Return Nothing
            Return CInt(number)
        End Function

        ''' <summary>ページ内検索（M2-47）。本文の文字（照合する文字。ブロックの境目に改行を入れたもの）を返してもらう（ページは <c>findtext</c> で返す）。</summary>
        Public Shared Function FindTextRequest() As String
            Return Serialize(New JObject From {{"type", "findtext"}})
        End Function

        ''' <summary>
        ''' ページ内検索の一致を強調する（M2-47）。ranges は本文の文字（<see cref="ReadFindText"/>）の中の範囲、index は今の一致（0 から）。sequence はその
        ''' 文字を返した本文の番号、textLength はその文字の長さ（ページは、集め直した文字の長さが違えば当てない）。scroll が True なら、今の一致へスクロールする
        ''' （自動リロードで描き直した後は、見えている位置を保つ）。
        ''' </summary>
        Public Shared Function FindHits(sequence As Integer, textLength As Integer, ranges As IEnumerable(Of TextRange), index As Integer, scroll As Boolean) As String
            If ranges Is Nothing Then Throw New ArgumentNullException(NameOf(ranges))
            Dim list As New JArray()
            For Each range As TextRange In ranges
                list.Add(New JArray(range.Start, range.Length))
            Next
            Return Serialize(New JObject From {{"type", "find"}, {"sequence", sequence}, {"length", textLength}, {"ranges", list}, {"index", index}, {"scroll", scroll}})
        End Function

        ''' <summary>ページ内検索の今の一致を替えて、そこへスクロールする（M2-47）。</summary>
        Public Shared Function FindMove(sequence As Integer, index As Integer) As String
            Return Serialize(New JObject From {{"type", "findmove"}, {"sequence", sequence}, {"index", index}})
        End Function

        ''' <summary>今見えている先頭の行を返してもらう（外部エディタで、表示中の位置の行で開く。M2-54。ページは <c>topline</c> で返す）。</summary>
        Public Shared Function TopLineRequest() As String
            Return Serialize(New JObject From {{"type", "topline"}})
        End Function

        ''' <summary>
        ''' ページが返した今見えている先頭の行（<c>topline</c>。M2-54）を読む。番号は 1 以上の整数、行は 0 以上の整数（0 はわからない）だけを受ける。
        ''' Markdown の本文を出していない（番号がない）・形が崩れているときは Nothing。
        ''' </summary>
        Public Shared Function ReadTopLine(json As String) As PageTopLine
            If KindOf(json) <> "topline" Then Return Nothing
            Dim message As JObject = ParseObject(json)
            Dim sequence As JValue = TryCast(message("sequence"), JValue)
            If sequence Is Nothing OrElse Not TypeOf sequence.Value Is Long Then Return Nothing
            Dim number As Long = DirectCast(sequence.Value, Long)
            If number < 1 OrElse number > Integer.MaxValue Then Return Nothing
            Dim line As JValue = TryCast(message("line"), JValue)
            If line Is Nothing OrElse Not TypeOf line.Value Is Long Then Return Nothing
            Dim value As Long = DirectCast(line.Value, Long)
            If value < 0 OrElse value > Integer.MaxValue Then Return Nothing
            Return New PageTopLine(CInt(number), CInt(value))
        End Function

        ''' <summary>ページ内検索の強調を消す（M2-47）。</summary>
        Public Shared Function FindClear() As String
            Return Serialize(New JObject From {{"type", "findclear"}})
        End Function

        ''' <summary>ページ内検索で受ける本文の文字の長さの上限（それより長いものは受けない）。</summary>
        Public Const MaxFindText As Integer = 64 * 1024 * 1024

        ''' <summary>
        ''' ページが返した本文の文字（<c>findtext</c>。M2-47）を読む。番号は 1 以上の整数、文字は文字列（<see cref="MaxFindText"/> まで）だけを受ける。
        ''' 種類が違う・形が崩れている・Markdown の本文を出していない（番号がない）ときは Nothing。
        ''' </summary>
        Public Shared Function ReadFindText(json As String) As PageFindText
            If KindOf(json) <> "findtext" Then Return Nothing
            Dim message As JObject = ParseObject(json)
            Dim sequence As JValue = TryCast(message("sequence"), JValue)
            If sequence Is Nothing OrElse Not TypeOf sequence.Value Is Long Then Return Nothing
            Dim number As Long = DirectCast(sequence.Value, Long)
            If number < 1 OrElse number > Integer.MaxValue Then Return Nothing
            Dim text As JValue = TryCast(message("text"), JValue)
            If text Is Nothing OrElse text.Type <> JTokenType.String Then Return Nothing
            Dim value As String = CStr(text.Value)
            If value.Length > MaxFindText Then Return Nothing
            Return New PageFindText(CInt(number), value)
        End Function

        ''' <summary>何も出さない。</summary>
        Public Shared Function Clear() As String
            Return Serialize(New JObject From {{"type", "clear"}})
        End Function

        ''' <summary>ページからのメッセージの種類（<c>type</c>）。JSON のオブジェクトでない・種類がないときは Nothing。</summary>
        Public Shared Function KindOf(json As String) As String
            Dim message As JObject = ParseObject(json)
            If message Is Nothing Then Return Nothing
            Dim kind As JValue = TryCast(message("type"), JValue)
            If kind Is Nothing OrElse kind.Type <> JTokenType.String Then Return Nothing
            Return CStr(kind.Value)
        End Function

        ''' <summary>直前に解析した文字列（同じ文字列の参照）と、その結果（<see cref="ParseObject"/> が使い回す。UI スレッドごと）。</summary>
        <ThreadStatic>
        Private Shared _lastJson As String

        <ThreadStatic>
        Private Shared _lastMessage As JObject

        ''' <summary>
        ''' ページからのメッセージの JSON を、JSON のオブジェクトとして読む（解析はここ 1 か所。形が崩れている・オブジェクトでないときは Nothing。ページは信頼しない）。
        ''' 日付の解釈はしない（<c>DateParseHandling.None</c>）。既定では <c>2026-12-23T10:00:05</c> や <c>/Date(…)/</c> の形の文字が日付になり、文字として読めずに
        ''' 捨てられた（表のセルの日時を直すと表示とソースがずれる。M4-285）。同じ文字列（同じ参照）を続けて読むときは、解析し直さない（種類を見て、
        ''' 読み取りが続けて呼ぶので。10MB の本文の文字を含む <c>findtext</c> を 3 回解析して画面が止まった。読み取りは中身を変えない）。
        ''' </summary>
        Friend Shared Function ParseObject(json As String) As JObject
            If String.IsNullOrWhiteSpace(json) Then Return Nothing
            If Object.ReferenceEquals(json, _lastJson) Then Return _lastMessage
            Dim message As JObject = Nothing
            Try
                Using reader As New JsonTextReader(New IO.StringReader(json))
                    reader.DateParseHandling = DateParseHandling.None
                    message = TryCast(JToken.ReadFrom(reader), JObject)
                End Using
            Catch ex As JsonException
                ' 形の崩れたメッセージ（ページは信頼しない。無視する）
                message = Nothing
            End Try
            _lastJson = json
            _lastMessage = message
            Return message
        End Function

        ''' <summary>使い回し用に抱えている解析結果を外す（メッセージの処理を終えたときに呼ぶ。大きい <c>findtext</c> を次のメッセージまで持たない）。</summary>
        Public Shared Sub ReleaseParsed()
            _lastJson = Nothing
            _lastMessage = Nothing
        End Sub

        ''' <summary>リンクの URL の長さの上限（これより長いものは、ページが作るリンクではないので受けない）。</summary>
        Private Const MaxLinkLength As Integer = 32768

        ''' <summary>
        ''' ページが横取りしたリンクのクリック（<c>link</c>。04 §7。M2-26）を読む。種類が違う・形が崩れている・URL が文字列でない・長すぎるときは Nothing。
        ''' URL の中身は判定しない（ホストが <see cref="ContentPolicy.ClassifyLink"/> で判定する）。
        ''' </summary>
        Public Shared Function ReadLink(json As String) As PageLink
            If KindOf(json) <> "link" Then Return Nothing
            Dim message As JObject = ParseObject(json)
            Dim href As JValue = TryCast(message("href"), JValue)
            If href Is Nothing OrElse href.Type <> JTokenType.String Then Return Nothing
            Dim text As String = CStr(href.Value)
            If text.Length > MaxLinkLength Then Return Nothing
            Dim newWindow As JValue = TryCast(message("newWindow"), JValue)
            Return New PageLink(text, newWindow IsNot Nothing AndAlso newWindow.Type = JTokenType.Boolean AndAlso CBool(newWindow.Value))
        End Function

        ''' <summary>
        ''' ページが受けたマウスのサイドボタン（<c>navigate</c>。M2-26）を読む。戻るなら True、進むなら False、種類が違う・形が崩れているときは Nothing。
        ''' </summary>
        Public Shared Function ReadNavigate(json As String) As Boolean?
            If KindOf(json) <> "navigate" Then Return Nothing
            Dim message As JObject = ParseObject(json)
            Dim direction As JValue = TryCast(message("direction"), JValue)
            If direction Is Nothing OrElse direction.Type <> JTokenType.String Then Return Nothing
            Select Case CStr(direction.Value)
                Case "back"
                    Return True
                Case "forward"
                    Return False
                Case Else
                    Return Nothing
            End Select
        End Function

        ''' <summary>
        ''' ページが受けた Ctrl + ホイール（<c>zoom</c>。WebView2 自身の拡大は止めてある。M2-45）を読む。拡大なら True、縮小なら False、種類が違う・
        ''' 形が崩れているときは Nothing。
        ''' </summary>
        Public Shared Function ReadZoom(json As String) As Boolean?
            If KindOf(json) <> "zoom" Then Return Nothing
            Dim message As JObject = ParseObject(json)
            Dim direction As JValue = TryCast(message("direction"), JValue)
            If direction Is Nothing OrElse direction.Type <> JTokenType.String Then Return Nothing
            Select Case CStr(direction.Value)
                Case "in"
                    Return True
                Case "out"
                    Return False
                Case Else
                    Return Nothing
            End Select
        End Function

        ''' <summary>見出しの id の長さの上限（ページは信頼しないので、これより長いものは受けない）。</summary>
        Private Const MaxHeadingId As Integer = 2048

        ''' <summary>
        ''' ページの今の見出し（<c>heading</c>。目次の今の位置。M2-42）を読む。番号は 1 以上の整数、id は空（見出しより上）か接頭辞
        ''' <see cref="MarkdownConverter.IdPrefix"/> の付いた文字列だけを受ける（ページは信頼しない）。種類が違う・形が崩れているときは Nothing。
        ''' </summary>
        Public Shared Function ReadHeading(json As String) As PageHeading
            If KindOf(json) <> "heading" Then Return Nothing
            Dim message As JObject = ParseObject(json)
            Dim sequence As JValue = TryCast(message("sequence"), JValue)
            If sequence Is Nothing OrElse Not TypeOf sequence.Value Is Long Then Return Nothing
            Dim number As Long = DirectCast(sequence.Value, Long)
            If number < 1 OrElse number > Integer.MaxValue Then Return Nothing
            Dim id As JValue = TryCast(message("id"), JValue)
            If id Is Nothing OrElse id.Type <> JTokenType.String Then Return Nothing
            Dim text As String = CStr(id.Value)
            If text.Length > MaxHeadingId OrElse (text.Length > 0 AndAlso Not text.StartsWith(MarkdownConverter.IdPrefix, StringComparison.Ordinal)) Then Return Nothing
            Return New PageHeading(CInt(number), text)
        End Function

        ''' <summary>CSP の違反の報告の、項目ごとの長さの上限（記録を読める長さに保つ）。</summary>
        Private Const MaxReportField As Integer = 200

        ''' <summary>
        ''' ページが受けた CSP の違反の報告（<c>csp</c>。04 §7。M2-21）を、記録に書く 1 行の文にする（止めた指令・止めたもの・起きた場所）。
        ''' 種類が違う・形が崩れているときは Nothing。ページは信頼しないので、項目は文字列（場所の行は数）だけを受け、長さを区切り、制御文字は空白にする。
        ''' </summary>
        Public Shared Function DescribeCspViolation(json As String) As String
            If KindOf(json) <> "csp" Then Return Nothing
            Dim message As JObject = ParseObject(json)
            Dim directive As String = TextField(message, "directive")
            Dim blocked As String = TextField(message, "blocked")
            Dim source As String = TextField(message, "source")
            Dim line As JValue = TryCast(message("line"), JValue)
            ' 行は Long に収まる正の数だけ（とても大きな数は BigInteger になる）
            If source.Length > 0 AndAlso line IsNot Nothing AndAlso TypeOf line.Value Is Long AndAlso DirectCast(line.Value, Long) > 0 Then
                source &= ":" & DirectCast(line.Value, Long).ToString(System.Globalization.CultureInfo.InvariantCulture)
            End If
            Return "指令 " & If(directive.Length > 0, directive, "(不明)") & "、止めたもの " & If(blocked.Length > 0, blocked, "(不明)") &
                If(source.Length > 0, "、場所 " & source, "")
        End Function

        ''' <summary>文字列の項目（ないとき・文字列でないときは空）。長さを区切り、制御文字は空白にする。</summary>
        Private Shared Function TextField(message As JObject, name As String) As String
            Dim value As JValue = TryCast(message(name), JValue)
            If value Is Nothing OrElse value.Type <> JTokenType.String Then Return ""
            Dim text As String = CStr(value.Value)
            If text.Length > MaxReportField Then text = text.Substring(0, MaxReportField) & "…"
            Dim chars As Char() = text.ToCharArray()
            For i As Integer = 0 To chars.Length - 1
                If Char.IsControl(chars(i)) Then chars(i) = " "c
            Next
            Return New String(chars).Trim()
        End Function

        Private Shared Function Serialize(message As JObject) As String
            Return message.ToString(Formatting.None)
        End Function

    End Class

    ''' <summary>ページが返した今見えている先頭の行（<see cref="PageMessages.ReadTopLine"/>。M2-54）。</summary>
    Public NotInheritable Class PageTopLine

        Friend Sub New(sequence As Integer, line As Integer)
            Me.Sequence = sequence
            Me.Line = line
        End Sub

        ''' <summary>本文の番号。</summary>
        Public ReadOnly Property Sequence As Integer

        ''' <summary>行（1 から。0 はわからない）。</summary>
        Public ReadOnly Property Line As Integer

    End Class

    ''' <summary>ページ内検索で、ページが返した本文の文字（<see cref="PageMessages.ReadFindText"/>。M2-47）。</summary>
    Public NotInheritable Class PageFindText

        Friend Sub New(sequence As Integer, text As String)
            Me.Sequence = sequence
            Me.Text = text
        End Sub

        ''' <summary>本文の番号（<see cref="PageMessages.Render"/> で付けたもの）。</summary>
        Public ReadOnly Property Sequence As Integer

        ''' <summary>照合する文字（ブロックの境目に改行を入れたもの。数式・図・ボタンの文字は含まない）。</summary>
        Public ReadOnly Property Text As String

    End Class

    ''' <summary>ページの今の見出し（<see cref="PageMessages.ReadHeading"/>。M2-42）。</summary>
    Public NotInheritable Class PageHeading

        Friend Sub New(sequence As Integer, id As String)
            Me.Sequence = sequence
            Me.Id = id
        End Sub

        ''' <summary>本文の番号（<see cref="PageMessages.Render"/> で付けたもの）。</summary>
        Public ReadOnly Property Sequence As Integer

        ''' <summary>見出しの id（接頭辞付き。最初の見出しより上なら空）。</summary>
        Public ReadOnly Property Id As String

    End Class

    ''' <summary>ページが横取りしたリンクのクリック（<see cref="PageMessages.ReadLink"/>。M2-26）。</summary>
    Public NotInheritable Class PageLink

        Friend Sub New(href As String, newWindow As Boolean)
            Me.Href = href
            Me.NewWindow = newWindow
        End Sub

        ''' <summary>リンクの URL（本文の <c>href</c> のまま。まだ判定していない）。</summary>
        Public ReadOnly Property Href As String

        ''' <summary>新しいウィンドウで開く（中クリック・Ctrl+クリック・Shift+クリック）。</summary>
        Public ReadOnly Property NewWindow As Boolean

    End Class

    ''' <summary>ページからの表示の時間の報告（<see cref="PageMessages.ReadReport"/>。M2-19a）。</summary>
    Public NotInheritable Class PageReport

        Friend Sub New(kind As String, sequence As Integer, pageMilliseconds As Double, bodyMilliseconds As Double, mathMilliseconds As Double, count As Integer)
            Me.Kind = kind
            Me.Sequence = sequence
            Me.PageMilliseconds = pageMilliseconds
            Me.BodyMilliseconds = bodyMilliseconds
            Me.MathMilliseconds = mathMilliseconds
            Me.Count = count
        End Sub

        ''' <summary><c>painted</c>（本文を描いた後の次のフレーム）、<c>diagrams</c>（図を描き終えた）か <c>imagefailed</c>（画像を読み込めなかった。M2-33）。</summary>
        Public ReadOnly Property Kind As String

        ''' <summary>本文の番号（<see cref="PageMessages.Render"/> で付けたもの）。</summary>
        Public ReadOnly Property Sequence As Integer

        ''' <summary>ページが本文を受け取ってからの時間（painted は描いた後の次のフレームまで、diagrams は図を描き終えるまで）。</summary>
        Public ReadOnly Property PageMilliseconds As Double

        ''' <summary>本文の差し込みと、コードの強調表示の時間（painted だけ）。</summary>
        Public ReadOnly Property BodyMilliseconds As Double

        ''' <summary>数式の描画の時間（painted だけ）。</summary>
        Public ReadOnly Property MathMilliseconds As Double

        ''' <summary>描いた図の数（diagrams だけ）。</summary>
        Public ReadOnly Property Count As Integer

    End Class

End Namespace
