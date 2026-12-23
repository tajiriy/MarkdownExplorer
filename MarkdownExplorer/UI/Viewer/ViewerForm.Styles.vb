Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Settings

' ビューワのツールバーの [Style]（「スタイル」。03 §2、02 §7.8。M4-76）。スタイル（読みやすさ重視・GitHub）と独自スタイルを選ぶと、すぐに開いているすべての
' プレビュー・ビューワに効かせて保存し（[Theme] と同じ。07 §1 の 319）、設定ウィンドウのビューワのページに知らせる。独自スタイルの一覧はアプリで 1 つの
' UserStyleService の結果で、名前の項目はデータによって数が変わるので、メニューを開くたびに作る。独自スタイルの編集・追加・フォルダを開くも、ここから行う。
Partial Class ViewerForm

    ''' <summary>メニューを開くたびに作る独自スタイルの項目（名前・読み込み中・読めない）。</summary>
    Private ReadOnly _userStyleItems As New List(Of ToolStripItem)()

    ''' <summary>メニューを開いた回数（古い読み込みの結果で出し直さない）。</summary>
    Private _styleMenuVersion As Integer

    Private Sub StyleButton_DropDownOpening(sender As Object, e As EventArgs) Handles StyleButton.DropDownOpening
        Dim style As MarkdownStyle = AppServices.Settings.Viewer.Style
        StyleReadableItem.Checked = style = MarkdownStyle.Readable
        StyleGitHubItem.Checked = style = MarkdownStyle.GitHub
        ' 手元の一覧ですぐ出し、見張っていない・まだ読んでいないなら読み直して出し直す（02 §7.8）
        FillUserStyleItems(AppServices.UserStyles.Current)
        RefreshUserStyleItems()
    End Sub

    ''' <summary>独自スタイルを読み（見張っていなければ読み直し）、メニューが開いていれば出し直す。</summary>
    Private Async Sub RefreshUserStyleItems()
        _styleMenuVersion += 1
        Dim version As Integer = _styleMenuVersion
        Try
            Dim loading As Task(Of UserStyleService.Snapshot) = AppServices.UserStyles.GetAsync(refreshIfUnwatched:=True)
            Dim snapshot As UserStyleService.Snapshot = Await loading
            If IsDisposed OrElse version <> _styleMenuVersion OrElse Not StyleButton.DropDown.Visible Then Return
            FillUserStyleItems(snapshot)
        Catch ex As Exception
            ' 想定外（記録して、手元の一覧のままにする。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 独自スタイルの一覧を読めなかった", ex)
        End Try
    End Sub

    ''' <summary>
    ''' 独自スタイルの項目を作り直す（「独自スタイルなし」の後ろ）。選んでいる名前に印を付け、一覧になければ終わりに足す。読めなかった名前には「（読めません）」を
    ''' 付ける。まだ読んでいなければ「（読み込み中）」、列挙できなければ「（スタイルのフォルダを読めません）」を、押せない項目として出す。名前の <c>&amp;</c> は
    ''' アクセスキーにしない。
    ''' </summary>
    Private Sub FillUserStyleItems(snapshot As UserStyleService.Snapshot)
        For Each item As ToolStripItem In _userStyleItems
            StyleButton.DropDownItems.Remove(item)
            item.Dispose()
        Next
        _userStyleItems.Clear()
        Dim selected As String = SelectedUserStyleName()
        UserStyleNoneItem.Checked = selected Is Nothing
        UserStyleEditItem.Enabled = selected IsNot Nothing
        UserStyleCssItem.Enabled = selected IsNot Nothing
        Dim items As New List(Of ToolStripItem)()
        If snapshot Is Nothing Then
            items.Add(New ToolStripMenuItem("（読み込み中）") With {.Enabled = False})
        Else
            Dim failed As String = If(snapshot.Style IsNot Nothing AndAlso snapshot.Style.Problem IsNot Nothing, snapshot.Name, Nothing)
            Dim listed As Boolean = False
            If snapshot.List IsNot Nothing Then
                For Each name As String In snapshot.List.Names
                    Dim isSelected As Boolean = String.Equals(name, selected, StringComparison.OrdinalIgnoreCase)
                    listed = listed OrElse isSelected
                    items.Add(UserStyleItem(name, isSelected, String.Equals(name, failed, StringComparison.OrdinalIgnoreCase)))
                Next
            End If
            ' 一覧にない名前（ない・隠しファイル・上限を超えた分）。読めていれば印を付けない。手元の一覧がほかの選択のもの（読み直しの前）なら、印を付けない
            Dim forSelected As Boolean = String.Equals(snapshot.Name, selected, StringComparison.Ordinal)
            If selected IsNot Nothing AndAlso Not listed Then items.Add(UserStyleItem(selected, True, forSelected AndAlso (failed IsNot Nothing OrElse snapshot.Style Is Nothing)))
            If snapshot.ListProblem IsNot Nothing Then items.Add(New ToolStripMenuItem("（スタイルのフォルダを読めません）") With {.Enabled = False})
        End If
        Dim index As Integer = StyleButton.DropDownItems.IndexOf(UserStyleNoneItem) + 1
        For Each item As ToolStripItem In items
            StyleButton.DropDownItems.Insert(index, item)
            index += 1
            _userStyleItems.Add(item)
        Next
    End Sub

    ''' <summary>独自スタイルの名前の項目（名前は Tag に持つ）。</summary>
    Private Function UserStyleItem(name As String, isSelected As Boolean, unreadable As Boolean) As ToolStripMenuItem
        Dim item As New ToolStripMenuItem(name.Replace("&", "&&") & If(unreadable, "（読めません）", "")) With {.Tag = name, .Checked = isSelected}
        AddHandler item.Click, AddressOf UserStyleItem_Click
        Return item
    End Function

    ''' <summary>設定で選んでいる独自スタイルの名前（なし・使えない名前なら Nothing）。</summary>
    Private Shared Function SelectedUserStyleName() As String
        Dim name As String = If(AppServices.Settings.Viewer.UserStyle, "").Trim()
        Return If(UserStyleCatalog.CheckName(name) = UserStyleNameProblem.None, name, Nothing)
    End Function

    ''' <summary>設定（適用済み）のスタイルのフォルダ。</summary>
    Private Shared Function AppliedStylesFolder() As String
        Return UserStyleCatalog.ResolveFolder(AppServices.Settings.Viewer.StylesFolder, AppServices.Paths.StylesFolder)
    End Function

    Private Shared Function IsDefaultStylesFolder(folder As String) As Boolean
        Return String.Equals(folder.TrimEnd("\"c), AppServices.Paths.StylesFolder.TrimEnd("\"c), StringComparison.OrdinalIgnoreCase)
    End Function

    Private Sub StyleReadableItem_Click(sender As Object, e As EventArgs) Handles StyleReadableItem.Click
        ChangeStyle(MarkdownStyle.Readable)
    End Sub

    Private Sub StyleGitHubItem_Click(sender As Object, e As EventArgs) Handles StyleGitHubItem.Click
        ChangeStyle(MarkdownStyle.GitHub)
    End Sub

    Private Sub UserStyleNoneItem_Click(sender As Object, e As EventArgs) Handles UserStyleNoneItem.Click
        ChangeUserStyle(Nothing)
    End Sub

    Private Sub UserStyleItem_Click(sender As Object, e As EventArgs)
        Dim item As ToolStripMenuItem = TryCast(sender, ToolStripMenuItem)
        If item IsNot Nothing Then ChangeUserStyle(TryCast(item.Tag, String))
    End Sub

    ''' <summary>
    ''' 本文のスタイルを替えて保存する（02 §7.8）。開いているエクスプローラ（プレビュー）とビューワのすべてのページへ送り（ページごとのメッセージなので配る）、
    ''' 設定ウィンドウのビューワのページに知らせる。
    ''' </summary>
    Private Async Sub ChangeStyle(style As MarkdownStyle)
        Try
            If IsDisposed OrElse AppServices.Settings.Viewer.Style = style Then Return
            AppServices.Settings.Viewer.Style = style
            For Each window As Form In Application.OpenForms.Cast(Of Form)().ToList()
                Try
                    Dim explorer As ExplorerForm = TryCast(window, ExplorerForm)
                    If explorer IsNot Nothing Then explorer.ViewerSettingsChanged(False, False)
                    Dim viewerWindow As ViewerForm = TryCast(window, ViewerForm)
                    If viewerWindow IsNot Nothing Then viewerWindow.ViewerSettingsChanged(False, False, False, False)
                Catch ex As Exception
                    ' 想定外（記録して、ほかのウィンドウには効かせる。保存すれば、開き直したときに効く）
                    AppServices.Log.Write(LogLevel.Error, "ビューワ: スタイルを、開いているウィンドウへ渡せなかった", ex)
                End Try
            Next
            AppServices.NotifyViewerThemeChanged()
            AppServices.Log.Write(LogLevel.Info, "ビューワ: スタイルを変えた: " & style.ToString())
            Await SaveStyleSettingsAsync("スタイル")
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: スタイルを変えられなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "スタイルを変えられませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>
    ''' 独自スタイルを替えて保存する（name が Nothing ならなし。02 §7.8）。読み直させ（替わったら、開いているプレビュー・ビューワへ配られる）、設定ウィンドウの
    ''' ビューワのページに知らせる。
    ''' </summary>
    Private Async Sub ChangeUserStyle(name As String)
        Try
            If IsDisposed OrElse String.Equals(SelectedUserStyleName(), name, StringComparison.Ordinal) Then Return
            AppServices.Settings.Viewer.UserStyle = name
            ' 移せなかった M4 までの独自 CSS のパスは消す（次の起動で移し直して、選んだ値を戻さない）
            AppServices.Settings.Viewer.CustomCss = Nothing
            AppServices.NotifyViewerThemeChanged()
            AppServices.Log.Write(LogLevel.Info, "ビューワ: 独自スタイルを変えた: " & If(name, "（なし）"))
            ' 先に保存する（読み直しは配るためのもので、保存とは別。場所が遅くても、選んだ値を残す）
            Await SaveStyleSettingsAsync("独自スタイル")
            Await AppServices.UserStyles.RefreshAsync()
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 独自スタイルを変えられなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "独自スタイルを変えられませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>設定を UI スレッドの外で保存し、できなければステータスバーに出す（[Theme] と同じ。設定が壊れていた回は保存しない）。</summary>
    Private Async Function SaveStyleSettingsAsync(what As String) As Task
        Dim saved As Boolean = Await AppServices.SaveSettingsAsync()
        If Not saved AndAlso Not IsDisposed Then
            MessageLabel.PlainText = If(AppServices.AutoSaveSuppressed,
                                   "設定が壊れていたため、この回は" & what & "を保存しません（設定ウィンドウで適用すると保存されます）",
                                   what & "を保存できませんでした（次に起動したときは、元に戻ります）")
        End If
    End Function

    ''' <summary>「独自スタイルを編集...」: 選んでいる独自スタイルをスタイルエディタで開く（02 §7.8.1。M4-140）。</summary>
    Private Async Sub UserStyleEditItem_Click(sender As Object, e As EventArgs) Handles UserStyleEditItem.Click
        Dim name As String = SelectedUserStyleName()
        If name Is Nothing Then Return
        Try
            Await StyleEditorForm.OpenAsync(Me, AppliedStylesFolder(), name)
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 独自スタイルをスタイルエディタで開けなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "独自スタイルをスタイルエディタで開けませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>「CSS をエディタで開く」: 選んでいる独自スタイルのファイルを外部エディタで開く（02 §7.8。M4-142）。開けなければステータスバーに出す。</summary>
    Private Async Sub UserStyleCssItem_Click(sender As Object, e As EventArgs) Handles UserStyleCssItem.Click
        Dim name As String = SelectedUserStyleName()
        If name Is Nothing Then Return
        Try
            Dim problem As String = Await UserStyleCommands.OpenCssAsync(AppliedStylesFolder(), name)
            If problem IsNot Nothing AndAlso Not IsDisposed Then MessageLabel.PlainText = problem
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 独自スタイルを外部エディタで開けなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "独自スタイルを外部エディタで開けませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>「独自スタイルを追加...」: ひな形か見本から作ってスタイルエディタで開き、すぐ使う（選んで保存する）。</summary>
    Private Async Sub UserStyleAddItem_Click(sender As Object, e As EventArgs) Handles UserStyleAddItem.Click
        Try
            Dim folder As String = AppliedStylesFolder()
            Dim current As UserStyleService.Snapshot = AppServices.UserStyles.Current
            Dim existing As IReadOnlyCollection(Of String) =
                If(current IsNot Nothing AndAlso current.List IsNot Nothing AndAlso IsSameFolder(current.Folder, folder), current.List.Names.ToList(), New List(Of String)())
            Dim name As String = Await UserStyleCommands.AddAsync(Me, folder, IsDefaultStylesFolder(folder), existing)
            If name Is Nothing OrElse IsDisposed Then Return
            ChangeUserStyle(name)
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 独自スタイルを追加できなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "独自スタイルを追加できませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>「スタイルのフォルダを開く」: エクスプローラウィンドウで開く（既定のフォルダはなければ作る）。</summary>
    Private Async Sub UserStyleFolderItem_Click(sender As Object, e As EventArgs) Handles UserStyleFolderItem.Click
        Try
            Dim folder As String = AppliedStylesFolder()
            Dim problem As String = Await UserStyleCommands.OpenFolderAsync(folder, IsDefaultStylesFolder(folder))
            If problem IsNot Nothing AndAlso Not IsDisposed Then MessageLabel.PlainText = problem
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: スタイルのフォルダを開けなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "スタイルのフォルダを開けませんでした（ログを確認してください）"
        End Try
    End Sub

    Private Shared Function IsSameFolder(a As String, b As String) As Boolean
        Return String.Equals(If(a, "").TrimEnd("\"c), If(b, "").TrimEnd("\"c), StringComparison.OrdinalIgnoreCase)
    End Function

End Class
