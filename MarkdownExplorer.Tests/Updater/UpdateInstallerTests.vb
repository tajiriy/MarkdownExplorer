Imports System.IO
Imports MarkdownExplorer.Updater
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>更新用の exe の置き換え（04 §10.1 の 2 段階の置き換え。M4-63）。一時フォルダで、新しい版・元の版・使用中のファイルを作って確かめる。</summary>
<TestClass>
Public Class UpdateInstallerTests

    Private _folder As String
    Private _source As String
    Private _target As String
    Private _journal As String
    Private ReadOnly _messages As New List(Of String)()

    <TestInitialize>
    Public Sub CreateFolders()
        _folder = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        _source = Path.Combine(_folder, "update", "v0.9.1", "MarkdownExplorer-v0.9.1-win-x64")
        _target = Path.Combine(_folder, "app")
        _journal = Path.Combine(_folder, "data", "update", "journal.txt")
        Directory.CreateDirectory(_source)
        Directory.CreateDirectory(_target)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If Directory.Exists(_folder) Then Directory.Delete(_folder, True)
    End Sub

    Private Shared Sub Put(folder As String, relative As String, text As String)
        Dim path As String = IO.Path.Combine(folder, relative)
        Directory.CreateDirectory(IO.Path.GetDirectoryName(path))
        File.WriteAllText(path, text)
    End Sub

    Private Function NewInstaller() As UpdateInstaller
        Return New UpdateInstaller(_source, _target, _journal, AddressOf _messages.Add, retryCount:=2, retryDelay:=TimeSpan.FromMilliseconds(1))
    End Function

    ''' <summary>計画は展開した全ファイルで、本体の exe を最後にする。</summary>
    <TestMethod>
    Public Sub PlansMainExeLast()
        Put(_source, "MarkdownExplorer.exe", "new")
        Put(_source, "Assets\web\a.css", "new")
        Put(_source, "MarkdownExplorer.Core.dll", "new")
        Put(_source, "Z.dll", "new")
        Dim plan As List(Of String) = UpdateInstaller.Plan(_source)
        Assert.AreEqual(4, plan.Count)
        Assert.AreEqual("MarkdownExplorer.exe", plan(plan.Count - 1))
        CollectionAssert.Contains(plan, "Assets\web\a.css")
    End Sub

    ''' <summary>
    ''' 置き換える: 新しい中身になり、新しいフォルダ・ファイルは足し、新しい版にないファイルは残す。一時のファイル・退避・記録は残らない。
    ''' 前から残っていた一時のファイルと journal-*.txt も消す。
    ''' </summary>
    <TestMethod>
    Public Sub ReplacesFilesAndCleansUp()
        Put(_source, "MarkdownExplorer.exe", "exe-new")
        Put(_source, "Core.dll", "core-new")
        Put(_source, "Assets\web\new.js", "js-new")
        Put(_target, "MarkdownExplorer.exe", "exe-old")
        Put(_target, "Core.dll", "core-old")
        Put(_target, "Obsolete.dll", "keep")
        Put(_target, "Core.dll.old-update", "stale")
        Put(_target, "Assets\web\x.js.new-update", "stale")
        Put(Path.GetDirectoryName(_journal), "journal-20261201-000000.txt", "old")
        Assert.AreEqual(InstallResult.Succeeded, NewInstaller().Install())
        Assert.AreEqual("exe-new", File.ReadAllText(Path.Combine(_target, "MarkdownExplorer.exe")))
        Assert.AreEqual("core-new", File.ReadAllText(Path.Combine(_target, "Core.dll")))
        Assert.AreEqual("js-new", File.ReadAllText(Path.Combine(_target, "Assets\web\new.js")))
        Assert.AreEqual("keep", File.ReadAllText(Path.Combine(_target, "Obsolete.dll")), "新しい版にないファイルは残す")
        Assert.AreEqual(0, Directory.EnumerateFiles(_target, "*-update", SearchOption.AllDirectories).Count(), "一時のファイル・退避は残らない")
        Assert.IsFalse(File.Exists(_journal))
        Assert.AreEqual(0, Directory.EnumerateFiles(Path.GetDirectoryName(_journal), "journal-*.txt").Count())
    End Sub

    ''' <summary>入れ替えの途中で使用中のファイルに当たったら、替えたものを戻し、一時のファイルを消す（元の版のまま。記録も消す）。</summary>
    <TestMethod>
    Public Sub RestoresWhenAFileIsInUse()
        Put(_source, "A.dll", "a-new")
        Put(_source, "B.dll", "b-new")
        Put(_source, "MarkdownExplorer.exe", "exe-new")
        Put(_source, "New.dll", "n-new")
        Put(_target, "A.dll", "a-old")
        Put(_target, "B.dll", "b-old")
        Put(_target, "MarkdownExplorer.exe", "exe-old")
        ' 本体の exe を、削除を許さずに開いておく（動いているプロセスのように）。A・B・New は先に入れ替わり、exe で失敗する
        Using holder As New FileStream(Path.Combine(_target, "MarkdownExplorer.exe"), FileMode.Open, FileAccess.Read, FileShare.Read)
            Assert.AreEqual(InstallResult.Restored, NewInstaller().Install())
        End Using
        Assert.AreEqual("a-old", File.ReadAllText(Path.Combine(_target, "A.dll")))
        Assert.AreEqual("b-old", File.ReadAllText(Path.Combine(_target, "B.dll")))
        Assert.AreEqual("exe-old", File.ReadAllText(Path.Combine(_target, "MarkdownExplorer.exe")))
        Assert.IsFalse(File.Exists(Path.Combine(_target, "New.dll")), "足したファイルは消す")
        Assert.AreEqual(0, Directory.EnumerateFiles(_target, "*-update", SearchOption.AllDirectories).Count())
        Assert.IsFalse(File.Exists(_journal))
    End Sub

    ''' <summary>
    ''' File.Replace が途中まで進んで失敗した状態（元が退避に移り、置き換える先がない）からのやり直しは、退避から戻してから入れ替える（元のファイルを失わない）。
    ''' </summary>
    <TestMethod>
    Public Sub ReplaceOneRecoversFromPartialReplace()
        Dim path As String = IO.Path.Combine(_target, "A.dll")
        File.WriteAllText(path & UpdateInstaller.OldSuffix, "a-original")
        File.WriteAllText(path & UpdateInstaller.NewSuffix, "a-new")
        UpdateInstaller.ReplaceOne(path)
        Assert.AreEqual("a-new", File.ReadAllText(path))
        Assert.AreEqual("a-original", File.ReadAllText(path & UpdateInstaller.OldSuffix), "元のファイルは退避に残る（戻せる）")
        Assert.IsFalse(File.Exists(path & UpdateInstaller.NewSuffix))
    End Sub

    ''' <summary>前から残っていた退避を消せなければ、そのファイルは替えずに止め、ほかを戻す（古い退避を元のファイルと取り違えない）。</summary>
    <TestMethod>
    Public Sub DoesNotRestoreStaleBackup()
        Put(_source, "A.dll", "a-new")
        Put(_source, "MarkdownExplorer.exe", "exe-new")
        Put(_target, "A.dll", "a-old")
        Put(_target, "MarkdownExplorer.exe", "exe-old")
        Put(_target, "MarkdownExplorer.exe.old-update", "stale")
        Using holder As New FileStream(Path.Combine(_target, "MarkdownExplorer.exe.old-update"), FileMode.Open, FileAccess.Read, FileShare.Read)
            Assert.AreEqual(InstallResult.Restored, NewInstaller().Install())
        End Using
        Assert.AreEqual("a-old", File.ReadAllText(Path.Combine(_target, "A.dll")))
        Assert.AreEqual("exe-old", File.ReadAllText(Path.Combine(_target, "MarkdownExplorer.exe")), "古い退避で上書きしない")
    End Sub

    ''' <summary>一時の名前で写せなかったら（置き換える先のフォルダに同じ名前のフォルダがあるなど）、何も替えずに終わる。</summary>
    <TestMethod>
    Public Sub LeavesTargetUntouchedWhenStagingFails()
        Put(_source, "A.dll", "a-new")
        Put(_source, "MarkdownExplorer.exe", "exe-new")
        Put(_target, "A.dll", "a-old")
        Put(_target, "MarkdownExplorer.exe", "exe-old")
        Directory.CreateDirectory(Path.Combine(_target, "MarkdownExplorer.exe.new-update"))
        Assert.AreEqual(InstallResult.Restored, NewInstaller().Install())
        Assert.AreEqual("a-old", File.ReadAllText(Path.Combine(_target, "A.dll")))
        Assert.IsFalse(File.Exists(Path.Combine(_target, "A.dll.new-update")), "写したものは消す")
        Assert.IsFalse(File.Exists(_journal))
    End Sub

    ''' <summary>
    ''' 戻すのにも失敗したら（退避したファイルを開いたままにする）、RestoreFailed を返し、記録（journal）を残す（次の起動で知らせる。02 §11.4）。
    ''' </summary>
    <TestMethod>
    Public Sub KeepsJournalWhenRestoreFails()
        Put(_source, "A.dll", "a-new")
        Put(_source, "MarkdownExplorer.exe", "exe-new")
        Put(_target, "A.dll", "a-old")
        Put(_target, "MarkdownExplorer.exe", "exe-old")
        ' exe を開いて入れ替えを失敗させ、A の退避（A.dll.old-update）も開いて戻しを失敗させる。A の退避は入れ替えの後にできるので、
        ' 記録の「replaced A.dll」を見てから開く
        Dim exeHolder As New FileStream(Path.Combine(_target, "MarkdownExplorer.exe"), FileMode.Open, FileAccess.Read, FileShare.Read)
        Dim backupHolder As FileStream = Nothing
        Dim watcher As New Threading.Thread(Sub()
                                                For i As Integer = 1 To 2000
                                                    Dim backup As String = Path.Combine(_target, "A.dll.old-update")
                                                    If File.Exists(backup) Then
                                                        Try
                                                            backupHolder = New FileStream(backup, FileMode.Open, FileAccess.Read, FileShare.Read)
                                                            Return
                                                        Catch ex As IOException
                                                        End Try
                                                    End If
                                                    Threading.Thread.Sleep(1)
                                                Next
                                            End Sub)
        Try
            watcher.Start()
            ' exe の入れ替えのやり直しの間（200 回 × 20ms）に、退避を開く。退避の戻しも同じ回数やり直してから失敗する
            Dim slow As New UpdateInstaller(_source, _target, _journal, AddressOf _messages.Add, retryCount:=200, retryDelay:=TimeSpan.FromMilliseconds(20))
            Dim result As InstallResult = slow.Install()
            watcher.Join()
            Assert.IsNotNull(backupHolder, "退避のファイルを開けた")
            Assert.AreEqual(InstallResult.RestoreFailed, result)
            Assert.IsTrue(File.Exists(_journal), "記録を残す")
            StringAssert.Contains(File.ReadAllText(_journal), "restore-failed")
        Finally
            exeHolder.Dispose()
            If backupHolder IsNot Nothing Then backupHolder.Dispose()
        End Try
    End Sub

End Class
