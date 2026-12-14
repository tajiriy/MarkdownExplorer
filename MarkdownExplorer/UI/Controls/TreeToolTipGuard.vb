Imports MarkdownExplorer.Platform

''' <summary>
''' TreeView の項目のヒント（<c>ShowNodeToolTips</c>。サイドバーのパスなど）が消えずに残らないように見張る（2026-12-14 の不具合「ツールチップが消えずに
''' 残る場合がある」。M4-225）。マウスがツリーを離れたとき・フォームがアクティブでなくなったときに消し、ツリーの上でマウスを動かしてからは、短い間隔で
''' カーソルとフォームを見て、カーソルがツリーの外へ出た（離れた知らせが来ないことがある）・フォームがアクティブでないなら消す。項目を作り直す前は、
''' 呼び出し側が <see cref="Hide"/> を呼ぶ（ヒントを出していた項目がなくなっても、ヒントの窓は残るため）。UI スレッドで使う。
''' </summary>
Friend NotInheritable Class TreeToolTipGuard
    Implements IDisposable

    ''' <summary>カーソルを見る間隔（ミリ秒）。</summary>
    Private Const WatchInterval As Integer = 250

    Private ReadOnly _tree As TreeView
    Private ReadOnly _form As Form
    Private ReadOnly _timer As New Timer With {.Interval = WatchInterval}
    Private _disposed As Boolean

    ''' <summary>form の中の tree を見張る。</summary>
    Friend Sub New(tree As TreeView, form As Form)
        If tree Is Nothing Then Throw New ArgumentNullException(NameOf(tree))
        If form Is Nothing Then Throw New ArgumentNullException(NameOf(form))
        _tree = tree
        _form = form
        AddHandler _tree.MouseMove, AddressOf Tree_MouseMove
        AddHandler _tree.MouseLeave, AddressOf Tree_MouseLeave
        AddHandler _form.Deactivate, AddressOf Form_Deactivate
        AddHandler _timer.Tick, AddressOf Timer_Tick
    End Sub

    ''' <summary>
    ''' ヒントを出していれば消す。カーソルがツリーの上なら見張りを続け（作り直した後にヒントがまた出ても、外へ出たら消せるように）、外なら止める
    ''' （次にツリーの上でマウスを動かしたら、また見張る）。
    ''' </summary>
    Friend Sub Hide()
        If _disposed Then Return
        TreeViewStyle.HideToolTip(_tree)
        If CursorInside() Then
            _timer.Start()
        Else
            _timer.Stop()
        End If
    End Sub

    Private Sub Tree_MouseMove(sender As Object, e As MouseEventArgs)
        If Not _timer.Enabled Then _timer.Start()
    End Sub

    ''' <summary>
    ''' マウスがツリーを離れた。カーソルがまだツリーの上なら（ヒントの窓がカーソルの下に出て、離れた知らせが来ることがある）消さずに、見張りに任せる。
    ''' </summary>
    Private Sub Tree_MouseLeave(sender As Object, e As EventArgs)
        If CursorInside() Then Return
        Hide()
    End Sub

    Private Sub Form_Deactivate(sender As Object, e As EventArgs)
        Hide()
    End Sub

    Private Sub Timer_Tick(sender As Object, e As EventArgs)
        If _tree.IsDisposed OrElse Not _tree.IsHandleCreated Then
            _timer.Stop()
            Return
        End If
        If Not CursorInside() OrElse Form.ActiveForm IsNot _form Then Hide()
    End Sub

    ''' <summary>カーソルが、見えているツリーの中にあるか。</summary>
    Private Function CursorInside() As Boolean
        Return Not _tree.IsDisposed AndAlso _tree.IsHandleCreated AndAlso _tree.Visible AndAlso
            _tree.ClientRectangle.Contains(_tree.PointToClient(Cursor.Position))
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        If _disposed Then Return
        _disposed = True
        _timer.Stop()
        RemoveHandler _tree.MouseMove, AddressOf Tree_MouseMove
        RemoveHandler _tree.MouseLeave, AddressOf Tree_MouseLeave
        RemoveHandler _form.Deactivate, AddressOf Form_Deactivate
        RemoveHandler _timer.Tick, AddressOf Timer_Tick
        _timer.Dispose()
    End Sub

End Class
