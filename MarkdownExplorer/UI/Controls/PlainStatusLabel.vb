''' <summary>
''' <c>Text</c> に入れた文字を、そのまま出すステータスバーのラベル（B-EX-13。M4-326）。ToolStrip の項目はアンパサンドをアクセスキーの印として扱い、パス・ファイル名の
''' 「&amp;」を消して次の文字に下線を引くので、中で 2 つにして渡す（<see cref="ToolStripText.Escape"/>）。呼び出しごとに置き換えなくてよい。
''' </summary>
Public Class PlainStatusLabel
    Inherits System.Windows.Forms.ToolStripStatusLabel

    Private _plainText As String = ""

    ''' <summary>出す文字（アンパサンドも、そのまま出る）。</summary>
    Public Overrides Property Text As String
        Get
            Return _plainText
        End Get
        Set(value As String)
            _plainText = If(value, "")
            MyBase.Text = ToolStripText.Escape(_plainText)
        End Set
    End Property

End Class
