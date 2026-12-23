Namespace Archives

    ''' <summary>zip の目録（中央ディレクトリ）の 1 項目（<see cref="ZipCatalog"/>。04 §15。M4-104）。</summary>
    Public NotInheritable Class ZipEntryInfo

        ''' <summary>一般目的フラグ: 暗号化（ビット 0）。</summary>
        Public Const FlagEncrypted As Integer = &H1
        ''' <summary>一般目的フラグ: データ記述子（ビット 3）。</summary>
        Public Const FlagDataDescriptor As Integer = &H8
        ''' <summary>一般目的フラグ: 名前が UTF-8（ビット 11）。</summary>
        Public Const FlagUtf8 As Integer = &H800

        ''' <summary>圧縮方式: そのまま。</summary>
        Public Const MethodStored As Integer = 0
        ''' <summary>圧縮方式: Deflate。</summary>
        Public Const MethodDeflate As Integer = 8

        Friend Sub New(index As Integer, rawName As Byte(), name As String, flags As Integer, method As Integer, crc32 As UInteger,
                       compressedSize As Long, uncompressedSize As Long, localHeaderOffset As Long, lastWriteTime As DateTime,
                       externalAttributes As UInteger, centralRecord As Byte(), usesZip64 As Boolean)
            Me.Index = index
            Me.RawName = rawName
            Me.Name = name
            Me.Flags = flags
            Me.Method = method
            Me.Crc32 = crc32
            Me.CompressedSize = compressedSize
            Me.UncompressedSize = uncompressedSize
            Me.LocalHeaderOffset = localHeaderOffset
            Me.LastWriteTime = lastWriteTime
            Me.ExternalAttributes = externalAttributes
            Me.CentralRecord = centralRecord
            Me.UsesZip64 = usesZip64
        End Sub

        ''' <summary>目録の中の順番（0 から）。</summary>
        Public ReadOnly Property Index As Integer

        ''' <summary>名前の元のバイト列（書き直しで写す）。</summary>
        Friend ReadOnly Property RawName As Byte()

        ''' <summary>
        ''' 読んだ名前を、読んだときのエンコーディング（UTF-8 の印があれば UTF-8、なければ legacyEncoding）で書き戻すと、元のバイト列に戻るか（戻らなければ、
        ''' 読んだ文字から名前を書き直すと文字化けする。名前の変更の確かめ。B-ZP-05）。
        ''' </summary>
        Friend Function RoundTripsName(legacyEncoding As System.Text.Encoding) As Boolean
            Dim encoding As System.Text.Encoding = If((Flags And FlagUtf8) <> 0, New System.Text.UTF8Encoding(False, False), legacyEncoding)
            Return encoding.GetBytes(encoding.GetString(RawName)).SequenceEqual(RawName)
        End Function

        ''' <summary>読んだ名前（区切りは <c>/</c>。<c>\</c> も <c>/</c> にそろえる。フォルダの項目は末尾が <c>/</c>）。</summary>
        Public ReadOnly Property Name As String

        ''' <summary>一般目的フラグ。</summary>
        Public ReadOnly Property Flags As Integer

        ''' <summary>圧縮方式。</summary>
        Public ReadOnly Property Method As Integer

        ''' <summary>CRC-32。</summary>
        Public ReadOnly Property Crc32 As UInteger

        ''' <summary>圧縮後の大きさ（バイト）。</summary>
        Public ReadOnly Property CompressedSize As Long

        ''' <summary>展開後の大きさ（バイト）。</summary>
        Public ReadOnly Property UncompressedSize As Long

        ''' <summary>ローカルヘッダーの位置（ファイルの先頭から）。</summary>
        Public ReadOnly Property LocalHeaderOffset As Long

        ''' <summary>更新日時（DOS の日時をローカルの時刻として読んだもの。Kind は Local）。</summary>
        Public ReadOnly Property LastWriteTime As DateTime

        ''' <summary>外部属性（上位 16 ビットは Unix のモード、下位 8 ビットは MS-DOS の属性）。</summary>
        Public ReadOnly Property ExternalAttributes As UInteger

        ''' <summary>中央ディレクトリの、この項目の元のバイト列（名前・拡張・コメントを含む。書き直しで写す）。</summary>
        Friend ReadOnly Property CentralRecord As Byte()

        ''' <summary>大きさ・位置に zip64 の拡張を使っているか。</summary>
        Public ReadOnly Property UsesZip64 As Boolean

        ''' <summary>フォルダの項目（名前の末尾が <c>/</c>）か。</summary>
        Public ReadOnly Property IsDirectory As Boolean
            Get
                Return Name.EndsWith("/", StringComparison.Ordinal)
            End Get
        End Property

        ''' <summary>パスワード付き（暗号化）か。</summary>
        Public ReadOnly Property IsEncrypted As Boolean
            Get
                Return (Flags And FlagEncrypted) <> 0
            End Get
        End Property

        ''' <summary>アプリが取り出せる圧縮方式（そのまま・Deflate）か。</summary>
        Public ReadOnly Property IsSupportedMethod As Boolean
            Get
                Return Method = MethodStored OrElse Method = MethodDeflate
            End Get
        End Property

        ''' <summary>末尾の <c>/</c> を除いた、中のパス（<see cref="ArchivePath.InnerPath"/> と同じ形。空の要素と <c>.</c> は除く）。</summary>
        Public ReadOnly Property InnerPath As String
            Get
                Return ArchivePath.NormalizeInner(Name)
            End Get
        End Property

    End Class

End Namespace
