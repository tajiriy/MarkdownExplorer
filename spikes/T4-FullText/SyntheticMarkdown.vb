Imports System.Text

''' <summary>
''' 合成の Markdown 文書を作る（M0-17）。ファイルは作らず、文字列だけを作る。乱数の種を固定するので、同じ指定なら同じ文書になる。
''' 本文は、日本語の段落（固定の語 + 無作為なかな・カタカナの語）と英語の段落（固定の語 + 無作為な英字の語）を混ぜ、
''' 見出し・箇条書き・コードブロックを含める。無作為な語を混ぜるのは、trigram の種類を実際の文書に近づけるため。
''' </summary>
Friend NotInheritable Class SyntheticMarkdown

    Private Shared ReadOnly JapaneseWords As String() = {
        "仕様書", "設計", "議事録", "報告書", "見積", "請求書", "契約", "資料", "企画", "提案", "打ち合わせ", "スケジュール",
        "テスト", "リリース", "マニュアル", "手順", "一覧", "まとめ", "メモ", "下書き", "ファイル", "フォルダ", "画像", "写真",
        "バックアップ", "検索", "索引", "プレビュー", "ビューワ", "確認", "対応", "修正", "追加", "削除", "変更", "問題",
        "課題", "方針", "目的", "背景", "結果", "考察", "次回", "担当", "期限", "予定", "実績", "品質", "性能", "安全"}
    Private Shared ReadOnly Particles As String() = {"の", "を", "に", "は", "が", "で", "と", "も", "から", "まで"}
    Private Shared ReadOnly Endings As String() = {"する。", "した。", "します。", "しました。", "である。", "を確認する。", "を検討する。", "が必要。"}
    Private Shared ReadOnly EnglishWords As String() = {
        "the", "index", "search", "markdown", "preview", "viewer", "file", "folder", "design", "spec", "report", "meeting",
        "review", "release", "build", "test", "data", "user", "query", "result", "performance", "memory", "network", "update"}
    Private Const Hiragana As String = "あいうえおかきくけこさしすせそたちつてとなにぬねのはひふへほまみむめもやゆよらりるれろわん"
    Private Const Katakana As String = "アイウエオカキクケコサシスセソタチツテトナニヌネノハヒフヘホマミムメモヤユヨラリルレロワン"
    Private Const Letters As String = "abcdefghijklmnopqrstuvwxyz"

    Private ReadOnly _random As Random

    Friend Sub New(seed As Integer)
        _random = New Random(seed)
    End Sub

    ''' <summary>平均 averageBytes バイト（UTF-8）前後の文書を 1 つ作る。</summary>
    Friend Function NextDocument(number As Integer, averageBytes As Integer) As String
        Dim target As Integer = Math.Max(200, averageBytes + _random.Next(-averageBytes \ 2, averageBytes \ 2 + 1))
        Dim builder As New StringBuilder()
        builder.Append("# ").Append(JapaneseWords(_random.Next(JapaneseWords.Length))).Append(" ").Append(number).AppendLine()
        builder.AppendLine()
        Dim bytes As Integer = Encoding.UTF8.GetByteCount(builder.ToString())
        While bytes < target
            Dim start As Integer = builder.Length
            Select Case _random.Next(10)
                Case 0
                    builder.Append("## ").Append(JapaneseWords(_random.Next(JapaneseWords.Length))).AppendLine().AppendLine()
                Case 1
                    For i As Integer = 1 To _random.Next(2, 5)
                        builder.Append("- ").Append(JapaneseSentence()).AppendLine()
                    Next
                    builder.AppendLine()
                Case 2
                    builder.AppendLine("```")
                    For i As Integer = 1 To _random.Next(2, 6)
                        builder.Append("Dim ").Append(RandomWord(Letters, 4, 10)).Append(" As String = """).Append(EnglishWords(_random.Next(EnglishWords.Length))).AppendLine("""")
                    Next
                    builder.AppendLine("```").AppendLine()
                Case 3, 4
                    builder.AppendLine(EnglishParagraph()).AppendLine()
                Case Else
                    builder.AppendLine(JapaneseParagraph()).AppendLine()
            End Select
            bytes += Encoding.UTF8.GetByteCount(builder.ToString(start, builder.Length - start))
        End While
        Return builder.ToString()
    End Function

    Private Function JapaneseParagraph() As String
        Dim builder As New StringBuilder()
        For i As Integer = 1 To _random.Next(2, 6)
            builder.Append(JapaneseSentence())
        Next
        Return builder.ToString()
    End Function

    Private Function JapaneseSentence() As String
        Dim builder As New StringBuilder()
        For i As Integer = 1 To _random.Next(2, 5)
            ' 4 回に 1 回は、無作為なかな・カタカナの語にする（trigram の種類を増やす）
            Select Case _random.Next(4)
                Case 0
                    builder.Append(RandomWord(If(_random.Next(2) = 0, Hiragana, Katakana), 2, 5))
                Case Else
                    builder.Append(JapaneseWords(_random.Next(JapaneseWords.Length)))
            End Select
            builder.Append(Particles(_random.Next(Particles.Length)))
        Next
        builder.Append(JapaneseWords(_random.Next(JapaneseWords.Length))).Append(Endings(_random.Next(Endings.Length)))
        Return builder.ToString()
    End Function

    Private Function EnglishParagraph() As String
        Dim builder As New StringBuilder()
        For i As Integer = 1 To _random.Next(15, 40)
            If i > 1 Then builder.Append(" "c)
            builder.Append(If(_random.Next(3) = 0, RandomWord(Letters, 3, 9), EnglishWords(_random.Next(EnglishWords.Length))))
        Next
        builder.Append("."c)
        Return builder.ToString()
    End Function

    Private Function RandomWord(alphabet As String, minLength As Integer, maxLength As Integer) As String
        Dim length As Integer = _random.Next(minLength, maxLength + 1)
        Dim chars As Char() = New Char(length - 1) {}
        For i As Integer = 0 To length - 1
            chars(i) = alphabet(_random.Next(alphabet.Length))
        Next
        Return New String(chars)
    End Function

End Class
