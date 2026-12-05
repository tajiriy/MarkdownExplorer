Imports System.Drawing.Imaging
Imports System.Runtime.InteropServices

Namespace Platform

    ''' <summary>
    ''' 一覧（詳細表示）の小さいアイコンを、上下に余白を足した絵にして持つイメージリスト（行の間を少し空ける。03 §4。M4-34）。詳細表示の行の高さは
    ''' 小さいアイコンの絵の高さと文字の高さで決まり、OS は絵を行の上端に描くので、行を高くするときは、余白を足した絵でアイコンを縦の中央に置く。
    ''' システムのイメージリストの番号ごとに、初めて使うときに絵を作る（同じ種類のファイルは同じ番号なので、作る数は少ない）。UI スレッドで使う。
    ''' </summary>
    Friend NotInheritable Class PaddedIconList

        Private ReadOnly _images As ImageList
        Private ReadOnly _indexes As New Dictionary(Of Integer, Integer)()
        Private ReadOnly _systemIndexes As New List(Of Integer)()

        ''' <summary>images（一覧の SmallImageList。32bit の色）に絵を入れて使う。</summary>
        Friend Sub New(images As ImageList)
            If images Is Nothing Then Throw New ArgumentNullException(NameOf(images))
            _images = images
        End Sub

        ''' <summary>絵の大きさを、アイコンの幅と height（アイコンより低ければアイコンの高さ）にし、作った絵を捨てる（画面のフォント・DPI が変わったとき）。</summary>
        Friend Sub Reset(iconSize As Size, height As Integer)
            _indexes.Clear()
            _systemIndexes.Clear()
            _images.Images.Clear()
            _images.ImageSize = New Size(iconSize.Width, Math.Min(256, Math.Max(iconSize.Height, height)))
            ' ハンドルを作っておく（Handle を取るとできる。ハンドルを作る前の ImageList は渡した絵そのものを持つので、足した絵を写させてから捨てられるように）
            GC.KeepAlive(_images.Handle)
        End Sub

        ''' <summary>システムのイメージリストの番号 systemIndex の、このリストでの番号（初めてなら絵を作って足す。作れなければ -1）。</summary>
        Friend Function Map(systemIndex As Integer) As Integer
            If systemIndex < 0 Then Return -1
            Dim index As Integer
            If _indexes.TryGetValue(systemIndex, index) Then Return index
            index = -1
            Using icon As Bitmap = ShellIcons.SmallIconBitmap(systemIndex)
                If icon IsNot Nothing Then
                    Dim size As Size = _images.ImageSize
                    Using canvas As New Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb)
                        Using graphics As Graphics = Graphics.FromImage(canvas)
                            graphics.DrawImage(icon, (size.Width - icon.Width) \ 2, (size.Height - icon.Height) \ 2, icon.Width, icon.Height)
                        End Using
                        _images.Images.Add(canvas)
                    End Using
                    index = _images.Images.Count - 1
                    _systemIndexes.Add(systemIndex)
                End If
            End Using
            _indexes(systemIndex) = index
            Return index
        End Function

        ''' <summary>このリストの番号 index の、システムのイメージリストの番号（自分で描く行で使う。なければ -1）。</summary>
        Friend Function SystemIndexOf(index As Integer) As Integer
            Return If(index >= 0 AndAlso index < _systemIndexes.Count, _systemIndexes(index), -1)
        End Function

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
