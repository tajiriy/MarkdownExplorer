Namespace FileSystem

    ''' <summary>変更の監視の知らせで読み直そうとしたときの扱い（<see cref="RefreshPolicy.ForWatcher"/>）。</summary>
    Public Enum WatcherRefreshAction
        ''' <summary>読み直さない（知らせは捨てる）。</summary>
        Skip
        ''' <summary>今は読み直さず、検索結果をやめてフォルダ表示に戻ったときに読み直す。</summary>
        AfterResults
        ''' <summary>読み直しの最中に知らせが届いた。取りこぼさないよう、印を立て直して、少し後でもう一度見る。</summary>
        Again
        ''' <summary>今、読み直す。</summary>
        Load
    End Enum

    ''' <summary>
    ''' フォルダの読み直し（変更の監視・ファイル操作の後など）を、いつ始めるか・始めないかの規則（B-EX-03・B-EX-06。M4-325）。
    ''' </summary>
    Public NotInheritable Class RefreshPolicy

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 変更の監視の知らせでペインを読み直すときの扱い。検索結果を出している間は、フォルダ表示に戻ったときに読み直す。読み込み中なら、利用者の移動は
        ''' 取り消さない（移動した先は新しく読まれる）。読み直しの最中なら、その間に来た変更を取りこぼさないよう、終えてからもう一度（Again）。
        ''' </summary>
        Public Shared Function ForWatcher(showingResults As Boolean, loading As Boolean, loadIsRefresh As Boolean, hasFolder As Boolean) As WatcherRefreshAction
            If showingResults Then Return WatcherRefreshAction.AfterResults
            If loading Then Return If(loadIsRefresh, WatcherRefreshAction.Again, WatcherRefreshAction.Skip)
            If Not hasFolder Then Return WatcherRefreshAction.Skip
            Return WatcherRefreshAction.Load
        End Function

        ''' <summary>
        ''' 読み直し（<paramref name="isRefresh"/>）を始めてよいか。利用者の移動の読み込み中（<paramref name="userLoadInProgress"/>）に、読み直しがその移動を取り消して
        ''' はいけない。force は F5 など、利用者が読み直しを求めたとき（いつでも始める）。
        ''' </summary>
        Public Shared Function MayStart(isRefresh As Boolean, force As Boolean, userLoadInProgress As Boolean) As Boolean
            If Not isRefresh OrElse force Then Return True
            Return Not userLoadInProgress
        End Function

    End Class

End Namespace
