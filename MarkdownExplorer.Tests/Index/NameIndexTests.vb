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

    ''' <summary>詰め直しは、残す名前を前へ寄せ、塊の切れ目の規則を保ち、後ろの塊を手放す。位置の小さい順でなければ例外。</summary>
    <TestMethod>
    Public Sub RepacksInPlace()
        Dim pool As New NamePool()
        Dim first As Integer = pool.Append(New String("a"c, NamePool.ChunkSize - 10))
        Dim second As Integer = pool.Append("0123456789")
        Dim third As Integer = pool.Append("abcdefghijklmnopqrstuvwxyz")
        Dim empty As Integer = pool.Append("")
        Dim fourth As Integer = pool.Append(New String("z"c, NamePool.ChunkSize - 10))
        Assert.AreEqual(NamePool.ChunkSize, third, "3 つ目は次の塊へ")
        Assert.AreEqual(NamePool.ChunkSize * 2, fourth)
        Assert.AreEqual(3, pool.ChunkCount)
        pool.BeginRepack()
        Assert.ThrowsExactly(Of InvalidOperationException)(Sub() pool.Append("x"), "詰め直しの途中は足せない")
        Dim newSecond As Integer = pool.Repack(second, 10)
        Assert.AreEqual(0, newSecond)
        Dim newThird As Integer = pool.Repack(third, 26)
        Assert.AreEqual(10, newThird)
        Dim newEmpty As Integer = pool.Repack(empty, 0)
        Assert.AreEqual(36, newEmpty)
        Dim newFourth As Integer = pool.Repack(fourth, NamePool.ChunkSize - 10)
        Assert.AreEqual(NamePool.ChunkSize, newFourth, "入りきらなければ次の塊の先頭（元の位置より後ろにはならない）")
        pool.FinishRepack()
        Assert.AreEqual(2, pool.ChunkCount, "後ろの塊を手放す")
        Assert.AreEqual("0123456789", pool.GetString(newSecond, 10))
        Assert.AreEqual("abcdefghijklmnopqrstuvwxyz", pool.GetString(newThird, 26))
        Assert.AreEqual(New String("z"c, NamePool.ChunkSize - 10), pool.GetString(newFourth, NamePool.ChunkSize - 10))
        Assert.AreEqual(NamePool.ChunkSize * 2 - 10, pool.Append("tail"), "詰めた後は続きに足す")
        ' 位置の小さい順に呼ばないと例外
        Dim wrong As New NamePool()
        Dim x As Integer = wrong.Append("xx")
        Dim y As Integer = wrong.Append("yy")
        wrong.BeginRepack()
        wrong.Repack(y, 2)
        wrong.Repack(y, 2)
        Assert.ThrowsExactly(Of InvalidOperationException)(Sub() wrong.Repack(x, 2))
        Dim notStarted As New NamePool()
        Assert.ThrowsExactly(Of InvalidOperationException)(Sub() notStarted.Repack(0, 0), "BeginRepack の前")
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

    ''' <summary>表示用のフルパスは親をたどって作り、フォルダの検索用のフルパスはキャッシュから読む（M1-37）。</summary>
    <TestMethod>
    Public Sub BuildsFullAndFolderPaths()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim drive As Integer = index.Add(-1, "C:\", EntryFlags.Directory, 0US, 0, 0)
        Dim users As Integer = index.Add(drive, "Users", EntryFlags.Directory, 0US, 0, 0)
        Dim me1 As Integer = index.Add(users, "Me", EntryFlags.Directory, 0US, 0, 0)
        Dim docs As Integer = index.Add(me1, "ドキュメント", EntryFlags.Directory, 0US, 0, 0)
        Dim readme As Integer = index.Add(docs, "README.md", EntryFlags.None, 0US, 0, 0)
        Dim share As Integer = index.Add(-1, "\\nas\share", EntryFlags.Directory, 1US, 0, 0)
        Dim wide As Integer = index.Add(share, "Ａｒｃｈｉｖｅ", EntryFlags.Directory, 1US, 0, 0)
        Assert.AreEqual("C:\", index.GetFullPath(drive))
        Assert.AreEqual("C:\Users", index.GetFullPath(users))
        Assert.AreEqual("C:\Users\Me\ドキュメント\README.md", index.GetFullPath(readme))
        Assert.AreEqual("\\nas\share\Ａｒｃｈｉｖｅ", index.GetFullPath(wide))
        Assert.AreEqual("c:\", index.GetFolderNormalizedPath(drive))
        Assert.AreEqual("c:\users", index.GetFolderNormalizedPath(users))
        Assert.AreEqual("c:\users\me\どきゅめんと", index.GetFolderNormalizedPath(docs))
        Assert.AreEqual("\\nas\share\archive", index.GetFolderNormalizedPath(wide))
        Assert.IsNull(index.GetFolderNormalizedPath(readme), "ファイルのパスはキャッシュしない")
        Assert.AreEqual(6, index.FolderCount)
        Assert.AreEqual(-1, index.GetFolderSlot(readme))
        Assert.AreEqual(3, index.GetFolderSlot(docs))
        Dim count As Integer = index.Count
        Assert.ThrowsExactly(Of ArgumentException)(Sub() index.Add(readme, "x", EntryFlags.Directory, 0US, 0, 0), "親がファイル")
        Assert.AreEqual(count, index.Count)
        Assert.AreEqual(6, index.FolderCount)
        ' ルートの名前は、そろえた形のパス（RootPath.Normalize）にする
        Assert.ThrowsExactly(Of ArgumentException)(Sub() index.Add(-1, "D:\data\", EntryFlags.Directory, 0US, 0, 0))
        Assert.ThrowsExactly(Of ArgumentException)(Sub() index.Add(-1, "d:\data", EntryFlags.Directory, 0US, 0, 0))
        Assert.ThrowsExactly(Of ArgumentException)(Sub() index.Add(-1, "relative", EntryFlags.Directory, 0US, 0, 0))
        Assert.AreEqual(count, index.Count)
    End Sub

    ''' <summary>パスから引くときは、いちばん内側のルート（サブルート）からたどる。\\?\・末尾の区切り・大文字小文字の違いは同じに扱う。</summary>
    <TestMethod>
    Public Sub FindPathUsesInnermostRoot()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim drive As Integer = index.Add(-1, "C:\", EntryFlags.Directory, 0US, 0, 0)
        Dim users As Integer = index.Add(drive, "Users", EntryFlags.Directory, 0US, 0, 0)
        Dim me1 As Integer = index.Add(users, "Me", EntryFlags.Directory, 0US, 0, 0)
        ' C:\Users\Me\Docs は別のルート（外側のスキャンはここで止まるので、外側の木には Docs がない）
        Dim docsRoot As Integer = index.Add(-1, "C:\Users\Me\Docs", EntryFlags.Directory, 1US, 0, 0)
        Dim inner As Integer = index.Add(docsRoot, "inner.md", EntryFlags.None, 1US, 0, 0)
        Dim share As Integer = index.Add(-1, "\\nas\share", EntryFlags.Directory, 2US, 0, 0)
        Dim shared1 As Integer = index.Add(share, "a.txt", EntryFlags.None, 2US, 0, 0)
        Assert.AreEqual(drive, index.FindPath("C:\"))
        Assert.AreEqual(drive, index.FindPath("c:"))
        Assert.AreEqual(me1, index.FindPath("\\?\C:\users\ME\"))
        Assert.AreEqual(docsRoot, index.FindPath("C:\Users\Me\Docs"))
        Assert.AreEqual(inner, index.FindPath("c:\users\me\docs\INNER.md"))
        Assert.AreEqual(shared1, index.FindPath("\\?\UNC\nas\share\A.TXT"))
        Assert.AreEqual(share, index.FindPath("\\nas\share\"))
        Assert.AreEqual(-1, index.FindPath("C:\Users\none"))
        Assert.AreEqual(-1, index.FindPath("C:\Users\\Me"), "区切りの重複")
        Assert.AreEqual(-1, index.FindPath("C:\Users\Me\Docs2\x"))
        Assert.AreEqual(-1, index.FindPath("E:\x"))
        Assert.AreEqual(-1, index.FindPath("relative"))
        Assert.AreEqual(-1, index.FindPath(Nothing))
    End Sub

    ''' <summary>作り直したフォルダのパスのキャッシュは、足しながら作ったものと同じ。パスが長すぎるフォルダは足さない。</summary>
    <TestMethod>
    Public Sub RebuiltFolderPathsMatchAndLongPathsAreRejected()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
        Dim folders As New List(Of Integer) From {root}
        For i As Integer = 1 To 20000
            Dim parent As Integer = folders((i * 7919) Mod folders.Count)
            Dim isFolder As Boolean = i Mod 4 = 0
            Dim entry As Integer = index.Add(parent, "フォルダ" & i.ToString(Globalization.CultureInfo.InvariantCulture), If(isFolder, EntryFlags.Directory, EntryFlags.None), 0US, 0, 0)
            If isFolder Then folders.Add(entry)
        Next
        Dim before As New List(Of String)()
        For Each folder As Integer In folders
            before.Add(index.GetFolderNormalizedPath(folder))
        Next
        index.RebuildFolderPaths()
        Assert.AreEqual(folders.Count, index.FolderCount)
        For i As Integer = 0 To folders.Count - 1
            Assert.AreEqual(before(i), index.GetFolderNormalizedPath(folders(i)))
        Next

        ' 検索用のフルパスが Int16 を超えるフォルダは足さない（数に入れない）
        Dim deep As Integer = root
        Dim segment As New String("d"c, 200)
        Dim thrown As Boolean = False
        For level As Integer = 1 To 200
            Dim count As Integer = index.Count
            Try
                deep = index.Add(deep, segment, EntryFlags.Directory, 0US, 0, 0)
            Catch ex As ArgumentException
                thrown = True
                Assert.AreEqual(count, index.Count)
                Assert.IsTrue(index.GetFolderNormalizedPath(deep).Length + 1 + segment.Length > Short.MaxValue)
                Exit For
            End Try
        Next
        Assert.IsTrue(thrown)
    End Sub

    ''' <summary>フォルダを削除すると配下もまとめて削除済みになり、引けなくなる。同じ名前で足し直せる（M1-38）。</summary>
    <TestMethod>
    Public Sub DeleteMarksSubtree()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "C:\", EntryFlags.Directory, 0US, 0, 0)
        Dim docs As Integer = index.Add(root, "Docs", EntryFlags.Directory, 0US, 0, 0)
        Dim other As Integer = index.Add(root, "Other", EntryFlags.Directory, 0US, 0, 0)
        Dim sub1 As Integer = index.Add(docs, "Sub", EntryFlags.Directory, 0US, 0, 0)
        Dim a As Integer = index.Add(sub1, "a.md", EntryFlags.None, 0US, 0, 0)
        Dim b As Integer = index.Add(other, "b.md", EntryFlags.None, 0US, 0, 0)
        Dim c As Integer = index.Add(docs, "c.md", EntryFlags.None, 0US, 0, 0)
        Assert.AreEqual(1, index.Delete(b))
        Assert.AreEqual(4, index.Delete(docs), "Docs・Sub・a.md・c.md")
        Assert.AreEqual(0, index.Delete(a), "すでに削除済み")
        Assert.AreEqual(5, index.DeletedCount)
        Assert.IsTrue(index.IsDeleted(sub1))
        Assert.IsTrue(index.IsDeleted(c))
        Assert.IsFalse(index.IsDeleted(other))
        Assert.IsFalse(index.IsDeleted(root))
        Assert.AreEqual(-1, index.Find(root, "Docs"))
        Assert.AreEqual(-1, index.FindPath("C:\Docs\Sub\a.md"))
        Assert.AreEqual(-1, index.FindPath("C:\Other\b.md"))
        Assert.AreEqual(other, index.FindPath("C:\Other"))
        Assert.ThrowsExactly(Of ArgumentException)(Sub() index.Add(docs, "x", EntryFlags.None, 0US, 0, 0), "削除済みの親")
        Assert.ThrowsExactly(Of ArgumentException)(Sub() index.Add(root, "x", EntryFlags.Deleted, 0US, 0, 0))
        Dim again As Integer = index.Add(root, "docs", EntryFlags.Directory, 0US, 0, 0)
        Assert.AreEqual(again, index.Find(root, "Docs"))
        Assert.AreEqual(again, index.FindPath("C:\DOCS"))
        ' ルートを削除すると、ルートごと引けなくなる
        index.Delete(root)
        Assert.AreEqual(-1, index.FindPath("C:\"))
        Assert.AreEqual(index.Count, index.DeletedCount)
    End Sub

    ''' <summary>
    ''' 詰め直すと、削除済みを取り除き、残した項目の名前・属性・パス・引き当ては元のまま。名前プールと配列の後ろの塊は手放す（M1-38）。
    ''' </summary>
    <TestMethod>
    Public Sub CompactKeepsLiveEntries()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "D:\", EntryFlags.Directory, 4US, 0, 0)
        Dim folders As New List(Of Integer) From {root}
        For i As Integer = 1 To 60000
            Dim parent As Integer = folders((i * 31) Mod folders.Count)
            Dim isFolder As Boolean = i Mod 8 = 0
            Dim name As String = If(i Mod 2 = 0, "Ｆｏｌｄｅｒ", "テスト") & i.ToString(Globalization.CultureInfo.InvariantCulture) & New String("x"c, i Mod 40)
            Dim entry As Integer = index.Add(parent, name, If(isFolder, EntryFlags.Directory, EntryFlags.Hidden), 4US, i, i * 3L)
            If isFolder Then folders.Add(entry)
        Next
        ' フォルダの一部（配下ごと）とファイルの一部を削除する
        For i As Integer = 1 To index.Count - 1 Step 97
            If Not index.IsDeleted(i) Then index.Delete(i)
        Next
        Dim beforeNamesLength As Integer = index.Names.Length
        Dim expected As New Dictionary(Of Integer, String)()
        For i As Integer = 0 To index.Count - 1
            If Not index.IsDeleted(i) Then expected.Add(i, index.GetFullPath(i) & "|" & index.GetNormalizedName(i) & "|" & index.GetFlags(i).ToString() & "|" & index.GetSize(i).ToString(Globalization.CultureInfo.InvariantCulture) & "|" & index.GetLastWriteTime(i).ToString(Globalization.CultureInfo.InvariantCulture) & "|" & If(index.GetFolderNormalizedPath(i), ""))
        Next
        Dim oldCount As Integer = index.Count
        Assert.IsTrue(index.DeletedCount > 1000)

        Dim map As Integer() = index.Compact()
        Assert.AreEqual(oldCount, map.Length)
        Assert.AreEqual(expected.Count, index.Count)
        Assert.AreEqual(0, index.DeletedCount)
        Assert.IsTrue(index.Names.Length < beforeNamesLength)
        For j As Integer = 0 To oldCount - 1
            If Not expected.ContainsKey(j) Then
                Assert.AreEqual(-1, map(j))
                Continue For
            End If
            Dim k As Integer = map(j)
            Dim actual As String = index.GetFullPath(k) & "|" & index.GetNormalizedName(k) & "|" & index.GetFlags(k).ToString() & "|" & index.GetSize(k).ToString(Globalization.CultureInfo.InvariantCulture) & "|" & index.GetLastWriteTime(k).ToString(Globalization.CultureInfo.InvariantCulture) & "|" & If(index.GetFolderNormalizedPath(k), "")
            Assert.AreEqual(expected(j), actual)
            Assert.AreEqual(4US, index.GetRootId(k))
            Assert.IsTrue(index.GetParent(k) < k)
            Assert.AreEqual(k, index.FindPath(index.GetFullPath(k)))
        Next
        ' 詰め直した後も足せる
        Dim added As Integer = index.Add(0, "new.md", EntryFlags.None, 4US, 0, 0)
        Assert.AreEqual(added, index.FindPath("D:\new.md"))
    End Sub

    ''' <summary>
    ''' まとめて削除しても配下まで印が付く。ルートが複数でも詰め直せ、大文字小文字だけが違う項目の片方を消しても、もう一方を引ける。
    ''' 削除がなければ詰め直しは番号を変えない。
    ''' </summary>
    <TestMethod>
    Public Sub CompactWithManyRootsAndCaseVariants()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim c As Integer = index.Add(-1, "C:\", EntryFlags.Directory, 0US, 0, 0)
        Dim d As Integer = index.Add(-1, "D:\", EntryFlags.Directory, 1US, 0, 0)
        Dim cDocs As Integer = index.Add(c, "Docs", EntryFlags.Directory, 0US, 0, 0)
        Dim dDocs As Integer = index.Add(d, "Docs", EntryFlags.Directory, 1US, 0, 0)
        Dim lower As Integer = index.Add(dDocs, "a.txt", EntryFlags.None, 1US, 0, 0)
        Dim upper As Integer = index.Add(dDocs, "A.txt", EntryFlags.None, 1US, 0, 0)
        Dim cSub As Integer = index.Add(cDocs, "Sub", EntryFlags.Directory, 0US, 0, 0)
        index.Add(cSub, "x.md", EntryFlags.None, 0US, 0, 0)
        Dim e As Integer = index.Add(-1, "E:\", EntryFlags.Directory, 2US, 0, 0)
        index.Add(e, "y.md", EntryFlags.None, 2US, 0, 0)

        Dim identity As Integer() = index.Compact()
        CollectionAssert.AreEqual(Enumerable.Range(0, index.Count).ToArray(), identity, "削除がなければ番号は変わらない")

        Assert.AreEqual(5, index.Delete({cSub, lower, e}), "Sub と配下の x.md、a.txt、E:\ と配下の y.md")
        Assert.AreEqual(upper, index.FindPath("D:\Docs\A.TXT"), "片方を消しても、もう一方を引ける")
        Dim map As Integer() = index.Compact()
        Assert.AreEqual(5, index.Count)
        Assert.AreEqual(c, map(c))
        Assert.AreEqual(d, map(d))
        Assert.AreEqual(-1, map(e))
        Assert.AreEqual(map(cDocs), index.FindPath("C:\Docs"))
        Assert.AreEqual(map(upper), index.FindPath("d:\docs\a.txt"))
        Assert.AreEqual(-1, index.FindPath("E:\"))
        Assert.AreEqual(4, index.FolderCount, "残ったフォルダは C:\・D:\・C:\Docs・D:\Docs")
        Assert.AreEqual(3, index.GetFolderSlot(map(dDocs)))
    End Sub

    <TestMethod>
    Public Sub ShouldCompactAfterQuarterDeleted()
        Dim index As New NameIndex(New TextNormalizer(False))
        Dim root As Integer = index.Add(-1, "E:\", EntryFlags.Directory, 0US, 0, 0)
        Dim files As New List(Of Integer)()
        For i As Integer = 1 To NameIndex.MinimumDeletedForCompaction * 3
            files.Add(index.Add(root, "f" & i.ToString(Globalization.CultureInfo.InvariantCulture), EntryFlags.None, 0US, 0, 0))
        Next
        For i As Integer = 0 To NameIndex.MinimumDeletedForCompaction - 1
            index.Delete(files(i))
        Next
        Assert.IsTrue(index.ShouldCompact, "1/4 を超えた")
        Dim empty As New NameIndex(New TextNormalizer(False))
        Dim small As Integer = empty.Add(-1, "F:\", EntryFlags.Directory, 0US, 0, 0)
        empty.Delete(small)
        Assert.IsFalse(empty.ShouldCompact, "件数が少なければ詰め直さない")
        empty.Compact()
        Assert.AreEqual(0, empty.Count)
        Assert.AreEqual(-1, empty.FindPath("F:\"))
    End Sub

    ''' <summary>
    ''' かなの同一視の設定を切り替えたら、検索用の名前とフォルダのパスを新しい正規化で作り直す。表示用の名前・引き当ては変わらず、
    ''' 後から足す項目にも新しい正規化がかかる（M1-41a）。
    ''' </summary>
    <TestMethod>
    Public Sub RebuildsNormalizedNamesWithNewSetting()
        Dim unify As New TextNormalizer(True)
        Dim index As New NameIndex(unify)
        Dim root As Integer = index.Add(-1, "C:\", EntryFlags.Directory, 0US, 0, 0)
        Dim docs As Integer = index.Add(root, "ドキュメント", EntryFlags.Directory, 0US, 0, 0)
        Dim file As Integer = index.Add(docs, "カタカナ.MD", EntryFlags.None, 0US, 0, 0)
        Dim gone As Integer = index.Add(root, "ゴミ", EntryFlags.Directory, 0US, 0, 0)
        index.Delete(gone)
        Assert.AreEqual("かたかな.md", index.GetNormalizedName(file))
        Assert.AreEqual("c:\どきゅめんと", index.GetFolderNormalizedPath(docs))

        Dim keepKana As New TextNormalizer(False)
        index.RebuildNormalizedNames(keepKana)
        Assert.AreSame(keepKana, index.Normalizer)
        Assert.AreEqual("カタカナ.md", index.GetNormalizedName(file))
        Assert.AreEqual("c:\ドキュメント", index.GetFolderNormalizedPath(docs))
        Assert.AreEqual("ゴミ", index.GetNormalizedName(gone), "削除済みも作り直す（詰め直すまで残るため）")
        Assert.AreEqual("カタカナ.MD", index.GetName(file), "表示用の名前は変わらない")
        Assert.AreEqual(file, index.FindPath("C:\ドキュメント\カタカナ.md"))
        Dim added As Integer = index.Add(docs, "ヒラガナ", EntryFlags.Directory, 0US, 0, 0)
        Assert.AreEqual("c:\ドキュメント\ヒラガナ", index.GetFolderNormalizedPath(added), "後から足す項目にも新しい正規化")

        index.RebuildNormalizedNames(unify)
        Assert.AreEqual("かたかな.md", index.GetNormalizedName(file))
        Assert.AreEqual("c:\どきゅめんと\ひらがな", index.GetFolderNormalizedPath(added))
        Assert.ThrowsExactly(Of ArgumentNullException)(Sub() index.RebuildNormalizedNames(Nothing))

        ' 空の索引でも作り直せ、その後も足せる
        Dim empty As New NameIndex(unify)
        empty.RebuildNormalizedNames(keepKana)
        Dim first As Integer = empty.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
        Assert.AreEqual("d:\", empty.GetNormalizedName(first))
    End Sub

    ''' <summary>塊をまたぐ件数でも作り直せ、その後に足す・詰め直すことができる。</summary>
    <TestMethod>
    Public Sub RebuildAcrossChunksThenAddAndCompact()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "C:\", EntryFlags.Directory, 0US, 0, 0)
        Dim folders As New List(Of Integer) From {root}
        For i As Integer = 1 To ChunkedArray(Of Integer).ChunkSize + 10
            Dim isFolder As Boolean = i Mod 16 = 0
            Dim entry As Integer = index.Add(folders(i Mod folders.Count), "ファイル" & i.ToString(Globalization.CultureInfo.InvariantCulture), If(isFolder, EntryFlags.Directory, EntryFlags.None), 0US, 0, 0)
            If isFolder Then folders.Add(entry)
        Next
        index.Delete(Enumerable.Range(1, 5000).Where(Function(i) i Mod 3 = 0))
        index.RebuildNormalizedNames(New TextNormalizer(False))
        For i As Integer = 1 To index.Count - 1 Step 997
            Assert.AreEqual(index.GetName(i).ToLowerInvariant(), index.GetNormalizedName(i))
        Next
        Dim added As Integer = index.Add(folders.Last(), "テスト", EntryFlags.Directory, 0US, 0, 0)
        Assert.AreEqual("テスト", index.GetNormalizedName(added))
        Dim expected As New Dictionary(Of String, String)()
        For i As Integer = 0 To index.Count - 1
            If Not index.IsDeleted(i) AndAlso index.IsDirectory(i) Then expected.Add(index.GetFullPath(i), index.GetFolderNormalizedPath(i))
        Next
        index.Compact()
        For i As Integer = 0 To index.Count - 1
            If index.IsDirectory(i) Then Assert.AreEqual(expected(index.GetFullPath(i)), index.GetFolderNormalizedPath(i))
            Assert.AreEqual(index.GetName(i).ToLowerInvariant(), index.GetNormalizedName(i))
        Next
    End Sub

    ''' <summary>新しい正規化で名前やフォルダのパスが長くなりすぎるときは、元の正規化のまま失敗する（途中まで書き換えない）。</summary>
    <TestMethod>
    Public Sub FailedRebuildKeepsPreviousNames()
        Dim original As New TextNormalizer(True)
        Dim index As New NameIndex(original)
        Dim root As Integer = index.Add(-1, "C:\", EntryFlags.Directory, 0US, 0, 0)
        Dim level1 As Integer = index.Add(root, New String("a"c, 12000), EntryFlags.Directory, 0US, 0, 0)
        Dim level2 As Integer = index.Add(level1, New String("b"c, 12000), EntryFlags.Directory, 0US, 0, 0)
        Dim file As Integer = index.Add(level2, "カナ.md", EntryFlags.None, 0US, 0, 0)
        Dim before As String = index.GetFolderNormalizedPath(level2)

        ' 名前ごとに 2 倍にすると、名前は入るがフォルダのパスが長すぎる（パスのキャッシュの作り直しで失敗する）
        Assert.ThrowsExactly(Of ArgumentException)(Sub() index.RebuildNormalizedNames(Function(name) name & name, New TextNormalizer(False)))
        Assert.AreSame(original, index.Normalizer)
        Assert.AreEqual(before, index.GetFolderNormalizedPath(level2))
        Assert.AreEqual("かな.md", index.GetNormalizedName(file))

        ' 名前そのものが長すぎる（名前の作り直しの途中で失敗する）
        Assert.ThrowsExactly(Of ArgumentException)(Sub() index.RebuildNormalizedNames(Function(name) New String("z"c, Short.MaxValue + 1), New TextNormalizer(False)))
        Assert.AreSame(original, index.Normalizer)
        Assert.AreEqual("かな.md", index.GetNormalizedName(file))
        Assert.AreEqual(before, index.GetFolderNormalizedPath(level2))
        ' 失敗の後も足せる
        Dim added As Integer = index.Add(level2, "後.md", EntryFlags.None, 0US, 0, 0)
        Assert.AreEqual(added, index.FindPath(index.GetFullPath(level2) & "\後.md"))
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
        Dim folders As New List(Of Integer) From {root}
        For i As Integer = 1 To count
            Dim name As String = "フォルダ" & New String("x"c, i Mod 97) & i.ToString(Globalization.CultureInfo.InvariantCulture)
            Dim added As Integer = index.Add(folders(i Mod folders.Count), name, If(i Mod 10 = 0, EntryFlags.Directory, EntryFlags.None), CUShort(i Mod 5), i, i * 2L)
            If i Mod 10 = 0 Then folders.Add(added)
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

        ' エントリの列の塊（検索の走査用。M1-65）: 1 件ずつの Get… と同じ値。最後の塊は残りの件数だけ
        Assert.AreEqual(3, index.EntryChunkCount)
        Dim seen As Integer = 0
        For chunkIndex As Integer = 0 To index.EntryChunkCount - 1
            Dim entries As EntryChunk = index.GetEntryChunk(chunkIndex)
            Assert.AreEqual(chunkIndex * ChunkedArray(Of Integer).ChunkSize, entries.Start)
            For j As Integer = 0 To entries.Count - 1
                Dim i As Integer = entries.Start + j
                Assert.AreEqual(index.GetParent(i), entries.Parents(j))
                Assert.AreEqual(index.GetFlags(i), entries.Flags(j))
                Assert.AreEqual(index.GetNameOffset(i), entries.NameOffsets(j))
                Assert.AreEqual(index.GetNameLength(i), CInt(entries.NameLengths(j)))
                Assert.AreEqual(index.GetNormalizedOffset(i), entries.NormalizedOffsets(j))
                Assert.AreEqual(index.GetNormalizedLength(i), CInt(entries.NormalizedLengths(j)))
            Next
            seen += entries.Count
        Next
        Assert.AreEqual(index.Count, seen)
        Assert.AreEqual(index.Count - 2 * ChunkedArray(Of Integer).ChunkSize, index.GetEntryChunk(2).Count)
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Sub() index.GetEntryChunk(3))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Sub() index.GetEntryChunk(-1))
        Assert.AreEqual(0, New NameIndex(New TextNormalizer(True)).EntryChunkCount)
    End Sub

    ''' <summary>
    ''' 子のパスとの間に「\」を足さないのは、表示用の名前が「\」で終わるルート（C:\）だけ。名前が全角の ／ で終わるフォルダは、検索用の名前が「\」で
    ''' 終わっても、子との間に「\」を足す（表示用のフルパスと同じ規則。M1-66 で見つけた食い違い）。作り直しても同じ。
    ''' </summary>
    <TestMethod>
    Public Sub SeparatorIsOmittedOnlyAfterDriveRoots()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim drive As Integer = index.Add(-1, "C:\", EntryFlags.Directory, 0US, 0, 0)
        Dim slashed As Integer = index.Add(drive, "b／", EntryFlags.Directory, 0US, 0, 0)
        Dim child As Integer = index.Add(slashed, "c", EntryFlags.Directory, 0US, 0, 0)
        Assert.IsTrue(index.EndsWithSeparator(drive))
        Assert.IsFalse(index.EndsWithSeparator(slashed))
        Assert.AreEqual("C:\b／\c", index.GetFullPath(child))
        Assert.AreEqual("c:\b\", index.GetFolderNormalizedPath(slashed))
        Assert.AreEqual("c:\b\\c", index.GetFolderNormalizedPath(child))
        index.RebuildFolderPaths()
        Assert.AreEqual("c:\b\\c", index.GetFolderNormalizedPath(child))
    End Sub

End Class
