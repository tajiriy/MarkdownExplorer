Imports System.Globalization
Imports System.Threading

Namespace FileSystem

    ''' <summary>フォルダの中身（一覧に出す順に並べたもの）。</summary>
    Public NotInheritable Class FolderContents

        Public Sub New(path As String, entries As IReadOnlyList(Of FileEntry))
            Me.Path = path
            Me.Entries = entries
        End Sub

        ''' <summary>フォルダのパス。</summary>
        Public ReadOnly Property Path As String

        ''' <summary>項目（フォルダが先、それぞれ名前の順）。</summary>
        Public ReadOnly Property Entries As IReadOnlyList(Of FileEntry)

        ''' <summary>
        ''' path の中身を読んで並べる（M1-11）。UI スレッドから呼ばない（列挙は止まることがある）。
        ''' includeHidden が False なら、隠し・システムの項目を除く（標準エクスプローラの既定と同じ。切り替えは M1-21）。
        ''' 並び順は、フォルダが先で、名前の大文字小文字を区別しない順（列見出しでの並べ替えは M1-13）。
        ''' </summary>
        Public Shared Function Load(enumerator As IDirectoryEnumerator, path As String, includeHidden As Boolean, cancellationToken As CancellationToken) As FolderContents
            If enumerator Is Nothing Then Throw New ArgumentNullException(NameOf(enumerator))
            Dim entries As New List(Of FileEntry)()
            For Each entry As FileEntry In enumerator.Enumerate(path, cancellationToken)
                If Not includeHidden AndAlso (entry.IsHidden OrElse entry.IsSystem) Then Continue For
                entries.Add(entry)
            Next
            cancellationToken.ThrowIfCancellationRequested()
            entries.Sort(AddressOf CompareForListing)
            Return New FolderContents(path, entries)
        End Function

        Private Shared Function CompareForListing(x As FileEntry, y As FileEntry) As Integer
            If x.IsDirectory <> y.IsDirectory Then Return If(x.IsDirectory, -1, 1)
            Return String.Compare(x.Name, y.Name, StringComparison.OrdinalIgnoreCase)
        End Function

        ''' <summary>ファイルの大きさを、標準エクスプローラと同じく KB 単位（切り上げ、桁区切り付き）で表す。フォルダは空にする。</summary>
        Public Shared Function FormatSize(entry As FileEntry) As String
            If entry Is Nothing Then Throw New ArgumentNullException(NameOf(entry))
            If entry.IsDirectory Then Return ""
            Dim kilobytes As Long = (entry.Size + 1023) \ 1024
            Return kilobytes.ToString("#,0", CultureInfo.InvariantCulture) & " KB"
        End Function

    End Class

End Namespace
