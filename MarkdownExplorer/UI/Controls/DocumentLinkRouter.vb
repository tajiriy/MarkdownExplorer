Imports System.ComponentModel
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Platform

''' <summary>本文のローカルのリンクの開き方（<see cref="DocumentLinkRouter"/> が確かめた後に、呼んだ側が開く）。</summary>
Friend NotInheritable Class LocalLinkRequest

    Friend Sub New(action As LocalLinkAction, path As String, size As Long, fragment As String, newWindow As Boolean, Optional archive As ArchivePath = Nothing)
        Me.Action = action
        Me.Path = path
        Me.Size = size
        Me.Fragment = fragment
        Me.NewWindow = newWindow
        Me.Archive = archive
    End Sub

    ''' <summary>リンク先が zip の中（zip 自身は除く）なら、その場所（02 §5.6。M4-108。ふだんのパスなら Nothing）。</summary>
    Friend ReadOnly Property Archive As ArchivePath

    ''' <summary>開き方（フォルダ・Markdown・その他のファイル。04 §7.1）。</summary>
    Friend ReadOnly Property Action As LocalLinkAction

    ''' <summary>リンク先（通常のパス。フォルダの末尾の区切りは除いてある）。</summary>
    Friend ReadOnly Property Path As String

    ''' <summary>リンク先の大きさ（バイト。フォルダは 0。Markdown を開く前の確かめに使う）。</summary>
    Friend ReadOnly Property Size As Long

    ''' <summary>リンクの # の後（Markdown で、その見出しへスクロールする。なければ Nothing）。</summary>
    Friend ReadOnly Property Fragment As String

    ''' <summary>新しいウィンドウで開く（Ctrl+クリック・中クリック）。</summary>
    Friend ReadOnly Property NewWindow As Boolean

End Class

''' <summary>
''' 本文のリンクの振り分け（04 §7.1、02 §7.3）。プレビュー（M2-26）とビューワ（M2-40）で共有する（M3-00f）。WebView2 のイベントの中では、ダイアログ・
''' シェル・フォルダの読み込みを始めないので、後で（UI スレッドのメッセージで）開く。http(s)・mailto は既定のアプリで開く。開かない種類のリンクは、開かなかった
''' ことを知らせる。ローカルのリンクは、表示中の文書と別の共有を指すものを開く前に確かめ、フォルダかどうかを場所ごとの関所を通して UI スレッドの外で確かめて
''' （NAS が応答しないときに固めない）から、開き方を呼んだ側に渡す（フォルダ・Markdown・その他のファイルの開き方は、プレビューとビューワで違う）。
''' リンク先が zip の中なら、フォルダかファイルかを目録で決める（04 §15。M4-108。zip 自身は、ほかのファイルと同じ）。
''' </summary>
Friend NotInheritable Class DocumentLinkRouter

    Private ReadOnly _owner As Form
    Private ReadOnly _name As String
    Private ReadOnly _documentPath As Func(Of String)
    Private ReadOnly _showMessage As Action(Of String)
    Private ReadOnly _openLocal As Action(Of LocalLinkRequest)

    ''' <summary>
    ''' owner はリンクを開くウィンドウ、name は記録に書く名前（「プレビュー」「ビューワ」）、documentPath は表示中の文書（相対リンクの基準と、別の共有かの判定。
    ''' なければ Nothing）、showMessage はステータスバーに出す処理、openLocal はローカルのリンクを開く処理（UI スレッドで呼ぶ。例外は、ここで記録して知らせる）。
    ''' </summary>
    Friend Sub New(owner As Form, name As String, documentPath As Func(Of String), showMessage As Action(Of String), openLocal As Action(Of LocalLinkRequest))
        If owner Is Nothing Then Throw New ArgumentNullException(NameOf(owner))
        If documentPath Is Nothing Then Throw New ArgumentNullException(NameOf(documentPath))
        If showMessage Is Nothing Then Throw New ArgumentNullException(NameOf(showMessage))
        If openLocal Is Nothing Then Throw New ArgumentNullException(NameOf(openLocal))
        _owner = owner
        _name = name
        _documentPath = documentPath
        _showMessage = showMessage
        _openLocal = openLocal
    End Sub

    ''' <summary>守り（<see cref="WebViewGuard"/>）が横取りした遷移・新しいウィンドウ（ページのスクリプトが横取りしなかったもの。04 §7）。本文のリンクと同じ規則で開く。</summary>
    Friend Sub OnNavigationRequested(uri As String)
        FollowLater(uri, newWindow:=False)
    End Sub

    ''' <summary>本文のリンクを、後で開く（WebView2 のイベントの中から呼んでよい。閉じる途中なら何もしない）。</summary>
    Friend Sub FollowLater(href As String, newWindow As Boolean)
        If _owner.IsDisposed OrElse Not _owner.IsHandleCreated Then Return
        Try
            _owner.BeginInvoke(New MethodInvoker(Sub() Follow(href, newWindow)))
        Catch ex As InvalidOperationException
            ' 閉じる途中でハンドルがなくなった
        End Try
    End Sub

    Private Async Sub Follow(href As String, newWindow As Boolean)
        Try
            If _owner.IsDisposed Then Return
            ' ページが送る生の値（図の SVG のリンクは相対のまま来る）を、本文のリンクと同じ規則で文書を基準に解く（解いてある URL・スキームのある URL は
            ' そのまま。M4-284）
            Dim resolved As String = UrlRewriter.RewriteUrl(href, _documentPath(), isImage:=False)
            Dim target As LinkTarget = ContentPolicy.ClassifyLink(resolved, _documentPath())
            Select Case target.Kind
                Case LinkKind.Anchor
                    ' 本文の中の見出しは、ページがスクロールする（ここには来ない）
                    Return
                Case LinkKind.Ignored
                    AppServices.Log.Write(LogLevel.Info, _name & "のリンクを開かなかった（" & target.Reason & "）: " & ShortenLink(href))
                    _showMessage("このリンクは開きません（安全のため、開かない種類のリンクです）")
                    Return
                Case LinkKind.External
                    Await ShellLauncher.OpenUrlAsync(target.Uri, _owner.Handle)
                    Return
            End Select
            ' フォルダへのリンク（sub/）の末尾の区切りは除く（履歴・利用の記録で、同じ場所を別の表記にしない）
            Dim path As String = If(FolderPath.Normalize(target.Path), target.Path)
            If target.RequiresConfirmation Then
                Dim answer As DialogResult = MessageBox.Show(_owner, "表示中の文書と別の共有にある場所を開きます。" & vbCrLf & vbCrLf & path & vbCrLf & vbCrLf & "開きますか？",
                                                             "リンクを開く", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)
                If answer <> DialogResult.Yes OrElse _owner.IsDisposed Then Return
            End If
            Dim browser As New ZipBrowser(AppServices.ZipCatalogs, New FileAttributesReader())
            Dim result As GateResult(Of Tuple(Of FileEntry, ArchivePath)) = Await AppServices.PreviewReads.RunAsync(path,
                Function()
                    Dim location As ArchivePath = Nothing
                    Dim entry As FileEntry = browser.GetItem(path, location)
                    Return Tuple.Create(entry, location)
                End Function)
            If _owner.IsDisposed Then Return
            If result.Outcome <> GateOutcome.Completed Then
                _showMessage("リンク先を確かめられませんでした（ネットワークの場所が応答しません）: " & path)
                Return
            End If
            Dim item As FileEntry = result.Value.Item1
            Dim action As LocalLinkAction = ContentPolicy.DecideLocalLink(path, item.IsDirectory, AppServices.Settings.General.MarkdownExtensions)
            _openLocal(New LocalLinkRequest(action, path, If(item.IsDirectory, 0L, item.Size), target.Fragment, newWindow, result.Value.Item2))
        Catch ex As Win32Exception
            ' 既定のアプリがない・開けない（mailto でメールのアプリがないなど）
            AppServices.Log.Write(LogLevel.Warning, _name & "のリンクを既定のアプリで開けなかった: " & ShortenLink(href), ex)
            If Not _owner.IsDisposed Then _showMessage("リンクを開けませんでした（" & ex.Message & "）")
        Catch ex As Exception When LocationChecker.IsExpected(ex) OrElse TypeOf ex Is IO.InvalidDataException
            ' リンク先がない・アクセス拒否・切断・zip として読めないなど（想定内）
            AppServices.Log.Write(LogLevel.Info, _name & "のリンク先を開けなかった: " & ShortenLink(href) & "（" & ex.GetType().Name & "）")
            If Not _owner.IsDisposed Then _showMessage("リンク先を開けませんでした。" & DocumentReader.FailureText(ex, Nothing))
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, _name & "のリンクを開けなかった: " & ShortenLink(href), ex)
            If Not _owner.IsDisposed Then _showMessage("リンクを開けませんでした（ログを確認してください）")
        End Try
    End Sub

    ''' <summary>記録に書くリンク（長いものは切る）。</summary>
    Private Shared Function ShortenLink(href As String) As String
        If href Is Nothing Then Return "(なし)"
        Return If(href.Length > 300, href.Substring(0, 300) & "…", href)
    End Function

End Class
