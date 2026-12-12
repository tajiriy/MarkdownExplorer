Namespace FileSystem

    ''' <summary>ドロップの動き（OLE の DROPEFFECT・WinForms の DragDropEffects と同じ値）。</summary>
    <Flags>
    Public Enum DropEffects
        None = 0
        Copy = 1
        Move = 2
        ''' <summary>ショートカットの作成。</summary>
        Link = 4
    End Enum

    ''' <summary>ドラッグの間のキーとボタン（OLE の grfKeyState・WinForms の DragEventArgs.KeyState と同じ値）。</summary>
    <Flags>
    Public Enum DropKeys
        None = 0
        LeftButton = 1
        RightButton = 2
        Shift = 4
        Control = 8
        MiddleButton = 16
        Alt = 32
    End Enum

    ''' <summary>
    ''' アプリへのドロップの決まり（02 §5.4 の「アプリへのドロップ」。M4-154）。標準エクスプローラと同じく、既定は元と入る先が同じドライブ（共有は
    ''' <c>\\server\share</c> まで）なら移動、違えばコピー。Ctrl でコピー、Shift で移動、Alt か Ctrl+Shift でショートカットの作成。元のアプリが許さない動きは
    ''' 選ばない（既定なら次の動きへ、キーで選んだなら落とせない）。落とせるか（自分の中・同じフォルダへの移動）は <see cref="PastePlan"/> と同じ。
    ''' </summary>
    Public NotInheritable Class DropRules

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 落としたときの動き。sources は元のパス（実体のないもの・画像なら空。コピーだけ）、targetFolder は入る先、keys はドラッグの間のキー、
        ''' allowed は元のアプリが許す動き。落とせなければ <see cref="DropEffects.None"/>。
        ''' </summary>
        Public Shared Function Choose(sources As IReadOnlyCollection(Of String), targetFolder As String, keys As DropKeys, allowed As DropEffects) As DropEffects
            If sources Is Nothing Then Throw New ArgumentNullException(NameOf(sources))
            Dim wanted As DropEffects = ByKeys(keys)
            If wanted <> DropEffects.None Then Return If((allowed And wanted) <> 0, wanted, DropEffects.None)
            Return Preferred(sources, targetFolder, allowed)
        End Function

        ''' <summary>キーで選んだ動き（キーで選んでいなければ <see cref="DropEffects.None"/>）。</summary>
        Public Shared Function ByKeys(keys As DropKeys) As DropEffects
            Dim control As Boolean = (keys And DropKeys.Control) <> 0
            Dim shift As Boolean = (keys And DropKeys.Shift) <> 0
            If (keys And DropKeys.Alt) <> 0 OrElse (control AndAlso shift) Then Return DropEffects.Link
            If control Then Return DropEffects.Copy
            If shift Then Return DropEffects.Move
            Return DropEffects.None
        End Function

        ''' <summary>
        ''' キーを押していないときの動き（右ボタンのメニューで太字にする動きも）。同じドライブなら移動・コピー・リンクの順、違えば（実体のないもの・画像も）
        ''' コピー・移動・リンクの順で、元のアプリが許す最初のもの。
        ''' </summary>
        Public Shared Function Preferred(sources As IReadOnlyCollection(Of String), targetFolder As String, allowed As DropEffects) As DropEffects
            If sources Is Nothing Then Throw New ArgumentNullException(NameOf(sources))
            Dim order As DropEffects() = If(SameVolume(sources, targetFolder),
                                             {DropEffects.Move, DropEffects.Copy, DropEffects.Link},
                                             {DropEffects.Copy, DropEffects.Move, DropEffects.Link})
            For Each effect As DropEffects In order
                If (allowed And effect) <> 0 Then Return effect
            Next
            Return DropEffects.None
        End Function

        ''' <summary>sources がすべて targetFolder と同じドライブ（共有は <c>\\server\share</c> まで）にあるか（sources が空なら False）。</summary>
        Public Shared Function SameVolume(sources As IEnumerable(Of String), targetFolder As String) As Boolean
            If sources Is Nothing Then Throw New ArgumentNullException(NameOf(sources))
            Dim targetRoot As String = VolumeOf(targetFolder)
            If targetRoot Is Nothing Then Return False
            Dim any As Boolean = False
            For Each source As String In sources
                any = True
                If Not String.Equals(VolumeOf(source), targetRoot, StringComparison.OrdinalIgnoreCase) Then Return False
            Next
            Return any
        End Function

        ''' <summary>path のドライブ（<c>C:</c>）か共有（<c>\\server\share</c>）。絶対パスでなければ Nothing。</summary>
        Public Shared Function VolumeOf(path As String) As String
            Dim normalized As String = FolderPath.Normalize(path)
            If normalized Is Nothing Then Return Nothing
            If normalized.Length >= 2 AndAlso normalized(1) = ":"c Then Return normalized.Substring(0, 2)
            ' \\server\share\...
            Dim serverEnd As Integer = normalized.IndexOf("\"c, 2)
            If serverEnd < 0 Then Return Nothing
            Dim shareEnd As Integer = normalized.IndexOf("\"c, serverEnd + 1)
            Return If(shareEnd < 0, normalized, normalized.Substring(0, shareEnd))
        End Function

        ''' <summary>
        ''' effect（コピー・移動・リンク）で sources を targetFolder へ入れられないわけ（入れられれば <see cref="PasteProblem.None"/>）。フォルダを自分自身・
        ''' 自分の中へは入れず、同じフォルダへの移動は何もしない（貼り付けと同じ。<see cref="PastePlan"/>）。リンク（ショートカット）は、自分自身の上にだけ
        ''' 作らない（祖先へのショートカットを中に作るのはよい。02 §5.4）。
        ''' </summary>
        Public Shared Function Problem(sources As IReadOnlyCollection(Of String), targetFolder As String, effect As DropEffects) As PasteProblem
            If sources Is Nothing Then Throw New ArgumentNullException(NameOf(sources))
            Dim target As String = FolderPath.Normalize(targetFolder)
            If target Is Nothing Then Return PasteProblem.NoItems
            If effect = DropEffects.Link Then
                Dim items As List(Of String) = sources.Select(Function(source) FolderPath.Normalize(source)).Where(Function(path) path IsNot Nothing).ToList()
                If items.Count = 0 Then Return PasteProblem.NoItems
                Return If(items.Any(Function(path) String.Equals(path, target, StringComparison.OrdinalIgnoreCase)), PasteProblem.IntoItself, PasteProblem.None)
            End If
            Return PastePlan.Create(sources, targetFolder, move:=effect = DropEffects.Move).Problem
        End Function

    End Class

End Namespace
