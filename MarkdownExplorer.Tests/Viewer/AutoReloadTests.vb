Imports System.IO
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Viewer
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ビューワの自動リロードの判断（02 §7.4。M2-44）。</summary>
<TestClass>
Public Class AutoReloadTests

    ''' <summary>文書の変更・削除、文書への名前の変更（置き換えによる保存）、文書からの名前の変更（移動）が、文書に関わる。ほかのファイルは関わらない。</summary>
    <TestMethod>
    Public Sub TouchesOnlyTheDocument()
        Const Document As String = "C:\docs\readme.md"
        Assert.IsTrue(AutoReload.Touches(Document, "C:\docs\readme.md", Nothing), "変更・削除")
        Assert.IsTrue(AutoReload.Touches(Document, "C:\DOCS\README.MD", Nothing), "大文字小文字は区別しない")
        Assert.IsTrue(AutoReload.Touches(Document, "C:\docs\readme.md", "C:\docs\readme.md.tmp"), "一時ファイルからの置き換え")
        Assert.IsTrue(AutoReload.Touches(Document, "C:\docs\readme.md.bak", "C:\docs\readme.md"), "文書からの名前の変更")
        Assert.IsFalse(AutoReload.Touches(Document, "C:\docs\other.md", Nothing), "ほかのファイル")
        Assert.IsFalse(AutoReload.Touches(Document, "C:\docs\readme.md.tmp", "C:\docs\x.tmp"), "ほかのファイルの名前の変更")
        Assert.IsFalse(AutoReload.Touches(Document, Nothing, Nothing))
        Assert.IsFalse(AutoReload.Touches(Nothing, "C:\docs\readme.md", Nothing), "監視している文書がない")
    End Sub

    ''' <summary>見つからなければ知らせ、共有違反・アクセス拒否はやり直し、それ以外は前の表示を残す。</summary>
    <TestMethod>
    Public Sub ClassifiesFailures()
        Assert.AreEqual(ReloadFailureKind.Gone, AutoReload.Classify(New FileNotFoundException()))
        Assert.AreEqual(ReloadFailureKind.Gone, AutoReload.Classify(New DirectoryNotFoundException()))
        Assert.AreEqual(ReloadFailureKind.Retry, AutoReload.Classify(New IOException("共有違反")))
        Assert.AreEqual(ReloadFailureKind.Retry, AutoReload.Classify(New UnauthorizedAccessException()))
        Assert.AreEqual(ReloadFailureKind.Keep, AutoReload.Classify(New PathTooLongException()))
        Assert.AreEqual(ReloadFailureKind.Keep, AutoReload.Classify(New ArgumentException()))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() AutoReload.Classify(Nothing))
    End Sub

    ''' <summary>版は、大きさと更新日時が同じなら同じ（属性だけの変化では読み直さない。M2-44a）。</summary>
    <TestMethod>
    Public Sub ComparesFileStamps()
        Dim time As New DateTime(2026, 12, 4, 3, 0, 0, DateTimeKind.Utc)
        Dim stamp As New FileStamp(100, time)
        Assert.IsTrue(stamp.SameAs(New FileStamp(100, time)))
        Assert.IsTrue(stamp.SameAs(FileStamp.For(New FileEntry("a.md", FileAttributes.Archive Or FileAttributes.ReadOnly, 100, time))), "属性は見ない")
        Assert.IsFalse(stamp.SameAs(New FileStamp(101, time)), "大きさ")
        Assert.IsFalse(stamp.SameAs(New FileStamp(100, time.AddTicks(1))), "更新日時")
        Assert.IsFalse(stamp.SameAs(Nothing))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() FileStamp.For(Nothing))
    End Sub

    ''' <summary>最後の知らせから 200ms 後に読む。続けて届けば延びるが、最初の知らせから 2 秒は超えない。</summary>
    <TestMethod>
    Public Sub DebouncesNotifications()
        Dim debounce As New ReloadDebounce()
        Assert.IsFalse(debounce.Pending)
        Assert.AreEqual(-1, debounce.DelayUntilDue(0))
        debounce.Notify(1000)
        Assert.IsTrue(debounce.Pending)
        Assert.AreEqual(200, debounce.DelayUntilDue(1000))
        Assert.AreEqual(50, debounce.DelayUntilDue(1150))
        ' 続けて届くと、最後の知らせから数え直す
        debounce.Notify(1150)
        Assert.AreEqual(200, debounce.DelayUntilDue(1150))
        Assert.AreEqual(0, debounce.DelayUntilDue(1350))
        Assert.AreEqual(0, debounce.DelayUntilDue(5000), "過ぎていれば 0")
        ' 届き続けても、最初の知らせから 2 秒で読む
        For now As Long = 1200 To 2900 Step 100
            debounce.Notify(now)
        Next
        Assert.AreEqual(100, debounce.DelayUntilDue(2900))
        debounce.Clear()
        Assert.IsFalse(debounce.Pending)
        Assert.AreEqual(-1, debounce.DelayUntilDue(3000))
        ' 捨てた後の知らせは、新しいまとまりの最初として数える
        debounce.Notify(10000)
        Assert.AreEqual(200, debounce.DelayUntilDue(10000))
    End Sub

End Class
