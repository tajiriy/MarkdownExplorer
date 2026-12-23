Namespace FileSystem

    ''' <summary>エクスプローラのウィンドウで、ほかの操作を始めさせない旗の種類（<see cref="OperationFlags"/>。M4-360d）。</summary>
    Public Enum OperationKind
        ''' <summary>入る先に届くかなどを確かめている間（確かめている間も、ほかのファイル操作を始めない）。名前の変更の前の確かめも含む。</summary>
        Checking
        ''' <summary>OS のファイル操作（コピー・移動・削除・名前の変更など）をしている間。</summary>
        Transfer
        ''' <summary>ショートカットを作っている・作るウィザードを出している間。</summary>
        Shortcut
        ''' <summary>zip の処理（圧縮・展開・書き直しなど）をしている間。</summary>
        Zip
    End Enum

    ''' <summary>
    ''' 操作の種類ごとの「やっている」旗と、「何かの操作中か」の問い（M4-360d）。それまでは、エクスプローラのウィンドウが 1 つの Boolean
    ''' （<c>_fileOperationRunning</c>）を、ファイル操作・確かめ・ショートカット・zip の処理が 6 か所以上から読み書きしていた。種類ごとに分けたので、
    ''' ある操作の終わりが、別の操作の旗を下ろさない。各種類の旗は入れ子を数えない（Begin を 2 回しても Finish 1 回で下りる。今までの Boolean と同じ）。
    ''' UI スレッドだけから使う（排他はしない）。
    ''' </summary>
    Public NotInheritable Class OperationFlags

        Private ReadOnly _active As New HashSet(Of OperationKind)()

        ''' <summary>kind の旗を立てる。</summary>
        Public Sub Begin(kind As OperationKind)
            _active.Add(kind)
        End Sub

        ''' <summary>kind の旗を下ろす（立っていなくてもよい）。</summary>
        Public Sub Finish(kind As OperationKind)
            _active.Remove(kind)
        End Sub

        ''' <summary>kind の旗を、value のとおりに立てる・下ろす。</summary>
        Public Sub SetActive(kind As OperationKind, value As Boolean)
            If value Then Begin(kind) Else Finish(kind)
        End Sub

        ''' <summary>kind の操作をしているか。</summary>
        Public Function IsActive(kind As OperationKind) As Boolean
            Return _active.Contains(kind)
        End Function

        ''' <summary>何かの操作をしているか（どの種類でも。次の操作を始めない判断に使う）。</summary>
        Public ReadOnly Property AnyActive As Boolean
            Get
                Return _active.Count > 0
            End Get
        End Property

    End Class

End Namespace
