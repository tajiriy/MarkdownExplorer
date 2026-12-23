Imports System.Threading
Imports MarkdownExplorer.Core.Index

Namespace Search

    ''' <summary>
    ''' 除外の語（02 §3.4、M1-69）: 中の照合の結果を否定する（中の照合が一致しなければ、部分一致の質で満たす）。下ごしらえは中の照合のものをそのまま使う。
    ''' </summary>
    Friend NotInheritable Class NegatedTermMatcher
        Inherits TermMatcher

        Private ReadOnly _inner As TermMatcher

        Public Sub New(inner As TermMatcher)
            If inner Is Nothing Then Throw New ArgumentNullException(NameOf(inner))
            _inner = inner
        End Sub

        Public Overrides Sub Prepare(index As NameIndex, cancellationToken As CancellationToken)
            _inner.Prepare(index, cancellationToken)
        End Sub

        Public Overrides Function Match(entry As EntryCursor) As MatchQuality
            Return If(_inner.Match(entry) = MatchQuality.None, MatchQuality.Substring, MatchQuality.None)
        End Function

    End Class

End Namespace
