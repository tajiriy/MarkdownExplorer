Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging

' エクスプローラウィンドウのアドレスバーの補完（02 §5.1、M1-97）。入力中のパスの候補を、索引から UI スレッドの外で探し、アドレスバーの下に一覧で出す。
' ファイルシステムには触れない（索引にない場所は候補を出さない）。
Partial Public Class ExplorerForm

    ''' <summary>候補を探した回数（探している間に、また打ったら、古い結果を出さない）。</summary>
    Private _completionVersion As Integer

    ''' <summary>候補の一覧に一度に見せる行の数（それより多ければスクロールする）。</summary>
    Private Const CompletionRows As Integer = 12

    ''' <summary>打った・貼り付けた・消したら、少し待ってから候補を探す（入力を始めたときに入れたパスや、候補を入れたときには、ここでは探さない）。</summary>
    Private Sub AddressTextBox_TextChanged(sender As Object, e As EventArgs) Handles AddressTextBox.TextChanged
        If Not AddressTextBox.Visible OrElse Not AddressTextBox.Modified Then Return
        AddressCompletionTimer.Stop()
        AddressCompletionTimer.Start()
    End Sub

    Private Sub AddressCompletionTimer_Tick(sender As Object, e As EventArgs) Handles AddressCompletionTimer.Tick
        AddressCompletionTimer.Stop()
        UpdateAddressCompletions()
    End Sub

    ''' <summary>
    ''' 入力中のパスの候補を、索引から UI スレッドの外で探して出す（環境変数を展開し、相対の入力は表示中のフォルダから数える。隠し・システムの項目は、
    ''' 一覧で出す設定〔Ctrl+H〕のときだけ）。候補がない・索引がまだない・補完できない形なら閉じる。
    ''' </summary>
    Private Async Sub UpdateAddressCompletions()
        _completionVersion += 1
        Dim version As Integer = _completionVersion
        Dim service As IndexService = AppServices.Index
        Dim store As IndexStore = If(service Is Nothing, Nothing, service.Store)
        Dim folder As String = PaneFolder(ActivePane)
        Dim prefix As String = PathCompletion.ToAbsolutePrefix(AddressTextBox.Text, If(String.IsNullOrEmpty(folder), Nothing, folder))
        If store Is Nothing OrElse prefix Is Nothing OrElse Not AddressTextBox.Visible Then
            HideAddressCompletions(ActivePane)
            Return
        End If
        Dim includeHidden As Boolean = AppServices.Settings.Explorer.ShowHidden
        Dim items As List(Of PathCompletionItem)
        Try
            ' 索引のロックの中では集めるだけにし、並べ替えはロックの外で行う（直下が多いフォルダで、スキャン・変更の反映を待たせない）
            items = Await Task.Run(Function() store.Read(Function(index As NameIndex) PathCompletion.Collect(index, prefix, includeHidden)).Order())
        Catch ex As Exception
            ' 補完は手助けなので、探せなければ記録して、入力はそのまま続けられるようにする
            AppServices.Log.Write(LogLevel.Warning, "アドレスの候補を探せなかった: " & prefix, ex)
            Return
        End Try
        If IsDisposed OrElse version <> _completionVersion OrElse Not AddressTextBox.Visible Then Return
        ShowAddressCompletions(items)
    End Sub

    ''' <summary>候補を、アドレスバーのすぐ下に、入力欄と同じ幅で出す（何も選ばない。↓ で選ぶ）。</summary>
    Private Sub ShowAddressCompletions(items As List(Of PathCompletionItem))
        If items.Count = 0 Then
            HideAddressCompletions(ActivePane)
            Return
        End If
        AddressCompletionList.BeginUpdate()
        Try
            AddressCompletionList.Items.Clear()
            For Each item As PathCompletionItem In items
                AddressCompletionList.Items.Add(item)
            Next
        Finally
            AddressCompletionList.EndUpdate()
        End Try
        Dim origin As Point = PointToClient(AddressBarPanel.PointToScreen(New Point(0, AddressBarPanel.Height)))
        Dim border As Integer = AddressCompletionList.Height - AddressCompletionList.ClientSize.Height
        Dim height As Integer = Math.Min(items.Count, CompletionRows) * AddressCompletionList.ItemHeight + border
        AddressCompletionList.SetBounds(origin.X, origin.Y, AddressBarPanel.Width, height)
        AddressCompletionList.Visible = True
        AddressCompletionList.BringToFront()
    End Sub

    ''' <summary>候補を閉じる（探している途中の結果も出さない）。</summary>
    Private Sub HideAddressCompletions(pane As ExplorerPane)
        AddressCompletionTimer.Stop()
        _completionVersion += 1
        If AddressCompletionList.Visible Then
            ' 候補を押してフォーカスがあるまま隠すと、次のコントロール（検索ボックスなど）へ移るので、先に入力欄（入力をやめたなら一覧）へ戻す
            If AddressCompletionList.Focused Then
                If AddressTextBox.Visible Then AddressTextBox.Focus() Else pane.List.Focus()
            End If
            AddressCompletionList.Visible = False
            AddressCompletionList.Items.Clear()
        End If
    End Sub

    ''' <summary>
    ''' 候補を出しているときの、アドレスバーのキー（02 §5.1）。↑／↓ で候補を選び、Tab で選んだ候補（なければ先頭）を入力欄に入れて続けて打てるようにし
    ''' （フォルダなら「\」を足して、その中の候補を出す）、Enter で選んだ候補へ移り、Esc で候補だけを閉じる。処理したら True。
    ''' 候補の一覧にフォーカスが残ったとき（スクロールバーを押したなど）も、同じキーで扱う（入力欄へ戻す）。
    ''' </summary>
    Private Function ProcessAddressCompletionKey(keyData As Keys) As Boolean
        Dim listFocused As Boolean = AddressCompletionList.Focused
        If Not (AddressTextBox.Focused OrElse listFocused) OrElse Not AddressCompletionList.Visible OrElse AddressCompletionList.Items.Count = 0 Then Return False
        Select Case keyData
            Case Keys.Down
                AddressCompletionList.SelectedIndex = Math.Min(AddressCompletionList.SelectedIndex + 1, AddressCompletionList.Items.Count - 1)
                Return True
            Case Keys.Up
                ' 先頭より上は、選ばない（打った入力のまま）
                AddressCompletionList.SelectedIndex = Math.Max(AddressCompletionList.SelectedIndex - 1, -1)
                Return True
            Case Keys.Tab
                Dim item As PathCompletionItem = TryCast(If(AddressCompletionList.SelectedItem, AddressCompletionList.Items(0)), PathCompletionItem)
                If listFocused Then AddressTextBox.Focus()
                AcceptAddressCompletion(item)
                Return True
            Case Keys.Enter
                Dim selected As PathCompletionItem = TryCast(AddressCompletionList.SelectedItem, PathCompletionItem)
                If selected Is Nothing Then
                    ' 入力欄なら、打ったパスへ（入力欄の Enter に任せる）。一覧なら、ここで移る
                    If Not listFocused Then Return False
                Else
                    AddressTextBox.Text = selected.Path
                End If
                CommitAddress()
                Return True
            Case Keys.Escape
                HideAddressCompletions(ActivePane)
                Return True
        End Select
        Return False
    End Function

    ''' <summary>候補を入力欄に入れ、続けて打てるようにする（フォルダなら「\」を足して、その中の候補を出す）。</summary>
    Private Sub AcceptAddressCompletion(item As PathCompletionItem)
        If item Is Nothing Then Return
        AddressTextBox.Text = If(item.IsFolder, item.Path.TrimEnd("\"c) & "\", item.Path)
        AddressTextBox.SelectionStart = AddressTextBox.TextLength
        AddressTextBox.SelectionLength = 0
        If item.IsFolder Then
            UpdateAddressCompletions()
        Else
            HideAddressCompletions(ActivePane)
        End If
    End Sub

    ''' <summary>候補を押したら、そこへ移る（ファイルなら、そのフォルダを開いてファイルを選ぶ。アドレスバーで Enter を押したときと同じ）。</summary>
    Private Sub AddressCompletionList_MouseClick(sender As Object, e As MouseEventArgs) Handles AddressCompletionList.MouseClick
        Dim index As Integer = AddressCompletionList.IndexFromPoint(e.Location)
        Dim item As PathCompletionItem = If(index >= 0, TryCast(AddressCompletionList.Items(index), PathCompletionItem), Nothing)
        If item Is Nothing Then
            AddressTextBox.Focus()
            Return
        End If
        AddressTextBox.Text = item.Path
        CommitAddress()
    End Sub

    ''' <summary>候補の一覧からほかの所へ移ったら（入力欄に戻ったときを除く）、入力をやめる。</summary>
    Private Sub AddressCompletionList_Leave(sender As Object, e As EventArgs) Handles AddressCompletionList.Leave
        If Not AddressTextBox.Focused Then EndAddressEdit(ActivePane)
    End Sub

    ''' <summary>ウィンドウの大きさが変わったら、候補を閉じる（アドレスバーの位置・幅が変わるため）。</summary>
    Private Sub ExplorerForm_ResizeCompletions(sender As Object, e As EventArgs) Handles MyBase.Resize
        If AddressCompletionList IsNot Nothing AndAlso AddressCompletionList.Visible Then HideAddressCompletions(ActivePane)
    End Sub

End Class
