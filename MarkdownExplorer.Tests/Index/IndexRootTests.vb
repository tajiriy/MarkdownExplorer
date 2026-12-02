Imports System.IO
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class RootPathTests

    <TestMethod>
    Public Sub NormalizesRootPaths()
        Assert.AreEqual("C:\", RootPath.Normalize("c:"))
        Assert.AreEqual("C:\", RootPath.Normalize(" C:\ "))
        Assert.AreEqual("C:\Users\me", RootPath.Normalize("C:/Users/me/"))
        Assert.AreEqual("D:\data", RootPath.Normalize("\\?\D:\data\"))
        Assert.AreEqual("\\nas\share\x", RootPath.Normalize("\\?\UNC\nas\share\x\"))
        Assert.AreEqual("\\nas\share", RootPath.Normalize("\\nas\share"))
    End Sub

    <TestMethod>
    Public Sub RejectsNonRootPaths()
        For Each bad As String In {Nothing, "", "  ", "relative", "\\nas", "\\nas\", "\\.\pipe\x", "C:relative", "C:\a\\b", "C:\a\..\b", "C:\a\.\b", "C:\a*", "C:\a?b", "C:\a:b", "\\nas\share\a<b", "\\nas\share\..", "\\nas\.", "C:\a\.."}
            Assert.IsNull(RootPath.Normalize(bad), If(bad, "(Nothing)"))
        Next
    End Sub

    <TestMethod>
    Public Sub ContainmentRespectsSegments()
        Assert.IsTrue(RootPath.IsSameOrInside("C:\Users\me", "C:\"))
        Assert.IsTrue(RootPath.IsSameOrInside("C:\Users", "C:\Users"))
        Assert.IsTrue(RootPath.IsSameOrInside("c:\users\ME", "C:\Users"))
        Assert.IsFalse(RootPath.IsSameOrInside("C:\Users2", "C:\Users"))
        Assert.IsFalse(RootPath.IsSameOrInside("C:\", "C:\Users"))
        Assert.IsTrue(RootPath.IsSameOrInside("\\nas\share\a", "\\nas\share"))
        Assert.IsFalse(RootPath.IsSameOrInside("\\nas\share2", "\\nas\share"))
        Assert.IsFalse(RootPath.IsSameOrInside(Nothing, "C:\"))
        Assert.IsTrue(RootPath.IsDriveRoot("C:\"))
        Assert.IsFalse(RootPath.IsDriveRoot("C:\a"))
        Assert.IsTrue(RootPath.IsUnc("\\nas\share"))
    End Sub

End Class

<TestClass>
Public Class RootClassifierTests

    Private Shared Function DriveTypeOf(root As String) As DriveType
        Select Case root.Substring(0, 1).ToUpperInvariant()
            Case "C", "D"
                Return DriveType.Fixed
            Case "E"
                Return DriveType.Removable
            Case "F"
                Return DriveType.CDRom
            Case "R"
                Return DriveType.Ram
            Case "Z"
                Return DriveType.Network
            Case Else
                Return DriveType.NoRootDirectory
        End Select
    End Function

    Private Shared Function Classify(path As String) As RootKind?
        Return RootClassifier.Classify(path, AddressOf DriveTypeOf, {"C:\Users\me\OneDrive\"})
    End Function

    ''' <summary>02 §2.2 の表の判定。リムーバブル・光学ドライブ・ないドライブはルートにできない。</summary>
    <TestMethod>
    Public Sub ClassifiesBySpecTable()
        Assert.AreEqual(RootKind.Drive, Classify("C:\"))
        Assert.AreEqual(RootKind.Drive, Classify("r:"))
        Assert.AreEqual(RootKind.Folder, Classify("D:\Development"))
        Assert.AreEqual(RootKind.Network, Classify("\\nas\share"))
        Assert.AreEqual(RootKind.Network, Classify("Z:\"))
        Assert.AreEqual(RootKind.Network, Classify("Z:\docs"))
        Assert.AreEqual(RootKind.Synced, Classify("C:\Users\me\OneDrive"))
        Assert.AreEqual(RootKind.Synced, Classify("c:\users\me\onedrive\Docs"))
        Assert.AreEqual(RootKind.Folder, Classify("C:\Users\me\OneDrive2"))
        Assert.AreEqual(RootKind.Folder, Classify("C:\Users\me"), "同期フォルダを含むフォルダは、ふつうのフォルダ")
        Assert.IsNull(Classify("E:\"))
        Assert.IsNull(Classify("F:\x"))
        Assert.IsNull(Classify("X:\"))
        Assert.IsNull(Classify("relative"))
        Assert.AreEqual(RootKind.Folder, RootClassifier.Classify("D:\a", AddressOf DriveTypeOf, Nothing))
    End Sub

End Class

<TestClass>
Public Class IndexRootTests

    ''' <summary>種類ごとの既定値（02 §2.2 の表）。</summary>
    <TestMethod>
    Public Sub CreateUsesKindDefaults()
        For Each local As RootKind In {RootKind.Folder, RootKind.Drive, RootKind.Synced}
            Dim root As IndexRoot = IndexRoot.Create("D:/data/", local)
            Assert.AreEqual("D:\data", root.Path)
            Assert.AreEqual(local, root.Kind)
            Assert.IsTrue(root.Enabled)
            Assert.IsNull(root.MaxDepth)
            Assert.AreEqual(RescanPolicy.OnStartup, root.Rescan)
            Assert.IsTrue(root.Watch)
            Assert.IsTrue(root.FullText)
            Assert.IsFalse(root.IncludeHidden)
        Next
        Dim network As IndexRoot = IndexRoot.Create("\\nas\share", RootKind.Network)
        Assert.AreEqual(RescanPolicy.Interval, network.Rescan)
        Assert.AreEqual(24, network.RescanIntervalHours)
        Assert.IsFalse(network.Watch)
        Assert.IsFalse(network.FullText)
        Assert.IsFalse(network.IncludeHidden)
        Assert.ThrowsExactly(Of ArgumentException)(Sub() IndexRoot.Create("relative", RootKind.Folder))
    End Sub

    ''' <summary>最大階層は、ルートの直下を判定するときの親の扱いになる。</summary>
    <TestMethod>
    Public Sub TopPolicyFollowsMaxDepth()
        Dim root As IndexRoot = IndexRoot.Create("C:\", RootKind.Drive)
        Assert.AreEqual(ChildMode.IncludeAll, root.TopPolicy().Mode)
        root.MaxDepth = 2
        Assert.AreEqual(ChildPolicy.Limited(2), root.TopPolicy())
        root.MaxDepth = 0
        Assert.AreEqual(ChildMode.ExcludeAll, root.TopPolicy().Mode)
    End Sub

    <TestMethod>
    Public Sub RootsRoundTrip()
        Dim settings As New AppSettings()
        settings.Indexing.Roots.Add(IndexRoot.Create("C:\", RootKind.Drive))
        Dim nas As IndexRoot = IndexRoot.Create("\\nas\share", RootKind.Network)
        nas.MaxDepth = 3
        nas.RescanIntervalHours = 6
        nas.Enabled = False
        settings.Indexing.Roots.Add(nas)
        Dim json As String = SettingsSerializer.Serialize(settings)
        StringAssert.Contains(json, """Network""")
        StringAssert.Contains(json, """Interval""")
        Dim restored As List(Of IndexRoot) = SettingsSerializer.Deserialize(json).Indexing.Roots
        Assert.AreEqual(2, restored.Count)
        Assert.AreEqual("C:\", restored(0).Path)
        Assert.AreEqual(RootKind.Drive, restored(0).Kind)
        Assert.AreEqual(RescanPolicy.OnStartup, restored(0).Rescan)
        Assert.AreEqual("\\nas\share", restored(1).Path)
        Assert.AreEqual(RootKind.Network, restored(1).Kind)
        Assert.AreEqual(3, restored(1).MaxDepth)
        Assert.AreEqual(6, restored(1).RescanIntervalHours)
        Assert.IsFalse(restored(1).Enabled)
        Assert.IsFalse(restored(1).Watch)
    End Sub

    ''' <summary>
    ''' 知らない種類・方針の名前（新しい版の値）があっても設定ファイル全体は読め、名前はそのまま書き戻す。
    ''' 空の要素は除き、パスはそろえる。使えないパスと値は、ルートを消さずに残す・既定に戻す。
    ''' </summary>
    <TestMethod>
    Public Sub ToleratesHandEditedRoots()
        Dim settings As AppSettings = SettingsSerializer.Deserialize(
            "{ ""Indexing"": { ""Roots"": [ null, " &
            "{ ""Path"": ""c:/data/"", ""Kind"": ""Cloud"", ""Rescan"": ""Weekly"", ""Color"": ""red"" }, " &
            "{ ""Path"": ""\\\\nas\\share"", ""Kind"": ""network"", ""Watch"": true }, " &
            "{ ""Path"": ""relative"", ""Kind"": ""Folder"", ""MaxDepth"": -1, ""RescanIntervalHours"": 0 } ] } }")
        Dim roots As List(Of IndexRoot) = settings.Indexing.Roots
        Assert.AreEqual(3, roots.Count)
        Assert.AreEqual("C:\data", roots(0).Path)
        Assert.AreEqual(RootKind.Folder, roots(0).Kind, "知らない種類はフォルダとして扱う")
        Assert.AreEqual(RescanPolicy.OnStartup, roots(0).Rescan, "知らない方針は種類の既定")
        Assert.AreEqual(RootKind.Network, roots(1).Kind, "大文字小文字を区別しない")
        Assert.AreEqual(RescanPolicy.Interval, roots(1).Rescan, "方針がなければ種類の既定")
        Assert.IsTrue(roots(0).Watch, "変更監視・本文索引がなければ種類の既定（フォルダは ON）")
        Assert.IsTrue(roots(0).FullText)
        Assert.IsTrue(roots(1).Watch, "書いてあれば、その値")
        Assert.IsFalse(roots(1).FullText, "ネットワークの既定は OFF")
        Assert.AreEqual("relative", roots(2).Path)
        Assert.IsNull(roots(2).MaxDepth)
        Assert.AreEqual(24, roots(2).RescanIntervalHours)
        Dim written As String = SettingsSerializer.Serialize(settings)
        StringAssert.Contains(written, """Cloud""")
        StringAssert.Contains(written, """Weekly""")
        StringAssert.Contains(written, """Color""")
        StringAssert.DoesNotMatch(SettingsSerializer.Serialize(New AppSettings With {.Indexing = New IndexingSettings With {.Roots = New List(Of IndexRoot) From {New IndexRoot With {.Path = "D:\x"}}}}),
                                  New Text.RegularExpressions.Regex("""(Kind|Rescan|Watch|FullText)"": null"), "ない値は null と書かない")
        Assert.AreEqual(0, SettingsSerializer.Deserialize("{ ""Indexing"": { ""Roots"": null } }").Indexing.Roots.Count)
    End Sub

End Class

<TestClass>
Public Class RootLayoutTests

    Private Shared Function CreateLayout(ByRef outer As IndexRoot, ByRef documents As IndexRoot, ByRef deep As IndexRoot, ByRef nas As IndexRoot) As RootLayout
        outer = IndexRoot.Create("C:\", RootKind.Drive)
        documents = IndexRoot.Create("C:\Users\me\Documents", RootKind.Folder)
        deep = IndexRoot.Create("C:\Users\me\Documents\Deep", RootKind.Folder)
        deep.Enabled = False
        nas = IndexRoot.Create("\\nas\share", RootKind.Network)
        Dim duplicate As IndexRoot = IndexRoot.Create("c:\", RootKind.Drive)
        Dim broken As New IndexRoot With {.Path = "relative"}
        Dim other As IndexRoot = IndexRoot.Create("\\nas\archive", RootKind.Network)
        Return RootLayout.Create({outer, documents, Nothing, deep, nas, duplicate, broken, other})
    End Function

    <TestMethod>
    Public Sub SkipsDuplicateAndBrokenRoots()
        Dim outer As IndexRoot = Nothing, documents As IndexRoot = Nothing, deep As IndexRoot = Nothing, nas As IndexRoot = Nothing
        Dim layout As RootLayout = CreateLayout(outer, documents, deep, nas)
        Assert.AreEqual(5, layout.Roots.Count)
        Assert.AreEqual(2, layout.Warnings.Count)
        Assert.AreSame(outer, layout.Roots(0))
        Assert.AreEqual("C:\", layout.PathOf(outer))
        CollectionAssert.AreEqual({"\\nas\archive", "\\nas\share"}, layout.UncPaths().ToArray())
    End Sub

    ''' <summary>包含関係にあるルートは、内側がサブルート。外側のスキャンは内側の手前で止まる（02 §2.2）。</summary>
    <TestMethod>
    Public Sub InnerRootsStopOuterScan()
        Dim outer As IndexRoot = Nothing, documents As IndexRoot = Nothing, deep As IndexRoot = Nothing, nas As IndexRoot = Nothing
        Dim layout As RootLayout = CreateLayout(outer, documents, deep, nas)
        CollectionAssert.AreEqual({"C:\Users\me\Documents", "C:\Users\me\Documents\Deep"}, layout.InnerRootsOf(outer).ToArray())
        CollectionAssert.AreEqual({"C:\Users\me\Documents\Deep"}, layout.InnerRootsOf(documents).ToArray())
        Assert.AreEqual(0, layout.InnerRootsOf(nas).Count)

        Assert.IsTrue(layout.IsOtherRoot(outer, "C:\Users\me\Documents"))
        Assert.IsTrue(layout.IsOtherRoot(outer, "\\?\c:\users\me\documents\"))
        Assert.IsFalse(layout.IsOtherRoot(outer, "C:\Users"))
        Assert.IsFalse(layout.IsOtherRoot(outer, "C:\"), "スキャンしているルート自体")
        Assert.IsTrue(layout.IsOtherRoot(documents, "C:\Users\me\Documents\Deep"), "無効なサブルートにも降りない")
        Assert.IsFalse(layout.IsOtherRoot(documents, "C:\Users\me\Documents"))
    End Sub

    ''' <summary>UNC のサブルートも、\\?\UNC\ の形と末尾の区切りで判定できる。サイドバーに出すのは UNC のルートだけ（割り当てたドライブは出さない。無効なものは出す）。</summary>
    <TestMethod>
    Public Sub UncSubRootsAndSidebarPaths()
        Dim share As IndexRoot = IndexRoot.Create("\\nas\share", RootKind.Network)
        Dim inner As IndexRoot = IndexRoot.Create("\\nas\share\sub", RootKind.Network)
        inner.Enabled = False
        Dim mapped As IndexRoot = IndexRoot.Create("Z:\", RootKind.Network)
        Dim layout As RootLayout = RootLayout.Create({share, inner, mapped})
        Assert.IsTrue(layout.IsOtherRoot(share, "\\?\UNC\nas\share\sub\"))
        Assert.IsFalse(layout.IsOtherRoot(share, "\\?\UNC\nas\share\other"))
        CollectionAssert.AreEqual({"\\nas\share", "\\nas\share\sub"}, layout.UncPaths().ToArray())
    End Sub

    <TestMethod>
    Public Sub OwnerIsInnermostRoot()
        Dim outer As IndexRoot = Nothing, documents As IndexRoot = Nothing, deep As IndexRoot = Nothing, nas As IndexRoot = Nothing
        Dim layout As RootLayout = CreateLayout(outer, documents, deep, nas)
        Assert.AreSame(documents, layout.OwnerOf("C:\Users\me\Documents\a\b.md"))
        Assert.AreSame(documents, layout.OwnerOf("C:\Users\me\Documents"))
        Assert.AreSame(deep, layout.OwnerOf("C:\Users\me\Documents\Deep\x"), "無効なルートも、その範囲を受け持つ")
        Assert.AreSame(outer, layout.OwnerOf("c:\windows"))
        Assert.AreSame(nas, layout.OwnerOf("\\?\UNC\nas\share\a"))
        Assert.IsNull(layout.OwnerOf("E:\x"))
        Assert.IsNull(layout.OwnerOf("\\nas\other\x"))
        Assert.IsNull(layout.OwnerOf("relative"))
    End Sub

End Class
