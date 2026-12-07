Imports System.ComponentModel
Imports System.Globalization

Namespace FileSystem

    ''' <summary>
    ''' シェル連携（右クリックメニュー・ファイル操作・標準エクスプローラで開く・プロパティ）が失敗したときに、長いパスのためかを見分けて、知らせる文を作る
    ''' （01 §7.3 の「扱えない操作は、その旨を通知して中止する」・04 §9。M3-29a）。シェル API には <c>\\?\</c> を付けずに渡すので、OS の版や操作によっては
    ''' <see cref="MaxPath"/> 文字以上のパスを扱えず、パスや引数の誤りの HRESULT で失敗する。長すぎることそのものを表す HRESULT は、対象のパスの長さによらず
    ''' 長いパスのためと断定する（フォルダの中の項目が長いこともある）。パスや引数の誤りを表す HRESULT は、対象のパスに長いパスがあるときだけ、長いパスのため
    ''' かもしれないと推定する。見つからない（ファイル・パスがない）は、本当になくなったときと見分けられないので、長いパスのためとはみなさない。
    ''' </summary>
    Public NotInheritable Class ShellPathLimit

        Private Sub New()
        End Sub

        ''' <summary>シェルの従来の上限（MAX_PATH）。終端の 1 文字を含むので、この文字数以上のパスは収まらない。</summary>
        Public Const MaxPath As Integer = 260

        ''' <summary>
        ''' OS が新しいフォルダを作れるパスの長さの上限（この文字数以上のパスには作れない）。<c>CreateDirectory</c> の決まり（MAX_PATH から、8.3 形式の名前の
        ''' 12 文字を引いた 248）と同じで、<c>IFileOperation</c> の新しいフォルダも、248 文字から OS の「対象のパスが長すぎます」の画面（キャンセルだけ）を出して
        ''' 作らなかった（Windows 11、<c>LongPathsEnabled</c> が既定の 0 のアプリで確かめた。247 文字は作れた。M3-29a）。ファイルの名前の変更は、314 文字でもできた。
        ''' </summary>
        Public Const MaxNewFolderPath As Integer = 248

        ''' <summary>長すぎることそのものを表す HRESULT（長いパスのためと断定する）。</summary>
        Private Shared ReadOnly TooLongResults As Integer() = {
            &H800700CE,   ' ERROR_FILENAME_EXCED_RANGE（PathTooLongException も同じ値）
            &H8007006F,   ' ERROR_BUFFER_OVERFLOW（「ファイル名が長すぎます」）
            &H8027001D,   ' COPYENGINE_E_PATH_TOO_DEEP_SRC
            &H8027001E,   ' COPYENGINE_E_PATH_TOO_DEEP_DEST
            &H80270038,   ' COPYENGINE_E_RECYCLE_PATH_TOO_LONG
            &H8027003B,   ' COPYENGINE_E_NEWFILE_NAME_TOO_LONG
            &H8027003C}   ' COPYENGINE_E_NEWFOLDER_NAME_TOO_LONG

        ''' <summary>
        ''' パスや引数の誤りを表す HRESULT（対象に長いパスがあるときだけ、長いパスのためかもしれないと推定する）。見つからない（ERROR_FILE_NOT_FOUND・
        ''' ERROR_PATH_NOT_FOUND・COPYENGINE_E_PATH_NOT_FOUND_*）は、本当になくなったときと見分けられないので入れない。
        ''' </summary>
        Private Shared ReadOnly PathErrorResults As Integer() = {
            &H80070057,   ' E_INVALIDARG（技術検証 T5 で、シェル API に \\?\ を付けて渡したときの失敗）
            &H80004005,   ' E_FAIL（理由を返さない API。プロパティの SHObjectProperties など）
            &H8007007A,   ' ERROR_INSUFFICIENT_BUFFER
            &H8007007B,   ' ERROR_INVALID_NAME
            &H800700A1,   ' ERROR_BAD_PATHNAME
            &H8027001B,   ' COPYENGINE_E_INVALID_FILES_SRC
            &H8027001C}   ' COPYENGINE_E_INVALID_FILES_DEST

        ''' <summary>path（<c>\\?\</c> の有無によらず、ふだんの形で数える）が、シェルの従来の上限に収まらないか。Nothing・空なら False。</summary>
        Public Shared Function IsLong(path As String) As Boolean
            Return Not String.IsNullOrEmpty(path) AndAlso LongPath.ToNormal(path).Length >= MaxPath
        End Function

        ''' <summary>
        ''' path（作ろうとしている新しいフォルダのパス）に、OS がフォルダを作れないか（<see cref="MaxNewFolderPath"/> 文字以上）。longPathsEnabled は OS の
        ''' 長いパスの設定（<c>LongPathsEnabled</c>）が有効か。有効なら OS が作れるかもしれないので、False（OS の判断に任せる）。Nothing・空なら False。
        ''' </summary>
        Public Shared Function IsTooLongForNewFolder(path As String, longPathsEnabled As Boolean) As Boolean
            Return Not longPathsEnabled AndAlso Not String.IsNullOrEmpty(path) AndAlso LongPath.ToNormal(path).Length >= MaxNewFolderPath
        End Function

        ''' <summary>
        ''' path（作ろうとしている新しいファイルのパス）に、OS がファイルを作れないか（<see cref="MaxPath"/> 文字以上。右クリックの「新規作成」。M4-71）。
        ''' longPathsEnabled は OS の長いパスの設定が有効か（有効なら OS の判断に任せて False）。Nothing・空なら False。
        ''' </summary>
        Public Shared Function IsTooLongForNewFile(path As String, longPathsEnabled As Boolean) As Boolean
            Return Not longPathsEnabled AndAlso Not String.IsNullOrEmpty(path) AndAlso LongPath.ToNormal(path).Length >= MaxPath
        End Function

        ''' <summary>新しいファイルを作れないときに知らせる文（「パスが長すぎます: …」。括弧の中に入れる）。</summary>
        Public Shared Function DescribeNewFile(path As String) As String
            If path Is Nothing Then Throw New ArgumentNullException(NameOf(path))
            Return String.Format(CultureInfo.CurrentCulture, "パスが長すぎます: {0:N0} 文字。OS は {1} 文字以上のパスにファイルを作れません",
                                 LongPath.ToNormal(path).Length, MaxPath)
        End Function

        ''' <summary>新しいフォルダを作れないときに知らせる文（「パスが長すぎます: …」。括弧の中に入れる）。</summary>
        Public Shared Function DescribeNewFolder(path As String) As String
            If path Is Nothing Then Throw New ArgumentNullException(NameOf(path))
            Return String.Format(CultureInfo.CurrentCulture, "パスが長すぎます: {0:N0} 文字。OS は {1} 文字以上のパスにフォルダを作れません",
                                 LongPath.ToNormal(path).Length, MaxNewFolderPath)
        End Function

        ''' <summary>
        ''' 例外の HRESULT。<see cref="Win32Exception"/> は、HRESULT がいつも E_FAIL なので、Win32 のエラーコードを HRESULT にしたものを返す（コードがなければ E_FAIL）。
        ''' </summary>
        Public Shared Function HResultOf(ex As Exception) As Integer
            If ex Is Nothing Then Throw New ArgumentNullException(NameOf(ex))
            Dim win32 As Win32Exception = TryCast(ex, Win32Exception)
            If win32 IsNot Nothing AndAlso win32.NativeErrorCode > 0 AndAlso win32.NativeErrorCode <= &HFFFF Then Return &H80070000 Or win32.NativeErrorCode
            Return ex.HResult
        End Function

        ''' <summary>hresult の失敗が、長いパスのため（かもしれない）か。paths は操作の対象と、操作で作られるパス（ふだんの形でも <c>\\?\</c> 付きでもよい）。</summary>
        Public Shared Function IsLongPathFailure(hresult As Integer, paths As IEnumerable(Of String)) As Boolean
            If TooLongResults.Contains(hresult) Then Return True
            Return PathErrorResults.Contains(hresult) AndAlso paths IsNot Nothing AndAlso paths.Any(AddressOf IsLong)
        End Function

        ''' <summary>
        ''' 長いパスのための失敗なら、知らせる文（ステータスバーで「〇〇できませんでした（…）」の括弧の中に入れる）を、そうでなければ Nothing を返す。
        ''' 長すぎることそのものを表す HRESULT なら「パスが長すぎます: …」と断定し、パスや引数の誤りから推定したなら「パスが長いためかもしれません: …」とする。
        ''' </summary>
        Public Shared Function Describe(hresult As Integer, paths As IEnumerable(Of String)) As String
            Dim list As List(Of String) = If(paths Is Nothing, New List(Of String)(), paths.Where(Function(path) Not String.IsNullOrEmpty(path)).ToList())
            If Not IsLongPathFailure(hresult, list) Then Return Nothing
            Dim longest As Integer = list.Select(Function(path) LongPath.ToNormal(path).Length).DefaultIfEmpty(0).Max()
            Dim head As String = If(TooLongResults.Contains(hresult), "パスが長すぎます", "パスが長いためかもしれません")
            If longest >= MaxPath Then
                Return String.Format(CultureInfo.CurrentCulture, "{0}: {1:N0} 文字。OS のこの操作は、{2} 文字以上のパスを扱えないことがあります", head, longest, MaxPath)
            End If
            ' 対象のパスは短いが、フォルダの中の項目や、作られるパスが長い（長すぎることそのものを表す HRESULT のときだけ）
            Return String.Format(CultureInfo.CurrentCulture, "{0}: OS のこの操作は、{1} 文字以上のパス（フォルダの中の項目を含む）を扱えないことがあります", head, MaxPath)
        End Function

        ''' <summary>例外 ex が長いパスのための失敗なら、知らせる文を、そうでなければ Nothing を返す（<see cref="Describe(Integer, IEnumerable(Of String))"/>）。</summary>
        Public Shared Function Describe(ex As Exception, paths As IEnumerable(Of String)) As String
            Return Describe(HResultOf(ex), paths)
        End Function

    End Class

End Namespace
