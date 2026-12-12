Imports MarkdownExplorer.Core.Settings

Namespace Tabs

    ''' <summary>ペインの並べ方（<see cref="PaneLayout"/>）の数・向き・名前と、ペインの位置の計算（02 §5.1。M4-170）。</summary>
    Public NotInheritable Class PaneLayouts

        Private Sub New()
        End Sub

        ''' <summary>並べられるペインの数の上限（デザイナで作っておく一覧の数）。</summary>
        Public Const MaxPanes As Integer = 3

        ''' <summary>メニューに出す順の、すべての並べ方。</summary>
        Public Shared ReadOnly Property All As IReadOnlyList(Of PaneLayout) =
            New PaneLayout() {PaneLayout.One, PaneLayout.TwoSideBySide, PaneLayout.TwoStacked, PaneLayout.ThreeSideBySide, PaneLayout.ThreeStacked}

        ''' <summary>並べ方のペインの数（知らない値は 1）。</summary>
        Public Shared Function PaneCount(layout As PaneLayout) As Integer
            Select Case layout
                Case PaneLayout.TwoSideBySide, PaneLayout.TwoStacked
                    Return 2
                Case PaneLayout.ThreeSideBySide, PaneLayout.ThreeStacked
                    Return 3
                Case Else
                    Return 1
            End Select
        End Function

        ''' <summary>上下に並べるか（False なら左右。1 つのときは False）。</summary>
        Public Shared Function IsStacked(layout As PaneLayout) As Boolean
            Return layout = PaneLayout.TwoStacked OrElse layout = PaneLayout.ThreeStacked
        End Function

        ''' <summary>名前（設定に書く形）から並べ方を読む。大文字小文字と前後の空白は区別せず、空・知らない名前は 1 つ。</summary>
        Public Shared Function Parse(name As String) As PaneLayout
            If String.IsNullOrWhiteSpace(name) Then Return PaneLayout.One
            For Each candidate As PaneLayout In All
                If String.Equals(candidate.ToString(), name.Trim(), StringComparison.OrdinalIgnoreCase) Then Return candidate
            Next
            Return PaneLayout.One
        End Function

        ''' <summary>入れ替える相手の位置（アクティブなペインの次。最後のペインなら最初。02 §5.1）。ペインが 1 つ以下・位置が範囲の外なら -1。</summary>
        Public Shared Function SwapPartner(count As Integer, active As Integer) As Integer
            If count < 2 OrElse active < 0 OrElse active >= count Then Return -1
            Return (active + 1) Mod count
        End Function

        ''' <summary>ペインの数を替えた後のアクティブなペインの位置（減らして閉じたなら、残った最後のペイン。02 §5.1）。</summary>
        Public Shared Function ActiveAfterResize(active As Integer, newCount As Integer) As Integer
            If newCount < 1 Then Throw New ArgumentOutOfRangeException(NameOf(newCount))
            If active < 0 Then Return 0
            Return Math.Min(active, newCount - 1)
        End Function

    End Class

End Namespace
