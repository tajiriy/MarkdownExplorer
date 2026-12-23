Imports System.Diagnostics
Imports MarkdownExplorer.Core.Index

''' <summary>
''' 性能テストの共通の部品。Core が最適化してビルドされているか（Release）の判定と、何回か測った中央値（1 回だけの測定の揺れで判定しない。T-08。M4-338b）。
''' 基準値（時間・メモリの目標）はテストごとに持ち、ここでは緩めない。
''' </summary>
Friend NotInheritable Class PerformanceSupport

    Private Sub New()
    End Sub

    ''' <summary>Core が最適化してビルドされているか（Release）。Debug では目標を 5 倍までしか見ない。</summary>
    Public Shared Function IsOptimized() As Boolean
        Return Not GetType(NameIndex).Assembly.GetCustomAttributes(GetType(DebuggableAttribute), False).
            OfType(Of DebuggableAttribute)().Any(Function(attribute) attribute.IsJITOptimizerDisabled)
    End Function

    ''' <summary>action を runs 回（既定 5 回）走らせて、かかった時間（ミリ秒）の中央値を返す。最初の 1 回の暖機は呼び出し側で済ませる。</summary>
    Public Shared Function MedianMilliseconds(action As Action, Optional runs As Integer = 5) As Double
        Dim times As New List(Of Double)()
        For i As Integer = 1 To runs
            Dim watch As Stopwatch = Stopwatch.StartNew()
            action()
            watch.Stop()
            times.Add(watch.Elapsed.TotalMilliseconds)
        Next
        times.Sort()
        Return times(times.Count \ 2)
    End Function

End Class
