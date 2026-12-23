Imports System.IO
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class SnapshotSaverTests

    ''' <summary>テストの組み立て: 一時フォルダ、小さな索引、保存してよいかと台帳の回数を差し替えられる保存の部品。</summary>
    Private NotInheritable Class Fixture
        Implements IDisposable

        Public ReadOnly Folder As String = IO.Path.Combine(IO.Path.GetTempPath(), "mdx-saver-" & Guid.NewGuid().ToString("N"))
        Public ReadOnly Path As String
        Public ReadOnly Store As IndexStore
        Public ReadOnly Saver As SnapshotSaver
        Public Allowed As Boolean = True
        Public RootsRevision As Long
        Public ReadOnly Roots As New List(Of SnapshotRoot)()
        Public UseStore As Boolean = True

        Public Sub New()
            Directory.CreateDirectory(Folder)
            Path = IO.Path.Combine(Folder, "index.bin")
            Dim index As New NameIndex(New TextNormalizer(True))
            index.Add(-1, "C:\", EntryFlags.Directory, 0US, 0, 0)
            Store = New IndexStore(index)
            Roots.Add(New SnapshotRoot(0US, "C:\", "hash", New DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc), TimeSpan.FromSeconds(1), 1))
            Saver = New SnapshotSaver(Path, Function() New DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc), NullLog.Instance,
                                      Function() If(UseStore, Store, Nothing), Function() Allowed, Function() Roots.ToList(), Function() RootsRevision)
        End Sub

        Public Sub AddEntry(name As String)
            Store.Submit(Sub(index) index.Add(0, name, EntryFlags.None, 0US, 1, 1)).GetAwaiter().GetResult()
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            Store.Dispose()
            Try
                Directory.Delete(Folder, True)
            Catch ex As IOException
                ' 後始末の失敗は無視する
            End Try
        End Sub

    End Class

    <TestMethod>
    Public Sub 始めは変わったものとして扱い_保存すると変わっていない()
        Using fixture As New Fixture()
            Assert.IsTrue(fixture.Saver.HasUnsavedChanges)
            Assert.IsTrue(fixture.Saver.SaveIfChanged())
            Assert.IsTrue(File.Exists(fixture.Path))
            Assert.IsFalse(fixture.Saver.HasUnsavedChanges)
            Assert.IsFalse(fixture.Saver.SaveIfChanged())
        End Using
    End Sub

    <TestMethod>
    Public Sub 読み込んだ版のままなら保存しない()
        Using fixture As New Fixture()
            fixture.Saver.MarkLoaded(fixture.Store.ContentVersion)
            Assert.IsFalse(fixture.Saver.HasUnsavedChanges)
            Assert.IsFalse(fixture.Saver.SaveIfChanged())
            Assert.IsFalse(File.Exists(fixture.Path))
        End Using
    End Sub

    <TestMethod>
    Public Sub 前の世代から読んだ印は変わったものとして扱う()
        Using fixture As New Fixture()
            fixture.Saver.MarkLoaded(-1)
            Assert.IsTrue(fixture.Saver.HasUnsavedChanges)
        End Using
    End Sub

    <TestMethod>
    Public Sub 索引の中身が変わると保存する()
        Using fixture As New Fixture()
            fixture.Saver.MarkLoaded(fixture.Store.ContentVersion)
            fixture.AddEntry("a.md")
            Assert.IsTrue(fixture.Saver.HasUnsavedChanges)
            Assert.IsTrue(fixture.Saver.SaveIfChanged())
            Assert.IsFalse(fixture.Saver.HasUnsavedChanges)
        End Using
    End Sub

    <TestMethod>
    Public Sub ルートの情報だけが変わっても保存する()
        Using fixture As New Fixture()
            fixture.Saver.MarkLoaded(fixture.Store.ContentVersion)
            Assert.IsFalse(fixture.Saver.HasUnsavedChanges)
            fixture.RootsRevision = 1
            Assert.IsTrue(fixture.Saver.HasUnsavedChanges)
            Assert.IsTrue(fixture.Saver.Save())
            Assert.IsFalse(fixture.Saver.HasUnsavedChanges)
        End Using
    End Sub

    <TestMethod>
    Public Sub 保存してはいけない間は書かない()
        Using fixture As New Fixture()
            fixture.Allowed = False
            Assert.IsFalse(fixture.Saver.Save())
            Assert.IsFalse(File.Exists(fixture.Path))
            fixture.UseStore = False
            fixture.Allowed = True
            Assert.IsFalse(fixture.Saver.Save())
            Assert.IsFalse(fixture.Saver.HasUnsavedChanges)
        End Using
    End Sub

    <TestMethod>
    Public Sub 保存した版を忘れると変わったものとして扱う()
        Using fixture As New Fixture()
            Assert.IsTrue(fixture.Saver.Save())
            Assert.IsFalse(fixture.Saver.HasUnsavedChanges)
            fixture.Saver.ForgetSavedVersion()
            Assert.IsTrue(fixture.Saver.HasUnsavedChanges)
        End Using
    End Sub

    <TestMethod>
    Public Sub 本体を捨てた後の最初の保存では前の世代を残さない()
        Using fixture As New Fixture()
            Assert.IsTrue(fixture.Saver.Save())
            Dim backup As String = fixture.Path & ".bak"
            ' 2 回目の保存で前の世代（.bak）ができる
            fixture.AddEntry("a.md")
            Assert.IsTrue(fixture.Saver.Save())
            Assert.IsTrue(File.Exists(backup))
            File.Delete(backup)
            ' 本体を捨てた印があれば、次の保存で壊れた本体を .bak に写さない
            fixture.Saver.MarkMainBroken()
            fixture.AddEntry("b.md")
            Assert.IsTrue(fixture.Saver.Save())
            Assert.IsFalse(File.Exists(backup))
            ' 保存できたので印は外れ、その次からは前の世代を残す
            fixture.AddEntry("c.md")
            Assert.IsTrue(fixture.Saver.Save())
            Assert.IsTrue(File.Exists(backup))
        End Using
    End Sub

End Class
