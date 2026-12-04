Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>複数の語の一致を集めて強調する範囲にする（本文検索の抜粋・開いたときの強調。02 §3.9。M3-07）。</summary>
<TestClass>
Public Class TermHighlighterTests

    Private Shared Function Ranges(text As String, terms As String(), Optional unifyKana As Boolean = True, Optional limit As Integer = 5000) As String()
        Return TermHighlighter.FindAll(text, terms, New TextNormalizer(unifyKana), limit).Select(Function(range) range.ToString()).ToArray()
    End Function

    ''' <summary>語ごとの一致を位置の順に並べ、重なる・接する範囲を 1 つにまとめる（仕様 と 仕様書）。</summary>
    <TestMethod>
    Public Sub MergesOverlappingAndAdjacentMatches()
        CollectionAssert.AreEqual({"[0, 3)", "[4, 6)"}, Ranges("仕様書と仕様", {"仕様", "仕様書"}))
        CollectionAssert.AreEqual({"[0, 4)"}, Ranges("abcd", {"cd", "ab"}), "接する範囲もまとめる")
        CollectionAssert.AreEqual({"[0, 1)", "[2, 3)"}, Ranges("a-a", {"a", "a", " ", ""}), "同じ語・空白・空の語は 1 回だけ／使わない")
        Assert.AreEqual(0, Ranges("", {"a"}).Length)
    End Sub

    ''' <summary>照合は名前検索と同じ正規化（大文字小文字・全角半角と、設定が ON ならかな）。範囲は元の文字の位置。</summary>
    <TestMethod>
    Public Sub MatchesWithSearchNormalization()
        CollectionAssert.AreEqual({"[0, 3)", "[4, 10)"}, Ranges("ＡＢＣ スケジュール", {"abc", "すけじゅーる"}))
        CollectionAssert.AreEqual({"[0, 3)"}, Ranges("ＡＢＣ スケジュール", {"abc", "すけじゅーる"}, unifyKana:=False), "同一視しなければ、かなは別")
        CollectionAssert.AreEqual({"[1, 3)"}, Ranges("xｶﾞ", {"が"}), "半角の ｶﾞ（2 文字）は、元の 2 文字の範囲")
    End Sub

    ''' <summary>まとめた後の範囲を、先頭から上限の件数まで返す。</summary>
    <TestMethod>
    Public Sub StopsAtLimit()
        CollectionAssert.AreEqual({"[0, 1)", "[2, 3)"}, Ranges("a a a a", {"a"}, limit:=2))
        Dim merged As List(Of TextRange) = TermHighlighter.Merge({New TextRange(10, 1), New TextRange(0, 1), New TextRange(5, 1), New TextRange(5, 0)}, 2)
        CollectionAssert.AreEqual({"[0, 1)", "[5, 6)"}, merged.Select(Function(range) range.ToString()).ToArray(), "長さ 0 は使わない")
    End Sub

End Class
