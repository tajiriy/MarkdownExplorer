Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class ChunkedArrayTests

    ''' <summary>伸ばすときは塊を足すだけで、それまでの塊は作り直さない（中身も写さない）。</summary>
    <TestMethod>
    Public Sub GrowsByAddingChunks()
        Dim values As New ChunkedArray(Of Integer)()
        Assert.AreEqual(0, values.Capacity)
        values.EnsureCapacity(1)
        Assert.AreEqual(ChunkedArray(Of Integer).ChunkSize, values.Capacity)
        Dim first As Integer() = values.GetChunk(0)
        values(0) = 7
        values(ChunkedArray(Of Integer).ChunkSize - 1) = 8
        values.EnsureCapacity(ChunkedArray(Of Integer).ChunkSize * 5 + 1)
        Assert.AreEqual(6, values.ChunkCount)
        Assert.AreSame(first, values.GetChunk(0))
        Assert.AreEqual(7, values(0))
        Assert.AreEqual(8, values(ChunkedArray(Of Integer).ChunkSize - 1))
        values(ChunkedArray(Of Integer).ChunkSize * 5) = 9
        Assert.AreEqual(9, values.GetChunk(5)(0))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Sub() values(values.Capacity) = 1)
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(
            Sub()
                Dim unused As Integer = values(-1)
            End Sub)
    End Sub

End Class

<TestClass>
Public Class NamePoolTests

    ''' <summary>名前は塊をまたがない（今の塊に入りきらなければ、次の塊の先頭から）。</summary>
    <TestMethod>
    Public Sub NamesNeverStraddleChunks()
        Dim pool As New NamePool()
        Dim filler As New String("a"c, NamePool.ChunkSize - 3)
        Assert.AreEqual(0, pool.Append(filler))
        Dim offset As Integer = pool.Append("abcd")
        Assert.AreEqual(NamePool.ChunkSize, offset, "4 文字は残りの 3 文字に入らない")
        Assert.AreEqual("abcd", pool.GetString(offset, 4))
        Assert.AreEqual(2, pool.ChunkCount)
        Assert.AreEqual("abcd", New String(pool.GetChunk(1), 0, 4))
        Dim exact As NamePool = New NamePool()
        exact.Append(New String("b"c, NamePool.ChunkSize - 2))
        Assert.AreEqual(NamePool.ChunkSize - 2, exact.Append("xy"), "ちょうど入るなら同じ塊に")
        Assert.AreEqual(1, exact.ChunkCount)
        Assert.AreEqual(NamePool.ChunkSize, exact.Append(""), "空の名前は位置だけ")
        Assert.AreEqual(String.Empty, exact.GetString(NamePool.ChunkSize, 0))
        Assert.AreEqual(NamePool.ChunkSize, exact.Append("next"), "塊の最後まで埋まったら、次の名前は次の塊の先頭に")
        Assert.AreEqual(2, exact.ChunkCount)
        Dim full As New NamePool()
        Dim whole As New String("c"c, NamePool.ChunkSize)
        Assert.AreEqual(0, full.Append(whole), "塊の大きさちょうどの名前は入る")
        Assert.AreEqual(whole, full.GetString(0, NamePool.ChunkSize))
        Assert.ThrowsExactly(Of ArgumentNullException)(Sub() full.Append(DirectCast(Nothing, String)))
        Assert.IsFalse(full.EqualsIgnoreCase(0, 1, Nothing))
    End Sub

    <TestMethod>
    Public Sub AppendsFromBufferAndComparesIgnoringCase()
        Dim pool As New NamePool()
        Dim buffer As Char() = "xxReadMe.MDyy".ToCharArray()
        Dim offset As Integer = pool.Append(buffer, 2, 9)
        Assert.AreEqual("ReadMe.MD", pool.GetString(offset, 9))
        Assert.IsTrue(pool.EqualsIgnoreCase(offset, 9, "readme.md"))
        Assert.IsFalse(pool.EqualsIgnoreCase(offset, 9, "readme.mdx"))
        Assert.IsFalse(pool.EqualsIgnoreCase(offset, 9, "readme_md"))
        Dim kana As Integer = pool.Append("テスト.md")
        Assert.IsFalse(pool.EqualsIgnoreCase(kana, 6, "てすと.md"), "かなは区別する（OS と同じ。04 §4.1）")
        Assert.IsTrue(pool.EqualsIgnoreCase(kana, 6, "テスト.MD"))
        Assert.ThrowsExactly(Of ArgumentException)(Sub() pool.Append(New String("z"c, NamePool.ChunkSize + 1)))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Sub() pool.GetString(offset, 100))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Sub() pool.Append(buffer, 10, 5))
    End Sub

