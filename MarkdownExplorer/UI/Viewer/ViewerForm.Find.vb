Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Core.Viewer
Imports MarkdownExplorer.Platform

' ビューワのページ内検索（02 §7.4・03 §5.2。M2-47）と、本文検索から開いたときの強調（02 §3.9。M3-09）。検索のバー、照合、一致の移動、強調の付け外し。
' 初期化子のあるフィールド（_findMatches・_bodyMatches）は、初期化の順を変えないよう ViewerForm.vb に置く。
Partial Class ViewerForm

    ' ---- ページ内検索（02 §7.4・03 §5.2。M2-47） ----

    ''' <summary>照合に使う本文の文字（本文ごと。まだ受け取っていなければ Nothing）。</summary>
    Private _find As PageFind

    ''' <summary>本文の文字を頼んで待っている本文の番号（待っていなければ 0）と、届いたときの照合のしかた。</summary>
    Private _findWaiting As Integer
    Private _findPendingScroll As Boolean
    Private _findPendingKeep As Boolean

    ''' <summary>照合を始めた回数（古い照合の結果は出さない）。</summary>
    Private _findVersion As Integer

    ''' <summary>本文（Markdown）を出している（知らせを出しているときは False。検索するものがない）。</summary>
    Private _showingDocument As Boolean

    ''' <summary>検索のバーを出して、検索語を選ぶ（Ctrl+F）。検索語があれば、照合し直す。</summary>
    Private Sub ShowFind()
        If IsDisposed OrElse Not _viewerReady Then Return
        FindStrip.Visible = True
        FindBox.Focus()
        FindBox.SelectAll()
        If FindBox.Text.Trim().Length > 0 Then RunFind(scroll:=True, keepIndex:=False)
    End Sub

    ''' <summary>検索のバーを閉じ、強調を消して、本文へフォーカスを戻す（Esc・閉じる）。</summary>
    Private Sub HideFind()
        If IsDisposed OrElse Not FindStrip.Visible Then Return
        FindTimer.Stop()
        _findVersion += 1
        Dim matched As Boolean = _findMatches.Count > 0
        _findMatches = New List(Of TextRange)()
        FindCountLabel.Text = ""
        FindStrip.Visible = False
        ' 編集モードでは、今の一致がその場で直せる文字の中なら、そこに文字のカーソルを置く（強調を消す前に送る。02 §7.7）
        If _page IsNot Nothing AndAlso _edit IsNot Nothing AndAlso _bodyTerms Is Nothing AndAlso matched Then _page.SendEdit(PageEditMessages.EditCaret())
        ' バーで照合していなければ、本文検索の強調が出ているので残す（M3-09）
        If _page IsNot Nothing AndAlso _bodyTerms Is Nothing Then _page.ClearFind()
        If ViewerView.Visible Then ViewerView.Focus()
    End Sub

    Private Sub FindCloseButton_Click(sender As Object, e As EventArgs) Handles FindCloseButton.Click
        HideFind()
    End Sub

    Private Sub FindPrevButton_Click(sender As Object, e As EventArgs) Handles FindPrevButton.Click
        FindPrevious()
    End Sub

    Private Sub FindNextButton_Click(sender As Object, e As EventArgs) Handles FindNextButton.Click
        FindNext()
    End Sub

    ''' <summary>検索語を打った（少し待ってから照合する。続けて打ったら 1 回だけ）。</summary>
    Private Sub FindBox_TextChanged(sender As Object, e As EventArgs) Handles FindBox.TextChanged
        FindTimer.Stop()
        FindTimer.Start()
    End Sub

    Private Sub FindTimer_Tick(sender As Object, e As EventArgs) Handles FindTimer.Tick
        FindTimer.Stop()
        RunFind(scroll:=True, keepIndex:=False)
    End Sub

    ''' <summary>検索語の欄のキー（Enter は次、Shift+Enter は前。Esc はウィンドウのキー〔WindowKeyAction〕で閉じる）。</summary>
    Private Sub FindBox_KeyDown(sender As Object, e As KeyEventArgs) Handles FindBox.KeyDown
        Select Case e.KeyData
            Case Keys.Enter
                FindNext()
            Case Keys.Shift Or Keys.Enter
                FindPrevious()
            Case Else
                Return
        End Select
        e.Handled = True
        e.SuppressKeyPress = True
    End Sub

    Private Sub FindNext()
        MoveFind(True)
    End Sub

    Private Sub FindPrevious()
        MoveFind(False)
    End Sub

    ''' <summary>
    ''' 次（forward が False なら前）の一致へ移る（F3・Shift+F3・Enter）。検索のバーを出していなければ出す。打った後の待ちの間なら、待たずに照合する（最初の一致へ）。
    ''' </summary>
    Private Sub MoveFind(forward As Boolean)
        If IsDisposed OrElse Not _viewerReady Then Return
        ' 本文検索の強調があり、検索バーでまだ照合していなければ、バーを出さずに本文検索の一致を巡る（02 §3.9。バーに打って照合を待っている間は、バーの検索。
        ' 一致がない〔語が見つからない・本文がない〕ときは、いつもどおりバーを出す）
        If _bodyTerms IsNot Nothing AndAlso _bodyMatches.Count > 0 AndAlso Not (FindStrip.Visible AndAlso FindTimer.Enabled) Then
            MoveBodyMatch(forward)
            Return
        End If
        If Not FindStrip.Visible Then
            ShowFind()
            Return
        End If
        If FindTimer.Enabled Then
            FindTimer.Stop()
            RunFind(scroll:=True, keepIndex:=False)
            Return
        End If
        Dim count As Integer = _findMatches.Count
        If count = 0 OrElse _find Is Nothing OrElse _page Is Nothing Then Return
        _findIndex = (_findIndex + If(forward, 1, -1) + count) Mod count
        _page.MoveFind(_find.Sequence, _findIndex)
        FindCountLabel.Text = PageFind.Describe(_findIndex, count)
    End Sub

    ''' <summary>
    ''' 検索語で照合して、一致を強調する（02 §7.4）。本文の文字をまだ受け取っていなければ頼み、届いたら照合し直す。照合は UI スレッドの外で行う。
    ''' scroll は今の一致へスクロールするか、keepIndex は今の一致の番号を保つか（自動リロード・読み直しの後）。
    ''' </summary>
    Private Async Sub RunFind(scroll As Boolean, keepIndex As Boolean)
        _findVersion += 1
        Dim version As Integer = _findVersion
        Try
            If IsDisposed OrElse _page Is Nothing OrElse Not _viewerReady Then Return
            Dim query As String = FindBox.Text
            If String.IsNullOrWhiteSpace(query) Then
                _findMatches = New List(Of TextRange)()
                ' 空白だけの語は照合しない（本文検索の強調が出ていれば残す）
                If _bodyTerms Is Nothing Then _page.ClearFind()
                FindCountLabel.Text = ""
                Return
            End If
            ' バーで 1 文字以上を照合したら、本文検索の強調はやめてバーの検索に替える（02 §3.9）
            If _bodyTerms IsNot Nothing Then ClearBodyHighlight()
            If Not _showingDocument Then
                ' 知らせを出している（本文がない）
                _findMatches = New List(Of TextRange)()
                FindCountLabel.Text = PageFind.Describe(0, 0)
                Return
            End If
            Dim find As PageFind = _find
            If find Is Nothing OrElse find.Sequence <> _page.Sequence Then
                ' 本文の文字を頼む（届いたら、このしかたで照合し直す）
                _find = Nothing
                _findWaiting = _page.Sequence
                _findPendingScroll = scroll
                _findPendingKeep = keepIndex
                _page.RequestFindText()
                Return
            End If
            Dim matches As List(Of TextRange) = Await Task.Run(Function() find.Find(query))
            If IsDisposed OrElse version <> _findVersion OrElse _find IsNot find OrElse Not FindStrip.Visible Then Return
            Dim index As Integer = If(keepIndex, Math.Max(0, Math.Min(_findIndex, matches.Count - 1)), 0)
            _findMatches = matches
            _findIndex = index
            _page.ShowFindHits(find.Sequence, find.TextLength, matches, index, scroll)
            FindCountLabel.Text = PageFind.Describe(index, matches.Count)
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: ページ内検索に失敗した", ex)
        End Try
    End Sub

    ''' <summary>本文の文字が届いた（ページから。WebView2 のイベントの中なので、後に回す）。</summary>
    Private Sub FindTextLater(text As PageFindText)
        If IsDisposed OrElse Not IsHandleCreated Then Return
        Try
            BeginInvoke(New MethodInvoker(Sub() OnFindText(text)))
        Catch ex As InvalidOperationException
            ' 閉じる途中でハンドルがなくなった
        End Try
    End Sub

    ''' <summary>本文の文字を正規化して（UI スレッドの外で）覚え、待っていた照合をやり直す。</summary>
    Private Async Sub OnFindText(text As PageFindText)
        Try
            If IsDisposed OrElse text.Sequence <> _findWaiting Then Return
            _findWaiting = 0
            Dim normalizer As New TextNormalizer(AppServices.Settings.Search.UnifyKana)
            Dim find As PageFind = Await Task.Run(Function() New PageFind(text.Text, text.Sequence, normalizer))
            If IsDisposed OrElse _page Is Nothing OrElse find.Sequence <> _page.Sequence Then Return
            _find = find
            ' 検索バーに語があれば照合し直す（空のバーで照合し直すと、本文検索の強調を消してしまう）。本文検索の強調を待っていれば付ける（M3-09）
            If FindStrip.Visible AndAlso FindBox.Text.Trim().Length > 0 Then RunFind(_findPendingScroll, _findPendingKeep)
            If _bodyPending AndAlso _bodyTerms IsNot Nothing Then ApplyBodyHighlight()
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: ページ内検索の本文を用意できなかった", ex)
        End Try
    End Sub

    ''' <summary>
    ''' 本文を替えた・知らせを出した。覚えた本文の文字を捨て、検索のバーを出していて検索語があれば、新しい本文で照合し直す（スクロールはしない。読み直しなら
    ''' 今の一致の番号を保つ）。
    ''' </summary>
    Private Sub RefreshFind(sameDocument As Boolean)
        _find = Nothing
        _findWaiting = 0
        _findMatches = New List(Of TextRange)()
        If Not FindStrip.Visible OrElse FindBox.Text.Trim().Length = 0 Then Return
        FindCountLabel.Text = ""
        RunFind(scroll:=False, keepIndex:=sameDocument)
    End Sub

    ' ---- 本文検索から開いたときの強調（02 §3.9 の「開いたとき」。M3-09） ----

    ''' <summary>次に出す文書で強調する本文検索の語（OpenDocument で受け、ShowCurrent で今の語にする）。</summary>
    Private _pendingBodyTerms As IReadOnlyList(Of String)

    ''' <summary>今の文書で強調している本文検索の語（強調していなければ Nothing）。</summary>
    Private _bodyTerms As String()

    ''' <summary>本文の文字を待って、本文検索の強調を付けようとしている（届いたら付ける）と、そのときに最初の一致へスクロールするか。</summary>
    Private _bodyPending As Boolean
    Private _bodyPendingScroll As Boolean

    ''' <summary>強調を付け始めた回数（古い照合の結果は出さない）。</summary>
    Private _bodyVersion As Integer

    ''' <summary>ステータスバーの本文検索の知らせの頭（この知らせのときだけ、消すときに消す）。</summary>
    Private Const BodyNoticePrefix As String = "本文検索の"

    ''' <summary>今の文書で強調する本文検索の語を決める（Nothing・空なら強調しない）。語が替わったら、前の強調の知らせを消す。</summary>
    Private Sub SetBodyTerms(terms As IReadOnlyList(Of String))
        Dim cleaned As String() = If(terms Is Nothing, Array.Empty(Of String)(), terms.Where(Function(term) Not String.IsNullOrWhiteSpace(term)).ToArray())
        _bodyVersion += 1
        _bodyMatches = New List(Of TextRange)()
        _bodyIndex = 0
        _bodyPending = False
        _bodyTerms = If(cleaned.Length = 0, Nothing, cleaned)
        If _bodyTerms IsNot Nothing Then
            ' 本文検索から開いたときは、検索バーを閉じて本文検索の強調にする（02 §3.9）。前に打った語も消す（Ctrl+F でバーを出しただけで、本文検索の
            ' 強調がバーの検索に替わらないように）
            If FindStrip.Visible Then
                _findVersion += 1
                _findMatches = New List(Of TextRange)()
                FindCountLabel.Text = ""
                FindStrip.Visible = False
            End If
            FindBox.Text = ""
            FindTimer.Stop()
        End If
        ClearBodyNotice()
    End Sub

    ''' <summary>
    ''' 描いた文書に、本文検索の語の強調を付け直す（本文の文字がまだなら頼み、届いたら付ける）。scroll は、最初の一致へスクロールするか（開いたとき）。
    ''' </summary>
    Private Sub RefreshBodyHighlight(scroll As Boolean)
        _bodyMatches = New List(Of TextRange)()
        If _bodyTerms Is Nothing Then Return
        If Not _showingDocument Then
            ' 知らせを出している（本文がない）。語は残し、次に描いたときに付ける（前の一致の知らせは消す）
            _bodyPending = False
            ClearBodyNotice()
            Return
        End If
        _bodyPending = True
        _bodyPendingScroll = scroll
        ApplyBodyHighlight()
    End Sub

    ''' <summary>本文検索の語の一致を、UI スレッドの外で集めてまとめ、ページで強調する（一致がなければ知らせる）。</summary>
    Private Async Sub ApplyBodyHighlight()
        _bodyVersion += 1
        Dim version As Integer = _bodyVersion
        Try
            If IsDisposed OrElse _page Is Nothing OrElse Not _viewerReady OrElse _bodyTerms Is Nothing Then Return
            Dim terms As String() = _bodyTerms
            Dim find As PageFind = _find
            If find Is Nothing OrElse find.Sequence <> _page.Sequence Then
                ' 本文の文字を頼む（届いたら OnFindText から付け直す）
                _find = Nothing
                _findWaiting = _page.Sequence
                _page.RequestFindText()
                Return
            End If
            _bodyPending = False
            Dim scroll As Boolean = _bodyPendingScroll
            Dim matches As List(Of TextRange) = Await Task.Run(Function() find.FindAll(terms))
            If IsDisposed OrElse version <> _bodyVersion OrElse _find IsNot find OrElse _bodyTerms IsNot terms Then Return
            ' 描き直し（scroll しない）なら、今の一致の番号を保つ
            _bodyIndex = If(scroll, 0, Math.Max(0, Math.Min(_bodyIndex, matches.Count - 1)))
            _bodyMatches = matches
            If matches.Count = 0 Then
                ' 取り込んだ後に書き換わった・表示されない所にだけある（リンクの URL など）。先頭のまま知らせる
                _page.ClearFind()
                MessageLabel.PlainText = BodyNoticePrefix & "語が、表示した文書に見つかりません"
                Return
            End If
            _page.ShowFindHits(find.Sequence, find.TextLength, matches, _bodyIndex, scroll)
            MessageLabel.PlainText = BodyMatchText()
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 本文検索の語を強調できなかった", ex)
        End Try
    End Sub

    ''' <summary>本文検索の次（forward が False なら前）の一致へ移る（F3・Shift+F3。最後の次は最初に戻る）。</summary>
    Private Sub MoveBodyMatch(forward As Boolean)
        Dim count As Integer = _bodyMatches.Count
        If count = 0 OrElse _find Is Nothing OrElse _page Is Nothing Then Return
        _bodyIndex = (_bodyIndex + If(forward, 1, -1) + count) Mod count
        _page.MoveFind(_find.Sequence, _bodyIndex)
        MessageLabel.PlainText = BodyMatchText()
    End Sub

    ''' <summary>「本文検索の一致: m / n」（5,000 件を超えたら「m / 5000+」）。</summary>
    Private Function BodyMatchText() As String
        Return BodyNoticePrefix & "一致: " & PageFind.Describe(_bodyIndex, _bodyMatches.Count)
    End Function

    ''' <summary>本文検索の強調をやめる（Esc・検索バーで照合したとき）。</summary>
    Private Sub ClearBodyHighlight()
        If _bodyTerms Is Nothing Then Return
        _bodyTerms = Nothing
        _bodyVersion += 1
        _bodyMatches = New List(Of TextRange)()
        _bodyPending = False
        If _page IsNot Nothing Then _page.ClearFind()
        ClearBodyNotice()
    End Sub

    ''' <summary>ステータスバーの知らせが本文検索のものなら消す。</summary>
    Private Sub ClearBodyNotice()
        If MessageLabel.PlainText.StartsWith(BodyNoticePrefix, StringComparison.Ordinal) Then MessageLabel.PlainText = ""
    End Sub

End Class
