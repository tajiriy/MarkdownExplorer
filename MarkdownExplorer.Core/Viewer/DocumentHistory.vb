Namespace Viewer

    ''' <summary>
    ''' ビューワの文書の履歴（02 §7.3 の「別の Markdown を開くと表示が切り替わり、戻る／進むで行き来できる」。M2-39）。開いた文書のパスを積み、
    ''' 戻る・進むで行き来する。今の文書と同じパスを開いたときは積まない（大文字小文字は区別しない）。戻った後に別の文書を開くと、進む側は捨てる。
    ''' 古いものから捨てて、<see cref="MaxEntries"/> 件までにする。UI スレッドで使う。
    ''' </summary>
    Public NotInheritable Class DocumentHistory

        ''' <summary>覚える文書の数の上限。</summary>
        Public Const MaxEntries As Integer = 100

        Private ReadOnly _items As New List(Of String)()
        Private _index As Integer = -1

        ''' <summary>今の文書（まだ開いていなければ Nothing）。</summary>
        Public ReadOnly Property Current As String
            Get
                Return If(_index < 0, Nothing, _items(_index))
            End Get
        End Property

        Public ReadOnly Property CanGoBack As Boolean
            Get
                Return _index > 0
            End Get
        End Property

        Public ReadOnly Property CanGoForward As Boolean
            Get
                Return _index >= 0 AndAlso _index < _items.Count - 1
            End Get
        End Property

        ''' <summary>path を開いた（今の文書と同じなら積まずに False）。</summary>
        Public Function Navigate(path As String) As Boolean
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            If String.Equals(Current, path, StringComparison.OrdinalIgnoreCase) Then Return False
            ' 進む側を捨てる
            If _index < _items.Count - 1 Then _items.RemoveRange(_index + 1, _items.Count - _index - 1)
            _items.Add(path)
            If _items.Count > MaxEntries Then _items.RemoveRange(0, _items.Count - MaxEntries)
            _index = _items.Count - 1
            Return True
        End Function

        ''' <summary>一つ前の文書へ戻る（戻れなければ Nothing）。</summary>
        Public Function GoBack() As String
            If Not CanGoBack Then Return Nothing
            _index -= 1
            Return _items(_index)
        End Function

        ''' <summary>一つ先の文書へ進む（進めなければ Nothing）。</summary>
        Public Function GoForward() As String
            If Not CanGoForward Then Return Nothing
            _index += 1
            Return _items(_index)
        End Function

    End Class

End Namespace
