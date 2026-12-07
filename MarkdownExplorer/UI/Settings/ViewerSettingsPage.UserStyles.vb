Imports System.Threading
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Platform

' 設定ウィンドウの「ビューワ」ページの独自スタイル（02 §7.8・03 §3.2。M4-75a）。「独自スタイル」の一覧と「追加...」「編集」、「スタイルのフォルダ」の欄と
' 「参照...」「開く」。一覧は欄のフォルダから UI スレッドの外で読み（設定のフォルダと同じなら、アプリで 1 つの UserStyleService の結果を使う）、
' 「追加...」「編集」「開く」は欄のフォルダに対して、適用を待たずにすぐ行う（作ったスタイルを使うのは適用で）。スタイルのフォルダと独自スタイルは組で書く。
Partial Class ViewerSettingsPage

    ''' <summary>独自スタイルの一覧の項目。</summary>
    Private NotInheritable Class StyleItem

        Friend Sub New(name As String, text As String, selectable As Boolean)
            Me.Name = name
            Me.Text = text
            Me.Selectable = selectable
        End Sub

        ''' <summary>独自スタイルの名前（「なし」・選べない項目は Nothing）。</summary>
        Friend ReadOnly Property Name As String

        ''' <summary>一覧に出す文字。</summary>
        Friend ReadOnly Property Text As String

        ''' <summary>選べる項目か（「（読み込み中）」「（スタイルのフォルダを読めません）」は選べない）。</summary>
        Friend ReadOnly Property Selectable As Boolean

        Public Overrides Function ToString() As String
            Return Text
        End Function

    End Class

    ''' <summary>読み込んだときの独自スタイル（なしは空）と、スタイルのフォルダの欄（既定なら空）。</summary>
    Private _loadedUserStyle As String = ""
    Private _loadedStylesFolder As String = ""

    ''' <summary>このページで選んでいる独自スタイル（なしは空。一覧を読み直しても、この名前を選び直す）。</summary>
    Private _selectedUserStyle As String = ""

    ''' <summary>一覧を読んだフォルダ（読んでいなければ Nothing）と、その一覧（読めなければ Nothing）。</summary>
    Private _listedFolder As String
    Private _listedStyles As UserStyleList

    ''' <summary>一覧を読み直した回数（古い読み込みの結果を出さない）。</summary>
    Private _listVersion As Integer

    ''' <summary>最後に一覧の読み込みを始めたフォルダ（欄を離れたときに、読み直すかを決める。読み込み中でも、これと比べる）。</summary>
    Private _requestedFolder As String

    ''' <summary>一覧を入れ替えている途中（選び替えとして数えない）。</summary>
    Private _fillingStyles As Boolean

    ''' <summary>適用で独自スタイル・スタイルのフォルダが替わった（適用の後で読み直させる）。</summary>
    Private _userStyleChanged As Boolean

    ''' <summary>独自スタイルの項目を、設定から読み込む（LoadFrom から呼ぶ）。</summary>
    Private Sub LoadUserStyle(viewer As ViewerSettings)
        Dim name As String = If(viewer.UserStyle, "").Trim()
        _loadedUserStyle = If(UserStyleCatalog.CheckName(name) = UserStyleNameProblem.None, name, "")
        _loadedStylesFolder = If(UserStyleCatalog.NormalizeFolderSetting(viewer.StylesFolder), "")
        _selectedUserStyle = _loadedUserStyle
        StylesFolderTextBox.Text = _loadedStylesFolder
        ListUserStyles()
    End Sub

    ''' <summary>
    ''' 設定の独自スタイル・スタイルのフォルダ（ビューワの [Style] で変えたもの。M4-76）に合わせる。組として扱い、このページでどちらかを変えていれば両方とも
    ''' 合わせない（その選択を残す。07 §1 の 319）。合わせるときは、一覧も読み直す（[Style] から追加したものが「（読めません）」と出ないように）。
    ''' </summary>
    Private Sub SyncUserStyle()
        Dim viewer As ViewerSettings = AppServices.Settings.Viewer
        Dim name As String = If(viewer.UserStyle, "").Trim()
        If UserStyleCatalog.CheckName(name) <> UserStyleNameProblem.None Then name = ""
        Dim folder As String = If(UserStyleCatalog.NormalizeFolderSetting(viewer.StylesFolder), "")
        If String.Equals(name, _loadedUserStyle, StringComparison.Ordinal) AndAlso String.Equals(folder, _loadedStylesFolder, StringComparison.OrdinalIgnoreCase) Then Return
        Dim edited As Boolean = UserStyleDirty()
        _loadedUserStyle = name
        _loadedStylesFolder = folder
        If Not edited Then
            _loading = True
            Try
                _selectedUserStyle = name
                StylesFolderTextBox.Text = folder
            Finally
                _loading = False
            End Try
            ListUserStyles()
        End If
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>独自スタイルの項目が、読み込んだときと違うか。</summary>
    Private Function UserStyleDirty() As Boolean
        Return Not String.Equals(_selectedUserStyle, _loadedUserStyle, StringComparison.Ordinal) OrElse
               Not String.Equals(StylesFolderTextBox.Text.Trim(), _loadedStylesFolder, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>スタイルのフォルダの欄を確かめる（使えなければ、知らせて欄へ戻る）。</summary>
    Private Function ValidateUserStyle() As Boolean
        If UserStyleCatalog.NormalizeFolderSetting(StylesFolderTextBox.Text) Is Nothing Then
            ShowError("スタイルのフォルダは、ドライブか共有の絶対パス（例: C:\styles）で指定してください。空なら既定のフォルダを使います。", StylesFolderTextBox)
            Return False
        End If
        Return True
    End Function

    ''' <summary>
    ''' 独自スタイルとスタイルのフォルダを書く。どちらかをこのページで変えていれば、組で両方を書く（ほかで替えた片方と組み合わせない。07 §1 の 319）。
    ''' 既定と同じフォルダは空（既定）として書く。変えたら、移せなかった M4 までの独自 CSS のパスは消す（次の起動で移し直して、選んだ値を戻さない）。
    ''' </summary>
    Private Sub ApplyUserStyle(viewer As ViewerSettings)
        Dim folderText As String = UserStyleCatalog.NormalizeFolderSetting(StylesFolderTextBox.Text)
        Dim folderChanged As Boolean = folderText IsNot Nothing AndAlso Not String.Equals(folderText, _loadedStylesFolder, StringComparison.OrdinalIgnoreCase)
        Dim nameChanged As Boolean = Not String.Equals(_selectedUserStyle, _loadedUserStyle, StringComparison.Ordinal)
        _userStyleChanged = False
        If Not folderChanged AndAlso Not nameChanged Then Return
        Dim beforeFolder As String = viewer.StylesFolder
        Dim beforeName As String = viewer.UserStyle
        Dim folder As String = If(folderText, _loadedStylesFolder)
        viewer.StylesFolder = If(folder.Length = 0 OrElse SameFolder(folder, AppServices.Paths.StylesFolder), Nothing, folder)
        viewer.UserStyle = If(_selectedUserStyle.Length = 0, Nothing, _selectedUserStyle)
        viewer.CustomCss = Nothing
        _userStyleChanged = Not String.Equals(beforeFolder, viewer.StylesFolder, StringComparison.OrdinalIgnoreCase) OrElse
                            Not String.Equals(beforeName, viewer.UserStyle, StringComparison.Ordinal)
    End Sub

    ''' <summary>欄のフォルダ（空なら既定のフォルダ。使えない入力なら Nothing）。</summary>
    Private Function PageStylesFolder() As String
        Dim folder As String = UserStyleCatalog.NormalizeFolderSetting(StylesFolderTextBox.Text)
        If folder Is Nothing Then Return Nothing
        Return If(folder.Length = 0, AppServices.Paths.StylesFolder, folder)
    End Function

    ''' <summary>設定（適用済み）のスタイルのフォルダ。</summary>
    Private Shared Function AppliedStylesFolder() As String
        Return UserStyleCatalog.ResolveFolder(AppServices.Settings.Viewer.StylesFolder, AppServices.Paths.StylesFolder)
    End Function

    Private Shared Function SameFolder(a As String, b As String) As Boolean
        Return String.Equals(If(a, "").TrimEnd("\"c), If(b, "").TrimEnd("\"c), StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' 欄のフォルダの独自スタイルを読み直して一覧に出す（UI スレッドの外で。設定のフォルダと同じなら、サービスの結果を使う）。欄が使えない入力なら、一覧は
    ''' 今のままにする。
    ''' </summary>
    Private Async Sub ListUserStyles()
        _listVersion += 1
        Dim version As Integer = _listVersion
        Dim folder As String = PageStylesFolder()
        UpdateUserStyleButtons()
        If folder Is Nothing Then Return
        _requestedFolder = folder
        FillUserStyles(Nothing, Nothing, Nothing, loading:=True)
        Dim list As UserStyleList = Nothing
        Dim problem As String = Nothing
        Dim unreadable As String = Nothing
        Try
            If SameFolder(folder, AppliedStylesFolder()) Then
                Dim snapshot As UserStyleService.Snapshot = Await AppServices.UserStyles.GetAsync()
                list = snapshot.List
                problem = snapshot.ListProblem
                If snapshot.Style IsNot Nothing AndAlso snapshot.Style.Problem IsNot Nothing Then unreadable = snapshot.Name
            Else
                Dim result As GateResult(Of UserStyleList) = Await AppServices.PreviewReads.RunAsync(folder, Function() UserStyleCatalog.List(folder, New Win32DirectoryEnumerator(), CancellationToken.None))
                If result.Outcome = GateOutcome.Completed Then list = result.Value Else problem = "時間内に読めませんでした"
            End If
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            problem = DocumentReader.FailureText(ex, folder).TrimEnd("。"c)
        Catch ex As Exception
            ' 想定外（記録して、一覧なしで続ける。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "設定: 独自スタイルの一覧を作れなかった", ex)
            problem = "読めませんでした"
        End Try
        If IsDisposed OrElse version <> _listVersion Then Return
        _listedFolder = folder
        _listedStyles = list
        FillUserStyles(list, problem, unreadable, loading:=False)
    End Sub

    ''' <summary>
    ''' 一覧を入れ替える。「なし」と独自スタイルの名前。選んでいる名前が一覧になければ終わりに足し、読めない（一覧にない・読めなかった）ときは「（読めません）」を
    ''' 付ける。読んでいる間は「（読み込み中）」、列挙できなければ「（スタイルのフォルダを読めません）」を、選べない項目として出す。
    ''' </summary>
    Private Sub FillUserStyles(list As UserStyleList, problem As String, unreadable As String, loading As Boolean)
        _fillingStyles = True
        Try
            UserStyleComboBox.BeginUpdate()
            UserStyleComboBox.Items.Clear()
            UserStyleComboBox.Items.Add(New StyleItem(Nothing, "なし", True))
            Dim selected As Integer = 0
            If Not loading AndAlso list IsNot Nothing Then
                For Each name As String In list.Names
                    Dim failed As Boolean = String.Equals(name, unreadable, StringComparison.OrdinalIgnoreCase)
                    Dim index As Integer = UserStyleComboBox.Items.Add(New StyleItem(name, name & If(failed, "（読めません）", ""), True))
                    If String.Equals(name, _selectedUserStyle, StringComparison.OrdinalIgnoreCase) Then selected = index
                Next
            End If
            If _selectedUserStyle.Length > 0 AndAlso selected = 0 Then
                ' 一覧にない名前（ない・隠しファイル・上限を超えた分）。設定のフォルダで読めていれば、印を付けない
                Dim readable As Boolean = Not loading AndAlso unreadable Is Nothing AndAlso SameFolder(_listedFolder, AppliedStylesFolder()) AndAlso
                                          String.Equals(_selectedUserStyle, AppServices.Settings.Viewer.UserStyle, StringComparison.Ordinal)
                selected = UserStyleComboBox.Items.Add(New StyleItem(_selectedUserStyle, _selectedUserStyle & If(readable OrElse loading, "", "（読めません）"), True))
            End If
            If loading Then
                UserStyleComboBox.Items.Add(New StyleItem(Nothing, "（読み込み中）", False))
            ElseIf problem IsNot Nothing Then
                UserStyleComboBox.Items.Add(New StyleItem(Nothing, "（スタイルのフォルダを読めません: " & problem & "）", False))
            End If
            UserStyleComboBox.SelectedIndex = selected
        Finally
            UserStyleComboBox.EndUpdate()
            _fillingStyles = False
        End Try
        UpdateUserStyleButtons()
    End Sub

    ''' <summary>「追加...」「開く」は欄が使える入力のとき、「編集」は独自スタイルを選んでいるときに押せる。</summary>
    Private Sub UpdateUserStyleButtons()
        Dim folderOk As Boolean = PageStylesFolder() IsNot Nothing
        AddStyleButton.Enabled = folderOk
        OpenFolderButton.Enabled = folderOk
        EditStyleButton.Enabled = folderOk AndAlso _selectedUserStyle.Length > 0
    End Sub

    Private Sub UserStyleComboBox_SelectedIndexChanged(sender As Object, e As EventArgs) Handles UserStyleComboBox.SelectedIndexChanged
        If _fillingStyles Then Return
        Dim item As StyleItem = TryCast(UserStyleComboBox.SelectedItem, StyleItem)
        If item Is Nothing Then Return
        If Not item.Selectable Then
            ' 選べない項目（読み込み中・読めない）。前の選択に戻す
            _fillingStyles = True
            Try
                For index As Integer = 0 To UserStyleComboBox.Items.Count - 1
                    Dim candidate As StyleItem = DirectCast(UserStyleComboBox.Items(index), StyleItem)
                    If candidate.Selectable AndAlso String.Equals(If(candidate.Name, ""), _selectedUserStyle, StringComparison.OrdinalIgnoreCase) Then
                        UserStyleComboBox.SelectedIndex = index
                        Exit For
                    End If
                Next
            Finally
                _fillingStyles = False
            End Try
            Return
        End If
        _selectedUserStyle = If(item.Name, "")
        UpdateUserStyleButtons()
        If Not _loading Then RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

    Private Sub StylesFolderTextBox_TextChanged(sender As Object, e As EventArgs) Handles StylesFolderTextBox.TextChanged
        UpdateUserStyleButtons()
        If Not _loading Then RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>欄を離れた: フォルダが替わっていれば、一覧を読み直す。</summary>
    Private Sub StylesFolderTextBox_Leave(sender As Object, e As EventArgs) Handles StylesFolderTextBox.Leave
        Dim folder As String = PageStylesFolder()
        If folder IsNot Nothing AndAlso Not SameFolder(folder, _requestedFolder) Then ListUserStyles()
    End Sub

    ''' <summary>「参照...」: スタイルのフォルダを選ぶ。</summary>
    Private Sub BrowseFolderButton_Click(sender As Object, e As EventArgs) Handles BrowseFolderButton.Click
        Dim picked As String
        Try
            picked = FolderPicker.Pick(FindForm(), "スタイルのフォルダを選ぶ", PageStylesFolder())
        Catch ex As Exception When TypeOf ex Is Runtime.InteropServices.COMException OrElse TypeOf ex Is InvalidCastException
            AppServices.Log.Write(LogLevel.Warning, "スタイルのフォルダを選ぶ画面を出せなかった", ex)
            Return
        End Try
        If picked Is Nothing OrElse IsDisposed Then Return
        StylesFolderTextBox.Text = If(SameFolder(picked, AppServices.Paths.StylesFolder), "", picked)
        ListUserStyles()
    End Sub

    ''' <summary>「開く」: スタイルのフォルダをエクスプローラウィンドウで開く（既定のフォルダはなければ作る。すぐ行う）。</summary>
    Private Async Sub OpenFolderButton_Click(sender As Object, e As EventArgs) Handles OpenFolderButton.Click
        Dim folder As String = PageStylesFolder()
        If folder Is Nothing Then Return
        Try
            Dim problem As String = Await UserStyleCommands.OpenFolderAsync(folder, SameFolder(folder, AppServices.Paths.StylesFolder))
            If problem IsNot Nothing AndAlso Not IsDisposed Then MessageBox.Show(FindForm(), problem, "設定 - MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "設定: スタイルのフォルダを開けなかった", ex)
        End Try
    End Sub

    ''' <summary>「追加...」: 独自スタイルをひな形から作り、外部エディタで開く（すぐ行う）。作ったものを一覧で選ぶ（使うのは適用で）。</summary>
    Private Async Sub AddStyleButton_Click(sender As Object, e As EventArgs) Handles AddStyleButton.Click
        Dim folder As String = PageStylesFolder()
        If folder Is Nothing Then Return
        Try
            ' すでにある名前は、欄のフォルダの読み込み済みの一覧で確かめる。一覧が欄のフォルダのものでない（読み込み中・欄を替えた直後）ときは渡さず、
            ' 同じ名前のファイルがあれば、作るときの失敗（上書きしない）で知らせる（02 §7.8）
            Dim existing As IReadOnlyCollection(Of String) = If(SameFolder(folder, _listedFolder) AndAlso _listedStyles IsNot Nothing, _listedStyles.Names.ToList(), New List(Of String)())
            Dim name As String = Await UserStyleCommands.AddAsync(FindForm(), folder, SameFolder(folder, AppServices.Paths.StylesFolder), existing,
                                                                  Sub(problem) If Not IsDisposed Then MessageBox.Show(FindForm(), problem, "設定 - MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Warning))
            If name Is Nothing OrElse IsDisposed Then Return
            _selectedUserStyle = name
            ListUserStyles()
            RaiseEvent DirtyChanged(Me, EventArgs.Empty)
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "設定: 独自スタイルを追加できなかった", ex)
        End Try
    End Sub

    ''' <summary>「編集」: 選んでいる独自スタイルを外部エディタで開く（すぐ行う）。</summary>
    Private Async Sub EditStyleButton_Click(sender As Object, e As EventArgs) Handles EditStyleButton.Click
        Dim folder As String = PageStylesFolder()
        If folder Is Nothing OrElse _selectedUserStyle.Length = 0 Then Return
        Try
            Dim problem As String = Await UserStyleCommands.EditAsync(folder, _selectedUserStyle)
            If problem IsNot Nothing AndAlso Not IsDisposed Then MessageBox.Show(FindForm(), problem, "設定 - MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "設定: 独自スタイルを編集に開けなかった", ex)
        End Try
    End Sub

End Class
