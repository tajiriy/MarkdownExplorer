Imports MarkdownExplorer.Core.Notices
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ステータスバーの知らせの持ち主の札（RF-09。M4-354）。</summary>
<TestClass>
Public Class StatusNoticeTagTests

    ''' <summary>持ち主を尋ねると、作ったときの持ち主だけが True（回は問わない）。</summary>
    <TestMethod>
    Public Sub AsksOwnerRegardlessOfRound()
        Dim first As StatusNoticeTag = StatusNoticeTag.Create(StatusNoticeOwner.LocationCheck)
        Dim second As StatusNoticeTag = StatusNoticeTag.Create(StatusNoticeOwner.LocationCheck)
        Assert.IsTrue(first.IsOwnedBy(StatusNoticeOwner.LocationCheck))
        Assert.IsTrue(second.IsOwnedBy(StatusNoticeOwner.LocationCheck))
        Assert.IsFalse(first.IsOwnedBy(StatusNoticeOwner.Saved))
    End Sub

    ''' <summary>同じ持ち主でも、出した回が違えば別の札（互いのものを消さない）。</summary>
    <TestMethod>
    Public Sub SeparatesRoundsOfSameOwner()
        Dim first As StatusNoticeTag = StatusNoticeTag.Create(StatusNoticeOwner.ZipLockWait)
        Dim second As StatusNoticeTag = StatusNoticeTag.Create(StatusNoticeOwner.ZipLockWait)
        Assert.IsTrue(first.IsSame(first))
        Assert.IsFalse(first.IsSame(second))
        Assert.IsFalse(first.IsSame(Nothing))
    End Sub

    ''' <summary>ファイルパネルの知らせ（M4-363d）は、その持ち主だけが見分ける（保存の知らせなどは巻き込まない）。</summary>
    <TestMethod>
    Public Sub FilePanelNoticeIsOwnedOnlyByFilePanel()
        Dim tag As StatusNoticeTag = StatusNoticeTag.Create(StatusNoticeOwner.FilePanel)
        Assert.IsTrue(tag.IsOwnedBy(StatusNoticeOwner.FilePanel))
        Assert.IsFalse(tag.IsOwnedBy(StatusNoticeOwner.Saved))
        Assert.IsFalse(StatusNoticeTag.Create(StatusNoticeOwner.Saved).IsOwnedBy(StatusNoticeOwner.FilePanel))
    End Sub

    ''' <summary>持ち主なしの札は、持ち主で見分ける対象にならない（None を尋ねても、同じ札を比べても False）。</summary>
    <TestMethod>
    Public Sub NoneIsNeverOwnedNorSame()
        Assert.AreSame(StatusNoticeTag.None, StatusNoticeTag.Create(StatusNoticeOwner.None))
        Assert.IsFalse(StatusNoticeTag.None.IsOwnedBy(StatusNoticeOwner.None))
        Assert.IsFalse(StatusNoticeTag.None.IsOwnedBy(StatusNoticeOwner.Saving))
        Assert.IsFalse(StatusNoticeTag.None.IsSame(StatusNoticeTag.None))
    End Sub

End Class
