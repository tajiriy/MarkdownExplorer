Imports MarkdownExplorer.Core.Notices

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
            _tag = StatusNoticeTag.None
        End Set
    End Property

    ''' <summary>今出している知らせの札（持ち主）。<see cref="PlainText"/>・<c>Text</c> に入れたときは持ち主なし。</summary>
    Private _tag As StatusNoticeTag = StatusNoticeTag.None

    ''' <summary>
    ''' <c>Text</c> へ直に入れたときも、持ち主なしにする（描画に渡る値を入れる口。前の知らせの持ち主が、別の文に残らないように）。
    ''' <see cref="PlainText"/> は基底の <c>Text</c> へ入れるので、ここは通らない。
    ''' </summary>
    Public Overrides Property Text As String
        Get
            Return MyBase.Text
        End Get
        Set(value As String)
            MyBase.Text = value
            _tag = StatusNoticeTag.None
        End Set
    End Property

    ''' <summary>今出している知らせの札（持ち主の見分け用。持ち主を覚えておいて、あとで <see cref="Restore"/> で戻すときに使う）。</summary>
    Public ReadOnly Property NoticeTag As StatusNoticeTag
        Get
            Return _tag
        End Get
    End Property

    ''' <summary>text を、owner の知らせとして出す。返す札は、この回の知らせを見分けるのに使える（<see cref="IsSame"/>・<see cref="ClearIfSame"/>）。</summary>
    Public Function ShowOwned(text As String, owner As StatusNoticeOwner) As StatusNoticeTag
        PlainText = text
        _tag = StatusNoticeTag.Create(owner)
        Return _tag
    End Function

    ''' <summary>前に覚えた知らせ（文と札）を、そのまま出し直す（ドラッグの添え書きを外して戻すとき）。</summary>
    Public Sub Restore(text As String, tag As StatusNoticeTag)
        PlainText = text
        _tag = If(tag, StatusNoticeTag.None)
    End Sub

    ''' <summary>今の知らせの持ち主が owner か（出した回は問わない）。</summary>
    Public Function IsOwnedBy(owner As StatusNoticeOwner) As Boolean
        Return _tag.IsOwnedBy(owner)
    End Function

    ''' <summary>今の知らせが、tag の回に出したものか。</summary>
    Public Function IsSame(tag As StatusNoticeTag) As Boolean
        Return _tag.IsSame(tag)
    End Function

    ''' <summary>今の知らせの持ち主が owner なら消す（ほかの知らせなら残す）。</summary>
    Public Sub ClearIfOwnedBy(owner As StatusNoticeOwner)
        If _tag.IsOwnedBy(owner) Then PlainText = ""
    End Sub

    ''' <summary>今の知らせが tag の回に出したものなら消す（ほかの知らせなら残す）。</summary>
    Public Sub ClearIfSame(tag As StatusNoticeTag)
        If _tag.IsSame(tag) Then PlainText = ""
    End Sub

End Class
