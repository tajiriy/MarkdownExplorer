Imports System.Text

Namespace Platform

    ''' <summary>
    ''' 割り当てたドライブ（<c>Z:\</c>）と、その共有（<c>\\server\share</c>）の表記の読み替え（07 §1 #71、M1-91）。利用を記録するパスの表記を、索引のルートの
    ''' 表記にそろえるために使う（<see cref="Core.QuickAccess.UsagePolicy.ResolvePath"/>）。WNetGetConnection はネットワークを引くことがあるので、UI スレッドからは呼ばない。
    ''' </summary>
    Friend NotInheritable Class NetworkDriveNotation

        Private Sub New()
        End Sub

        ''' <summary>
        ''' path のほかの表記。割り当てたドライブのパスなら共有の表記、共有のパスなら、それを割り当てたドライブの表記（複数のドライブに割り当てていれば
        ''' そのすべて）。どちらでもなければ空。読み替えられないとき（割り当てていない、問い合わせに失敗した）も空。
        ''' </summary>
        Friend Shared Function Alternatives(path As String) As IEnumerable(Of String)
            Dim result As New List(Of String)()
            If String.IsNullOrEmpty(path) Then Return result
            If path.Length >= 2 AndAlso path(1) = ":"c AndAlso Char.IsLetter(path(0)) Then
                Dim remote As String = RemoteNameOf(path.Substring(0, 2))
                If remote Is Nothing Then Return result
                Dim rest As String = path.Substring(2).TrimStart("\"c)
                result.Add(If(rest.Length = 0, remote, remote & "\" & rest))
            ElseIf path.StartsWith("\\", StringComparison.Ordinal) Then
                For Each drive As IO.DriveInfo In IO.DriveInfo.GetDrives()
                    If drive.DriveType <> IO.DriveType.Network Then Continue For
                    Dim letter As String = drive.Name.Substring(0, 2)
                    Dim remote As String = RemoteNameOf(letter)
                    If remote Is Nothing Then Continue For
                    If path.Equals(remote, StringComparison.OrdinalIgnoreCase) Then
                        result.Add(letter & "\")
                    ElseIf path.StartsWith(remote & "\", StringComparison.OrdinalIgnoreCase) Then
                        result.Add(letter & path.Substring(remote.Length))
                    End If
                Next
            End If
            Return result
        End Function

        ''' <summary>ドライブ（<c>Z:</c>）を割り当てた共有の名前（末尾の区切りなし）。割り当てていない・分からないときは Nothing。</summary>
        Private Shared Function RemoteNameOf(drive As String) As String
            Dim length As Integer = 512
            For attempt As Integer = 1 To 2
                Dim buffer As New StringBuilder(length)
                Dim status As Integer = NativeMethods.WNetGetConnection(drive, buffer, length)
                ' 覚えている接続で、今はつながっていないときも、名前は返る
                If status = NativeMethods.NO_ERROR OrElse status = NativeMethods.ERROR_CONNECTION_UNAVAIL Then
                    Dim name As String = buffer.ToString().TrimEnd("\"c)
                    Return If(name.StartsWith("\\", StringComparison.Ordinal), name, Nothing)
                End If
                If status <> NativeMethods.ERROR_MORE_DATA Then Return Nothing
            Next
            Return Nothing
        End Function

    End Class

End Namespace
