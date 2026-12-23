Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Search

' エクスプローラウィンドウの、選んでいる項目の名前のクリックで名前の変更を始める処理（02 §5.4、03 §4、07 §1 の 343。M4-103）。一覧の標準の動き
' （LabelEdit を常に有効にしたときのクリックの待ち）は使わず、ボタンを押した時点（一覧が選択を変える前）に始めてよいクリックかを決め、ボタンを離して
' からダブルクリックの間隔だけ待って、F2 と同じ BeginRename を呼ぶ。XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    Private Const WM_SETFOCUS As Integer = &H7
    Private Const WM_KILLFOCUS As Integer = &H8
    Private Const WM_MOUSEACTIVATE As Integer = &H21
    Private Const WM_KEYDOWN As Integer = &H100
    Private Const WM_SYSKEYDOWN As Integer = &H104
    Private Const WM_LBUTTONDOWN As Integer = &H201
    Private Const WM_LBUTTONUP As Integer = &H202
    Private Const WM_LBUTTONDBLCLK As Integer = &H203
    Private Const WM_RBUTTONDOWN As Integer = &H204
    Private Const WM_MBUTTONDOWN As Integer = &H207
    Private Const WM_MOUSEWHEEL As Integer = &H20A
    Private Const WM_XBUTTONDOWN As Integer = &H20B
    Private Const WM_MOUSEHWHEEL As Integer = &H20E
    Private Const MK_SHIFT As Integer = &H4
    Private Const MK_CONTROL As Integer = &H8

    ''' <summary>名前のクリックで、名前の変更を待っている項目（ボタンを押した時点で決めた）。</summary>
    Private NotInheritable Class ClickRenameCandidate

        Friend Sub New(index As Integer, path As String, contents As Object)
            Me.Index = index
            Me.Path = path
            Me.Contents = contents
        End Sub

        ''' <summary>一覧の行の番号。</summary>
        Friend ReadOnly Property Index As Integer

        ''' <summary>項目のパス。</summary>
        Friend ReadOnly Property Path As String

        ''' <summary>押したときの一覧の中身（フォルダの中身か検索結果の行。替わったら始めない）。</summary>
        Friend ReadOnly Property Contents As Object

    End Class

    ''' <summary>名前のクリックで、名前の変更を待っている項目（待っていなければ Nothing）。</summary>
    Private _clickRename As ClickRenameCandidate

    ''' <summary>一覧の窓プロシージャに差し込んで、名前のクリックの判定に要るメッセージを見る（メッセージはそのまま一覧へ渡す）。</summary>
    Private NotInheritable Class ListClickRenameHook
        Inherits NativeWindow

        Private ReadOnly _owner As ExplorerForm

        ''' <summary>ウィンドウを前に出すクリック（ウィンドウがアクティブでないときの WM_MOUSEACTIVATE の後の押下）。</summary>
        Private _activating As Boolean

        ''' <summary>フックした一覧のペイン（M4-171）。</summary>
        Private ReadOnly _pane As ExplorerPane

        Public Sub New(owner As ExplorerForm, pane As ExplorerPane)
            _owner = owner
            _pane = pane
            AssignHandle(pane.List.Handle)
        End Sub

        Protected Overrides Sub WndProc(ByRef m As Message)
            Select Case m.Msg
                Case WM_MOUSEACTIVATE
                    ' 子ウィンドウのクリックのたびに届く。ウィンドウがまだアクティブでなければ、ほかのウィンドウから一覧をクリックして前に出した（WinForms
                    ' は、この後の押下の前に一覧へフォーカスを戻すので、押下の時点のフォーカスでは見分けられない）
                    _activating = Form.ActiveForm IsNot _owner
                Case WM_LBUTTONDOWN
                    Dim activating As Boolean = _activating
                    _activating = False
                    ' 押したペインを、一覧が処理する前にアクティブにする（選択の変化・ドラッグの開始・名前のクリックを、そのペインで扱う。02 §5.1。M4-173）。
                    ' 替えられなかった（名前を変えている）なら、名前のクリックは待たない
                    If _owner.ActivatePane(_pane) Then
                        _owner.ClickRenamePressing(m, activating)
                    Else
                        _owner.CancelClickRename()
                    End If
                    ' 一覧がクリックを処理する（選択を変える・ドラッグを始める。ドラッグの判定の間は、ボタンを離すまで戻らないことがある）
                    MyBase.WndProc(m)
                    _owner.ClickRenamePressed()
                    Return
                Case WM_LBUTTONUP
                    MyBase.WndProc(m)
                    _owner.ClickRenamePressed()
                    Return
                Case WM_LBUTTONDBLCLK, WM_RBUTTONDOWN, WM_MBUTTONDOWN, WM_XBUTTONDOWN
                    _activating = False
                    _owner.CancelClickRename()
                    _owner.ActivatePane(_pane)
                Case WM_SETFOCUS
                    ' Tab などで一覧にフォーカスが入った（選択の変化ではアクティブにしない。M4-173）
                    _owner.ActivatePane(_pane)
                Case WM_MOUSEWHEEL, WM_MOUSEHWHEEL, WM_KEYDOWN, WM_SYSKEYDOWN, WM_KILLFOCUS
                    _activating = False
                    _owner.CancelClickRename()
            End Select
            MyBase.WndProc(m)
        End Sub

    End Class

    Private Sub HookListClickRename(sender As Object, e As EventArgs) Handles ItemList1.HandleCreated, ItemList2.HandleCreated, ItemList3.HandleCreated
        Dim pane As ExplorerPane = PaneOf(sender)
        pane.ClickRenameHook = New ListClickRenameHook(Me, pane)
    End Sub

    ''' <summary>名前のクリックでの名前の変更をやめる（待っていなければ何もしない）。</summary>
    Private Sub CancelClickRename()
        _clickRename = Nothing
        ClickRenameTimer.Stop()
    End Sub

    ''' <summary>
    ''' 一覧の左ボタンの押下（一覧が処理する前）。次をすべて満たせば、その項目を待つ印を付ける: ウィンドウを前に出したクリックでない・一覧にフォーカスが
    ''' あった・修飾キーなし・候補表示でない・ファイル操作と名前の変更をしていない・項目を 1 つだけ選んでいて、押した項目がそれで、フォーカスもその項目に
    ''' ある・名前の列の名前の文字の上・名前を変えられる項目。
    ''' </summary>
    Private Sub ClickRenamePressing(ByRef m As Message, activating As Boolean)
        CancelClickRename()
        If IsDisposed OrElse activating OrElse Not ActivePane.List.Focused Then Return
        If (m.WParam.ToInt64() And (MK_SHIFT Or MK_CONTROL)) <> 0 OrElse (ModifierKeys And Keys.Alt) = Keys.Alt Then Return
        If ActivePane.ShowingCandidates OrElse FileOperationBusy() OrElse IsRenaming() OrElse ActivePane.List.SelectedIndices.Count <> 1 Then Return
        Dim value As Long = m.LParam.ToInt64()
        Dim point As New Point(SignedWord(value And &HFFFFL), SignedWord((value >> 16) And &HFFFFL))
        Dim hit As ListViewHitTestInfo = ActivePane.List.HitTest(point)
        If hit.Item Is Nothing Then Return
        Dim index As Integer = hit.Item.Index
        Dim focused As ListViewItem = ActivePane.List.FocusedItem
        If ActivePane.List.SelectedIndices(0) <> index OrElse focused Is Nothing OrElse focused.Index <> index Then Return
        Dim isFolder As Boolean
        Dim path As String = RenameCandidateAt(ActivePane, index, isFolder)
        If path Is Nothing OrElse Not NameTextBounds(index).Contains(point) Then Return
        _clickRename = New ClickRenameCandidate(index, path, ListContentsIdentity())
    End Sub

    ''' <summary>
    ''' 一覧が左ボタンの押下・離したことを処理した後。待つ印があり、ボタンを離していれば、ダブルクリックの間隔だけ待ち始める（ドラッグを始めていたら、
    ''' 印はもう外れている）。
    ''' </summary>
    Private Sub ClickRenamePressed()
        If _clickRename Is Nothing OrElse ClickRenameTimer.Enabled OrElse (Control.MouseButtons And MouseButtons.Left) = MouseButtons.Left Then Return
        ClickRenameTimer.Interval = Math.Max(1, SystemInformation.DoubleClickTime)
        ClickRenameTimer.Start()
    End Sub

    ''' <summary>
    ''' 待ち終えた。待つ間に一覧の中身・選択・フォーカスが替わっていなければ、F2 と同じ確かめ（ファイル操作・名前の変更の間は始めない、など）を通して、
    ''' 名前の編集を始める。
    ''' </summary>
    Private Sub ClickRenameTimer_Tick(sender As Object, e As EventArgs) Handles ClickRenameTimer.Tick
        ClickRenameTimer.Stop()
        Dim candidate As ClickRenameCandidate = _clickRename
        _clickRename = Nothing
        If candidate Is Nothing OrElse IsDisposed OrElse Not ActivePane.List.Focused OrElse ActivePane.ShowingCandidates Then Return
        If candidate.Contents IsNot ListContentsIdentity() Then Return
        If ActivePane.List.SelectedIndices.Count <> 1 OrElse ActivePane.List.SelectedIndices(0) <> candidate.Index Then Return
        Dim focused As ListViewItem = ActivePane.List.FocusedItem
        If focused Is Nothing OrElse focused.Index <> candidate.Index Then Return
        If Not String.Equals(ItemPathAt(ActivePane, candidate.Index), candidate.Path, StringComparison.OrdinalIgnoreCase) Then Return
        BeginRename(ActivePane)
    End Sub

    ''' <summary>一覧に出している中身（フォルダの中身か検索結果の行。中身が替わったかを見るため）。</summary>
    Private Function ListContentsIdentity() As Object
        If ActivePane.IsShowingResults Then Return ActivePane.ResultRows
        Return ActivePane.Contents
    End Function

    ''' <summary>
    ''' 一覧の行 index の、名前の列の名前の文字の範囲（一覧のクライアント座標）。描くとき（<see cref="DrawEntryName"/>・<see cref="DrawResultName"/>）と
    ''' 同じ配置で、アイコンと名前の右の空白、検索結果の別名の添え書きは含めない。
    ''' </summary>
    Private Function NameTextBounds(index As Integer) As Rectangle
        Dim row As Rectangle = ActivePane.List.GetItemRect(index, ItemBoundsPortion.Entire)
        Dim right As Integer = row.X + ActivePane.List.Columns(0).Width - LogicalToDeviceUnits(2)
        Dim x As Integer = row.X + LogicalToDeviceUnits(4) + Platform.ShellIcons.SmallIconSize(DeviceDpi).Width + LogicalToDeviceUnits(4)
        Dim width As Integer
        If ActivePane.IsShowingResults Then
            Dim resultRow As SearchResultRow = ActivePane.ResultRows(index)
            width = DrawSegments(ActivePane, Nothing, resultRow.Name, resultRow.NameHighlights, 0, New Rectangle(0, row.Y, Integer.MaxValue, row.Height), Color.Empty, Color.Empty)
        Else
            Const flags As TextFormatFlags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix
            width = TextRenderer.MeasureText(ActivePane.Contents.Entries(index).Name, ActivePane.List.Font, New Size(Integer.MaxValue, row.Height), flags).Width
        End If
        Return New Rectangle(x, row.Y, Math.Max(0, Math.Min(x + width, right) - x), row.Height)
    End Function

End Class
