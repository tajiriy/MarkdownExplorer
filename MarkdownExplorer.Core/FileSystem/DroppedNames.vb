Namespace FileSystem

    ''' <summary>実体のない項目 1 つ（元のアプリが名前と中身を渡すもの。<c>FILEDESCRIPTOR</c> の 1 つ）。</summary>
    Public NotInheritable Class DroppedEntry

        Public Sub New(index As Integer, name As String, isFolder As Boolean, size As Long?)
            Me.Index = index
            Me.Name = name
            Me.IsFolder = isFolder
            Me.Size = size
        End Sub

        ''' <summary>中身を求めるときの番号（<c>FileContents</c> の <c>lindex</c>）。</summary>
        Public ReadOnly Property Index As Integer

        ''' <summary>元のアプリが渡した名前（フォルダを含むことがある。<c>a\b.txt</c>）。</summary>
        Public ReadOnly Property Name As String

        ''' <summary>フォルダか（中身を求めずに作る）。</summary>
        Public ReadOnly Property IsFolder As Boolean

        ''' <summary>大きさ（渡されなければ Nothing）。</summary>
        Public ReadOnly Property Size As Long?

    End Class

    ''' <summary>
    ''' アプリへのドロップ・貼り付けで作るファイルの名前（02 §5.4。M4-154）: 名前のない画像の日時の名前、元のアプリが渡した名前の整え方（使えない文字は
    ''' 「_」、入る先の外を指す名前は落とさない）、<c>FILEGROUPDESCRIPTORW</c>（と ANSI の <c>FILEGROUPDESCRIPTORA</c>）の読み取り。
    ''' </summary>
    Public NotInheritable Class DroppedNames

        Private Sub New()
        End Sub

        ''' <summary>名前のない画像の名前の形（落とした・貼り付けた時刻）。</summary>
        Public Const ImageNameFormat As String = "yyyyMMdd-HHmmss"

        ''' <summary>名前のない画像の拡張子。</summary>
        Public Const ImageExtension As String = ".png"

        ''' <summary>名前のない画像の名前（「20261212-153045.png」。同じ名前があれば「 (2)」…は <see cref="FileNameRules.UniqueFileName"/> で付ける）。</summary>
        Public Shared Function ImageName(time As DateTime) As String
            Return time.ToString(ImageNameFormat, Globalization.CultureInfo.InvariantCulture) & ImageExtension
        End Function

        ''' <summary>整えると空になる名前の代わり（件名のないメールなど）。</summary>
        Public Const UntitledName As String = "無題"

        ''' <summary>
        ''' 元のアプリが渡した名前を、入る先の中の相対パスに整える（区切りは「\」。使えない文字・制御文字は「_」、前後の空白と末尾のピリオドは除き、
        ''' Windows が使う名前〔CON など〕は前に「_」、255 文字を超える部分は拡張子を残して縮め、整えると空になる部分は「無題」。02 §5.4）。
        ''' 絶対パス（<c>C:\</c>）・共有・「\」で始まる名前・<c>..</c> を含む名前は Nothing（その項目は落とさない）。<c>.</c> と空の部分は除く。
        ''' 「R: 件名.msg」のように 2 文字目が「:」の名前は、「:」を「_」にして通す（「:」を残さないので、ドライブを指せない）。
        ''' </summary>
        Public Shared Function ToRelativePath(name As String) As String
            If name Is Nothing Then Return Nothing
            If String.IsNullOrWhiteSpace(name) Then Return UntitledName
            Dim text As String = name.Replace("/"c, "\"c)
            ' 絶対パス・共有（\\server・C:\・\a）
            If text.StartsWith("\", StringComparison.Ordinal) OrElse (text.Length >= 3 AndAlso text(1) = ":"c AndAlso text(2) = "\"c) Then Return Nothing
            Dim parts As New List(Of String)()
            For Each part As String In text.Split("\"c)
                If part.Length = 0 OrElse part = "." Then Continue For
                If part.Trim() = ".." Then Return Nothing
                parts.Add(CleanPart(part))
            Next
            If parts.Count = 0 Then Return Nothing
            Return String.Join("\", parts)
        End Function

        ''' <summary>名前に使えない文字（「\」は区切りとして先に分けている）。</summary>
        Private Shared ReadOnly InvalidCharacters As Char() = {"/"c, ":"c, "*"c, "?"c, """"c, "<"c, ">"c, "|"c}

        ''' <summary>名前の 1 つの部分を整える（整えると空なら「無題」）。</summary>
        Private Shared Function CleanPart(part As String) As String
            Dim builder As New Text.StringBuilder(part.Length)
            For Each c As Char In part
                builder.Append(If(c < " "c OrElse Array.IndexOf(InvalidCharacters, c) >= 0, "_"c, c))
            Next
            Dim cleaned As String = FileNameRules.Clean(builder.ToString())
            If cleaned.Length = 0 Then Return UntitledName
            If FileNameRules.Check(cleaned) = FileNameProblem.Reserved Then cleaned = "_" & cleaned
            If cleaned.Length > FileNameRules.MaxLength Then
                Dim dot As Integer = cleaned.LastIndexOf("."c)
                Dim extension As String = If(dot > 0 AndAlso cleaned.Length - dot <= 16, cleaned.Substring(dot), "")
                cleaned = FileNameRules.Clean(Cut(cleaned, FileNameRules.MaxLength - extension.Length)) & extension
            End If
            Return cleaned
        End Function

        ''' <summary>text の先頭 length 文字（代理ペアの途中で切れるなら、その前まで）。</summary>
        Private Shared Function Cut(text As String, length As Integer) As String
            If length >= text.Length Then Return text
            If length > 0 AndAlso Char.IsHighSurrogate(text(length - 1)) Then length -= 1
            Return text.Substring(0, length)
        End Function

        ''' <summary>「インターネットから来た」印の代替データストリームの名前（「:」から）。</summary>
        Public Const ZoneIdentifierSuffix As String = ":Zone.Identifier"

        ''' <summary>
        ''' name が「&lt;前の項目の名前&gt;:Zone.Identifier」（ブラウザが印として渡す項目）なら、その前の項目の名前。ほかは Nothing。
        ''' </summary>
        Public Shared Function ZoneIdentifierOwner(name As String) As String
            If name Is Nothing OrElse Not name.EndsWith(ZoneIdentifierSuffix, StringComparison.OrdinalIgnoreCase) Then Return Nothing
            Dim owner As String = name.Substring(0, name.Length - ZoneIdentifierSuffix.Length)
            Return If(String.IsNullOrWhiteSpace(owner), Nothing, owner)
        End Function

        ''' <summary>
        ''' folder の中に作る名前 name を、フルパスが maxPath 文字以下になるように縮める（拡張子は残す。末尾の空白・ピリオドは除く）。縮めても入らない
        ''' （拡張子と 1 文字も入らない）ときは Nothing。
        ''' </summary>
        Public Shared Function FitName(folder As String, name As String, maxPath As Integer) As String
            If folder Is Nothing Then Throw New ArgumentNullException(NameOf(folder))
            If String.IsNullOrEmpty(name) Then Throw New ArgumentException("名前が空です。", NameOf(name))
            Dim room As Integer = maxPath - folder.TrimEnd("\"c).Length - 1
            If name.Length <= room Then Return name
            Dim dot As Integer = name.LastIndexOf("."c)
            Dim extension As String = If(dot > 0 AndAlso name.Length - dot <= 16, name.Substring(dot), "")
            Dim stemRoom As Integer = room - extension.Length
            If stemRoom < 1 Then Return Nothing
            Dim stem As String = FileNameRules.Clean(Cut(name, stemRoom))
            If stem.Length = 0 Then Return Nothing
            ' 縮めて Windows が使う名前（CON など）になったら、前に「_」を付ける（入らなければ末尾を削る）
            If FileNameRules.Check(stem & extension) = FileNameProblem.Reserved Then stem = Cut("_" & stem, stemRoom)
            Return stem & extension
        End Function

        ''' <summary><c>FILEDESCRIPTORW</c> の大きさ（バイト）。</summary>
        Public Const DescriptorSizeUnicode As Integer = 592

        ''' <summary><c>FILEDESCRIPTORA</c> の大きさ（バイト）。</summary>
        Public Const DescriptorSizeAnsi As Integer = 332

        Private Const FD_ATTRIBUTES As UInteger = &H4UI
        Private Const FD_FILESIZE As UInteger = &H40UI
        Private Const FILE_ATTRIBUTE_DIRECTORY As Integer = &H10

        ''' <summary>
        ''' <c>FILEGROUPDESCRIPTORW</c>（unicode）か <c>FILEGROUPDESCRIPTORA</c>（ansi は名前の文字コード）を読む。項目の数より短いデータは、読めた所まで。
        ''' 名前の空な項目は除く（番号は元のまま）。
        ''' </summary>
        Public Shared Function ParseDescriptor(bytes As Byte(), ansi As Text.Encoding) As List(Of DroppedEntry)
            If bytes Is Nothing Then Throw New ArgumentNullException(NameOf(bytes))
            Dim entries As New List(Of DroppedEntry)()
            If bytes.Length < 4 Then Return entries
            Dim count As Integer = BitConverter.ToInt32(bytes, 0)
            Dim size As Integer = If(ansi Is Nothing, DescriptorSizeUnicode, DescriptorSizeAnsi)
            For index As Integer = 0 To count - 1
                Dim offset As Integer = 4 + size * index
                If offset < 4 OrElse offset + size > bytes.Length Then Exit For
                Dim flags As UInteger = BitConverter.ToUInt32(bytes, offset)
                Dim attributes As Integer = BitConverter.ToInt32(bytes, offset + 36)
                Dim isFolder As Boolean = (flags And FD_ATTRIBUTES) <> 0 AndAlso (attributes And FILE_ATTRIBUTE_DIRECTORY) <> 0
                Dim length As Long? = Nothing
                Dim high As UInteger = BitConverter.ToUInt32(bytes, offset + 64)
                ' 上の 32 ビットの最上位が立つ大きさ（8 EiB 以上）は Long で負になるので、大きさ不明として扱う
                If (flags And FD_FILESIZE) <> 0 AndAlso high < &H80000000UI Then
                    length = (CLng(high) << 32) Or BitConverter.ToUInt32(bytes, offset + 68)
                End If
                Dim name As String = If(ansi Is Nothing, Text.Encoding.Unicode.GetString(bytes, offset + 72, 520), ansi.GetString(bytes, offset + 72, 260))
                Dim nul As Integer = name.IndexOf(ChrW(0))
                If nul >= 0 Then name = name.Substring(0, nul)
                If name.Length = 0 Then Continue For
                entries.Add(New DroppedEntry(index, name, isFolder, length))
            Next
            Return entries
        End Function

    End Class

End Namespace
