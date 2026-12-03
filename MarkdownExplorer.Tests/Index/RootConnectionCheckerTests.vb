Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class RootConnectionCheckerTests

    ''' <summary>テスト用の属性の読み手。パスごとに、属性か例外を返すか、止まる（放すまで返らない）。</summary>
    Private NotInheritable Class FakeReader
        Implements IFileAttributesReader

        Public ReadOnly Answers As New Dictionary(Of String, Func(Of FileAttributes))(StringComparer.OrdinalIgnoreCase)
        Public ReadOnly Release As New ManualResetEventSlim(False)
        Public Calls As Integer

        Public Function GetAttributes(path As String) As FileAttributes Implements IFileAttributesReader.GetAttributes
            Interlocked.Increment(Calls)
            Dim answer As Func(Of FileAttributes) = Nothing
            If Not Answers.TryGetValue(path, answer) Then Throw New DirectoryNotFoundException(path)
            Return answer()
        End Function

        Public Sub Hang(path As String)
            Answers(path) =
                Function()
                    Release.Wait(TimeSpan.FromSeconds(30))
                    Return FileAttributes.Directory
                End Function
        End Sub

        Public Sub Folder(path As String)
            Answers(path) = Function() FileAttributes.Directory
        End Sub

        Public Sub Fail(path As String, failure As Exception)
            Answers(path) =
                Function()
                    Throw failure
                End Function
        End Sub

    End Class

    ''' <summary>フォルダがあればつながっている。アクセス拒否も、フォルダはあるのでつながっている扱い。ファイルならフォルダがない扱い。</summary>
    <TestMethod>
    Public Sub ConnectedWhenFolderReadable()
        Dim reader As New FakeReader()
        reader.Folder("D:\data")
        reader.Fail("\\nas\share\docs", New UnauthorizedAccessException("拒否"))
        reader.Answers("D:\file") = Function() FileAttributes.Archive
        reader.Folder("D:\")
        Dim checker As New RootConnectionChecker(reader)
        Assert.AreEqual(RootConnectionState.Connected, checker.Check("D:\data", CancellationToken.None).State)
        Dim denied As RootConnectionResult = checker.Check("\\nas\share\docs", CancellationToken.None)
        Assert.AreEqual(RootConnectionState.Connected, denied.State)
        Assert.IsInstanceOfType(Of UnauthorizedAccessException)(denied.Failure)
        Assert.AreEqual(RootConnectionState.Missing, checker.Check("D:\file", CancellationToken.None).State)
    End Sub

    ''' <summary>
    ''' 応答がなければ、時間切れで未接続（止まった呼び出しは待たない）。前の確認がまだ返っていなければ、取りに行かずに未接続（02 §2.7、M1-49）。
    ''' </summary>
    <TestMethod>
    Public Sub HangingRootIsDisconnected()
        Dim reader As New FakeReader()
        reader.Hang("\\nas\share")
        Dim checker As New RootConnectionChecker(reader, TimeSpan.FromMilliseconds(200))
        Dim watch As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
        Dim first As RootConnectionResult = checker.Check("\\nas\share", CancellationToken.None)
        Assert.AreEqual(RootConnectionState.Disconnected, first.State)
        Assert.IsTrue(first.TimedOut)
        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(10), "止まった呼び出しを待たない")
        Dim second As RootConnectionResult = checker.Check("\\nas\share", CancellationToken.None)
        Assert.AreEqual(RootConnectionState.Disconnected, second.State)
        Assert.AreEqual(1, Volatile.Read(reader.Calls), "前の確認が返るまで、新しく取りに行かない")
        reader.Release.Set()
        ' 返ったら、次の確認は取りに行く
        Dim deadline As DateTime = DateTime.UtcNow.AddSeconds(10)
        Dim third As RootConnectionResult = Nothing
        Do
            Thread.Sleep(20)
            third = checker.Check("\\nas\share", CancellationToken.None)
        Loop While third.State <> RootConnectionState.Connected AndAlso DateTime.UtcNow < deadline
        Assert.AreEqual(RootConnectionState.Connected, third.State)
        reader.Release.Dispose()
    End Sub

    ''' <summary>フォルダがないとき、ドライブ（共有）の直下があれば「フォルダがない」、なければ未接続。ネットワークの失敗は未接続。</summary>
    <TestMethod>
    Public Sub DistinguishesMissingFolderFromMissingVolume()
        Dim reader As New FakeReader()
        reader.Folder("C:\")
        reader.Folder("\\nas\share")
        reader.Fail("\\nas\other", New IOException("ネットワーク パスが見つかりません"))
        Dim checker As New RootConnectionChecker(reader)
        Assert.AreEqual(RootConnectionState.Missing, checker.Check("C:\gone", CancellationToken.None).State)
        Assert.AreEqual(RootConnectionState.Missing, checker.Check("\\nas\share\gone\deeper", CancellationToken.None).State)
        Assert.AreEqual(RootConnectionState.Disconnected, checker.Check("E:\data", CancellationToken.None).State, "ドライブがない")
        Assert.AreEqual(RootConnectionState.Disconnected, checker.Check("E:\", CancellationToken.None).State)
        Dim before As Integer = reader.Calls
        Assert.AreEqual(RootConnectionState.Disconnected, checker.Check("\\?\E:\", CancellationToken.None).State)
        Assert.AreEqual(before + 1, reader.Calls, "形が違っても、ドライブの直下を二重に確かめない")
        Assert.AreEqual(RootConnectionState.Missing, checker.Check("\\?\UNC\nas\share\gone\", CancellationToken.None).State)
        Assert.ThrowsExactly(Of ArgumentException)(Sub() checker.Check("relative", CancellationToken.None))
        Dim network As RootConnectionResult = checker.Check("\\nas\other", CancellationToken.None)
        Assert.AreEqual(RootConnectionState.Disconnected, network.State)
        Assert.IsInstanceOfType(Of IOException)(network.Failure)
        Assert.IsFalse(network.TimedOut)
    End Sub

    <TestMethod>
    Public Sub HonorsCancellation()
        Dim reader As New FakeReader()
        reader.Hang("D:\slow")
        Dim checker As New RootConnectionChecker(reader, TimeSpan.FromSeconds(30))
        Using cancel As New CancellationTokenSource(TimeSpan.FromMilliseconds(100))
            Assert.ThrowsExactly(Of OperationCanceledException)(Sub() checker.Check("D:\slow", cancel.Token))
        End Using
        reader.Release.Set()
    End Sub

End Class
