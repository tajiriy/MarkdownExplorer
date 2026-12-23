Namespace Search

    ''' <summary>「結果を待って開く」が取り消される操作（02 §3.1。<see cref="OpenWhenReady.Cancel"/> に渡す。どの操作で取り消すかを 1 か所で見るための分類）。</summary>
    Public Enum OpenWaitCancelReason
        ''' <summary>検索モードを切り替えた。</summary>
        ModeChanged
        ''' <summary>範囲・正規表現・フルパス照合の条件を変えた。</summary>
        ConditionChanged
        ''' <summary>検索ボックスに打ち足した（入力が変わった）。</summary>
        InputChanged
        ''' <summary>クエリを消した（空の入力で検索を走らせた）。</summary>
        QueryCleared
        ''' <summary>索引の読み込みを待つ（まだ検索できない）。</summary>
        IndexNotReady
        ''' <summary>検索が結果を出せなかった。</summary>
        SearchFailed
        ''' <summary>列見出しで並べ替えて、検索し直す。</summary>
        SortChanged
        ''' <summary>検索結果をやめて、フォルダの表示に戻る（アクティブなペイン）。</summary>
        ResultsLeft
        ''' <summary>空の検索ボックスの ↓ で候補表示にする。</summary>
        CandidatesRequested
        ''' <summary>検索ボックスの ↑・↓ で結果の選択を動かす。</summary>
        SelectionMoved
        ''' <summary>Tab で一覧へフォーカスを移す。</summary>
        FocusMovedToList
        ''' <summary>Enter を押した（前の待ちを捨てて、今の入力で数え直す）。</summary>
        EnterPressed
        ''' <summary>Esc を押した。</summary>
        EscapePressed
        ''' <summary>候補表示をやめて、フォルダの表示に戻る。</summary>
        CandidatesLeft
        ''' <summary>検索ボックスからフォーカスが離れた。</summary>
        SearchBoxLeft
        ''' <summary>検索の進みをすべて取り消した（タブ・ペインの切り替え、履歴の出し直し）。</summary>
        SearchProgressStopped
        ''' <summary>本文索引・本文検索を使えない。</summary>
        FullTextUnavailable
        ''' <summary>zip の中を読めていない、または zip のパスを索引の形にできない。</summary>
        ZipUnavailable
        ''' <summary>zip の中で、範囲つきの検索を断った（本文検索）。</summary>
        ScopedSearchRefused
    End Enum

    ''' <summary>
    ''' 検索ボックスの Enter で、今の入力の結果がまだ出ていないとき「結果が出たら、選んだ項目を開く」状態（02 §3.1。M1-87）。待ち始める（<see cref="Begin"/>）・
    ''' 結果が来て開く（<see cref="Complete"/>）・取り消す（<see cref="Cancel"/>）の移りを 1 か所に持つ。場所を開く（Ctrl+Enter）かと、待ち始めた時刻は、
    ''' 取り消しても残す（結果が来て開くときに読む）。
    ''' </summary>
    Public NotInheritable Class OpenWhenReady

        ''' <summary>結果が出たら開くために待っているか。</summary>
        Public ReadOnly Property IsWaiting As Boolean
            Get
                Return _waiting
            End Get
        End Property

        ''' <summary>待っているのが「場所を開く」（Ctrl+Enter）か（<see cref="Begin"/> で決めた最後のもの）。</summary>
        Public ReadOnly Property OpensLocation As Boolean
            Get
                Return _opensLocation
            End Get
        End Property

        ''' <summary>待ち始めた時刻（Stopwatch のタイムスタンプ）。</summary>
        Public ReadOnly Property RequestedAt As Long
            Get
                Return _requestedAt
            End Get
        End Property

        ''' <summary>最後に取り消した操作（取り消していなければ Nothing）。診断のため。</summary>
        Public ReadOnly Property LastCancelReason As OpenWaitCancelReason?
            Get
                Return _lastCancelReason
            End Get
        End Property

        ''' <summary>待ち始める。location は「場所を開く」か、requestedAt は待ち始めた時刻。</summary>
        Public Sub Begin(location As Boolean, requestedAt As Long)
            _waiting = True
            _opensLocation = location
            _requestedAt = requestedAt
        End Sub

        ''' <summary>結果が来て開く。待ちを終える（場所を開くかは、この後も <see cref="OpensLocation"/> で読める）。</summary>
        Public Sub Complete()
            _waiting = False
        End Sub

        ''' <summary>待ちを取り消す（待っていなくても呼んでよい）。</summary>
        Public Sub Cancel(reason As OpenWaitCancelReason)
            _waiting = False
            _lastCancelReason = reason
        End Sub

        Private _waiting As Boolean
        Private _opensLocation As Boolean
        Private _requestedAt As Long
        Private _lastCancelReason As OpenWaitCancelReason?

    End Class

End Namespace
