Imports Newtonsoft.Json
Imports Newtonsoft.Json.Serialization

Namespace QuickAccess

    ''' <summary>
    ''' ピン・グループの書き出しの形（02 §4.2 のエクスポート・インポートと、自動バックアップ。04 §11、M1-77）。JSON にする。
    ''' </summary>
    Public NotInheritable Class PinExport

        ''' <summary>この版が書く形の版。</summary>
        Public Const CurrentVersion As Integer = 1

        Public Property Version As Integer = CurrentVersion

        ''' <summary>書き出した日時（UTC）。</summary>
        Public Property ExportedAt As DateTime

        ''' <summary>グループ（並べた順）。</summary>
        Public Property Groups As New List(Of PinExportGroup)()

        ''' <summary>グループとピンから作る。</summary>
        Public Shared Function FromGroups(groups As IEnumerable(Of PinGroup), exportedAt As DateTime) As PinExport
            If groups Is Nothing Then Throw New ArgumentNullException(NameOf(groups))
            Return New PinExport With {
                .ExportedAt = exportedAt,
                .Groups = groups.Select(Function(group) New PinExportGroup With {
                    .Name = group.Name,
                    .Collapsed = group.Collapsed,
                    .Pins = group.Pins.Select(Function(pin) New PinExportItem With {
                        .Path = pin.Path,
                        .Alias = pin.Alias,
                        .IsFolder = pin.IsFolder,
                        .CreatedAt = pin.CreatedAt}).ToList()}).ToList()}
        End Function

    End Class

    ''' <summary>書き出したグループ。</summary>
    Public NotInheritable Class PinExportGroup
        Public Property Name As String
        Public Property Collapsed As Boolean
        ''' <summary>ピン（並べた順）。</summary>
        Public Property Pins As New List(Of PinExportItem)()
    End Class

    ''' <summary>書き出したピン。</summary>
    Public NotInheritable Class PinExportItem
        Public Property Path As String
        ''' <summary>別名（なければ Nothing）。</summary>
        Public Property [Alias] As String
        Public Property IsFolder As Boolean
        ''' <summary>ピン留めした日時（UTC）。</summary>
        Public Property CreatedAt As DateTime
    End Class

    ''' <summary>書き出した JSON が読めない（壊れている、この版より新しい形、必要な項目がない）。</summary>
    Public NotInheritable Class PinExportFormatException
        Inherits Exception

        Public Sub New(message As String, Optional innerException As Exception = Nothing)
            MyBase.New(message, innerException)
        End Sub

    End Class

    ''' <summary>ピン・グループの書き出しの JSON（キャメルケース、字下げあり、日時は UTC の ISO 8601）。</summary>
    Public NotInheritable Class PinExportSerializer

        Private Sub New()
        End Sub

        Private Shared ReadOnly Settings As New JsonSerializerSettings With {
            .ContractResolver = New CamelCasePropertyNamesContractResolver(),
            .Formatting = Formatting.Indented,
            .DateTimeZoneHandling = DateTimeZoneHandling.Utc,
            .DateParseHandling = DateParseHandling.DateTime,
            .MissingMemberHandling = MissingMemberHandling.Ignore,
            .NullValueHandling = NullValueHandling.Ignore
        }

        Public Shared Function Serialize(export As PinExport) As String
            If export Is Nothing Then Throw New ArgumentNullException(NameOf(export))
            Return JsonConvert.SerializeObject(export, Settings)
        End Function

        ''' <summary>JSON を読む。グループの名前とピンのパスがあることを確かめ、別名の空は外す。</summary>
        ''' <exception cref="PinExportFormatException">読めない。</exception>
        Public Shared Function Deserialize(json As String) As PinExport
            If json Is Nothing Then Throw New ArgumentNullException(NameOf(json))
            Dim export As PinExport
            Try
                export = JsonConvert.DeserializeObject(Of PinExport)(json, Settings)
            Catch ex As JsonException
                Throw New PinExportFormatException("ピンの書き出しの JSON を読めません: " & ex.Message, ex)
            End Try
            If export Is Nothing Then Throw New PinExportFormatException("ピンの書き出しの JSON が空です。")
            If export.Version > PinExport.CurrentVersion Then
                Throw New PinExportFormatException("この版より新しい形（版 " & export.Version.ToString(Globalization.CultureInfo.InvariantCulture) & "）です。")
            End If
            If export.Groups Is Nothing Then export.Groups = New List(Of PinExportGroup)()
            For Each group As PinExportGroup In export.Groups
                If group Is Nothing OrElse String.IsNullOrWhiteSpace(group.Name) Then Throw New PinExportFormatException("名前のないグループがあります。")
                If group.Pins Is Nothing Then group.Pins = New List(Of PinExportItem)()
                For Each pin As PinExportItem In group.Pins
                    If pin Is Nothing OrElse String.IsNullOrEmpty(pin.Path) Then Throw New PinExportFormatException("パスのないピンがあります（グループ「" & group.Name & "」）。")
                    If String.IsNullOrWhiteSpace(pin.Alias) Then pin.Alias = Nothing
                Next
            Next
            Return export
        End Function

    End Class

End Namespace
