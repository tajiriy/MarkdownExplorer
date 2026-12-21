Namespace FileSystem

    ''' <summary>
    ''' ドライブ・共有の空き（サイドバーのドライブの 2 段目。02 §4.1。M4-260）。その利用者が使える空きと合計（クォータがあれば、その分）から、使っている割合・
    ''' 空きが少ないか（1 割を切ったら、標準エクスプローラと同じく棒を赤にする）・出す文字（「空き 133 GB / 239 GB」）を決める。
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
        ''' OS が返した空き（その利用者が使える分）と合計から作る。合計が 0（中身のない・大きさを返さない場所）なら Nothing（2 段目を出さない。02 §4.1）。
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
                Return "空き " & SizeText.FormatTotal(FreeBytes) & " / " & SizeText.FormatTotal(TotalBytes)
            End Get
        End Property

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
