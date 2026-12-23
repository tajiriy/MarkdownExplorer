Imports Microsoft.Data.Sqlite

Namespace QuickAccess

    ''' <summary>そのパスは、もうほかのピンになっている（同じ場所は 1 つだけピン留めできる。02 §4.2。ピンの付け替え。M1-95）。</summary>
    Public NotInheritable Class PinAlreadyExistsException
        Inherits InvalidOperationException

        Public Sub New(path As String)
            MyBase.New("そのパスは、もうピン留めしています: " & path)
            Me.Path = path
        End Sub

        ''' <summary>もうピンになっているパス。</summary>
        Public ReadOnly Property Path As String

    End Class

End Namespace
