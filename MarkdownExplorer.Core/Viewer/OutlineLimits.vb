Imports MarkdownExplorer.Core.Documents

Namespace Viewer

    ''' <summary>
    ''' ビューワの目次・ファイルパネルの TreeView に出す件数の上限と、目次を作り直すかの判定（02 §7.2。M4-328。B-VW-01）。TreeView は UI スレッドで 1 件ずつ作るので、
    ''' 見出しだけを並べた巨大な文書やファイルの多いフォルダで画面が長く止まらないよう、件数を切る。
    ''' </summary>
    Public NotInheritable Class OutlineLimits

        Private Sub New()
        End Sub

        ''' <summary>目次に出す見出しの上限（先頭からこの件数。これを超えた分は「以下は省略」の 1 行にする）。</summary>
        Public Const MaxOutlineItems As Integer = 5000

        ''' <summary>ファイルパネルの 1 フォルダに出す項目の上限（これを超えた分は「ほか n 件」の 1 行にする）。</summary>
        Public Const MaxPanelItemsPerFolder As Integer = 5000

        ''' <summary>目次の見出しのうち、先頭の limit 件を返す（limit 以下ならそのまま）。省略した件数は omitted に返す。</summary>
        Public Shared Function LimitOutline(items As IReadOnlyList(Of OutlineItem), ByRef omitted As Integer, Optional limit As Integer = MaxOutlineItems) As IReadOnlyList(Of OutlineItem)
            omitted = 0
            If items Is Nothing Then Return Nothing
            If limit < 0 Then limit = 0
            If items.Count <= limit Then Return items
            omitted = items.Count - limit
            Dim kept As New List(Of OutlineItem)(limit)
            For index As Integer = 0 To limit - 1
                kept.Add(items(index))
            Next
            Return kept
        End Function

        ''' <summary>目次を省略した行の文字（omitted は省略した件数）。</summary>
        Public Shared Function OutlineOmittedText(omitted As Integer) As String
            Return "（以下は省略: " & omitted.ToString("N0", Globalization.CultureInfo.InvariantCulture) & " 件）"
        End Function

        ''' <summary>
        ''' 2 つの目次が TreeView に出すものとして同じか（段・文字・id がすべて同じ）。同じなら作り直さない（閉じた節が開き直されない）。行は TreeView に出さないので見ない。
        ''' どちらかが Nothing なら、両方 Nothing のときだけ同じ。
        ''' </summary>
        Public Shared Function SameOutline(a As IReadOnlyList(Of OutlineItem), b As IReadOnlyList(Of OutlineItem)) As Boolean
            If a Is Nothing OrElse b Is Nothing Then Return a Is Nothing AndAlso b Is Nothing
            If a.Count <> b.Count Then Return False
            For index As Integer = 0 To a.Count - 1
                Dim x As OutlineItem = a(index)
                Dim y As OutlineItem = b(index)
                If x.Level <> y.Level OrElse Not String.Equals(x.Text, y.Text, StringComparison.Ordinal) OrElse Not String.Equals(x.Id, y.Id, StringComparison.Ordinal) Then Return False
            Next
            Return True
        End Function

        ''' <summary>ファイルパネルの 1 フォルダの項目のうち、先頭の limit 件を返す（limit 以下ならそのまま）。省略した件数は omitted に返す。</summary>
        Public Shared Function LimitPanelItems(items As IReadOnlyList(Of FilePanelItem), ByRef omitted As Integer, Optional limit As Integer = MaxPanelItemsPerFolder) As IReadOnlyList(Of FilePanelItem)
            omitted = 0
            If items Is Nothing Then Return Nothing
            If limit < 0 Then limit = 0
            If items.Count <= limit Then Return items
            omitted = items.Count - limit
            Dim kept As New List(Of FilePanelItem)(limit)
            For index As Integer = 0 To limit - 1
                kept.Add(items(index))
            Next
            Return kept
        End Function

        ''' <summary>ファイルパネルの省略した行の文字（omitted は省略した件数）。</summary>
        Public Shared Function PanelOmittedText(omitted As Integer) As String
            Return "（ほか " & omitted.ToString("N0", Globalization.CultureInfo.InvariantCulture) & " 件）"
        End Function

    End Class

End Namespace
