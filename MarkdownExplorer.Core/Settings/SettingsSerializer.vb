Imports Newtonsoft.Json
Imports Newtonsoft.Json.Converters

Namespace Settings

    ''' <summary>設定のファイルの中身が JSON として読めない、または形が違う。</summary>
    Public NotInheritable Class SettingsFormatException
        Inherits Exception

        Public Sub New(message As String, innerException As Exception)
            MyBase.New(message, innerException)
        End Sub

    End Class

    ''' <summary>設定（<see cref="AppSettings"/>）と JSON の文字列を相互に変換する。ファイルの読み書きは <see cref="SettingsStore"/>。</summary>
    Public NotInheritable Class SettingsSerializer

        Private Sub New()
        End Sub

        Private Shared ReadOnly JsonSettings As New JsonSerializerSettings With {
            .Formatting = Formatting.Indented,
            .ObjectCreationHandling = ObjectCreationHandling.Replace,
            .MissingMemberHandling = MissingMemberHandling.Ignore,
            .DateParseHandling = DateParseHandling.None,
            .Converters = New List(Of JsonConverter) From {New StringEnumConverter() With {.AllowIntegerValues = False}}}

        ''' <summary>JSON の文字列にする（人が読めるように字下げする）。</summary>
        Public Shared Function Serialize(settings As AppSettings) As String
            If settings Is Nothing Then Throw New ArgumentNullException(NameOf(settings))
            Return JsonConvert.SerializeObject(settings, JsonSettings)
        End Function

        ''' <summary>
        ''' JSON の文字列から読む。ない項目は既定値のままにする（リストは既定値に足さずに置き換える）。
        ''' </summary>
        ''' <exception cref="SettingsFormatException">JSON として読めない、または形が違う。</exception>
        Public Shared Function Deserialize(json As String) As AppSettings
            If json Is Nothing Then Throw New ArgumentNullException(NameOf(json))
            Dim settings As AppSettings
            Try
                settings = JsonConvert.DeserializeObject(Of AppSettings)(json, JsonSettings)
            Catch ex As JsonException
                Throw New SettingsFormatException("設定のファイルを読めません: " & ex.Message, ex)
            End Try
            If settings Is Nothing Then Throw New SettingsFormatException("設定のファイルが空です。", Nothing)
            settings.Normalize()
            Return settings
        End Function

    End Class

End Namespace