End Class

<TestClass>
Public Class NameIndexTests

    <TestMethod>
    Public Sub AddsEntriesWithAllFields()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "C:\", EntryFlags.Directory, 3US, 0, 0)
        Dim docs As Integer = index.Add(root, "Docs", EntryFlags.Directory Or EntryFlags.Hidden, 3US, 0, 132000000000000000L)
        Dim file As Integer = index.Add(docs, "Ｒｅａｄｍｅ・カタカナ.MD", EntryFlags.CloudOnly, 3US, 12345L, 133000000000000000L)
        Assert.AreEqual(3, index.Count)
        Assert.AreEqual(-1, index.GetParent(root))
        Assert.AreEqual(root, index.GetParent(docs))
        Assert.AreEqual(docs, index.GetParent(file))
        Assert.AreEqual("C:\", index.GetName(root))
        Assert.AreEqual("Ｒｅａｄｍｅ・カタカナ.MD", index.GetName(file))
        Assert.AreEqual("readme・かたかな.md", index.GetNormalizedName(file))
        Assert.AreEqual("docs", index.GetNormalizedName(docs))
        Assert.IsTrue(index.IsDirectory(docs))
        Assert.IsFalse(index.IsDirectory(file))
        Assert.AreEqual(EntryFlags.Directory Or EntryFlags.Hidden, index.GetFlags(docs))
        Assert.AreEqual(3US, index.GetRootId(file))
        Assert.AreEqual(12345L, index.GetSize(file))
        Assert.AreEqual(133000000000000000L, index.GetLastWriteTime(file))
        Assert.AreEqual("Ｒｅａｄｍｅ・カタカナ.MD", index.Names.GetString(index.GetNameOffset(file), index.GetNameLength(file)))
        Assert.AreEqual("readme・かたかな.md", index.NormalizedNames.GetString(index.GetNormalizedOffset(file), index.GetNormalizedLength(file)))
    End Sub

    <TestMethod>
    Public Sub RejectsBadArguments()
        Dim index As New NameIndex(New TextNormalizer(False))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Sub() index.Add(0, "x", EntryFlags.None, 0US, 0, 0), "親がまだない")
        Dim root As Integer = index.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Sub() index.Add(-2, "x", EntryFlags.None, 0US, 0, 0))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Sub() index.Add(root + 1, "x", EntryFlags.None, 0US, 0, 0), "親は子より前")
        Assert.ThrowsExactly(Of ArgumentException)(Sub() index.Add(root, "", EntryFlags.None, 0US, 0, 0))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Sub() index.GetName(1))
        Assert.ThrowsExactly(Of ArgumentNullException)(
            Sub()
                Dim unused As New NameIndex(Nothing)
            End Sub)
        Assert.AreEqual("テスト", index.GetNormalizedName(index.Add(root, "テスト", EntryFlags.None, 0US, 0, 0)), "かなの同一視が OFF なら、カタカナのまま")
        ' 名前の長さは Int16 に収まるまで（04 §4.1）
        Dim longest As Integer = index.Add(root, New String("a"c, Short.MaxValue), EntryFlags.None, 0US, 0, 0)
        Assert.AreEqual(Short.MaxValue, index.GetName(longest).Length)
        Assert.ThrowsExactly(Of ArgumentException)(Sub() index.Add(root, New String("a"c, Short.MaxValue + 1), EntryFlags.None, 0US, 0, 0))
        Dim count As Integer = index.Count
        Assert.ThrowsExactly(Of ArgumentException)(Sub() index.Add(root, New String("㍿"c, 9000), EntryFlags.None, 0US, 0, 0), "正規化で長くなりすぎる")
        Assert.AreEqual(count, index.Count, "失敗したら数に入れない")
    End Sub

    ''' <summary>
    ''' 引き当ては、OS と同じく大文字小文字だけを区別しない。検索用の正規化は使わないので、テスト.md と てすと.md、半角の ｱ.txt と全角の ア.txt は
    ''' 別の項目として引ける（04 §4.1、M1-36）。
    ''' </summary>
    <TestMethod>
    Public Sub FindDistinguishesKanaAndWidth()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "C:\", EntryFlags.Directory, 0US, 0, 0)
        Dim katakana As Integer = index.Add(root, "テスト.md", EntryFlags.None, 0US, 0, 0)
        Dim hiragana As Integer = index.Add(root, "てすと.md", EntryFlags.None, 0US, 0, 0)
        Dim halfWidth As Integer = index.Add(root, "ｱ.txt", EntryFlags.None, 0US, 0, 0)
        Dim fullWidth As Integer = index.Add(root, "ア.txt", EntryFlags.None, 0US, 0, 0)
        Dim docs As Integer = index.Add(root, "Docs", EntryFlags.Directory, 0US, 0, 0)
        Dim readme As Integer = index.Add(docs, "README.md", EntryFlags.None, 0US, 0, 0)
        Assert.AreEqual(katakana, index.Find(root, "テスト.md"))
        Assert.AreEqual(hiragana, index.Find(root, "てすと.md"))
        Assert.AreEqual(katakana, index.Find(root, "テスト.MD"))
        Assert.AreEqual(halfWidth, index.Find(root, "ｱ.txt"))
        Assert.AreEqual(fullWidth, index.Find(root, "ア.txt"))
        Assert.AreEqual(readme, index.Find(docs, "readme.md"))
        Assert.AreEqual(docs, index.Find(root, "DOCS"))
        Assert.AreEqual(root, index.Find(-1, "c:\"), "ルートは親 -1 で引ける")
        Assert.AreEqual(-1, index.Find(root, "README.md"), "親が違えば別")
        Assert.AreEqual(-1, index.Find(root, "テスト"))
        Assert.AreEqual(-1, index.Find(root, Nothing))
        Assert.AreEqual(-1, index.Find(999, "Docs"))
    End Sub

    ''' <summary>大文字小文字を区別するフォルダでは、大文字小文字だけが違う項目が並ぶ。表記まで同じものを優先して引く。</summary>
    <TestMethod>
    Public Sub FindPrefersExactCaseInCaseSensitiveFolders()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "D:\wsl", EntryFlags.Directory, 0US, 0, 0)
        Dim lower As Integer = index.Add(root, "a.txt", EntryFlags.None, 0US, 0, 0)
        Dim upper As Integer = index.Add(root, "A.txt", EntryFlags.None, 0US, 0, 0)
        Assert.AreEqual(lower, index.Find(root, "a.txt"))
        Assert.AreEqual(upper, index.Find(root, "A.txt"))
        Assert.AreEqual(lower, index.Find(root, "A.TXT"), "どちらとも表記が違えば、先に足したもの")
        ' ハッシュを作り直した後も同じ
        For i As Integer = 0 To 999
            index.Add(root, "f" & i.ToString(Globalization.CultureInfo.InvariantCulture), EntryFlags.None, 0US, 0, 0)
        Next
        Assert.AreEqual(lower, index.Find(root, "a.txt"))
        Assert.AreEqual(upper, index.Find(root, "A.txt"))
        Assert.AreEqual(lower, index.Find(root, "A.TXT"))
    End Sub

    ''' <summary>英字以外の大文字小文字も区別しない（1 文字ずつ大文字にそろえる）。1 文字に大文字がない ß は SS と別。空の索引でも引ける。</summary>
    <TestMethod>
    Public Sub FindIgnoresNonAsciiCase()
        Dim index As New NameIndex(New TextNormalizer(True))
        Assert.AreEqual(-1, index.Find(-1, "C:\"), "空の索引")
        Dim root As Integer = index.Add(-1, "C:\", EntryFlags.Directory, 0US, 0, 0)
        Dim accent As Integer = index.Add(root, "Éclair.md", EntryFlags.None, 0US, 0, 0)
        Dim greek As Integer = index.Add(root, "σοφία.txt", EntryFlags.None, 0US, 0, 0)
        Dim cyrillic As Integer = index.Add(root, "Документ", EntryFlags.Directory, 0US, 0, 0)
        Dim eszett As Integer = index.Add(root, "straße", EntryFlags.None, 0US, 0, 0)
        Assert.AreEqual(accent, index.Find(root, "éCLAIR.MD"))
        Assert.AreEqual(greek, index.Find(root, "ΣΟΦΊΑ.TXT"))
        Assert.AreEqual(cyrillic, index.Find(root, "документ"))
        Assert.AreEqual(eszett, index.Find(root, "STRAßE"))
        Assert.AreEqual(-1, index.Find(root, "STRASSE"))
    End Sub

    ''' <summary>件数が増えてハッシュを作り直しても、すべて引ける。</summary>
    <TestMethod>
    Public Sub FindAfterManyAdds()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "C:\", EntryFlags.Directory, 0US, 0, 0)
        Dim folders As New List(Of Integer) From {root}
        Dim added As New List(Of Tuple(Of Integer, String, Integer))()
        For i As Integer = 1 To 50000
            Dim parent As Integer = folders(i Mod folders.Count)
            Dim name As String = If(i Mod 3 = 0, "Item", "項目") & (i Mod 1000).ToString(Globalization.CultureInfo.InvariantCulture) & If(i Mod 7 = 0, "", ".md")
            If index.Find(parent, name) >= 0 Then Continue For
            Dim entry As Integer = index.Add(parent, name, If(i Mod 50 = 0, EntryFlags.Directory, EntryFlags.None), 0US, 0, 0)
            If i Mod 50 = 0 Then folders.Add(entry)
            added.Add(Tuple.Create(parent, name, entry))
        Next
        Assert.IsTrue(added.Count > 10000)
        For Each item As Tuple(Of Integer, String, Integer) In added
            Assert.AreEqual(item.Item3, index.Find(item.Item1, item.Item2.ToUpperInvariant()), item.Item2)
        Next
    End Sub

    ''' <summary>正規化で長さが変わる名前も、表示用と検索用のそれぞれの長さで持つ。</summary>
    <TestMethod>
    Public Sub NormalizationMayChangeLength()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "C:\", EntryFlags.Directory, 0US, 0, 0)
        Dim entry As Integer = index.Add(root, "㍿資料.md", EntryFlags.None, 0US, 0, 0)
        Assert.AreEqual(6, index.GetNameLength(entry))
        Assert.AreEqual("株式会社資料.md", index.GetNormalizedName(entry))
        Assert.AreEqual(9, index.GetNormalizedLength(entry))
        Assert.AreEqual("㍿資料.md", index.GetName(entry))
    End Sub

    ''' <summary>塊の切れ目をまたいで多くの項目を足しても、すべて読み戻せる。名前は塊をまたがない。</summary>
    <TestMethod>
    Public Sub ManyEntriesAcrossChunks()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "E:\", EntryFlags.Directory, 0US, 0, 0)
        Dim count As Integer = ChunkedArray(Of Integer).ChunkSize * 2 + 100
        Dim parent As Integer = root
        For i As Integer = 1 To count
            Dim name As String = "フォルダ" & New String("x"c, i Mod 97) & i.ToString(Globalization.CultureInfo.InvariantCulture)
            Dim added As Integer = index.Add(parent, name, If(i Mod 10 = 0, EntryFlags.Directory, EntryFlags.None), CUShort(i Mod 5), i, i * 2L)
            If i Mod 10 = 0 Then parent = added
        Next
        Assert.AreEqual(count + 1, index.Count)
        For Each i As Integer In {1, 99, ChunkedArray(Of Integer).ChunkSize - 1, ChunkedArray(Of Integer).ChunkSize, ChunkedArray(Of Integer).ChunkSize + 1, count}
            Dim expected As String = "フォルダ" & New String("x"c, i Mod 97) & i.ToString(Globalization.CultureInfo.InvariantCulture)
            Assert.AreEqual(expected, index.GetName(i))
            Assert.AreEqual("ふぉるだ" & New String("x"c, i Mod 97) & i.ToString(Globalization.CultureInfo.InvariantCulture), index.GetNormalizedName(i))
            Assert.AreEqual(CLng(i), index.GetSize(i))
            Assert.AreEqual(i * 2L, index.GetLastWriteTime(i))
            Assert.AreEqual(CUShort(i Mod 5), index.GetRootId(i))
        Next
        Assert.IsTrue(index.Names.ChunkCount > 1, "名前プールも複数の塊になる")
        For i As Integer = 0 To index.Count - 1
            Dim offset As Integer = index.GetNameOffset(i)
            Assert.IsTrue((offset And (NamePool.ChunkSize - 1)) + index.GetNameLength(i) <= NamePool.ChunkSize)
            Assert.IsTrue(index.GetParent(i) < i)
        Next
    End Sub

End Class
