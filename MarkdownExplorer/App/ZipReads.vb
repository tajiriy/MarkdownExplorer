Imports System.Threading
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.FileSystem

''' <summary>
''' zip の中の読み込み（プレビュー・ビューワ。02 §5.6。04 §15。M4-108・M4-108a）を、zip の共有の待ち合わせ（<see cref="AppServices.ZipLocks"/>）を取ってから、
''' 場所ごとの関所で行う。待ち合わせは関所の前に取って関所の中の作業に渡す（<see cref="ZipLockHandoff"/>。07 §1 の 353）。
''' </summary>
Friend NotInheritable Class ZipReads

    Private Sub New()
    End Sub

    ''' <summary>
    ''' zipPath の共有の待ち合わせを取り（書き直しの最中なら、待つ前に waiting を呼ぶ）、run（関所に作業を渡す呼び方。RunAsync・RunLongAsync とその
    ''' 取り消し）で work を走らせる。work が始まったら、待ち合わせは work が終わるまで持つ（呼び出し側が時間切れで先に戻っても）。work が始まる前に
    ''' 呼び出し側が戻ったら、work は読まずに <see cref="OperationCanceledException"/> で終わる。UI スレッドで呼ぶ。
    ''' </summary>
    Friend Shared Async Function RunLockedAsync(Of T)(zipPath As String, work As Func(Of T), run As Func(Of Func(Of T), Task(Of GateResult(Of T))),
                                                     cancellation As CancellationToken, Optional waiting As Action = Nothing) As Task(Of GateResult(Of T))
        If work Is Nothing Then Throw New ArgumentNullException(NameOf(work))
        If run Is Nothing Then Throw New ArgumentNullException(NameOf(run))
        If waiting IsNot Nothing AndAlso AppServices.ZipLocks.IsWriting(zipPath) Then waiting()
        Dim handoff As New ZipLockHandoff(Await AppServices.ZipLocks.EnterReadAsync(zipPath, cancellation))
        Try
            Dim claimed As Func(Of T) =
                Function()
                    ' 呼び出し側がもう待っていない（取り消し・時間切れの後に順番が来た）なら読まない
                    If Not handoff.TryClaim() Then Throw New OperationCanceledException(cancellation)
                    Try
                        Return work()
                    Finally
                        handoff.Release()
                    End Try
                End Function
            Return Await run(claimed)
        Finally
            handoff.Abandon()
        End Try
    End Function

End Class
