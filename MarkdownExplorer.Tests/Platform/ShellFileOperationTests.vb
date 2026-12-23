Imports System.IO
Imports System.Runtime.InteropServices
Imports MarkdownExplorer.Platform
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' IFileOperation をバックグラウンドの STA スレッドで呼ぶ基盤（M3-12。04 §9・§14）を、一時フォルダの中で確かめる。画面を出さないフラグ（FOF_NO_UI）で行い、
''' 削除はごみ箱を使わない（FOF_ALLOWUNDO を付けない）。ごみ箱への移動・進捗ダイアログは、ユーザーの環境に触れるので 07 §3 で確かめる。
''' </summary>
<TestClass>
Public Class ShellFileOperationTests

    Private _root As String
    Private _testFolder As TestFolder

    <TestInitialize>
    Public Sub CreateFolder()
        _testFolder = New TestFolder()
        _root = _testFolder.Path
        Directory.CreateDirectory(Path.Combine(_root, "a"))
        Directory.CreateDirectory(Path.Combine(_root, "b"))
        Directory.CreateDirectory(Path.Combine(_root, "dest"))
        File.WriteAllText(Path.Combine(_root, "a", "x.txt"), "x")
        File.WriteAllText(Path.Combine(_root, "b", "y.txt"), "y")
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If _testFolder IsNot Nothing Then _testFolder.Dispose()
    End Sub

    Private Function Run(build As Action(Of ShellFileOperation), Optional owner As IntPtr = Nothing) As FileOperationResult
        Return ShellFileOperation.RunAsync("テスト", owner, ShellFileOperation.FOF_NO_UI, build, Nothing).GetAwaiter().GetResult()
    End Function

    ''' <summary>親フォルダの違う 2 つの項目を、1 回の操作でまとめてコピーする（呼び出したスレッドではなく、別の STA スレッドで）。</summary>
    <TestMethod>
    Public Sub CopiesItemsFromDifferentParents()
        Dim dest As String = Path.Combine(_root, "dest")
        Dim result As FileOperationResult = Run(Sub(operation)
                                                    operation.QueueCopy(Path.Combine(_root, "a", "x.txt"), dest)
                                                    operation.QueueCopy(Path.Combine(_root, "b", "y.txt"), dest)
                                                End Sub)
        Assert.AreEqual(FileOperationOutcome.Completed, result.Outcome)
        Assert.IsTrue(File.Exists(Path.Combine(dest, "x.txt")))
        Assert.IsTrue(File.Exists(Path.Combine(dest, "y.txt")))
        Assert.IsTrue(File.Exists(Path.Combine(_root, "a", "x.txt")), "コピーなので元は残る")
    End Sub

    ''' <summary>移動・名前の変更・新しいフォルダ・（ごみ箱を使わない）削除。</summary>
    <TestMethod>
    Public Sub MovesRenamesCreatesAndDeletes()
        Dim dest As String = Path.Combine(_root, "dest")
        Assert.AreEqual(FileOperationOutcome.Completed, Run(Sub(operation) operation.QueueMove(Path.Combine(_root, "a", "x.txt"), dest)).Outcome)
        Assert.IsTrue(File.Exists(Path.Combine(dest, "x.txt")))
        Assert.IsFalse(File.Exists(Path.Combine(_root, "a", "x.txt")), "移したので元はない")
        Assert.AreEqual(FileOperationOutcome.Completed, Run(Sub(operation) operation.QueueRename(Path.Combine(dest, "x.txt"), "renamed.txt")).Outcome)
        Assert.IsTrue(File.Exists(Path.Combine(dest, "renamed.txt")))
        Assert.AreEqual(FileOperationOutcome.Completed, Run(Sub(operation) operation.QueueNewFolder(dest, "新しいフォルダ")).Outcome)
        Assert.IsTrue(Directory.Exists(Path.Combine(dest, "新しいフォルダ")))
        ' 新しいファイル（空。右クリックの「新規作成」。M4-71）
        Assert.AreEqual(FileOperationOutcome.Completed, Run(Sub(operation) operation.QueueNewFile(dest, "新しい Markdown ドキュメント.md")).Outcome)
        Assert.IsTrue(File.Exists(Path.Combine(dest, "新しい Markdown ドキュメント.md")))
        Assert.AreEqual(0L, New FileInfo(Path.Combine(dest, "新しい Markdown ドキュメント.md")).Length, "空のファイル")
        Assert.AreEqual(FileOperationOutcome.Completed, Run(Sub(operation) operation.QueueDelete(Path.Combine(_root, "b", "y.txt"))).Outcome)
        Assert.IsFalse(File.Exists(Path.Combine(_root, "b", "y.txt")))
    End Sub

    ''' <summary>
    ''' 同じフォルダへのコピー（貼り付け。M3-15）は、<c>FOF_RENAMEONCOLLISION</c> を付けると、OS が名前を変えて作る（「x - コピー.txt」など。名前は
    ''' OS の言語による）。元は残る。もう一度コピーしても、別の名前で作る。
    ''' </summary>
    <TestMethod>
    Public Sub CopiesIntoSameFolderWithNewName()
        Dim folder As String = Path.Combine(_root, "a")
        Dim source As String = Path.Combine(folder, "x.txt")
        For count As Integer = 1 To 2
            Dim result As FileOperationResult = ShellFileOperation.RunAsync("テスト", IntPtr.Zero, ShellFileOperation.FOF_NO_UI Or ShellFileOperation.FOF_RENAMEONCOLLISION,
                                                                            Sub(operation) operation.QueueCopy(source, folder), Nothing).GetAwaiter().GetResult()
            Assert.AreEqual(FileOperationOutcome.Completed, result.Outcome)
            Dim names As String() = Directory.GetFiles(folder).Select(Function(file) Path.GetFileName(file)).ToArray()
            Assert.AreEqual(count + 1, names.Length, String.Join(", ", names))
            Assert.IsTrue(names.All(Function(name) name.StartsWith("x", StringComparison.Ordinal) AndAlso name.EndsWith(".txt", StringComparison.Ordinal)), String.Join(", ", names))
        Next
    End Sub

    ''' <summary>進捗ダイアログの親に、ほかのスレッドのウィンドウを渡しても動く（UI スレッドのウィンドウを親にして、別のスレッドで行うため）。</summary>
    <TestMethod>
    Public Sub AcceptsOwnerWindowOfAnotherThread()
        ' このテストのスレッドで、見えないウィンドウを作る（操作は別の STA スレッドで行う）
        Dim handle As IntPtr = CreateWindowEx(0, "STATIC", "owner", 0, 0, 0, 10, 10, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero)
        Assert.AreNotEqual(IntPtr.Zero, handle)
        Try
            Dim result As FileOperationResult = Run(Sub(operation) operation.QueueCopy(Path.Combine(_root, "a", "x.txt"), Path.Combine(_root, "dest")), handle)
            Assert.AreEqual(FileOperationOutcome.Completed, result.Outcome)
        Finally
            DestroyWindow(handle)
        End Try
    End Sub

    <DllImport("user32.dll", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Shared Function CreateWindowEx(exStyle As Integer, className As String, windowName As String, style As Integer, x As Integer, y As Integer,
                                           width As Integer, height As Integer, parent As IntPtr, menu As IntPtr, instance As IntPtr, param As IntPtr) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Private Shared Function DestroyWindow(hwnd As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    ''' <summary>積む途中で項目が見つからなければ例外。行う途中の失敗（使用中で消せない）は Failed で、HRESULT と理由を返す。</summary>
    <TestMethod>
    Public Sub ReportsFailures()
        Assert.ThrowsExactly(Of FileNotFoundException)(
            Function() Run(Sub(operation) operation.QueueCopy(Path.Combine(_root, "a", "missing.txt"), Path.Combine(_root, "dest"))))
        Dim locked As String = Path.Combine(_root, "b", "y.txt")
        Using stream As New FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None)
            Dim result As FileOperationResult = Run(Sub(operation) operation.QueueDelete(locked))
            Assert.AreEqual(FileOperationOutcome.Failed, result.Outcome, "使用中のファイルは消せない（取り消しではなく失敗）")
            Assert.IsTrue(result.HResult < 0)
            Assert.IsFalse(String.IsNullOrWhiteSpace(result.Message), "理由の文がある")
            Assert.IsTrue(File.Exists(locked))
        End Using
    End Sub

    ''' <summary>
    ''' 結果の分け方: 項目の結果の失敗（取り消しでない）は失敗。取り消し（利用者の取り消し・E_ABORT・ERROR_CANCELLED、項目の取り消し、途中で止めた）は
    ''' 取り消し。全体の結果だけが失敗なら失敗。
    ''' </summary>
    <TestMethod>
    Public Sub ClassifiesOutcomes()
        Const SharingViolation As Integer = &H80070020
        Const UserCancelled As Integer = &H80270000
        Assert.AreEqual(FileOperationOutcome.Completed, ShellFileOperation.Classify(0, False, 0, False).Outcome)
        Dim failed As FileOperationResult = ShellFileOperation.Classify(0, True, SharingViolation, False)
        Assert.AreEqual(FileOperationOutcome.Failed, failed.Outcome, "全体の結果が成功でも、項目が失敗なら失敗")
        Assert.AreEqual(SharingViolation, failed.HResult)
        Assert.IsFalse(String.IsNullOrWhiteSpace(failed.Message))
        Assert.AreEqual(FileOperationOutcome.Canceled, ShellFileOperation.Classify(UserCancelled, True, 0, True).Outcome)
        Assert.AreEqual(FileOperationOutcome.Canceled, ShellFileOperation.Classify(&H80004004, False, 0, False).Outcome, "E_ABORT")
        Assert.AreEqual(FileOperationOutcome.Canceled, ShellFileOperation.Classify(&H800704C7, False, 0, False).Outcome, "ERROR_CANCELLED")
        Assert.AreEqual(FileOperationOutcome.Canceled, ShellFileOperation.Classify(0, True, 0, False).Outcome, "項目の失敗なしで途中で止めた")
        Assert.AreEqual(FileOperationOutcome.Failed, ShellFileOperation.Classify(&H80070005, False, 0, False).Outcome, "全体の結果だけが失敗")
        Assert.AreEqual(FileOperationOutcome.Failed, ShellFileOperation.Classify(UserCancelled, True, SharingViolation, True).Outcome,
                        "取り消しの前に失敗した項目があれば、失敗として残す")
    End Sub

End Class
