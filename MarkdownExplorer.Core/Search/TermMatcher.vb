Imports System.Threading
Imports MarkdownExplorer.Core.Index

Namespace Search

    ''' <summary>
    ''' 語 1 つの照合（04 §5）。<see cref="Prepare"/> の後は状態を変えないので、走査は複数のスレッドから同時に行ってよい。
    ''' </summary>
    Friend MustInherit Class TermMatcher

        ''' <summary>
        ''' 走査の前の下ごしらえ（既定では何もしない）。走査と同じ読み取りのロックの中で、走査と同じ索引に対して呼ぶ（下ごしらえで作る表は、
        ''' そのときの項目の数と番号で作るので、ロックを放して書き込みが入った後には使えない）。
        ''' </summary>
        Public Overridable Sub Prepare(index As NameIndex, cancellationToken As CancellationToken)
        End Sub

        ''' <summary>カーソルの項目が語を満たせば、その一致の質。満たさなければ <see cref="MatchQuality.None"/>。</summary>
        Public MustOverride Function Match(entry As EntryCursor) As MatchQuality

        ''' <summary>あいまい一致を試せる語か（既定では試せない）。</summary>
        Public Overridable ReadOnly Property CanMatchFuzzy As Boolean
            Get
                Return False
            End Get
        End Property

        ''' <summary>カーソルの項目の名前に、語があいまい一致すれば True を返し、score にスコアを入れる（<see cref="CanMatchFuzzy"/> のときだけ呼ぶ）。</summary>
        Public Overridable Function MatchFuzzy(entry As EntryCursor, ByRef score As Integer) As Boolean
            score = 0
            Return False
        End Function

        ''' <summary>検索用の名前などに区切り文字 \ があるか（全角の ／ などが正規化でなる）。</summary>
        Protected Shared Function ContainsSeparator(chars As Char(), start As Integer, length As Integer) As Boolean
            For i As Integer = start To start + length - 1
                If chars(i) = "\"c Then Return True
            Next
            Return False
        End Function

    End Class

End Namespace
