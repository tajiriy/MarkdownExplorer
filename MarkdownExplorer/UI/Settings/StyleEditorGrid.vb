Imports System.ComponentModel
Imports System.Drawing.Design
Imports System.Globalization
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Viewer

''' <summary>
''' スタイルエディタの 1 つの部位を PropertyGrid に出すもの（03 §3.4・04 §7.5。M4-140）。部位の項目（<see cref="StyleEditorCatalog"/>）を、一覧の順のまま
''' <see cref="StyleItemDescriptor"/> にして出す（PropertyGrid は並べ替えない設定にする）。値はウィンドウの <see cref="StyleEditorValues"/> に直接書き、書いたら
''' changed を呼ぶ。
''' </summary>
Friend NotInheritable Class StylePartView
    Implements ICustomTypeDescriptor

    Private ReadOnly _part As StyleEditorPart
    Private ReadOnly _properties As PropertyDescriptorCollection

    Friend Sub New(part As StyleEditorPart, values As StyleEditorValues, changed As Action(Of StyleEditorItem))
        If part Is Nothing Then Throw New ArgumentNullException(NameOf(part))
        _part = part
        Dim descriptors As New List(Of PropertyDescriptor)()
        For Each item As StyleEditorItem In part.Items
            descriptors.Add(New StyleItemDescriptor(item, values, changed))
        Next
        _properties = New PropertyDescriptorCollection(descriptors.ToArray(), True)
    End Sub

    ''' <summary>出している部位。</summary>
    Friend ReadOnly Property Part As StyleEditorPart
        Get
            Return _part
        End Get
    End Property

    Public Function GetAttributes() As AttributeCollection Implements ICustomTypeDescriptor.GetAttributes
        Return AttributeCollection.Empty
    End Function

    Public Function GetClassName() As String Implements ICustomTypeDescriptor.GetClassName
        Return Nothing
    End Function

    Public Function GetComponentName() As String Implements ICustomTypeDescriptor.GetComponentName
        Return _part.Name
    End Function

    Public Function GetConverter() As TypeConverter Implements ICustomTypeDescriptor.GetConverter
        Return Nothing
    End Function

    Public Function GetDefaultEvent() As EventDescriptor Implements ICustomTypeDescriptor.GetDefaultEvent
        Return Nothing
    End Function

    Public Function GetDefaultProperty() As PropertyDescriptor Implements ICustomTypeDescriptor.GetDefaultProperty
        Return Nothing
    End Function

    Public Function GetEditor(editorBaseType As Type) As Object Implements ICustomTypeDescriptor.GetEditor
        Return Nothing
    End Function

    Public Function GetEvents() As EventDescriptorCollection Implements ICustomTypeDescriptor.GetEvents
        Return EventDescriptorCollection.Empty
    End Function

    Public Function GetEvents(attributes() As Attribute) As EventDescriptorCollection Implements ICustomTypeDescriptor.GetEvents
        Return EventDescriptorCollection.Empty
    End Function

    Public Function GetProperties() As PropertyDescriptorCollection Implements ICustomTypeDescriptor.GetProperties
        Return _properties
    End Function

    Public Function GetProperties(attributes() As Attribute) As PropertyDescriptorCollection Implements ICustomTypeDescriptor.GetProperties
        Return _properties
    End Function

    Public Function GetPropertyOwner(pd As PropertyDescriptor) As Object Implements ICustomTypeDescriptor.GetPropertyOwner
        Return Me
    End Function

End Class

