Imports MarkdownExplorer.Core.QuickAccess
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>「この場所の履歴を記録しない」（02 §4.5、07 §1 #182。M3-37）の判定と、既存の記録の削除。</summary>
<TestClass>
Public Class UsageExclusionTests

    ''' <summary>
    ''' 場所そのものと配下（フォルダ・ファイル）を記録しない。名前の頭が同じだけの別のフォルダ（C:\work2）は含まない。大文字小文字・末尾の区切り・
    ''' <c>\\?\</c> の形は区別しない。ドライブの直下と共有も場所にできる。絶対パスでないものは記録しない場所にしない（判定もしない）。
    ''' </summary>
    <TestMethod>
    Public Sub CoversLocationAndDescendants()
        Dim exclusion As New UsageExclusion({"C:\work\", "\\nas\share\private", "D:\", "relative\path", "", "\\?\C:\long"})
        CollectionAssert.AreEqual({"C:\work", "\\nas\share\private", "D:\"}, exclusion.Locations.ToArray(), "使えない形は飛ばす")
        Assert.IsTrue(exclusion.Covers("C:\work"))
        Assert.IsTrue(exclusion.Covers("c:\WORK\docs\a.md"))
        Assert.IsTrue(exclusion.Covers("\\?\C:\work\docs"))
        Assert.IsTrue(exclusion.Covers("C:\work\"))
        Assert.IsFalse(exclusion.Covers("C:\work2"), "名前の頭が同じだけの別のフォルダ")
        Assert.IsFalse(exclusion.Covers("C:\"), "親は含まない")
        Assert.IsTrue(exclusion.Covers("\\NAS\share\private\x.txt"))
        Assert.IsFalse(exclusion.Covers("\\nas\share\public"))
        Assert.IsTrue(exclusion.Covers("D:\anything\x"), "ドライブの直下なら、ドライブ全体")
        Assert.IsFalse(exclusion.Covers("relative\path"))
        Assert.IsFalse(exclusion.Covers(""))
        Assert.IsTrue(New UsageExclusion(New String() {}).IsEmpty)
        Assert.IsTrue(UsageExclusion.IsSameOrUnder("C:\a\b", "C:\a"))
        Assert.IsFalse(UsageExclusion.IsSameOrUnder("C:\ab", "C:\a"))
        Assert.IsNull(UsageExclusion.Normalize("\\.\pipe\x"))
    End Sub

    ''' <summary>割り当てたドライブ（Z:\x）と共有（\\server\share\x）の表記は同じ場所として扱う（どちらで足しても、どちらで使っても記録しない）。</summary>
    <TestMethod>
    Public Sub TreatsMappedDriveAndShareAsSame()
        Dim alternatives As Func(Of String, IEnumerable(Of String)) =
            Function(path)
                If path.StartsWith("Z:\", StringComparison.OrdinalIgnoreCase) Then Return {"\\server\share\" & path.Substring(3)}
                If path.StartsWith("\\server\share\", StringComparison.OrdinalIgnoreCase) Then Return {"Z:\" & path.Substring("\\server\share\".Length)}
                Return New String() {}
            End Function
        Dim byDrive As New UsageExclusion({"Z:\x"}, alternatives)
        CollectionAssert.AreEqual({"Z:\x", "\\server\share\x"}, byDrive.Locations.ToArray())
        Assert.IsTrue(byDrive.Covers("\\server\share\x\y.md"))
        Assert.IsTrue(byDrive.Covers("Z:\x\y"))
        Dim byShare As New UsageExclusion({"\\server\share\x", "Z:\x"}, alternatives)
        CollectionAssert.AreEqual({"\\server\share\x", "Z:\x"}, byShare.Locations.ToArray(), "同じ場所は 1 つだけ")
        Assert.IsTrue(byShare.Covers("Z:\X\Y"))
        Assert.IsFalse(byShare.Covers("Z:\xy"))
    End Sub

    ''' <summary>
    ''' 足した場所とその配下の既存の記録を消す（よく使う〔外した印の行も〕・最近使った）。名前の頭が同じだけの別のフォルダと、ほかの場所は残す。
    ''' 消したら変更を知らせる。
    ''' </summary>
    <TestMethod>
    Public Sub RemovesRecordsUnderLocations()
        Dim folder As String = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(folder)
        Try
            Dim database As New AppDatabase(IO.Path.Combine(folder, "app.db"))
            database.Initialize()
            Dim usage As New UsageStore(database)
            Dim recent As New RecentStore(database)
            Dim paths As String() = {"C:\work", "C:\work\docs", "C:\work\docs\a.md", "C:\work2", "C:\other", "\\nas\share\x\y", "D:\日本語\𠀋\z"}
            For Each path As String In paths
                usage.RecordUse(path, Not path.EndsWith(".md", StringComparison.Ordinal))
                recent.RecordUse(path, True)
            Next
            usage.SetHidden("C:\work\docs", True)
            Dim changes As Integer = 0
            AddHandler usage.Changed, Sub(sender, e) changes += 1
            AddHandler recent.Changed, Sub(sender, e) changes += 1
            Dim exclusion As New UsageExclusion({"c:\WORK", "\\nas\share\x", "D:\日本語\𠀋"})
            Assert.AreEqual(5, usage.RemoveUnder(exclusion.Locations))
            Assert.AreEqual(5, recent.RemoveUnder(exclusion.Locations))
            CollectionAssert.AreEquivalent({"C:\work2", "C:\other"}, usage.GetAll().Select(Function(entry) entry.Path).ToArray())
            CollectionAssert.AreEquivalent({"C:\work2", "C:\other"}, recent.GetLatest(100).Select(Function(entry) entry.Path).ToArray())
            Assert.AreEqual(2, changes)
            Assert.AreEqual(0, usage.RemoveUnder(exclusion.Locations), "もうない")
            Assert.AreEqual(0, recent.RemoveUnder(exclusion.Locations))
            Assert.AreEqual(2, changes, "消さなかったら知らせない")
            Assert.AreEqual(2, usage.RemoveUnder({"C:\"}), "ドライブの直下なら、ドライブ全体")
        Finally
            IO.Directory.Delete(folder, True)
        End Try
    End Sub

End Class
