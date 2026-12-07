Namespace QuickAccess

    ''' <summary>ピン留め・解除の結果（M1-93）。</summary>
    Public NotInheritable Class PinActionResult

        Public Sub New(pinned As Integer, unpinned As Integer, moved As Integer)
            Me.Pinned = pinned
            Me.Unpinned = unpinned
            Me.Moved = moved
        End Sub

        ''' <summary>新しくピン留めした数。</summary>
        Public ReadOnly Property Pinned As Integer
        ''' <summary>外した数。</summary>
        Public ReadOnly Property Unpinned As Integer
        ''' <summary>ほかのグループから動かした数（サイドバーへのドラッグ）。</summary>
        Public ReadOnly Property Moved As Integer

    End Class

    ''' <summary>
    ''' 利用者の操作でまとめてピン留め・解除する（02 §4.2、M1-93）。パスの表記は、利用の記録と同じく索引のルートの表記にそろえて照合用にし（resolvePath。
    ''' 07 §1 #71）、そろえる前の表記（items のパス）を表示用の表記として新しいピンに覚えさせる（07 §1 #315。ピン留め済みの場所は、最初の表記のまま）。
    ''' 指定のグループがなければ（ほかのウィンドウで消したなど）、「未分類」に入れる。
    ''' データベースを読み書きするので、UI スレッドからは呼ばない。
    ''' </summary>
    Public NotInheritable Class PinActions

        Private Sub New()
        End Sub

        ''' <summary>
        ''' ピン留めを切り替える（Ctrl+Shift+P）。選んだ場所がすべてピン留め済みなら外す。そうでなければ、まだのものを groupId（Nothing なら「未分類」）に
        ''' ピン留めする（ピン留め済みのものはそのまま）。items は（パス、フォルダか）の並び。
        ''' </summary>
        Public Shared Function Toggle(pins As PinStore, items As IEnumerable(Of Tuple(Of String, Boolean)), groupId As Long?,
                                      Optional resolvePath As Func(Of String, String) = Nothing) As PinActionResult
            Dim targets As List(Of PinTarget) = Resolve(pins, items, resolvePath)
            If targets.Count = 0 Then Return New PinActionResult(0, 0, 0)
            If targets.All(Function(target) target.Pin IsNot Nothing) Then
                Dim unpinned As Integer = 0
                For Each id As Long In targets.Select(Function(target) target.Pin.Id).Distinct()
                    If pins.RemovePin(id) Then unpinned += 1
                Next
                Return New PinActionResult(0, unpinned, 0)
            End If
            Dim pinned As Integer = 0
            Dim group As Long? = ExistingGroup(pins, groupId)
            For Each target As PinTarget In targets
                If target.Pin IsNot Nothing Then Continue For
                pins.AddPin(target.Path, target.IsFolder, group, target.DisplayPath)
                pinned += 1
            Next
            Return New PinActionResult(pinned, 0, 0)
        End Function

        ''' <summary>
        ''' ピン留めする（サイドバーへのドラッグ）。まだのものを groupId（Nothing なら「未分類」）の最後に足す。ピン留め済みで別のグループにあるものは、
        ''' groupId を指定していれば、そのグループの最後へ動かす。
        ''' </summary>
        Public Shared Function Add(pins As PinStore, items As IEnumerable(Of Tuple(Of String, Boolean)), groupId As Long?,
                                   Optional resolvePath As Func(Of String, String) = Nothing) As PinActionResult
            Dim pinned As Integer = 0
            Dim moved As Integer = 0
            Dim targets As List(Of PinTarget) = Resolve(pins, items, resolvePath)
            Dim group As Long? = If(targets.Count = 0, groupId, ExistingGroup(pins, groupId))
            For Each target As PinTarget In targets
                If target.Pin Is Nothing Then
                    pins.AddPin(target.Path, target.IsFolder, group, target.DisplayPath)
                    pinned += 1
                ElseIf group.HasValue AndAlso target.Pin.GroupId <> group.Value Then
                    pins.MovePin(target.Pin.Id, group.Value, Integer.MaxValue)
                    moved += 1
                End If
            Next
            Return New PinActionResult(pinned, 0, moved)
        End Function

        ''' <summary>
        ''' ピン留めを外すだけにする（別名のあるピンを確かめた後。確かめている間に状態が変わっても、ピン留めには回らない。M1-98b）。
        ''' ピン留めしていない場所は何もしない。
        ''' </summary>
        Public Shared Function Unpin(pins As PinStore, items As IEnumerable(Of Tuple(Of String, Boolean)),
                                     Optional resolvePath As Func(Of String, String) = Nothing) As PinActionResult
            Dim unpinned As Integer = 0
            For Each id As Long In Resolve(pins, items, resolvePath).Where(Function(target) target.Pin IsNot Nothing).Select(Function(target) target.Pin.Id).Distinct()
                If pins.RemovePin(id) Then unpinned += 1
            Next
            Return New PinActionResult(0, unpinned, 0)
        End Function

        ''' <summary>
        ''' <see cref="Toggle"/> が外すピンのうち、別名のあるもの（外す前に確かめるため。別名は、もう一度ピン留めしても戻らない。02 §4.2、M1-98b）。
        ''' Toggle がピン留めする場合（まだのものがある）は空。
        ''' </summary>
        Public Shared Function AliasedPinsToRemove(pins As PinStore, items As IEnumerable(Of Tuple(Of String, Boolean)),
                                                   Optional resolvePath As Func(Of String, String) = Nothing) As List(Of Pin)
            Dim targets As List(Of PinTarget) = Resolve(pins, items, resolvePath)
            If targets.Count = 0 OrElse Not targets.All(Function(target) target.Pin IsNot Nothing) Then Return New List(Of Pin)()
            Return targets.Select(Function(target) target.Pin).Where(Function(pin) pin.Alias IsNot Nothing).
                GroupBy(Function(pin) pin.Id).Select(Function(group) group.First()).ToList()
        End Function

        ''' <summary>
        ''' ピンを、グループ groupId の最後へ動かす（ピンの右クリックの「グループへ移動」。02 §4.2、M1-98b）。groupId が Nothing か、そのグループが
        ''' なければ「未分類」へ（なければ作る）。ピンがなければ（ほかのウィンドウで外したなど）False。
        ''' </summary>
        Public Shared Function MoveToGroup(pins As PinStore, pinId As Long, groupId As Long?) As Boolean
            If pins Is Nothing Then Throw New ArgumentNullException(NameOf(pins))
            If Not pins.GetPins().Any(Function(pin) pin.Id = pinId) Then Return False
            Dim target As Long? = ExistingGroup(pins, groupId)
            If Not target.HasValue Then target = pins.EnsureUncategorized()
            pins.MovePin(pinId, target.Value, Integer.MaxValue)
            Return True
        End Function

        ''' <summary>groupId のグループがなければ（ほかのウィンドウで消したなど）Nothing（「未分類」に入れる）。</summary>
        Private Shared Function ExistingGroup(pins As PinStore, groupId As Long?) As Long?
            If Not groupId.HasValue Then Return Nothing
            Return If(pins.GetGroups().Any(Function(group) group.Id = groupId.Value), groupId, CType(Nothing, Long?))
        End Function

        ''' <summary>ピン留め・解除する場所 1 つ（<see cref="Resolve"/>）。</summary>
        Private NotInheritable Class PinTarget

            Public Sub New(path As String, isFolder As Boolean, pin As Pin, displayPath As String)
                Me.Path = path
                Me.IsFolder = isFolder
                Me.Pin = pin
                Me.DisplayPath = displayPath
            End Sub

            ''' <summary>照合用の表記（そろえた後）。</summary>
            Public ReadOnly Property Path As String
            Public ReadOnly Property IsFolder As Boolean
            ''' <summary>今のピン（なければ Nothing）。</summary>
            Public ReadOnly Property Pin As Pin
            ''' <summary>表示用の表記（そろえる前の表記。照合用と同じなら Nothing）。</summary>
            Public ReadOnly Property DisplayPath As String

        End Class

        ''' <summary>表記をそろえ、同じ場所を 1 つにして（最初のものの表記を使う）、今のピン（なければ Nothing）とそろえる前の表記を添える。</summary>
        Private Shared Function Resolve(pins As PinStore, items As IEnumerable(Of Tuple(Of String, Boolean)),
                                        resolvePath As Func(Of String, String)) As List(Of PinTarget)
            If pins Is Nothing Then Throw New ArgumentNullException(NameOf(pins))
            If items Is Nothing Then Throw New ArgumentNullException(NameOf(items))
            Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
            Dim result As New List(Of PinTarget)()
            For Each item As Tuple(Of String, Boolean) In items
                If item Is Nothing OrElse String.IsNullOrEmpty(item.Item1) Then Continue For
                Dim path As String = If(resolvePath Is Nothing, item.Item1, resolvePath(item.Item1))
                If Not seen.Add(AppDatabase.PathKey(path)) Then Continue For
                result.Add(New PinTarget(path, item.Item2, pins.FindPin(path), AppDatabase.StoredDisplayPath(path, item.Item1)))
            Next
            Return result
        End Function

    End Class

End Namespace
