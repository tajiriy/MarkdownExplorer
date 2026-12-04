Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Viewer
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ページ内検索の照合（02 §7.4。M2-47）。</summary>
<TestClass>
Public Class PageFindTests

    Private Shared Function Ranges(find As PageFind, query As String) As String()
        Return find.Find(query).Select(Function(range) range.Start & ":" & range.Length).ToArray()
    End Function

    ''' <summary>名前検索と同じ正規化（大文字小文字・全角半角・かな）で照合し、元の文字の位置を返す。重ならず、前から順に。</summary>
    <TestMethod>
    Public Sub FindsWithNameNormalization()
        Dim find As New PageFind("Markdown の ＭＡＲＫＤＯＷＮ と markdown。" & vbLf & "ファイル と ふぁいる、ｶﾞｲﾄﾞ", 3, New TextNormalizer(True))
        Assert.AreEqual(3, find.Sequence)
        Assert.AreEqual(49, find.TextLength)
        CollectionAssert.AreEqual({"0:8", "11:8", "22:8"}, Ranges(find, "MARKDOWN"))
        CollectionAssert.AreEqual({"32:4", "39:4"}, Ranges(find, "ファイル"), "ひらがなとカタカナを同じに")
        ' 半角のカタカナ（濁点は 2 文字）は、元の 4 文字の範囲になる
        CollectionAssert.AreEqual({"44:5"}, Ranges(find, "ガイド"))
        Assert.AreEqual(0, find.Find("").Count)
        Assert.AreEqual(0, find.Find("   ").Count)
        Assert.AreEqual(0, find.Find("ない言葉").Count)
        ' かなを同じにしない設定
        CollectionAssert.AreEqual({"0:4"}, Ranges(New PageFind("ファイル と ふぁいる", 1, New TextNormalizer(False)), "ファイル"))
    End Sub

    ''' <summary>重ならないように数える（「aaa」の中の「aa」は 1 件）。上限まで。</summary>
    <TestMethod>
    Public Sub CountsWithoutOverlapAndCaps()
        CollectionAssert.AreEqual({"0:2", "4:2"}, Ranges(New PageFind("aaa aa", 1, New TextNormalizer(True)), "aa"))
        Dim many As New PageFind(String.Concat(Enumerable.Repeat("x ", PageFind.MaxMatches + 10)), 1, New TextNormalizer(True))
        Assert.AreEqual(PageFind.MaxMatches, many.Find("x").Count)
    End Sub

    ''' <summary>件数の表示。</summary>
    <TestMethod>
    Public Sub DescribesPosition()
        Assert.AreEqual("見つかりません", PageFind.Describe(0, 0))
        Assert.AreEqual("1 / 12", PageFind.Describe(0, 12))
        Assert.AreEqual("12 / 12", PageFind.Describe(20, 12))
        Assert.AreEqual("3 / 5000+", PageFind.Describe(2, PageFind.MaxMatches))
    End Sub

    ''' <summary>
    ''' 本文検索の語の強調（M3-09）: 語ごとの一致を位置の順に並べ、重なる・接する範囲を 1 つにまとめる（仕様 と 仕様書）。照合はページ内検索と同じ正規化で、
    ''' 件数はまとめた後に数えて上限まで。
    ''' </summary>
    <TestMethod>
    Public Sub FindsAllTermsMerged()
        Dim find As New PageFind("仕様書の仕様。スケジュールと MEETING notes", 1, New TextNormalizer(True))
        CollectionAssert.AreEqual({"0:3", "4:2", "7:6", "15:13"},
                                  find.FindAll({"仕様", "仕様書", "すけじゅーる", "meeting", "notes", "g n", "仕様"}).Select(Function(range) range.Start & ":" & range.Length).ToArray(),
                                  "仕様書と仕様は 1 つ、meeting・g n・notes は重なって 1 つ。かな・大文字小文字はそろえる")
        Assert.AreEqual(0, find.FindAll(Array.Empty(Of String)()).Count)
        Assert.AreEqual(0, find.FindAll({"", " ", vbTab}).Count, "空・空白だけの語は使わない")
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() find.FindAll(Nothing))
        Dim many As New PageFind(String.Join(" ", Enumerable.Repeat("ab", PageFind.MaxMatches + 10)), 2, New TextNormalizer(True))
        Assert.AreEqual(PageFind.MaxMatches, many.FindAll({"ab"}).Count, "上限まで")
    End Sub

End Class
