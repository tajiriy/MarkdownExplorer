Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.QuickAccess

' エクスプローラウィンドウの、ピンのエクスポート／インポート（02 §4.2。07 §1 #182・#242。M3-46）。サイドバーのピン留めの節の右クリックから呼ぶ。
' インポートは今のピンに足すだけ（足し方は Core の PinImportPlan）。ファイルの読み書き・表記の読み替え・app.db は UI スレッドの外で行い、サイドバーは
' ピンの変更の知らせで読み直す。
Partial Public Class ExplorerForm

    ''' <summary>ピンのエクスポート・インポートの途中（重ねない）。</summary>
    Private _transferringPins As Boolean

    ''' <summary>ピンをエクスポートする（グループの順と折りたたみ、ピンの場所・順・別名を JSON で書く）。</summary>
    Private Async Sub ExportPinsMenuItem_Click(sender As Object, e As EventArgs) Handles ExportPinsMenuItem.Click
        Dim pins As PinStore = _watchedPins
        If pins Is Nothing OrElse _transferringPins Then Return
        Dim path As String
        Using dialog As New SaveFileDialog() With {
            .Title = "ピンをエクスポート",
            .Filter = "ピンのファイル (*.json)|*.json|すべてのファイル (*.*)|*.*",
            .FileName = "MarkdownExplorer-pins.json",
            .OverwritePrompt = True,
            .RestoreDirectory = True}
            If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
            path = dialog.FileName
        End Using
        _transferringPins = True
        Try
            Dim count As Integer = Await Task.Run(
                Function()
                    Dim export As PinExport = pins.Export()
                    TransferFile.WriteText(path, PinExportSerializer.Serialize(export), AppServices.Log)
                    Return export.Groups.Sum(Function(group) group.Pins.Count)
                End Function)
            AppServices.Log.Write(LogLevel.Info, "ピンをエクスポートした（" & count.ToString(Globalization.CultureInfo.InvariantCulture) & " 件）: " & path)
            If Not IsDisposed Then MessageLabel.Text = String.Format(Globalization.CultureInfo.CurrentCulture, "ピンをエクスポートしました（{0:N0} 件）: {1}", count, path)
        Catch ex As Exception
            ' 書けない（権限・使用中など）・app.db を読めない。記録して知らせる（Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Warning, "ピンをエクスポートできなかった: " & path, ex)
            If Not IsDisposed Then MessageBox.Show(Me, "ピンをエクスポートできませんでした（" & ex.Message & "）。" & vbCrLf & path, "MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        Finally
            _transferringPins = False
        End Try
    End Sub

    ''' <summary>
    ''' ピンをインポートする（今のピンに足す）。ファイルを読み、足すピンのパスをそろえ、足すものを決めるまでを UI スレッドの外で行い、足す数を確かめてから
    ''' 足す。読めない・形式の違うファイルと、足すものがないときは、何も変えずに知らせる。
    ''' </summary>
    Private Async Sub ImportPinsMenuItem_Click(sender As Object, e As EventArgs) Handles ImportPinsMenuItem.Click
        Dim pins As PinStore = _watchedPins
        If pins Is Nothing OrElse _transferringPins Then Return
        Dim path As String
        Using dialog As New OpenFileDialog() With {
            .Title = "ピンをインポート",
            .Filter = "ピンのファイル (*.json)|*.json|すべてのファイル (*.*)|*.*",
            .CheckFileExists = True,
            .RestoreDirectory = True}
            If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
            path = dialog.FileName
        End Using
        _transferringPins = True
        Try
            Dim preview As Tuple(Of PinImportFile, PreparedPinImport, PinImportPlan) = Await Task.Run(Function() PreviewPinImport(path, pins))
            If IsDisposed Then Return
            Dim file As PinImportFile = preview.Item1
            If file.Problem <> PinImportProblem.None Then
                MessageBox.Show(Me, If(file.Problem = PinImportProblem.NotPins,
                                       "このファイルは、ピンの書き出しではありません（設定の書き出しなど、形式の違うファイルです）。何も変えませんでした。",
                                       "このファイルを、ピンとして読めませんでした（" & file.Message & "）。何も変えませんでした。") & vbCrLf & path,
                                "MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If
            Dim prepared As PreparedPinImport = preview.Item2
            Dim plan As PinImportPlan = preview.Item3
            If plan.IsEmpty Then
                Dim empty As New List(Of String) From {"足すピンはありません" & AlreadyPinnedNote(plan.AlreadyPinnedCount, "もうピン留めしています") & "。"}
                empty.AddRange(InvalidPinNote(prepared.InvalidCount))
                MessageBox.Show(Me, String.Join(vbCrLf, empty),
                                "MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Information)
                Return
            End If
            Dim lines As New List(Of String) From {
                PinImportCounts(plan.PinCount, plan.NewGroupCount) & "足します" & AlreadyPinnedNote(plan.AlreadyPinnedCount, "もうピン留めしているので足しません") & "。"}
            lines.AddRange(InvalidPinNote(prepared.InvalidCount))
            lines.Add("")
            lines.Add("足しますか？")
            If MessageBox.Show(Me, String.Join(vbCrLf, lines), "ピンをインポート", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) <> DialogResult.OK Then Return
            ' 確かめている間に、ほかのウィンドウでピン・グループが変わっていても、書き込みのロックを取った後の状態で足し方を決め直す
            Dim done As PinImportPlan = Await Task.Run(Function() pins.Import(prepared.Export, replace:=False))
            AppServices.Log.Write(LogLevel.Info, "ピンをインポートした（ピン " & done.PinCount.ToString(Globalization.CultureInfo.InvariantCulture) & " 件、グループ " &
                                                 done.NewGroupCount.ToString(Globalization.CultureInfo.InvariantCulture) & " 個）: " & path)
            If IsDisposed Then Return
            MessageLabel.Text = If(done.IsEmpty, "足すピンはありませんでした（ほかのウィンドウでピン留めしていました）", PinImportCounts(done.PinCount, done.NewGroupCount) & "足しました")
        Catch ex As Exception
            ' app.db に書けなかった（使用中など）・想定外。記録して知らせる（Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Warning, "ピンをインポートできなかった: " & path, ex)
            If Not IsDisposed Then MessageBox.Show(Me, "ピンをインポートできませんでした（" & ex.Message & "）。" & vbCrLf & path, "MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        Finally
            _transferringPins = False
        End Try
    End Sub

    ''' <summary>
    ''' 取り込むファイルを読み、足すピンのパスを索引の表記にそろえ、今のピンに足すものを決める（UI スレッドの外で）。読めないときは、そのわけを記録して
    ''' <see cref="PinImportProblem.Unreadable"/> を返す（そのとき、ほかの 2 つは Nothing）。
    ''' </summary>
    Private Shared Function PreviewPinImport(path As String, pins As PinStore) As Tuple(Of PinImportFile, PreparedPinImport, PinImportPlan)
        Dim json As String
        Try
            json = TransferFile.ReadText(path, TransferFile.DefaultMaxBytes)
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is Security.SecurityException
            AppServices.Log.Write(LogLevel.Warning, "取り込むピンのファイルを読めなかった: " & path, ex)
            Return Tuple.Create(New PinImportFile(Nothing, PinImportProblem.Unreadable, ex.Message), CType(Nothing, PreparedPinImport), CType(Nothing, PinImportPlan))
        End Try
        If json Is Nothing Then
            AppServices.Log.Write(LogLevel.Warning, "取り込むピンのファイルが大きすぎる: " & path)
            Return Tuple.Create(New PinImportFile(Nothing, PinImportProblem.Unreadable, "ファイルが大きすぎます"), CType(Nothing, PreparedPinImport), CType(Nothing, PinImportPlan))
        End If
        Dim file As PinImportFile = PinTransfer.Parse(json)
        If file.Problem <> PinImportProblem.None Then
            AppServices.Log.Write(LogLevel.Warning, "取り込むピンのファイルの形式が違う（" & file.Problem.ToString() & If(file.Message Is Nothing, "", ": " & file.Message) & "）: " & path)
            Return Tuple.Create(file, CType(Nothing, PreparedPinImport), CType(Nothing, PinImportPlan))
        End If
        Dim prepared As PreparedPinImport = PinTransfer.Prepare(file.Export, AddressOf AppServices.ResolveNotation)
        Return Tuple.Create(file, prepared, PinImportPlan.Create(pins.GetGroups(), prepared.Export))
    End Function

    ''' <summary>「n 件のピンと m 個のグループを」（0 のほうは書かない）。</summary>
    Private Shared Function PinImportCounts(pinCount As Integer, groupCount As Integer) As String
        Dim culture As Globalization.CultureInfo = Globalization.CultureInfo.CurrentCulture
        Dim parts As New List(Of String)()
        If pinCount > 0 Then parts.Add(String.Format(culture, "{0:N0} 件のピン", pinCount))
        If groupCount > 0 Then parts.Add(String.Format(culture, "{0:N0} 個のグループ", groupCount))
        Return String.Join("と ", parts) & "を"
    End Function

    ''' <summary>「（k 件は、…）」（もうピン留めしているピンがなければ空）。</summary>
    Private Shared Function AlreadyPinnedNote(count As Integer, text As String) As String
        If count = 0 Then Return ""
        Return String.Format(Globalization.CultureInfo.CurrentCulture, "（{0:N0} 件は、{1}）", count, text)
    End Function

    ''' <summary>使えないパスなので飛ばすピンの知らせ（なければ空）。</summary>
    Private Shared Function InvalidPinNote(count As Integer) As List(Of String)
        Dim notes As New List(Of String)()
        If count > 0 Then
            notes.Add(String.Format(Globalization.CultureInfo.CurrentCulture, "使えないパス（絶対パスでない、\\?\ 付きなど）のピン {0:N0} 件は飛ばします。", count))
        End If
        Return notes
    End Function

End Class
