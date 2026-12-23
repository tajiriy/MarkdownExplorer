Imports System.Diagnostics
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>アドレスバーの補完（02 §5.1、M1-97）。</summary>
<TestClass>
Public Class PathCompletionTests

    Private Shared Function Add(index As NameIndex, parent As Integer, name As String, Optional flags As EntryFlags = EntryFlags.None) As Integer
        Return index.Add(parent, name, flags, 0US, 0, 0)
    End Function

    Private Shared Function Paths(items As List(Of PathCompletionItem)) As String()
        Return items.Select(Function(item) item.Path).ToArray()
    End Function

    Private Shared Function BuildIndex() As NameIndex
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim work As Integer = Add(index, -1, "D:\work", EntryFlags.Directory)
        Add(index, work, "Docs", EntryFlags.Directory)
        Add(index, work, "doc10", EntryFlags.Directory)
        Add(index, work, "doc2", EntryFlags.Directory)
        Add(index, work, "docs.md")
        Add(index, work, "design.md")
        Add(index, work, "docs-hidden", EntryFlags.Directory Or EntryFlags.Hidden)
        Dim removed As Integer = Add(index, work, "doc-removed", EntryFlags.Directory)
        index.Delete(removed)
        Add(index, -1, "D:\work\sub\inner", EntryFlags.Directory)
        Add(index, -1, "\\nas\share", EntryFlags.Directory)
        Return index
    End Function

    ''' <summary>入力したフォルダの直下から、名前が先頭で一致するものを、フォルダが先・名前の順（数字は数として）に返す。隠し・削除済みは除く。</summary>
    <TestMethod>
    Public Sub CompletesChildrenByPrefix()
        Dim index As NameIndex = BuildIndex()
        CollectionAssert.AreEqual({"D:\work\doc2", "D:\work\doc10", "D:\work\Docs", "D:\work\docs.md"},
                                  Paths(PathCompletion.Complete(index, "D:\work\doc", False)), "大文字小文字は区別しない。入力の表記はそのまま")
        CollectionAssert.AreEqual({"d:\WORK\doc2", "d:\WORK\doc10", "d:\WORK\Docs", "d:\WORK\docs-hidden", "d:\WORK\docs.md"},
                                  Paths(PathCompletion.Complete(index, "d:\WORK\doc", True)), "隠しも出す")
        Dim all As List(Of PathCompletionItem) = PathCompletion.Complete(index, "D:\work\", False)
        CollectionAssert.AreEqual({"D:\work\doc2", "D:\work\doc10", "D:\work\Docs", "D:\work\sub", "D:\work\design.md", "D:\work\docs.md"}, Paths(all),
                                  "区切りで終われば直下をすべて。下にあるルート（D:\work\sub\inner）は次の階層の名前（sub）を出す")
        Assert.IsTrue(all(0).IsFolder)
        Assert.IsFalse(all(all.Count - 1).IsFolder)
        Assert.AreEqual(2, PathCompletion.Complete(index, "D:\work\", False, limit:=2).Count)
        Assert.AreEqual(0, PathCompletion.Complete(index, "D:\work\x", False).Count)
        CollectionAssert.AreEqual({"D:\work"}, Paths(PathCompletion.Complete(index, "D:\work", False)), "区切りで終わらなければ、その名前自身（ルート）を出す")
    End Sub

    ''' <summary>索引のルートより上のフォルダ・共有のサーバーを打ったときは、下にあるルートの次の階層の名前を出す。サーバーだけ（\\）の下は探さない。</summary>
    <TestMethod>
    Public Sub CompletesTowardRoots()
        Dim index As NameIndex = BuildIndex()
        CollectionAssert.AreEqual({"D:\work"}, Paths(PathCompletion.Complete(index, "D:\w", False)))
        CollectionAssert.AreEqual({"D:\work"}, Paths(PathCompletion.Complete(index, "D:\", False)), "D:\work と D:\work\sub\inner は、どちらも work")
        CollectionAssert.AreEqual({"\\nas\share"}, Paths(PathCompletion.Complete(index, "\\nas\", False)))
        CollectionAssert.AreEqual({"D:\work\sub\inner"}, Paths(PathCompletion.Complete(index, "D:\work\sub\", False)))
        Assert.AreEqual(0, PathCompletion.Complete(index, "\\", False).Count)
        Assert.AreEqual(0, PathCompletion.Complete(index, "\\n", False).Count)
        Assert.AreEqual(0, PathCompletion.Complete(index, "E:\", False).Count)
        Assert.AreEqual(0, PathCompletion.Complete(index, "", False).Count)
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() PathCompletion.Complete(Nothing, "D:\", False))
    End Sub

    ''' <summary>入力を、補完の元にする絶対パスの途中にする（環境変数・引用符・「/」・相対の入力）。整えずに、名前の途中と末尾の区切りを残す。</summary>
    <TestMethod>
    Public Sub ConvertsInputToAbsolutePrefix()
        Environment.SetEnvironmentVariable("MDX_COMPLETION_TEST", "D:\work")
        Try
            Assert.AreEqual("D:\work\do", PathCompletion.ToAbsolutePrefix("%MDX_COMPLETION_TEST%\do", Nothing))
            Assert.AreEqual("D:\work\", PathCompletion.ToAbsolutePrefix("  ""D:/work/", Nothing))
            Assert.AreEqual("D:\work\do", PathCompletion.ToAbsolutePrefix("""D:\work\do""", Nothing), "閉じた引用符も外す")
            Assert.AreEqual("\\nas\sh", PathCompletion.ToAbsolutePrefix("\\nas\sh", Nothing))
            Assert.AreEqual("D:\work\sub\in", PathCompletion.ToAbsolutePrefix("sub\in", "D:\work\"))
            Assert.AreEqual("D:\work\do", PathCompletion.ToAbsolutePrefix("do", "D:\work"))
            Assert.IsNull(PathCompletion.ToAbsolutePrefix("do", Nothing), "相対なのに表示中のフォルダがない")
            Assert.IsNull(PathCompletion.ToAbsolutePrefix("..\do", "D:\work"))
            Assert.IsNull(PathCompletion.ToAbsolutePrefix("\do", "D:\work"))
            Assert.IsNull(PathCompletion.ToAbsolutePrefix("C:do", "D:\work"))
            Assert.IsNull(PathCompletion.ToAbsolutePrefix("C:", "D:\work"))
            Assert.IsNull(PathCompletion.ToAbsolutePrefix("\\?\D:\work", Nothing))
            Assert.IsNull(PathCompletion.ToAbsolutePrefix("D:\wo|rk", Nothing))
            Assert.IsNull(PathCompletion.ToAbsolutePrefix("   ", Nothing))
            Assert.IsNull(PathCompletion.ToAbsolutePrefix(Nothing, Nothing))
        Finally
            Environment.SetEnvironmentVariable("MDX_COMPLETION_TEST", Nothing)
        End Try
    End Sub

    ''' <summary>
    ''' 100 万件の索引で、直下が多いフォルダ（区切りで終わる入力・名前の先頭を打った入力）の候補を探すのは目標（Release で 50 ms）以内（Debug は 5 倍まで）。
    ''' 直下が 5 万件のフォルダで名前の先頭が空のときも、索引のロックの中（集める）は 50 ms、並べ替えまでで 150 ms 以内。
    ''' </summary>
    <TestMethod>
    <TestCategory("Performance")>
    Public Sub CompletesQuicklyInLargeIndex()
        Dim synthetic As SyntheticIndex = SyntheticIndex.Build(1000000)
        Dim index As NameIndex = synthetic.Index
        ' 直下の項目がいちばん多いフォルダで測る
        Dim counts As New Dictionary(Of Integer, Integer)()
        For i As Integer = 1 To index.Count - 1
            Dim parent As Integer = index.GetParent(i)
            counts(parent) = If(counts.ContainsKey(parent), counts(parent), 0) + 1
        Next
        Dim busiest As Integer = counts.OrderByDescending(Function(pair) pair.Value).First().Key
        Dim folder As String = index.GetFullPath(busiest).TrimEnd("\"c) & "\"
        PathCompletion.Complete(index, folder, False)
        Dim items As List(Of PathCompletionItem) = Nothing
        Dim prefixed As List(Of PathCompletionItem) = Nothing
        ' 5 回測った中央値で判定する（T-08）
        Dim elapsed As Double = PerformanceSupport.MedianMilliseconds(Sub()
                                                                          items = PathCompletion.Complete(index, folder, False)
                                                                          prefixed = PathCompletion.Complete(index, folder & "a", False)
                                                                      End Sub)
        Assert.AreEqual(PathCompletion.DefaultLimit, items.Count)
        Dim optimized As Boolean = PerformanceSupport.IsOptimized()
        Dim limit As Double = If(optimized, 50, 250)
        Console.WriteLine("アドレスバーの補完（100 万件、直下 {0:N0} 件のフォルダで 2 回、うち名前の先頭 a は {1} 件）: {2:F0} ms（目標 {3:F0} ms）",
                          counts(busiest), prefixed.Count, elapsed, limit)
        Assert.IsTrue(elapsed <= limit, String.Format("{0:F0} ms", elapsed))

        ' 直下が 5 万件のフォルダ（ダウンロードのフォルダなど）で、名前の先頭が空
        Dim wide As Integer = index.Add(0, "wide", EntryFlags.Directory, 0US, 0, 0)
        For i As Integer = 1 To 50000
            index.Add(wide, "file" & i.ToString(Globalization.CultureInfo.InvariantCulture) & ".txt", EntryFlags.None, 0US, 1, 1)
        Next
        Dim widePath As String = index.GetFullPath(wide) & "\"
        PathCompletion.Complete(index, widePath, False)
        Dim matches As PathCompletionMatches = Nothing
        Dim ordered As List(Of PathCompletionItem) = Nothing
        Dim collected As Double = PerformanceSupport.MedianMilliseconds(Sub() matches = PathCompletion.Collect(index, widePath, False))
        Dim total As Double = PerformanceSupport.MedianMilliseconds(Sub() ordered = PathCompletion.Collect(index, widePath, False).Order())
        Assert.AreEqual(50000, matches.Count)
        Assert.AreEqual(widePath & "file1.txt", ordered(0).Path)
        Assert.AreEqual(widePath & "file30.txt", ordered(PathCompletion.DefaultLimit - 1).Path, "数字は数として並べる")
        Dim collectLimit As Double = If(optimized, 50, 250)
        Dim totalLimit As Double = If(optimized, 150, 750)
        Console.WriteLine("アドレスバーの補完（直下 5 万件、名前の先頭が空）: 集める {0:F0} ms（目標 {1:F0} ms）、並べ替えまで {2:F0} ms（目標 {3:F0} ms）",
                          collected, collectLimit, total, totalLimit)
        Assert.IsTrue(collected <= collectLimit, String.Format("集める {0:F0} ms", collected))
        Assert.IsTrue(total <= totalLimit, String.Format("並べ替えまで {0:F0} ms", total))
    End Sub

End Class
