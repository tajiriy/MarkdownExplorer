Namespace FileSystem

    ''' <summary><see cref="ILinkProbe.Probe"/> の結果の種類。</summary>
    Public Enum LinkProbeKind
        ''' <summary>リンクではない（ふつうのファイル・フォルダ、OneDrive などのクラウドの再解析ポイントを含む）。</summary>
        Plain
        ''' <summary>シンボリックリンクかジャンクション（<see cref="LinkProbeResult.Target"/> が指す先）。</summary>
        Link
        ''' <summary>調べられなかった（ない・アクセス拒否・切断など）。</summary>
        Unavailable
    End Enum

    ''' <summary>パスの要素 1 つを調べた結果（リンクの先は開かずに、リンクそのものから読んだもの）。</summary>
    Public NotInheritable Class LinkProbeResult

        Public Shared ReadOnly Plain As New LinkProbeResult(LinkProbeKind.Plain, Nothing, False)
        Public Shared ReadOnly Unavailable As New LinkProbeResult(LinkProbeKind.Unavailable, Nothing, False)

        Private Sub New(kind As LinkProbeKind, target As String, isRelative As Boolean)
            Me.Kind = kind
            Me.Target = target
            Me.IsRelative = isRelative
        End Sub

        ''' <summary>リンクの結果を作る。target は指す先（<c>\??\</c> は除いた形。UNC は <c>\\server\share\…</c>）、isRelative は相対のシンボリックリンクか（リンクのあるフォルダからの相対）。</summary>
        Public Shared Function ToLink(target As String, isRelative As Boolean) As LinkProbeResult
            Return New LinkProbeResult(LinkProbeKind.Link, target, isRelative)
        End Function

        Public ReadOnly Property Kind As LinkProbeKind

        ''' <summary>リンクの指す先（<see cref="LinkProbeKind.Link"/> のときだけ）。</summary>
        Public ReadOnly Property Target As String

        ''' <summary>相対のシンボリックリンクか。</summary>
        Public ReadOnly Property IsRelative As Boolean

    End Class

    ''' <summary>
    ''' パスの要素 1 つが、どこを指すリンクかを調べる（04 §7.1。M4-288）。<b>リンクそのものを開いて</b>調べ、リンクの先は開かない
    ''' （先がほかの共有だと、開くだけで SMB の接続が出て、資格情報が相手へ送られるため）。中身は読まない。実装は本体の Platform にあり、テストでは偽の実装を使う。
    ''' </summary>
    Public Interface ILinkProbe

        ''' <summary>path（通常のパス）の最後の要素を調べる。例外は投げない。</summary>
        Function Probe(path As String) As LinkProbeResult

    End Interface

End Namespace
