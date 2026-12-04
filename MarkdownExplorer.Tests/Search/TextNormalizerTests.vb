Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class TextNormalizerTests

    Private Shared ReadOnly Normalizer As New TextNormalizer(unifyKana:=False)
    Private Shared ReadOnly KanaNormalizer As New TextNormalizer(unifyKana:=True)

    ''' <summary>全角／半角、大文字／小文字、区切りの違いを同じにする（04 §4.2）。</summary>
    <TestMethod>
    Public Sub UnifiesWidthCaseAndSeparator()
        Assert.AreEqual("abc123", Normalizer.Normalize("ＡＢＣ１２３"))
        Assert.AreEqual("report.md", Normalizer.Normalize("Report.MD"))
        Assert.AreEqual("a\b\c", Normalizer.Normalize("a/b／c"))
        Assert.AreEqual("ガギ", Normalizer.Normalize("ｶﾞｷﾞ"))
        Assert.AreEqual("キロ", Normalizer.Normalize("㌔"))
        Assert.AreEqual("é", Normalizer.Normalize("e" & ChrW(&H301)))
        Assert.AreEqual("", Normalizer.Normalize(""))
    End Sub

    ''' <summary>不正な UTF-16（対になっていないサロゲート）でも例外にせず、その文字だけ NFKC を省く。</summary>
    <TestMethod>
    Public Sub InvalidUtf16IsKept()
        Dim text As String = "Ａ" & ChrW(&HD800) & "B"
        Assert.AreEqual("a" & ChrW(&HD800) & "b", Normalizer.Normalize(text))
        Assert.AreEqual(Normalizer.Normalize(text), Normalizer.NormalizeWithMap(text).Text)
    End Sub

    ''' <summary>索引用（Normalize）と強調表示用（NormalizeWithMap）の文字列は、いつも同じ。</summary>
    <TestMethod>
    Public Sub MapTextMatchesNormalize()
        For Each sample As String In {"README.md", "ＡｶﾞB", "㌔メートル", "e" & ChrW(&H301) & "cole", "日本語のファイル名.txt", "C:/Users/ＭＥ", "😀emoji.md", "ｱｲｳｴｵﾊﾟﾋﾟ"}
            Assert.AreEqual(Normalizer.Normalize(sample), Normalizer.NormalizeWithMap(sample).Text, sample)
        Next
    End Sub

    ''' <summary>正規化した文字列の範囲を、元の文字列の範囲に写す（強調表示のため）。</summary>
    <TestMethod>
    Public Sub MapsRangesBackToOriginal()
        ' 「Ａ」「ｶﾞ」「B」→「a」「ガ」「b」
        Dim mapped As NormalizedText = Normalizer.NormalizeWithMap("ＡｶﾞB")
        Assert.AreEqual("aガb", mapped.Text)
        Assert.AreEqual(New TextRange(1, 2), mapped.ToOriginalRange(1, 1))
        Assert.AreEqual(New TextRange(1, 3), mapped.ToOriginalRange(1, 2))
        Assert.AreEqual(New TextRange(0, 4), mapped.ToOriginalRange(0, 3))
        ' 「㌔」1 文字 →「キロ」2 文字: どちらの文字も元の 1 文字に写る
        Dim expanded As NormalizedText = Normalizer.NormalizeWithMap("x㌔y")
        Assert.AreEqual("xキロy", expanded.Text)
        Assert.AreEqual(New TextRange(1, 1), expanded.ToOriginalRange(2, 1))
        Assert.AreEqual(New TextRange(1, 2), expanded.ToOriginalRange(1, 3))
        ' サロゲートの対は 2 単位で 1 文字
        Dim emoji As NormalizedText = Normalizer.NormalizeWithMap("😀A")
        Assert.AreEqual(New TextRange(2, 1), emoji.ToOriginalRange(2, 1))
    End Sub

    ''' <summary>かなの統一（M1-28）: カタカナ（半角を含む）をひらがなにする。ひらがなのないもの・長音符はそのまま。文字数は変わらない。</summary>
    <TestMethod>
    Public Sub UnifiesKanaWhenEnabled()
        Assert.AreEqual("ふぁいる", KanaNormalizer.Normalize("ファイル"))
        Assert.AreEqual("がぎ", KanaNormalizer.Normalize("ｶﾞｷﾞ"))
        Assert.AreEqual("めーる", KanaNormalizer.Normalize("メール"))
        Assert.AreEqual("ゔぁ", KanaNormalizer.Normalize("ヴァ"))
        Assert.AreEqual("ゕゖ", KanaNormalizer.Normalize("ヵヶ"))
        Assert.AreEqual("ゝゞ", KanaNormalizer.Normalize("ヽヾ"))
        Assert.AreEqual("ヷ", KanaNormalizer.Normalize("ヷ"))
        Assert.AreEqual("にほんご.md", KanaNormalizer.Normalize("ニホンゴ.MD"))
        Assert.AreEqual("ファイル", Normalizer.Normalize("ファイル"))
        ' 位置の対応も同じに使える
        Dim mapped As NormalizedText = KanaNormalizer.NormalizeWithMap("ＡｶﾞB")
        Assert.AreEqual("aがb", mapped.Text)
        Assert.AreEqual(New TextRange(1, 2), mapped.ToOriginalRange(1, 1))
        For Each sample As String In {"ﾊﾟｿｺﾝ", "カタカナとひらがな", "ＡＢＣカナ"}
            Assert.AreEqual(KanaNormalizer.Normalize(sample), KanaNormalizer.NormalizeWithMap(sample).Text, sample)
        Next
    End Sub

    <TestMethod>
    Public Sub RejectsBadRanges()
        Dim mapped As NormalizedText = Normalizer.NormalizeWithMap("abc")
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(
            Sub()
                mapped.ToOriginalRange(2, 2)
            End Sub)
        Assert.AreEqual(New TextRange(3, 0), mapped.ToOriginalRange(3, 0))
    End Sub

    ''' <summary>
    ''' ToKatakana（本文検索のかなの展開。M3-06）は ToHiragana の逆: ぁ〜ゖ・ゝゞ をカタカナにし、ToHiragana で戻すと元に戻る。範囲の外（ゟ・ー・ヷ〜ヺ・
    ''' 漢字・サロゲートペア）は動かさず、文字数は変わらない。
    ''' </summary>
    <TestMethod>
    Public Sub ConvertsHiraganaToKatakanaAndBack()
        Dim hiragana As New Text.StringBuilder()
        For code As Integer = &H3041 To &H3096
            hiragana.Append(ChrW(code))
        Next
        hiragana.Append(ChrW(&H309D)).Append(ChrW(&H309E))
        Dim katakana As String = TextNormalizer.ToKatakana(hiragana.ToString())
        Assert.AreEqual(hiragana.Length, katakana.Length)
        Assert.IsTrue(katakana.All(Function(c) (AscW(c) >= &H30A1 AndAlso AscW(c) <= &H30F6) OrElse AscW(c) = &H30FD OrElse AscW(c) = &H30FE))
        Assert.AreEqual(hiragana.ToString(), TextNormalizer.ToHiragana(katakana), "往復で元に戻る")
        Assert.AreEqual("ァヶヽヾ", TextNormalizer.ToKatakana("ぁゖゝゞ"), "範囲の端")
        Dim untouched As String = ChrW(&H309F) & "ーヷヺ漢字" & Char.ConvertFromUtf32(&H1F600) & "abc"
        Assert.AreEqual(untouched, TextNormalizer.ToKatakana(untouched), "範囲の外は動かさない")
        Assert.AreEqual("", TextNormalizer.ToKatakana(""))
    End Sub

End Class
