Namespace Startup

    ''' <summary>起動の引数（<see cref="LaunchRequest"/>）を受けて、ホストがすること（<see cref="LaunchPlanner.Decide"/> の出力）。</summary>
    Public Enum LaunchAction
        ''' <summary>何も開かない（2 つ目の起動の診断用のコマンド。記録だけ）。</summary>
        None
        ''' <summary>Markdown をビューワで開く。</summary>
        OpenDocument
        ''' <summary>フォルダか、Markdown でないファイルをエクスプローラで開く。</summary>
        OpenLocation
        ''' <summary>開けないパス。記録して知らせる（必要なら起動時のフォルダのエクスプローラも開く）。</summary>
        Reject
        ''' <summary>開くものの指定がない。使い回せるエクスプローラがあれば前に出し、なければ起動時のフォルダのエクスプローラを開く。</summary>
        ShowExplorer
    End Enum

    ''' <summary>起動の引数に対する、ホストの段取り。</summary>
    Public NotInheritable Class LaunchPlan
        Public Sub New(action As LaunchAction, logIgnored As String, openStartupExplorer As Boolean, reuseExplorer As Boolean)
            Me.Action = action
            Me.LogIgnored = logIgnored
            Me.OpenStartupExplorer = openStartupExplorer
            Me.ReuseExplorer = reuseExplorer
        End Sub

        Public ReadOnly Property Action As LaunchAction

        ''' <summary>情報として記録する、使わなかった引数の文（なければ <c>Nothing</c>）。</summary>
        Public ReadOnly Property LogIgnored As String

        ''' <summary><see cref="LaunchAction.Reject"/> のとき、知らせる前に、起動時のフォルダのエクスプローラを開くか（見えるウィンドウが 1 つもなくならないように）。</summary>
        Public ReadOnly Property OpenStartupExplorer As Boolean

        ''' <summary><see cref="LaunchAction.ShowExplorer"/> のとき、使い回せるエクスプローラを探すか（<c>--new-window</c> なら探さず、新しく開く）。</summary>
        Public ReadOnly Property ReuseExplorer As Boolean
    End Class

    ''' <summary>
    ''' 起動の引数と今のウィンドウの数から、ホストがすることを決める（02 §1・§9。M2-55・M2-56。M4-357b）。<c>HostForm</c> の振り分けの判断を、
    ''' 画面から切り離した表にしたもの（ウィンドウは開かない）。
    ''' </summary>
    Public NotInheritable Class LaunchPlanner

        Private Sub New()
        End Sub

        ''' <summary>
        ''' request に対して何をするか。firstLaunch は最初の起動の引数か（2 つ目の起動なら False）、windowCount は今のウィンドウの数、
        ''' launchesInProgress は開く前に確かめている途中の引数の数。
        ''' </summary>
        Public Shared Function Decide(request As LaunchRequest, firstLaunch As Boolean, windowCount As Integer, launchesInProgress As Integer) As LaunchPlan
            Dim logIgnored As String = Nothing
            If request.IgnoredArguments.Count > 0 Then
                logIgnored = If(request.IsDiagnostics, "診断用のコマンドは、起動中のアプリでは使わない: ", "起動の引数のうち使わなかったもの: ") &
                             String.Join(" ", request.IgnoredArguments)
            End If
            ' 2 つ目の起動の診断用のコマンドは、記録だけにする（ウィンドウを開かず、前にも出さない。M2-56）
            If request.IsDiagnostics AndAlso Not firstLaunch Then Return New LaunchPlan(LaunchAction.None, logIgnored, False, False)
            Select Case request.Kind
                Case LaunchTargetKind.Markdown
                    Return New LaunchPlan(LaunchAction.OpenDocument, logIgnored, False, False)
                Case LaunchTargetKind.Location
                    Return New LaunchPlan(LaunchAction.OpenLocation, logIgnored, False, False)
                Case LaunchTargetKind.Rejected
                    Return New LaunchPlan(LaunchAction.Reject, logIgnored, NeedsWindow(firstLaunch, windowCount, launchesInProgress), False)
                Case Else
                    Return New LaunchPlan(LaunchAction.ShowExplorer, logIgnored, False, Not request.NewWindow)
            End Select
        End Function

        ''' <summary>開くものがないとき・開けないときに、代わりに起動時のフォルダのエクスプローラを開くか。</summary>
        Public Shared Function NeedsWindow(firstLaunch As Boolean, windowCount As Integer, launchesInProgress As Integer) As Boolean
            Return firstLaunch OrElse (windowCount = 0 AndAlso launchesInProgress = 0)
        End Function

        ''' <summary>2 つ目の起動の要求を、最初の起動の引数の処理が終わるまで待たせるか。</summary>
        Public Shared Function ShouldQueue(started As Boolean) As Boolean
            Return Not started
        End Function

        ''' <summary>起動の引数を開き終えて、ホストを終えるか（見えるウィンドウがなく、確かめている途中のものもない）。</summary>
        Public Shared Function ShouldCloseHost(closing As Boolean, disposed As Boolean, started As Boolean, windowCount As Integer, launchesInProgress As Integer) As Boolean
            If closing OrElse disposed OrElse Not started Then Return False
            Return windowCount = 0 AndAlso launchesInProgress = 0
        End Function

    End Class

End Namespace