''' <summary>
''' スタイルエディタの 1 つの項目（PropertyGrid の 1 行。03 §3.4）。色は <see cref="Color"/>（空は <see cref="Color.Empty"/>）として色の選択で、ほかは文字として
''' 出す（数は項目の桁、フォントはインストールされているフォントを候補に、選択肢は一覧から）。既定（値なし）は空で出し、値があれば太字にする
''' （<see cref="ShouldSerializeValue"/>）。受け付けない値は <see cref="FormatException"/>（PropertyGrid がわけを出して、入力欄に戻す）。
''' </summary>
Friend NotInheritable Class StyleItemDescriptor
    Inherits PropertyDescriptor

    Private Shared ReadOnly ColorEditorInstance As New StyleColorEditor()

    Private ReadOnly _item As StyleEditorItem
    Private ReadOnly _values As StyleEditorValues
    Private ReadOnly _changed As Action(Of StyleEditorItem)
    Private ReadOnly _converter As TypeConverter

    Friend Sub New(item As StyleEditorItem, values As StyleEditorValues, changed As Action(Of StyleEditorItem))
        MyBase.New(item.Id, Nothing)
        _item = item
        _values = values
        _changed = changed
        Select Case item.Kind
            Case StyleItemKind.Color
                _converter = New StyleColorConverter()
            Case StyleItemKind.Font, StyleItemKind.MonospaceFont
                _converter = New StyleFontConverter()
            Case StyleItemKind.Choice
                _converter = New StyleChoiceConverter(item)
            Case Else
                _converter = New StringConverter()
        End Select
    End Sub

    ''' <summary>この行の項目。</summary>
    Friend ReadOnly Property Item As StyleEditorItem
        Get
            Return _item
        End Get
    End Property

    Public Overrides ReadOnly Property DisplayName As String
        Get
            Return _item.Name
        End Get
    End Property

    Public Overrides ReadOnly Property Description As String
        Get
            Return _item.Description
        End Get
    End Property

    Public Overrides ReadOnly Property Category As String
        Get
            Return ""
        End Get
    End Property

    Public Overrides ReadOnly Property ComponentType As Type
        Get
            Return GetType(StylePartView)
        End Get
    End Property

    Public Overrides ReadOnly Property IsReadOnly As Boolean
        Get
            Return False
        End Get
    End Property

    Public Overrides ReadOnly Property PropertyType As Type
        Get
            Return If(_item.Kind = StyleItemKind.Color, GetType(Color), GetType(String))
        End Get
    End Property

    Public Overrides ReadOnly Property Converter As TypeConverter
        Get
            Return _converter
        End Get
    End Property

    Public Overrides Function GetEditor(editorBaseType As Type) As Object
        If _item.Kind = StyleItemKind.Color AndAlso editorBaseType Is GetType(UITypeEditor) Then Return ColorEditorInstance
        Return MyBase.GetEditor(editorBaseType)
    End Function

    Public Overrides Function CanResetValue(component As Object) As Boolean
        Return _values.HasValue(_item)
    End Function

    Public Overrides Sub ResetValue(component As Object)
        If Not _values.HasValue(_item) Then Return
        _values.Reset(_item)
        Notify(component)
    End Sub

    ''' <summary>値があれば（既定でなければ）True。PropertyGrid は、True の値を太字で出す。</summary>
    Public Overrides Function ShouldSerializeValue(component As Object) As Boolean
        Return _values.HasValue(_item)
    End Function

    Public Overrides Function GetValue(component As Object) As Object
        Select Case _item.Kind
            Case StyleItemKind.Color
                Dim stored As StyleColor? = _values.GetColor(_item)
                Return If(stored.HasValue, Color.FromArgb(stored.Value.A, stored.Value.R, stored.Value.G, stored.Value.B), Color.Empty)
            Case StyleItemKind.Font, StyleItemKind.MonospaceFont
                Return If(_values.GetText(_item), "")
            Case StyleItemKind.Choice
                Dim choice As StyleEditorChoice = _item.FindChoice(_values.GetText(_item))
                Return If(choice Is Nothing, "", choice.Name)
            Case Else
                Dim number As Decimal? = _values.GetNumber(_item)
                Return If(number.HasValue, StyleValueText.FormatNumber(number.Value, _item.DecimalPlaces), "")
        End Select
    End Function

    Public Overrides Sub SetValue(component As Object, value As Object)
        Select Case _item.Kind
            Case StyleItemKind.Color
                Dim picked As Color = If(TypeOf value Is Color, DirectCast(value, Color), Color.Empty)
                _values.SetColor(_item, If(picked.IsEmpty, CType(Nothing, StyleColor?), New StyleColor(picked.R, picked.G, picked.B, picked.A)))
            Case StyleItemKind.Font, StyleItemKind.MonospaceFont
                Dim problem As String = Nothing
                Dim name As String = ViewerFont.ValidateFamily(TryCast(value, String), problem)
                If problem IsNot Nothing Then Throw New FormatException(problem)
                _values.SetText(_item, name)
            Case StyleItemKind.Choice
                Dim text As String = If(TryCast(value, String), "")
                Dim choice As StyleEditorChoice = _item.Choices.FirstOrDefault(Function(candidate) candidate.Name = text)
                If choice Is Nothing AndAlso text.Length > 0 Then Throw New FormatException("一覧から選んでください。")
                _values.SetText(_item, If(choice Is Nothing, Nothing, choice.Key))
            Case Else
                _values.SetNumber(_item, ParseNumber(TryCast(value, String)))
        End Select
        Notify(component)
    End Sub

    Private Sub Notify(component As Object)
        OnValueChanged(component, EventArgs.Empty)
        If _changed IsNot Nothing Then _changed(_item)
    End Sub

    ''' <summary>
    ''' 打った数を読む（空なら Nothing。全角も受け、後ろの単位〔項目の単位〕は省いてよい。<see cref="StyleValueText.ParseTypedNumber"/>）。数でなければ
    ''' <see cref="FormatException"/>。範囲に収めるのは値の側（<see cref="StyleEditorValues.SetNumber"/>）。
    ''' </summary>
    Private Function ParseNumber(text As String) As Decimal?
        If StyleValueText.ToHalfWidth(text).Trim().Length = 0 Then Return Nothing
        Dim parsed As Decimal? = StyleValueText.ParseTypedNumber(text, _item.UnitText)
        If Not parsed.HasValue Then
            Throw New FormatException("数を入れてください（" & StyleValueText.FormatNumber(_item.Minimum, _item.DecimalPlaces) & "〜" &
                                      StyleValueText.FormatNumber(_item.Maximum, _item.DecimalPlaces) & _item.UnitText & "。空にすると既定に戻ります）。")
        End If
        Return parsed
    End Function

End Class

''' <summary>色の項目の文字との行き来（02 §7.8.1 の「値」。空は既定）。読めない文字は <see cref="FormatException"/>。</summary>
Friend NotInheritable Class StyleColorConverter
    Inherits TypeConverter

    Public Overrides Function CanConvertFrom(context As ITypeDescriptorContext, sourceType As Type) As Boolean
        Return sourceType Is GetType(String) OrElse MyBase.CanConvertFrom(context, sourceType)
    End Function

    Public Overrides Function CanConvertTo(context As ITypeDescriptorContext, destinationType As Type) As Boolean
        Return destinationType Is GetType(String) OrElse MyBase.CanConvertTo(context, destinationType)
    End Function

    Public Overrides Function ConvertFrom(context As ITypeDescriptorContext, culture As CultureInfo, value As Object) As Object
        Dim text As String = TryCast(value, String)
        If text Is Nothing Then Return MyBase.ConvertFrom(context, culture, value)
        ' 全角で打った「＃ｆｆ８８００」なども受ける
        text = StyleValueText.ToHalfWidth(text)
        If text.Trim().Length = 0 Then Return Color.Empty
        Dim parsed As StyleColor
        If Not StyleValueText.TryParseColor(text, parsed) Then
            Throw New FormatException("色は #rrggbb（#rgb・rgb()・rgba()・transparent も使えます）で入れてください。空にすると既定に戻ります。")
        End If
        Return Color.FromArgb(parsed.A, parsed.R, parsed.G, parsed.B)
    End Function

    Public Overrides Function ConvertTo(context As ITypeDescriptorContext, culture As CultureInfo, value As Object, destinationType As Type) As Object
        If destinationType Is GetType(String) Then
            If Not TypeOf value Is Color Then Return ""
            Dim shown As Color = DirectCast(value, Color)
            If shown.IsEmpty Then Return ""
            Return StyleValueText.FormatColor(New StyleColor(shown.R, shown.G, shown.B, shown.A))
        End If
        Return MyBase.ConvertTo(context, culture, value, destinationType)
    End Function

