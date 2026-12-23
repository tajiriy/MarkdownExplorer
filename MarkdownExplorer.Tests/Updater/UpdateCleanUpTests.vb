Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Tests
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' 本体側の更新の片付け（<c>UpdateCoordinator.CleanUpAfterUpdate</c>。02 §11.4）と、更新中の印（<c>UpdateMark</c>。04 §10.1）。M4-331（T-01）。
''' 一時フォルダの中だけで確かめる。
''' </summary>
<TestClass>
Public Class UpdateCleanUpTests

    Private _root As String
    Private _testFolder As TestFolder
    Private _app As String
    Private _update As String

    <TestInitialize>
    Public Sub CreateFolders()
        _testFolder = New TestFolder()
        _root = _testFolder.Path
        _app = Path.Combine(_root, "app")
        _update = Path.Combine(_root, "data", "update")
        Directory.CreateDirectory(Path.Combine(_app, "sub"))
        Directory.CreateDirectory(_update)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolders()
        If _testFolder IsNot Nothing Then _testFolder.Dispose()
    End Sub

    ''' <summary>ミューテックスを別のスレッドで持つ（持ち主のスレッドが同じだと、取れてしまうため）。放すときは返した Action を呼ぶ。</summary>
    Private Shared Function HoldMutex(name As String) As Action
        Dim ready As New ManualResetEventSlim(False)
        Dim release As New ManualResetEventSlim(False)
        Dim worker As New Thread(Sub()
                                     Using held As New Mutex(True, name)
                                         ready.Set()
                                         release.Wait()
                                         held.ReleaseMutex()
                                     End Using
                                 End Sub)
        worker.Start()
        ready.Wait()
        Return Sub()
                   release.Set()
                   worker.Join()
               End Sub
    End Function

    ''' <summary>記録がなければ、exe のフォルダの一時のファイル（前の更新の退避・写しかけ）と <c>update\</c> の残りを消し、False を返す。ほかのファイルは消さない。</summary>
    <TestMethod>
    Public Sub RemovesLeftoversWhenNothingWasInterrupted()
        File.WriteAllText(Path.Combine(_app, "MarkdownExplorer.exe"), "x")
        File.WriteAllText(Path.Combine(_app, "MarkdownExplorer.dll.old-update"), "x")
        File.WriteAllText(Path.Combine(_app, "sub", "a.dll.new-update"), "x")
        File.WriteAllText(Path.Combine(_update, "zip.zip"), "x")
        Assert.IsFalse(MarkdownExplorer.UpdateCoordinator.CleanUpAfterUpdate(_app, _update, Path.Combine(_update, "journal.txt")))
        Assert.IsTrue(File.Exists(Path.Combine(_app, "MarkdownExplorer.exe")))
        Assert.IsFalse(File.Exists(Path.Combine(_app, "MarkdownExplorer.dll.old-update")))
        Assert.IsFalse(File.Exists(Path.Combine(_app, "sub", "a.dll.new-update")))
        Assert.IsFalse(File.Exists(Path.Combine(_update, "zip.zip")))
    End Sub

    ''' <summary>置き換えの記録が残っていれば（途中で止まった）、名前を替えて True を返し、退避したファイルは残す。記録（<c>journal-*.txt</c>）は <c>update\</c> の片付けでも消さない。</summary>
    <TestMethod>
    Public Sub KeepsLeftoversAndRecordWhenInterrupted()
        Dim journal As String = Path.Combine(_update, "journal.txt")
        File.WriteAllText(journal, "plan")
        File.WriteAllText(Path.Combine(_app, "MarkdownExplorer.dll.old-update"), "x")
        File.WriteAllText(Path.Combine(_update, "zip.zip"), "x")
        Assert.IsTrue(MarkdownExplorer.UpdateCoordinator.CleanUpAfterUpdate(_app, _update, journal))
        Assert.IsFalse(File.Exists(journal))
        Assert.AreEqual(1, Directory.GetFiles(_update, "journal-*.txt").Length)
        Assert.IsTrue(File.Exists(Path.Combine(_app, "MarkdownExplorer.dll.old-update")), "案内したファイルを残す")
        Assert.IsFalse(File.Exists(Path.Combine(_update, "zip.zip")))
        ' 次の起動: 知らせは出さない（False）が、名前を替えた記録がある間は一時のファイルを残す
        Assert.IsFalse(MarkdownExplorer.UpdateCoordinator.CleanUpAfterUpdate(_app, _update, journal))
        Assert.IsTrue(File.Exists(Path.Combine(_app, "MarkdownExplorer.dll.old-update")))
        Assert.AreEqual(1, Directory.GetFiles(_update, "journal-*.txt").Length)
    End Sub

    ''' <summary>更新中の印が持たれていれば、何も消さず何も知らせない（更新用の exe が置き換えている最中）。</summary>
    <TestMethod>
    Public Sub DoesNothingWhileUpdateMarkIsHeld()
        File.WriteAllText(Path.Combine(_update, "journal.txt"), "plan")
        File.WriteAllText(Path.Combine(_app, "MarkdownExplorer.dll.old-update"), "x")
        Dim release As Action = HoldMutex(MarkdownExplorer.UpdateMark.MutexName(_app))
        Try
            Assert.IsTrue(MarkdownExplorer.UpdateMark.IsHeld(_app))
            Assert.IsFalse(MarkdownExplorer.UpdateCoordinator.CleanUpAfterUpdate(_app, _update, Path.Combine(_update, "journal.txt")))
        Finally
            release()
        End Try
        Assert.IsTrue(File.Exists(Path.Combine(_update, "journal.txt")))
        Assert.IsTrue(File.Exists(Path.Combine(_app, "MarkdownExplorer.dll.old-update")))
        Assert.IsFalse(MarkdownExplorer.UpdateMark.IsHeld(_app), "持ち主がいなくなれば、持たれていない")
    End Sub

    ''' <summary>印の名前・引数のファイルは、フォルダ（末尾の区切り・大文字小文字の違いを除く）から決まる。</summary>
    <TestMethod>
    Public Sub MarkNamesFollowFolder()
        Assert.AreEqual(MarkdownExplorer.UpdateMark.MutexName(_app), MarkdownExplorer.UpdateMark.MutexName(_app.ToUpperInvariant() & "\"))
        Assert.AreNotEqual(MarkdownExplorer.UpdateMark.MutexName(_app), MarkdownExplorer.UpdateMark.MutexName(Path.Combine(_root, "other")))
        Assert.IsTrue(MarkdownExplorer.Updater.UpdaterArguments.IsArgsFileName(Path.GetFileName(MarkdownExplorer.UpdateMark.ArgsFile(_app))),
                      "本体が決める引数のファイルの名前は、更新用の exe が受け付ける形")
    End Sub

    ''' <summary>OnInitialize の知らせ（B-UP-02）: 置き換えの記録があり、印が持たれていなければ知らせて True。記録がない・印が持たれている間は知らせない。</summary>
    <TestMethod>
    Public Sub NoticesInterruptedUpdateBeforeCoreIsLoaded()
        Dim journal As String = Path.Combine(_update, "journal.txt")
        Dim shown As New List(Of String)()
        Dim show As Action(Of String) = Sub(text As String) shown.Add(text)
        Try
            Assert.IsFalse(MarkdownExplorer.UpdateMark.NoticeInterruptedUpdate(journal, _app, show), "記録がない")
            Assert.AreEqual(0, shown.Count)
            File.WriteAllText(journal, "plan")
            Dim release As Action = HoldMutex(MarkdownExplorer.UpdateMark.MutexName(_app))
            Try
                Assert.IsFalse(MarkdownExplorer.UpdateMark.NoticeInterruptedUpdate(journal, _app, show), "更新中（印が持たれている）")
            Finally
                release()
            End Try
            Assert.AreEqual(0, shown.Count)
            Assert.IsFalse(MarkdownExplorer.UpdateMark.InterruptedNoticeShown)
            Assert.IsTrue(MarkdownExplorer.UpdateMark.NoticeInterruptedUpdate(journal, _app, show))
            Assert.AreEqual(1, shown.Count)
            StringAssert.Contains(shown(0), "途中で止まりました")
            StringAssert.Contains(shown(0), _app)
            Assert.IsTrue(MarkdownExplorer.UpdateMark.InterruptedNoticeShown, "起動後の片付けが、同じ知らせを重ねて出さない")
            Assert.IsTrue(File.Exists(journal), "記録は替えない（起動後の片付けが名前を替える）")
        Finally
            MarkdownExplorer.UpdateMark.InterruptedNoticeShown = False
        End Try
    End Sub

    ''' <summary>
    ''' 更新中の起動の見送り（B-UP-05・S-22）: 印が持たれていれば引数を残して True。相対パスは今のフォルダで解いたフルパスにして残し（<c>--</c> の引数はそのまま）、
    ''' 更新の引数（<c>--updated-from=</c>・<c>--update-failed</c>）と、印が持たれていないときは見送らない。残すファイルが古ければ、更新が止まっているかもと知らせる。
    ''' </summary>
    <TestMethod>
    Public Sub DefersLaunchWhileUpdatingAndResolvesRelativePaths()
        Dim argsFile As String = MarkdownExplorer.UpdateMark.ArgsFile(_app)
        Dim shown As New List(Of String)()
        Dim show As Action(Of String) = Sub(text As String) shown.Add(text)
        Dim now As DateTime = DateTime.UtcNow
        Try
            Assert.IsFalse(MarkdownExplorer.UpdateMark.ShouldDefer({"a.md"}, _app, _root, now, show), "印が持たれていない")
            Assert.IsFalse(File.Exists(argsFile))
            Dim release As Action = HoldMutex(MarkdownExplorer.UpdateMark.MutexName(_app))
            Try
                Assert.IsFalse(MarkdownExplorer.UpdateMark.ShouldDefer({"--update-failed"}, _app, _root, now, show), "更新用の exe が起動したもの")
                Assert.IsFalse(MarkdownExplorer.UpdateMark.ShouldDefer({"--updated-from=0.9.1", "x.md"}, _app, _root, now, show))
                Assert.IsTrue(MarkdownExplorer.UpdateMark.ShouldDefer({"docs\a b.md", "--new-window", "C:\other\c.md"}, _app, _root, now, show))
                Assert.AreEqual(0, shown.Count, "新しい引数のファイルなら、知らせない")
                Dim line As String = File.ReadAllLines(argsFile).Single()
                Assert.AreEqual("""" & Path.Combine(_root, "docs", "a b.md") & """ --new-window C:\other\c.md", line, "相対パスは今のフォルダで解く")
                ' 古い引数のファイルが残っていれば、更新が止まっているかもしれない
                File.SetLastWriteTimeUtc(argsFile, now - MarkdownExplorer.UpdateMark.StaleAfter - TimeSpan.FromMinutes(1))
                Assert.IsTrue(MarkdownExplorer.UpdateMark.ShouldDefer({"b.md"}, _app, _root, now, show))
                Assert.AreEqual(1, shown.Count)
                StringAssert.Contains(shown(0), "MarkdownExplorer.Updater.exe")
                Assert.AreEqual(2, File.ReadAllLines(argsFile).Length, "引数は足して残す")
            Finally
                release()
            End Try
        Finally
            If File.Exists(argsFile) Then File.Delete(argsFile)
        End Try
    End Sub

    ''' <summary>更新中（印が持たれている）の診断のコマンドは、引数を残さずに見送る（測らずに終わる。更新の後の起動に診断のコマンドが混ざらないように。M4-378）。印がなければ見送らない。</summary>
    <TestMethod>
    Public Sub DiagnosticsLaunchWhileUpdatingIsDeferredWithoutSavingArguments()
        Dim argsFile As String = MarkdownExplorer.UpdateMark.ArgsFile(_app)
        Dim shown As New List(Of String)()
        Dim show As Action(Of String) = Sub(text As String) shown.Add(text)
        Try
            Assert.IsFalse(MarkdownExplorer.UpdateMark.ShouldDefer({"--diag-memory", "c"}, _app, _root, DateTime.UtcNow, show), "印が持たれていない")
            Dim release As Action = HoldMutex(MarkdownExplorer.UpdateMark.MutexName(_app))
            Try
                ' 古い引数のファイルがあっても、知らせない・足さない
                File.WriteAllText(argsFile, "old.md" & Environment.NewLine)
                File.SetLastWriteTimeUtc(argsFile, DateTime.UtcNow - MarkdownExplorer.UpdateMark.StaleAfter - TimeSpan.FromMinutes(1))
                Assert.IsTrue(MarkdownExplorer.UpdateMark.ShouldDefer({"--diag-memory", "c", "--count", "10"}, _app, _root, DateTime.UtcNow, show))
                Assert.AreEqual(0, shown.Count, "古い引数の知らせを出さない")
                Assert.AreEqual(1, File.ReadAllLines(argsFile).Length, "引数を足さない")
                File.Delete(argsFile)
                Assert.IsTrue(MarkdownExplorer.UpdateMark.ShouldDefer({"--diag-scan"}, _app, _root, DateTime.UtcNow, show))
                Assert.IsFalse(File.Exists(argsFile), "引数のファイルを作らない")
            Finally
                release()
            End Try
        Finally
            If File.Exists(argsFile) Then File.Delete(argsFile)
        End Try
    End Sub

    ''' <summary>診断のコマンド（先頭の引数が --diag- で始まる）の起動では、途中で止まった知らせを出さない（測る前提で、メッセージボックスで止まらないように）。</summary>
    <TestMethod>
    Public Sub DiagnosticsLaunchIsRecognizedByFirstArgument()
        Assert.IsTrue(MarkdownExplorer.UpdateMark.IsDiagnosticsLaunch({"--diag-scan", "C:\x"}))
        Assert.IsTrue(MarkdownExplorer.UpdateMark.IsDiagnosticsLaunch({"--DIAG-memory", "c"}))
        Assert.IsFalse(MarkdownExplorer.UpdateMark.IsDiagnosticsLaunch({"a.md", "--diag-scan"}), "先頭でない")
        Assert.IsFalse(MarkdownExplorer.UpdateMark.IsDiagnosticsLaunch(New String() {}))
        Assert.IsFalse(MarkdownExplorer.UpdateMark.IsDiagnosticsLaunch(Nothing))
    End Sub

End Class
