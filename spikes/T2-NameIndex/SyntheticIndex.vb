''' <summary>
''' 合成データの名前索引を作る（M0-12）。実際のファイルは作らず、メモリの上の索引だけを作る。
''' 名前の長さ・日本語の割合・階層の深さ・フォルダの割合を指定できる。乱数の種を固定するので、同じ指定なら同じデータになる。
''' </summary>
Friend NotInheritable Class SyntheticIndex

    Private Shared ReadOnly EnglishWords As String() = {
        "project", "docs", "spec", "design", "report", "meeting", "notes", "draft", "final", "review",
        "budget", "plan", "data", "backup", "archive", "image", "photo", "invoice", "contract", "readme",
        "src", "test", "build", "release", "config", "client", "server", "module", "index", "search",
        "markdown", "explorer", "viewer", "preview", "summary", "minutes", "schedule", "proposal", "template", "sample"}

    Private Shared ReadOnly JapaneseWords As String() = {
        "仕様書", "設計", "議事録", "報告書", "見積", "請求書", "契約", "資料", "企画", "提案",
        "打ち合わせ", "スケジュール", "テスト", "リリース", "マニュアル", "手順", "一覧", "まとめ", "メモ", "下書き",
        "ファイル", "フォルダ", "画像", "写真", "バックアップ", "アーカイブ", "検索", "索引", "プレビュー", "ビューワ"}

    Private Shared ReadOnly Extensions As String() = {
        ".md", ".txt", ".xlsx", ".docx", ".pdf", ".png", ".jpg", ".vb", ".cs", ".json", ".xml", ".pptx", ".zip", ".log", ".csv"}

    ''' <summary>
    ''' 合成データを作る。
    ''' </summary>
    ''' <param name="count">件数（ルートを含む）</param>
    ''' <param name="averageNameLength">名前の平均の長さ（文字。語を足していき、この長さに近づける）</param>
    ''' <param name="japaneseRatio">名前に日本語の語を使う割合（0〜1）</param>
    ''' <param name="maxDepth">階層の深さの上限</param>
    ''' <param name="folderRatio">フォルダの割合（0〜1）</param>
    Friend Shared Function Create(count As Integer, averageNameLength As Integer, japaneseRatio As Double,
                                  maxDepth As Integer, folderRatio As Double, seed As Integer) As NameIndex
        ' 親を選ぶループが終わらなくなる・乱数の範囲が負になるのを防ぐ
        If count < 2 Then Throw New ArgumentOutOfRangeException(NameOf(count), "件数は 2 以上にしてください。")
        If averageNameLength < 1 Then Throw New ArgumentOutOfRangeException(NameOf(averageNameLength), "名前の平均の長さは 1 以上にしてください。")
        If maxDepth < 1 Then Throw New ArgumentOutOfRangeException(NameOf(maxDepth), "階層の深さは 1 以上にしてください。")
        Dim random As New Random(seed)
        Dim index As New NameIndex(count)
        Dim rootName As String = "C:\"
        index.Add(-1, rootName, NameNormalizer.Normalize(rootName), NameIndex.FlagDirectory, 0, 0)

        ' フォルダの番号と深さ（親を選ぶため）
        Dim folders As New List(Of Integer) From {0}
        Dim depths As New List(Of Integer) From {0}
        Dim baseTime As Long = New DateTime(2026, 1, 1).ToFileTimeUtc()

        For i As Integer = 1 To count - 1
            ' 親は、既にあるフォルダから選ぶ。深さの上限に達したフォルダは選び直す
            Dim pick As Integer
            Do
                pick = random.Next(folders.Count)
            Loop While depths(pick) >= maxDepth
            Dim parent As Integer = folders(pick)

            Dim isFolder As Boolean = random.NextDouble() < folderRatio
            ' 名前全体（語 + 重複を避ける番号 + 拡張子）の長さを、平均の前後でばらつかせた目標に合わせる
            Dim target As Integer = Math.Max(3, averageNameLength + random.Next(-averageNameLength \ 2, averageNameLength \ 2 + 1))
            Dim suffix As String = "_" & i.ToString(Globalization.CultureInfo.InvariantCulture)
            Dim extension As String = If(isFolder, "", Extensions(random.Next(Extensions.Length)))
            Dim baseLength As Integer = Math.Max(2, target - suffix.Length - extension.Length)
            Dim name As String = MakeName(random, baseLength, japaneseRatio) & suffix & extension

            Dim flags As UShort = If(isFolder, NameIndex.FlagDirectory, 0US)
            Dim added As Integer = index.Add(parent, name, NameNormalizer.Normalize(name), flags,
                                             If(isFolder, 0L, CLng(random.Next(1, 10000000))),
                                             baseTime + CLng(random.Next(0, Integer.MaxValue)) * 10000L)
            If isFolder Then
                folders.Add(added)
                depths.Add(depths(pick) + 1)
            End If
        Next
        Return index
    End Function

    ''' <summary>語をつないで、ちょうど length 文字の名前の本体を作る（最後の語は途中で切る）。</summary>
    Private Shared Function MakeName(random As Random, length As Integer, japaneseRatio As Double) As String
        Dim japanese As Boolean = random.NextDouble() < japaneseRatio
        Dim words As String() = If(japanese, JapaneseWords, EnglishWords)
        Dim builder As New Text.StringBuilder()
        While builder.Length < length
            If builder.Length > 0 Then builder.Append(If(japanese, "", If(random.Next(2) = 0, "-", "_")))
            Dim word As String = words(random.Next(words.Length))
            If Not japanese AndAlso random.Next(3) = 0 Then word = Char.ToUpperInvariant(word(0)) & word.Substring(1)
            builder.Append(word)
        End While
        Return builder.ToString(0, length)
    End Function

End Class
