Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>名前のあいまい一致（02 §3.6、M3-30）。語の文字が飛び飛びに順番どおり含まれれば一致し、fzf 風のスコアを付ける。</summary>
<TestClass>
Public Class FuzzyMatcherTests

    ''' <summary>
    ''' name（表示用の名前）に、term（正規化した語）があいまい一致すればスコア、しなければ Nothing。検索用の名前は小文字にしたもの（索引の正規化の代わり）。
    ''' 名前プールの中にあるように、前後に別の文字を置いた配列で渡す。
    ''' </summary>
    Private Shared Function Score(term As String, name As String, Optional useDisplay As Boolean = True) As Integer?
        Dim normalized As Char() = ("##" & name.ToLowerInvariant() & "##").ToCharArray()
        Dim display As Char() = ("###" & name & "#").ToCharArray()
        Dim result As Integer
        Dim matched As Boolean = New FuzzyMatcher(term).Match(normalized, 2, name.Length, If(useDisplay, display, Nothing), 3, name.Length, result)
        If Not matched Then Return Nothing
        Return result
    End Function

    ''' <summary>02 §3.6 の例（mdexp → MarkdownExplorer、spcmd → spec.md）。文字が足りない・順番が違う・語のほうが長いなら一致しない。</summary>
    <TestMethod>
    Public Sub MatchesCharactersInOrder()
        Assert.IsTrue(Score("mdexp", "MarkdownExplorer").HasValue)
        Assert.IsTrue(Score("spcmd", "spec.md").HasValue)
        Assert.IsTrue(Score("議録ま", "議事録まとめ").HasValue, "かな・漢字も")
        Assert.IsFalse(Score("mdx", "markdown").HasValue, "x がない")
        Assert.IsFalse(Score("dme", "made").HasValue, "順番が違う")
        Assert.IsFalse(Score("specs", "spec").HasValue, "語のほうが長い")
        Assert.IsFalse(Score("abc", "ab").HasValue)
    End Sub

    ''' <summary>
    ''' スコア: mdexp → MarkdownExplorer は、先頭の m（単語の先頭の加点を倍）、d、大文字の境界の E と、それに続く xp の連続で 107。表示用の名前を見ない
    ''' （大文字の境界が分からない）と低い。
    ''' </summary>
    <TestMethod>
    Public Sub ScoresBoundariesAndCamelCase()
        Assert.AreEqual(107, Score("mdexp", "MarkdownExplorer").Value)
        Assert.IsTrue(Score("mdexp", "MarkdownExplorer").Value > Score("mdexp", "Markdownexplorer").Value, "大文字の境界")
        Assert.IsTrue(Score("mdexp", "MarkdownExplorer").Value > Score("mdexp", "MarkdownExplorer", useDisplay:=False).Value, "表示用の名前がなければ大文字は見ない")
    End Sub

    ''' <summary>単語の先頭（区切り文字の後）・連続した一致・短い区間を高く評価する（fzf 風。02 §3.6）。</summary>
    <TestMethod>
    Public Sub PrefersWordStartsAndConsecutiveMatches()
        Assert.IsTrue(Score("abc", "a_b_c.txt").Value > Score("abc", "axbxc.txt").Value, "区切り文字の直後")
        Assert.IsTrue(Score("spcmd", "spec.md").Value > Score("spcmd", "specs_command.txt").Value, "連続して、間が短い")
        Assert.IsTrue(Score("rep", "monthly-report.txt").Value > Score("rep", "pre-release-p.txt").Value, "単語の先頭からの連続")
        Assert.IsTrue(Score("見積r", "見積report.txt").Value > Score("見積r", "見積書ver.txt").Value, "英字とほかの文字の境目")
    End Sub

    ''' <summary>
    ''' 境界: 語と名前が同じ長さ・名前のほうが短い・正規化で長さの変わった名前（表示用の名前を見ない）・サロゲートを含む名前でも、例外にならない。
    ''' 文字は UTF-16 の 1 単位ごとに比べる。
    ''' </summary>
    <TestMethod>
    Public Sub HandlesBoundaries()
        Assert.IsTrue(Score("abc", "abc").HasValue, "語と名前が同じ長さ")
        Assert.IsFalse(Score("abcd", "abc").HasValue, "名前のほうが短い")
        Assert.IsFalse(Score("abc", "").HasValue, "空の名前")
        Dim normalized As Char() = "##markdownexplorer##".ToCharArray()
        Dim display As Char() = "MarkdownExplorer!".ToCharArray()
        Dim value As Integer
        Assert.IsTrue(New FuzzyMatcher("mdexp").Match(normalized, 2, 16, display, 0, 17, value), "表示用の名前の長さが違えば、大文字の境界を見ない")
        Assert.AreEqual(Score("mdexp", "MarkdownExplorer", useDisplay:=False).Value, value)
        Assert.IsTrue(Score("𠮷野", "𠮷野家の𠮷").HasValue, "サロゲート対の文字")
        Assert.IsTrue(Score("a𠮷b", "xa𠮷yb").HasValue)
        Try
            Dim unused As New FuzzyMatcher("")
            Assert.Fail("空の語は受け付けない")
        Catch ex As ArgumentException
        End Try
    End Sub

    ''' <summary>スコアは 16 ビットに丸めて持つ（大きすぎ・小さすぎても例外にしない）。</summary>
    <TestMethod>
    Public Sub ClampsScoreTo16Bits()
        Assert.AreEqual(Short.MaxValue, New SearchHit(1, MatchQuality.Fuzzy, 100000).FuzzyScore)
        Assert.AreEqual(Short.MinValue, New SearchHit(1, MatchQuality.Fuzzy, -100000).FuzzyScore)
        Assert.AreEqual(CShort(107), New SearchHit(1, MatchQuality.Fuzzy, 107).FuzzyScore)
        Assert.AreEqual(CShort(0), New SearchHit(1, MatchQuality.Exact).FuzzyScore)
    End Sub

    ''' <summary>
    ''' 一致した文字の位置（M3-31。一覧で強調する）: Match と同じ区間を前から見て当てたもの。昇順で、各位置の文字は語の文字。一致しなければ Nothing。
    ''' 名前の先頭・末尾・名前全体の一致でも同じ。
    ''' </summary>
    <TestMethod>
    Public Sub PositionsFollowMatch()
        CollectionAssert.AreEqual({0, 4, 8, 9, 10}, Positions("mdexp", "MarkdownExplorer"))
        CollectionAssert.AreEqual({0, 1, 2}, Positions("abc", "abc"), "名前全体")
        CollectionAssert.AreEqual({2, 4, 6}, Positions("ace", "xxabcde"), "末尾まで")
        CollectionAssert.AreEqual({3, 5, 6}, Positions("cmd", "spec.md"))
        Assert.IsNull(Positions("mdx", "markdown"))
        For Each pair As String() In {New String() {"spcmd", "specs_command.txt"}, New String() {"rep", "pre-release-p.txt"}, New String() {"議録ま", "議事録まとめ"}}
            Dim found As Integer() = Positions(pair(0), pair(1))
            Assert.IsTrue(Score(pair(0), pair(1)).HasValue)
            Assert.AreEqual(pair(0).Length, found.Length)
            For i As Integer = 0 To found.Length - 1
                Assert.AreEqual(pair(0)(i), pair(1).ToLowerInvariant()(found(i)), pair(1))
                If i > 0 Then Assert.IsTrue(found(i) > found(i - 1), "昇順")
            Next
        Next
    End Sub

    Private Shared Function Positions(term As String, name As String) As Integer()
        Dim normalized As Char() = ("##" & name.ToLowerInvariant() & "##").ToCharArray()
        Return New FuzzyMatcher(term).Positions(normalized, 2, name.Length)
    End Function

End Class
