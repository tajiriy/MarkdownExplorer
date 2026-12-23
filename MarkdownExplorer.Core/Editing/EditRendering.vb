Imports Markdig.Renderers
Imports Markdig.Renderers.Html
Imports Markdig.Renderers.Html.Inlines
Imports Markdig.Syntax
Imports Markdig.Syntax.Inlines
Imports MarkdownExplorer.Core.Documents

Namespace Editing

    ''' <summary>編集用に描いた本文（<see cref="EditRendering.Render"/>）。</summary>
    Public NotInheritable Class EditView

        Friend Sub New(html As String, map As EditMap)
            Me.Html = html
            Me.Map = map
        End Sub

        ''' <summary>表示してよい HTML の本文（サニタイズ済み。ランを包む span と、ブロック・ランの目印の属性を含む）。</summary>
        Public ReadOnly Property Html As String

        ''' <summary>ブロックとランの対応（目次も持つ）。</summary>
        Public ReadOnly Property Map As EditMap

    End Class

    ''' <summary>
    ''' 簡易編集の変換（02 §7.7、04 §7.4。M4-49・M4-49a）。編集用のパイプライン（行の中の要素にもソースの位置を付ける）で構文木を作り、ブロックとランの
    ''' 対応（<see cref="EditMap"/>）を作る。描くときは、ふつうの変換（<see cref="MarkdownConverter"/>）と同じ流れ（URL の書き換え・まとまりごとの描画と
    ''' サニタイズ）で、ブロックに <c>data-block</c> を付け、ランを <c>&lt;span class="edit-run" data-run="…"&gt;</c> で包み、段落の各行の始めと段落の終わりに
    ''' 空の <c>&lt;span class="edit-break" data-break="…"&gt;</c> を置く（M4-120）。見た目は、ふつうの変換と同じ。
    ''' どのスレッドから使ってもよい（UI スレッドからは呼ばない）。
    ''' </summary>
    Public NotInheritable Class EditRendering

        Private Sub New()
        End Sub

        ''' <summary>ランを包む span の class（ページのスクリプトが使う）。</summary>
        Public Const RunClass As String = "edit-run"

        ''' <summary>表のセルの文字のランに足す class（ページが Shift+Enter で改行させる。04 §7.4。M4-228）。</summary>
        Public Const CellRunClass As String = "edit-run-cell"

        ''' <summary>段落の中の行の目印の span の class（中身は空。M4-120。04 §7.4）。</summary>
        Public Const BreakClass As String = "edit-break"

        ''' <summary>
        ''' 編集用に描く。documentPath・allowExternalImages・hardLineBreaks は <see cref="MarkdownConverter.ToSafeDocument"/> と同じ。目印は新しく作る。
        ''' </summary>
        ''' <exception cref="DocumentTooComplexException">入れ子が深すぎる（Markdig の上限）。</exception>
        Public Shared Function Render(source As String, documentPath As String, allowExternalImages As Boolean, Optional hardLineBreaks As Boolean = False) As EditView
            If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
            Dim document As MarkdownDocument = MarkdownConverter.Parse(source, forEditing:=True)
            Dim token As String = NewToken()
            Dim map As EditMap = EditMap.Build(document, source, token, markBreaks:=True)
            ' 目印の属性・class は、この token で始まるものだけ残す（生の HTML が目印を名乗れないように。M4-287）
            Dim html As String = MarkdownConverter.SanitizeDocument(document, documentPath, allowExternalImages, hardLineBreaks, AddressOf Customize, editToken:=token)
            Return New EditView(html, map)
        End Function

        ''' <summary>
        ''' 描かずに対応だけを作る（文字の編集を終えたときの確かめ。04 §7.4）。token は今の目印（同じ形なら、ページの目印をそのまま使い続けるため）。
        ''' </summary>
        ''' <exception cref="DocumentTooComplexException">入れ子が深すぎる（Markdig の上限）。</exception>
        Public Shared Function Check(source As String, token As String) As EditMap
            If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
            If String.IsNullOrEmpty(token) Then Throw New ArgumentException("目印が空です。", NameOf(token))
            Return EditMap.Build(MarkdownConverter.Parse(source, forEditing:=True), source, token)
        End Function

        ''' <summary>推測できない目印（16 進の 8 文字。生の HTML に書いた属性と区別するため）。</summary>
        Friend Shared Function NewToken() As String
            Return Guid.NewGuid().ToString("N").Substring(0, 8)
        End Function

        ''' <summary>文字・行の中のコードの描き方を、ランを包むものにする。</summary>
        Private Shared Sub Customize(renderer As HtmlRenderer)
            Dim literal As LiteralInlineRenderer = renderer.ObjectRenderers.FindExact(Of LiteralInlineRenderer)()
            If literal IsNot Nothing Then renderer.ObjectRenderers.ReplaceOrAdd(Of LiteralInlineRenderer)(New RunLiteralRenderer(literal))
            Dim code As CodeInlineRenderer = renderer.ObjectRenderers.FindExact(Of CodeInlineRenderer)()
            If code IsNot Nothing Then renderer.ObjectRenderers.ReplaceOrAdd(Of CodeInlineRenderer)(New RunCodeRenderer(code))
            ' 表のセルの <br> もランに入る（M4-228）
            Dim html As HtmlInlineRenderer = renderer.ObjectRenderers.FindExact(Of HtmlInlineRenderer)()
            If html IsNot Nothing Then renderer.ObjectRenderers.ReplaceOrAdd(Of HtmlInlineRenderer)(New RunHtmlRenderer(html))
        End Sub

        ''' <summary>ランを開く <c>&lt;span&gt;</c> を書く（表のセルの文字のランには <see cref="CellRunClass"/> も付ける）。</summary>
        Private Shared Sub OpenRun(renderer As HtmlRenderer, mark As String, Optional cell As Boolean = False)
            renderer.Write("<span class=""" & RunClass & If(cell, " " & CellRunClass, "") & """ " & MarkdownConverter.RunAttribute & "=""").WriteEscape(mark).Write(""">")
        End Sub

        ''' <summary>ランの始め・終わりの印に合わせて、<c>&lt;span&gt;</c> を開いて inner で描き、閉じる（HTML を出さない描き方〔画像の alt など〕では包まない）。</summary>
        Private Shared Sub WriteInRun(renderer As HtmlRenderer, obj As Inline, inner As IMarkdownObjectRenderer)
            Dim html As Boolean = renderer.EnableHtmlForInline
            Dim mark As String = TryCast(obj.GetData(EditMap.RunStartKey), String)
            If html AndAlso mark IsNot Nothing Then OpenRun(renderer, mark, obj.GetData(EditMap.RunCellKey) IsNot Nothing)
            inner.Write(renderer, obj)
            If html AndAlso obj.GetData(EditMap.RunEndKey) IsNot Nothing Then renderer.Write("</span>")
        End Sub

        ''' <summary>ランの始めの印があれば <c>&lt;span&gt;</c> を開き、終わりの印があれば閉じる。</summary>
        Private NotInheritable Class RunLiteralRenderer
            Inherits HtmlObjectRenderer(Of LiteralInline)

            Private ReadOnly _inner As IMarkdownObjectRenderer

            Public Sub New(inner As IMarkdownObjectRenderer)
                _inner = inner
            End Sub

            Protected Overrides Sub Write(renderer As HtmlRenderer, obj As LiteralInline)
                WriteInRun(renderer, obj, _inner)
            End Sub

        End Class

        ''' <summary>行内の生の HTML（ランに入れた表のセルの <c>&lt;br&gt;</c>。M4-228）も、ランの始め・終わりなら <c>&lt;span&gt;</c> を開き・閉じる。</summary>
        Private NotInheritable Class RunHtmlRenderer
            Inherits HtmlObjectRenderer(Of HtmlInline)

            Private ReadOnly _inner As IMarkdownObjectRenderer

            Public Sub New(inner As IMarkdownObjectRenderer)
                _inner = inner
            End Sub

            Protected Overrides Sub Write(renderer As HtmlRenderer, obj As HtmlInline)
                WriteInRun(renderer, obj, _inner)
            End Sub

        End Class

        ''' <summary>コードのランは、<c>&lt;code&gt;</c> の中身を <c>&lt;span&gt;</c> で包む（ランでないコードは、もとの描き方）。</summary>
        Private NotInheritable Class RunCodeRenderer
            Inherits HtmlObjectRenderer(Of CodeInline)

            Private ReadOnly _inner As IMarkdownObjectRenderer

            Public Sub New(inner As IMarkdownObjectRenderer)
                _inner = inner
            End Sub

            Protected Overrides Sub Write(renderer As HtmlRenderer, obj As CodeInline)
                Dim mark As String = TryCast(obj.GetData(EditMap.RunStartKey), String)
                If mark Is Nothing OrElse Not renderer.EnableHtmlForInline Then
                    _inner.Write(renderer, obj)
                    Return
                End If
                renderer.Write("<code").WriteAttributes(obj).Write(">")
                OpenRun(renderer, mark)
                If renderer.EnableHtmlEscape Then
                    renderer.WriteEscape(obj.Content)
                Else
                    renderer.Write(obj.Content)
                End If
                renderer.Write("</span></code>")
            End Sub

        End Class

    End Class

End Namespace
