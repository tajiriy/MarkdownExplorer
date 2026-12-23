''' <summary>
''' リンク切れのピンの付け替え先を選ぶ画面（02 §4.2、M1-95）。候補（索引にある同じ名前の場所。近い順）を並べ、選んだものを返す。
''' 配置と表示文字列はデザイナにあり、ここには候補の表示と選んだ結果だけを書く。
''' </summary>
Public Class RelinkPinForm

    ''' <summary>デザイナで開くため（候補は <see cref="ShowCandidates"/> で渡す）。</summary>
    Public Sub New()
        InitializeComponent()
        ' 画面のフォント（02 §10、M4-12。配置が固定の画面なので、配置もフォントの比で広げる）
        UiFonts.Apply(Me, scaleLayout:=True)
        ' アプリのアイコン（03 §4、M4-15）
        Icon = AppIcons.Application
    End Sub


    ''' <summary>窓が最初から拡大率の違うモニターにあれば、DPI の変化の知らせを自分で送って、WinForms に拡大させる（M4-371）。</summary>
    Private Sub RelinkPinForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        DpiHandles.SyncToMonitor(Me, keepBounds:=False)
    End Sub

    ''' <summary>pinPath のピンの付け替え先の候補 candidates（近い順）を出す。</summary>
    Friend Sub New(pinPath As String, candidates As IEnumerable(Of String))
        Me.New()
        ShowCandidates(pinPath, candidates)
    End Sub

    ''' <summary>元の場所（長いパスは「…」で省き、全体はヒントに出す）と、付け替え先の候補を出し、最初の候補を選ぶ。</summary>
    Private Sub ShowCandidates(pinPath As String, candidates As IEnumerable(Of String))
        OriginalPathLabel.Text = "元の場所: " & pinPath
        PathToolTip.SetToolTip(OriginalPathLabel, pinPath)
        CandidateList.Items.AddRange(candidates.Cast(Of Object)().ToArray())
        If CandidateList.Items.Count > 0 Then CandidateList.SelectedIndex = 0
        RelinkButton.Enabled = CandidateList.Items.Count > 0
    End Sub

    ''' <summary>選んだ付け替え先（選んでいなければ Nothing）。</summary>
    Friend ReadOnly Property SelectedPath As String
        Get
            Return TryCast(CandidateList.SelectedItem, String)
        End Get
    End Property

    Private Sub CandidateList_SelectedIndexChanged(sender As Object, e As EventArgs) Handles CandidateList.SelectedIndexChanged
        RelinkButton.Enabled = CandidateList.SelectedItem IsNot Nothing
    End Sub

    ''' <summary>候補のダブルクリックで、その場所に付け替える（候補のない空白では何もしない）。</summary>
    Private Sub CandidateList_MouseDoubleClick(sender As Object, e As MouseEventArgs) Handles CandidateList.MouseDoubleClick
        If CandidateList.IndexFromPoint(e.Location) < 0 OrElse CandidateList.SelectedItem Is Nothing Then Return
        DialogResult = DialogResult.OK
        Close()
    End Sub

End Class
