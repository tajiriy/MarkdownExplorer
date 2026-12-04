Namespace FileSystem

    ''' <summary>標準エクスプローラで開く 1 つの窓（<see cref="ExplorerReveal.Plan"/>）。</summary>
    Public NotInheritable Class RevealTarget

        Public Sub New(folder As String, items As IReadOnlyList(Of String))
            Me.Folder = folder
            Me.Items = items
        End Sub

        ''' <summary>開くフォルダ（ふだんの形のフルパス）。</summary>
        Public ReadOnly Property Folder As String

        ''' <summary>選ぶ項目（<see cref="Folder"/> の直下のフルパス）。空なら、フォルダそのものを開く。</summary>
        Public ReadOnly Property Items As IReadOnlyList(Of String)

    End Class

    ''' <summary>
    ''' 標準エクスプローラで開くときの段取り（Shift+Enter。02 §5.4・03 §5.1。M3-20）。フォルダを 1 つだけ選んでいれば、そのフォルダを開く。ほかは、親フォルダ
    ''' ごとに 1 つの窓で親を開いて、その項目を選んだ状態にする（ファイルは選んだ状態で開く）。親のない項目（ドライブの直下・共有）は、それ自体を開く。
    ''' </summary>
    Public NotInheritable Class ExplorerReveal

        Private Sub New()
        End Sub

        ''' <summary>一度に開く窓の数の上限（検索結果で、親の違う項目をたくさん選んだとき）。</summary>
        Public Const MaxWindows As Integer = 10

        ''' <summary>
        ''' items（選んでいる項目のパスと、フォルダか）から、開く窓を決める（親のない項目を先に〔選んだ順〕、ほかは親が最初に出てきた順。選んだ順そのものではない）。絶対パスでない項目は捨てる。同じ項目は 1 回だけ選ぶ。
        ''' パスはふだんの形（<c>\\?\</c> なし。シェルに渡すため）にそろえる。
        ''' </summary>
        Public Shared Function Plan(items As IEnumerable(Of Tuple(Of String, Boolean))) As List(Of RevealTarget)
            If items Is Nothing Then Throw New ArgumentNullException(NameOf(items))
            Dim selected As New List(Of Tuple(Of String, Boolean))()
            For Each item As Tuple(Of String, Boolean) In items
                If item Is Nothing Then Continue For
                Dim normalized As String = FolderPath.Normalize(item.Item1)
                If normalized IsNot Nothing Then selected.Add(Tuple.Create(normalized, item.Item2))
            Next
            Dim targets As New List(Of RevealTarget)()
            If selected.Count = 1 AndAlso selected(0).Item2 Then
                targets.Add(New RevealTarget(selected(0).Item1, Array.Empty(Of String)()))
                Return targets
            End If
            Dim groups As New Dictionary(Of String, List(Of String))(StringComparer.OrdinalIgnoreCase)
            Dim order As New List(Of String)()
            Dim opened As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each item As Tuple(Of String, Boolean) In selected
                Dim parent As String = FolderPath.GetParent(item.Item1)
                If parent Is Nothing Then
                    ' ドライブの直下・共有は、それ自体を開く
                    If opened.Add(item.Item1) Then targets.Add(New RevealTarget(item.Item1, Array.Empty(Of String)()))
                    Continue For
                End If
                Dim group As List(Of String) = Nothing
                If Not groups.TryGetValue(parent, group) Then
                    group = New List(Of String)()
                    groups.Add(parent, group)
                    order.Add(parent)
                End If
                If Not group.Contains(item.Item1, StringComparer.OrdinalIgnoreCase) Then group.Add(item.Item1)
            Next
            For Each parent As String In order
                targets.Add(New RevealTarget(parent, groups(parent)))
            Next
            Return targets
        End Function

    End Class

End Namespace
