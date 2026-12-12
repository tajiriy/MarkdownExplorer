Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Editing
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Core.Viewer
Imports MarkdownExplorer.Platform
Imports Microsoft.Web.WebView2.Core

''' <summary>
''' スタイルエディタ（02 §7.8.1・03 §3.4・04 §7.5。M4-140）。独自スタイルの CSS のファイルの中の「スタイルエディタの範囲」の値を、部位の一覧と PropertyGrid で
''' 直し、右の見本（InPrivate のプロファイルの WebView2）に、範囲を今の値で作り直した CSS を当てて出す。ファイルごとに 1 つのモードレスのウィンドウで、
''' <see cref="HostForm"/> が開いて数える。配置と表示文字列はデザイナにあり、ここには動きだけを書く。
''' </summary>
Public Class StyleEditorForm

    ''' <summary>見本の表示（<see cref="DisplayComboBox"/> の並び）。</summary>
    Private Const ViewerDisplay As Integer = 0
    Private Const PreviewDisplay As Integer = 1

    ''' <summary>見本の配色（<see cref="SchemeComboBox"/> の並び）。</summary>
    Private Const LightScheme As Integer = 0
    Private Const DarkScheme As Integer = 1

    ''' <summary>見本のスタイル（<see cref="LookComboBox"/> の並び）。</summary>
    Private Const ReadableLook As Integer = 0
    Private Const GitHubLook As Integer = 1

    ''' <summary>開こうとしているファイル（読み込みの間に、もう一度開こうとしたときに重ねて開かない）。UI スレッドだけで使う。</summary>
    Private Shared ReadOnly Opening As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    Private ReadOnly _path As String
    Private ReadOnly _styleName As String
    Private ReadOnly _profileNumber As Integer

    ''' <summary>今の値（PropertyGrid が直接書く）。</summary>
    Private ReadOnly _values As StyleEditorValues

    ''' <summary>最後に読んだ・保存した値で作った範囲（今の値と比べて、未保存の変更を見る）。</summary>
    Private _savedBlock As String

    ''' <summary>最後に読んだ・保存したファイルの中身と文字コード。</summary>
    Private _fileText As String
    Private _encoding As TextEncodingKind

    ''' <summary>最後に読んだ・保存したときの範囲の文字（範囲がなければ Nothing。ほかのアプリで書き換えられたかを見る）と、範囲の状態。</summary>
    Private _rangeText As String
    Private _rangeState As StyleEditorRangeState

    ''' <summary>開いたときの、範囲の中の扱えない記述の数。</summary>
    Private _unhandled As Integer

    Private _page As MarkdownPage
    Private _sampleHtml As String

    ''' <summary>部位の一覧で選んでいる部位（打っている途中の値を確定できずに、選び直しを戻すとき）。</summary>
    Private _partIndex As Integer = -1

    ''' <summary>題に「*」を付けているか。</summary>
    Private _titleDirty As Boolean

    ''' <param name="path">独自スタイルのファイルのパス。</param>
    ''' <param name="name">独自スタイルの名前（題に出す）。</param>
    ''' <param name="read">開く前に読んだもの（読めたもの）。</param>
    ''' <param name="profileNumber">見本の WebView2 のプロファイルの番号（開いているスタイルエディタが使っていない最も小さい数。04 §7.5）。</param>
    Friend Sub New(path As String, name As String, read As StyleEditorFileRead, profileNumber As Integer)
        InitializeComponent()
        ' 画面のフォント（02 §10、M4-12。子の Load より前に当てる）
        UiFonts.Apply(Me, scaleLayout:=True)
        ' アプリのアイコン（03 §4、M4-15）
        Icon = AppIcons.Application
        _path = path
        _styleName = name
        _profileNumber = profileNumber
        _values = read.Sheet.Values
        _savedBlock = StyleEditorSheet.Block(_values, vbLf)
        _fileText = read.Text
        _encoding = read.Encoding
        _rangeText = read.Sheet.Range.Text
        _rangeState = read.Sheet.Range.State
        _unhandled = read.Sheet.Unhandled
    End Sub

    ''' <summary>開いたウィンドウ（真ん中に出す基準。開く前に設定する。なければ画面の真ん中）。</summary>
    Friend Property Opener As Form

    ''' <summary>独自スタイルのファイルのパス（同じファイルのウィンドウを探すのに使う）。</summary>
    Friend ReadOnly Property StylePath As String
        Get
            Return _path
        End Get
    End Property

    ''' <summary>見本の WebView2 のプロファイルの番号。</summary>
    Friend ReadOnly Property ProfileNumber As Integer
        Get
            Return _profileNumber
        End Get
    End Property

    ''' <summary>保存していない変更があるか（今の値が、最後に読んだ・保存した値と違う）。</summary>
    Friend ReadOnly Property IsDirty As Boolean
        Get
            Return Not String.Equals(StyleEditorSheet.Block(_values, vbLf), _savedBlock, StringComparison.Ordinal)
        End Get
    End Property

    ''' <summary>範囲を保存できる状態か（印が壊れていない・範囲の前でコメントか { が閉じている）。</summary>
    Private ReadOnly Property CanSaveRange As Boolean
        Get
            Return _rangeState = StyleEditorRangeState.Found OrElse _rangeState = StyleEditorRangeState.None
        End Get
    End Property

    ' ---- 開く ----

    ''' <summary>
    ''' folder の独自スタイル name をスタイルエディタで開く（02 §7.8.1 の「開く」）。同じファイルのウィンドウがあれば前に出す。なければ、ファイルを場所ごとの関所を
    ''' 通して UI スレッドの外で読み、開けなければ（ない・読めない・時間切れ・1MB を超える・文字でない・読み取り専用・文字コードを保存し直せない）わけを
    ''' メッセージで知らせて開かない。opener はメッセージの持ち主とウィンドウを出す基準。UI スレッドで呼ぶ。
    ''' </summary>
    Friend Shared Async Function OpenAsync(opener As Form, folder As String, name As String) As Task
        Dim host As HostForm = My.Application.Host
        If host Is Nothing Then Return
        Dim path As String = UserStyleCatalog.PathFor(folder, name)
        If host.ShowStyleEditor(path) OrElse Not Opening.Add(path) Then Return
        Try
            Dim read As StyleEditorFileRead = Nothing
            Dim problem As String = Nothing
            Try
                Dim result As GateResult(Of StyleEditorFileRead) =
                    Await AppServices.PreviewReads.RunAsync(path, Function() StyleEditorFile.Read(path, New FileAttributesReader()))
                If result.Outcome = GateOutcome.Completed Then
                    read = result.Value
                    problem = StyleEditorFile.RefusalText(read.Kind, read.Size)
                Else
                    problem = "時間内に読めませんでした（ネットワークの場所なら、つながっているか確かめてください）。"
                End If
            Catch ex As Exception When LocationChecker.IsExpected(ex)
                AppServices.Log.Write(LogLevel.Warning, "スタイルエディタ: 独自スタイルを読めなかった: " & path, ex)
                problem = DocumentReader.FailureText(ex, path)
            End Try
            If problem IsNot Nothing Then
                AppServices.Log.Write(LogLevel.Info, "スタイルエディタ: 開かなかった: " & path & "（" & problem & "）")
                Dim owner As IWin32Window = If(opener Is Nothing OrElse opener.IsDisposed, Nothing, opener)
                MessageBox.Show(owner, "独自スタイル「" & name & "」をスタイルエディタで開けませんでした。" & vbCrLf & vbCrLf & problem, "スタイルエディタ",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If
            ' 読む間に、ほかの経路で開いていれば前に出す
            If host.ShowStyleEditor(path) Then Return
            host.OpenStyleEditor(New StyleEditorForm(path, name, read, host.NextStyleEditorProfile()) With {
                .Opener = If(opener Is Nothing OrElse opener.IsDisposed, Nothing, opener)})
        Finally
            Opening.Remove(path)
        End Try
    End Function

    Private Sub StyleEditorForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        ShowTitle()
        PlaceOverOpener()
        ' 分割の位置は、WinForms が DPI に合わせないので合わせる（CLAUDE.md の「WinForms」）
        SetSplitterDistance(MainSplit, ToDevice(150))
        SetSplitterDistance(EditSplit, ToDevice(420))
        ' 見本のはじめの表示・配色・スタイル（設定は変えない。見本を用意する前なので、ページへは送らない）
        DisplayComboBox.SelectedIndex = ViewerDisplay
        SchemeComboBox.SelectedIndex = If(IsDarkTheme(AppServices.Settings.Viewer.Theme), DarkScheme, LightScheme)
        LookComboBox.SelectedIndex = If(AppServices.Settings.Viewer.Style = MarkdownStyle.GitHub, GitHubLook, ReadableLook)
        For Each part As StyleEditorPart In StyleEditorCatalog.Parts
            PartList.Items.Add(part.Name)
        Next
        PartList.SelectedIndex = 0
        ShowNotice()
        UpdateButtons()
        ' インストールされているフォントの一覧を、作業のスレッドで作り始める（フォントの項目の ▼ で使う）
        FontChoice.NamesAsync()
        ActiveControl = PartList
        AppServices.Log.Write(LogLevel.Info, "スタイルエディタを開いた: " & _path & "（範囲: " & _rangeState.ToString() & "、扱えない記述: " &
                              _unhandled.ToString(Globalization.CultureInfo.InvariantCulture) & "）")
        InitializeSample()
    End Sub

    ''' <summary>開いたウィンドウの真ん中に置き、画面の作業領域に収める（モードレスなので、CenterParent は効かない）。</summary>
    Private Sub PlaceOverOpener()
        Dim area As Rectangle = If(Opener Is Nothing, Screen.FromPoint(Cursor.Position).WorkingArea, Screen.FromControl(Opener).WorkingArea)
        ' 名前はフォームの Width・Left などと分ける（VB は大文字小文字を区別しないので、同じ名前のローカル変数はプロパティを隠す）
        Dim windowWidth As Integer = Math.Min(Me.Width, area.Width)
        Dim windowHeight As Integer = Math.Min(Me.Height, area.Height)
        Dim center As Point = If(Opener Is Nothing, New Point(area.Left + area.Width \ 2, area.Top + area.Height \ 2),
                                 New Point(Opener.Left + Opener.Width \ 2, Opener.Top + Opener.Height \ 2))
        Dim windowLeft As Integer = Math.Max(area.Left, Math.Min(area.Right - windowWidth, center.X - windowWidth \ 2))
        Dim windowTop As Integer = Math.Max(area.Top, Math.Min(area.Bottom - windowHeight, center.Y - windowHeight \ 2))
        Bounds = New Rectangle(windowLeft, windowTop, windowWidth, windowHeight)
    End Sub

    Private Function ToDevice(logical As Integer) As Integer
        Return CInt(Math.Round(logical * DeviceDpi / 96.0))
    End Function

    Private Shared Sub SetSplitterDistance(split As SplitContainer, distance As Integer)
        Dim maximum As Integer = split.Width - split.SplitterWidth - split.Panel2MinSize
        If maximum < split.Panel1MinSize Then Return
        split.SplitterDistance = Math.Max(split.Panel1MinSize, Math.Min(distance, maximum))
    End Sub

    ''' <summary>
    ''' 配色の設定が暗い配色か。「OS の設定に従う」なら、アプリのモード（HKCU の Personalize の AppsUseLightTheme。読めなければライト）を見る（見本のはじめの配色。
    ''' 02 §7.8.1）。
    ''' </summary>
    Private Shared Function IsDarkTheme(theme As ViewerTheme) As Boolean
        If theme <> ViewerTheme.System Then Return theme = ViewerTheme.Dark
        Try
            Using key As Microsoft.Win32.RegistryKey = Microsoft.Win32.Registry.CurrentUser.OpenSubKey("Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")
                Dim value As Object = If(key Is Nothing, Nothing, key.GetValue("AppsUseLightTheme"))
                Return TypeOf value Is Integer AndAlso CInt(value) = 0
            End Using
        Catch ex As Exception When TypeOf ex Is Security.SecurityException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IO.IOException
            AppServices.Log.Write(LogLevel.Debug, "スタイルエディタ: アプリのモードを読めなかったので、見本はライトで出す（" & ex.GetType().Name & "）")
            Return False
        End Try
    End Function

    ' ---- 題・知らせ・ボタン ----

    ''' <summary>題（「&lt;名前&gt; - スタイルエディタ」。未保存の変更があれば、名前の前に「*」。03 §3.4）。</summary>
    Private Sub ShowTitle()
        Text = If(_titleDirty, "*", "") & _styleName & " - スタイルエディタ"
    End Sub

    ''' <summary>知らせの欄に、範囲の状態（保存できない・扱えない記述の数）を出す。</summary>
    Private Sub ShowNotice()
        Dim problem As String = StyleEditorFile.RangeProblemText(_rangeState)
        If problem IsNot Nothing Then
            NoticeLabel.Text = problem
        ElseIf _unhandled > 0 Then
            NoticeLabel.Text = "範囲の中に、スタイルエディタで扱えない記述が " & _unhandled.ToString(Globalization.CultureInfo.InvariantCulture) &
                " 個あります（保存すると消えます。残すときは、CSS をエディタで開いて範囲の外へ移してください）。"
        Else
            NoticeLabel.Text = ""
        End If
    End Sub

    ''' <summary>題の「*」とボタンを、今の状態に合わせる。</summary>
    Private Sub UpdateButtons()
        If IsDisposed Then Return
        Dim dirty As Boolean = IsDirty
        If _titleDirty <> dirty Then
            _titleDirty = dirty
            ShowTitle()
        End If
        SaveButton.Enabled = CanSaveRange
        Dim part As StylePartView = TryCast(ItemGrid.SelectedObject, StylePartView)
        ResetPartButton.Enabled = part IsNot Nothing AndAlso part.Part.Items.Any(Function(item) _values.HasValue(item))
    End Sub

    ' ---- 部位と項目 ----

    Private Sub PartList_SelectedIndexChanged(sender As Object, e As EventArgs) Handles PartList.SelectedIndexChanged
        Dim index As Integer = PartList.SelectedIndex
        If index < 0 OrElse index = _partIndex Then Return
        ' 打っている途中の値を確定できなかった（わけを出して入力欄に戻った）ら、選び直しを戻す（02 §7.8.1 の「値」）
        If _partIndex >= 0 AndAlso Not CommitPendingEdit() Then
            PartList.SelectedIndex = _partIndex
            Return
        End If
        _partIndex = index
        ItemGrid.SelectedObject = New StylePartView(StyleEditorCatalog.Parts(index), _values, AddressOf OnItemChanged)
        UpdateButtons()
    End Sub

    ''' <summary>
    ''' PropertyGrid で打っている途中の値を確定する（02 §7.8.1。保存・閉じる・CSS をエディタで開く・部位を替える前）。PropertyGrid は、入力欄からフォーカスが
    ''' 離れると確定し、受け付けない値ならわけを出して入力欄にフォーカスを戻すので、フォーカスを部位の一覧へ移して、戻ってきたかで見分ける。確定できた
    ''' （打っている途中の値がなかった）ら True。
    ''' </summary>
    Private Function CommitPendingEdit() As Boolean
        If Not ItemGrid.ContainsFocus Then Return True
        PartList.Focus()
        Return Not ItemGrid.ContainsFocus
    End Function

    ''' <summary>
    ''' 項目の値を変えた（PropertyGrid・既定に戻す）。見本の配色・表示を、その値が見える側へ切り替え（02 §7.8.1 の「見本」）、見本を描き直す。
    ''' </summary>
    Private Sub OnItemChanged(item As StyleEditorItem)
        If item.Scheme = StyleColorScheme.Light Then SchemeComboBox.SelectedIndex = LightScheme
        If item.Scheme = StyleColorScheme.Dark Then SchemeComboBox.SelectedIndex = DarkScheme
        If item.Target = StyleEditorTarget.Viewer Then DisplayComboBox.SelectedIndex = ViewerDisplay
        If item.Target = StyleEditorTarget.Preview Then DisplayComboBox.SelectedIndex = PreviewDisplay
        UpdateSample()
        UpdateButtons()
    End Sub

    Private Sub ItemMenu_Opening(sender As Object, e As ComponentModel.CancelEventArgs) Handles ItemMenu.Opening
        Dim selected As GridItem = ItemGrid.SelectedGridItem
        Dim descriptor As StyleItemDescriptor = If(selected Is Nothing, Nothing, TryCast(selected.PropertyDescriptor, StyleItemDescriptor))
        If descriptor Is Nothing Then
            e.Cancel = True
            Return
        End If
        ResetItemMenuItem.Enabled = _values.HasValue(descriptor.Item)
    End Sub

    ''' <summary>右クリックの「既定に戻す」: 選んでいる項目を既定（空）に戻す。</summary>
    Private Sub ResetItemMenuItem_Click(sender As Object, e As EventArgs) Handles ResetItemMenuItem.Click
        ItemGrid.ResetSelectedProperty()
        ItemGrid.Refresh()
    End Sub

    ''' <summary>「この部位を既定に戻す」: 選んでいる部位の項目をすべて既定（空）に戻す。</summary>
    Private Sub ResetPartButton_Click(sender As Object, e As EventArgs) Handles ResetPartButton.Click
        Dim part As StylePartView = TryCast(ItemGrid.SelectedObject, StylePartView)
        If part Is Nothing OrElse Not CommitPendingEdit() Then Return
        For Each item As StyleEditorItem In part.Part.Items
            _values.Reset(item)
        Next
        ItemGrid.Refresh()
        UpdateSample()
        UpdateButtons()
    End Sub

    ' ---- 見本 ----

    ''' <summary>
    ''' 見本の WebView2 を用意し、見本の文書を出す（02 §7.8.1 の「見本」）。InPrivate の別のプロファイルで作り（閲覧のデータを残さない）、配色は見本の
    ''' ページにだけ当てる（<see cref="ApplyScheme"/>）。用意できなければ、見本の代わりにわけを出す（項目の編集と保存はできる）。
    ''' </summary>
    Private Async Sub InitializeSample()
        Try
            Dim view As DocumentWebView = Await DocumentWebView.CreateAsync(SampleView, "スタイルエディタ", allowCloudDownload:=False, AddressOf IgnoreLink,
                                                                            AddressOf OnSampleUnusable,
                                                                            privateProfile:="StyleEditor" & _profileNumber.ToString(Globalization.CultureInfo.InvariantCulture))
            If view Is Nothing OrElse IsDisposed Then Return
            ApplyScheme()
            _sampleHtml = MarkdownConverter.ToSafeHtml(StyleEditorCatalog.SampleMarkdown(), Nothing, allowExternalImages:=False)
            _page = view.Page
            _page.TemplateUri = SampleTemplate()
            SampleView.CoreWebView2.Navigate(_page.TemplateUri)
            _page.SetLook(SampleLook())
            _page.SetStyle(SampleCss())
            _page.Show(_sampleHtml)
            AppServices.Log.Write(LogLevel.Debug, "スタイルエディタ: 見本の WebView2 を用意した")
        Catch ex As Exception
            ' ランタイムがない・想定外（閉じた・破棄された途中なら知らせない。Async Sub の外へ出さない）
            Dim kind As WebViewGuideKind? = DocumentWebView.NoteFailure(ex, "スタイルエディタ", IsDisposed)
            If kind.HasValue Then
                ShowSampleGuide(If(kind.Value = WebViewGuideKind.RuntimeMissing,
                                   "WebView2 ランタイムがないため、見本を出せません。項目の編集と保存はできます。",
                                   "見本を出す準備ができませんでした（ログを確認してください）。項目の編集と保存はできます。"))
            End If
        End Try
    End Sub

    ''' <summary>見本のリンクの横取り（見本のリンクは開かない）。</summary>
    Private Sub IgnoreLink(uri As String)
    End Sub

    ''' <summary>見本の描画のプロセスが続けて止まった・ブラウザのプロセスが止まった。</summary>
    Private Sub OnSampleUnusable()
        _page = Nothing
        ShowSampleGuide("見本の WebView2 が止まりました。項目の編集と保存はできます（見本は、ウィンドウを開き直すと出ます）。")
    End Sub

    Private Sub ShowSampleGuide(text As String)
        If IsDisposed Then Return
        SampleGuideLabel.Text = text
        SampleView.Visible = False
        SampleGuidePanel.Visible = True
    End Sub

    ''' <summary>見本の入れ物（外部の画像は読まない。表示がプレビューなら <c>?compact</c>）。</summary>
    Private Function SampleTemplate() As String
        Return PageTemplates.UriFor(allowExternalImages:=False, compact:=DisplayComboBox.SelectedIndex = PreviewDisplay)
    End Function

    Private Function SampleLook() As MarkdownStyle
        Return If(LookComboBox.SelectedIndex = GitHubLook, MarkdownStyle.GitHub, MarkdownStyle.Readable)
    End Function

    ''' <summary>
    ''' 見本に当てる CSS: ファイルの中身の範囲を今の値で作り直したもの（<see cref="StyleEditorSheet.Preview"/>）。ビューワの表示では、ビューワと同じく、
    ''' ビューワのフォント・文字サイズの CSS の後ろに置く。
    ''' </summary>
    Private Function SampleCss() As String
        Dim css As String = StyleEditorSheet.Preview(_fileText, _values)
        If DisplayComboBox.SelectedIndex = PreviewDisplay Then Return css
        Dim fontCss As String = ViewerFont.ToCss(AppServices.Settings.Viewer.FontFamily, AppServices.Settings.Viewer.FontSize)
        Return If(fontCss.Length > 0, fontCss & vbLf, "") & css
    End Function

    ''' <summary>
    ''' 見本の配色を当てる。InPrivate のプロファイルでは、プロファイルの配色の設定（<see cref="WebViewGuard.ApplyTheme"/>）がページに効かないので
    ''' （2026-12-12 に確かめた）、DevTools Protocol の <c>Emulation.setEmulatedMedia</c> で、見本のページの <c>prefers-color-scheme</c> を決める
    ''' （この WebView2 だけに効く。04 §7.5）。
    ''' </summary>
    Private Async Sub ApplyScheme()
        Dim core As CoreWebView2 = SampleView.CoreWebView2
        If core Is Nothing Then Return
        Dim scheme As String = If(SchemeComboBox.SelectedIndex = DarkScheme, "dark", "light")
        Try
            Await core.CallDevToolsProtocolMethodAsync("Emulation.setEmulatedMedia",
                                                       "{""features"":[{""name"":""prefers-color-scheme"",""value"":""" & scheme & """}]}")
        Catch ex As Exception
            ' 閉じた・描画のプロセスが止まった途中など（見本の配色が替わらないだけ。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Warning, "スタイルエディタ: 見本の配色を当てられなかった: " & scheme, ex)
        End Try
    End Sub

    ''' <summary>値を変えたときに、見本の CSS を送り直す。</summary>
    Private Sub UpdateSample()
        If _page Is Nothing OrElse IsDisposed Then Return
        _page.SetStyle(SampleCss())
    End Sub

    Private Sub DisplayComboBox_SelectedIndexChanged(sender As Object, e As EventArgs) Handles DisplayComboBox.SelectedIndexChanged
        If _page Is Nothing OrElse IsDisposed Then Return
        ' 入れ物を読み直す（準備ができたら、スタイル・CSS・本文を送り直す）。フォントの CSS は表示で替わるので、先に替える
        _page.SetStyle(SampleCss())
        _page.ChangeTemplate(SampleTemplate())
    End Sub

    Private Sub SchemeComboBox_SelectedIndexChanged(sender As Object, e As EventArgs) Handles SchemeComboBox.SelectedIndexChanged
        If _page Is Nothing OrElse IsDisposed Then Return
        ApplyScheme()
    End Sub

    Private Sub LookComboBox_SelectedIndexChanged(sender As Object, e As EventArgs) Handles LookComboBox.SelectedIndexChanged
        If _page Is Nothing OrElse IsDisposed Then Return
        _page.SetLook(SampleLook())
    End Sub

    ' ---- キー・ボタン ----

    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
        If keyData = (Keys.Control Or Keys.S) Then
            BeginInvoke(New MethodInvoker(AddressOf SaveFromCommand))
            Return True
        End If
        Return MyBase.ProcessCmdKey(msg, keyData)
    End Function

    ''' <summary>
    ''' 見本にフォーカスがあるときのキー。WinForms の WebView2 は、アクセラレータキーを KeyDown として回してくる（フォームの ProcessCmdKey には来ない）。
    ''' 処理は後に回す（AcceleratorKeyPressed の中では、プロセスをまたぐ COM の呼び出しが失敗するため）。
    ''' </summary>
    Private Sub SampleView_KeyDown(sender As Object, e As KeyEventArgs) Handles SampleView.KeyDown
        If e.KeyData <> (Keys.Control Or Keys.S) Then Return
        e.Handled = True
        BeginInvoke(New MethodInvoker(AddressOf SaveFromCommand))
    End Sub

    Private Sub SaveButton_Click(sender As Object, e As EventArgs) Handles SaveButton.Click
        SaveFromCommand()
    End Sub

    ''' <summary>「保存」・Ctrl+S（M4-141 で保存する）。</summary>
    Private Sub SaveFromCommand()
        If IsDisposed OrElse Not CanSaveRange Then Return
        If Not CommitPendingEdit() Then Return
    End Sub

    ''' <summary>「CSS をエディタで開く」: ファイルを外部エディタで開く（02 §7.8.1。保存していない値は、ファイルにない）。</summary>
    Private Async Sub OpenCssButton_Click(sender As Object, e As EventArgs) Handles OpenCssButton.Click
        If Not CommitPendingEdit() Then Return
        Try
            Dim problem As String = Await EditorLauncher.OpenAsync(_path, 1)
            If problem IsNot Nothing AndAlso Not IsDisposed Then NoticeLabel.Text = problem
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "スタイルエディタ: CSS をエディタで開けなかった", ex)
            If Not IsDisposed Then NoticeLabel.Text = "CSS をエディタで開けませんでした（ログを確認してください）。"
        End Try
    End Sub

    Private Sub CloseButton_Click(sender As Object, e As EventArgs) Handles CloseButton.Click
        Close()
    End Sub

End Class
