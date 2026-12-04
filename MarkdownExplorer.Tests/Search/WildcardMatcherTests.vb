Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class WildcardMatcherTests

    ''' <summary>text の全体が pattern に一致するか（名前に当てる）。名前プールの塊の途中にある名前として渡す。</summary>
    Private Shared Function NameMatches(pattern As String, text As String) As Boolean
        Dim chars As Char() = ("xx" & text & "yy").ToCharArray()
        Return New WildcardMatcher(pattern).IsMatch(chars, 2, text.Length)
    End Function

    Private Shared Function PathMatches(pattern As String, path As String) As Boolean
        Dim chars As Char() = ("\x" & path & "\y").ToCharArray()
        Return New WildcardMatcher(pattern).IsPathMatch(chars, 2, path.Length)
    End Function

    ''' <summary>名前全体への照合（M1-67）: * は 0 文字以上、? は 1 文字。名前の中の \（全角の ／ がなったもの）にも一致する。</summary>
    <TestMethod>
    Public Sub MatchesWholeNames()
        Assert.IsTrue(NameMatches("*.md", "spec.md"))
        Assert.IsFalse(NameMatches("*.md", "spec.mdx"))
        Assert.IsTrue(NameMatches("spec*", "spec"))
        Assert.IsTrue(NameMatches("report_??.xlsx", "report_01.xlsx"))
        Assert.IsFalse(NameMatches("report_??.xlsx", "report_1.xlsx"))
        Assert.IsTrue(NameMatches("*仕様*.xlsx", "見積仕様書.xlsx"))
        Assert.IsTrue(NameMatches("a*b*c", "axbyc"))
        Assert.IsFalse(NameMatches("a*b*c", "axby"))
        Assert.IsTrue(NameMatches("a*b*c", "abcbc"), "後戻りが要る")
        Assert.IsTrue(NameMatches("**a", "ba"))
        Assert.IsTrue(NameMatches("*", ""))
        Assert.IsTrue(NameMatches("", ""))
        Assert.IsFalse(NameMatches("", "a"))
        Assert.IsFalse(NameMatches("?", ""))
        Assert.IsTrue(NameMatches("*.txt", "x\y.txt"), "名前の中の \ にも一致する")
        Assert.IsFalse(New WildcardMatcher("*.md").HasSeparator)
        Assert.IsTrue(New WildcardMatcher("docs\*.md").HasSeparator)
        Assert.AreEqual("a*", New WildcardMatcher("a*").Pattern)
    End Sub

    ''' <summary>
    ''' フルパスへの照合（07 §1 #49）: 区切り文字の直後（パターンが区切り文字で始まるなら区切り文字）から始まる末尾の部分か、フルパス全体。
    ''' * と ? は区切り文字に一致しない。
    ''' </summary>
    <TestMethod>
    Public Sub MatchesPathSuffixes()
        Assert.IsTrue(PathMatches("docs\*.md", "d:\proj\docs\a.md"))
        Assert.IsFalse(PathMatches("docs\*.md", "d:\proj\docs\sub\a.md"), "* は区切り文字に一致しない")
        Assert.IsFalse(PathMatches("docs\*.md", "d:\proj\mydocs\a.md"), "区切り文字の直後から当てる")
        Assert.IsTrue(PathMatches("*docs\*.md", "d:\proj\mydocs\a.md"))
        Assert.IsTrue(PathMatches("d:\*\*.md", "d:\proj\a.md"))
        Assert.IsTrue(PathMatches("d:\*.md", "d:\a.md"), "フルパス全体")
        Assert.IsFalse(PathMatches("d:\*.md", "d:\proj\a.md"))
        Assert.IsTrue(PathMatches("\*.md", "d:\proj\a.md"), "区切り文字で始まるパターン")
        Assert.IsFalse(PathMatches("\*.md", "a.md"))
        Assert.IsTrue(PathMatches("\\srv\*", "\\srv\share"))
        Assert.IsFalse(PathMatches("\srv\*", "\\srv\share\docs"))
        Assert.IsTrue(PathMatches("?:\*", "c:\x"))
        Assert.IsTrue(PathMatches("*\", "c:\"), "\ で終わるパターンは、\ で終わるパス（ドライブの直下）だけ")
        Assert.IsFalse(PathMatches("*\", "c:\x"))
        Assert.IsFalse(PathMatches("docs\?", "d:\docs\ab"))
        Assert.IsTrue(PathMatches("docs\??", "d:\docs\ab"))
        Assert.IsFalse(PathMatches("a\b\c", "b\c"), "区切り文字が足りない")
    End Sub

    ''' <summary>名前の最後の部分（名前に \ があれば、その後ろ）と、パターンの最後の部分（最後の区切り文字の後ろ）での絞り込み。</summary>
    <TestMethod>
    Public Sub MatchesLastComponents()
        Dim matcher As New WildcardMatcher("docs\*.md")
        Dim chars As Char() = "a.md|x\a.md|a.txt".ToCharArray()
        Assert.IsTrue(matcher.IsLastComponentMatch(chars, 0, 4))
        Assert.IsTrue(matcher.IsLastComponentMatch(chars, 5, 6))
        Assert.IsFalse(matcher.IsLastComponentMatch(chars, 12, 5))
        Assert.IsTrue(New WildcardMatcher("*.md").IsLastComponentMatch(chars, 0, 4), "区切り文字がなければパターン全体")
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() New WildcardMatcher(Nothing))
    End Sub

    ''' <summary>
    ''' フルパス照合（M3-32a）の、区切り文字を含まないパターン: 区切り文字の直後から末尾までの部分のどれか（またはフルパス全体）に、* と ? が区切り文字にも一致する形で
    ''' 当てる。最適化（* で始まるなら全体だけ、最初の文字で候補を絞る）の結果が、すべての部分に当てる素朴な照合と同じになること。
    ''' </summary>
    <TestMethod>
    Public Sub AnySuffixMatchesSameAsNaive()
        Dim paths As String() = {"d:\docs\readme-files\a.png", "d:\", "x", "\\nas\share\a\b.md", "d:\a\\b", "d:\docs\readme.md", "c:\~$spec.docx", "d:\work\report\2026.xlsx"}
        Dim patterns As String() = {"readme*", "*.md", "?eport*", "*", "?", "a*", "*\*", "docs*.png", "~$*", "b.md", "*a*b*", "d:*", "share*b.md", "2026.xlsx", "x", "?:*", "readme-files*a.png"}
        For Each path As String In paths
            Dim chars As Char() = ("\x" & path & "\y").ToCharArray()
            For Each pattern As String In patterns
                Dim matcher As New WildcardMatcher(pattern)
                Dim naive As Boolean = False
                For start As Integer = 0 To path.Length
                    If start > 0 AndAlso path(start - 1) <> "\"c Then Continue For
                    If matcher.IsMatch(chars, 2 + start, path.Length - start) Then
                        naive = True
                        Exit For
                    End If
                Next
                Assert.AreEqual(naive, matcher.IsAnySuffixMatch(chars, 2, path.Length), pattern & " / " & path)
            Next
        Next
        Assert.IsTrue(New WildcardMatcher("readme*").IsAnySuffixMatch("d:\docs\readme-files\a.png".ToCharArray(), 0, 26), "* は区切り文字にも一致する")
        Assert.IsFalse(New WildcardMatcher("eadme*").IsAnySuffixMatch("d:\docs\readme-files\a.png".ToCharArray(), 0, 26), "区切り文字の直後から")
    End Sub

End Class
