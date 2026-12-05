Namespace QuickAccess

    ''' <summary>
    ''' 起動している間の、よく使う・最近使ったの並び（<see cref="StableOrder"/> をそれぞれ 1 つ。02 §4.3・§4.4、04 §11、M4-07）。アプリで 1 つ持ち、
    ''' サイドバー・候補表示・クイックオープンで共有する。
    ''' </summary>
    Public NotInheritable Class QuickAccessOrders

        ''' <summary>よく使うの並び。</summary>
        Public ReadOnly Property Frequent As New StableOrder()

        ''' <summary>最近使ったの並び。</summary>
        Public ReadOnly Property Recent As New StableOrder()

        ''' <summary>両方を捨てる（履歴の消去・クイックアクセスの設定の適用。次に出すときに、今の順で並べ直す）。</summary>
        Public Sub Reset()
            Frequent.Reset()
            Recent.Reset()
        End Sub

    End Class

End Namespace
