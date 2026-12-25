Imports System.Diagnostics

Namespace FileSystem

    ''' <summary>
    ''' 読むのに時間のかかるフォルダの、途中経過の知らせ（02 §5.2。M4-384）。<see cref="FolderContents.Load"/> に渡すと、読み始めて <see cref="FirstDelay"/> を
    ''' 過ぎた後、そこまでに読めた項目を並べて知らせ、その後は <see cref="Interval"/> ごとに知らせる。時間内に読み終わるフォルダでは何も知らせない。
    ''' 知らせは、項目を読んだときに調べる（列挙が止まっている間は知らせない）。読み込み 1 回に 1 つ作る。
    ''' </summary>
    Public NotInheritable Class ListingProgress

        ''' <summary>最初に知らせるまでの時間。これより短く読み終わるフォルダは、読み終えてから一度に出す。</summary>
        Public Shared ReadOnly FirstDelay As TimeSpan = TimeSpan.FromMilliseconds(300)

        ''' <summary>続けて知らせる間隔。</summary>
        Public Shared ReadOnly Interval As TimeSpan = TimeSpan.FromSeconds(1)

        ''' <summary>間隔は、知らせる中身を作る時間の何倍より短くしないか（項目が多いとき、並べ直しで列挙が進まなくならないように）。</summary>
        Private Const CostFactor As Integer = 10

        Private ReadOnly _report As Action(Of FolderContents)
        Private ReadOnly _clock As Func(Of TimeSpan)
        Private _next As TimeSpan = FirstDelay

        ''' <param name="report">途中の中身を受け取る（列挙しているスレッドで呼ぶ）。</param>
        ''' <param name="clock">読み始めてからの時間（テスト用。Nothing なら、作ったときから測る）。</param>
        Public Sub New(report As Action(Of FolderContents), Optional clock As Func(Of TimeSpan) = Nothing)
            If report Is Nothing Then Throw New ArgumentNullException(NameOf(report))
            _report = report
            If clock Is Nothing Then
                Dim watch As Stopwatch = Stopwatch.StartNew()
                clock = Function() watch.Elapsed
            End If
            _clock = clock
        End Sub

        ''' <summary>知らせる時間になっていれば、entries の写しを名前の順に並べて知らせる（entries は変えない）。</summary>
        Friend Sub Offer(path As String, entries As List(Of FileEntry))
            Dim started As TimeSpan = _clock()
            If started < _next Then Return
            Dim snapshot As New List(Of FileEntry)(entries)
            snapshot.Sort(FolderSort.CreateComparison(SortColumn.Name, False))
            _report(New FolderContents(path, snapshot))
            Dim finished As TimeSpan = _clock()
            Dim cost As TimeSpan = TimeSpan.FromTicks((finished - started).Ticks * CostFactor)
            _next = finished + If(cost > Interval, cost, Interval)
        End Sub

    End Class

End Namespace
