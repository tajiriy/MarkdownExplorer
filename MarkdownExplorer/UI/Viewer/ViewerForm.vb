''' <summary>
''' ビューワウィンドウ（02 §7、03 §2。M2-38）。ツールバー（戻る・進む・パス・編集・場所を開く・配色・パネル）、ファイルパネル、本文（WebView2）、
''' 目次パネル、ステータスバー（文字コード・大きさ・更新日時・自動リロード）。配置と表示文字列はデザイナにあり、ここには表示のロジックだけを書く
''' （本文の表示は M2-39、目次は M2-41、ファイルパネルは M2-43、自動リロードは M2-44）。
''' </summary>
Public Class ViewerForm

    ''' <summary>ファイルパネルと目次パネルの幅（96 DPI での値。DPI が変わったときに合わせ直す）。</summary>
    Private _logicalFilePanelWidth As Integer
    Private _logicalTocWidth As Integer

    ''' <summary>分割の位置を DPI に合わせている途中（その間の位置の変化は、利用者の変更として覚えない）。</summary>
    Private _applyingDpiLayout As Boolean

    ''' <summary>DPI の合わせを始めたか（Load の後）。</summary>
    Private _layoutReady As Boolean

    Private Sub ViewerForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        ' デザイナの分割の位置は 96 DPI での値。フォームの自動拡大（AutoScaleMode.Dpi）はこれを広げないので、ここで合わせる（ExplorerForm と同じ。04 §1）
        _logicalFilePanelWidth = MainSplit.SplitterDistance
        _logicalTocWidth = ContentSplit.Panel2.Width
        _layoutReady = True
        ApplyDpiLayout()
    End Sub

    ''' <summary>DPI が変わった（拡大率の違うモニターへ移った）。WinForms がフォームを拡大した後で、分割の位置を合わせる。</summary>
    Private Sub ViewerForm_DpiChanged(sender As Object, e As DpiChangedEventArgs) Handles MyBase.DpiChanged
        If Not _layoutReady Then Return
        _applyingDpiLayout = True
        BeginInvoke(New MethodInvoker(AddressOf ApplyDpiLayout))
    End Sub

    ''' <summary>分割の位置を、今の DPI に合わせる。</summary>
    Private Sub ApplyDpiLayout()
        _applyingDpiLayout = True
        Try
            SetSplitterDistance(MainSplit, ToDevice(_logicalFilePanelWidth))
            SetSplitterDistance(ContentSplit, ContentSplit.Width - ContentSplit.SplitterWidth - ToDevice(_logicalTocWidth))
        Finally
            _applyingDpiLayout = False
        End Try
    End Sub

    ''' <summary>分割の位置を、両側の最小の幅に収めて設定する（収まらないほど狭ければ変えない）。</summary>
    Private Shared Sub SetSplitterDistance(split As SplitContainer, distance As Integer)
        Dim maximum As Integer = split.Width - split.SplitterWidth - split.Panel2MinSize
        If maximum < split.Panel1MinSize Then Return
        split.SplitterDistance = Math.Max(split.Panel1MinSize, Math.Min(distance, maximum))
    End Sub

    Private Function ToDevice(logical As Integer) As Integer
        Return CInt(Math.Round(logical * DeviceDpi / 96.0))
    End Function

    Private Function ToLogical(device As Integer) As Integer
        Return CInt(Math.Round(device * 96.0 / DeviceDpi))
    End Function

    ' 利用者が分割の位置を変えたら、96 DPI での値として覚える（DPI が変わったときと、M2-51 で保存するときに使う）
    Private Sub MainSplit_SplitterMoved(sender As Object, e As SplitterEventArgs) Handles MainSplit.SplitterMoved
        If _applyingDpiLayout OrElse Not _layoutReady Then Return
        _logicalFilePanelWidth = ToLogical(MainSplit.SplitterDistance)
    End Sub

    Private Sub ContentSplit_SplitterMoved(sender As Object, e As SplitterEventArgs) Handles ContentSplit.SplitterMoved
        If _applyingDpiLayout OrElse Not _layoutReady Then Return
        _logicalTocWidth = ToLogical(ContentSplit.Panel2.Width)
    End Sub

End Class
