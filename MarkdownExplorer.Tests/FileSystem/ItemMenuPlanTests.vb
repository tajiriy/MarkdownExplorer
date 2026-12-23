Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>右クリックメニュー（選んだ項目）の、選択ごとの項目の並び（02 §5.5。M4-353b）。</summary>
<TestClass>
Public Class ItemMenuPlanTests

    Private Shared Function Names(plan As List(Of ItemMenuEntry)) As String
        Return String.Join(",", plan.Select(Function(entry) If(entry Is Nothing, "|", entry.Command.ToString() & If(entry.Enabled, "", "(薄)"))))
    End Function

    ''' <summary>ファイル 1 つ（Markdown 以外）: 開く・外部エディタ・ターミナル、編集の群（名前の変更つき）、パスのコピー・ピン、プロパティ。</summary>
    <TestMethod>
    Public Sub SingleFileGroupsInOrder()
        Dim context As New ItemMenuContext() With {.PathCount = 1, .SelectedRowCount = 1, .SelectedCount = 1, .HasTarget = True, .SameParent = True,
                                                   .CanRename = True}
        Assert.AreEqual("Open,OpenWithChosen,OpenInEditor,OpenTerminal,|,Cut,Copy,CreateShortcut,Delete,Rename,|,CompressZip,CopyPath,TogglePin,|,Properties",
                        Names(ItemMenuPlan.ForAppMenu(context)))
    End Sub

    ''' <summary>Markdown 1 つ: 「開く」の代わりにビューワで開く・関連付けられたアプリで開く、新しいウィンドウ。</summary>
    <TestMethod>
    Public Sub SingleMarkdownFile()
        Dim context As New ItemMenuContext() With {.PathCount = 1, .SelectedRowCount = 1, .SelectedCount = 1, .HasTarget = True, .TargetIsMarkdown = True}
        Assert.AreEqual("OpenMarkdownInViewer,OpenWithAssociated,OpenWithChosen,OpenInEditor,OpenNewWindow,OpenTerminal,|,Cut,Copy,Delete,Rename(薄),|,CopyPath,TogglePin,|,Properties",
                        Names(ItemMenuPlan.ForAppMenu(context)))
    End Sub

    ''' <summary>フォルダ 1 つ: 新しいタブ・新しいウィンドウ・ビューワで開く・VS Code（見つかるとき）。索引の群は、ルートの中のときだけ。</summary>
    <TestMethod>
    Public Sub SingleFolderWithVsCodeAndIndex()
        Dim context As New ItemMenuContext() With {.PathCount = 1, .SelectedRowCount = 1, .SelectedCount = 1, .HasTarget = True, .TargetIsFolder = True,
                                                   .HasOtherPane = True, .SameParent = True, .CanRename = True, .CanRescan = True, .CanExcludeFromIndex = True,
                                                   .MayHaveVsCode = Function() True}
        Assert.AreEqual("Open,OpenNewTab,OpenNewWindow,OpenFolderInViewer,OpenFolderInVsCode,OpenTerminal,|,Cut,Copy,CopyToOtherPane,MoveToOtherPane,CreateShortcut,Delete,Rename," &
                        "|,CompressZip,CopyPath,TogglePin,|,Rescan,ExcludeFromIndex,|,Properties",
                        Names(ItemMenuPlan.ForAppMenu(context)))
        context.MayHaveVsCode = Function() False
        Assert.IsFalse(Names(ItemMenuPlan.ForAppMenu(context)).Contains("OpenFolderInVsCode"), "VS Code が見つからなければ出さない")
        context.MayHaveVsCode = Nothing
        Assert.IsFalse(Names(ItemMenuPlan.ForAppMenu(context)).Contains("OpenFolderInVsCode"))
    End Sub

    ''' <summary>複数を選んだとき: 「1 つ」の項目は出さず、ターミナルだけ。名前の変更もない。</summary>
    <TestMethod>
    Public Sub MultipleSelection()
        Dim context As New ItemMenuContext() With {.PathCount = 2, .SelectedRowCount = 2, .SelectedCount = 2, .HasTarget = True, .SameParent = True}
        Assert.AreEqual("OpenTerminal,|,Cut,Copy,CreateShortcut,Delete,|,CompressZip,CopyPath,TogglePin,|,Properties", Names(ItemMenuPlan.ForAppMenu(context)))
    End Sub

    ''' <summary>2 つ選んで 1 つが操作できない（対象が 1 つ）ときは、1 つ選んだことにしない。操作できる項目がなければ、切り取り・コピー・削除は薄く。</summary>
    <TestMethod>
    Public Sub OneOperableOfTwoIsNotSingle()
        Dim context As New ItemMenuContext() With {.PathCount = 1, .SelectedRowCount = 2, .SelectedCount = 2, .HasTarget = True}
        Assert.IsFalse(Names(ItemMenuPlan.ForAppMenu(context)).Contains("Open,"))
        Dim none As New ItemMenuContext() With {.PathCount = 0, .SelectedRowCount = 1, .SelectedCount = 1}
        Assert.AreEqual("OpenTerminal,|,Cut(薄),Copy(薄),Delete(薄),Rename(薄),|,CopyPath,TogglePin,|,Properties", Names(ItemMenuPlan.ForAppMenu(none)))
    End Sub

    ''' <summary>検索結果の 1 つ: 場所を開く。候補表示: 先頭に候補から外す。ZIP ファイル 1 つ: すべて展開。</summary>
    <TestMethod>
    Public Sub ResultsCandidatesAndZip()
        Dim results As New ItemMenuContext() With {.PathCount = 1, .SelectedRowCount = 1, .SelectedCount = 1, .HasTarget = True, .ShowingResults = True,
                                                   .ShowingCandidates = True, .CanRename = True, .CanExtractAll = True}
        Assert.AreEqual("Open,OpenWithChosen,OpenInEditor,OpenLocation,OpenTerminal,|,RemoveCandidate,Cut,Copy,Delete,Rename,|,ExtractAll,CopyPath,TogglePin,|,Properties",
                        Names(ItemMenuPlan.ForAppMenu(results)))
        results.SelectedCount = 0
        Assert.IsTrue(Names(ItemMenuPlan.ForAppMenu(results)).Contains("RemoveCandidate(薄)"))
    End Sub

    ''' <summary>OS 標準のメニューの先頭に足す項目: パスのコピー・ピン、開く群（「開く」「プログラムから開く」「VS Code」を除く）、索引。区切りは入れない。</summary>
    <TestMethod>
    Public Sub ShellMenuTopOmitsOverlappingItems()
        Dim folder As New ItemMenuContext() With {.PathCount = 1, .SelectedRowCount = 1, .SelectedCount = 1, .HasTarget = True, .TargetIsFolder = True,
                                                  .CanRescan = True, .MayHaveVsCode = Function() True}
        Assert.AreEqual("CopyPath,TogglePin,OpenNewTab,OpenNewWindow,OpenFolderInViewer,OpenTerminal,Rescan", Names(ItemMenuPlan.ForShellMenuTop(folder)))
        Dim markdown As New ItemMenuContext() With {.PathCount = 1, .SelectedRowCount = 1, .SelectedCount = 1, .HasTarget = True, .TargetIsMarkdown = True}
        Assert.AreEqual("CopyPath,TogglePin,OpenMarkdownInViewer,OpenWithAssociated,OpenInEditor,OpenNewWindow,OpenTerminal", Names(ItemMenuPlan.ForShellMenuTop(markdown)))
    End Sub

End Class
