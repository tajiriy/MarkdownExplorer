Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Settings

' 設定ウィンドウの、設定のエクスポート／インポート（02 §10。07 §1 #182・#241。M3-45）。全般のページのボタンから呼ぶ。エクスポートは適用済みの設定を書き出し、
' インポートは読んだ値を各ページに入れるだけ（OK・適用で、ふだんの確かめを通って適用する。キャンセルすれば何も変わらない）。
Partial Class SettingsForm

    ''' <summary>全般のページのボタンを受ける（Load で 1 回）。</summary>
    Private Sub HookTransferButtons()
        AddHandler GeneralPage.ExportRequested, AddressOf GeneralPage_ExportRequested
        AddHandler GeneralPage.ImportRequested, AddressOf GeneralPage_ImportRequested
    End Sub

    ''' <summary>
    ''' 設定をエクスポートする。適用していない変更があれば、先に適用するかを確かめる（「いいえ」なら適用済みの設定を書き出す）。書くのは UI スレッドの外で。
    ''' </summary>
    Private Async Sub GeneralPage_ExportRequested(sender As Object, e As EventArgs)
        If _applying Then Return
        Try
            If SettingsPages().Any(Function(page) page.IsDirty) Then
                Select Case MessageBox.Show(Me, "適用していない変更があります。適用してからエクスポートしますか？" & vbCrLf & "（「いいえ」なら、適用済みの設定を書き出します）",
                                            Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question)
                    Case DialogResult.Yes
                        If Not Await ApplyAsync() OrElse IsDisposed Then Return
                    Case DialogResult.No
                    Case Else
                        Return
                End Select
            End If
            Dim path As String
            Using dialog As New SaveFileDialog() With {
                .Title = "設定をエクスポート",
                .Filter = "設定のファイル (*.json)|*.json|すべてのファイル (*.*)|*.*",
                .FileName = "MarkdownExplorer-settings.json",
                .OverwritePrompt = True,
                .RestoreDirectory = True}
                If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
                path = dialog.FileName
            End Using
            Dim json As String = SettingsTransfer.Export(AppServices.Settings)
            SetApplying(True)
            Try
                ' 一時ファイルに書いてから置き換える（途中で失敗しても、前のファイルを壊さない）
                Await Task.Run(Sub() TransferFile.WriteText(path, json, AppServices.Log))
            Finally
                If Not IsDisposed Then SetApplying(False)
            End Try
            AppServices.Log.Write(LogLevel.Info, "設定をエクスポートした: " & path)
            If Not IsDisposed Then MessageBox.Show(Me, "設定をエクスポートしました。" & vbCrLf & path, Text, MessageBoxButtons.OK, MessageBoxIcon.Information)
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is Security.SecurityException
            AppServices.Log.Write(LogLevel.Warning, "設定をエクスポートできなかった", ex)
            If Not IsDisposed Then MessageBox.Show(Me, "設定をエクスポートできませんでした（" & ex.Message & "）。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning)
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "設定をエクスポートする途中で想定外のエラー", ex)
            If Not IsDisposed Then MessageBox.Show(Me, "設定をエクスポートできませんでした。" & vbCrLf & vbCrLf & ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    ''' <summary>
    ''' 設定をインポートする（02 §10）。ファイルを UI スレッドの外で読み、形式の違うファイルは何も変えずに知らせる。索引のルート・除外ルールが変わるときは、
    ''' 差分（足す・外すルートと消える件数・無効にする・設定が変わるルート、除外ルールの変更）を 1 つの確かめで出し、「いいえ」なら今のまま残す。足すルートには
    ''' 追加の検査（02 §2.2）を当て、通らないものは除いて知らせる。読んだ値は各ページに入れるだけで、適用は OK・適用で行う。
    ''' </summary>
    Private Async Sub GeneralPage_ImportRequested(sender As Object, e As EventArgs)
        If _applying Then Return
        Dim path As String
        Using dialog As New OpenFileDialog() With {
            .Title = "設定をインポート",
            .Filter = "設定のファイル (*.json)|*.json|すべてのファイル (*.*)|*.*",
            .CheckFileExists = True,
            .RestoreDirectory = True}
            If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
            path = dialog.FileName
        End Using
        SetApplying(True)
        Try
            Dim json As String = Await Task.Run(Function() ReadImportFile(path))
            If IsDisposed Then Return
            Dim result As SettingsImportResult = If(json Is Nothing, New SettingsImportResult(Nothing, SettingsImportProblem.Unreadable), SettingsTransfer.Parse(json))
            If result.Problem <> SettingsImportProblem.None Then
                SetApplying(False)
                MessageBox.Show(Me, If(result.Problem = SettingsImportProblem.NotSettings,
                                       "このファイルは、設定のファイルではありません（ピンの書き出しなど、形式の違うファイルです）。何も変えませんでした。",
                                       If(result.Problem = SettingsImportProblem.TooManyRoots,
                                          "索引のルートが多すぎます（" & SettingsTransfer.MaxImportedRoots.ToString(Globalization.CultureInfo.CurrentCulture) & " 件まで）。何も変えませんでした。",
                                          "このファイルを、設定として読めませんでした。何も変えませんでした。")) & vbCrLf & path,
                                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If
            Dim imported As AppSettings = result.Settings
            Dim includeIndexing As Boolean = False
            Dim skipped As New List(Of String)()
            ' ファイルに索引の項目がなければ、索引は比べず、取り込まない（全部のルートを外す差分にしない）
            Dim changes As IndexingImportChanges = If(result.HasIndexing, SettingsTransfer.CompareIndexing(AppServices.Settings.Indexing, imported.Indexing), Nothing)
            If changes IsNot Nothing AndAlso Not changes.IsEmpty Then
                ' 足すルートの追加の検査（今の設定にないルートと、そろえられないルートの、元のパスに当てる。UI スレッドの外で。ここでは除くものを決めるだけ）。
                ' 同じルートの 2 つ目も除く
                Dim duplicates As New List(Of IndexRoot)()
                Dim rejectedRoots As New List(Of IndexRoot)()
                Dim rejected As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
                Dim toCheck As List(Of IndexRoot) = SettingsTransfer.RootsToCheck(AppServices.Settings.Indexing, imported.Indexing, duplicates)
                Dim problems As List(Of String) = Await IndexSettingsPage.CheckImportedRootsAsync(toCheck.Select(Function(item) item.Path).ToList())
                For index As Integer = 0 To toCheck.Count - 1
                    Dim root As IndexRoot = toCheck(index)
                    Dim problem As String = problems(index)
                    If problem Is Nothing Then Continue For
                    rejectedRoots.Add(root)
                    skipped.Add(root.Path & "（" & problem & "）")
                    Dim key As String = RootPath.Normalize(If(root.Path, ""))
                    If key IsNot Nothing Then rejected.Add(key)
                Next
                rejectedRoots.AddRange(duplicates)
                If IsDisposed Then Return
                Dim counts As Dictionary(Of String, RootSummary) = Await Task.Run(
                    Function() If(AppServices.Index Is Nothing, New Dictionary(Of String, RootSummary)(), AppServices.Index.GetRootSummaries()))
                If IsDisposed Then Return
                SetApplying(False)
                includeIndexing = ConfirmIndexingImport(changes, rejected, skipped, counts, AppServices.Settings.Indexing, imported.Indexing)
                SetApplying(True)
                If includeIndexing AndAlso rejectedRoots.Count > 0 Then
                    ' 拒んだルート・2 つ目を、取り込む設定から除く（参照で。書き方の同じ別のルートを巻き込まない）
                    imported.Indexing.Roots.RemoveAll(Function(root) rejectedRoots.Any(Function(item) item Is root))
                End If
            End If
            Dim merged As AppSettings = SettingsTransfer.Merge(AppServices.Settings, imported, includeIndexing)
            For Each page As ISettingsPage In SettingsPages()
                ' 索引は、差分を確かめて「はい」のときだけ（「いいえ」なら、このページの今の入力も残す）
                If page Is IndexPage AndAlso Not includeIndexing Then Continue For
                page.ImportFrom(merged)
            Next
            AppServices.Log.Write(LogLevel.Info, "設定をインポートした（まだ適用していない。索引: " & If(includeIndexing, "取り込む", "今のまま") & "）: " & path)
            SetApplying(False)
            Dim lines As New List(Of String) From {"設定を読み込みました。各ページを見直して、OK・適用を押すと適用します（キャンセルすると、読み込む前に戻ります）。"}
            If includeIndexing AndAlso skipped.Count > 0 Then lines.Add("足せないルートは除きました: " & String.Join("、", skipped))
            ' 値が変わる項目を「項目: 今 → 取り込む値」で並べる（通信に関わる項目も、知らせなしで入らないように。S-15）
            Dim itemChanges As List(Of SettingsItemChange) = SettingsTransfer.CompareItems(AppServices.Settings, imported)
            If itemChanges.Count > 0 Then
                lines.Add("")
                lines.Add("変わる項目:")
                lines.AddRange(itemChanges.Take(20).Select(Function(item) "  " & item.ToString()))
                If itemChanges.Count > 20 Then lines.Add("  ほか " & (itemChanges.Count - 20).ToString(Globalization.CultureInfo.CurrentCulture) & " 項目")
            End If
            MessageBox.Show(Me, String.Join(vbCrLf, lines), Text, MessageBoxButtons.OK, MessageBoxIcon.Information)
        Catch ex As Exception
            ' 想定外（記録して知らせる。ページは途中までしか入っていないことがあるので、キャンセルで戻せると書く。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "設定をインポートする途中で想定外のエラー: " & path, ex)
            If Not IsDisposed Then
                SetApplying(False)
                MessageBox.Show(Me, "設定をインポートできませんでした（キャンセルすると、読み込む前に戻ります）。" & vbCrLf & vbCrLf & ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error)
            End If
        Finally
            If Not IsDisposed AndAlso _applying Then SetApplying(False)
            If Not IsDisposed Then UpdateApplyButton()
        End Try
    End Sub

    ''' <summary>取り込むファイルを読む（UI スレッドの外で）。読めない・大きすぎるときは Nothing（読めなかったわけは記録する）。</summary>
    Private Shared Function ReadImportFile(path As String) As String
        Try
            Dim json As String = TransferFile.ReadText(path, TransferFile.DefaultMaxBytes)
            If json Is Nothing Then AppServices.Log.Write(LogLevel.Warning, "取り込む設定のファイルが大きすぎる: " & path)
            Return json
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is Security.SecurityException
            AppServices.Log.Write(LogLevel.Warning, "取り込む設定のファイルを読めなかった: " & path, ex)
            Return Nothing
        End Try
    End Function

    ''' <summary>
    ''' 索引の差分を 1 つの確かめで出す（既定は「いいえ」。外すルートは索引から項目が消えるため）。「はい」なら True。足せないルートは、足さないと書く。
    ''' </summary>
    Private Function ConfirmIndexingImport(changes As IndexingImportChanges, rejected As HashSet(Of String), skipped As List(Of String),
                                           counts As Dictionary(Of String, RootSummary), currentIndexing As IndexingSettings, importedIndexing As IndexingSettings) As Boolean
        Dim culture As Globalization.CultureInfo = Globalization.CultureInfo.CurrentCulture
        Dim lines As New List(Of String) From {"索引のルート・除外ルールも、読み込んだ設定に合わせますか？", ""}
        Dim added As List(Of String) = changes.AddedRoots.Where(Function(root) Not rejected.Contains(root)).ToList()
        If added.Count > 0 Then lines.Add("足すルート: " & String.Join("、", added))
        If skipped.Count > 0 Then lines.Add("足せないので除くルート: " & String.Join("、", skipped))
        If changes.RemovedRoots.Count > 0 Then
            lines.Add("外すルート（索引から消えます）: " & String.Join("、", changes.RemovedRoots.Select(
                Function(root)
                    Dim summary As RootSummary = Nothing
                    Return If(counts.TryGetValue(root, summary) AndAlso summary.Scanned, root & "（" & summary.EntryCount.ToString("N0", culture) & " 件）", root)
                End Function)))
        End If
        If changes.DisabledRoots.Count > 0 Then lines.Add("無効にするルート: " & String.Join("、", changes.DisabledRoots))
        If changes.ChangedRoots.Count > 0 Then lines.Add("設定が変わるルート: " & String.Join("、", changes.ChangedRoots))
        If changes.RulesChanged Then lines.Add("除外ルール: " & SettingsTransfer.RulesSummary(currentIndexing) & " → " & SettingsTransfer.RulesSummary(importedIndexing))
        lines.Add("")
        lines.Add("「いいえ」なら、索引のルート・除外ルールは今のまま残し、ほかの項目だけを読み込みます。")
        Return MessageBox.Show(Me, String.Join(vbCrLf, lines), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) = DialogResult.Yes
    End Function

End Class
