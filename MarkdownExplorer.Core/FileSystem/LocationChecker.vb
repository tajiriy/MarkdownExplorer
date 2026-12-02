Imports System.IO

Namespace FileSystem

    ''' <summary>場所（ピンなど）の有無（02 §4.2・§2.7、M1-92）。</summary>
    Public Enum LocationStatus
        ''' <summary>ある（アクセスを拒否されたときも、あるので含める）。</summary>
        Available
        ''' <summary>見つからない（移動・削除された。リンク切れ）。ドライブ・共有はある。</summary>
        Missing
        ''' <summary>つながらない（ドライブ・共有がない、ネットワークの失敗。未接続）。</summary>
        Unavailable
    End Enum

    ''' <summary>
    ''' 場所の有無を、属性だけを読んで確かめる（中身は読まないので、クラウドのみのファイルもダウンロードしない）。見つからないときは、ドライブ・共有が
    ''' あれば「リンク切れ」、なければ「未接続」と分ける（02 §4.2: ルートが未接続のときは、リンク切れではなく「未接続」と表示する）。
    ''' 止まった場所では待たされるので、UI スレッドからは呼ばず、呼び出し側が時間を区切る。
    ''' </summary>
    Public NotInheritable Class LocationChecker

        Private Sub New()
        End Sub

        ''' <summary>path の有無。</summary>
        Public Shared Function Check(reader As IFileAttributesReader, path As String) As LocationStatus
            If reader Is Nothing Then Throw New ArgumentNullException(NameOf(reader))
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            Try
                reader.GetAttributes(path)
                Return LocationStatus.Available
            Catch ex As UnauthorizedAccessException
                Return LocationStatus.Available
            Catch ex As Exception When TypeOf ex Is FileNotFoundException OrElse TypeOf ex Is DirectoryNotFoundException
                ' 見つからない。下でドライブ・共有を確かめる
            Catch ex As IOException
                Return LocationStatus.Unavailable
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException
                ' パスの形が正しくない（記録に残った古い形など）。もう開けないので、リンク切れとして扱う
                Return LocationStatus.Missing
            End Try
            Dim root As String = VolumeRoot(path)
            ' ドライブの直下・共有そのものが見つからないなら、つながっていない
            If root Is Nothing OrElse String.Equals(root.TrimEnd("\"c), path.TrimEnd("\"c), StringComparison.OrdinalIgnoreCase) Then Return LocationStatus.Unavailable
            Try
                reader.GetAttributes(root)
                Return LocationStatus.Missing
            Catch ex As UnauthorizedAccessException
                Return LocationStatus.Missing
            Catch ex As IOException
                ' FileNotFoundException・DirectoryNotFoundException も含む（ドライブ・共有がない）
                Return LocationStatus.Unavailable
            End Try
        End Function

        ''' <summary>ドライブの直下（<c>C:\</c>）か共有（<c>\\server\share</c>）。分からなければ Nothing。</summary>
        Private Shared Function VolumeRoot(path As String) As String
            Try
                Dim root As String = IO.Path.GetPathRoot(path)
                Return If(String.IsNullOrEmpty(root), Nothing, root)
            Catch ex As ArgumentException
                Return Nothing
            End Try
        End Function

    End Class

End Namespace
