Imports System.Threading

''' <summary>条件が成り立つまで待つ（時間切れは長めに取り、成り立てばすぐ戻る）。固定の <c>Thread.Sleep</c> と経過時間の表明の代わり（T-09。M4-338）。</summary>
Friend NotInheritable Class WaitFor

    Private Sub New()
    End Sub

    ''' <summary>condition が True になるまで待つ。timeout（省略は 10 秒）までに True にならなければ False。</summary>
    Public Shared Function Until(condition As Func(Of Boolean), Optional timeout As TimeSpan = Nothing) As Boolean
        Dim limit As TimeSpan = If(timeout = TimeSpan.Zero, TimeSpan.FromSeconds(10), timeout)
        Dim stopwatch As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
        Do
            If condition() Then Return True
            If stopwatch.Elapsed >= limit Then Return False
            Thread.Sleep(10)
        Loop
    End Function

End Class
