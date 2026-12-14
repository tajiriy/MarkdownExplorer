Namespace Settings

    ''' <summary>
    ''' エクスプローラの分割の位置とプレビューの大きさの規則、96 DPI での値と画素の換算（04 §1。M1-01b・M4-81）。WinForms（.NET Framework 4.8）は分割の
    ''' 位置と列の幅を DPI に合わせないので、96 DPI での値を覚えておき、今の DPI の画素に直して当てる。M4-207 でエクスプローラのフォームから移した。
    ''' </summary>
    Public NotInheritable Class SplitLayout

        Private Sub New()
        End Sub

        ''' <summary>96 DPI での値 logical を、dpi の画素にする（Math.Round で丸める。ちょうど半分は偶数へ）。</summary>
        Public Shared Function ToDevice(logical As Integer, dpi As Integer) As Integer
            Return CInt(Math.Round(logical * dpi / 96.0))
        End Function

        ''' <summary>dpi の画素 device を、96 DPI での値にする（Math.Round で丸める）。</summary>
        Public Shared Function ToLogical(device As Integer, dpi As Integer) As Integer
            Return CInt(Math.Round(device * 96.0 / dpi))
        End Function

        ''' <summary>
        ''' 分割の位置 distance を、両側の最小の大きさに収めた値。length は分割する向きの長さ（左右に分けるなら幅、上下なら高さ）。収まらないほど狭ければ
        ''' -1（位置を変えない）。
        ''' </summary>
        Public Shared Function ClampDistance(distance As Integer, length As Integer, splitterWidth As Integer, panel1MinSize As Integer, panel2MinSize As Integer) As Integer
            Dim maximum As Integer = length - splitterWidth - panel2MinSize
            If maximum < panel1MinSize Then Return -1
            Return Math.Max(panel1MinSize, Math.Min(distance, maximum))
        End Function

        ''' <summary>
        ''' プレビューの大きさ（画素）。右に出すなら覚えている幅 logicalWidth、下に出すなら覚えている高さ logicalHeight（どちらも 96 DPI での値）。下の高さが
        ''' 決まっていない（0 以下）間は、一覧とプレビューの領域 available（分割の幅を引いた長さ）の半分（利用者が分割を動かすまで覚えない。02 §6.1。M4-81）。
        ''' </summary>
        Public Shared Function PreviewSize(available As Integer, atBottom As Boolean, logicalWidth As Integer, logicalHeight As Integer, dpi As Integer) As Integer
            If atBottom Then Return If(logicalHeight > 0, ToDevice(logicalHeight, dpi), available \ 2)
            Return ToDevice(logicalWidth, dpi)
        End Function

    End Class

End Namespace
