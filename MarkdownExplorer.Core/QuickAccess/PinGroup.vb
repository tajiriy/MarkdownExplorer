Imports Microsoft.Data.Sqlite

Namespace QuickAccess

    ''' <summary>ピンのグループ（02 §4.2）と、その中のピン（並べた順）。</summary>
    Public NotInheritable Class PinGroup

        Friend Sub New(id As Long, name As String, collapsed As Boolean, pins As IReadOnlyList(Of Pin))
            Me.Id = id
            Me.Name = name
            Me.Collapsed = collapsed
            Me.Pins = pins
        End Sub

        Public ReadOnly Property Id As Long
        Public ReadOnly Property Name As String
        ''' <summary>サイドバーで折りたたんでいる。</summary>
        Public ReadOnly Property Collapsed As Boolean
        Public ReadOnly Property Pins As IReadOnlyList(Of Pin)

        Public Overrides Function ToString() As String
            Return Name
        End Function

    End Class

End Namespace
