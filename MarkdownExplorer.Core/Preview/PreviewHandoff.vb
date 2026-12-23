Namespace Preview

    ''' <summary>
    ''' プレビューの「渡した版」と「出し終えた版」（B-EX-01。M4-324）。選んだ項目を提供者へ渡した時点では、まだ出せていない（読み込み中）。そのまま別の項目へ移って
    ''' すぐ戻すと、渡した版の結果は版が古いので捨てられる。そのとき「いま出しているものへ戻した」と見なして読み直さないと、「表示の準備をしています…」のまま止まる。
    ''' そこで、渡した版と出し終えた版を別に覚え、出し終えていなければ、出していないことにする（同じ項目へ戻したときに、また読む）。
    ''' </summary>
    Public NotInheritable Class PreviewHandoff

        Private _handedVersion As Integer
        Private _completedVersion As Integer

        ''' <summary>提供者へ渡した版（0 は、まだ渡していない）。</summary>
        Public ReadOnly Property HandedVersion As Integer
            Get
                Return _handedVersion
            End Get
        End Property

        ''' <summary>提供者へ version の版を渡した（出し終えるまでは、読み込み中）。</summary>
        Public Sub Hand(version As Integer)
            _handedVersion = version
        End Sub

        ''' <summary>
        ''' 出し終えた（知らせ・ファイル情報・文書・画像などを、ページに出した。前の表示を残すと決めたときも）。currentVersion は今の版で、渡した版が
        ''' 古くなっていたら（別の項目へ移った）何もしない。
        ''' </summary>
        Public Sub Complete(version As Integer, currentVersion As Integer)
            If version <> currentVersion OrElse version <> _handedVersion Then Return
            _completedVersion = version
        End Sub

        ''' <summary>渡したものを出し終えている（何も渡していないときも True）。False なら、渡したものは読み込み中で、版が替わると捨てられる。</summary>
        Public ReadOnly Property IsFinished As Boolean
            Get
                Return _handedVersion = 0 OrElse _completedVersion = _handedVersion
            End Get
        End Property

    End Class

End Namespace
