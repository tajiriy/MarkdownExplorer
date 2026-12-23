Imports System.Threading

Namespace Platform

    ''' <summary>
    ''' シェル API（COM）を、UI スレッドの外の STA スレッドで呼ぶ（04 §14）。呼ぶたびにスレッドを作り、終わったら捨てる
    ''' （開く・ショートカットの解決など、利用者の操作で 1 回ずつ呼ぶもの。数の多いアイコンの取得は PerFileIconLoader が 1 本のスレッドで行う）。
    ''' </summary>
    Friend NotInheritable Class StaWorker

        Private Sub New()
        End Sub

        ''' <summary>
        ''' work を STA スレッドで呼び、結果（または例外）で終わる Task を返す。続きの処理は、このスレッドではなくスレッドプールで走らせる
        ''' （<c>RunContinuationsAsynchronously</c>。続きを終わりかけの STA スレッドで走らせると、スレッドが終わるまで続きが待たされ、COM の後始末とも絡む。B-PF-07。M4-322）。
        ''' </summary>
        Friend Shared Function RunAsync(Of T)(name As String, work As Func(Of T)) As Task(Of T)
            If work Is Nothing Then Throw New ArgumentNullException(NameOf(work))
            Dim completion As New TaskCompletionSource(Of T)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim worker As New Thread(
                Sub()
                    Try
                        completion.SetResult(work())
                    Catch ex As Exception
                        completion.SetException(ex)
                    End Try
                End Sub) With {.IsBackground = True, .Name = name}
            worker.SetApartmentState(ApartmentState.STA)
            worker.Start()
            Return completion.Task
        End Function

    End Class

End Namespace
