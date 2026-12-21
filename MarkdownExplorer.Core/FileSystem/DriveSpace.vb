Namespace FileSystem

    ''' <summary>
    ''' ドライブ・共有の空き（サイドバーのドライブ・共有の項目のヒントと、ドライブの一覧の合計サイズ・空き領域の列。02 §4.1・§5.7。M4-260・M4-270）。その利用者が
    ''' 使える空きと合計（クォータがあれば、その分）から、使っている割合・空きが少ないか（1 割を切ったら、標準エクスプローラと同じく棒を赤にする）・出す文字
    ''' （「空き 133 GB / 239 GB」・「1.22 TB」）を決める。
    ''' </summary>
    Public NotInheritable Class DriveSpace

        ''' <summary>空き freeBytes・合計 totalBytes（バイト）。空きが合計を超えていれば（クォータなどで、そう返ることがある）合計に抑える。</summary>
        Public Sub New(freeBytes As Long, totalBytes As Long)
            If totalBytes <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(totalBytes))
            If freeBytes < 0 Then Throw New ArgumentOutOfRangeException(NameOf(freeBytes))
            Me.FreeBytes = Math.Min(freeBytes, totalBytes)
            Me.TotalBytes = totalBytes
        End Sub

        ''' <summary>
        ''' OS が返した空き（その利用者が使える分）と合計から作る。合計が 0（中身のない・大きさを返さない場所）なら Nothing（空きを出さない。ドライブの一覧では取れなかった行。02 §4.1・§5.7）。
        ''' Long を超える値は Long の最大に抑える。
        ''' </summary>
        Public Shared Function FromQuery(freeBytes As ULong, totalBytes As ULong) As DriveSpace
            If totalBytes = 0UL Then Return Nothing
            Return New DriveSpace(CLng(Math.Min(freeBytes, CULng(Long.MaxValue))), CLng(Math.Min(totalBytes, CULng(Long.MaxValue))))
        End Function

        ''' <summary>空き（バイト。合計以下）。</summary>
        Public ReadOnly Property FreeBytes As Long

        ''' <summary>合計（バイト。1 以上）。</summary>
        Public ReadOnly Property TotalBytes As Long

        ''' <summary>使っている割合（0〜1。棒を塗る長さ）。</summary>
        Public ReadOnly Property UsedRatio As Double
            Get
                Return (TotalBytes - FreeBytes) / CDbl(TotalBytes)
            End Get
        End Property

        ''' <summary>空きが合計の 1 割を切っている（棒を赤にする。標準エクスプローラと同じ）。</summary>
        Public ReadOnly Property IsLow As Boolean
            Get
                ' Long のまま 10 倍すると、大きなドライブで超えうるので、Decimal で比べる（ちょうど 1 割は少なくない）
                Return CDec(FreeBytes) * 10D < CDec(TotalBytes)
            End Get
        End Property

        ''' <summary>出す文字（「空き 133 GB / 239 GB」。数は標準エクスプローラと同じく 1024 ごとの単位で 3 桁まで、下の桁は切り捨て。<see cref="SizeText"/>）。</summary>
        Public ReadOnly Property Text As String
            Get
                Return "空き " & FreeText & " / " & TotalText
            End Get
        End Property

        ''' <summary>空きの数の文字（「133 GB」。<see cref="Text"/> と同じ書き方。ドライブの一覧の空き領域の列。02 §5.7。M4-267）。</summary>
        Public ReadOnly Property FreeText As String
            Get
                Return SizeText.FormatTotal(FreeBytes)
            End Get
        End Property

        ''' <summary>合計の数の文字（「239 GB」。ドライブの一覧の合計サイズの列。02 §5.7。M4-267）。</summary>
        Public ReadOnly Property TotalText As String
            Get
                Return SizeText.FormatTotal(TotalBytes)
            End Get
        End Property

        ''' <summary>2 段目の棒の、96 DPI での最小の幅（px。02 §4.1）。</summary>
        Public Const MinBarWidth As Integer = 40

        ''' <summary>2 段目の棒の、96 DPI での最大の幅（px。02 §4.1）。</summary>
        Public Const MaxBarWidth As Integer = 140

        ''' <summary>
        ''' 2 段目の棒の幅（px。03 §4。M4-261）。room（2 段目のうち、空きの数と間を除いて棒に使える幅）に合わせ、<see cref="MinBarWidth"/>〜
        ''' <see cref="MaxBarWidth"/> を scale（DPI / 96）倍した範囲に収める（狭ければ最小のまま、数の右が切れる。02 §4.1）。
        ''' </summary>
        Public Shared Function BarWidth(room As Integer, scale As Double) As Integer
            If Not scale > 0 Then Throw New ArgumentOutOfRangeException(NameOf(scale))
            Dim smallest As Integer = CInt(Math.Round(MinBarWidth * scale))
            Dim largest As Integer = CInt(Math.Round(MaxBarWidth * scale))
            Return Math.Max(smallest, Math.Min(largest, room))
        End Function

        ''' <summary>棒の枠の内側の幅 inner のうち、使っている割合を塗る幅（px。四捨五入。inner が 0 以下なら 0）。</summary>
        Public Function FilledWidth(inner As Integer) As Integer
            If inner <= 0 Then Return 0
            Return CInt(Math.Round(inner * UsedRatio, MidpointRounding.AwayFromZero))
        End Function

        ''' <summary>空きと合計が同じなら等しい（問い合わせ直して変わらなければ、描き直さないため）。</summary>
        Public Overrides Function Equals(obj As Object) As Boolean
            Dim other As DriveSpace = TryCast(obj, DriveSpace)
            Return other IsNot Nothing AndAlso other.FreeBytes = FreeBytes AndAlso other.TotalBytes = TotalBytes
        End Function

        Public Overrides Function GetHashCode() As Integer
            Return FreeBytes.GetHashCode() Xor TotalBytes.GetHashCode()
        End Function

    End Class

End Namespace
