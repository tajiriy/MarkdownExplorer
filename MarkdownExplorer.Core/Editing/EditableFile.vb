Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging

Namespace Editing

    ''' <summary>
    ''' ファイルの中身の印（大きさと SHA-256。簡易編集で、読んだ後〔保存した後〕にほかのアプリで書き換えられたかを見る。02 §7.7、04 §7.4。M4-48）。
    ''' 更新日時は使わない（SMB のクライアントは属性を既定で 10 秒キャッシュし、FAT の更新日時は 2 秒刻みなので、直前の保存を見落とすため）。
    ''' </summary>
    Public Structure FileStamp
        Implements IEquatable(Of FileStamp)

        Private Sub New(size As Long, hash As String)
            Me.Size = size
            Me.Hash = hash
        End Sub

        ''' <summary>大きさ（バイト）。</summary>
        Public ReadOnly Property Size As Long

        ''' <summary>SHA-256（16 進の小文字。作っていない印は Nothing）。</summary>
        Public ReadOnly Property Hash As String

        ''' <summary>バイト列から作る。</summary>
        Public Shared Function FromBytes(bytes As Byte()) As FileStamp
            If bytes Is Nothing Then Throw New ArgumentNullException(NameOf(bytes))
            Using sha As SHA256 = SHA256.Create()
                Dim digest As Byte() = sha.ComputeHash(bytes)
                Dim builder As New StringBuilder(digest.Length * 2)
                For Each value As Byte In digest
                    builder.Append(value.ToString("x2", Globalization.CultureInfo.InvariantCulture))
                Next
                Return New FileStamp(bytes.Length, builder.ToString())
            End Using
        End Function

        Public Overloads Function Equals(other As FileStamp) As Boolean Implements IEquatable(Of FileStamp).Equals
            Return Size = other.Size AndAlso String.Equals(Hash, other.Hash, StringComparison.Ordinal)
        End Function

        Public Overrides Function Equals(obj As Object) As Boolean
            Return TypeOf obj Is FileStamp AndAlso Equals(DirectCast(obj, FileStamp))
        End Function

        Public Overrides Function GetHashCode() As Integer
            Return Size.GetHashCode() Xor If(Hash, "").GetHashCode()
        End Function

    End Structure

    ''' <summary><see cref="EditableFile.Read"/> の結果の種類。</summary>
    Public Enum EditableReadKind
        ''' <summary>読めて、そのままの形で書き戻せる（編集できる）。</summary>
        Read
        ''' <summary><see cref="EditableFile.MaxBytes"/> より大きい。</summary>
        TooLarge
        ''' <summary>ファイルではない（フォルダ）。</summary>
        NotFile
        ''' <summary>読み取り専用の属性が付いている。</summary>
        [ReadOnly]
        ''' <summary>文字のファイルではない。</summary>
        NotText
        ''' <summary>文字コードが書き戻せるものでない（置換文字で読んだ）か、同じ文字コードで書き戻しても元のバイト列にならない。</summary>
        Unsupported
    End Enum

    ''' <summary>編集のために読んだ結果（<see cref="EditableFile.Read"/>）。</summary>
    Public NotInheritable Class EditableRead

        Friend Sub New(kind As EditableReadKind, size As Long, Optional text As String = Nothing,
                       Optional encoding As TextEncodingKind = TextEncodingKind.Utf8, Optional stamp As FileStamp = Nothing)
            Me.Kind = kind
            Me.Size = size
            Me.Text = text
            Me.Encoding = encoding
            Me.Stamp = stamp
        End Sub

        Public ReadOnly Property Kind As EditableReadKind

        ''' <summary>ファイルの大きさ（バイト。フォルダは 0）。</summary>
        Public ReadOnly Property Size As Long

        ''' <summary>読んだ文字（<see cref="EditableReadKind.Read"/> のときだけ。改行は読んだまま）。</summary>
        Public ReadOnly Property Text As String

        ''' <summary>文字コード（<see cref="EditableReadKind.Read"/> のときだけ。保存はこれで書く）。</summary>
        Public ReadOnly Property Encoding As TextEncodingKind

        ''' <summary>読んだバイト列の印（<see cref="EditableReadKind.Read"/> のときだけ）。</summary>
        Public ReadOnly Property Stamp As FileStamp

    End Class

    ''' <summary>文字を文字コードのバイト列にした結果（<see cref="EditableFile.Encode"/>）。</summary>
    Public NotInheritable Class EncodedText

        Friend Sub New(bytes As Byte(), unrepresentableIndex As Integer, unrepresentable As String)
            Me.Bytes = bytes
            Me.UnrepresentableIndex = unrepresentableIndex
            Me.Unrepresentable = unrepresentable
        End Sub

        ''' <summary>バイト列（BOM を含む）。表せない文字があったときは Nothing。</summary>
        Public ReadOnly Property Bytes As Byte()

        ''' <summary>表せなかった最初の文字の位置（文字列の中。表せたときは -1）。</summary>
        Public ReadOnly Property UnrepresentableIndex As Integer

        ''' <summary>表せなかった最初の文字（サロゲートペアは 2 つで 1 文字。表せたときは Nothing）。</summary>
        Public ReadOnly Property Unrepresentable As String

    End Class

    ''' <summary><see cref="EditableFile.Write"/> の結果の種類。</summary>
    Public Enum EditableWriteOutcome
        ''' <summary>書いた。</summary>
        Saved
        ''' <summary>中身が、読んだとき（最後に保存したとき）と違うので書かなかった（ほかのアプリで書き換えられた）。</summary>
        Changed
        ''' <summary>ファイルがないので書かなかった（削除・移動・名前の変更）。</summary>
        Missing
    End Enum

    ''' <summary><see cref="EditableFile.Write"/> の結果。</summary>
    Public NotInheritable Class EditableWrite

        Friend Sub New(outcome As EditableWriteOutcome, stamp As FileStamp)
            Me.Outcome = outcome
            Me.Stamp = stamp
        End Sub

        Public ReadOnly Property Outcome As EditableWriteOutcome

        ''' <summary>書いたバイト列の印（<see cref="EditableWriteOutcome.Saved"/> のときだけ）。</summary>
        Public ReadOnly Property Stamp As FileStamp

    End Class

    ''' <summary>
    ''' 簡易編集のための読み書き（02 §7.7、04 §7.4。M4-48）。読んだときと同じ文字コード・BOM・改行で書き戻せるものだけを編集させ、保存は読んだときの
    ''' 文字コードで書く。呼んだスレッドで読み書きするので、UI スレッドからは呼ばず、場所ごとの関所（<see cref="ReadGate"/>）を通して呼ぶ。
    ''' </summary>
    Public NotInheritable Class EditableFile

        Private Sub New()
        End Sub

        ''' <summary>編集できる大きさの上限（直すたびに文書全体を変換し直すため。ビューワで開く前に確かめる大きさと同じ）。</summary>
        Public Const MaxBytes As Long = Viewer.ViewerDocument.ConfirmBytes

        Private Shared ReadOnly Utf8Strict As New UTF8Encoding(False, True)
        Private Shared ReadOnly Utf16LittleStrict As New UnicodeEncoding(False, False, True)
        Private Shared ReadOnly Utf16BigStrict As New UnicodeEncoding(True, False, True)

        ''' <summary>
        ''' path を編集のために読む（クラウドのみのファイルも読む。編集モードに入るのは利用者の操作のため）。文字コードを判定し（<see cref="TextDecoder"/>）、
        ''' 同じ文字コードで書き戻したバイト列が元と同じときだけ <see cref="EditableReadKind.Read"/> にする。読めない（見つからない・アクセス拒否・切断など）
        ''' ときは、その例外を投げる。
        ''' </summary>
        Public Shared Function Read(path As String, entries As IFileEntryReader) As EditableRead
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            If entries Is Nothing Then Throw New ArgumentNullException(NameOf(entries))
            Dim entry As FileEntry = entries.GetEntry(path)
            If entry.IsDirectory Then Return New EditableRead(EditableReadKind.NotFile, 0)
            If entry.Size > MaxBytes Then Return New EditableRead(EditableReadKind.TooLarge, entry.Size)
            If (entry.Attributes And FileAttributes.ReadOnly) <> 0 Then Return New EditableRead(EditableReadKind.ReadOnly, entry.Size)
            Dim bytes As Byte() = ReadBytes(path)
            If bytes Is Nothing Then Return New EditableRead(EditableReadKind.TooLarge, MaxBytes + 1)
            Dim decoded As DecodedText = TextDecoder.Decode(bytes, bytes.Length, isComplete:=True)
            If decoded.Kind = TextEncodingKind.Binary Then Return New EditableRead(EditableReadKind.NotText, bytes.Length)
            If Not CanWrite(decoded.Kind) Then Return New EditableRead(EditableReadKind.Unsupported, bytes.Length)
            ' 同じ文字コードで書き戻して、元と同じバイト列になるか（Shift_JIS の重複した文字・UTF-16 の対のないサロゲートなどは同じにならない）
            Dim encoded As EncodedText = Encode(decoded.Text, decoded.Kind)
            If encoded.Bytes Is Nothing OrElse Not SameBytes(encoded.Bytes, bytes) Then Return New EditableRead(EditableReadKind.Unsupported, bytes.Length)
            Return New EditableRead(EditableReadKind.Read, bytes.Length, decoded.Text, decoded.Kind, FileStamp.FromBytes(bytes))
        End Function

        ''' <summary>ファイルの全体を読む（<see cref="MaxBytes"/> を超えていたら Nothing。属性を読んだ後に書き足されても、上限までしか読まない）。</summary>
        Private Shared Function ReadBytes(path As String) As Byte()
            Using stream As New FileStream(LongPath.ToExtended(path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                Dim length As Long = stream.Length
                If length > MaxBytes Then Return Nothing
                Dim bytes(CInt(length) - 1) As Byte
                Dim count As Integer = 0
                While count < bytes.Length
                    Dim chunk As Integer = stream.Read(bytes, count, bytes.Length - count)
                    If chunk = 0 Then Exit While
                    count += chunk
                End While
                If count < bytes.Length Then Array.Resize(bytes, count)
                Return bytes
            End Using
        End Function

        ''' <summary>その文字コードで書き戻せるか（UTF-8・UTF-8〔BOM〕・UTF-16 LE／BE・Shift_JIS）。</summary>
        Public Shared Function CanWrite(kind As TextEncodingKind) As Boolean
            Select Case kind
                Case TextEncodingKind.Utf8, TextEncodingKind.Utf8Bom, TextEncodingKind.Utf16LittleEndian, TextEncodingKind.Utf16BigEndian, TextEncodingKind.ShiftJis
                    Return True
                Case Else
                    Return False
            End Select
        End Function

        ''' <summary>
        ''' text を kind のバイト列（BOM を含む）にする。表せない文字（Shift_JIS にない文字、対のないサロゲート）があれば、バイト列は作らず、最初のその文字と
        ''' 位置を返す。
        ''' </summary>
        ''' <exception cref="ArgumentException">書き戻せない文字コード（<see cref="CanWrite"/> が False）。</exception>
        Public Shared Function Encode(text As String, kind As TextEncodingKind) As EncodedText
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            Dim encoding As Encoding
            Dim preamble As Byte()
            Select Case kind
                Case TextEncodingKind.Utf8
                    encoding = Utf8Strict
                    preamble = New Byte() {}
                Case TextEncodingKind.Utf8Bom
                    encoding = Utf8Strict
                    preamble = New Byte() {&HEF, &HBB, &HBF}
                Case TextEncodingKind.Utf16LittleEndian
                    encoding = Utf16LittleStrict
                    preamble = New Byte() {&HFF, &HFE}
                Case TextEncodingKind.Utf16BigEndian
                    encoding = Utf16BigStrict
                    preamble = New Byte() {&HFE, &HFF}
                Case TextEncodingKind.ShiftJis
                    encoding = System.Text.Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)
                    preamble = New Byte() {}
                Case Else
                    Throw New ArgumentException("書き戻せない文字コードです: " & kind.ToString(), NameOf(kind))
            End Select
            Dim body As Byte()
            Try
                body = encoding.GetBytes(text)
            Catch ex As EncoderFallbackException
                Return New EncodedText(Nothing, ex.Index, UnknownText(ex))
            End Try
            Dim bytes(preamble.Length + body.Length - 1) As Byte
            Buffer.BlockCopy(preamble, 0, bytes, 0, preamble.Length)
            Buffer.BlockCopy(body, 0, bytes, preamble.Length, body.Length)
            Return New EncodedText(bytes, -1, Nothing)
        End Function

        ''' <summary>表せなかった文字（サロゲートペアは 2 つ合わせる）。</summary>
        Private Shared Function UnknownText(ex As EncoderFallbackException) As String
            If ex.IsUnknownSurrogate() Then Return New String({ex.CharUnknownHigh, ex.CharUnknownLow})
            Return ex.CharUnknown.ToString()
        End Function

        Private Shared Function SameBytes(a As Byte(), b As Byte()) As Boolean
            If a.Length <> b.Length Then Return False
            For i As Integer = 0 To a.Length - 1
                If a(i) <> b(i) Then Return False
            Next
            Return True
        End Function

        ''' <summary>
        ''' 保存する（02 §7.7、04 §7.4）。force が False なら、書く前にファイルを読み直し、中身の印が expected と違えば（ほかのアプリで書き換えられた）
        ''' <see cref="EditableWriteOutcome.Changed"/>、ファイルがなければ <see cref="EditableWriteOutcome.Missing"/> を返して書かない。force が True なら確かめずに
        ''' 書く（なければ作る。利用者が上書き・保存し直すを選んだとき）。同じフォルダの一時ファイルに書いてから置き換える（<see cref="TransferFile.WriteBytes"/>）。
        ''' リパースポイントのファイルは、resolveTarget（Platform。最後のパスを返す。求められなければ Nothing）のパスで置き換える（シンボリックリンクを残す）。
        ''' 比べてから置き換えるまでの短い間に、ほかのアプリが書いたものは見つけられない（ファイルをロックしないため。その間は数 ms〜数十 ms）。
        ''' </summary>
        ''' <exception cref="IOException">書けない（フォルダがないなど）。</exception>
        ''' <exception cref="UnauthorizedAccessException">書く権限がない（読み取り専用を含む）。</exception>
        Public Shared Function Write(path As String, bytes As Byte(), entries As IFileEntryReader, expected As FileStamp, force As Boolean,
                                     resolveTarget As Func(Of String, String), Optional log As ILog = Nothing) As EditableWrite
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            If bytes Is Nothing Then Throw New ArgumentNullException(NameOf(bytes))
            If entries Is Nothing Then Throw New ArgumentNullException(NameOf(entries))
            Dim entry As FileEntry = Nothing
            Try
                entry = entries.GetEntry(path)
            Catch ex As Exception When TypeOf ex Is FileNotFoundException OrElse TypeOf ex Is DirectoryNotFoundException
                If Not force Then Return New EditableWrite(EditableWriteOutcome.Missing, Nothing)
            End Try
            If entry IsNot Nothing Then
                If entry.IsDirectory Then Throw New IOException("ファイルではありません: " & path)
                If Not force Then
                    Dim current As Byte()
                    Try
                        current = If(entry.Size > MaxBytes, Nothing, ReadBytes(path))
                    Catch ex As Exception When TypeOf ex Is FileNotFoundException OrElse TypeOf ex Is DirectoryNotFoundException
                        ' 属性を読んだ後に消えた（属性を読む前に消えたときと同じに扱う）
                        Return New EditableWrite(EditableWriteOutcome.Missing, Nothing)
                    End Try
                    If current Is Nothing OrElse Not FileStamp.FromBytes(current).Equals(expected) Then Return New EditableWrite(EditableWriteOutcome.Changed, Nothing)
                End If
            End If
            Dim target As String = path
            If entry IsNot Nothing AndAlso entry.IsReparsePoint AndAlso resolveTarget IsNot Nothing Then
                Dim resolved As String = resolveTarget(path)
                If Not String.IsNullOrEmpty(resolved) Then target = resolved
            End If
            TransferFile.WriteBytes(target, bytes, log)
            Return New EditableWrite(EditableWriteOutcome.Saved, FileStamp.FromBytes(bytes))
        End Function

        ''' <summary>編集モードに入れなかったわけ（ステータスバーに出す。02 §7.7）。<see cref="EditableReadKind.Read"/> なら Nothing。</summary>
        Public Shared Function RefusalText(read As EditableRead) As String
            If read Is Nothing Then Throw New ArgumentNullException(NameOf(read))
            Select Case read.Kind
                Case EditableReadKind.TooLarge
                    Return "大きいファイル（" & SizeText.FormatTotal(Math.Max(0L, read.Size)) & "）なので、編集できません（10 MB まで）。"
                Case EditableReadKind.NotFile
                    Return "ファイルではないので、編集できません。"
                Case EditableReadKind.ReadOnly
                    Return "読み取り専用のファイルなので、編集できません。"
                Case EditableReadKind.NotText
                    Return "文字のファイルではないので、編集できません。"
                Case EditableReadKind.Unsupported
                    Return "文字コードをそのままの形で保存し直せないので、編集できません（外部エディタで直してください）。"
                Case Else
                    Return Nothing
            End Select
        End Function

        ''' <summary>Shift_JIS などで表せない文字があって保存しなかったときの知らせ（02 §7.7）。</summary>
        Public Shared Function UnrepresentableText(encoded As EncodedText, kind As TextEncodingKind) As String
            If encoded Is Nothing Then Throw New ArgumentNullException(NameOf(encoded))
            Dim name As String = New DecodedText(kind, Nothing).EncodingName
            Return "「" & encoded.Unrepresentable & "」は " & name & " で表せないので、保存できません。" & vbCrLf & vbCrLf &
                "その文字を直すか、外部エディタで文字コードを変えてください。"
        End Function

    End Class

End Namespace
