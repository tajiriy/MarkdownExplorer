Imports System.Threading

Namespace Preview

    ''' <summary>
    ''' エクスプローラのプレビューの「版と状態」の持ち主（RF-04。M4-351）。今どの項目を出しているか、読み込みの版（選択が変わったら進め、古い読み込みの結果を
    ''' 捨てるための番号）、渡した版と出し終えた版（B-EX-01。<see cref="PreviewHandoff"/>）、読み直しの印、Markdown の変換の取り消しの元などを、1 か所に持つ。
    ''' フォームの 3 つの部分クラスに散らばっていたフィールドを集めたもので、規則（どの操作で何が変わるか）は動かさない。UI スレッドだけで使う（ロックしない）。
    ''' </summary>
    Public NotInheritable Class PreviewState

        Private _version As Integer
        Private _showSerial As Integer
        Private _loadingVersion As Integer
        Private _autoReloadVersion As Integer
        Private ReadOnly _handoff As New PreviewHandoff()
        Private _convertCancel As CancellationTokenSource

        ''' <summary>プレビューに出している（読み込み中・待ち中を含む）もの（M2-29）。</summary>
        Public Property Target As PreviewTarget = PreviewTarget.None

        ''' <summary>
        ''' 実際に出したもの（待ちを抜けて、提供者へ渡したもの）。待つ間に元の項目へ戻したときに、読み直さないために使う。読めなかった知らせを出したときは
        ''' Nothing（出せていないので、また読む）。
        ''' </summary>
        Public Property ShownTarget As PreviewTarget = PreviewTarget.None

        ''' <summary>
        ''' 今の文書を一時的な理由（時間切れ・ロック・アクセス拒否・切断など）で読めなかった。同じ項目を選んだままでも、次の選択の通知（一覧の読み直し・F5）で
        ''' 読み直す。
        ''' </summary>
        Public Property Retry As Boolean

        ''' <summary>プレビューの読み込みの番号（選択が変わったら進める。古い読み込みの結果は出さない）。</summary>
        Public ReadOnly Property Version As Integer
            Get
                Return _version
            End Get
        End Property

        ''' <summary>新しい読み込みを始めるため、版を 1 つ進める（前の読み込みの結果は、版が古くなって捨てられる）。進めた後の版を返す。</summary>
        Public Function Advance() As Integer
            _version += 1
            Return _version
        End Function

        ''' <summary>version は今の版か（古い読み込みの結果を捨てるかの判断）。</summary>
        Public Function IsCurrent(version As Integer) As Boolean
            Return version = _version
        End Function

        ''' <summary>
        ''' 選択が替わって、target を出すことにした（待ちの前）。読み直しの印を下ろし、渡したものを出し終えていなければ「出していない」ことにして
        ''' （待つ間に元の項目へ戻しても読み直す。B-EX-01）、版を進める。進めた後の版を返す。呼び出し側は、続けて前の取り出し・変換を取り消す。
        ''' </summary>
        Public Function BeginSelection(target As PreviewTarget) As Integer
            Retry = False
            Me.Target = target
            If Not _handoff.IsFinished Then ShownTarget = Nothing
            Return Advance()
        End Function

        ' ---- 渡した版と出し終えた版 ----

        ''' <summary>提供者へ target の version の版を渡した（出し終えるまでは、読み込み中）。出したものとして覚える。</summary>
        Public Sub Hand(target As PreviewTarget, version As Integer)
            ShownTarget = target
            _handoff.Hand(version)
        End Sub

        ''' <summary>version の版のプレビューを出し終えた（知らせ・ファイル情報・文書・画像を出した、前の表示を残すと決めた）。古い版なら何もしない。</summary>
        Public Sub Complete(version As Integer)
            _handoff.Complete(version, _version)
        End Sub

        ''' <summary>渡したものを出し終えている（何も渡していないときも True）。</summary>
        Public ReadOnly Property IsHandoffFinished As Boolean
            Get
                Return _handoff.IsFinished
            End Get
        End Property

        ' ---- ファイル情報・知らせを出した回数 ----

        ''' <summary>ファイル情報・知らせを出した回数（待ってから出すファイル情報が、待つ間に同じ版で後から出したものを上書きしないように。M4-134）。</summary>
        Public ReadOnly Property ShowSerial As Integer
            Get
                Return _showSerial
            End Get
        End Property

        ''' <summary>ファイル情報・知らせを出す（出し始める）。回数を 1 つ進める。</summary>
        Public Sub NextShowSerial()
            _showSerial += 1
        End Sub

        ' ---- 読み込み中・自動リロード ----

        ''' <summary>Markdown・テキストの version の版の読み込みを始めた。</summary>
        Public Sub BeginLoading(version As Integer)
            _loadingVersion = version
        End Sub

        ''' <summary>version の版の読み込みを終えた（別の版が始めていれば、そちらの印を消さない）。</summary>
        Public Sub EndLoading(version As Integer)
            If _loadingVersion = version Then _loadingVersion = 0
        End Sub

        ''' <summary>Markdown・テキストを読み込んでいる（その間は自動リロードを待たせる）。</summary>
        Public ReadOnly Property IsLoading As Boolean
            Get
                Return _loadingVersion <> 0
            End Get
        End Property

        ''' <summary>今の版を、自動リロードで始めた読み込みとして覚える（その読み込みで読めなかったら、前の表示を残す）。</summary>
        Public Sub MarkAutoReload()
            _autoReloadVersion = _version
        End Sub

        ''' <summary>version は、自動リロードで始めた読み込みの版か。</summary>
        Public Function IsAutoReload(version As Integer) As Boolean
            Return version = _autoReloadVersion
        End Function

        ' ---- Markdown の変換の取り消し ----

        ''' <summary>前の変換を取り消し、新しい変換の取り消しの印を返す。</summary>
        Public Function BeginConversion() As CancellationToken
            CancelConversion()
            Dim cancel As New CancellationTokenSource()
            _convertCancel = cancel
            Return cancel.Token
        End Function

        ''' <summary>変換を取り消す（選択が替わった・隠した・閉じた）。</summary>
        Public Sub CancelConversion()
            Dim cancel As CancellationTokenSource = _convertCancel
            _convertCancel = Nothing
            ' 裏の変換が印を使い続けうるので、Dispose はしない（時計を持たないので放っておいてよい）
            If cancel IsNot Nothing Then cancel.Cancel()
        End Sub

    End Class

End Namespace
