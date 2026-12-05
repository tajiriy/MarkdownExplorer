Namespace QuickAccess

    ''' <summary>サイドバーの項目（クイックアクセス・よく使う・最近使った・ドライブ）への操作（02 §4.1。M4-30）。</summary>
    Public Enum SidebarGesture
        ''' <summary>クリック・Enter・Shift+Enter。</summary>
        Click
        ''' <summary>ダブルクリック（1 回目のクリックの後に来る）。</summary>
        DoubleClick
        ''' <summary>中クリック・Ctrl+Enter。</summary>
        NewTab
    End Enum

    ''' <summary>サイドバーの項目への操作で行うこと（02 §4.1。M4-30）。</summary>
    Public Enum SidebarAction
        ''' <summary>何もしない。</summary>
        None
        ''' <summary>フォルダへ移る（利用は項目の節の種類で数える）。</summary>
        Navigate
        ''' <summary>ファイルを開かずに、そのファイルのあるフォルダを一覧に出してファイルを選ぶ（利用に数えない）。</summary>
        Reveal
        ''' <summary>ファイルを開く（Markdown はビューワ、ほかは関連付けのアプリ。開いたら利用に数える）。</summary>
        Open
        ''' <summary>フォルダを新しいタブ（後ろ）に開く。</summary>
        OpenInNewTab
        ''' <summary>Markdown を新しいビューワで開く。</summary>
        OpenInNewViewer
    End Enum

    ''' <summary>
    ''' サイドバーの項目の種類と操作から、何をするかを決める（02 §4.1。07 §1 #265。M4-30）。ファイルはクリックでは開かない（Markdown 以外も。関連付けのアプリを
    ''' 1 回のクリックで起動しないように）。開くのはダブルクリックだけ。フォルダのダブルクリックは、1 回目のクリックで移っているので何もしない。
    ''' 中クリック・Ctrl+Enter は、フォルダは新しいタブ、Markdown は新しいビューワ、ほかのファイルは何もしない。
    ''' </summary>
    Public NotInheritable Class SidebarActions

        Private Sub New()
        End Sub

        Public Shared Function ActionFor(isFolder As Boolean, isMarkdown As Boolean, gesture As SidebarGesture) As SidebarAction
            Select Case gesture
                Case SidebarGesture.Click
                    Return If(isFolder, SidebarAction.Navigate, SidebarAction.Reveal)
                Case SidebarGesture.DoubleClick
                    Return If(isFolder, SidebarAction.None, SidebarAction.Open)
                Case SidebarGesture.NewTab
                    If isFolder Then Return SidebarAction.OpenInNewTab
                    Return If(isMarkdown, SidebarAction.OpenInNewViewer, SidebarAction.None)
                Case Else
                    Return SidebarAction.None
            End Select
        End Function

    End Class

End Namespace
