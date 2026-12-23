''' <summary>
''' リンク先のダイアログ（02 §7.7 の「リンクを設定する」、03 §2.3。M4-231）。リンクにする文字と、リンク先の 1 行の入力欄を出す。リンクを編集のときは、
''' 題を「リンクを編集」にし、空にして OK を押すと外すことを添える。配置と表示文字列はデザイナにあり、ここには状態に合わせた表示と結果だけを書く。
''' </summary>
Public Class LinkForm

    Private Const EditTitle As String = "リンクを編集"
    Private Const TextPrefix As String = "リンクにする文字: "

    ''' <summary>デザイナで開くため（表示は <see cref="Prepare"/> で決める）。</summary>
    Public Sub New()
        InitializeComponent()
        ' 画面のフォント（02 §10、M4-12。配置が固定の画面なので、配置もフォントの比で広げる）
        UiFonts.Apply(Me, scaleLayout:=True)
        ' アプリのアイコン（03 §4、M4-15）
        Icon = AppIcons.Application
    End Sub

    ''' <summary>窓を最初から拡大率の違うモニターに作ったときの手当て（子のハンドルを作る前に、システムの DPI のモニターへ置く。M4-371）。</summary>
    Private Sub LinkForm_HandleCreated(sender As Object, e As EventArgs) Handles MyBase.HandleCreated
        DpiHandles.MoveToSystemDpiMonitor(Me)
    End Sub

    ''' <summary>隠した部品（開いていないページ・タブなど）にも、DPI の変化の知らせが届くように、ハンドルを作っておく（M4-371）。</summary>
    Private Sub LinkForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        DpiHandles.EnsureCreated(Me)
    End Sub

    ''' <summary>editing ならリンクを編集（今のリンク先を入れ、空にすると外すと添える）。text はリンクにする文字、url は入力欄の初めの値。</summary>
    Friend Sub Prepare(editing As Boolean, text As String, url As String)
        If editing Then Me.Text = EditTitle
        RemoveHintLabel.Visible = editing
        LinkTextLabel.Text = TextPrefix & If(text, "")
        UrlTextBox.Text = If(url, "")
    End Sub

    ''' <summary>入れたリンク先（前後の空白・改行は、書くときに Core が除く）。</summary>
    Friend ReadOnly Property Url As String
        Get
            Return UrlTextBox.Text
        End Get
    End Property

    ''' <summary>開いたら、入力欄の文字をすべて選ぶ（03 §2.3）。</summary>
    Private Sub LinkForm_Shown(sender As Object, e As EventArgs) Handles Me.Shown
        UrlTextBox.Focus()
        UrlTextBox.SelectAll()
    End Sub

End Class