End Class

''' <summary>色の選択（▼）。既定（<see cref="Color.Empty"/>）のときは見本の色を塗らない。</summary>
Friend NotInheritable Class StyleColorEditor
    Inherits ColorEditor

    Public Overrides Sub PaintValue(e As PaintValueEventArgs)
        If TypeOf e.Value Is Color AndAlso DirectCast(e.Value, Color).IsEmpty Then Return
        MyBase.PaintValue(e)
    End Sub

End Class

''' <summary>フォントの項目の候補（インストールされているフォント。一覧を作り終えていなければ空。打っても入れられる）。</summary>
Friend NotInheritable Class StyleFontConverter
    Inherits StringConverter

    Public Overrides Function GetStandardValuesSupported(context As ITypeDescriptorContext) As Boolean
        Return True
    End Function

    Public Overrides Function GetStandardValuesExclusive(context As ITypeDescriptorContext) As Boolean
        Return False
    End Function

    Public Overrides Function GetStandardValues(context As ITypeDescriptorContext) As StandardValuesCollection
        Dim names As Task(Of IReadOnlyList(Of String)) = FontChoice.NamesAsync()
        If names.Status <> TaskStatus.RanToCompletion Then Return New StandardValuesCollection(New String() {})
        Return New StandardValuesCollection(names.Result.ToArray())
    End Function

End Class

''' <summary>選択肢の項目の候補（空〔既定〕と、選択肢の名前。一覧からだけ選べる）。</summary>
Friend NotInheritable Class StyleChoiceConverter
    Inherits StringConverter

    Private ReadOnly _names As String()

    Friend Sub New(item As StyleEditorItem)
        _names = {""}.Concat(item.Choices.Select(Function(choice) choice.Name)).ToArray()
    End Sub

    Public Overrides Function GetStandardValuesSupported(context As ITypeDescriptorContext) As Boolean
        Return True
    End Function

    Public Overrides Function GetStandardValuesExclusive(context As ITypeDescriptorContext) As Boolean
        Return True
    End Function

    Public Overrides Function GetStandardValues(context As ITypeDescriptorContext) As StandardValuesCollection
        Return New StandardValuesCollection(_names)
    End Function

End Class
