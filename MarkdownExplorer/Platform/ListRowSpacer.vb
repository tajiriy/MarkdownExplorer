Imports System.Runtime.InteropServices

Namespace Platform

    ''' <summary>
    ''' 一覧（詳細表示）の行の高さを決める、空白の絵 1 つのイメージリスト（行の間を少し空ける。03 §4。M4-34・M4-34a）。詳細表示の行の高さは、
    ''' 小さいアイコンのイメージリストの絵の高さと文字の高さで OS が決めるので、アイコンの幅で、行の高さにしたい高さの空白の絵を入れる。
    ''' アイコンは名前の列を自分で描くときに、システムのイメージリストから描く（システムのイメージリストから絵を取り出すと、シェルがアイコンを足すのと
    ''' ぶつかって、ほかのスレッドのアイコンの取得が失敗することがあるため）。UI スレッドで使う。
    ''' </summary>
    Friend NotInheritable Class ListRowSpacer

        Private ReadOnly _images As ImageList

        ''' <summary>images（一覧の SmallImageList）に空白の絵を入れて使う。</summary>
        Friend Sub New(images As ImageList)
            If images Is Nothing Then Throw New ArgumentNullException(NameOf(images))
            _images = images
        End Sub

        ''' <summary>絵の大きさを width × height（高さは 1〜256）にして、空白の絵を 1 つ入れる。</summary>
        Friend Sub Reset(width As Integer, height As Integer)
            _images.Images.Clear()
            _images.ImageSize = New Size(Math.Max(1, Math.Min(256, width)), Math.Max(1, Math.Min(256, height)))
            ' ハンドルを作っておく（Handle を取るとできる。ハンドルを作る前の ImageList は渡した絵そのものを持つので、足した絵を写させてから捨てられるように）
            GC.KeepAlive(_images.Handle)
            Using blank As New Bitmap(_images.ImageSize.Width, _images.ImageSize.Height)
                _images.Images.Add(blank)
            End Using
        End Sub

        Private Const LVM_GETITEMSPACING As Integer = &H1000 + 51

        <DllImport("user32.dll", EntryPoint:="SendMessageW", ExactSpelling:=True)>
        Private Shared Function SendMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As IntPtr) As IntPtr
        End Function

        ''' <summary>
        ''' list（詳細表示）の行の高さ（px。OS が絵の高さと文字の高さから決めたもの。小さいアイコンの間隔の高さが、詳細表示の行の高さと同じ）。
        ''' ハンドルがなければ 0。
        ''' </summary>
        Friend Shared Function RowHeight(list As ListView) As Integer
            If list Is Nothing OrElse Not list.IsHandleCreated Then Return 0
            Dim spacing As Long = SendMessage(list.Handle, LVM_GETITEMSPACING, New IntPtr(1), IntPtr.Zero).ToInt64()
            Return CInt((spacing >> 16) And &HFFFF)
        End Function

    End Class

End Namespace
