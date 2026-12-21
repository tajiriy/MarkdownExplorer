Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class DriveSpaceTests

    Private Const GB As Long = 1024L * 1024 * 1024
    Private Const TB As Long = GB * 1024

    ''' <summary>標準エクスプローラの「PC」と同じく、1024 ごとの単位で 3 桁まで（下の桁は切り捨て）。</summary>
    <TestMethod>
    Public Sub FormatsLikeExplorer()
        Assert.AreEqual("空き 133 GB / 239 GB", New DriveSpace(CLng(133.9 * GB), CLng(239.5 * GB)).Text)
        Assert.AreEqual("空き 1.22 TB / 1.61 TB", New DriveSpace(CLng(1.229 * TB), CLng(1.615 * TB)).Text)
        Assert.AreEqual("空き 20.1 GB / 100 GB", New DriveSpace(CLng(20.19 * GB), 100L * GB).Text)
        Assert.AreEqual("空き 0 バイト / 10.8 TB", New DriveSpace(0, CLng(10.85 * TB)).Text)
        ' 1000 以上は次の単位に上げる（02 §4.1）
        Assert.AreEqual("空き 999 GB / 0.97 TB", New DriveSpace(999L * GB, 1000L * GB).Text)
    End Sub

    ''' <summary>OS が返した値から作る。合計が 0 なら出さない（Nothing）。Long を超える値は抑える。</summary>
    <TestMethod>
    Public Sub CreatesFromQuery()
        Assert.IsNull(DriveSpace.FromQuery(0UL, 0UL))
        Assert.AreEqual(New DriveSpace(25, 100), DriveSpace.FromQuery(25UL, 100UL))
        Dim huge As DriveSpace = DriveSpace.FromQuery(ULong.MaxValue, ULong.MaxValue)
        Assert.AreEqual(Long.MaxValue, huge.TotalBytes)
        Assert.AreEqual(Long.MaxValue, huge.FreeBytes)
    End Sub

    <TestMethod>
    Public Sub ComputesUsedRatio()
        Assert.AreEqual(0.75, New DriveSpace(25, 100).UsedRatio, 0.000001)
        Assert.AreEqual(0.0, New DriveSpace(100, 100).UsedRatio, 0.000001)
        Assert.AreEqual(1.0, New DriveSpace(0, 100).UsedRatio, 0.000001)
    End Sub

    ''' <summary>空きが 1 割を切ったら少ない（ちょうど 1 割は少なくない）。大きなドライブでもあふれない。</summary>
    <TestMethod>
    Public Sub IsLowBelowTenPercent()
        Assert.IsTrue(New DriveSpace(9, 100).IsLow)
        Assert.IsTrue(New DriveSpace(0, 100).IsLow)
        Assert.IsFalse(New DriveSpace(10, 100).IsLow)
        Assert.IsFalse(New DriveSpace(50, 100).IsLow)
        Assert.IsTrue(New DriveSpace(Long.MaxValue \ 11, Long.MaxValue).IsLow)
        Assert.IsFalse(New DriveSpace(Long.MaxValue \ 9, Long.MaxValue).IsLow)
    End Sub

    ''' <summary>空きが合計を超えて返ったら（クォータなど）、合計に抑える。</summary>
    <TestMethod>
    Public Sub ClampsFreeToTotal()
        Dim space As New DriveSpace(150, 100)
        Assert.AreEqual(100L, space.FreeBytes)
        Assert.AreEqual(0.0, space.UsedRatio, 0.000001)
    End Sub

    <TestMethod>
    Public Sub RejectsInvalidSizes()
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(
            Sub()
                Dim space As New DriveSpace(0, 0)
            End Sub)
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(
            Sub()
                Dim space As New DriveSpace(-1, 100)
            End Sub)
    End Sub

    ''' <summary>棒の幅は、使える幅に合わせて 96 DPI で 40〜140px（DPI に合わせて広げる）に収める。</summary>
    <TestMethod>
    Public Sub FitsBarWidth()
        Assert.AreEqual(100, DriveSpace.BarWidth(100, 1.0))
        Assert.AreEqual(40, DriveSpace.BarWidth(10, 1.0))
        Assert.AreEqual(40, DriveSpace.BarWidth(-30, 1.0))
        Assert.AreEqual(140, DriveSpace.BarWidth(500, 1.0))
        Assert.AreEqual(100, DriveSpace.BarWidth(100, 1.5))
        Assert.AreEqual(60, DriveSpace.BarWidth(10, 1.5))
        Assert.AreEqual(210, DriveSpace.BarWidth(500, 1.5))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Sub() DriveSpace.BarWidth(100, 0))
    End Sub

    ''' <summary>棒の中は、使っている割合だけ塗る。</summary>
    <TestMethod>
    Public Sub FillsUsedPart()
        Assert.AreEqual(75, New DriveSpace(25, 100).FilledWidth(100))
        Assert.AreEqual(0, New DriveSpace(100, 100).FilledWidth(100))
        Assert.AreEqual(100, New DriveSpace(0, 100).FilledWidth(100))
        Assert.AreEqual(2, New DriveSpace(50, 100).FilledWidth(3))
        Assert.AreEqual(0, New DriveSpace(0, 100).FilledWidth(0))
    End Sub

    ''' <summary>空きと合計が同じなら等しい（問い合わせ直して変わらなければ、描き直さない）。</summary>
    <TestMethod>
    Public Sub EqualsBySizes()
        Assert.AreEqual(New DriveSpace(10, 100), New DriveSpace(10, 100))
        Assert.AreEqual(New DriveSpace(10, 100).GetHashCode(), New DriveSpace(10, 100).GetHashCode())
        Assert.AreNotEqual(New DriveSpace(11, 100), New DriveSpace(10, 100))
        Assert.AreNotEqual(New DriveSpace(10, 101), New DriveSpace(10, 100))
        Assert.IsFalse(New DriveSpace(10, 100).Equals(Nothing))
    End Sub

End Class
