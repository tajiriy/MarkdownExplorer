Imports System.Collections.Concurrent

Namespace FileSystem

    ''' <summary>
    ''' フォルダに、直近にバックグラウンドで届いたか（04 §14 の右クリックメニュー。M3-28）。OS 標準の右クリックメニューは UI スレッドで作るしかないので、
    ''' 対象の親フォルダに <see cref="FreshPeriod"/> 以内に届いていなければ出さない（つながらないネットワークの場所で画面が止まらないように）。
    ''' 届いた時刻は、フォルダを読み込めたとき・場所を確かめて「ある」だったときに記録し、確かめて届かなかったときは忘れる（M4-191）。
    ''' どのスレッドから使ってもよい。
    ''' </summary>
    Public NotInheritable Class ReachabilityCache

        ''' <summary>届いたとみなす期間（04 §14 の「直近 30 秒以内」）。</summary>
        Public Shared ReadOnly FreshPeriod As TimeSpan = TimeSpan.FromSeconds(30)

        Private ReadOnly _clock As Func(Of DateTime)
        Private ReadOnly _times As New ConcurrentDictionary(Of String, DateTime)(StringComparer.OrdinalIgnoreCase)

        ''' <summary>clock は今の時刻（UTC。テストでは差し替える）。</summary>
        Public Sub New(Optional clock As Func(Of DateTime) = Nothing)
            _clock = If(clock, Function() DateTime.UtcNow)
        End Sub

        ''' <summary>folder に今届いたと記録する（絶対パスでなければ何もしない）。</summary>
        Public Sub Record(folder As String)
            Dim key As String = FolderPath.Normalize(folder)
            If key Is Nothing Then Return
            Dim now As DateTime = _clock.Invoke()
            _times(key) = now
            ' 数が増えたら捨てる（開いたフォルダの数だけ増え続けないように。B-FS-06）。古い記録は使われないので、それを先に。まだ超えているなら、
            ' 新しくても古い順に 1 割（DropCount 件）まとめて捨てる（30 秒以内に大量に記録されても、走査のたびに全件を調べ続けない）
            If _times.Count > MaxEntries Then
                Dim entries As KeyValuePair(Of String, DateTime)() = _times.ToArray()
                Dim collection As ICollection(Of KeyValuePair(Of String, DateTime)) = _times
                For Each pair As KeyValuePair(Of String, DateTime) In entries
                    If now - pair.Value > FreshPeriod Then collection.Remove(pair)
                Next
                If _times.Count > MaxEntries Then
                    For Each pair As KeyValuePair(Of String, DateTime) In _times.ToArray().OrderBy(Function(item) item.Value).Take(DropCount)
                        collection.Remove(pair)
                    Next
                End If
            End If
        End Sub

        ''' <summary>この数を超えたら、古い記録を捨てる。</summary>
        Friend Const MaxEntries As Integer = 1000

        ''' <summary>上限を超え、古い記録を捨ててもまだ超えるとき、古い順にまとめて捨てる数。</summary>
        Friend Const DropCount As Integer = 100

        ''' <summary>記録している数（テスト用）。</summary>
        Friend ReadOnly Property Count As Integer
            Get
                Return _times.Count
            End Get
        End Property

        ''' <summary>今の時刻（確かめを始めるときに取り、<see cref="Forget"/> に渡す）。</summary>
        Public Function CurrentTime() As DateTime
            Return _clock.Invoke()
        End Function

        ''' <summary>
        ''' 確かめて届かなかった・時間切れだったとき、folder の記録を忘れる（次の右クリックでは OS 標準のメニューを出さない。M4-191）。
        ''' 確かめを始めた時刻（checkStarted。<see cref="CurrentTime"/>）より後の記録は残す（確かめている間に、フォルダを読み込めて記録したなら、
        ''' 届いているので）。
        ''' </summary>
        Public Sub Forget(folder As String, checkStarted As DateTime)
            Dim key As String = FolderPath.Normalize(folder)
            If key Is Nothing Then Return
            Dim at As DateTime
            If Not _times.TryGetValue(key, at) OrElse at >= checkStarted Then Return
            ' 読んだ時刻のままのときだけ消す（その間に記録し直されたら残す）
            DirectCast(_times, ICollection(Of KeyValuePair(Of String, DateTime))).Remove(New KeyValuePair(Of String, DateTime)(key, at))
        End Sub

        ''' <summary>folder に <see cref="FreshPeriod"/> 以内に届いたか。</summary>
        Public Function IsFresh(folder As String) As Boolean
            Dim key As String = FolderPath.Normalize(folder)
            If key Is Nothing Then Return False
            Dim at As DateTime
            Return _times.TryGetValue(key, at) AndAlso _clock.Invoke() - at <= FreshPeriod
        End Function

    End Class

End Namespace
