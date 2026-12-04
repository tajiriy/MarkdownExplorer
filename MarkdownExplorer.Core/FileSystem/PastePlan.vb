Namespace FileSystem

    ''' <summary>貼り付けられないわけ（<see cref="PastePlan"/>）。</summary>
    Public Enum PasteProblem
        ''' <summary>貼り付けられる。</summary>
        None
        ''' <summary>貼り付けられる項目がない（どのパスも絶対パスでない）。</summary>
        NoItems
        ''' <summary>移す項目が、どれもすでに貼り付け先のフォルダにある（何もしない。標準エクスプローラと同じ）。</summary>
        AlreadyThere
        ''' <summary>貼り付け先が、貼り付けるフォルダそのものか、その中（OS もできない）。</summary>
        IntoItself
    End Enum

    ''' <summary>
    ''' クリップボードのファイルを、表示中のフォルダへ貼り付けるときの段取り（02 §5.4。M3-15）。標準エクスプローラに合わせて、同じフォルダへのコピーは
    ''' 名前を変えて作り（「… - コピー」。名前は OS が決める）、同じフォルダへの移動は何もしない。貼り付け先が貼り付けるフォルダの中なら、行わずに知らせる
    ''' （OS に渡すと、エラーの画面が出るだけ）。パスはふだんの形（<c>\\?\</c> なし）にそろえる（シェルに渡すため。04 §9）。
    ''' </summary>
    Public NotInheritable Class PastePlan

        Private Sub New(sources As List(Of String), move As Boolean, renameOnCollision As Boolean, problem As PasteProblem)
            Me.Sources = sources
            Me.Move = move
            Me.RenameOnCollision = renameOnCollision
            Me.Problem = problem
        End Sub

        ''' <summary>貼り付ける項目（配下と重なりを除き、同じフォルダへ移すものを除いた後）。</summary>
        Public ReadOnly Property Sources As IReadOnlyList(Of String)

        ''' <summary>移す（切り取りの貼り付け）か。False ならコピー。</summary>
        Public ReadOnly Property Move As Boolean

        ''' <summary>
        ''' 同じ名前があれば名前を変えて作るか（同じフォルダの項目をコピーするとき。<c>FOF_RENAMEONCOLLISION</c>）。操作全体に効くので、ほかのフォルダから
        ''' 一緒に貼り付ける項目も、同じ名前があれば上書きを尋ねずに名前を変える。
        ''' </summary>
        Public ReadOnly Property RenameOnCollision As Boolean

        ''' <summary>貼り付けられないわけ（貼り付けられれば <see cref="PasteProblem.None"/>）。</summary>
        Public ReadOnly Property Problem As PasteProblem

        ''' <summary>sources を targetFolder へ貼り付ける段取りを作る（move なら移す）。targetFolder が絶対パスでなければ ArgumentException。</summary>
        Public Shared Function Create(sources As IEnumerable(Of String), targetFolder As String, move As Boolean) As PastePlan
            If sources Is Nothing Then Throw New ArgumentNullException(NameOf(sources))
            Dim target As String = FolderPath.Normalize(targetFolder)
            If target Is Nothing Then Throw New ArgumentException("貼り付け先が絶対パスでない: " & targetFolder, NameOf(targetFolder))
            Dim items As New List(Of String)()
            For Each source As String In FolderPath.RemoveNested(sources)
                Dim normalized As String = FolderPath.Normalize(source)
                If normalized IsNot Nothing Then items.Add(normalized)
            Next
            If items.Count = 0 Then Return New PastePlan(items, move, False, PasteProblem.NoItems)
            For Each item As String In items
                If IsSameOrUnder(target, item) Then Return New PastePlan(items, move, False, PasteProblem.IntoItself)
            Next
            Dim remaining As New List(Of String)()
            Dim fromTarget As Boolean = False
            For Each item As String In items
                If String.Equals(FolderPath.GetParent(item), target, StringComparison.OrdinalIgnoreCase) Then
                    fromTarget = True
                    ' 同じフォルダへ移すのは、何もしない
                    If move Then Continue For
                End If
                remaining.Add(item)
            Next
            If remaining.Count = 0 Then Return New PastePlan(remaining, move, False, PasteProblem.AlreadyThere)
            Return New PastePlan(remaining, move, Not move AndAlso fromTarget, PasteProblem.None)
        End Function

        ''' <summary>path が folder そのものか、その配下か（どちらも <see cref="FolderPath.Normalize(String)"/> した形）。</summary>
        Private Shared Function IsSameOrUnder(path As String, folder As String) As Boolean
            If String.Equals(path, folder, StringComparison.OrdinalIgnoreCase) Then Return True
            Dim prefix As String = If(folder.EndsWith("\", StringComparison.Ordinal), folder, folder & "\")
            Return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
        End Function

    End Class

End Namespace
