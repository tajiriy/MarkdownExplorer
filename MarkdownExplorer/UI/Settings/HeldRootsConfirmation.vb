Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Settings

''' <summary>確かめた結果（<see cref="HeldRootsConfirmation.Confirm"/>）。</summary>
Friend Enum HeldRootsAnswer
    ''' <summary>消えるルートがない（止めていない・以前のルートがない）か、「はい」を選んだ。適用してよい。</summary>
    Apply
    ''' <summary>「いいえ」を選んだ。適用しない。</summary>
    Declined
    ''' <summary>索引をまだ読み込んでいる（以前のルートが分からない）。知らせた。適用しない。</summary>
    Loading
End Enum

''' <summary>
''' 索引の更新を止めている間（ルートの設定が不確かなとき。04 §4.6）の適用で、以前の索引にあったルートの項目を消す前に確かめる
''' （設定ウィンドウ・初回セットアップ。02 §2.2、07 §4 の 5、M4-189）。設定ファイルだけを失ったときなどに、元のルートの索引を黙って消さないため。
''' </summary>
Friend NotInheritable Class HeldRootsConfirmation

    ''' <summary>確かめで、パスを並べる数の上限（超えた分は「ほか N 個」）。</summary>
    Private Const ListedRoots As Integer = 10

    Private Sub New()
    End Sub

    ''' <summary>
    ''' indexing を適用したら消えるルートがあれば、パスと件数を出して確かめる（既定は「いいえ」）。読み込み終える前なら、知らせて <see cref="HeldRootsAnswer.Loading"/>。
    ''' declineHint は「いいえ」を選んだらどうなるか（画面ごとに違う）。
    ''' </summary>
    Friend Shared Function Confirm(owner As IWin32Window, title As String, indexing As IndexingSettings, declineHint As String) As HeldRootsAnswer
        Dim service As IndexService = AppServices.Index
        If service Is Nothing Then Return HeldRootsAnswer.Apply
        Dim removed As IReadOnlyList(Of SnapshotRoot) = service.HeldRootRemovals(indexing)
        If removed Is Nothing Then
            MessageBox.Show(owner, "索引を読み込んでいます。読み込み終えてから、もう一度押してください。", title, MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return HeldRootsAnswer.Loading
        End If
        If removed.Count = 0 Then Return HeldRootsAnswer.Apply
        Dim culture As Globalization.CultureInfo = Globalization.CultureInfo.CurrentCulture
        Dim total As Long = removed.Sum(Function(root) CLng(Math.Max(0, root.EntryCount)))
        Dim lines As New List(Of String) From {
            String.Format(culture, "以前の索引にあったルート {0:N0} 個の項目（{1:N0} 件）を索引から消します（ファイルは消しません）。", removed.Count, total)}
        For Each root As SnapshotRoot In removed.Take(ListedRoots)
            lines.Add(String.Format(culture, "・{0}（{1:N0} 件）", root.Path, root.EntryCount))
        Next
        If removed.Count > ListedRoots Then lines.Add(String.Format(culture, "・ほか {0:N0} 個", removed.Count - ListedRoots))
        lines.Add("")
        lines.Add("設定ファイルを失ったときなど、これらのルートを残したいなら「いいえ」を選んでください。" & declineHint)
        lines.Add("消してよいですか？")
        Dim answer As DialogResult = MessageBox.Show(owner, String.Join(vbCrLf, lines), title, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)
        AppServices.Log.Write(LogLevel.Info, String.Format(Globalization.CultureInfo.InvariantCulture, "止めている間の適用で、以前の索引のルート {0} 個を消すかを確かめた: {1}",
                                                           removed.Count, If(answer = DialogResult.Yes, "はい", "いいえ")))
        Return If(answer = DialogResult.Yes, HeldRootsAnswer.Apply, HeldRootsAnswer.Declined)
    End Function

    ''' <summary>indexing の写しに roots を足したもの（適用する前に、消えるルートを求めるため。設定そのものは変えない）。</summary>
    Friend Shared Function Planned(indexing As IndexingSettings, roots As IEnumerable(Of IndexRoot)) As IndexingSettings
        Dim holder As New AppSettings With {.Indexing = indexing}
        Dim copy As IndexingSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(holder)).Indexing
        copy.Roots.AddRange(roots)
        Return copy
    End Function

End Class
