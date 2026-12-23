Namespace FileSystem

    ''' <summary>右クリックメニュー（選んだ項目）のアプリの項目の種類（<see cref="ItemMenuPlan"/>。M4-353b）。文字・呼ぶ処理は画面の側が決める。</summary>
    Public Enum ItemMenuCommand
        ''' <summary>ZIP ファイルに圧縮する。</summary>
        CompressZip
        ''' <summary>すべて展開（zip ファイル 1 つ）。</summary>
        ExtractAll
        CopyPath
        TogglePin
        ''' <summary>開く（Markdown 以外の 1 つ）。</summary>
        Open
        ''' <summary>ビューワで開く（Markdown 1 つ）。</summary>
        OpenMarkdownInViewer
        OpenWithAssociated
        ''' <summary>プログラムから開く...</summary>
        OpenWithChosen
        OpenInEditor
        ''' <summary>場所を開く（検索結果）。</summary>
        OpenLocation
        OpenNewTab
        OpenNewWindow
        ''' <summary>ビューワで開く（フォルダ 1 つ）。</summary>
        OpenFolderInViewer
        OpenFolderInVsCode
        OpenTerminal
        ''' <summary>候補から外す（候補表示）。</summary>
        RemoveCandidate
        Cut
        Copy
        CopyToOtherPane
        MoveToOtherPane
        CreateShortcut
        Delete
        Rename
        ''' <summary>このフォルダ以下を再スキャン。</summary>
        Rescan
        ''' <summary>索引から除外...</summary>
        ExcludeFromIndex
        Properties
    End Enum

    ''' <summary>メニューの 1 項目（種類と、選べるか。区切りは <see cref="ItemMenuPlan"/> が Nothing で表す）。</summary>
    Public NotInheritable Class ItemMenuEntry

        Public Sub New(command As ItemMenuCommand, Optional enabled As Boolean = True)
            Me.Command = command
            Me.Enabled = enabled
        End Sub

        Public ReadOnly Property Command As ItemMenuCommand

        ''' <summary>選べるか。ここで決まるもの（操作できる項目があるか・名前を変えられるか）だけ。場所に届くかなど、画面の状態で決まるものは、画面の側が決める。</summary>
        Public ReadOnly Property Enabled As Boolean

    End Class

    ''' <summary>選んでいる項目の特徴（<see cref="ItemMenuPlan"/> の入力）。画面の側が、今の選択から集める。</summary>
    Public NotInheritable Class ItemMenuContext

        ''' <summary>ファイル操作の対象の数（見出し・未接続の行を除いたもの）。</summary>
        Public Property PathCount As Integer

        ''' <summary>一覧で選んでいる行の数。</summary>
        Public Property SelectedRowCount As Integer

        ''' <summary>ピン留め・パスのコピーの対象の数（見出しを除いた、選んだ行のすべて）。</summary>
        Public Property SelectedCount As Integer

        ''' <summary>1 つだけ選んでいるときの対象が分かったか（ファイル・フォルダのどちらか）。</summary>
        Public Property HasTarget As Boolean
        Public Property TargetIsFolder As Boolean

        ''' <summary>対象が Markdown のファイルか（フォルダでないとき）。</summary>
        Public Property TargetIsMarkdown As Boolean

        Public Property ShowingResults As Boolean
        Public Property ShowingCandidates As Boolean

        ''' <summary>ペインが 2 つ以上あるか。</summary>
        Public Property HasOtherPane As Boolean

        ''' <summary>選んだ項目の親フォルダが 1 つに決まるか（ショートカットの作成・zip に圧縮できる）。</summary>
        Public Property SameParent As Boolean

        ''' <summary>zip ファイル 1 つを選んでいて、すべて展開できるか。</summary>
        Public Property CanExtractAll As Boolean

        ''' <summary>選んだ項目の名前を変えられるか（<see cref="SelectedCount"/> が 1 のとき見る）。</summary>
        Public Property CanRename As Boolean

        ''' <summary>索引のルートの中のフォルダ 1 つ（再スキャンできる）。</summary>
        Public Property CanRescan As Boolean

        ''' <summary>索引のルートの中の項目 1 つ（索引から除外できる）。</summary>
        Public Property CanExcludeFromIndex As Boolean

        ''' <summary>VS Code で開く項目を出すか。フォルダ 1 つのアプリのメニューでだけ呼ぶ（探すのを始めうるので、必要なときだけ）。</summary>
        Public Property MayHaveVsCode As Func(Of Boolean)

    End Class

    ''' <summary>
    ''' 右クリックメニュー（選んだ項目。02 §5.5）の、どの選択でどの項目をどの順・どの区切りで出すか（M4-353b。RF-07）。
    ''' アプリのメニューは 1〜5 の群（開く・編集・パスのコピーとピン留め・索引・プロパティ。群の間に区切り。空の群は飛ばす）。
    ''' OS 標準のメニューの先頭に足す項目は、パスのコピー・ピン留めと、開く群の一部と、索引の群（区切りは入れない）。
    ''' </summary>
    Public NotInheritable Class ItemMenuPlan

        Private Sub New()
        End Sub

        ''' <summary>アプリのメニューの項目（Nothing は区切り。「その他のオプションを確認」は画面の側が足す）。</summary>
        Public Shared Function ForAppMenu(context As ItemMenuContext) As List(Of ItemMenuEntry)
            Dim pinGroup As New List(Of ItemMenuEntry)()
            ' 3 の群の先頭に「ZIP ファイルに圧縮する」、続けて「すべて展開」（02 §5.5・§5.6）
            If context.SameParent Then pinGroup.Add(New ItemMenuEntry(ItemMenuCommand.CompressZip))
            If context.PathCount = 1 AndAlso context.CanExtractAll Then pinGroup.Add(New ItemMenuEntry(ItemMenuCommand.ExtractAll))
            pinGroup.AddRange(PinCommandsGroup())
            Dim groups As New List(Of List(Of ItemMenuEntry)) From {
                OpenGroup(context, forAppMenu:=True),
                EditGroup(context),
                pinGroup,
                IndexGroup(context),
                New List(Of ItemMenuEntry) From {New ItemMenuEntry(ItemMenuCommand.Properties)}}
            Dim items As New List(Of ItemMenuEntry)()
            For Each group As List(Of ItemMenuEntry) In groups
                If group.Count = 0 Then Continue For
                If items.Count > 0 Then items.Add(Nothing)
                items.AddRange(group)
            Next
            Return items
        End Function

        ''' <summary>OS 標準のメニューの先頭に足す項目（区切りは入れない）: パスのコピー・ピン留め、開く群から重なるものを除いたもの、索引の群。</summary>
        Public Shared Function ForShellMenuTop(context As ItemMenuContext) As List(Of ItemMenuEntry)
            Dim items As New List(Of ItemMenuEntry)()
            items.AddRange(PinCommandsGroup())
            items.AddRange(OpenGroup(context, forAppMenu:=False))
            items.AddRange(IndexGroup(context))
            Return items
        End Function

        Private Shared Function PinCommandsGroup() As List(Of ItemMenuEntry)
            Return New List(Of ItemMenuEntry) From {New ItemMenuEntry(ItemMenuCommand.CopyPath), New ItemMenuEntry(ItemMenuCommand.TogglePin)}
        End Function

        ''' <summary>
        ''' 開く群（02 §5.5 の 1）。「1 つ」は、選んでいる行の数で決める（操作できる項目だけを数えると、2 つ選んで 1 つが操作できないとき、1 つ選んだことになる）。
        ''' forAppMenu が False（OS 標準のメニューに足す）なら、OS の項目と重なる「開く」「プログラムから開く」「VS Code で開く」を除く。
        ''' </summary>
        Private Shared Function OpenGroup(context As ItemMenuContext, forAppMenu As Boolean) As List(Of ItemMenuEntry)
            Dim items As New List(Of ItemMenuEntry)()
            Dim one As Boolean = context.PathCount = 1 AndAlso context.SelectedRowCount = 1
            Dim hasTarget As Boolean = one AndAlso context.HasTarget
            Dim isFolder As Boolean = hasTarget AndAlso context.TargetIsFolder
            Dim isMarkdown As Boolean = hasTarget AndAlso Not context.TargetIsFolder AndAlso context.TargetIsMarkdown
            If forAppMenu AndAlso hasTarget AndAlso Not isMarkdown Then items.Add(New ItemMenuEntry(ItemMenuCommand.Open))
            If one AndAlso isMarkdown Then
                items.Add(New ItemMenuEntry(ItemMenuCommand.OpenMarkdownInViewer))
                items.Add(New ItemMenuEntry(ItemMenuCommand.OpenWithAssociated))
            End If
            If forAppMenu AndAlso hasTarget AndAlso Not isFolder Then items.Add(New ItemMenuEntry(ItemMenuCommand.OpenWithChosen))
            If hasTarget AndAlso Not isFolder Then items.Add(New ItemMenuEntry(ItemMenuCommand.OpenInEditor))
            If one AndAlso context.ShowingResults Then items.Add(New ItemMenuEntry(ItemMenuCommand.OpenLocation))
            If one AndAlso isFolder Then items.Add(New ItemMenuEntry(ItemMenuCommand.OpenNewTab))
            If one AndAlso (isFolder OrElse isMarkdown) Then items.Add(New ItemMenuEntry(ItemMenuCommand.OpenNewWindow))
            If one AndAlso isFolder Then items.Add(New ItemMenuEntry(ItemMenuCommand.OpenFolderInViewer))
            If forAppMenu AndAlso one AndAlso isFolder AndAlso context.MayHaveVsCode IsNot Nothing AndAlso context.MayHaveVsCode.Invoke() Then
                items.Add(New ItemMenuEntry(ItemMenuCommand.OpenFolderInVsCode))
            End If
            items.Add(New ItemMenuEntry(ItemMenuCommand.OpenTerminal))
            Return items
        End Function

        ''' <summary>
        ''' 編集の群（02 §5.5 の 2）。候補表示では、先頭に「候補から外す」を足す。ほかのペインへコピー／移動はペインが 2 つ以上のとき、ショートカットの作成は
        ''' 親フォルダが同じとき、名前の変更は 1 つ選んでいるとき（変えられない項目では薄く）。
        ''' </summary>
        Private Shared Function EditGroup(context As ItemMenuContext) As List(Of ItemMenuEntry)
            Dim canOperate As Boolean = context.PathCount > 0
            Dim items As New List(Of ItemMenuEntry)()
            If context.ShowingCandidates Then items.Add(New ItemMenuEntry(ItemMenuCommand.RemoveCandidate, context.SelectedCount > 0))
            items.Add(New ItemMenuEntry(ItemMenuCommand.Cut, canOperate))
            items.Add(New ItemMenuEntry(ItemMenuCommand.Copy, canOperate))
            If context.HasOtherPane Then
                items.Add(New ItemMenuEntry(ItemMenuCommand.CopyToOtherPane))
                items.Add(New ItemMenuEntry(ItemMenuCommand.MoveToOtherPane))
            End If
            If context.SameParent Then items.Add(New ItemMenuEntry(ItemMenuCommand.CreateShortcut))
            items.Add(New ItemMenuEntry(ItemMenuCommand.Delete, canOperate))
            If context.SelectedCount = 1 Then items.Add(New ItemMenuEntry(ItemMenuCommand.Rename, context.CanRename))
            Return items
        End Function

        ''' <summary>索引の群（02 §5.5 の 4）: このフォルダ以下を再スキャン、索引から除外...。</summary>
        Private Shared Function IndexGroup(context As ItemMenuContext) As List(Of ItemMenuEntry)
            Dim items As New List(Of ItemMenuEntry)()
            If context.CanRescan Then items.Add(New ItemMenuEntry(ItemMenuCommand.Rescan))
            If context.CanExcludeFromIndex Then items.Add(New ItemMenuEntry(ItemMenuCommand.ExcludeFromIndex))
            Return items
        End Function

    End Class

End Namespace
