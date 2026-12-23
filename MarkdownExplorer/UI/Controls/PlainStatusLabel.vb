''' <summary>
''' パス・ファイル名の「&amp;」をそのまま出すステータスバーのラベル（B-EX-13。M4-326）。ToolStrip の項目はアンパサンドをアクセスキーの印として扱い、消して次の文字に
''' 下線を引く。<see cref="PlainText"/> に入れた文字を、描画に渡る <c>Text</c> では 2 つにして（<see cref="ToolStripText.Escape"/>）、そのまま出す。
''' 描画・幅の測定は <c>Text</c> を読むので、<c>Text</c> は描画に渡る値のままにし、元の文字は <see cref="PlainText"/> で読み書きする。
''' </summary>
Public Class PlainStatusLabel
    Inherits System.Windows.Forms.ToolStripStatusLabel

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
