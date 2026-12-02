Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class SubstringMatcherTests

    Private Shared ReadOnly Normalizer As New TextNormalizer(True)

    ''' <summary>name（ファイル。isFile が False ならフォルダ）に term を当てた一致の質。名前プールの塊の途中にある名前として渡す（前後に別の文字を置く）。</summary>
    Private Shared Function QualityOf(term As String, name As String, Optional isFile As Boolean = True) As MatchQuality
        Dim matcher As New SubstringMatcher(Normalizer.Normalize(term))
        Dim normalized As String = Normalizer.Normalize(name)
        Dim pool As Char() = ("xx" & normalized & ".yy").ToCharArray()
        Dim display As Char() = ("zzz" & name & "w").ToCharArray()
        Return matcher.Match(pool, 2, normalized.Length, display, 3, name.Length, isFile)
    End Function

    ''' <summary>完全一致・前方一致・部分一致・一致しない（02 §3.7、M1-65）。正規化した名前と語で比べる。</summary>
    <TestMethod>
    Public Sub ClassifiesMatches()
        Assert.AreEqual(MatchQuality.Exact, QualityOf("spec", "spec"))
        Assert.AreEqual(MatchQuality.Exact, QualityOf("SPEC", "Spec"))
        Assert.AreEqual(MatchQuality.Prefix, QualityOf("spec", "spec-old.md"))
        Assert.AreEqual(MatchQuality.Substring, QualityOf("pec", "spec.md"))
        ' ファイルは、最後の拡張子を除いた名前が語と同じときも完全一致。フォルダでは拡張子とみなさない
        Assert.AreEqual(MatchQuality.Exact, QualityOf("readme", "README.md"))
        Assert.AreEqual(MatchQuality.Exact, QualityOf("archive.tar", "archive.tar.gz"))
        Assert.AreEqual(MatchQuality.Prefix, QualityOf("archive", "archive.tar.gz"), "最後の拡張子だけを除く")
        Assert.AreEqual(MatchQuality.Prefix, QualityOf("spec", "spec_v2.md"))
        Assert.AreEqual(MatchQuality.Prefix, QualityOf("spec.", "spec.md"))
        Assert.AreEqual(MatchQuality.Prefix, QualityOf("v1", "v1.2", isFile:=False))
        Assert.AreEqual(MatchQuality.Exact, QualityOf("v1.2", "v1.2", isFile:=False))
        Assert.AreEqual(MatchQuality.None, QualityOf("xyz", "spec.md"))
        Assert.AreEqual(MatchQuality.None, QualityOf("spec.mdx", "spec.md"), "名前より長い語")
        Assert.AreEqual(MatchQuality.None, QualityOf("yy", "spec"), "名前の範囲の外は見ない")
        ' 正規化（全角・半角、かなの同一視）
        Assert.AreEqual(MatchQuality.Prefix, QualityOf("ＳＰＥ", "spec.md"))
        Assert.AreEqual(MatchQuality.Substring, QualityOf("ﾏﾄﾒ", "議事録まとめ.md"))
        Assert.AreEqual(MatchQuality.Exact, QualityOf("ガイド", "ｶﾞｲﾄﾞ"))
        ' 空の語は、どの名前にも部分一致
        Assert.AreEqual(MatchQuality.Substring, QualityOf("", "spec"))
    End Sub

    ''' <summary>
    ''' 単語の先頭（07 §1 #47）: 記号の後、文字の種類の境目（英字・数字・ほかの文字・記号）、表示用の名前の大文字の境界。最初の一致箇所が
    ''' 単語の途中でも、後ろの一致箇所を見る。かな・漢字の間は境目にしない。
    ''' </summary>
    <TestMethod>
    Public Sub DetectsWordStarts()
        Assert.AreEqual(MatchQuality.WordStart, QualityOf("old", "spec-old.md"))
        Assert.AreEqual(MatchQuality.WordStart, QualityOf("md", "spec.md"))
        Assert.AreEqual(MatchQuality.WordStart, QualityOf("v2", "spec_v2"))
        Assert.AreEqual(MatchQuality.WordStart, QualityOf("notes", "meeting notes.txt"))
        Assert.AreEqual(MatchQuality.WordStart, QualityOf("b", "a(b)"))
        Assert.AreEqual(MatchQuality.WordStart, QualityOf("init", "__init__.py"))
        Assert.AreEqual(MatchQuality.WordStart, QualityOf(".md", "spec.md"), "記号で始まる語")
        Assert.AreEqual(MatchQuality.WordStart, QualityOf("2026", "report2026.xlsx"), "英字から数字")
        Assert.AreEqual(MatchQuality.WordStart, QualityOf("report", "見積report.xlsx"), "ほかの文字から英字")
        Assert.AreEqual(MatchQuality.WordStart, QualityOf("見積", "2026見積.xlsx"), "数字からほかの文字")
        Assert.AreEqual(MatchQuality.WordStart, QualityOf("spec", "aspec_spec"), "後ろの一致箇所が単語の先頭")
        Assert.AreEqual(MatchQuality.WordStart, QualityOf("explorer", "MarkdownExplorer"), "大文字の境界")
        Assert.AreEqual(MatchQuality.WordStart, QualityOf("メモ", "打合せ　メモ.txt"), "全角の空白の後")
        Assert.AreEqual(MatchQuality.Substring, QualityOf("xplorer", "MarkdownExplorer"))
        Assert.AreEqual(MatchQuality.Substring, QualityOf("own", "MarkdownExplorer"))
        Assert.AreEqual(MatchQuality.Substring, QualityOf("まとめ", "議事録まとめ.md"), "かな・漢字の間は境目にしない")
        Assert.AreEqual(MatchQuality.Substring, QualityOf("xml", "PARSEXML"), "大文字が続くところは境目にしない")
        ' 正規化で長さが変わった名前（「㌔」→「キロ」）では、大文字の境界を見ない（位置がずれるため）
        Assert.AreEqual(MatchQuality.Substring, QualityOf("bc", "㌔abCd"))
        Assert.AreEqual(MatchQuality.Substring, QualityOf("cc", "㌔accCd"), "ずれた位置の 2 文字が偶然そろっても見ない")
        Assert.AreEqual(MatchQuality.WordStart, QualityOf("ab", "㌔abCd"))
        ' サロゲートの対（CJK 拡張 B の漢字）の後は、境目にしない
        Assert.AreEqual(MatchQuality.Substring, QualityOf("る", "𠮟る.txt"))
        Assert.AreEqual(MatchQuality.WordStart, QualityOf("a", "𠮟a.txt"))
    End Sub

    ''' <summary>IndexOf: 範囲の中で、from 文字目以降に最初に現れる位置。</summary>
    <TestMethod>
    Public Sub FindsOccurrences()
        Dim matcher As New SubstringMatcher("ab")
        Dim chars As Char() = "xxabcabyy".ToCharArray()
        Assert.AreEqual(0, matcher.IndexOf(chars, 2, 5))
        Assert.AreEqual(3, matcher.IndexOf(chars, 2, 5, 1))
        Assert.AreEqual(-1, matcher.IndexOf(chars, 2, 5, 4))
        Assert.AreEqual(-1, matcher.IndexOf(chars, 2, 1))
        Assert.AreEqual("ab", matcher.Pattern)
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() New SubstringMatcher(Nothing))
    End Sub

End Class
