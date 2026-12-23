Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.FileSystem

''' <summary>
''' zip の処理の進み具合の窓（03 §1.4。02 §5.6。M4-105）。持ち主のエクスプローラウィンドウの中央に、モードレスで出す。処理の名前・今の項目・進み（バイト数。
''' 数え終える前は動き続ける形）を出す。[キャンセル]・Esc・閉じるボタンは <see cref="CancelRequested"/> を起こすだけで、閉じるのは持ち主
''' （<see cref="CloseByOwner"/>。書きかけを消し終えてから）。配置と表示文字列はデザイナにある。
''' </summary>
Public Class ZipProgressForm

    ''' <summary>[キャンセル]・Esc・閉じるボタンが押された（1 回だけ起こす）。</summary>
    Friend Event CancelRequested As EventHandler

    ''' <summary>持ち主が閉じている（閉じるのを止めない）。</summary>
    Private _closingByOwner As Boolean

    ''' <summary>キャンセルを受けた（ボタンを押せなくし、「キャンセルしています…」を出している）。</summary>
    Private _canceling As Boolean

    ''' <summary>zip を置き換えている（取り消せないので、ボタンを押せなくしている。02 §5.6）。</summary>
    Private _replacing As Boolean

    ''' <summary>今の項目の名前（ラベルの幅に合わせて略す前のもの）。</summary>
    Private _itemName As String = ""

    ''' <summary>デザイナで開くため。</summary>
    Public Sub New()
        InitializeComponent()
        ' 画面のフォント（02 §10、M4-12。配置が固定の画面なので、配置もフォントの比で広げる）
        UiFonts.Apply(Me, scaleLayout:=True)
        ' アプリのアイコン（03 §4、M4-15）
        Icon = AppIcons.Application
    End Sub

    ''' <summary>窓を最初から拡大率の違うモニターに作ったときの手当て（子のハンドルを作る前に、システムの DPI のモニターへ置く。M4-371）。</summary>
    Private Sub ZipProgressForm_HandleCreated(sender As Object, e As EventArgs) Handles MyBase.HandleCreated
        DpiHandles.MoveToSystemDpiMonitor(Me)
    End Sub

    ''' <summary>operation は 1 行目に出す処理の名前（「zip を作っています（docs.zip）」など）。</summary>
    Friend Sub New(operation As String)
        Me.New()
        OperationLabel.Text = operation
    End Sub

    ''' <summary>進み具合を出す（全体が -1 なら、数えている間として動き続ける形にする）。</summary>
    Friend Sub ReportProgress(progress As ZipProgress)
        If IsDisposed OrElse progress Is Nothing Then Return
        _itemName = If(progress.ItemName, "").Replace("/"c, "\"c)
        ItemLabel.Text = ShortenMiddle(_itemName)
        If progress.TotalBytes < 0 Then
            ZipProgressBar.Style = ProgressBarStyle.Marquee
            SizeLabel.Text = SizeText.FormatTotal(Math.Max(0L, progress.DoneBytes)) & " を数えました"
            Return
        End If
        Dim done As Long = Math.Max(0L, Math.Min(progress.DoneBytes, progress.TotalBytes))
        Dim ratio As Double = If(progress.TotalBytes = 0, 1.0, done / CDbl(progress.TotalBytes))
        ZipProgressBar.Style = ProgressBarStyle.Continuous
        ZipProgressBar.Value = CInt(Math.Round(ratio * ZipProgressBar.Maximum))
        SizeLabel.Text = SizeText.FormatTotal(done) & " / " & SizeText.FormatTotal(progress.TotalBytes) & "（" &
                         CInt(Math.Floor(ratio * 100)).ToString(Globalization.CultureInfo.InvariantCulture) & "%）"
    End Sub

    ''' <summary>キャンセルを受けた表示にする（「キャンセルしています…」。ボタンを押せなくする）。持ち主が取り消したとき（ウィンドウを閉じるなど）にも呼ぶ。</summary>
    Friend Sub ShowCanceling()
        If IsDisposed OrElse _replacing Then Return
        _canceling = True
        CancelZipButton.Enabled = False
        OperationLabel.Text = "キャンセルしています…"
    End Sub

    ''' <summary>zip の中の変更で、置き換えを始めた表示にする（「zip を置き換えています…」。取り消せないので、ボタンを押せなくする。02 §5.6）。</summary>
    Friend Sub ShowReplacing()
        If IsDisposed Then Return
        _replacing = True
        CancelZipButton.Enabled = False
        OperationLabel.Text = "zip を置き換えています…"
    End Sub

    ''' <summary>持ち主が閉じる（処理を終えた・片付け終えた）。</summary>
    Friend Sub CloseByOwner()
        If IsDisposed Then Return
        _closingByOwner = True
        Close()
    End Sub

    ''' <summary>持ち主の中央に出す（自動の拡大の後の大きさで決める。画面の外に出さない）。</summary>
    Private Sub ZipProgressForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        ' 隠した部品（開いていないページ・タブなど）にも、DPI の変化の知らせが届くように、ハンドルを作っておく（M4-371）
        DpiHandles.EnsureCreated(Me)
        If Owner Is Nothing Then Return
        Dim area As Rectangle = If(Owner.WindowState = FormWindowState.Normal, Owner.Bounds, Owner.RestoreBounds)
        If Owner.WindowState = FormWindowState.Maximized Then area = Screen.FromControl(Owner).WorkingArea
        Dim screenArea As Rectangle = Screen.FromRectangle(area).WorkingArea
        Dim x As Integer = area.Left + (area.Width - Width) \ 2
        Dim y As Integer = area.Top + (area.Height - Height) \ 2
        x = Math.Max(screenArea.Left, Math.Min(x, screenArea.Right - Width))
        y = Math.Max(screenArea.Top, Math.Min(y, screenArea.Bottom - Height))
        Location = New Point(x, y)
    End Sub

    Private Sub CancelZipButton_Click(sender As Object, e As EventArgs) Handles CancelZipButton.Click
        RequestCancel()
    End Sub

    ''' <summary>閉じるボタン・Alt+F4 は、閉じずにキャンセルにする（閉じるのは持ち主。持ち主が閉じるとき〔FormOwnerClosing〕は、持ち主が決める）。</summary>
    Private Sub ZipProgressForm_FormClosing(sender As Object, e As FormClosingEventArgs) Handles MyBase.FormClosing
        If _closingByOwner OrElse e.CloseReason <> CloseReason.UserClosing Then Return
        e.Cancel = True
        RequestCancel()
    End Sub

    Private Sub RequestCancel()
        If _canceling OrElse _replacing Then Return
        ShowCanceling()
        RaiseEvent CancelRequested(Me, EventArgs.Empty)
    End Sub

    ''' <summary>大きさが変わったら（DPI の変更など）、今の項目を略し直す。</summary>
    Private Sub ItemLabel_SizeChanged(sender As Object, e As EventArgs) Handles ItemLabel.SizeChanged
        ItemLabel.Text = ShortenMiddle(_itemName)
    End Sub

    ''' <summary>text がラベルに入らなければ、途中を「…」にして入るだけ残す（名前のある後ろを多めに残す）。</summary>
    Private Function ShortenMiddle(text As String) As String
        Dim width As Integer = ItemLabel.ClientSize.Width
        If text.Length = 0 OrElse width <= 0 OrElse Fits(text, width) Then Return text
        ' 残す文字の数を二分探索で決める
        Dim low As Integer = 0
        Dim high As Integer = text.Length - 1
        Do While low < high
            Dim middle As Integer = (low + high + 1) \ 2
            If Fits(Elide(text, middle), width) Then
                low = middle
            Else
                high = middle - 1
            End If
        Loop
        Return Elide(text, low)
    End Function

    ''' <summary>text の先頭と末尾を合わせて keep 文字残し、間を「…」にする（先頭 1/3、末尾 2/3）。</summary>
    Private Shared Function Elide(text As String, keep As Integer) As String
        Dim head As Integer = keep \ 3
        Dim tail As Integer = keep - head
        Return text.Substring(0, head) & "…" & text.Substring(text.Length - tail)
    End Function

    Private Function Fits(text As String, width As Integer) As Boolean
        Return TextRenderer.MeasureText(text, ItemLabel.Font, New Size(Integer.MaxValue, Integer.MaxValue), TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine).Width <= width
    End Function

End Class
