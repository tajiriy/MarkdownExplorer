''' <summary>
''' パス・ファイル名の「&amp;」をそのまま出すツールバーのラベル（B-EX-13。M4-366）。<see cref="PlainStatusLabel"/> と同じ作りで、ステータスバーでないラベル
''' （ビューワのツールバーのパス）に使う。<see cref="PlainText"/> に入れた文字を、描画に渡る <c>Text</c> では 2 つにして（<see cref="ToolStripText.Escape"/>）、そのまま出す。
''' </summary>
Public Class PlainToolStripLabel
    Inherits System.Windows.Forms.ToolStripLabel

    ''' <summary>出す文字（アンパサンドも、そのまま出る。読むと元の文字）。Nothing は空の文字。</summary>
    Public Property PlainText As String
        Get
            Return MyBase.Text.Replace("&&", "&")
        End Get
        Set(value As String)
            MyBase.Text = ToolStripText.Escape(value)
        End Set
    End Property

End Class
