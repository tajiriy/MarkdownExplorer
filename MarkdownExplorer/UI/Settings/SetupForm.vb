Imports System.IO
Imports System.Runtime.InteropServices
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Platform

''' <summary>
''' 初回セットアップ（02 §2.2、M1-103）。最初のエクスプローラウィンドウの上に、モーダルで出す。ローカルの固定ドライブ・割り当てたネットワークドライブ・
''' OneDrive を候補にして、チェックしたものをルートにする（候補と既定のチェックは Core の <see cref="SetupCandidates"/>）。「フォルダを追加...」で
''' ほかのフォルダも足せる。「索引を始める」「後で」（閉じる・Esc も）のどちらでも、終えた印（<c>Indexing.SetupCompleted</c>）を付けて保存し、
''' 索引のサービスへ差し替えて、止めていた更新を始める（04 §4.6）。ログオフなどで閉じたときは、何もしない（次の起動でまた出す）。
''' 残っていた索引に、選んだルートにないルートがあれば、項目を消す前に確かめる（<see cref="HeldRootsConfirmation"/>。07 §4 の 5、M4-189）。
''' </summary>
Public Class SetupForm

    ''' <summary>終えた（設定に書いた）。</summary>
    Private _finished As Boolean

    ''' <summary>デザイナの列の幅（96 DPI での値。WinForms は ListView の列の幅を DPI に合わせないので、コードで合わせる。04 §1）。</summary>
    Private ReadOnly _logicalColumnWidths As New Dictionary(Of ColumnHeader, Integer)()

    Public Sub New()
        InitializeComponent()
        ' 画面のフォント（02 §10、M4-12。配置が固定の画面なので、配置もフォントの比で広げる）
        UiFonts.Apply(Me, scaleLayout:=True)
        ' アプリのアイコン（03 §4、M4-15）
        Icon = AppIcons.Application
        For Each column As ColumnHeader In CandidateList.Columns
            _logicalColumnWidths(column) = column.Width
        Next
    End Sub

    ''' <summary>窓を最初から拡大率の違うモニターに作ったときの手当て（子のハンドルを作る前に、システムの DPI のモニターへ置く。M4-371）。</summary>
    Private Sub SetupForm_HandleCreated(sender As Object, e As EventArgs) Handles MyBase.HandleCreated
        DpiHandles.MoveToSystemDpiMonitor(Me)
    End Sub

    Private Sub ApplyColumnWidths()
        For Each pair As KeyValuePair(Of ColumnHeader, Integer) In _logicalColumnWidths
            pair.Key.Width = UiFonts.LayoutUnits(Me, pair.Value)
        Next
    End Sub

    Private Sub SetupForm_DpiChanged(sender As Object, e As DpiChangedEventArgs) Handles MyBase.DpiChanged
        ' フォームの拡大の後で合わせる（このイベントは拡大の前に来る）
        BeginInvoke(New MethodInvoker(Sub() If Not IsDisposed Then ApplyColumnWidths()))
    End Sub

    ''' <summary>候補を UI スレッドの外で集めて出す（ネットワークドライブの確かめは、長くても数秒で打ち切る）。</summary>
    Private Async Sub SetupForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        ' 隠した部品（開いていないページ・タブなど）にも、DPI の変化の知らせが届くように、ハンドルを作っておく（M4-371）
        DpiHandles.EnsureCreated(Me)
        ApplyColumnWidths()
        UseWaitCursor = True
        Try
            Dim candidates As List(Of SetupCandidate)
            Try
                candidates = Await Task.Run(Function() SetupCandidates.Build(SetupDrives.Collect(), RootKinds.SyncedFolders().Where(Function(folder) Directory.Exists(folder)).ToList()))
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException
                AppServices.Log.Write(LogLevel.Warning, "初回セットアップの候補を集められなかった", ex)
                candidates = New List(Of SetupCandidate)()
            End Try
            If IsDisposed OrElse _finished Then Return
            CandidateList.BeginUpdate()
            Try
                For Each candidate As SetupCandidate In candidates
                    AddItem(candidate.Path, candidate.Kind, candidate.IsDefault, candidate.Note)
                Next
            Finally
                CandidateList.EndUpdate()
            End Try
            AppServices.Log.Write(LogLevel.Info, String.Format(Globalization.CultureInfo.InvariantCulture, "初回セットアップを出した: 候補 {0} 個（既定で選んだもの {1} 個）",
                                                               candidates.Count, candidates.Where(Function(candidate) candidate.IsDefault).Count()))
        Catch ex As Exception
            ' 想定外。記録して、候補なしで続ける（「フォルダを追加...」と「後で」は使える。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "初回セットアップの候補を出せなかった", ex)
        Finally
            If Not IsDisposed Then
                UseWaitCursor = False
                StartButton.Enabled = True
                AddFolderButton.Enabled = True
            End If
        End Try
    End Sub

    Private Sub AddItem(path As String, kind As RootKind, checkedByDefault As Boolean, note As String)
        Dim item As New ListViewItem(path) With {.Tag = kind, .Checked = checkedByDefault, .ToolTipText = path}
        item.SubItems.Add(IndexSettingsPage.KindText(kind))
        item.SubItems.Add(note)
        CandidateList.Items.Add(item)
    End Sub

    ''' <summary>「フォルダを追加...」: 選んだフォルダを、チェックを付けて候補に足す（同じ場所がもうあれば、それにチェックを付ける）。</summary>
    Private Async Sub AddFolderButton_Click(sender As Object, e As EventArgs) Handles AddFolderButton.Click
        Try
            Dim picked As String
            Try
                picked = FolderPicker.Pick(Me, "索引するフォルダを選ぶ", Nothing)
            Catch ex As Exception When TypeOf ex Is COMException OrElse TypeOf ex Is InvalidCastException
                AppServices.Log.Write(LogLevel.Warning, "フォルダを選ぶ画面を出せなかった", ex)
                MessageBox.Show(Me, "フォルダを選ぶ画面を出せませんでした。あとから設定（Ctrl+,）で追加してください。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End Try
            Dim path As String = RootPath.Normalize(picked)
            If path Is Nothing Then Return
            For Each existing As ListViewItem In CandidateList.Items
                If String.Equals(existing.Text, path, StringComparison.OrdinalIgnoreCase) Then
                    existing.Checked = True
                    existing.Selected = True
                    existing.EnsureVisible()
                    Return
                End If
            Next
            ' 種類を UI スレッドの外で確かめる（ネットワークドライブの問い合わせは止まることがある。5 秒まで）
            AddFolderButton.Enabled = False
            Dim result As RootCandidateResult
            Try
                ' 検査は Core の 1 か所（02 §2.2）。選んだフォルダはあるので、あるかは問い合わせない
                Dim check As Task(Of RootCandidateResult) = Task.Run(Function() RootCandidateCheck.Check(path, RootCandidateSource.Typed, AddressOf RootKinds.Classify, Function(p) True))
                result = If(Await Task.WhenAny(check, Task.Delay(TimeSpan.FromSeconds(5))) Is check, check.Result, RootCandidateCheck.OnTimeout(path, RootCandidateSource.Typed))
            Finally
                If Not IsDisposed Then AddFolderButton.Enabled = True
            End Try
            If IsDisposed OrElse _finished Then Return
            If result.Problem = RootCandidateProblem.TimedOut Then
                MessageBox.Show(Me, "応答がありません（5 秒待ちました）。つながる状態になってから、もう一度追加してください: " & path, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If
            If Not result.Kind.HasValue Then
                MessageBox.Show(Me, "リムーバブルドライブ・光学ドライブ・種類の分からないドライブは、索引の対象外です（閲覧はできます）: " & path, Text,
                                MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If
            AddItem(path, result.Kind.Value, True, "追加したフォルダ")
            Dim added As ListViewItem = CandidateList.Items(CandidateList.Items.Count - 1)
            added.Selected = True
            added.EnsureVisible()
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "初回セットアップでフォルダを追加できなかった", ex)
            If Not IsDisposed Then MessageBox.Show(Me, "フォルダを追加できませんでした。" & vbCrLf & vbCrLf & ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    ''' <summary>「索引を始める」: チェックしたものをルートにする（1 つもなければ、選ぶか「後で」を押すように知らせる）。</summary>
    Private Sub StartButton_Click(sender As Object, e As EventArgs) Handles StartButton.Click
        Dim roots As List(Of IndexRoot) = CandidateList.Items.Cast(Of ListViewItem)().Where(Function(item) item.Checked).
            Select(Function(item) IndexRoot.Create(item.Text, DirectCast(item.Tag, RootKind))).ToList()
        If roots.Count = 0 Then
            MessageBox.Show(Me, "索引するドライブ・フォルダを 1 つ以上選んでください。あとで決めるなら「後で」を押してください。", Text,
                            MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        ' 残っていた索引のルートを消すなら確かめる。「いいえ」・読み込み中なら、セットアップに戻る（残したいルートを「フォルダを追加...」で足せる。07 §1 の 435）
        If HeldRootsConfirmation.Confirm(Me, Text, HeldRootsConfirmation.Planned(AppServices.Settings.Indexing, roots),
                                         "「フォルダを追加...」で足してから、「索引を始める」を押してください。") <> HeldRootsAnswer.Apply Then Return
        Finish(roots)
        DialogResult = DialogResult.OK
    End Sub

    ''' <summary>
    ''' 「後で」・閉じるボタン・Esc（利用者が閉じたとき）も、終えた印を付ける（繰り返し出さない。02 §2.2）。モーダルのウィンドウを DialogResult で
    ''' 閉じたとき（「後で」・Esc）は、閉じるわけが None になる。ログオフ・アプリの終了のときは何もしない（次の起動でまた出す）。
    ''' 残っていた索引のルートを消すなら確かめ、「いいえ」なら何も適用せずに閉じる（止めたまま、終えた印も付けないので、次の起動でまた出す）。
    ''' 読み込み中なら、閉じずに戻る（07 §1 の 435）。
    ''' </summary>
    Private Sub SetupForm_FormClosing(sender As Object, e As FormClosingEventArgs) Handles MyBase.FormClosing
        If _finished Then Return
        If e.CloseReason <> CloseReason.UserClosing AndAlso e.CloseReason <> CloseReason.None Then Return
        Dim none As New List(Of IndexRoot)()
        Select Case HeldRootsConfirmation.Confirm(Me, Text, HeldRootsConfirmation.Planned(AppServices.Settings.Indexing, none),
                                                  "「いいえ」なら、何も変えずに閉じ、次の起動でまたこの画面を出します（それまでは以前の索引で探せます）。")
            Case HeldRootsAnswer.Apply
                Finish(none)
            Case HeldRootsAnswer.Declined
                _finished = True
                AppServices.Log.Write(LogLevel.Info, "初回セットアップを、何も適用せずに閉じた（以前の索引のルートを消さない。索引の更新は止めたまま、次の起動でまた出す）")
            Case Else
                e.Cancel = True
        End Select
    End Sub

    ''' <summary>
    ''' 選んだルートと終えた印を設定に書いて保存し（UI スレッドの外で。失敗は保存する側が記録し、最後のウィンドウを閉じるときにも保存し直す）、
    ''' 索引のサービスへ差し替える（止めていた更新を始める。04 §4.6）。
    ''' </summary>
    Private Sub Finish(roots As List(Of IndexRoot))
        _finished = True
        Dim settings As AppSettings = AppServices.Settings
        settings.Indexing.Roots.AddRange(roots)
        settings.Indexing.SetupCompleted = True
        AppServices.Log.Write(LogLevel.Info, "初回セットアップを終えた: ルート " & roots.Count.ToString(Globalization.CultureInfo.InvariantCulture) & " 個" &
                              If(roots.Count = 0, "（後で）", "（" & String.Join("、", roots.Select(Function(root) root.Path)) & "）"))
        ' 保存は待たない（結果は見ない。失敗は保存する側が記録し、最後のウィンドウを閉じるときに保存し直す）
        AppServices.SaveSettingsAsync()
        Dim service As IndexService = AppServices.Index
        If service Is Nothing Then Return
        Try
            service.ApplySettings(settings, rescanNow:=True)
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ObjectDisposedException
            ' 索引のサービスが終了中など。設定は保存するので、次の起動で効く
            AppServices.Log.Write(LogLevel.Warning, "初回セットアップの設定を索引へ差し替えられなかった（次の起動で効く）", ex)
        End Try
    End Sub

End Class
