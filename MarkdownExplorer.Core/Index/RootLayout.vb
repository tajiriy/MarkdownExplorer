Imports MarkdownExplorer.Core.FileSystem

Namespace Index

    ''' <summary>
    ''' ルートの並び（02 §2.2、M1-34）。包含関係にあるルートは、内側を外側の一部を別の設定で扱う「サブルート」とみなす。
    ''' 外側のスキャンは内側のルートの手前で止まり（<see cref="IsOtherRoot"/>）、内側は内側の設定でスキャンする（項目は二重に持たない）。
    ''' 無効にした内側のルートも、その範囲を受け持つ（外側に含めない。一時的に外した範囲が、外側の設定で索引されないように）。
    ''' 使えないパスのルートと、同じパスの 2 つ目以降のルートは飛ばして、<see cref="Warnings"/> に残す。
    ''' </summary>
    Public NotInheritable Class RootLayout

        Private ReadOnly _roots As New List(Of IndexRoot)()
        Private ReadOnly _byPath As New Dictionary(Of String, IndexRoot)(StringComparer.OrdinalIgnoreCase)
        Private ReadOnly _paths As New Dictionary(Of IndexRoot, String)()
        Private ReadOnly _warnings As New List(Of String)()

        Private Sub New()
        End Sub

        Public Shared Function Create(roots As IEnumerable(Of IndexRoot)) As RootLayout
            If roots Is Nothing Then Throw New ArgumentNullException(NameOf(roots))
            Dim layout As New RootLayout()
            For Each root As IndexRoot In roots
                If root Is Nothing Then Continue For
                Dim path As String = RootPath.Normalize(root.Path)
                If path Is Nothing Then
                    layout._warnings.Add("使えないパスのルートを飛ばした: " & root.Path)
                    Continue For
                End If
                If layout._byPath.ContainsKey(path) Then
                    layout._warnings.Add("同じパスのルートを飛ばした: " & root.Path)
                    Continue For
                End If
                layout._roots.Add(root)
                layout._byPath.Add(path, root)
                layout._paths.Add(root, path)
            Next
            Return layout
        End Function

        ''' <summary>使えるルート（設定の順）。</summary>
        Public ReadOnly Property Roots As IReadOnlyList(Of IndexRoot)
            Get
                Return _roots
            End Get
        End Property

        ''' <summary>飛ばしたルートの説明（記録用）。</summary>
        Public ReadOnly Property Warnings As IReadOnlyList(Of String)
            Get
                Return _warnings
            End Get
        End Property

        ''' <summary>ルートのパス（そろえた形）。</summary>
        Public Function PathOf(root As IndexRoot) As String
            If root Is Nothing Then Throw New ArgumentNullException(NameOf(root))
            Dim path As String = Nothing
            If Not _paths.TryGetValue(root, path) Then Throw New ArgumentException("この並びにないルートです。", NameOf(root))
            Return path
        End Function

        ''' <summary>
        ''' root の内側にあるルート（サブルート）のパス（そろえた形、序数順。無効なものも含む）。外側のスキャンはここで止まる。
        ''' 外側のルートの設定のハッシュに含める（サブルートを足す・外すと、外側の索引の範囲が変わるため。04 §4.5、M1-42）。
        ''' </summary>
        Public Function InnerRootsOf(root As IndexRoot) As IReadOnlyList(Of String)
            Dim outer As String = PathOf(root)
            Dim inner As New List(Of String)()
            For Each candidate As KeyValuePair(Of String, IndexRoot) In _byPath
                If candidate.Value IsNot root AndAlso RootPath.IsSameOrInside(candidate.Key, outer) Then inner.Add(candidate.Key)
            Next
            inner.Sort(StringComparer.OrdinalIgnoreCase)
            Return inner
        End Function

        ''' <summary>
        ''' scanning をスキャンしているときに、folderPath が別のルート（scanning の内側のサブルート）か。そうなら、そこには降りない。
        ''' folderPath は通常の形（<c>\\?\</c> があっても外す）。スキャンでフォルダごとに呼ぶ。
        ''' </summary>
        Public Function IsOtherRoot(scanning As IndexRoot, folderPath As String) As Boolean
            If folderPath Is Nothing OrElse _byPath.Count < 2 Then Return False
            Dim key As String = LongPath.ToNormal(folderPath)
            If key.Length > 3 AndAlso key.EndsWith("\", StringComparison.Ordinal) Then key = key.TrimEnd("\"c)
            Dim found As IndexRoot = Nothing
            Return _byPath.TryGetValue(key, found) AndAlso found IsNot scanning
        End Function

        ''' <summary>
        ''' UNC のルートのパス（序数順。無効なものも含む）。サイドバーの「ドライブ／ネットワーク」に並べる（02 §4.1。割り当てたドライブは
        ''' ドライブとして並ぶので含めない）。
        ''' </summary>
        Public Function UncPaths() As IReadOnlyList(Of String)
            Dim paths As List(Of String) = _byPath.Keys.Where(Function(path) RootPath.IsUnc(path)).ToList()
            paths.Sort(StringComparer.OrdinalIgnoreCase)
            Return paths
        End Function

        ''' <summary>path を受け持つルート（path を含むもののうち、いちばん内側。無効なものも含む）。どのルートにも入らなければ Nothing。</summary>
        Public Function OwnerOf(path As String) As IndexRoot
            Dim current As String = FolderPath.Normalize(path)
            While current IsNot Nothing
                Dim found As IndexRoot = Nothing
                If _byPath.TryGetValue(current, found) Then Return found
                current = FolderPath.GetParent(current)
            End While
            Return Nothing
        End Function

    End Class

End Namespace
