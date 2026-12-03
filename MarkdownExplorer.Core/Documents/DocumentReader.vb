Imports System.IO
Imports MarkdownExplorer.Core.FileSystem

Namespace Documents

    ''' <summary><see cref="DocumentReader.Read"/> の結果の種類。</summary>
    Public Enum DocumentReadKind
        ''' <summary>読んで、文字にできた（<see cref="DocumentRead.Text"/>）。</summary>
        Read
        ''' <summary>上限より大きいので読まなかった。</summary>
        TooLarge
        ''' <summary>クラウドのみのファイルなので読まなかった（ダウンロードさせない。04 §9）。</summary>
        CloudOnly
        ''' <summary>文字ではない（先頭に NUL がある。04 §7.2）。</summary>
        NotText
        ''' <summary>ファイルではない（フォルダ）。</summary>
        NotFile
    End Enum

    ''' <summary>文書の読み込みの結果。</summary>
    Public NotInheritable Class DocumentRead

        Friend Sub New(kind As DocumentReadKind, size As Long, Optional text As String = Nothing, Optional encodingName As String = Nothing)
            Me.Kind = kind
            Me.Size = size
            Me.Text = text
            Me.EncodingName = encodingName
        End Sub

        Public ReadOnly Property Kind As DocumentReadKind

        ''' <summary>ファイルの大きさ（バイト）。</summary>
        Public ReadOnly Property Size As Long

        ''' <summary>読んだ文字（<see cref="DocumentReadKind.Read"/> のときだけ）。</summary>
        Public ReadOnly Property Text As String

        ''' <summary>判定した文字コードの表示名（<see cref="DocumentReadKind.Read"/> のときだけ）。</summary>
        Public ReadOnly Property EncodingName As String

    End Class

    ''' <summary>
    ''' 表示する文書（Markdown・テキスト）を読む（02 §6.1、04 §7.2・§9、M2-19）。読む前に属性を見て、フォルダ・クラウドのみのファイル（ダウンロードさせない）・
    ''' 上限より大きいファイルは読まない。全体を読んでから文字コードを判定する（<see cref="TextDecoder"/>）。呼んだスレッドで読むので、UI スレッドからは呼ばず、
    ''' 場所ごとの関所（<see cref="ReadGate"/>）を通して呼ぶ。
    ''' </summary>
    Public NotInheritable Class DocumentReader

        Private Sub New()
        End Sub

        ''' <summary>
        ''' path を読む。maxBytes は読む大きさの上限（プレビューの Markdown は 1MB。02 §6.1）。allowCloudDownload が False なら、クラウドのみのファイルは
        ''' 読まない。読めない（見つからない・アクセス拒否・切断など）ときは、その例外を投げる。
        ''' </summary>
        Public Shared Function Read(path As String, entries As IFileEntryReader, maxBytes As Long, allowCloudDownload As Boolean) As DocumentRead
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            If entries Is Nothing Then Throw New ArgumentNullException(NameOf(entries))
            Dim entry As FileEntry = entries.GetEntry(path)
            If entry.IsDirectory Then Return New DocumentRead(DocumentReadKind.NotFile, 0)
            If entry.IsCloudOnly AndAlso Not allowCloudDownload Then Return New DocumentRead(DocumentReadKind.CloudOnly, entry.Size)
            If entry.Size > maxBytes Then Return New DocumentRead(DocumentReadKind.TooLarge, entry.Size)
            Using stream As New FileStream(LongPath.ToExtended(path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                ' 属性を読んだ後に書き換えられても、上限までしか読まない
                Dim length As Long = stream.Length
                If length > maxBytes Then Return New DocumentRead(DocumentReadKind.TooLarge, length)
                Dim bytes(CInt(length) - 1) As Byte
                Dim count As Integer = 0
                While count < bytes.Length
                    Dim chunk As Integer = stream.Read(bytes, count, bytes.Length - count)
                    If chunk = 0 Then Exit While
                    count += chunk
                End While
                Dim decoded As DecodedText = TextDecoder.Decode(bytes, count, isComplete:=True)
                If decoded.Kind = TextEncodingKind.Binary Then Return New DocumentRead(DocumentReadKind.NotText, length)
                Return New DocumentRead(DocumentReadKind.Read, length, decoded.Text, decoded.EncodingName)
            End Using
        End Function

        ''' <summary>ほかのプロセスが共有を許さずに開いている（ERROR_SHARING_VIOLATION）。</summary>
        Private Const SharingViolation As Integer = &H80070020

        ''' <summary>ほかのプロセスが範囲をロックしている（ERROR_LOCK_VIOLATION）。</summary>
        Private Const LockViolation As Integer = &H80070021

        ''' <summary>
        ''' 読めなかった理由の、画面に出す短い文（M2-19）。よくある理由（見つからない・アクセス拒否・ほかのアプリが使用中）は決まった文にする。それ以外は
        ''' 例外の文を使い、中の長いパスの形（\\?\ 付き）を path に戻す（プレビューの狭い領域で読めるように）。
        ''' </summary>
        Public Shared Function FailureText(ex As Exception, path As String) As String
            If ex Is Nothing Then Throw New ArgumentNullException(NameOf(ex))
            If TypeOf ex Is FileNotFoundException OrElse TypeOf ex Is DirectoryNotFoundException Then Return "見つかりません（移動・削除されたか、名前が変わりました）。"
            If TypeOf ex Is UnauthorizedAccessException Then Return "アクセスが拒否されました。"
            If TypeOf ex Is IOException AndAlso (ex.HResult = SharingViolation OrElse ex.HResult = LockViolation) Then Return "ほかのアプリが使用中です。"
            Dim message As String = ex.Message
            If Not String.IsNullOrEmpty(path) Then message = message.Replace(LongPath.ToExtended(path), path)
            Return message
        End Function

    End Class

End Namespace
