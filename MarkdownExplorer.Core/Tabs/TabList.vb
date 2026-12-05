Namespace Tabs

    ''' <summary>
    ''' エクスプローラのタブの並びと、今のタブ・続けて後ろに開いた最後のタブ（02 §5.1。07 §1 #252。M4-25）。新しいタブ（Ctrl+T・＋）は今のタブの
    ''' すぐ右、後ろに開くタブ（中クリックなど）は、同じタブから続けて開いたら前に開いたタブの右（開いた順に並ぶ）。今のタブを替えたら、続けて開いた
    ''' 最後のタブを忘れる。閉じたときは右（なければ左）のタブを出す。項目の中身は持ち主が持つ（ここは並びだけ）。
    ''' </summary>
    Public NotInheritable Class TabList(Of T As Class)

        Private ReadOnly _list As New List(Of T)()

        ''' <summary>first を 1 つ目の（今の）タブにして始める。</summary>
        Public Sub New(first As T)
            If first Is Nothing Then Throw New ArgumentNullException(NameOf(first))
            _list.Add(first)
            Items = _list.AsReadOnly()
            Current = first
        End Sub

        ''' <summary>タブ（左から順。並びが変わると、同じものの中身が変わる）。</summary>
        Public ReadOnly Property Items As IReadOnlyList(Of T)

        Public ReadOnly Property Count As Integer
            Get
                Return _list.Count
            End Get
        End Property

        ''' <summary>今のタブ。</summary>
        Public ReadOnly Property Current As T

        ''' <summary>今のタブから続けて後ろに開いた最後のタブ（なければ Nothing）。</summary>
        Public ReadOnly Property LastBackground As T

        Public Function IndexOf(item As T) As Integer
            Return _list.IndexOf(item)
        End Function

        Public Function Contains(item As T) As Boolean
            Return item IsNot Nothing AndAlso _list.Contains(item)
        End Function

        ''' <summary>item を今のタブにする（続けて後ろに開いた最後のタブを忘れる）。並びにないタブなら何もしない。</summary>
        Public Sub [Select](item As T)
            If Not Contains(item) Then Return
            _Current = item
            _LastBackground = Nothing
        End Sub

        ''' <summary>新しいタブを今のタブのすぐ右に入れ、入れた位置を返す（今のタブにはしない。呼ぶ側が <see cref="[Select]"/> する）。</summary>
        Public Function InsertAfterCurrent(item As T) As Integer
            Return InsertAt(_list.IndexOf(Current) + 1, item)
        End Function

        ''' <summary>
        ''' タブを後ろに開いて入れ、入れた位置を返す。今のタブから続けて開いていれば、前に開いたタブの右、そうでなければ今のタブのすぐ右に入れる。
        ''' </summary>
        Public Function InsertBackground(item As T) As Integer
            Dim after As T = If(LastBackground IsNot Nothing AndAlso Contains(LastBackground), LastBackground, Current)
            Dim index As Integer = InsertAt(_list.IndexOf(after) + 1, item)
            _LastBackground = item
            Return index
        End Function

        ''' <summary>item を source のすぐ右に入れ、入れた位置を返す（タブの複製）。</summary>
        Public Function InsertAfter(source As T, item As T) As Integer
            If Not Contains(source) Then Throw New ArgumentException("並びにないタブです。", NameOf(source))
            Return InsertAt(_list.IndexOf(source) + 1, item)
        End Function

        Private Function InsertAt(index As Integer, item As T) As Integer
            If item Is Nothing Then Throw New ArgumentNullException(NameOf(item))
            If Contains(item) Then Throw New ArgumentException("既に並びにあるタブです。", NameOf(item))
            _list.Insert(index, item)
            Return index
        End Function

        ''' <summary>item を閉じたときに出すタブ（今のタブなら右、なければ左。今のタブでなければ今のタブのまま。最後の 1 つなら Nothing）。</summary>
        Public Function NextAfterClosing(item As T) As T
            Dim index As Integer = _list.IndexOf(item)
            If index < 0 OrElse _list.Count <= 1 Then Return Nothing
            If item IsNot Current Then Return Current
            Return _list(If(index + 1 < _list.Count, index + 1, index - 1))
        End Function

        ''' <summary>
        ''' item を除き、除いた位置を返す（なければ -1）。今のタブは除かない（先にほかのタブを <see cref="[Select]"/> する。<see cref="InvalidOperationException"/>）。
        ''' 続けて後ろに開いた最後のタブなら、その左のタブ（今のタブより右にあれば）に付け替える（次に開くタブが、開いた順の並びに続くように）。
        ''' </summary>
        Public Function Remove(item As T) As Integer
            Dim index As Integer = _list.IndexOf(item)
            If index < 0 Then Return -1
            If item Is Current Then Throw New InvalidOperationException("今のタブは除けません。")
            If item Is LastBackground Then
                _LastBackground = If(index - 1 > _list.IndexOf(Current), _list(index - 1), Nothing)
            End If
            _list.RemoveAt(index)
            Return index
        End Function

        ''' <summary>keep のほかのタブ（「ほかのタブを閉じる」の対象。左から）。</summary>
        Public Function OthersOf(keep As T) As List(Of T)
            Return _list.Where(Function(item) item IsNot keep).ToList()
        End Function

        ''' <summary>anchor より右のタブ（「右側のタブを閉じる」の対象。左から）。</summary>
        Public Function RightOf(anchor As T) As List(Of T)
            Dim index As Integer = _list.IndexOf(anchor)
            If index < 0 Then Return New List(Of T)()
            Return _list.Skip(index + 1).ToList()
        End Function

        ''' <summary>
        ''' 並びを order に替える（帯の中のドラッグ）。order は同じタブの並べ替えであること。続けて後ろに開いた最後のタブが、今のタブより左へ動いたら忘れる。
        ''' </summary>
        Public Sub Reorder(order As IEnumerable(Of T))
            If order Is Nothing Then Throw New ArgumentNullException(NameOf(order))
            Dim items As List(Of T) = order.ToList()
            If items.Count <> _list.Count OrElse items.Any(Function(item) Not _list.Contains(item)) OrElse items.Distinct().Count() <> items.Count Then
                Throw New ArgumentException("同じタブの並べ替えではありません。", NameOf(order))
            End If
            _list.Clear()
            _list.AddRange(items)
            If LastBackground IsNot Nothing AndAlso _list.IndexOf(LastBackground) < _list.IndexOf(Current) Then _LastBackground = Nothing
        End Sub

    End Class

End Namespace
