Imports System.Drawing

Namespace Settings

    ''' <summary>
    ''' ウィンドウの位置と大きさ（M1-25）。最大化する前の位置と大きさ（画面の物理ピクセル）と、最大化していたかを持つ。
    ''' </summary>
    Public NotInheritable Class WindowPlacement

        Public Property Left As Integer
        Public Property Top As Integer
        Public Property Width As Integer
        Public Property Height As Integer
        Public Property Maximized As Boolean

        ''' <summary>復元に使う最小の大きさ（これより小さいものは壊れた値とみなす）。</summary>
        Public Const MinimumWidth As Integer = 200
        Public Const MinimumHeight As Integer = 150

        ''' <summary>タイトルバーとみなす、上端からの高さ。この帯がどこかの画面に十分に見えていれば、ウィンドウを掴んで動かせる。</summary>
        Private Const TitleBarHeight As Integer = 30
        ''' <summary>タイトルバーのうち、画面に見えていてほしい幅。</summary>
        Private Const VisibleTitleWidth As Integer = 100

        Public Function ToRectangle() As Rectangle
            Return New Rectangle(Left, Top, Width, Height)
        End Function

        Public Shared Function FromRectangle(bounds As Rectangle, maximized As Boolean) As WindowPlacement
            Return New WindowPlacement() With {.Left = bounds.Left, .Top = bounds.Top, .Width = bounds.Width, .Height = bounds.Height, .Maximized = maximized}
        End Function

        ''' <summary>
        ''' この位置で復元してよいか。大きさが小さすぎず、タイトルバーがどれかの画面の作業領域に十分に見えている
        ''' （モニターを外した・解像度を変えたあとで、画面の外に出てしまわないように）。
        ''' </summary>
        Public Function IsUsable(workingAreas As IEnumerable(Of Rectangle)) As Boolean
            If workingAreas Is Nothing Then Throw New ArgumentNullException(NameOf(workingAreas))
            If Width < MinimumWidth OrElse Height < MinimumHeight Then Return False
            Dim titleBar As New Rectangle(Left, Top, Width, TitleBarHeight)
            For Each area As Rectangle In workingAreas
                Dim visible As Rectangle = Rectangle.Intersect(titleBar, area)
                If visible.Width >= Math.Min(VisibleTitleWidth, Width) AndAlso visible.Height >= TitleBarHeight \ 2 Then Return True
            Next
            Return False
        End Function

    End Class

End Namespace
