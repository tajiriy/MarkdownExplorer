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
            Catch ex As Exception When IsExpected(ex)
                Return Classify(reader, path, ex)
            End Try
        End Function

        ''' <summary>path を読んだときの失敗が、場所の有無を見分けられる種類か（アクセス拒否・I/O・パスの形）。</summary>
        Public Shared Function IsExpected(failure As Exception) As Boolean
            Return TypeOf failure Is UnauthorizedAccessException OrElse TypeOf failure Is IOException OrElse TypeOf failure Is ArgumentException OrElse
                   TypeOf failure Is NotSupportedException
        End Function

        ''' <summary>
        ''' path を読んで失敗したときの有無を、その失敗から見分ける（path は読み直さない。見つからないときだけ、ドライブ・共有を確かめる。
        ''' 呼び出し側がすでに path を読んで失敗したときに使い、往復を増やさない。M1-98a）。
        ''' </summary>
        Public Shared Function Classify(reader As IFileAttributesReader, path As String, failure As Exception) As LocationStatus
            If reader Is Nothing Then Throw New ArgumentNullException(NameOf(reader))
            If failure Is Nothing Then Throw New ArgumentNullException(NameOf(failure))
            If TypeOf failure Is UnauthorizedAccessException Then Return LocationStatus.Available
            If TypeOf failure Is ArgumentException OrElse TypeOf failure Is NotSupportedException Then
                ' パスの形が正しくない（記録に残った古い形など）。もう開けないので、リンク切れとして扱う
                Return LocationStatus.Missing
            End If
            If Not (TypeOf failure Is FileNotFoundException OrElse TypeOf failure Is DirectoryNotFoundException) Then Return LocationStatus.Unavailable
            ' 見つからない。ドライブ・共有を確かめる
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

        ''' <summary>場所そのものに届かないことを示す Win32 のエラー（ドライブの準備ができていない・ネットワークの切断・共有が見つからないなど）。</summary>
        Private Shared ReadOnly UnreachableErrors As HashSet(Of Integer) = New HashSet(Of Integer) From {21, 51, 53, 55, 59, 64, 67, 121, 1203, 1222, 1231, 1232, 1460}

        ''' <summary>
        ''' <see cref="Classify"/> が「未接続」にした失敗が、場所（ドライブ・共有）そのものに届かないことを示すか。見つからない失敗（Classify がルートを確かめて未接続にした）と、
        ''' 届かない Win32 のエラー（<see cref="UnreachableErrors"/>）が当たる。共有違反（32）・使用中（1920）など、その項目だけの失敗は当たらない
        ''' （同じ場所のほかの項目を、まとめて未接続にしないため）。
        ''' </summary>
        Public Shared Function IsPlaceUnreachable(failure As Exception) As Boolean
            If failure Is Nothing Then Return False
            If TypeOf failure Is FileNotFoundException OrElse TypeOf failure Is DirectoryNotFoundException Then Return True
            Dim win32 As System.ComponentModel.Win32Exception = TryCast(failure.InnerException, System.ComponentModel.Win32Exception)
            If win32 IsNot Nothing Then Return UnreachableErrors.Contains(win32.NativeErrorCode)
            ' HRESULT（0x8007xxxx = Win32 のエラー）で来る失敗
            If (failure.HResult And &HFFFF0000) = &H80070000 Then Return UnreachableErrors.Contains(failure.HResult And &HFFFF)
            Return False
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
