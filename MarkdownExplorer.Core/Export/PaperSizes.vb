Namespace Export

    ''' <summary>PDF 出力の用紙（02 §7.6。M4-39）。既定は A4。</summary>
    Public Enum PaperKind
        A4
        A3
        A5
        ''' <summary>B4（JIS）。</summary>
        B4
        ''' <summary>B5（JIS）。</summary>
        B5
        Letter
        Legal
    End Enum

    ''' <summary>PDF 出力の用紙の向き（02 §7.6。M4-39）。既定は縦。</summary>
    Public Enum PageOrientation
        Portrait
        Landscape
    End Enum

    ''' <summary>PDF 出力で、見出しの前で改ページするか（02 §7.6。M4-39）。本文の先頭の見出しの前では改ページしない。既定はしない。</summary>
    Public Enum HeadingPageBreak
        ''' <summary>しない。</summary>
        None
        ''' <summary>見出し 1 の前。</summary>
        Level1
        ''' <summary>見出し 1 と 2 の前。</summary>
        Level1And2
    End Enum

    ''' <summary>用紙の大きさ（mm。向きを当てたもの）。</summary>
    Public Structure PaperSize

        Public Sub New(widthMillimeters As Double, heightMillimeters As Double)
            Me.WidthMillimeters = widthMillimeters
            Me.HeightMillimeters = heightMillimeters
        End Sub

        ''' <summary>幅（mm）。</summary>
        Public ReadOnly Property WidthMillimeters As Double

        ''' <summary>高さ（mm）。</summary>
        Public ReadOnly Property HeightMillimeters As Double

    End Structure

    ''' <summary>PDF 出力の用紙の大きさと名前（02 §7.6。M4-39）。B 判は JIS（日本の B 判）。</summary>
    Public NotInheritable Class PaperSizes

        Private Sub New()
        End Sub

        ''' <summary>選べる用紙（ウィンドウの一覧に並べる順）。</summary>
        Public Shared ReadOnly Property Kinds As IReadOnlyList(Of PaperKind) =
            {PaperKind.A3, PaperKind.A4, PaperKind.A5, PaperKind.B4, PaperKind.B5, PaperKind.Letter, PaperKind.Legal}

        ''' <summary>用紙の縦向きの大きさ（mm）。</summary>
        Public Shared Function Portrait(kind As PaperKind) As PaperSize
            Select Case kind
                Case PaperKind.A3
                    Return New PaperSize(297, 420)
                Case PaperKind.A5
                    Return New PaperSize(148, 210)
                Case PaperKind.B4
                    Return New PaperSize(257, 364)
                Case PaperKind.B5
                    Return New PaperSize(182, 257)
                Case PaperKind.Letter
                    Return New PaperSize(215.9, 279.4)
                Case PaperKind.Legal
                    Return New PaperSize(215.9, 355.6)
                Case Else
                    Return New PaperSize(210, 297)
            End Select
        End Function

        ''' <summary>用紙に向きを当てた大きさ（mm。横向きなら幅と高さを入れ替える）。</summary>
        Public Shared Function SizeOf(kind As PaperKind, orientation As PageOrientation) As PaperSize
            Dim size As PaperSize = Portrait(kind)
            If orientation = PageOrientation.Landscape Then Return New PaperSize(size.HeightMillimeters, size.WidthMillimeters)
            Return size
        End Function

        ''' <summary>ウィンドウの一覧に出す名前。</summary>
        Public Shared Function DisplayName(kind As PaperKind) As String
            Select Case kind
                Case PaperKind.B4
                    Return "B4（JIS）"
                Case PaperKind.B5
                    Return "B5（JIS）"
                Case PaperKind.Letter
                    Return "レター"
                Case PaperKind.Legal
                    Return "リーガル"
                Case Else
                    Return kind.ToString()
            End Select
        End Function

    End Class

End Namespace
