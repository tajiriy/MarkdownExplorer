Imports System.IO
Imports System.Text

Namespace Documents

    ''' <summary>スタイルエディタの項目の値の種類（02 §7.8.1・04 §7.5。M4-138）。</summary>
    Public Enum StyleItemKind
        ''' <summary>px（整数）。</summary>
        Pixels
        ''' <summary>em（小数 2 桁。間隔・字間・字下げ）。</summary>
        Em
        ''' <summary>倍（文字の大きさ。CSS では em。小数 2 桁）。</summary>
        Scale
        ''' <summary>倍（行間。CSS では単位なし。小数 2 桁）。</summary>
        LineHeight
        ''' <summary>em（本文の最大幅。0 は制限なし〔none〕。整数）。</summary>
        MaxWidth
        ''' <summary>px（線の太さ。整数。0 は線なし。性質の名前は線の頭〔<c>border-left</c> など〕で、<c>-style</c> と <c>-width</c> を書く）。</summary>
        LineWidth
        ''' <summary>色。</summary>
        Color
        ''' <summary>フォントの名前（見つからないときのゴシック体を後ろに付ける）。</summary>
        Font
        ''' <summary>フォントの名前（見つからないときの等幅を後ろに付ける）。</summary>
        MonospaceFont
        ''' <summary>選択肢（<see cref="StyleEditorChoice"/>）。</summary>
        Choice
    End Enum

    ''' <summary>色の項目の配色（02 §7.8.1）。</summary>
    Public Enum StyleColorScheme
        ''' <summary>配色を持たない（どちらの配色でも効く）。</summary>
        None
        ''' <summary>ライト（<c>@media (prefers-color-scheme: light)</c> の中に書く）。</summary>
        Light
        ''' <summary>ダーク（<c>@media (prefers-color-scheme: dark)</c> の中に書く）。</summary>
        Dark
    End Enum

    ''' <summary>項目が効く表示（02 §7.8.1 の「見本」。値を変えたときに、見本の表示をその値が見える側に切り替える）。</summary>
    Public Enum StyleEditorTarget
        ''' <summary>ビューワとプレビューの両方。</summary>
        Both
        ''' <summary>ビューワだけ（セレクタの並びがすべて <c>html:not(.compact)</c> で始まる）。</summary>
        Viewer
        ''' <summary>プレビューだけ（セレクタの並びがすべて <c>html.compact</c> で始まる）。</summary>
        Preview
    End Enum

    ''' <summary>選択肢の項目の 1 つの選択肢（名前と、書く宣言）。最初の宣言の性質が、どの選択肢かを見分ける性質（項目のすべての選択肢で同じ）。</summary>
    Public NotInheritable Class StyleEditorChoice

        ''' <param name="declarations">性質と値を交互に並べたもの（<c>"font-weight", "700"</c>）。</param>
        Friend Sub New(key As String, name As String, ParamArray declarations As String())
            If declarations Is Nothing OrElse declarations.Length = 0 OrElse declarations.Length Mod 2 <> 0 Then Throw New ArgumentException("宣言が組になっていません。", NameOf(declarations))
            Me.Key = key
            Me.Name = name
            Dim list As New List(Of KeyValuePair(Of String, String))()
            For index As Integer = 0 To declarations.Length - 1 Step 2
                list.Add(New KeyValuePair(Of String, String)(declarations(index), declarations(index + 1)))
            Next
            Me.Declarations = list
        End Sub

        ''' <summary>値として持つ名前（英数字）。</summary>
        Public ReadOnly Property Key As String

        ''' <summary>画面に出す名前。</summary>
        Public ReadOnly Property Name As String

        ''' <summary>書く宣言（性質と値）。</summary>
        Public ReadOnly Property Declarations As IReadOnlyList(Of KeyValuePair(Of String, String))

    End Class

    ''' <summary>スタイルエディタの項目（02 §7.8.1 の表の 1 行の 1 つ）。値をどのセレクタのどの性質に書くかと、画面に出す名前・説明を持つ。</summary>
    Public NotInheritable Class StyleEditorItem

        Friend Sub New(id As String, name As String, description As String, kind As StyleItemKind, minimum As Decimal, maximum As Decimal,
                       scheme As StyleColorScheme, selector As String, properties As IReadOnlyList(Of String), choices As IReadOnlyList(Of StyleEditorChoice))
            Me.Id = id
            Me.Name = name
            Me.Description = description
            Me.Kind = kind
            Me.Minimum = minimum
            Me.Maximum = maximum
            Me.Scheme = scheme
            Me.Selector = selector
            Me.Properties = properties
            Me.Choices = If(choices, Array.Empty(Of StyleEditorChoice)())
        End Sub

        ''' <summary>項目を見分ける名前（部位の名前と項目の名前。保存しない）。</summary>
        Public ReadOnly Property Id As String

        ''' <summary>画面に出す名前（単位を含む）。</summary>
        Public ReadOnly Property Name As String

        ''' <summary>画面の説明の欄に出す説明（何に効くか・範囲・既定の値）。</summary>
        Public ReadOnly Property Description As String

        Public ReadOnly Property Kind As StyleItemKind

        ''' <summary>数の範囲（数の項目だけ）。</summary>
        Public ReadOnly Property Minimum As Decimal
        Public ReadOnly Property Maximum As Decimal

        ''' <summary>配色（色の項目だけ。ほかは <see cref="StyleColorScheme.None"/>）。</summary>
        Public ReadOnly Property Scheme As StyleColorScheme

        ''' <summary>書くセレクタ（並びは「, 」で区切る。そろえた形）。</summary>
        Public ReadOnly Property Selector As String

        ''' <summary>値を書く性質（同じ値を書く。線の太さは線の頭）。</summary>
        Public ReadOnly Property Properties As IReadOnlyList(Of String)

        ''' <summary>選択肢（選択肢の項目だけ）。</summary>
        Public ReadOnly Property Choices As IReadOnlyList(Of StyleEditorChoice)

        ''' <summary>項目が効く表示（セレクタから決める）。</summary>
        Public ReadOnly Property Target As StyleEditorTarget
            Get
                Dim entries As String() = Selector.Split(","c).Select(Function(entry) entry.Trim()).ToArray()
                If entries.All(Function(entry) entry.StartsWith("html:not(.compact)", StringComparison.Ordinal)) Then Return StyleEditorTarget.Viewer
                If entries.All(Function(entry) entry.StartsWith("html.compact", StringComparison.Ordinal)) Then Return StyleEditorTarget.Preview
                Return StyleEditorTarget.Both
            End Get
        End Property

        ''' <summary>数の項目か。</summary>
        Public ReadOnly Property IsNumber As Boolean
            Get
                Select Case Kind
                    Case StyleItemKind.Pixels, StyleItemKind.Em, StyleItemKind.Scale, StyleItemKind.LineHeight, StyleItemKind.MaxWidth, StyleItemKind.LineWidth
                        Return True
                    Case Else
                        Return False
                End Select
            End Get
        End Property

        ''' <summary>数の小数の桁（px・最大幅は整数）。</summary>
        Public ReadOnly Property DecimalPlaces As Integer
            Get
                Select Case Kind
                    Case StyleItemKind.Pixels, StyleItemKind.LineWidth, StyleItemKind.MaxWidth
                        Return 0
                    Case Else
                        Return 2
                End Select
            End Get
        End Property

        ''' <summary>画面に出す単位（「px」「倍」「em」）。数の項目でなければ空。</summary>
        Public ReadOnly Property UnitText As String
            Get
                Select Case Kind
                    Case StyleItemKind.Pixels, StyleItemKind.LineWidth
                        Return "px"
                    Case StyleItemKind.Em, StyleItemKind.MaxWidth
                        Return "em"
                    Case StyleItemKind.Scale, StyleItemKind.LineHeight
                        Return "倍"
                    Case Else
                        Return ""
                End Select
            End Get
        End Property

        ''' <summary>数を範囲に収め、桁で丸める。</summary>
        Public Function Normalize(value As Decimal) As Decimal
            Dim clamped As Decimal = Math.Max(Minimum, Math.Min(Maximum, value))
            Return Decimal.Round(clamped, DecimalPlaces, MidpointRounding.AwayFromZero)
        End Function

        ''' <summary>key の選択肢（大文字小文字を区別しない。なければ Nothing）。</summary>
        Public Function FindChoice(key As String) As StyleEditorChoice
            For Each choice As StyleEditorChoice In Choices
                If String.Equals(choice.Key, key, StringComparison.OrdinalIgnoreCase) Then Return choice
            Next
            Return Nothing
        End Function

        ''' <summary>値を宣言（性質と値の文字）にする。value は <see cref="StyleEditorValues"/> が持つ形（数・色・名前・選択肢の Key）。</summary>
        Friend Function Declarations(value As Object) As List(Of KeyValuePair(Of String, String))
            Dim result As New List(Of KeyValuePair(Of String, String))()
            Select Case Kind
                Case StyleItemKind.Color
                    AddAll(result, StyleValueText.FormatColor(DirectCast(value, StyleColor)))
                Case StyleItemKind.Font
                    AddAll(result, StyleValueText.FormatFont(DirectCast(value, String), "sans-serif"))
                Case StyleItemKind.MonospaceFont
                    AddAll(result, StyleValueText.FormatFont(DirectCast(value, String), "monospace"))
                Case StyleItemKind.Choice
                    Dim choice As StyleEditorChoice = FindChoice(DirectCast(value, String))
                    If choice IsNot Nothing Then result.AddRange(choice.Declarations)
                Case StyleItemKind.LineWidth
                    Dim width As Decimal = DirectCast(value, Decimal)
                    For Each prefix As String In Properties
                        result.Add(New KeyValuePair(Of String, String)(prefix & "-style", If(width = 0D, "none", "solid")))
                        result.Add(New KeyValuePair(Of String, String)(prefix & "-width", Length(width, "px")))
                    Next
                Case StyleItemKind.MaxWidth
                    Dim width As Decimal = DirectCast(value, Decimal)
                    AddAll(result, If(width = 0D, "none", Length(width, "em")))
                    If width <> 0D Then
                        result.Add(New KeyValuePair(Of String, String)("margin-left", "auto"))
                        result.Add(New KeyValuePair(Of String, String)("margin-right", "auto"))
                    End If
                Case StyleItemKind.Pixels
                    AddAll(result, Length(DirectCast(value, Decimal), "px"))
                Case StyleItemKind.Em, StyleItemKind.Scale
                    AddAll(result, Length(DirectCast(value, Decimal), "em"))
                Case StyleItemKind.LineHeight
                    AddAll(result, StyleValueText.FormatNumber(DirectCast(value, Decimal), DecimalPlaces))
            End Select
            Return result
        End Function

        Private Sub AddAll(result As List(Of KeyValuePair(Of String, String)), text As String)
            For Each name As String In Properties
                result.Add(New KeyValuePair(Of String, String)(name, text))
            Next
        End Sub

        Private Function Length(value As Decimal, unit As String) As String
            Return If(value = 0D, "0", StyleValueText.FormatNumber(value, DecimalPlaces) & unit)
        End Function

        ''' <summary>
        ''' この項目が持つ性質（値を読む性質と、組のもう片方として受ける性質）。読む性質は <c>True</c>。04 §7.5 の「組で書く性質」。
        ''' </summary>
        Friend Function OwnedProperties() As List(Of KeyValuePair(Of String, Boolean))
            Dim result As New List(Of KeyValuePair(Of String, Boolean))()
            Select Case Kind
                Case StyleItemKind.LineWidth
                    For Each prefix As String In Properties
                        result.Add(New KeyValuePair(Of String, Boolean)(prefix & "-width", True))
                        result.Add(New KeyValuePair(Of String, Boolean)(prefix & "-style", False))
                    Next
                Case StyleItemKind.MaxWidth
                    result.Add(New KeyValuePair(Of String, Boolean)(Properties(0), True))
                    result.Add(New KeyValuePair(Of String, Boolean)("margin-left", False))
                    result.Add(New KeyValuePair(Of String, Boolean)("margin-right", False))
                Case StyleItemKind.Choice
                    Dim primary As String = Choices(0).Declarations(0).Key
                    result.Add(New KeyValuePair(Of String, Boolean)(primary, True))
                    For Each choice As StyleEditorChoice In Choices
                        For Each declaration As KeyValuePair(Of String, String) In choice.Declarations
                            If declaration.Key <> primary AndAlso Not result.Any(Function(owned) owned.Key = declaration.Key) Then
                                result.Add(New KeyValuePair(Of String, Boolean)(declaration.Key, False))
                            End If
                        Next
                    Next
                Case Else
                    For Each name As String In Properties
                        result.Add(New KeyValuePair(Of String, Boolean)(name, True))
                    Next
            End Select
            Return result
        End Function

        ''' <summary>
        ''' 値を読む性質の値の文字を、項目の値にする（読めなければ Nothing）。数は範囲に収める。選択肢は、見分ける性質の値（大文字小文字・空白の違いは
        ''' 見ない）が合う選択肢の Key。
        ''' </summary>
        Friend Function ReadValue([property] As String, text As String) As Object
            Select Case Kind
                Case StyleItemKind.Color
                    Dim color As StyleColor
                    Return If(StyleValueText.TryParseColor(text, color), CObj(color), Nothing)
                Case StyleItemKind.Font, StyleItemKind.MonospaceFont
                    Return StyleValueText.ParseFont(text)
                Case StyleItemKind.Choice
                    Dim wanted As String = CollapseSpaces(text)
                    For Each choice As StyleEditorChoice In Choices
                        If String.Equals(CollapseSpaces(choice.Declarations(0).Value), wanted, StringComparison.OrdinalIgnoreCase) Then Return choice.Key
                    Next
                    Return Nothing
                Case StyleItemKind.MaxWidth
                    If String.Equals(If(text, "").Trim(), "none", StringComparison.OrdinalIgnoreCase) Then Return 0D
                    Return NumberOrNothing(StyleValueText.ParseNumber(text, "em"))
                Case StyleItemKind.Pixels, StyleItemKind.LineWidth
                    Return NumberOrNothing(StyleValueText.ParseNumber(text, "px"))
                Case StyleItemKind.Em, StyleItemKind.Scale
                    Return NumberOrNothing(StyleValueText.ParseNumber(text, "em"))
                Case StyleItemKind.LineHeight
                    Return NumberOrNothing(StyleValueText.ParseNumber(text, ""))
                Case Else
                    Return Nothing
            End Select
        End Function

        Private Function NumberOrNothing(value As Decimal?) As Object
            If Not value.HasValue Then Return Nothing
            Return Normalize(value.Value)
        End Function

        Private Shared Function CollapseSpaces(text As String) As String
            Return String.Join(" ", If(text, "").Split({" "c, ChrW(9), ChrW(13), ChrW(10)}, StringSplitOptions.RemoveEmptyEntries))
        End Function

    End Class

    ''' <summary>スタイルエディタの部位（02 §7.8.1 の表の 1 行。見出し 1〜6 は 1 つずつ）。</summary>
    Public NotInheritable Class StyleEditorPart

        Friend Sub New(id As String, name As String, items As IReadOnlyList(Of StyleEditorItem))
            Me.Id = id
            Me.Name = name
            Me.Items = items
        End Sub

        ''' <summary>部位を見分ける名前（保存しない）。</summary>
        Public ReadOnly Property Id As String

        ''' <summary>画面に出す名前（「本文」など）。</summary>
        Public ReadOnly Property Name As String

        ''' <summary>項目（画面に出す順）。</summary>
        Public ReadOnly Property Items As IReadOnlyList(Of StyleEditorItem)

    End Class

    ''' <summary>
    ''' スタイルエディタの部位と項目の一覧（02 §7.8.1 の表・04 §7.5。M4-138）。画面（PropertyGrid）はここから作る。項目を足すときは、ここに足す。セレクタは
    ''' <c>.markdown-body</c> か、それを <c>html:not(.compact)</c>・<c>html.compact</c> で絞ったものにし（本文の背景だけは、ビューワのページの <c>html</c>・
    ''' <c>body</c> も）、スタイル（github-markdown-css・readable.css）と app.css の同じ要素の規則と同じかより強い詳細度にする。背景は <c>background</c>
    ''' （色 1 つ）で書き、スタイルの背景の画像・グラデーションも置き換える（07 §1 の 400）。
    ''' </summary>
    Public NotInheritable Class StyleEditorCatalog

        Private Sub New()
        End Sub

        Private Const Body As String = ".markdown-body"
        Private Const ViewerBody As String = "html:not(.compact) .markdown-body"
        Private Const PreviewBody As String = "html.compact .markdown-body"
        Private Const CodeBlock As String = ".markdown-body pre:not(.mermaid-diagram)"
        ''' <summary>ビューワのページの背景（本文の外の余白。プレビューは本文だけ。07 §1 の 400）。</summary>
        Private Const ViewerPage As String = "html:not(.compact), html:not(.compact) body"

        ''' <summary>見本の文書（埋め込み。名前は vbproj の LogicalName と合わせる）。</summary>
        Private Const SampleResourceName As String = "MarkdownExplorer.Core.Documents.Samples.style-sample.md"

        Private Shared ReadOnly _parts As IReadOnlyList(Of StyleEditorPart) = BuildParts()

        ''' <summary>部位（画面に出す順）。</summary>
        Public Shared ReadOnly Property Parts As IReadOnlyList(Of StyleEditorPart)
            Get
                Return _parts
            End Get
        End Property

        ''' <summary>すべての項目（部位の順・部位の中の順）。</summary>
        Public Shared Function AllItems() As IEnumerable(Of StyleEditorItem)
            Return _parts.SelectMany(Function(part) part.Items)
        End Function

        ''' <summary>id の項目（なければ Nothing）。</summary>
        Public Shared Function FindItem(id As String) As StyleEditorItem
            Return AllItems().FirstOrDefault(Function(item) String.Equals(item.Id, id, StringComparison.Ordinal))
        End Function

        ''' <summary>見本の文書（Markdown。02 §7.8.1 の「見本」）。</summary>
        Public Shared Function SampleMarkdown() As String
            Using stream As Stream = GetType(StyleEditorCatalog).Assembly.GetManifestResourceStream(SampleResourceName)
                If stream Is Nothing Then Throw New InvalidOperationException("見本の文書が埋め込まれていません: " & SampleResourceName)
                Using reader As New StreamReader(stream, New UTF8Encoding(False), detectEncodingFromByteOrderMarks:=True)
                    Return reader.ReadToEnd()
                End Using
            End Using
        End Function

        ' ---- 一覧を作る ----

        ''' <summary>部位を作るときの項目のたまり。</summary>
        Private NotInheritable Class PartBuilder

            Private ReadOnly _id As String
            Private ReadOnly _items As New List(Of StyleEditorItem)()

            Friend Sub New(id As String)
                _id = id
            End Sub

            Friend Function Build(name As String) As StyleEditorPart
                Return New StyleEditorPart(_id, name, _items)
            End Function

            ''' <summary>数の項目。</summary>
            Friend Sub Number(key As String, name As String, description As String, kind As StyleItemKind, minimum As Decimal, maximum As Decimal,
                              selector As String, ParamArray properties As String())
                _items.Add(New StyleEditorItem(_id & "." & key, name, description, kind, minimum, maximum, StyleColorScheme.None, selector, properties, Nothing))
            End Sub

            ''' <summary>フォントの項目。</summary>
            Friend Sub Font(key As String, name As String, description As String, monospace As Boolean, selector As String)
                _items.Add(New StyleEditorItem(_id & "." & key, name, description, If(monospace, StyleItemKind.MonospaceFont, StyleItemKind.Font), 0D, 0D,
                                               StyleColorScheme.None, selector, {"font-family"}, Nothing))
            End Sub

            ''' <summary>選択肢の項目。</summary>
            Friend Sub Choice(key As String, name As String, description As String, selector As String, ParamArray choices As StyleEditorChoice())
                _items.Add(New StyleEditorItem(_id & "." & key, name, description, StyleItemKind.Choice, 0D, 0D, StyleColorScheme.None, selector,
                                               Array.Empty(Of String)(), choices))
            End Sub

            ''' <summary>色の項目（ライトとダークの 2 つ）。lightDefault・darkDefault は説明に添える既定の色。</summary>
            Friend Sub Colors(key As String, name As String, description As String, lightDefault As String, darkDefault As String, selector As String,
                              ParamArray properties As String())
                _items.Add(New StyleEditorItem(_id & "." & key & ".light", name & "（ライト）", description & "既定: " & lightDefault & "。",
                                               StyleItemKind.Color, 0D, 0D, StyleColorScheme.Light, selector, properties, Nothing))
                _items.Add(New StyleEditorItem(_id & "." & key & ".dark", name & "（ダーク）", description & "既定: " & darkDefault & "。",
                                               StyleItemKind.Color, 0D, 0D, StyleColorScheme.Dark, selector, properties, Nothing))
            End Sub

        End Class

        ''' <summary>倍の項目の範囲（文字の大きさ）。</summary>
        Private Const MinScale As Decimal = 0.5D
        Private Const MaxScale As Decimal = 5D

        Private Shared Function BuildParts() As IReadOnlyList(Of StyleEditorPart)
            Dim parts As New List(Of StyleEditorPart)()
            parts.Add(BuildBody())
            parts.Add(BuildBlocks())
            parts.Add(BuildHeadings())
            For level As Integer = 1 To 6
                parts.Add(BuildHeading(level))
            Next
            parts.Add(BuildTable())
            parts.Add(BuildCodeBlock())
            parts.Add(BuildInlineCode())
            parts.Add(BuildQuote())
            parts.Add(BuildLink())
            Return parts
        End Function

        Private Shared Function BuildBody() As StyleEditorPart
            Dim part As New PartBuilder("body")
            part.Font("font", "フォント", "本文の書体（見出し・表などにも効く）。設定の「ビューワのフォント」より強い。既定: 読みやすさ重視は BIZ UDPゴシック（なければメイリオ）、GitHub は Segoe UI など。", False, Body)
            part.Number("size.viewer", "文字の大きさ（ビューワ, px）", "ビューワの本文の文字の大きさ。見出し・表などの「倍」は、これに対する大きさ。設定の「ビューワの文字サイズ」より強い。8〜72。既定: 16。", StyleItemKind.Pixels, 8D, 72D, ViewerBody, "font-size")
            part.Number("size.preview", "文字の大きさ（プレビュー, px）", "プレビューペインの本文の文字の大きさ。8〜72。既定: 14。", StyleItemKind.Pixels, 8D, 72D, PreviewBody, "font-size")
            part.Number("lineHeight", "行間（倍）", "行の高さ（文字の大きさに対する倍）。1〜3。既定: 読みやすさ重視は 1.8（プレビューは 1.7）、GitHub は 1.5。", StyleItemKind.LineHeight, 1D, 3D, Body, "line-height")
            part.Number("letterSpacing", "字間（em）", "文字と文字の間に足す幅（文字の大きさに対する長さ）。0〜0.5。既定: 読みやすさ重視は 0.02、GitHub は 0。", StyleItemKind.Em, 0D, 0.5D, Body, "letter-spacing")
            part.Colors("color", "文字の色", "本文の文字の色。", "#1f2328", "#f0f6fc", Body, "color")
            part.Colors("background", "背景の色", "本文の背景の色（ビューワでは、本文の外の余白も。スタイルの背景は置き換える）。", "#ffffff", "#0d1117", ViewerPage & ", " & Body, "background")
            part.Number("maxWidth", "本文の最大幅（ビューワ, em）", "ビューワの本文の幅の上限（文字の大きさに対する長さ。46 なら 1 行に 46 文字ほど）。上限を決めると左右の真ん中に置く。0 は上限なし。0〜200。既定: 読みやすさ重視は 46、GitHub は上限なし。", StyleItemKind.MaxWidth, 0D, 200D, ViewerBody, "max-width")
            part.Number("padding.viewer.top", "余白・上（ビューワ, px）", "ビューワの本文の上の余白。0〜200。既定: 読みやすさ重視は 28、GitHub は 16。", StyleItemKind.Pixels, 0D, 200D, ViewerBody, "padding-top")
            part.Number("padding.viewer.bottom", "余白・下（ビューワ, px）", "ビューワの本文の下の余白。0〜200。既定: 読みやすさ重視は 64、GitHub は 32。", StyleItemKind.Pixels, 0D, 200D, ViewerBody, "padding-bottom")
            part.Number("padding.viewer.sides", "余白・左右（ビューワ, px）", "ビューワの本文の左右の余白。0〜200。既定: 読みやすさ重視は 32、GitHub は 20。", StyleItemKind.Pixels, 0D, 200D, ViewerBody, "padding-left", "padding-right")
            part.Number("padding.preview.top", "余白・上（プレビュー, px）", "プレビューペインの本文の上の余白。0〜200。既定: 12。", StyleItemKind.Pixels, 0D, 200D, PreviewBody, "padding-top")
            part.Number("padding.preview.bottom", "余白・下（プレビュー, px）", "プレビューペインの本文の下の余白。0〜200。既定: 24。", StyleItemKind.Pixels, 0D, 200D, PreviewBody, "padding-bottom")
            part.Number("padding.preview.sides", "余白・左右（プレビュー, px）", "プレビューペインの本文の左右の余白。0〜200。既定: 16。", StyleItemKind.Pixels, 0D, 200D, PreviewBody, "padding-left", "padding-right")
            Return part.Build("本文")
        End Function

        Private Shared Function BuildBlocks() As StyleEditorPart
            Dim part As New PartBuilder("blocks")
            part.Number("after", "段落の後の間隔（em）", "段落・リスト・引用・表・コードブロックの下の間隔（それぞれの文字の大きさに対する長さ）。0〜5。既定: 読みやすさ重視は 1.2、GitHub は 1（16px）。", StyleItemKind.Em, 0D, 5D,
                        ".markdown-body p, .markdown-body blockquote, .markdown-body ul, .markdown-body ol, .markdown-body dl, .markdown-body table, .markdown-body pre, .markdown-body details", "margin-bottom")
            part.Number("listIndent", "リストの字下げ（em）", "リストの左の字下げ（項目の印の分を含む）。0〜10。既定: 2。", StyleItemKind.Em, 0D, 10D, ".markdown-body ul, .markdown-body ol", "padding-left")
            part.Number("itemGap", "項目の間の間隔（em）", "リストの項目と項目の間の間隔。0〜3。既定: 読みやすさ重視は 0.3、GitHub は 0.25。", StyleItemKind.Em, 0D, 3D, ".markdown-body li + li", "margin-top")
            Return part.Build("段落・リスト")
        End Function

        ''' <summary>見出しの太さの選択肢。</summary>
        Private Shared Function WeightChoices() As StyleEditorChoice()
            Return {New StyleEditorChoice("bold", "太字", "font-weight", "700"), New StyleEditorChoice("normal", "標準", "font-weight", "400")}
        End Function

        Private Shared Function BuildHeadings() As StyleEditorPart
            Dim part As New PartBuilder("headings")
            Dim selector As String = String.Join(", ", Enumerable.Range(1, 6).Select(Function(level) ".markdown-body h" & level.ToString(Globalization.CultureInfo.InvariantCulture)))
            part.Font("font", "フォント", "見出し 1〜6 の書体。既定: 本文と同じ。", False, selector)
            part.Choice("weight", "太さ", "見出し 1〜6 の文字の太さ。既定: 読みやすさ重視は太字、GitHub はやや太い字。", selector, WeightChoices())
            part.Colors("color", "文字の色", "見出し 1〜6 の文字の色。", "本文と同じ（見出し 6 は薄い色）", "本文と同じ（見出し 6 は薄い色）", selector, "color")
            part.Number("lineHeight", "行間（倍）", "見出しが 2 行以上になったときの行の高さ。1〜3。既定: 読みやすさ重視は 1.45、GitHub は 1.25。", StyleItemKind.LineHeight, 1D, 3D, selector, "line-height")
            part.Number("marginTop", "上の間隔（em）", "見出しの上の間隔（見出しの文字の大きさに対する長さ）。0〜10。既定: 読みやすさ重視は 2、GitHub は 24px。", StyleItemKind.Em, 0D, 10D, selector, "margin-top")
            part.Number("marginBottom", "下の間隔（em）", "見出しの下の間隔。0〜10。既定: 読みやすさ重視は 0.8、GitHub は 16px。", StyleItemKind.Em, 0D, 10D, selector, "margin-bottom")
            Return part.Build("見出し（共通）")
        End Function

        Private Shared Function BuildHeading(level As Integer) As StyleEditorPart
            Dim text As String = level.ToString(Globalization.CultureInfo.InvariantCulture)
            Dim part As New PartBuilder("h" & text)
            Dim selector As String = ".markdown-body h" & text
            Dim readableSizes As String() = {"1.9", "1.45", "1.2", "1.05", "0.95", "0.95"}
            Dim gitHubSizes As String() = {"2", "1.5", "1.25", "1", "0.875", "0.85"}
            Dim underline As String = If(level = 1, "読みやすさ重視は 2、GitHub は 1", If(level = 2, "1", "0（線なし）"))
            part.Font("font", "フォント", "見出し " & text & " の書体。見出し（共通）より強い。既定: 本文と同じ。", False, selector)
            part.Number("size", "文字の大きさ（倍）", "本文の文字に対する大きさ。0.5〜5。既定: 読みやすさ重視は " & readableSizes(level - 1) & "、GitHub は " & gitHubSizes(level - 1) & "。", StyleItemKind.Scale, MinScale, MaxScale, selector, "font-size")
            part.Choice("weight", "太さ", "見出し " & text & " の文字の太さ。既定: 見出し（共通）のとおり。", selector, WeightChoices())
            part.Colors("color", "文字の色", "見出し " & text & " の文字の色。", If(level = 6, "薄い灰色", "本文と同じ"), If(level = 6, "薄い灰色", "本文と同じ"), selector, "color")
            part.Colors("background", "背景の色", "見出し " & text & " の背景の色（内側の余白も塗る。スタイルの背景の帯などは置き換える）。", "なし", "なし", selector, "background")
            part.Number("marginTop", "上の間隔（em）", "見出しの上の間隔（見出しの文字の大きさに対する長さ）。0〜10。既定: 見出し（共通）のとおり。", StyleItemKind.Em, 0D, 10D, selector, "margin-top")
            part.Number("marginBottom", "下の間隔（em）", "見出しの下の間隔。0〜10。既定: 見出し（共通）のとおり。", StyleItemKind.Em, 0D, 10D, selector, "margin-bottom")
            part.Number("padding.vertical", "内側の余白・上下（px）", "文字と、背景・下線との間の上下の余白。0〜100。既定: 見出し 1・2 は下に文字の 0.3 倍ほど、ほかは 0。", StyleItemKind.Pixels, 0D, 100D, selector, "padding-top", "padding-bottom")
            part.Number("padding.horizontal", "内側の余白・左右（px）", "文字と、背景・左の線との間の左右の余白（左の線を引くときに広げる）。0〜100。既定: 0。", StyleItemKind.Pixels, 0D, 100D, selector, "padding-left", "padding-right")
            part.Number("underline", "下線の太さ（px）", "見出しの下に引く線の太さ。0 は線なし。0〜20。既定: " & underline & "。", StyleItemKind.LineWidth, 0D, 20D, selector, "border-bottom")
            part.Colors("underlineColor", "下線の色", "下線の色（下線の太さが 0 なら効かない）。", "薄い灰色", "暗い灰色", selector, "border-bottom-color")
            part.Number("leftLine", "左の線の太さ（px）", "見出しの左に引く縦の線の太さ。0 は線なし。0〜20。既定: 0（線なし）。", StyleItemKind.LineWidth, 0D, 20D, selector, "border-left")
            part.Colors("leftLineColor", "左の線の色", "左の線の色（左の線の太さが 0 なら効かない）。", "文字の色", "文字の色", selector, "border-left-color")
            Return part.Build("見出し " & text)
        End Function

        Private Shared Function BuildTable() As StyleEditorPart
            Dim part As New PartBuilder("table")
            Const Cells As String = ".markdown-body table th, .markdown-body table td"
            part.Number("padding.vertical", "セルの余白・上下（px）", "表のセルの、文字と罫線の間の上下の余白。0〜100。既定: 読みやすさ重視は 8、GitHub は 6。", StyleItemKind.Pixels, 0D, 100D, Cells, "padding-top", "padding-bottom")
            part.Number("padding.horizontal", "セルの余白・左右（px）", "表のセルの、文字と罫線の間の左右の余白。0〜100。既定: 読みやすさ重視は 14、GitHub は 13。", StyleItemKind.Pixels, 0D, 100D, Cells, "padding-left", "padding-right")
            part.Number("size", "文字の大きさ（倍）", "表の文字の、本文の文字に対する大きさ。0.5〜5。既定: 1。", StyleItemKind.Scale, MinScale, MaxScale, ".markdown-body table", "font-size")
            part.Colors("border", "罫線の色", "セルの罫線の色。", "#d1d9e0", "#3d444d", Cells, "border-color")
            part.Colors("headerColor", "見出しの行の文字の色", "表の見出しの行（1 行目）の文字の色。", "本文と同じ", "本文と同じ", ".markdown-body table th", "color")
            part.Colors("headerBackground", "見出しの行の背景の色", "表の見出しの行の背景の色。", "読みやすさ重視は薄い灰色、GitHub はなし", "読みやすさ重視は暗い灰色、GitHub はなし", ".markdown-body table th", "background")
            part.Colors("evenBackground", "偶数行の背景の色", "見出しの行の後の、2・4・6… 行目の背景の色。", "#f6f8fa", "#151b23", ".markdown-body table tr:nth-child(2n)", "background")
            part.Choice("width", "幅", "表の幅。「本文の幅いっぱい」にすると、広い表は横にスクロールせず、セルの中で折り返す（PDF では効かない）。既定: 中身に合わせる（広い表は横にスクロールする）。",
                        ".markdown-body table", New StyleEditorChoice("full", "本文の幅いっぱい", "width", "100%", "display", "table"))
            Return part.Build("表")
        End Function

        Private Shared Function BuildCodeBlock() As StyleEditorPart
            Dim part As New PartBuilder("code")
            part.Font("font", "フォント（等幅）", "コードブロックと文中のコードの書体。既定: Consolas（日本語は、読みやすさ重視は BIZ UDゴシック）。", True,
                      ".markdown-body code, .markdown-body kbd, .markdown-body pre, .markdown-body samp, .markdown-body tt")
            part.Number("size", "文字の大きさ（倍）", "コードブロックの文字の、本文の文字に対する大きさ。0.5〜5。既定: 読みやすさ重視は 0.875、GitHub は 0.85。", StyleItemKind.Scale, MinScale, MaxScale, CodeBlock, "font-size")
            part.Number("lineHeight", "行間（倍）", "コードブロックの行の高さ。1〜3。既定: 読みやすさ重視は 1.6、GitHub は 1.45。", StyleItemKind.LineHeight, 1D, 3D, CodeBlock, "line-height")
            part.Colors("background", "背景の色", "コードブロックの背景の色。", "#f6f8fa", "#151b23", CodeBlock, "background")
            part.Number("border", "枠の太さ（px）", "コードブロックの枠の太さ。0 は枠なし。0〜20。既定: 0（枠なし）。", StyleItemKind.LineWidth, 0D, 20D, CodeBlock, "border")
            part.Colors("borderColor", "枠の色", "コードブロックの枠の色（枠の太さが 0 なら効かない）。", "文字の色", "文字の色", CodeBlock, "border-color")
            part.Number("padding", "内側の余白（px）", "コードブロックの、文字と枠の間の余白（上下左右）。0〜100。既定: 読みやすさ重視は上下 14・左右 16、GitHub は 16。", StyleItemKind.Pixels, 0D, 100D, CodeBlock, "padding")
            part.Number("radius", "角の丸み（px）", "コードブロックの角の丸みの半径。0 は角張る。0〜50。既定: 読みやすさ重視は 8、GitHub は 6。", StyleItemKind.Pixels, 0D, 50D, CodeBlock, "border-radius")
            part.Choice("wrap", "長い行", "コードブロックの、幅に入らない長い行の扱い（PDF では PDF の設定が効く）。既定: 折り返さない（横にスクロールする）。",
                        CodeBlock & ", " & CodeBlock & " > code",
                        New StyleEditorChoice("wrap", "折り返す", "white-space", "pre-wrap", "word-break", "break-all"),
                        New StyleEditorChoice("nowrap", "折り返さない", "white-space", "pre", "word-break", "normal"))
            Return part.Build("コードブロック")
        End Function

        Private Shared Function BuildInlineCode() As StyleEditorPart
            Dim part As New PartBuilder("inlineCode")
            Const Selector As String = ".markdown-body :not(pre) > code"
            part.Number("size", "文字の大きさ（倍）", "文中のコードの、まわりの文字に対する大きさ。0.5〜5。既定: 読みやすさ重視は 0.88、GitHub は 0.85。", StyleItemKind.Scale, MinScale, MaxScale, Selector, "font-size")
            part.Colors("color", "文字の色", "文中のコードの文字の色。", "本文と同じ", "本文と同じ", Selector, "color")
            part.Colors("background", "背景の色", "文中のコードの背景の色。", "薄い灰色", "暗い灰色", Selector, "background")
            part.Number("radius", "角の丸み（px）", "文中のコードの背景の角の丸みの半径。0〜50。既定: 読みやすさ重視は 4、GitHub は 6。", StyleItemKind.Pixels, 0D, 50D, Selector, "border-radius")
            Return part.Build("文中のコード")
        End Function

        Private Shared Function BuildQuote() As StyleEditorPart
            Dim part As New PartBuilder("quote")
            Const Selector As String = ".markdown-body blockquote"
            part.Number("size", "文字の大きさ（倍）", "引用の文字の、本文の文字に対する大きさ。0.5〜5。既定: 1。", StyleItemKind.Scale, MinScale, MaxScale, Selector, "font-size")
            part.Colors("color", "文字の色", "引用の文字の色。", "#59636e", "#9198a1", Selector, "color")
            part.Colors("background", "背景の色", "引用の背景の色。", "読みやすさ重視は #f6f8fa、GitHub はなし", "読みやすさ重視は #151b23、GitHub はなし", Selector, "background")
            part.Number("leftLine", "左の線の太さ（px）", "引用の左の縦の線の太さ。0 は線なし。0〜20。既定: 文字の 0.25 倍（4px ほど）。", StyleItemKind.LineWidth, 0D, 20D, Selector, "border-left")
            part.Colors("leftLineColor", "左の線の色", "引用の左の線の色。", "#d1d9e0", "#3d444d", Selector, "border-left-color")
            part.Number("padding.vertical", "内側の余白・上下（px）", "引用の、文字と背景の端の間の上下の余白。0〜100。既定: 読みやすさ重視は文字の 0.5 倍、GitHub は 0。", StyleItemKind.Pixels, 0D, 100D, Selector, "padding-top", "padding-bottom")
            part.Number("padding.horizontal", "内側の余白・左右（px）", "引用の、文字と左の線・背景の端の間の左右の余白。0〜100。既定: 文字の 1 倍（16px ほど）。", StyleItemKind.Pixels, 0D, 100D, Selector, "padding-left", "padding-right")
            Return part.Build("引用")
        End Function

        Private Shared Function BuildLink() As StyleEditorPart
            Dim part As New PartBuilder("link")
            Const Selector As String = ".markdown-body a"
            part.Colors("color", "文字の色", "リンクの文字の色。", "#0969da", "#4493f8", Selector, "color")
            part.Choice("underline", "下線", "リンクの下線。マウスを載せたときは、どちらでも引く。既定: 引かない。", Selector,
                        New StyleEditorChoice("underline", "引く", "text-decoration", "underline"),
                        New StyleEditorChoice("none", "引かない", "text-decoration", "none"))
            Return part.Build("リンク")
        End Function

    End Class

End Namespace
