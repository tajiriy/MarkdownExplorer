Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class ExclusionRuleTests

    ''' <summary>対象の書き方から、指定方法（02 §2.3 の 4 つ）を決める。</summary>
    <TestMethod>
    Public Sub ClassifiesTargets()
        Assert.AreEqual(RuleTargetKind.Path, ExclusionRule.ClassifyTarget("C:\Windows"))
        Assert.AreEqual(RuleTargetKind.Path, ExclusionRule.ClassifyTarget("C:/Program Files"))
        Assert.AreEqual(RuleTargetKind.Path, ExclusionRule.ClassifyTarget("\\server\share\dir"))
        Assert.AreEqual(RuleTargetKind.EnvironmentPath, ExclusionRule.ClassifyTarget("%LOCALAPPDATA%\Temp"))
        Assert.AreEqual(RuleTargetKind.EnvironmentPath, ExclusionRule.ClassifyTarget("%SystemRoot%"))
        Assert.AreEqual(RuleTargetKind.Name, ExclusionRule.ClassifyTarget("node_modules"))
        Assert.AreEqual(RuleTargetKind.Name, ExclusionRule.ClassifyTarget(".git"))
        Assert.AreEqual(RuleTargetKind.Name, ExclusionRule.ClassifyTarget("$Recycle.Bin"))
        Assert.AreEqual(RuleTargetKind.Wildcard, ExclusionRule.ClassifyTarget("*.tmp"))
        Assert.AreEqual(RuleTargetKind.Wildcard, ExclusionRule.ClassifyTarget("~$*"))
        Assert.AreEqual(RuleTargetKind.Wildcard, ExclusionRule.ClassifyTarget("file?.log"))
    End Sub

    <TestMethod>
    Public Sub RejectsBadTargets()
        Assert.AreEqual(RuleTargetKind.Invalid, ExclusionRule.ClassifyTarget(Nothing))
        Assert.AreEqual(RuleTargetKind.Invalid, ExclusionRule.ClassifyTarget("  "))
        ' 相対パス（区切りを含む名前）・パスの途中のワイルドカード・閉じていない環境変数は使えない
        Assert.AreEqual(RuleTargetKind.Invalid, ExclusionRule.ClassifyTarget("src\bin"))
        Assert.AreEqual(RuleTargetKind.Invalid, ExclusionRule.ClassifyTarget("C:\*\bin"))
        Assert.AreEqual(RuleTargetKind.Invalid, ExclusionRule.ClassifyTarget("%APPDATA"))
        Assert.AreEqual(RuleTargetKind.Invalid, ExclusionRule.ClassifyTarget("a|b"))
        Assert.AreEqual(RuleTargetKind.Invalid, ExclusionRule.ClassifyTarget("C:"))
        ' 環境変数入りのパスのワイルドカード、閉じた % の直後に文字が続くもの、パスの途中の「:」、半角でないドライブ名
        Assert.AreEqual(RuleTargetKind.Invalid, ExclusionRule.ClassifyTarget("%TEMP%\*.tmp"))
        Assert.AreEqual(RuleTargetKind.Invalid, ExclusionRule.ClassifyTarget("%A%B"))
        Assert.AreEqual(RuleTargetKind.Invalid, ExclusionRule.ClassifyTarget("C:\a:b"))
        Assert.AreEqual(RuleTargetKind.Invalid, ExclusionRule.ClassifyTarget("\\server\share:x"))
        Assert.AreEqual(RuleTargetKind.Invalid, ExclusionRule.ClassifyTarget("Ｃ:\Windows"))
        Assert.AreEqual(RuleTargetKind.EnvironmentPath, ExclusionRule.ClassifyTarget("%A%/b"))
        ' 空の階層・「.」・「..」を含むパスは、比べても一致しない効かないルールなので受け付けない（B-IX-09）。末尾の区切りは許す
        Assert.AreEqual(RuleTargetKind.Invalid, ExclusionRule.ClassifyTarget("D:\work\\tmp"))
        Assert.AreEqual(RuleTargetKind.Invalid, ExclusionRule.ClassifyTarget("D:\\work"))
        Assert.AreEqual(RuleTargetKind.Invalid, ExclusionRule.ClassifyTarget("D:\a\..\b"))
        Assert.AreEqual(RuleTargetKind.Invalid, ExclusionRule.ClassifyTarget("D:\a\.\b"))
        Assert.AreEqual(RuleTargetKind.Invalid, ExclusionRule.ClassifyTarget("\\nas\\share"))
        Assert.AreEqual(RuleTargetKind.Invalid, ExclusionRule.ClassifyTarget("%TEMP%\a\..\b"))
        Assert.AreEqual(RuleTargetKind.Invalid, ExclusionRule.ClassifyTarget("%TEMP%\\a"))
        Assert.AreEqual(RuleTargetKind.Path, ExclusionRule.ClassifyTarget("D:\archive\"))
        Assert.AreEqual(RuleTargetKind.Path, ExclusionRule.ClassifyTarget("D:\"))
        Assert.AreEqual(RuleTargetKind.EnvironmentPath, ExclusionRule.ClassifyTarget("%TEMP%\"))
    End Sub

    ''' <summary>例外はパスでだけ指定できる（02 §2.3）。階層制限の深さは 0 以上、Nothing は無制限。</summary>
    <TestMethod>
    Public Sub ValidatesRules()
        Assert.IsTrue(New ExclusionRule(ExclusionKind.Exception, "%APPDATA%\Code\User").IsValid)
        Assert.IsTrue(New ExclusionRule(ExclusionKind.Exception, "C:\Windows\Fonts").IsValid)
        Assert.IsFalse(New ExclusionRule(ExclusionKind.Exception, "node_modules").IsValid)
        Assert.IsFalse(New ExclusionRule(ExclusionKind.Exception, "*.md").IsValid)
        Assert.IsTrue(New ExclusionRule(ExclusionKind.DepthLimit, "C:\Program Files", 1).IsValid)
        Assert.IsTrue(New ExclusionRule(ExclusionKind.DepthLimit, "C:\Program Files\Big", Nothing).IsValid)
        Assert.IsFalse(New ExclusionRule(ExclusionKind.DepthLimit, "C:\Program Files", -1).IsValid)
        Assert.IsTrue(New ExclusionRule(ExclusionKind.ExcludeContents, "node_modules").IsValid)
        Assert.IsTrue(New ExclusionRule(ExclusionKind.Exclude, "~$*").IsValid)
        Assert.IsFalse(New ExclusionRule(ExclusionKind.Exclude, "").IsValid)
    End Sub

    ''' <summary>ルールは settings.json に書いて読むと同じに戻る。使えないルール・知らない種類も残し（書き戻す）、IsValid で見分ける。</summary>
    <TestMethod>
    Public Sub RulesRoundTripAndInvalidOnesAreKept()
        Dim settings As New AppSettings()
        settings.Indexing.Rules.Add(New ExclusionRule(ExclusionKind.Exclude, "C:\Windows"))
        settings.Indexing.Rules.Add(New ExclusionRule(ExclusionKind.ExcludeContents, "node_modules"))
        settings.Indexing.Rules.Add(New ExclusionRule(ExclusionKind.DepthLimit, "C:\Program Files", 1))
        settings.Indexing.Rules.Add(New ExclusionRule(ExclusionKind.DepthLimit, "D:\Deep", Nothing))
        settings.Indexing.Rules.Add(New ExclusionRule(ExclusionKind.Exception, "%APPDATA%\Code\User"))
        Dim json As String = SettingsSerializer.Serialize(settings)
        StringAssert.Contains(json, """ExcludeContents""")
        Dim restored As AppSettings = SettingsSerializer.Deserialize(json)
        Assert.AreEqual(5, restored.Indexing.Rules.Count)
        Assert.AreEqual(ExclusionKind.DepthLimit, restored.Indexing.Rules(2).Kind)
        Assert.AreEqual(1, restored.Indexing.Rules(2).Depth)
        Assert.IsNull(restored.Indexing.Rules(3).Depth)
        Assert.AreEqual("%APPDATA%\Code\User", restored.Indexing.Rules(4).Target)

        Dim broken As AppSettings = SettingsSerializer.Deserialize(
            "{ ""Indexing"": { ""Rules"": [ null, { ""Kind"": ""Exception"", ""Target"": ""node_modules"" }, { ""Kind"": ""Exclude"", ""Target"": ""*.tmp"" }, " &
            "{ ""Kind"": ""Hide"", ""Target"": ""x"", ""Comment"": ""新しい版の項目"" }, { ""Kind"": 1, ""Target"": ""y"" } ] } }")
        Assert.AreEqual(4, broken.Indexing.Rules.Count, "空の要素だけを除く")
        Assert.IsFalse(broken.Indexing.Rules(0).IsValid, "名前で指定した例外")
        Assert.IsTrue(broken.Indexing.Rules(1).IsValid)
        Assert.AreEqual(ExclusionKind.Unknown, broken.Indexing.Rules(2).Kind)
        Assert.IsFalse(broken.Indexing.Rules(2).IsValid)
        Assert.AreEqual(ExclusionKind.Unknown, broken.Indexing.Rules(3).Kind, "数の種類は受け付けない")
        ' 知らない種類の名前と知らない項目は、そのまま書き戻す
        Dim written As String = SettingsSerializer.Serialize(broken)
        StringAssert.Contains(written, """Hide""")
        StringAssert.Contains(written, "新しい版の項目")
        Assert.AreEqual(0, SettingsSerializer.Deserialize("{ ""Indexing"": null }").Indexing.Rules.Count)
        ' 種類は大文字小文字を区別しない
        Assert.AreEqual(ExclusionKind.ExcludeContents, SettingsSerializer.Deserialize("{ ""Indexing"": { ""Rules"": [ { ""Kind"": ""excludecontents"", ""Target"": ""bin"" } ] } }").Indexing.Rules(0).Kind)
    End Sub

End Class
