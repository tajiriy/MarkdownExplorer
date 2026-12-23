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

    ''' <summary>保存している間の、保存の結果（保存できたら True）。保存していなければ Nothing。</summary>
    Private _saveTask As Task(Of Boolean)

    ''' <summary>
    ''' 時間内に終わらなかった保存が書くはずの範囲の文字（なければ Nothing）。その保存が後で書き終わると、次の保存で範囲が違って見えるので、
    ''' 読み直した範囲がこれと同じなら、ほかのアプリの書き換えとはみなさない。
    ''' </summary>
    Private _timedOutRange As String

    ''' <summary>閉じる前の確かめ（保存するか）を出している間は True。</summary>
    Private _confirming As Boolean

    ''' <summary>閉じる前の確かめを済ませた（FormClosing でもう一度聞かない）。</summary>
    Private _closeConfirmed As Boolean

    ''' <summary>OS のシャットダウンの画面に出している理由（出していなければ Nothing）。</summary>
    Private _shutdownReason As String

    Private Const SavingText As String = "保存しています…"
    Private Const SavedPrefix As String = "保存しました（"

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
        ' 窓が最初から拡大率の違うモニターにあれば、DPI の変化の知らせを自分で送って、WinForms に拡大させる（位置の中心は保つ。M4-371）
        DpiHandles.SyncToMonitor(Me)
        ShowTitle()
        DpiHandles.PlaceAcrossMonitors(Me, AddressOf PlaceOverOpener)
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

    ''' <summary>フォームの DPI が変わった。フォームの拡大の後で、分割の位置を新しい DPI で合わせ直す（このイベントは拡大の前に来る）。</summary>
    Private Sub StyleEditorForm_DpiChanged(sender As Object, e As DpiChangedEventArgs) Handles MyBase.DpiChanged
        BeginInvoke(New MethodInvoker(Sub()
                                          If IsDisposed Then Return
                                          SetSplitterDistance(MainSplit, ToDevice(150))
                                          SetSplitterDistance(EditSplit, ToDevice(420))
                                      End Sub))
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
        Return SplitLayout.ToDevice(logical, DeviceDpi)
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

    ''' <summary>題の「*」・ボタン・シャットダウンの理由を、今の状態に合わせる。</summary>
    Private Sub UpdateButtons()
        If IsDisposed Then Return
        Dim dirty As Boolean = IsDirty
        If _titleDirty <> dirty Then
            _titleDirty = dirty
            ShowTitle()
            ' また直し始めたら、前の「保存しました」は消す
            If dirty AndAlso NoticeLabel.Text.StartsWith(SavedPrefix, StringComparison.Ordinal) Then ShowNotice()
        End If
        SaveButton.Enabled = CanSaveRange AndAlso _saveTask Is Nothing
        Dim part As StylePartView = TryCast(ItemGrid.SelectedObject, StylePartView)
        ResetPartButton.Enabled = part IsNot Nothing AndAlso part.Part.Items.Any(Function(item) _values.HasValue(item))
        UpdateShutdownBlock()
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

    ''' <summary>「保存」・Ctrl+S（保存している間・閉じる前の確かめの間は何もしない）。まず打っている途中の値を確定する。</summary>
    Private Async Sub SaveFromCommand()
        If IsDisposed OrElse _saveTask IsNot Nothing OrElse _confirming OrElse Not CanSaveRange Then Return
        If Not CommitPendingEdit() Then Return
        Try
            Await SaveAsync()
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "スタイルエディタ: 保存に失敗した: " & _path, ex)
            If Not IsDisposed Then NoticeLabel.Text = "保存できませんでした（ログを確認してください）。"
        End Try
    End Sub

    ' ---- 保存（02 §7.8.1 の「保存」。04 §7.5） ----

    ''' <summary>保存する。保存できたら True。保存している間にまた呼んだら、その保存の結果を待つ。</summary>
    Private Async Function SaveAsync() As Task(Of Boolean)
        If _saveTask IsNot Nothing Then Return Await _saveTask
        Dim done As New TaskCompletionSource(Of Boolean)()
        _saveTask = done.Task
        Dim saved As Boolean = False
        UpdateButtons()
        Try
            saved = Await WriteAsync()
        Finally
            _saveTask = Nothing
            done.TrySetResult(saved)
            If Not IsDisposed Then UpdateButtons()
        End Try
        Return saved
    End Function

    ''' <summary>
    ''' 今の値（写し）で、ファイルを読み直して範囲を書き直す（場所ごとの関所の長い順番。UI スレッドの外で）。範囲がほかのアプリで書き換えられていたら
    ''' 上書きするかを、ファイルがなくなっていたら保存し直すかを聞く（どちらも既定は「いいえ」）。保存できなかったら、わけを知らせの欄に出す（値は残す）。
    ''' </summary>
    Private Async Function WriteAsync() As Task(Of Boolean)
        Dim snapshot As StyleEditorValues = _values.Clone()
        Dim path As String = _path
        Dim expected As String = _rangeText
        Dim lastText As String = _fileText
        Dim lastEncoding As TextEncodingKind = _encoding
        Dim overwrite As Boolean = False
        Dim recreate As Boolean = False
        NoticeLabel.Text = SavingText
        Try
            Do
                Dim overwriteNow As Boolean = overwrite
                Dim recreateNow As Boolean = recreate
                Dim expectedNow As String = expected
                Dim reader As IFileEntryReader = New FileAttributesReader()
                Dim log As ILog = AppServices.Log
                Dim result As GateResult(Of StyleEditorSave) = Await AppServices.PreviewReads.RunLongAsync(
                    path,
                    Function() If(recreateNow,
                                  StyleEditorFile.Recreate(path, lastText, lastEncoding, snapshot, reader, AddressOf EditingNativeMethods.FinalPath, log),
                                  StyleEditorFile.Save(path, snapshot, expectedNow, overwriteNow, reader, AddressOf EditingNativeMethods.FinalPath, log)),
                    ReadGate.LongReadTimeout)
                If IsDisposed Then Return False
                Select Case result.Outcome
                    Case GateOutcome.TimedOut
                        AppServices.Log.Write(LogLevel.Warning, "スタイルエディタ: 時間内に保存できなかった: " & path)
                        NoticeLabel.Text = "時間内に保存できませんでした（ネットワークの場所が応答しないなど）。後で保存が終わることがあります。"
                        _timedOutRange = StyleEditorSheet.Block(snapshot, StyleEditorSheet.NewlineOf(lastText))
                        Return False
                    Case GateOutcome.Busy
                        NoticeLabel.Text = "確認中です（この場所への前の読み込みが、まだ終わっていません）。しばらくしてから保存してください。"
                        Return False
                End Select
                Dim saved As StyleEditorSave = result.Value
                Select Case saved.Outcome
                    Case StyleEditorSaveOutcome.Saved
                        CompleteSave(saved, snapshot)
                        Return True
                    Case StyleEditorSaveOutcome.RangeChanged
                        If _timedOutRange IsNot Nothing AndAlso String.Equals(saved.RangeText, _timedOutRange, StringComparison.Ordinal) Then
                            ' 時間内に終わらなかった前の保存が、後で書き終わったもの（ほかのアプリの書き換えではない）
                            AppServices.Log.Write(LogLevel.Info, "スタイルエディタ: 範囲は、時間内に終わらなかった前の保存が書いたものだった: " & path)
                            _timedOutRange = Nothing
                            expected = saved.RangeText
                            Continue Do
                        End If
                        ClearSavingText()
                        If Ask("独自スタイル「" & _styleName & "」のスタイルエディタの範囲は、ほかのアプリで書き換えられています。上書きして保存しますか？",
                               MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return False
                        overwrite = True
                    Case StyleEditorSaveOutcome.Missing
                        If recreateNow Then
                            ' 保存し直しても、なかった（ふつうは起きない。繰り返し聞かない）
                            AppServices.Log.Write(LogLevel.Warning, "スタイルエディタ: 保存し直せなかった: " & path)
                            NoticeLabel.Text = "保存し直せませんでした（フォルダがなくなっているなど）。"
                            Return False
                        End If
                        ClearSavingText()
                        If Ask("独自スタイル「" & _styleName & "」のファイルは、削除されたか名前が変わりました。この場所に保存し直しますか？",
                               MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return False
                        recreate = True
                    Case StyleEditorSaveOutcome.Changed
                        AppServices.Log.Write(LogLevel.Info, "スタイルエディタ: 書く直前に書き換えられたので、保存しなかった: " & path)
                        NoticeLabel.Text = "保存する直前に、ほかのアプリでファイルが書き換えられたので、保存しませんでした。もう一度保存してください。"
                        Return False
                    Case Else
                        AppServices.Log.Write(LogLevel.Info, "スタイルエディタ: 保存しなかった: " & path & "（" & saved.Problem & "）")
                        NoticeLabel.Text = OneLine(saved.Problem)
                        Return False
                End Select
                If IsDisposed Then Return False
                NoticeLabel.Text = SavingText
            Loop
        Catch ex As Exception When LocationChecker.IsExpected(ex) OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
            ' 読めない・書けない（アクセス拒否・ほかのアプリが使用中・切断など。想定内）
            AppServices.Log.Write(LogLevel.Warning, "スタイルエディタ: 保存できなかった: " & path & "（" & ex.GetType().Name & "）")
            If IsDisposed Then Return False
            NoticeLabel.Text = OneLine("保存できませんでした。" & DocumentReader.FailureText(ex, path))
            Return False
        End Try
    End Function

    ''' <summary>
    ''' 保存できた: 最後に保存した中身・範囲・値を覚え（未保存の変更は、保存の間に直した分だけになる）、開いているプレビュー・ビューワへ当て直す（見張れない
    ''' 場所でも読み直す。02 §7.8）。
    ''' </summary>
    Private Sub CompleteSave(saved As StyleEditorSave, snapshot As StyleEditorValues)
        _fileText = saved.Text
        _encoding = saved.Encoding
        _rangeText = saved.RangeText
        _rangeState = If(saved.RangeText Is Nothing, StyleEditorRangeState.None, StyleEditorRangeState.Found)
        _timedOutRange = Nothing
        _unhandled = 0
        _savedBlock = StyleEditorSheet.Block(snapshot, vbLf)
        NoticeLabel.Text = SavedPrefix & DateTime.Now.ToString("HH:mm", Globalization.CultureInfo.InvariantCulture) & "）"
        AppServices.Log.Write(LogLevel.Info, "スタイルエディタ: 保存した: " & _path & If(saved.Written, "", "（書き直すものがなかった）"))
        UpdateSample()
        RefreshUserStyles()
    End Sub

    ''' <summary>選んでいる独自スタイルを読み直し、変わっていれば開いているウィンドウへ当て直す（書いたのがそのスタイルなら、すぐ映る）。</summary>
    Private Async Sub RefreshUserStyles()
        Try
            Await AppServices.UserStyles.RefreshAsync()
        Catch ex As Exception
            ' 想定外（記録する。保存はできている。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "スタイルエディタ: 保存した後に、独自スタイルを読み直せなかった", ex)
        End Try
    End Sub

    ''' <summary>知らせの欄の「保存しています…」を消す（ほかの知らせなら残す）。</summary>
    Private Sub ClearSavingText()
        If NoticeLabel.Text = SavingText Then ShowNotice()
    End Sub

    ''' <summary>知らせの欄は 1 行なので、改行を詰める。</summary>
    Private Shared Function OneLine(text As String) As String
        Return If(text, "").Replace(vbCrLf & vbCrLf, "").Replace(vbCrLf, "")
    End Function

    ''' <summary>このウィンドウを前に出してから、このウィンドウを持ち主にしたメッセージボックスを出す。</summary>
    Private Function Ask(text As String, buttons As MessageBoxButtons, icon As MessageBoxIcon,
                         Optional defaultButton As MessageBoxDefaultButton = MessageBoxDefaultButton.Button1) As DialogResult
        If WindowState = FormWindowState.Minimized Then WindowState = FormWindowState.Normal
        Activate()
        Return MessageBox.Show(Me, text, "スタイルエディタ", buttons, icon, defaultButton)
    End Function

    ' ---- 閉じる（02 §7.8.1 の「閉じる」） ----

    ''' <summary>アプリの更新で再起動する前に止めるわけ（保存している途中・未保存の変更。02 §11.3 の 7）。なければ Nothing。</summary>
    Friend Function UpdateCloseBlocker() As String
        If _saveTask IsNot Nothing Then Return "スタイルエディタ（" & _styleName & "）が保存している途中です。終わってから、もう一度押してください。"
        If IsDirty Then Return "スタイルエディタ（" & _styleName & "）に保存していない変更があります。保存するか閉じてから、もう一度押してください。"
        Return Nothing
    End Function

    ''' <summary>
    ''' 未保存の変更がある・保存している間は、OS のシャットダウン・ログオフの画面に理由を出す（閉じるのを止めるのは FormClosing。理由を先に付けておくと、OS が
    ''' 止めたアプリの一覧に理由を出す。ビューワの簡易編集と同じ。02 §7.7）。
    ''' </summary>
    Private Sub UpdateShutdownBlock()
        Dim reason As String = If(IsDirty OrElse _saveTask IsNot Nothing, _styleName & " のスタイルエディタに未保存の変更があります", Nothing)
        If String.Equals(reason, _shutdownReason, StringComparison.Ordinal) OrElse Not IsHandleCreated Then Return
        If reason Is Nothing Then
            EditingNativeMethods.ClearShutdownReason(Me)
        ElseIf Not EditingNativeMethods.SetShutdownReason(Me, reason) Then
            AppServices.Log.Write(LogLevel.Warning, "スタイルエディタ: シャットダウンの画面に出す理由を付けられなかった（エラー " &
                                  Runtime.InteropServices.Marshal.GetLastWin32Error().ToString(Globalization.CultureInfo.InvariantCulture) & "）")
        End If
        _shutdownReason = reason
    End Sub

    ''' <summary>
    ''' 閉じる前。OS のシャットダウン・ログオフでは、ダイアログは出さず、未保存の変更がある・保存している間は止める（OS の画面に理由を出す）。ほかは、打っている
    ''' 途中の値を確定してから、未保存の変更か保存している途中があれば、一度取り消して確かめてから閉じ直す。
    ''' </summary>
    Private Sub StyleEditorForm_FormClosing(sender As Object, e As FormClosingEventArgs) Handles MyBase.FormClosing
        If e.Cancel OrElse _closeConfirmed Then Return
        If e.CloseReason = CloseReason.WindowsShutDown Then
            If IsDirty OrElse _saveTask IsNot Nothing Then
                e.Cancel = True
                UpdateShutdownBlock()
                AppServices.Log.Write(LogLevel.Info, "スタイルエディタ: 未保存の変更があるので、シャットダウン・ログオフを止めた: " & _path)
            End If
            Return
        End If
        If Not CommitPendingEdit() Then
            e.Cancel = True
            Return
        End If
        If Not IsDirty AndAlso _saveTask Is Nothing Then Return
        e.Cancel = True
        ConfirmAndClose()
    End Sub

    ''' <summary>未保存の変更を確かめてから閉じ直す（キャンセル・保存できなかったら閉じない）。確かめている間の、ほかの確かめは受けない。</summary>
    Private Async Sub ConfirmAndClose()
        If _confirming Then Return
        _confirming = True
        Dim proceed As Boolean = False
        Try
            proceed = Await ConfirmLeaveAsync()
        Catch ex As Exception
            ' 想定外（記録して、閉じない。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "スタイルエディタ: 未保存の変更を確かめられなかった", ex)
        Finally
            _confirming = False
        End Try
        If proceed AndAlso Not IsDisposed Then
            _closeConfirmed = True
            Close()
            ' 閉じなかった（ほかの FormClosing で取り消された）ら、次に閉じるときはまた確かめる
            If Not IsDisposed Then _closeConfirmed = False
        End If
    End Sub

    ''' <summary>
    ''' 閉じてよいか: 保存している間は書き終えるまで待ち（保存できなければ閉じない）、未保存の変更があれば保存するかを聞く（はい・いいえ・キャンセル。はいで
    ''' 保存できなければ閉じない）。
    ''' </summary>
    Private Async Function ConfirmLeaveAsync() As Task(Of Boolean)
        If _saveTask IsNot Nothing AndAlso Not Await _saveTask Then Return False
        If IsDisposed Then Return False
        If Not IsDirty Then Return True
        Select Case Ask("独自スタイル「" & _styleName & "」の変更を保存しますか？" & vbCrLf & vbCrLf & "「いいえ」を選ぶと、変更を捨てます。",
                        MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning)
            Case DialogResult.Yes
                If Not CanSaveRange Then
                    ' 保存できない状態では何も言わずに戻らず、わけを出す（B-ST-07）
                    Ask(If(StyleEditorFile.RangeProblemText(_rangeState), "範囲を保存できません。") & vbCrLf & vbCrLf &
                        "保存できないので、閉じません。「CSS をエディタで開く」で直すか、変更を捨てるときは「いいえ」を選んでください。", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                    Return False
                End If
                Return Await SaveAsync()
            Case DialogResult.No
                Return True
            Case Else
                Return False
        End Select
    End Function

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
