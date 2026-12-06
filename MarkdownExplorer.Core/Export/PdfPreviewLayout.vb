Namespace Export

    ''' <summary>PDF 出力のプレビューの拡大のしかた（03 §2.2。M4-41）。</summary>
    Public Enum PreviewZoom
        ''' <summary>ページの幅を表示の幅に合わせる（既定）。</summary>
        FitWidth
        ''' <summary>1 ページ全体が表示に収まるようにする。</summary>
        FitPage
    End Enum

    ''' <summary>ページの大きさ（PDF のページの大きさ。DIP〔1/96 インチ〕）。</summary>
    Public Structure PageExtent

        Public Sub New(width As Double, height As Double)
            Me.Width = width
            Me.Height = height
        End Sub

        Public ReadOnly Property Width As Double

        Public ReadOnly Property Height As Double

    End Structure

    ''' <summary>プレビューの中のページの場所（ピクセル。全体の左上からの位置）。</summary>
    Public Structure PreviewPageBounds

        Public Sub New(x As Integer, y As Integer, width As Integer, height As Integer)
            Me.X = x
            Me.Y = y
            Me.Width = width
            Me.Height = height
        End Sub

        Public ReadOnly Property X As Integer

        Public ReadOnly Property Y As Integer

        Public ReadOnly Property Width As Integer

        Public ReadOnly Property Height As Integer

        ''' <summary>下端（含まない）。</summary>
        Public ReadOnly Property Bottom As Integer
            Get
                Return Y + Height
            End Get
        End Property

    End Structure

    ''' <summary>見えているページの範囲（先頭と末尾の番号。0 から数える）。見えているページがなければ <see cref="IsEmpty"/>。</summary>
    Public Structure PreviewPageRange

        Public Sub New(first As Integer, last As Integer)
            Me.First = first
            Me.Last = last
        End Sub

        Public ReadOnly Property First As Integer

        Public ReadOnly Property Last As Integer

        Public ReadOnly Property IsEmpty As Boolean
            Get
                Return Last < First
            End Get
        End Property

        Public Shared ReadOnly Property Empty As New PreviewPageRange(0, -1)

    End Structure

    ''' <summary>
    ''' 作り直したときに戻す位置（03 §2.2。M4-41）: 表示の上端があるページの番号と、そのページの高さに対する、ページの上端から表示の上端までの割合
    ''' （ページの上の余白なら負、ページの後の間なら 1 を超える）。
    ''' </summary>
    Public Structure PreviewAnchor

        Public Sub New(pageIndex As Integer, fraction As Double)
            Me.PageIndex = pageIndex
            Me.Fraction = fraction
        End Sub

        Public ReadOnly Property PageIndex As Integer

        Public ReadOnly Property Fraction As Double

    End Structure

    ''' <summary>
    ''' PDF 出力のプレビューのページの配置（03 §2.2、04 §7.3。M4-41）。ページを縦に並べ、それぞれを表示の幅の中央に置く。拡大率は、いちばん大きいページが
    ''' 表示の幅（ページ全体なら、幅と高さ）に収まるように決める。座標はすべてピクセル（表示の大きさと同じ単位）。
    ''' </summary>
    Public NotInheritable Class PdfPreviewLayout

        ''' <summary>拡大率の下限（表示がとても小さくても、ページを 0 の大きさにしない）。</summary>
        Private Const MinScale As Double = 0.01

        ''' <summary>1 ページの幅・高さの上限（ピクセル。極端に大きいページでも、整数があふれないように）。</summary>
        Private Const MaxPagePixels As Integer = 1000000

        ''' <summary>位置・全体の大きさの上限（ピクセル。スクロールの位置に表示の高さを足しても、整数があふれないように）。</summary>
        Private Const MaxCoordinate As Integer = Integer.MaxValue \ 2

        Private ReadOnly _pages As PreviewPageBounds()

        Private Sub New(pages As PreviewPageBounds(), scale As Double, contentWidth As Integer, contentHeight As Integer, viewHeight As Integer)
            _pages = pages
            Me.Scale = scale
            Me.ContentWidth = contentWidth
            Me.ContentHeight = contentHeight
            Me.ViewHeight = viewHeight
        End Sub

        ''' <summary>
        ''' 配置を計算する。pages は各ページの大きさ（DIP）、viewWidth・viewHeight は表示の大きさ（スクロールバーを除く）、margin は全体の周りの余白、
        ''' gap はページの間。
        ''' </summary>
        Public Shared Function Create(pages As IReadOnlyList(Of PageExtent), viewWidth As Integer, viewHeight As Integer, zoom As PreviewZoom,
                                      margin As Integer, gap As Integer) As PdfPreviewLayout
            If pages Is Nothing Then Throw New ArgumentNullException(NameOf(pages))
            viewWidth = Math.Max(0, viewWidth)
            viewHeight = Math.Max(0, viewHeight)
            margin = Math.Max(0, margin)
            gap = Math.Max(0, gap)
            If pages.Count = 0 Then Return New PdfPreviewLayout(New PreviewPageBounds() {}, 1, viewWidth, 0, viewHeight)
            ' 大きさが数でない・0 以下のページは 1 として扱う
            Dim widths(pages.Count - 1) As Double
            Dim heights(pages.Count - 1) As Double
            Dim widest As Double = 1
            Dim tallest As Double = 1
            For i As Integer = 0 To pages.Count - 1
                widths(i) = Usable(pages(i).Width)
                heights(i) = Usable(pages(i).Height)
                widest = Math.Max(widest, widths(i))
                tallest = Math.Max(tallest, heights(i))
            Next
            Dim scale As Double = Math.Max(1, viewWidth - 2 * margin) / widest
            If zoom = PreviewZoom.FitPage Then scale = Math.Min(scale, Math.Max(1, viewHeight - 2 * margin) / tallest)
            scale = Math.Max(MinScale, scale)
            margin = Math.Min(margin, MaxPagePixels)
            gap = Math.Min(gap, MaxPagePixels)
            Dim bounds(pages.Count - 1) As PreviewPageBounds
            Dim contentWidth As Integer = 0
            For i As Integer = 0 To pages.Count - 1
                contentWidth = Math.Max(contentWidth, Pixels(widths(i) * scale) + 2 * margin)
            Next
            contentWidth = Math.Max(contentWidth, viewWidth)
            ' 縦は Long で足し、上限で止める（それより下のページは、上限の位置に重ねる）
            Dim y As Long = margin
            For i As Integer = 0 To pages.Count - 1
                Dim width As Integer = Pixels(widths(i) * scale)
                Dim height As Integer = Pixels(heights(i) * scale)
                Dim top As Integer = CInt(Math.Min(y, CLng(MaxCoordinate)))
                bounds(i) = New PreviewPageBounds((contentWidth - width) \ 2, top, width, CInt(Math.Max(1L, Math.Min(CLng(height), CLng(MaxCoordinate) - top))))
                y += height + gap
            Next
            Dim contentHeight As Integer = CInt(Math.Min(y - gap + margin, CLng(MaxCoordinate)))
            Return New PdfPreviewLayout(bounds, scale, contentWidth, contentHeight, viewHeight)
        End Function

        ''' <summary>ページの大きさ（DIP）として使える値（数でない・0 以下なら 1）。</summary>
        Private Shared Function Usable(value As Double) As Double
            If Double.IsNaN(value) OrElse Double.IsInfinity(value) OrElse value <= 0 Then Return 1
            Return value
        End Function

        ''' <summary>ピクセルの大きさ（1〜<see cref="MaxPagePixels"/>）。</summary>
        Private Shared Function Pixels(value As Double) As Integer
            If Double.IsNaN(value) Then Return 1
            Return CInt(Math.Max(1, Math.Min(MaxPagePixels, Math.Round(value))))
        End Function

        ''' <summary>拡大率（DIP に掛けるとピクセル）。</summary>
        Public ReadOnly Property Scale As Double

        ''' <summary>全体の幅（表示の幅より小さくはしない。ページがなければ表示の幅）。</summary>
        Public ReadOnly Property ContentWidth As Integer

        ''' <summary>全体の高さ（ページがなければ 0）。</summary>
        Public ReadOnly Property ContentHeight As Integer

        ''' <summary>表示の高さ。</summary>
        Public ReadOnly Property ViewHeight As Integer

        ''' <summary>ページの数。</summary>
        Public ReadOnly Property PageCount As Integer
            Get
                Return _pages.Length
            End Get
        End Property

        ''' <summary>ページの場所（0 から数える）。</summary>
        Public Function PageBounds(index As Integer) As PreviewPageBounds
            Return _pages(index)
        End Function

        ''' <summary>スクロールできるいちばん下の位置（全体が表示に収まれば 0）。</summary>
        Public ReadOnly Property MaxScroll As Integer
            Get
                Return Math.Max(0, ContentHeight - ViewHeight)
            End Get
        End Property

        ''' <summary>スクロールの位置を 0〜<see cref="MaxScroll"/> に収める。</summary>
        Public Function ClampScroll(scrollY As Integer) As Integer
            Return Math.Max(0, Math.Min(MaxScroll, scrollY))
        End Function

        ''' <summary>スクロールの位置で、表示（上端 scrollY、高さ <see cref="ViewHeight"/>）に一部でもかかるページの範囲。</summary>
        Public Function VisiblePages(scrollY As Integer) As PreviewPageRange
            Dim top As Integer = scrollY
            Dim bottom As Integer = scrollY + ViewHeight
            Dim first As Integer = -1
            Dim last As Integer = -1
            For i As Integer = 0 To _pages.Length - 1
                If _pages(i).Bottom <= top OrElse _pages(i).Y >= bottom Then
                    If first >= 0 Then Exit For
                    Continue For
                End If
                If first < 0 Then first = i
                last = i
            Next
            If first < 0 Then Return PreviewPageRange.Empty
            Return New PreviewPageRange(first, last)
        End Function

        ''' <summary>
        ''' 今のページ（表示にかかる高さがいちばん大きいページ。同じなら前のページ）。表示にかかるページがなければ、表示の上端より前の最後のページ
        ''' （ページがなければ -1）。
        ''' </summary>
        Public Function CurrentPage(scrollY As Integer) As Integer
            If _pages.Length = 0 Then Return -1
            Dim range As PreviewPageRange = VisiblePages(scrollY)
            If range.IsEmpty Then
                Dim before As Integer = 0
                For i As Integer = 0 To _pages.Length - 1
                    If _pages(i).Y <= scrollY Then before = i
                Next
                Return before
            End If
            Dim best As Integer = range.First
            Dim bestHeight As Integer = -1
            For i As Integer = range.First To range.Last
                Dim visible As Integer = Math.Min(_pages(i).Bottom, scrollY + ViewHeight) - Math.Max(_pages(i).Y, scrollY)
                If visible > bestHeight Then
                    best = i
                    bestHeight = visible
                End If
            Next
            Return best
        End Function

        ''' <summary>
        ''' スクロールの位置を、作り直した後に戻すための位置にする: 表示の上端が、あるページの上端から次のページの上端まで（ページの後の間を含む）にあれば、
        ''' そのページ。最初のページの上の余白なら最初のページ（割合は負）。ページがなければ (0, 0)。
        ''' </summary>
        Public Function AnchorAt(scrollY As Integer) As PreviewAnchor
            If _pages.Length = 0 Then Return New PreviewAnchor(0, 0)
            Dim index As Integer = 0
            For i As Integer = 1 To _pages.Length - 1
                If _pages(i).Y <= scrollY Then index = i Else Exit For
            Next
            Return New PreviewAnchor(index, (scrollY - _pages(index).Y) / _pages(index).Height)
        End Function

        ''' <summary>
        ''' 戻す位置（<see cref="AnchorAt"/>）に当たるスクロールの位置（0〜<see cref="MaxScroll"/> に収める）。ページが減って、そのページがなければ、最後のページの
        ''' 上端。ページの後の間（割合が 1 を超える）は、ページの高さに対する割合で戻すので、拡大率が大きく変わると近似になる。
        ''' </summary>
        Public Function ScrollFor(anchor As PreviewAnchor) As Integer
            If _pages.Length = 0 Then Return 0
            Dim index As Integer = Math.Max(0, anchor.PageIndex)
            Dim fraction As Double = anchor.Fraction
            If index >= _pages.Length Then
                index = _pages.Length - 1
                fraction = 0
            End If
            If Double.IsNaN(fraction) OrElse Double.IsInfinity(fraction) Then fraction = 0
            Dim page As PreviewPageBounds = _pages(index)
            Return ClampScroll(CInt(Math.Round(Math.Max(Integer.MinValue / 2.0, Math.Min(Integer.MaxValue / 2.0, page.Y + fraction * page.Height)))))
        End Function

    End Class

End Namespace
