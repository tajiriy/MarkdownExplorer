Imports MarkdownExplorer.Core.Logging

Namespace Platform

    ''' <summary>
    ''' <c>Platform</c> の処理（シェル・COM・レジストリなど）が記録を出す口（M4-357d）。下の層の <c>Platform</c> が上の層の <c>AppServices</c> を
    ''' 参照しないよう、<c>AppServices</c> がログを用意したところで <see cref="Current"/> に入れる。入れる前は、何も書かない。
    ''' </summary>
    Friend NotInheritable Class PlatformLog

        Private Sub New()
        End Sub

        Private Shared _current As ILog

        ''' <summary>記録の出し先。入れる前（起動の途中で失敗した場合など）は、何も書かないログを返す。</summary>
        Friend Shared Property Current As ILog
            Get
                Dim log As ILog = _current
                If log Is Nothing Then Return NullLog.Instance
                Return log
            End Get
            Set(value As ILog)
                _current = value
            End Set
        End Property

    End Class

End Namespace
