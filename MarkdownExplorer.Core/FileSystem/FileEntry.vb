Imports System.IO

Namespace FileSystem

    ''' <summary>フォルダの中の 1 項目（列挙の結果。04 §4.3）。</summary>
    Public NotInheritable Class FileEntry

        ' クラウドのみの印（04 §9）
        Private Const FILE_ATTRIBUTE_OFFLINE As Integer = &H1000
        Private Const FILE_ATTRIBUTE_RECALL_ON_OPEN As Integer = &H40000
        Private Const FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS As Integer = &H400000

        Public Sub New(name As String, attributes As FileAttributes, size As Long, lastWriteTimeUtc As DateTime)
            If String.IsNullOrEmpty(name) Then Throw New ArgumentException("名前が空です。", NameOf(name))
            Me.Name = name
            Me.Attributes = attributes
            Me.Size = size
            Me.LastWriteTimeUtc = lastWriteTimeUtc
        End Sub

        ''' <summary>名前（パスを含まない）。</summary>
        Public ReadOnly Property Name As String

        ''' <summary>属性（クラウドのみの印など、<see cref="FileAttributes"/> にない値も含む）。</summary>
        Public ReadOnly Property Attributes As FileAttributes

        ''' <summary>ファイルの大きさ（バイト）。フォルダは 0。</summary>
        Public ReadOnly Property Size As Long

        ''' <summary>更新日時（UTC）。</summary>
        Public ReadOnly Property LastWriteTimeUtc As DateTime

        Public ReadOnly Property IsDirectory As Boolean
            Get
                Return (Attributes And FileAttributes.Directory) <> 0
            End Get
        End Property

        Public ReadOnly Property IsHidden As Boolean
            Get
                Return (Attributes And FileAttributes.Hidden) <> 0
            End Get
        End Property

        Public ReadOnly Property IsSystem As Boolean
            Get
                Return (Attributes And FileAttributes.System) <> 0
            End Get
        End Property

        ''' <summary>再解析ポイント（ジャンクション・シンボリックリンクなど）。索引ではこの中に降りない（04 §4.3）。</summary>
        Public ReadOnly Property IsReparsePoint As Boolean
            Get
                Return (Attributes And FileAttributes.ReparsePoint) <> 0
            End Get
        End Property

        ''' <summary>クラウドのみ（中身を読むとダウンロードされる。04 §9）。</summary>
        Public ReadOnly Property IsCloudOnly As Boolean
            Get
                Return IsCloudOnlyAttributes(Attributes)
            End Get
        End Property

        ''' <summary>属性にクラウドのみの印があるか。</summary>
        Public Shared Function IsCloudOnlyAttributes(attributes As FileAttributes) As Boolean
            Return (CInt(attributes) And (FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS Or FILE_ATTRIBUTE_RECALL_ON_OPEN Or FILE_ATTRIBUTE_OFFLINE)) <> 0
        End Function

    End Class

End Namespace
