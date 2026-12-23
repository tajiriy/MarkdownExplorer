Namespace QuickAccess

    ''' <summary>サイドバーの項目の種類（キーの振り分けの入力。M4-353c。RF-08）。ツリーの項目の <c>Tag</c> の型と、節・ピンの状態から画面の側が決める。</summary>
    Public Enum SidebarNodeKind
        ''' <summary>キーで何もしない項目（節の見出し・「ピンはまだありません」の行など）。</summary>
        Other
        ''' <summary>ピンのグループの見出し。</summary>
        PinGroup
        ''' <summary>ピンの項目。</summary>
        Pin
        ''' <summary>「よく使う」の項目。</summary>
        Frequent
        ''' <summary>「最近使った」の項目。</summary>
        Recent
        ''' <summary>ツリーのフォルダの項目（ドライブ／ネットワークの節のフォルダと、ピンの下のフォルダ）。</summary>
        TreeFolder
        ''' <summary>ドライブ・共有の項目（ドライブ／ネットワークの節の直下）。</summary>
        DriveRoot
    End Enum

    ''' <summary>サイドバーで扱うキー（これ以外のキーは、画面の側が振り分けに渡さない）。</summary>
    Public Enum SidebarKey
        F2
        Delete
        ShiftDelete
        CtrlD
        CtrlC
        CtrlX
        CtrlV
        AltEnter
    End Enum

    ''' <summary>キーで起こすこと。</summary>
    Public Enum SidebarKeyAction
        ''' <summary>何もしない（キーを素通しする）。</summary>
        None
        ''' <summary>ピン・よく使う・最近使ったのフォルダの項目へ貼り付ける。</summary>
        PasteIntoQuickAccessFolder
        ''' <summary>ツリーのフォルダ・ドライブ・共有へ貼り付ける。</summary>
        PasteIntoTreeFolder
        ''' <summary>プロパティ（OS 標準の画面）。</summary>
        ShowProperties
        ''' <summary>ツリーのフォルダをごみ箱へ。</summary>
        DeleteTreeFolderToRecycleBin
        ''' <summary>ツリーのフォルダを完全に削除。</summary>
        DeleteTreeFolderPermanently
        CopyTreeFolder
        CutTreeFolder
        ''' <summary>ツリーのフォルダの名前をその場で変える。</summary>
        RenameTreeFolder
        ''' <summary>グループ・ピンの名前（別名）をその場で変える（始められたときだけキーを食べる）。</summary>
        RenameInPlace
        ''' <summary>よく使うから外す。</summary>
        HideFrequent
        ''' <summary>履歴から削除。</summary>
        RemoveRecent
        DeletePinGroup
        Unpin
    End Enum

    ''' <summary>
    ''' サイドバーのキーの振り分け（02 §4.1・03 §5。M4-353c）。キーを受ける段が 2 つあり、段ごとに表がある。
    ''' ファイル操作のキー（ウィンドウのコマンドキーの段。<see cref="FileOperationAction"/>）と、ピン・よく使う・最近使ったの項目のキー
    ''' （ツリーの KeyDown の段。修飾キーなし。<see cref="PinKeyAction"/>）。どちらも <see cref="SidebarKeyAction.None"/> ならキーは素通し。
    ''' </summary>
    Public NotInheritable Class SidebarKeyActions

        Private Sub New()
        End Sub

        ''' <summary>
        ''' ファイル操作のキー（03 §5。一覧のキーと同じ処理で、対象が項目になる）。ピン・よく使う・最近使ったのフォルダの項目（isQuickAccessFolder。リンク切れ・未接続でない）では
        ''' Ctrl+V だけ。ドライブ・共有の項目では Ctrl+V と Alt+Enter だけ。ツリーのフォルダの項目ではすべて。
        ''' </summary>
        Public Shared Function FileOperationAction(kind As SidebarNodeKind, isQuickAccessFolder As Boolean, key As SidebarKey) As SidebarKeyAction
            If key = SidebarKey.CtrlV AndAlso isQuickAccessFolder Then Return SidebarKeyAction.PasteIntoQuickAccessFolder
            If kind <> SidebarNodeKind.TreeFolder AndAlso kind <> SidebarNodeKind.DriveRoot Then Return SidebarKeyAction.None
            Select Case key
                Case SidebarKey.CtrlV
                    Return SidebarKeyAction.PasteIntoTreeFolder
                Case SidebarKey.AltEnter
                    Return SidebarKeyAction.ShowProperties
            End Select
            If kind = SidebarNodeKind.DriveRoot Then Return SidebarKeyAction.None
            Select Case key
                Case SidebarKey.Delete, SidebarKey.CtrlD
                    Return SidebarKeyAction.DeleteTreeFolderToRecycleBin
                Case SidebarKey.ShiftDelete
                    Return SidebarKeyAction.DeleteTreeFolderPermanently
                Case SidebarKey.CtrlC
                    Return SidebarKeyAction.CopyTreeFolder
                Case SidebarKey.CtrlX
                    Return SidebarKeyAction.CutTreeFolder
                Case SidebarKey.F2
                    Return SidebarKeyAction.RenameTreeFolder
            End Select
            Return SidebarKeyAction.None
        End Function

        ''' <summary>
        ''' ツリーの KeyDown の段の F2・Delete（修飾キーなし。M1-94a・M1-96・M1-96a）。F2 は名前をその場で変える（ピンを読めているとき）。Delete は、よく使う・最近使った
        ''' の項目は外す・履歴から削除（節ごとに、その置き場所を読めているときだけ。ピンを読めなくても、よく使う・最近使ったは扱う）、グループは消す、ピンは外す
        ''' （この 2 つはピンを読めているとき）。
        ''' </summary>
        Public Shared Function PinKeyAction(kind As SidebarNodeKind, pinsAvailable As Boolean, key As SidebarKey) As SidebarKeyAction
            Select Case key
                Case SidebarKey.F2
                    Return If(pinsAvailable, SidebarKeyAction.RenameInPlace, SidebarKeyAction.None)
                Case SidebarKey.Delete
                    Select Case kind
                        Case SidebarNodeKind.Frequent
                            Return SidebarKeyAction.HideFrequent
                        Case SidebarNodeKind.Recent
                            Return SidebarKeyAction.RemoveRecent
                    End Select
                    If Not pinsAvailable Then Return SidebarKeyAction.None
                    Select Case kind
                        Case SidebarNodeKind.PinGroup
                            Return SidebarKeyAction.DeletePinGroup
                        Case SidebarNodeKind.Pin
                            Return SidebarKeyAction.Unpin
                    End Select
            End Select
            Return SidebarKeyAction.None
        End Function

    End Class

End Namespace
