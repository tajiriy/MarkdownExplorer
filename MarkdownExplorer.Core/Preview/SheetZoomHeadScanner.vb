Imports System.Collections.Concurrent
Imports System.Collections.ObjectModel
Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Xml
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging

Namespace Preview

    Partial Public NotInheritable Class SheetZoom

        ''' <summary>先頭の書き換え 1 つ（Offset から RemoveLength バイトを Insert に替える）。</summary>
        Private NotInheritable Class HeadEdit

            Public Sub New(offset As Integer, removeLength As Integer, insert As String)
                Me.Offset = offset
                Me.RemoveLength = removeLength
                Me.Insert = Encoding.ASCII.GetBytes(insert)
            End Sub

            Public ReadOnly Property Offset As Integer
            Public ReadOnly Property RemoveLength As Integer
            Public ReadOnly Property Insert As Byte()

        End Class

        ''' <summary>読んだ開始タグ（位置はバイトの位置）。</summary>
        Private NotInheritable Class StartTag
            Public Property Start As Integer
            Public Property NameEnd As Integer
            Public Property Finish As Integer
            Public Property Name As String
            Public Property IsEmpty As Boolean
            ''' <summary>属性 zoomScale の値の始まりと終わり（なければ -1）。</summary>
            Public Property ZoomValueStart As Integer = -1
            Public Property ZoomValueEnd As Integer = -1

            Public ReadOnly Property Prefix As String
                Get
                    Dim colon As Integer = Name.IndexOf(":"c)
                    Return If(colon < 0, "", Name.Substring(0, colon + 1))
                End Get
            End Property

            Public ReadOnly Property LocalName As String
                Get
                    Return Name.Substring(Name.IndexOf(":"c) + 1)
                End Get
            End Property
        End Class

        ''' <summary>
        ''' シートの部品の先頭を、バイトを 1 文字ずつ（Latin-1 として）読んで、倍率の書き換えを探す（04 §8）。UTF-8 の多バイトの文字は 0x80 以上のバイトなので、
        ''' 区切り（<c>&lt;</c>・<c>&gt;</c>・引用符・空白）と取り違えない。コメント・処理命令・CDATA・属性の値の中の <c>&gt;</c> は飛ばす。
        ''' </summary>
        Private NotInheritable Class SheetHeadScanner

            Private ReadOnly _bytes As Byte()
            Private ReadOnly _length As Integer
            Private ReadOnly _zoom As String
            Private _position As Integer

            Public Sub New(bytes As Byte(), length As Integer, percent As Integer)
                _bytes = bytes
                _length = length
                _zoom = percent.ToString(CultureInfo.InvariantCulture)
            End Sub

            ''' <summary>書き換え（見つからない・UTF-8 でないなら Nothing）。</summary>
            Public Function FindEdits() As List(Of HeadEdit)
                If Not SkipPrologue() Then Return Nothing
                Dim root As StartTag = ReadStartTag()
                If root Is Nothing OrElse root.IsEmpty Then Return Nothing
                Dim before As StartTag = Nothing
                Do
                    If Not SkipToMarkup() Then Return Nothing
                    If At("</") Then
                        ' 根の終わり（子に sheetViews も、その後ろの要素もない）
                        Return New List(Of HeadEdit) From {New HeadEdit(_position, 0, NewSheetViews(If(before, root).Prefix))}
                    End If
                    Dim child As StartTag = ReadStartTag()
                    If child Is Nothing Then Return Nothing
                    Select Case child.LocalName
                        Case "sheetPr", "dimension"
                            before = child
                            If Not child.IsEmpty AndAlso Not SkipElementContent() Then Return Nothing
                        Case "sheetViews"
                            Return SheetViewEdits(child)
                        Case Else
                            ' sheetViews がない: sheetPr・dimension の後（この要素の前）に足す
                            Return New List(Of HeadEdit) From {New HeadEdit(child.Start, 0, NewSheetViews(If(before, child).Prefix))}
                    End Select
                Loop
            End Function

            ''' <summary>sheetViews の子のすべての sheetView の zoomScale を替える（sheetView がなければ足す）。</summary>
            Private Function SheetViewEdits(sheetViews As StartTag) As List(Of HeadEdit)
                Dim prefix As String = sheetViews.Prefix
                If sheetViews.IsEmpty Then
                    Return New List(Of HeadEdit) From {New HeadEdit(sheetViews.Start, sheetViews.Finish - sheetViews.Start, NewSheetViews(prefix))}
                End If
                Dim edits As New List(Of HeadEdit)()
                Do
                    If Not SkipToMarkup() Then Return Nothing
                    If At("</") Then
                        If edits.Count = 0 Then edits.Add(New HeadEdit(_position, 0, NewSheetView(prefix)))
                        Return If(SkipEndTag(), edits, Nothing)
                    End If
                    Dim child As StartTag = ReadStartTag()
                    If child Is Nothing Then Return Nothing
                    If child.LocalName = "sheetView" Then
                        If child.ZoomValueStart >= 0 Then
                            edits.Add(New HeadEdit(child.ZoomValueStart, child.ZoomValueEnd - child.ZoomValueStart, _zoom))
                        Else
                            edits.Add(New HeadEdit(child.NameEnd, 0, " zoomScale=""" & _zoom & """"))
                        End If
                    End If
                    If Not child.IsEmpty AndAlso Not SkipElementContent() Then Return Nothing
                Loop
            End Function

            Private Function NewSheetViews(prefix As String) As String
                Return "<" & prefix & "sheetViews>" & NewSheetView(prefix) & "</" & prefix & "sheetViews>"
            End Function

            Private Function NewSheetView(prefix As String) As String
                Return "<" & prefix & "sheetView workbookViewId=""0"" zoomScale=""" & _zoom & """/>"
            End Function

            ''' <summary>
            ''' 根の開始タグの前（BOM・XML 宣言・コメント・処理命令・空白）を飛ばす。UTF-16（BOM・0 のバイト）・UTF-8 でない <c>encoding</c> の宣言・DOCTYPE なら False。
            ''' </summary>
            Private Function SkipPrologue() As Boolean
                If _length >= 2 AndAlso ((_bytes(0) = &HFF AndAlso _bytes(1) = &HFE) OrElse (_bytes(0) = &HFE AndAlso _bytes(1) = &HFF)) Then Return False
                If _length >= 3 AndAlso _bytes(0) = &HEF AndAlso _bytes(1) = &HBB AndAlso _bytes(2) = &HBF Then _position = 3
                If _length >= _position + 2 AndAlso (_bytes(_position) = 0 OrElse _bytes(_position + 1) = 0) Then Return False
                Do
                    SkipWhitespace()
                    If _position >= _length Then Return False
                    If At("<?") Then
                        Dim start As Integer = _position
                        If Not SkipPast("?>") Then Return False
                        Dim instruction As String = TextOf(start, _position)
                        If instruction.StartsWith("<?xml", StringComparison.Ordinal) AndAlso instruction.Length > 5 AndAlso (IsWhitespace(AscW(instruction(5))) OrElse instruction(5) = "?"c) Then
                            Dim declared As Match = EncodingDeclaration.Match(instruction)
                            If declared.Success AndAlso Not IsUtf8(declared.Groups(2).Value) Then Return False
                        End If
                    ElseIf At("<!--") Then
                        If Not SkipPast("-->") Then Return False
                    ElseIf At("<") AndAlso Not At("<!") Then
                        Return True
                    Else
                        Return False
                    End If
                Loop
            End Function

            Private Shared Function IsUtf8(name As String) As Boolean
                Dim trimmed As String = name.Trim()
                Return String.Equals(trimmed, "utf-8", StringComparison.OrdinalIgnoreCase) OrElse String.Equals(trimmed, "utf8", StringComparison.OrdinalIgnoreCase)
            End Function

            ''' <summary>次のタグ（コメント・処理命令・CDATA は飛ばす）の <c>&lt;</c> まで進む。見つからなければ False。</summary>
            Private Function SkipToMarkup() As Boolean
                Do
                    While _position < _length AndAlso _bytes(_position) <> AscW("<"c)
                        _position += 1
                    End While
                    If _position >= _length Then Return False
                    If At("<!--") Then
                        If Not SkipPast("-->") Then Return False
                    ElseIf At("<![CDATA[") Then
                        If Not SkipPast("]]>") Then Return False
                    ElseIf At("<?") Then
                        If Not SkipPast("?>") Then Return False
                    ElseIf At("<!") Then
                        Return False
                    Else
                        Return True
                    End If
                Loop
            End Function

            ''' <summary>
            ''' 開始タグを読む（<c>&lt;</c> から <c>&gt;</c> の後まで進む）。属性 zoomScale の値の位置も覚える。途中で終わる・形が違うなら Nothing。
            ''' </summary>
            Private Function ReadStartTag() As StartTag
                Dim tag As New StartTag With {.Start = _position}
                _position += 1
                Dim nameStart As Integer = _position
                While _position < _length AndAlso Not IsWhitespace(_bytes(_position)) AndAlso _bytes(_position) <> AscW("/"c) AndAlso _bytes(_position) <> AscW(">"c)
                    _position += 1
                End While
                If _position >= _length OrElse _position = nameStart Then Return Nothing
                tag.NameEnd = _position
                tag.Name = TextOf(nameStart, _position)
                Do
                    SkipWhitespace()
                    If _position >= _length Then Return Nothing
                    If At("/>") Then
                        tag.IsEmpty = True
                        _position += 2
                        tag.Finish = _position
                        Return tag
                    End If
                    If At(">") Then
                        _position += 1
                        tag.Finish = _position
                        Return tag
                    End If
                    Dim attributeStart As Integer = _position
                    While _position < _length AndAlso Not IsWhitespace(_bytes(_position)) AndAlso _bytes(_position) <> AscW("="c) AndAlso
                          _bytes(_position) <> AscW(">"c) AndAlso _bytes(_position) <> AscW("/"c)
                        _position += 1
                    End While
                    If _position = attributeStart Then Return Nothing
                    Dim attributeName As String = TextOf(attributeStart, _position)
                    SkipWhitespace()
                    If Not At("=") Then Return Nothing
                    _position += 1
                    SkipWhitespace()
                    If _position >= _length Then Return Nothing
                    Dim quote As Byte = _bytes(_position)
                    If quote <> AscW(""""c) AndAlso quote <> AscW("'"c) Then Return Nothing
                    _position += 1
                    Dim valueStart As Integer = _position
                    While _position < _length AndAlso _bytes(_position) <> quote
                        _position += 1
                    End While
                    If _position >= _length Then Return Nothing
                    If attributeName = "zoomScale" Then
                        tag.ZoomValueStart = valueStart
                        tag.ZoomValueEnd = _position
                    End If
                    _position += 1
                Loop
            End Function

            ''' <summary>終了タグを読む（<c>&lt;/</c> から <c>&gt;</c> の後まで進む）。</summary>
            Private Function SkipEndTag() As Boolean
                While _position < _length AndAlso _bytes(_position) <> AscW(">"c)
                    _position += 1
                End While
                If _position >= _length Then Return False
                _position += 1
                Return True
            End Function

            ''' <summary>開始タグを読んだ要素の中身と終了タグを飛ばす（入れ子を数える）。</summary>
            Private Function SkipElementContent() As Boolean
                Dim depth As Integer = 1
                Do
                    If Not SkipToMarkup() Then Return False
                    If At("</") Then
                        If Not SkipEndTag() Then Return False
                        depth -= 1
                        If depth = 0 Then Return True
                    Else
                        Dim tag As StartTag = ReadStartTag()
                        If tag Is Nothing Then Return False
                        If Not tag.IsEmpty Then depth += 1
                    End If
                Loop
            End Function

            Private Function SkipPast(text As String) As Boolean
                While _position < _length
                    If At(text) Then
                        _position += text.Length
                        Return True
                    End If
                    _position += 1
                End While
                Return False
            End Function

            Private Sub SkipWhitespace()
                While _position < _length AndAlso IsWhitespace(_bytes(_position))
                    _position += 1
                End While
            End Sub

            ''' <summary>今の位置が text（ASCII）で始まるか。</summary>
            Private Function At(text As String) As Boolean
                If _position + text.Length > _length Then Return False
                For index As Integer = 0 To text.Length - 1
                    If _bytes(_position + index) <> AscW(text(index)) Then Return False
                Next
                Return True
            End Function

            ''' <summary>start から finish の前までのバイトを、1 バイト 1 文字（Latin-1）の文字列にする。</summary>
            Private Function TextOf(start As Integer, finish As Integer) As String
                Dim chars(finish - start - 1) As Char
                For index As Integer = 0 To chars.Length - 1
                    chars(index) = ChrW(_bytes(start + index))
                Next
                Return New String(chars)
            End Function

            Private Shared Function IsWhitespace(value As Integer) As Boolean
                Return value = &H20 OrElse value = &H9 OrElse value = &HD OrElse value = &HA
            End Function

        End Class

    End Class

End Namespace
