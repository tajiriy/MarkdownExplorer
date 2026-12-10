Imports MarkdownExplorer.Core.QuickAccess
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>利用として数える操作と時機、記録するパスの表記（02 §4.3、07 §1 #71・#81、M1-91）。</summary>
<TestClass>
Public Class UsagePolicyTests

    ''' <summary>検索結果・ピン・よく使う・最近使った・アドレスバーからはすぐ数え、一覧とドライブからは 3 秒表示してから、ほかは数えない。</summary>
    <TestMethod>
    Public Sub DecidesWhenToCount()
        For Each source As NavigationSource In {NavigationSource.SearchResult, NavigationSource.Pin, NavigationSource.Frequent, NavigationSource.Recent, NavigationSource.AddressBar}
            Assert.AreEqual(UsageTiming.Immediately, UsagePolicy.TimingOf(source), source.ToString())
        Next
        For Each source As NavigationSource In {NavigationSource.List, NavigationSource.Drive}
            Assert.AreEqual(UsageTiming.AfterDwell, UsagePolicy.TimingOf(source), source.ToString())
        Next
        Assert.AreEqual(UsageTiming.Never, UsagePolicy.TimingOf(NavigationSource.None))
        Assert.AreEqual(TimeSpan.FromSeconds(3), UsagePolicy.DwellTime)
    End Sub

    ''' <summary>
    ''' 割り当てたドライブと共有の表記: ルートの中にある表記にそろえる。どれもルートの中になければ、そのまま。ルートの中なら、ほかの表記は引かない。
    ''' </summary>
    <TestMethod>
    Public Sub ResolvesNotationToIndexedRoot()
        Dim roots As String() = {"\\nas\share\docs", "C:\work"}
        Dim isInside As Func(Of String, Boolean) =
            Function(path) roots.Any(Function(root) path.Equals(root, StringComparison.OrdinalIgnoreCase) OrElse path.StartsWith(root & "\", StringComparison.OrdinalIgnoreCase))
        Dim asked As New List(Of String)()
        Dim alternatives As Func(Of String, IEnumerable(Of String)) =
            Function(path)
                asked.Add(path)
                If path.StartsWith("Z:\", StringComparison.OrdinalIgnoreCase) Then Return {"\\nas\share" & path.Substring(2)}
                If path.StartsWith("\\nas\share", StringComparison.OrdinalIgnoreCase) Then Return {"Z:" & path.Substring("\\nas\share".Length)}
                Return Array.Empty(Of String)()
            End Function

        Assert.AreEqual("\\nas\share\docs\a.md", UsagePolicy.ResolvePath("Z:\docs\a.md", alternatives, isInside), "ルートの表記（UNC）にそろえる")
        Assert.AreEqual("\\nas\share\docs", UsagePolicy.ResolvePath("\\nas\share\docs", alternatives, isInside))
        Assert.AreEqual("\\nas\share\other", UsagePolicy.ResolvePath("Z:\other", alternatives, isInside), "どちらの表記もルートの外なら、共有の表記にそろえる")
        Assert.AreEqual("\\nas\share\other", UsagePolicy.ResolvePath("\\nas\share\other", alternatives, isInside), "共有の表記はそのまま")
        Assert.AreEqual("D:\x", UsagePolicy.ResolvePath("D:\x", alternatives, isInside), "ほかの表記がなければ、そのまま")
        asked.Clear()
        Assert.AreEqual("C:\work\b.md", UsagePolicy.ResolvePath("C:\work\b.md", alternatives, isInside))
        Assert.AreEqual(0, asked.Count, "ルートの中なら、ほかの表記を引かない（ネットワークを引かない）")
        Assert.AreEqual("Z:\docs", UsagePolicy.ResolvePath("Z:\docs", Nothing, isInside), "読み替えなし")
        Assert.AreEqual("Z:\docs", UsagePolicy.ResolvePath("Z:\docs", alternatives, Nothing), "ルートが分からない")
        Assert.ThrowsExactly(Of ArgumentException)(Sub() UsagePolicy.ResolvePath("", alternatives, isInside))
    End Sub

    ''' <summary>
    ''' 表示用の表記で移る先（07 §1 #315）: 表示用の表記が今も照合用と同じ場所を指せばその表記、ドライブの割り当てを変えた・外したら照合用の表記。
    ''' 同じ表記・空なら読み替えない。
    ''' </summary>
    <TestMethod>
    Public Sub ChoosesDisplayPathOnlyWhileItPointsToSamePlace()
        ' 偽の読み替え: 割り当てたドライブ（drives）を共有の表記にそろえる（UsagePolicy.ResolvePath と同じく、ルートの外は共有の表記）
        Dim drives As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {{"J:", "\\server\share"}}
        Dim asked As New List(Of String)()
        Dim resolve As Func(Of String, String) =
            Function(path)
                asked.Add(path)
                Dim remote As String = Nothing
                If path.Length >= 2 AndAlso drives.TryGetValue(path.Substring(0, 2), remote) Then Return remote & path.Substring(2)
                Return path
            End Function

        Assert.AreEqual("J:\docs", UsagePolicy.ChooseOpenPath("J:\docs", "\\server\share\docs", resolve), "同じ場所を指す")
        Assert.AreEqual("j:\DOCS\a.md", UsagePolicy.ChooseOpenPath("j:\DOCS\a.md", "\\SERVER\share\docs\A.md", resolve), "大文字小文字は区別しない")
        drives("J:") = "\\other\share"
        Assert.AreEqual("\\server\share\docs", UsagePolicy.ChooseOpenPath("J:\docs", "\\server\share\docs", resolve), "ほかの共有に割り当て直した")
        drives.Remove("J:")
        Assert.AreEqual("\\server\share\docs", UsagePolicy.ChooseOpenPath("J:\docs", "\\server\share\docs", resolve), "割り当てを外した")
        asked.Clear()
        Assert.AreEqual("\\server\share\docs", UsagePolicy.ChooseOpenPath(Nothing, "\\server\share\docs", resolve), "表示用の表記がない")
        Assert.AreEqual("\\server\share\docs", UsagePolicy.ChooseOpenPath("", "\\server\share\docs", resolve), "表示用の表記が空")
        Assert.AreEqual("D:\x", UsagePolicy.ChooseOpenPath("D:\x", "D:\x", resolve), "照合用と同じ表記")
        Assert.AreEqual(0, asked.Count, "同じ表記・空なら読み替えない（ネットワークを引かない）")
        Assert.AreEqual("\\server\share\docs", UsagePolicy.ChooseOpenPath("J:\docs", "\\server\share\docs", Function(path) CType(Nothing, String)), "読み替えの結果がない")
        Assert.ThrowsExactly(Of ArgumentException)(Function() UsagePolicy.ChooseOpenPath("J:\docs", "", resolve))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() UsagePolicy.ChooseOpenPath("J:\docs", "\\server\share\docs", Nothing))
    End Sub

    ''' <summary>
    ''' その場かぎりのパス（02 §5.6。M4-106）: 一時フォルダとその配下、zip の中は記録しない。zip 自身・名前が .zip のフォルダの中・一時フォルダに似た
    ''' 名前のフォルダは記録する。.zip の要素がなければ、ファイルに触れない。
    ''' </summary>
    <TestMethod>
    Public Sub SkipsTemporaryAndZipInnerPaths()
        Dim files As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"C:\work\a.zip"}
        Dim asked As New List(Of String)()
        Dim isFile As Func(Of String, Boolean) =
            Function(path)
                asked.Add(path)
                Return files.Contains(path)
            End Function
        Const temp As String = "C:\data\temp"

        Assert.IsTrue(UsagePolicy.IsTransientPath("C:\data\temp", temp, isFile))
        Assert.IsTrue(UsagePolicy.IsTransientPath("C:\DATA\Temp\run-1\zip\a.md", temp, isFile), "大文字小文字は区別しない")
        Assert.IsFalse(UsagePolicy.IsTransientPath("C:\data\temp2\a.md", temp, isFile), "名前が続くだけのフォルダは配下ではない")
        Assert.AreEqual(0, asked.Count, ".zip の要素がなければ、ファイルに触れない")

        Assert.IsTrue(UsagePolicy.IsTransientPath("C:\work\a.zip\docs", temp, isFile))
        Assert.IsTrue(UsagePolicy.IsTransientPath("C:\work\a.zip\docs\a.md", temp, isFile))
        Assert.IsFalse(UsagePolicy.IsTransientPath("C:\work\a.zip", temp, isFile), "zip 自身は記録する")
        Assert.IsFalse(UsagePolicy.IsTransientPath("C:\work\folder.zip\a.md", temp, isFile), "名前が .zip のフォルダの中")
        Assert.IsFalse(UsagePolicy.IsTransientPath("C:\work\a.md", Nothing, isFile), "一時フォルダを渡さなければ、zip だけを見る")
        Assert.IsFalse(UsagePolicy.IsTransientPath("", temp, isFile))
    End Sub

End Class
