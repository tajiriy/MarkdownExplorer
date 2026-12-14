Imports System.IO

' T12 の落とす先（アプリでの確かめ用。標準エクスプローラの代わり）: ファイルの一覧（CF_HDROP）を受け、落とす先のフォルダへ移す（Ctrl ならコピー）。
' 移すのは、ドロップの中ですぐ（--delay なし）か、ドロップを返した後に指定のミリ秒おいてから（標準エクスプローラは、受けた後に別のスレッドで移すことがある）。
' 許された効果・受けた効果・結果（失敗なら例外の種類とメッセージ）を記録に書く。
Friend Class TargetForm

    ''' <summary>落とされた項目を移す・写す先のフォルダ。</summary>
    Friend Property TargetFolder As String

    ''' <summary>ドロップを返してから移すまでのミリ秒（0 ならドロップの中で移す）。</summary>
    Friend Property DelayMs As Integer

    ''' <summary>移す・写してよい場所（この下の項目だけを扱う。確かめの一時フォルダの外のものを誤って落としても動かさない。Nothing なら何も動かさない）。</summary>
    Friend Property AllowedRoot As String

    Private _pendingPaths As String()
    Private _pendingEffect As DragDropEffects

    Private Sub DropLabel_DragEnter(sender As Object, e As DragEventArgs) Handles DropLabel.DragEnter
        e.Effect = ChooseEffect(e)
        AppendLog("DragEnter: 許された効果=" & e.AllowedEffect.ToString() & " → " & e.Effect.ToString())
    End Sub

    Private Sub DropLabel_DragOver(sender As Object, e As DragEventArgs) Handles DropLabel.DragOver
        e.Effect = ChooseEffect(e)
    End Sub

    Private Sub DropLabel_DragDrop(sender As Object, e As DragEventArgs) Handles DropLabel.DragDrop
        Dim effect As DragDropEffects = ChooseEffect(e)
        Dim paths As String() = TryCast(e.Data.GetData(DataFormats.FileDrop), String())
        If paths Is Nothing Then
            AppendLog("落とされたが、ファイルの一覧がない")
            e.Effect = DragDropEffects.None
            Return
        End If
        AppendLog("落とされた: " & effect.ToString() & "（" & String.Join("、", paths) & "）")
        e.Effect = effect
        If DelayMs <= 0 Then
            Transfer(paths, effect)
        Else
            _pendingPaths = paths
            _pendingEffect = effect
            DelayTimer.Interval = DelayMs
            DelayTimer.Start()
        End If
    End Sub

    Private Sub DelayTimer_Tick(sender As Object, e As EventArgs) Handles DelayTimer.Tick
        DelayTimer.Stop()
        AppendLog("ドロップを返してから " & DelayMs.ToString(Globalization.CultureInfo.InvariantCulture) & " ms おいて移す")
        Transfer(_pendingPaths, _pendingEffect)
    End Sub

    ''' <summary>受ける効果: ファイルの一覧があり、Ctrl でコピーを許されていればコピー、移動を許されていれば移動、コピーだけならコピー、リンクだけならリンク。</summary>
    Private Shared Function ChooseEffect(e As DragEventArgs) As DragDropEffects
        If Not e.Data.GetDataPresent(DataFormats.FileDrop) Then Return DragDropEffects.None
        Dim control As Boolean = (e.KeyState And 8) <> 0
        If control AndAlso (e.AllowedEffect And DragDropEffects.Copy) <> 0 Then Return DragDropEffects.Copy
        If (e.AllowedEffect And DragDropEffects.Move) <> 0 Then Return DragDropEffects.Move
        If (e.AllowedEffect And DragDropEffects.Copy) <> 0 Then Return DragDropEffects.Copy
        If (e.AllowedEffect And DragDropEffects.Link) <> 0 Then Return DragDropEffects.Link
        Return DragDropEffects.None
    End Function

    Private Sub Transfer(paths As String(), effect As DragDropEffects)
        ' 扱ってよい場所を決めずに起動したら、何も動かさない（確かめの一時フォルダの外のものを誤って落としても動かさない）
        If AllowedRoot Is Nothing Then
            AppendLog("--only <フォルダ> で起動していないので、移さない・写さない")
            Return
        End If
        For Each path As String In paths
            Dim destination As String = IO.Path.Combine(TargetFolder, IO.Path.GetFileName(path.TrimEnd("\"c)))
            If Not path.StartsWith(AllowedRoot.TrimEnd("\"c) & "\", StringComparison.OrdinalIgnoreCase) Then
                AppendLog("許された場所の外なので扱わない: " & path)
                Continue For
            End If
            Try
                Select Case effect
                    Case DragDropEffects.Move
                        If Directory.Exists(path) Then Directory.Move(path, destination) Else File.Move(path, destination)
                        AppendLog("移した: " & path & " → " & destination)
                    Case DragDropEffects.Copy
                        CopyItem(path, destination)
                        AppendLog("写した: " & path & " → " & destination)
                    Case Else
                        AppendLog("リンクは作らない（記録だけ）: " & path)
                End Select
            Catch ex As IOException
                AppendLog("失敗: " & path & ": " & ex.GetType().Name & ": " & ex.Message)
            Catch ex As UnauthorizedAccessException
                AppendLog("失敗: " & path & ": " & ex.GetType().Name & ": " & ex.Message)
            End Try
        Next
    End Sub

    Private Shared Sub CopyItem(source As String, destination As String)
        If File.Exists(source) Then
            File.Copy(source, destination)
            Return
        End If
        Directory.CreateDirectory(destination)
        For Each child As String In Directory.GetFileSystemEntries(source)
            CopyItem(child, IO.Path.Combine(destination, IO.Path.GetFileName(child)))
        Next
    End Sub

    Private Sub AppendLog(text As String)
        LogBox.AppendText(text & vbCrLf)
        Console.WriteLine(text)
    End Sub

End Class
