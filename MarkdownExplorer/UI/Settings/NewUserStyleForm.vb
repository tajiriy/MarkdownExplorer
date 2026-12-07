Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging

''' <summary>
''' 「独自スタイルを追加」のダイアログ（02 §7.8・03 §3.2。M4-75）。名前を入れると、作る場所か使えない理由を出し、OK でスタイルのフォルダにひな形から CSS を作る
''' （UI スレッドの外で、場所ごとの関所の長い順番を通す）。すでにある名前かは、開くときに渡された一覧で確かめ（打つたびにファイルを見に行かない）、作るときに
''' 同じ名前のファイルがあった・作れなかったときは、理由を出してダイアログに戻る。配置と表示文字列はデザイナにあり、ここには確かめと作る処理だけを書く。
''' </summary>
Public Class NewUserStyleForm

    ''' <summary>作る先のスタイルのフォルダ。</summary>
    Private ReadOnly _folder As String

    ''' <summary>フォルダがなければ作るか（既定のフォルダ）。</summary>
    Private ReadOnly _createFolder As Boolean

    ''' <summary>今ある独自スタイルの名前（すでにある名前を受け付けない）。</summary>
    Private ReadOnly _existing As IReadOnlyCollection(Of String)

    ''' <summary>作っている途中（閉じさせない）。</summary>
    Private _creating As Boolean

    ''' <summary>デザイナ用。</summary>
    Public Sub New()
        Me.New("C:\", False, Array.Empty(Of String)())
    End Sub

    ''' <summary>folder に作る（createFolder なら、フォルダがなければ作る）。existing は今ある名前。</summary>
    Friend Sub New(folder As String, createFolder As Boolean, existing As IReadOnlyCollection(Of String))
        InitializeComponent()
        ' 画面のフォント（02 §10、M4-12。配置が固定の画面なので、配置もフォントの比で広げる）
        UiFonts.Apply(Me, scaleLayout:=True)
        ' アプリのアイコン（03 §4、M4-15）
        Icon = AppIcons.Application
        _folder = folder
        _createFolder = createFolder
        _existing = If(existing, Array.Empty(Of String)())
        UpdateState()
    End Sub

    ''' <summary>作った独自スタイルの名前（作らなかったら Nothing）。</summary>
    Friend ReadOnly Property CreatedName As String

    ''' <summary>作ったファイルのパス（作らなかったら Nothing）。</summary>
    Friend ReadOnly Property CreatedPath As String

    Private Sub NameTextBox_TextChanged(sender As Object, e As EventArgs) Handles NameTextBox.TextChanged
        UpdateState()
    End Sub

    ''' <summary>名前を確かめ、作る場所か使えない理由を出し、OK を押せるかを決める（空のうちは、作る先のフォルダを出す）。</summary>
    Private Sub UpdateState()
        Dim name As String = NameTextBox.Text.Trim()
        Dim problem As UserStyleNameProblem = UserStyleCatalog.CheckNewName(name, _existing)
        If name.Length = 0 Then
            InfoLabel.Text = "スタイルのフォルダ: " & _folder
        ElseIf problem = UserStyleNameProblem.None Then
            InfoLabel.Text = "作るファイル: " & UserStyleCatalog.PathFor(_folder, name)
        Else
            InfoLabel.Text = UserStyleCatalog.ProblemText(problem)
        End If
        CreateButton.Enabled = Not _creating AndAlso problem = UserStyleNameProblem.None
    End Sub

    ''' <summary>OK: ひな形から作る（UI スレッドの外で）。作れたら閉じ、作れなければ理由を出して戻る。</summary>
    Private Async Sub CreateButton_Click(sender As Object, e As EventArgs) Handles CreateButton.Click
        Dim name As String = NameTextBox.Text.Trim()
        If _creating OrElse UserStyleCatalog.CheckNewName(name, _existing) <> UserStyleNameProblem.None Then Return
        Dim path As String = UserStyleCatalog.PathFor(_folder, name)
        Dim folder As String = _folder
        Dim createFolder As Boolean = _createFolder
        SetCreating(True)
        Dim problem As String = Nothing
        Try
            Dim result As GateResult(Of UserStyleCreateOutcome) = Await AppServices.PreviewReads.RunLongAsync(path, Function() UserStyleFile.Create(folder, name, createFolder), ReadGate.LongReadTimeout)
            If result.Outcome <> GateOutcome.Completed Then
                problem = "時間内に作れませんでした（後で作られることがあります）。"
            Else
                Select Case result.Value
                    Case UserStyleCreateOutcome.Created
                        AppServices.Log.Write(LogLevel.Info, "独自スタイルを作った: " & path)
                        _CreatedName = name
                        _CreatedPath = path
                    Case UserStyleCreateOutcome.FolderMissing
                        problem = "スタイルのフォルダがありません（設定のフォルダを確かめてください）: " & folder
                    Case Else
                        problem = "同じ名前のファイルがあります（一覧に出ない隠しファイルなど）。ほかの名前にしてください。"
                End Select
            End If
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            ' アクセス拒否・切断など（想定内）
            AppServices.Log.Write(LogLevel.Warning, "独自スタイルを作れなかった: " & path, ex)
            problem = "作れませんでした（" & DocumentReader.FailureText(ex, path).TrimEnd("。"c) & "）。"
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "独自スタイルを作れなかった（想定外）: " & path, ex)
            problem = "作れませんでした（ログを確認してください）。"
        End Try
        If IsDisposed Then Return
        SetCreating(False)
        If problem Is Nothing Then
            DialogResult = DialogResult.OK
            Close()
        Else
            InfoLabel.Text = problem
            If NameTextBox.CanFocus Then NameTextBox.Focus()
        End If
    End Sub

    ''' <summary>作っている間は、入力と OK・キャンセルを止める。</summary>
    Private Sub SetCreating(creating As Boolean)
        _creating = creating
        NameTextBox.Enabled = Not creating
        CancelCreateButton.Enabled = Not creating
        UpdateState()
    End Sub

    ''' <summary>作っている間は閉じない（Esc・右上の閉じるも）。</summary>
    Private Sub NewUserStyleForm_FormClosing(sender As Object, e As FormClosingEventArgs) Handles Me.FormClosing
        If _creating AndAlso e.CloseReason = CloseReason.UserClosing Then e.Cancel = True
    End Sub

End Class
