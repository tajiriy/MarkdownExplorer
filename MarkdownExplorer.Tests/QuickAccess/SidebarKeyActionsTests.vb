Imports MarkdownExplorer.Core.QuickAccess
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>サイドバーのキーの振り分け（02 §4.1・03 §5。M4-353c）。種類 × キー → すること。</summary>
<TestClass>
Public Class SidebarKeyActionsTests

    ''' <summary>ツリーのフォルダの項目は、ファイル操作のキーのすべて。</summary>
    <TestMethod>
    Public Sub TreeFolderHandlesAllFileOperationKeys()
        Dim kind As SidebarNodeKind = SidebarNodeKind.TreeFolder
        Assert.AreEqual(SidebarKeyAction.PasteIntoTreeFolder, SidebarKeyActions.FileOperationAction(kind, False, SidebarKey.CtrlV))
        Assert.AreEqual(SidebarKeyAction.ShowProperties, SidebarKeyActions.FileOperationAction(kind, False, SidebarKey.AltEnter))
        Assert.AreEqual(SidebarKeyAction.DeleteTreeFolderToRecycleBin, SidebarKeyActions.FileOperationAction(kind, False, SidebarKey.Delete))
        Assert.AreEqual(SidebarKeyAction.DeleteTreeFolderToRecycleBin, SidebarKeyActions.FileOperationAction(kind, False, SidebarKey.CtrlD))
        Assert.AreEqual(SidebarKeyAction.DeleteTreeFolderPermanently, SidebarKeyActions.FileOperationAction(kind, False, SidebarKey.ShiftDelete))
        Assert.AreEqual(SidebarKeyAction.CopyTreeFolder, SidebarKeyActions.FileOperationAction(kind, False, SidebarKey.CtrlC))
        Assert.AreEqual(SidebarKeyAction.CutTreeFolder, SidebarKeyActions.FileOperationAction(kind, False, SidebarKey.CtrlX))
        Assert.AreEqual(SidebarKeyAction.RenameTreeFolder, SidebarKeyActions.FileOperationAction(kind, False, SidebarKey.F2))
    End Sub

    ''' <summary>ドライブ・共有の項目は、貼り付けとプロパティだけ（07 §1 の 413）。</summary>
    <TestMethod>
    Public Sub DriveRootHandlesOnlyPasteAndProperties()
        Dim kind As SidebarNodeKind = SidebarNodeKind.DriveRoot
        Assert.AreEqual(SidebarKeyAction.PasteIntoTreeFolder, SidebarKeyActions.FileOperationAction(kind, False, SidebarKey.CtrlV))
        Assert.AreEqual(SidebarKeyAction.ShowProperties, SidebarKeyActions.FileOperationAction(kind, False, SidebarKey.AltEnter))
        For Each key As SidebarKey In {SidebarKey.Delete, SidebarKey.CtrlD, SidebarKey.ShiftDelete, SidebarKey.CtrlC, SidebarKey.CtrlX, SidebarKey.F2}
            Assert.AreEqual(SidebarKeyAction.None, SidebarKeyActions.FileOperationAction(kind, False, key), key.ToString())
        Next
    End Sub

    ''' <summary>ピン・よく使う・最近使ったのフォルダの項目は Ctrl+V だけ（そのフォルダへ貼り付け）。ほかの項目は何もしない。</summary>
    <TestMethod>
    Public Sub QuickAccessFolderPastesOnly()
        For Each kind As SidebarNodeKind In {SidebarNodeKind.Pin, SidebarNodeKind.Frequent, SidebarNodeKind.Recent}
            Assert.AreEqual(SidebarKeyAction.PasteIntoQuickAccessFolder, SidebarKeyActions.FileOperationAction(kind, True, SidebarKey.CtrlV))
            For Each key As SidebarKey In [Enum].GetValues(GetType(SidebarKey))
                If key = SidebarKey.CtrlV Then Continue For
                Assert.AreEqual(SidebarKeyAction.None, SidebarKeyActions.FileOperationAction(kind, True, key), kind.ToString() & " " & key.ToString())
            Next
            ' リンク切れ・未接続・ファイルの項目（フォルダの項目でない）は貼り付けない
            Assert.AreEqual(SidebarKeyAction.None, SidebarKeyActions.FileOperationAction(kind, False, SidebarKey.CtrlV))
        Next
        For Each key As SidebarKey In [Enum].GetValues(GetType(SidebarKey))
            Assert.AreEqual(SidebarKeyAction.None, SidebarKeyActions.FileOperationAction(SidebarNodeKind.Other, False, key))
            Assert.AreEqual(SidebarKeyAction.None, SidebarKeyActions.FileOperationAction(SidebarNodeKind.PinGroup, False, key))
        Next
    End Sub

    ''' <summary>F2 は、ピンを読めているときだけ名前をその場で変える。</summary>
    <TestMethod>
    Public Sub F2RenamesInPlaceOnlyWhenPinsAvailable()
        For Each kind As SidebarNodeKind In [Enum].GetValues(GetType(SidebarNodeKind))
            Assert.AreEqual(SidebarKeyAction.RenameInPlace, SidebarKeyActions.PinKeyAction(kind, True, SidebarKey.F2), kind.ToString())
            Assert.AreEqual(SidebarKeyAction.None, SidebarKeyActions.PinKeyAction(kind, False, SidebarKey.F2), kind.ToString())
        Next
    End Sub

    ''' <summary>Delete: よく使う・最近使ったはピンを読めなくても扱い、グループ・ピンはピンを読めているときだけ。ほかの項目は素通し。</summary>
    <TestMethod>
    Public Sub DeleteDependsOnKindAndPins()
        Assert.AreEqual(SidebarKeyAction.HideFrequent, SidebarKeyActions.PinKeyAction(SidebarNodeKind.Frequent, False, SidebarKey.Delete))
        Assert.AreEqual(SidebarKeyAction.HideFrequent, SidebarKeyActions.PinKeyAction(SidebarNodeKind.Frequent, True, SidebarKey.Delete))
        Assert.AreEqual(SidebarKeyAction.RemoveRecent, SidebarKeyActions.PinKeyAction(SidebarNodeKind.Recent, False, SidebarKey.Delete))
        Assert.AreEqual(SidebarKeyAction.RemoveRecent, SidebarKeyActions.PinKeyAction(SidebarNodeKind.Recent, True, SidebarKey.Delete))
        Assert.AreEqual(SidebarKeyAction.DeletePinGroup, SidebarKeyActions.PinKeyAction(SidebarNodeKind.PinGroup, True, SidebarKey.Delete))
        Assert.AreEqual(SidebarKeyAction.None, SidebarKeyActions.PinKeyAction(SidebarNodeKind.PinGroup, False, SidebarKey.Delete))
        Assert.AreEqual(SidebarKeyAction.Unpin, SidebarKeyActions.PinKeyAction(SidebarNodeKind.Pin, True, SidebarKey.Delete))
        Assert.AreEqual(SidebarKeyAction.None, SidebarKeyActions.PinKeyAction(SidebarNodeKind.Pin, False, SidebarKey.Delete))
        For Each kind As SidebarNodeKind In {SidebarNodeKind.Other, SidebarNodeKind.TreeFolder, SidebarNodeKind.DriveRoot}
            Assert.AreEqual(SidebarKeyAction.None, SidebarKeyActions.PinKeyAction(kind, True, SidebarKey.Delete), kind.ToString())
        Next
    End Sub

    ''' <summary>F2・Delete 以外のキーは、この段では何もしない。</summary>
    <TestMethod>
    Public Sub OtherKeysPassThroughInKeyDownStage()
        For Each kind As SidebarNodeKind In [Enum].GetValues(GetType(SidebarNodeKind))
            For Each key As SidebarKey In {SidebarKey.ShiftDelete, SidebarKey.CtrlD, SidebarKey.CtrlC, SidebarKey.CtrlX, SidebarKey.CtrlV, SidebarKey.AltEnter}
                Assert.AreEqual(SidebarKeyAction.None, SidebarKeyActions.PinKeyAction(kind, True, key))
            Next
        Next
    End Sub

End Class
