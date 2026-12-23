''' <summary>
''' ほかのスレッドから、コントロールの UI スレッドへ処理を渡す。
''' </summary>
Friend NotInheritable Class UiPost

    Private Sub New()
    End Sub

    ''' <summary>
    ''' <paramref name="owner"/> の UI スレッドで <paramref name="action"/> を走らせる（<c>BeginInvoke</c>）。ハンドルがない・破棄済み・閉じる途中でハンドルが
    ''' なくなったときは、処理を捨てる（例外にしない）。<paramref name="owner"/> が Nothing のときも何もしない。
    ''' </summary>
    Friend Shared Sub Post(owner As Control, action As Action)
        If owner Is Nothing Then Return
        Try
            If owner.IsHandleCreated AndAlso Not owner.IsDisposed Then owner.BeginInvoke(action)
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ObjectDisposedException
            ' 閉じる途中でハンドルがなくなった
        End Try
    End Sub

End Class