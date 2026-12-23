Imports System.IO

Namespace FileSystem

    ''' <summary>
    ''' 文書を開いただけで自動で読むもの（本文の画像・フォルダの README の自動のプレビュー）が、リンクを通ってほかのネットワークの共有（SMB）へ出ないかの判定
    ''' （04 §7.1。M4-288。S-11）。つなぎに行ってから「読まない」と決めても、接続で資格情報が相手へ送られた後なので遅い。そのため、
    ''' <b>リンクの先を開かずに</b>、パスの要素を上から 1 つずつ <see cref="ILinkProbe"/> で調べる。
    '''
    ''' - 文書がネットワークの場所（UNC・割り当てたネットワークドライブ）にあるときは何もしない（OS の既定は、リモートのシンボリックリンクからほかのリモートへはたどらない）。
    ''' - 文書のフォルダと対象の共通の祖先から対象までの要素を調べる（祖先より上のリンクは、文書自体がその先にあるだけなので当たらない）。共通の祖先がない
    '''   （別のドライブの絶対パス）ときは、対象の根から調べる。最後の要素（ファイル自体）も調べる。
    ''' - 要素がリンクで指す先が UNC なら「出る」（その先は調べない）。ローカルなら、先のパスに残りの要素をつないで続ける（リンクの連なりは <see cref="MaxHops"/> まで。
    '''   超えたら「出る」）。ジャンクション・同じ PC の中のリンクは読む。
    ''' - 要素を調べられなかったときは「出ない」（あとの読み取りが、同じわけで失敗する）。
    ''' 「このフォルダまではリンクなし」は覚える（文書が替わったら <see cref="Reset"/>）。複数のスレッドから呼んでよい。
    ''' </summary>
    Public NotInheritable Class ShareLeaveCheck

        ''' <summary>リンクの連なりをたどる上限。</summary>
        Public Const MaxHops As Integer = 16

        Private ReadOnly _probe As ILinkProbe
        Private ReadOnly _isNetwork As Func(Of String, Boolean)
        Private ReadOnly _clear As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Private ReadOnly _lock As New Object()

        ''' <param name="probe">要素を調べる口。</param>
        ''' <param name="isNetwork">パスがネットワークの場所か（I/O をしない判定。UNC・割り当てたネットワークドライブ）。</param>
        Public Sub New(probe As ILinkProbe, isNetwork As Func(Of String, Boolean))
            If probe Is Nothing Then Throw New ArgumentNullException(NameOf(probe))
            If isNetwork Is Nothing Then Throw New ArgumentNullException(NameOf(isNetwork))
            _probe = probe
            _isNetwork = isNetwork
        End Sub

        ''' <summary>「リンクなし」の覚えを捨てる（文書が替わったとき）。</summary>
        Public Sub Reset()
            SyncLock _lock
                _clear.Clear()
            End SyncLock
        End Sub

        ''' <summary>target を読むと、documentFolder の文書からリンクを通ってほかのネットワークの共有へ出るか。</summary>
        Public Function LeavesToAnotherShare(documentFolder As String, target As String) As Boolean
            If String.IsNullOrEmpty(documentFolder) OrElse String.IsNullOrEmpty(target) Then Return False
            Dim folderParts As List(Of String) = Split(documentFolder)
            Dim targetParts As List(Of String) = Split(target)
            If folderParts Is Nothing OrElse targetParts Is Nothing Then Return False
            If _isNetwork(Join(folderParts, folderParts.Count)) Then Return False
            Dim common As Integer = 0
            While common < folderParts.Count AndAlso common < targetParts.Count AndAlso
                String.Equals(folderParts(common), targetParts(common), StringComparison.OrdinalIgnoreCase)
                common += 1
            End While
            If common = 0 Then common = 1
            Dim current As String = Join(targetParts, common)
            Dim pending As New Queue(Of String)
            For i As Integer = common To targetParts.Count - 1
                pending.Enqueue(targetParts(i))
            Next
            Dim hops As Integer = 0
            While pending.Count > 0
                Dim candidate As String = current.TrimEnd("\"c) & "\" & pending.Dequeue()
                Dim isLast As Boolean = pending.Count = 0
                If Not isLast AndAlso IsClear(candidate) Then
                    current = candidate
                    Continue While
                End If
                Dim result As LinkProbeResult = _probe.Probe(candidate)
                Select Case result.Kind
                    Case LinkProbeKind.Unavailable
                        Return False
                    Case LinkProbeKind.Plain
                        If Not isLast Then MarkClear(candidate)
                        current = candidate
                    Case Else
                        hops += 1
                        If hops > MaxHops Then Return True
                        Dim destination As String = Resolve(result, current)
                        If destination Is Nothing OrElse destination.StartsWith("\\", StringComparison.Ordinal) Then Return True
                        Dim destinationParts As List(Of String) = Split(destination)
                        ' ボリュームの GUID の形など、ドライブ付きのパスにできないものは、ネットワークではない（続けられないので出ないとする）
                        If destinationParts Is Nothing Then Return False
                        Dim rest As String() = pending.ToArray()
                        pending.Clear()
                        For i As Integer = 1 To destinationParts.Count - 1
                            pending.Enqueue(destinationParts(i))
                        Next
                        For Each part As String In rest
                            pending.Enqueue(part)
                        Next
                        current = Join(destinationParts, 1)
                End Select
            End While
            Return False
        End Function

        Private Function IsClear(path As String) As Boolean
            SyncLock _lock
                Return _clear.Contains(path)
            End SyncLock
        End Function

        Private Sub MarkClear(path As String)
            SyncLock _lock
                _clear.Add(path)
            End SyncLock
        End Sub

        ''' <summary>リンクの指す先の絶対パス（相対のシンボリックリンクは、リンクのあるフォルダからの相対）。読めなければ Nothing。</summary>
        Private Shared Function Resolve(result As LinkProbeResult, linkFolder As String) As String
            If Not result.IsRelative Then Return result.Target
            Try
                Return System.IO.Path.GetFullPath(System.IO.Path.Combine(linkFolder, result.Target))
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is PathTooLongException
                Return Nothing
            End Try
        End Function

        ''' <summary>パスを、根（<c>C:</c>・<c>\\server\share</c>）と各要素に分ける。ドライブ付き・UNC の絶対パスでなければ Nothing（相対パスは今の場所に補われてしまう）。</summary>
        Private Shared Function Split(path As String) As List(Of String)
            Dim normal As String = LongPath.ToNormal(path).Replace("/"c, "\"c)
            If Not (normal.StartsWith("\\", StringComparison.Ordinal) OrElse
                    (normal.Length >= 3 AndAlso Char.IsLetter(normal(0)) AndAlso normal(1) = ":"c AndAlso normal(2) = "\"c)) Then Return Nothing
            Dim full As String
            Try
                full = System.IO.Path.GetFullPath(normal)
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is PathTooLongException
                Return Nothing
            End Try
            Dim parts As New List(Of String)
            If full.StartsWith("\\", StringComparison.Ordinal) Then
                Dim pieces As String() = full.Substring(2).Split(New Char() {"\"c}, StringSplitOptions.RemoveEmptyEntries)
                If pieces.Length < 2 Then Return Nothing
                parts.Add("\\" & pieces(0) & "\" & pieces(1))
                For i As Integer = 2 To pieces.Length - 1
                    parts.Add(pieces(i))
                Next
                Return parts
            End If
            If full.Length < 3 OrElse full(1) <> ":"c Then Return Nothing
            parts.Add(full.Substring(0, 2))
            For Each piece As String In full.Substring(2).Split(New Char() {"\"c}, StringSplitOptions.RemoveEmptyEntries)
                parts.Add(piece)
            Next
            Return parts
        End Function

        ''' <summary>parts の先頭 count 個をパスにする（根だけなら、末尾に「\」を付ける）。</summary>
        Private Shared Function Join(parts As List(Of String), count As Integer) As String
            Dim result As String = parts(0)
            If count <= 1 Then Return result & "\"
            For i As Integer = 1 To count - 1
                result &= "\" & parts(i)
            Next
            Return result
        End Function

    End Class

End Namespace
