Namespace QuickAccess

    ''' <summary>フォルダへ移った操作の種類（利用として数えるかを決める。02 §4.3、M1-91）。</summary>
    Public Enum NavigationSource
        ''' <summary>数えない移動（戻る／進む／上へ、パンくず、起動時のフォルダ、Ctrl+N、読み直し、開けなかったときの代わりのフォルダなど）。</summary>
        None
        ''' <summary>検索結果・候補表示から（開く・場所を開く・新しいウィンドウで開く）。</summary>
        SearchResult
        ''' <summary>サイドバーのピンから（M1-92）。</summary>
        Pin
        ''' <summary>サイドバーの「よく使う」から（M1-96）。</summary>
        Frequent
        ''' <summary>サイドバーの「最近使った」から（M1-96a）。</summary>
        Recent
        ''' <summary>アドレスバーへの入力から。</summary>
        AddressBar
        ''' <summary>一覧からフォルダを開く（フォルダを指すショートカット、新しいウィンドウで開くも）。</summary>
        List
        ''' <summary>サイドバーの「ドライブ／ネットワーク」から（一覧と同じく、たどる途中のことが多い）。</summary>
        Drive
    End Enum

    ''' <summary>利用として数える時機（02 §4.3）。</summary>
    Public Enum UsageTiming
        ''' <summary>数えない。</summary>
        Never
        ''' <summary>移ったらすぐ数える。</summary>
        Immediately
        ''' <summary>別のフォルダへ移るまでに <see cref="UsagePolicy.DwellTime"/> 以上表示していたら数える（通り道のフォルダを数えない）。</summary>
        AfterDwell
    End Enum

    ''' <summary>
    ''' 利用（「よく使う」「最近使った」）として何を・いつ・どの表記で記録するかの決まり（02 §4.3・§4.4、07 §1 #71・#81、M1-91）。
    ''' ファイルを開いたときは、どこから開いても数える（呼び出し側がすぐ記録する）。フォルダへの移動は <see cref="TimingOf"/> で決める。
    ''' </summary>
    Public NotInheritable Class UsagePolicy

        Private Sub New()
        End Sub

        ''' <summary>一覧などからたどったフォルダを数えるまでに、表示している時間（02 §4.3 の 3 秒）。</summary>
        Public Shared ReadOnly DwellTime As TimeSpan = TimeSpan.FromSeconds(3)

        ''' <summary>source からフォルダへ移ったとき、利用として数える時機。</summary>
        Public Shared Function TimingOf(source As NavigationSource) As UsageTiming
            Select Case source
                Case NavigationSource.SearchResult, NavigationSource.Pin, NavigationSource.Frequent, NavigationSource.Recent, NavigationSource.AddressBar
                    Return UsageTiming.Immediately
                Case NavigationSource.List, NavigationSource.Drive
                    Return UsageTiming.AfterDwell
                Case Else
                    Return UsageTiming.Never
            End Select
        End Function

        ''' <summary>
        ''' 利用を記録するパスの表記を決める（07 §1 #71）。割り当てたドライブ（<c>Z:\</c>）とその共有（<c>\\server\share</c>）の両方の表記で使う場所を
        ''' 同じ場所として数えるため、path が索引のルートの中になく、ほかの表記（alternatives）のどれかがルートの中にあれば、その表記にそろえる
        ''' （検索の並びと別名は、索引の表記で引くため）。どれもルートの中になければ、共有（UNC）の表記があればそれに、なければ path のまま
        ''' （同じ場所を 2 行に分けない）。isInsideRoot・alternatives が Nothing なら path のまま。
        ''' alternatives はネットワークを引くことがあるので、UI スレッドからは呼ばない。
        ''' </summary>
        Public Shared Function ResolvePath(path As String, alternatives As Func(Of String, IEnumerable(Of String)), isInsideRoot As Func(Of String, Boolean)) As String
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            If alternatives Is Nothing OrElse isInsideRoot Is Nothing OrElse isInsideRoot(path) Then Return path
            Dim others As List(Of String) = alternatives(path).Where(Function(alternative) Not String.IsNullOrEmpty(alternative)).ToList()
            For Each alternative As String In others
                If isInsideRoot(alternative) Then Return alternative
            Next
            ' どの表記もルートの中になければ、共有（UNC）の表記にそろえる（ドライブの文字は割り当て直しで変わりうるため。07 §1 #83）
            If Not path.StartsWith("\\", StringComparison.Ordinal) Then
                Dim unc As String = others.FirstOrDefault(Function(alternative) alternative.StartsWith("\\", StringComparison.Ordinal))
                If unc IsNot Nothing Then Return unc
            End If
            Return path
        End Function

    End Class

End Namespace
