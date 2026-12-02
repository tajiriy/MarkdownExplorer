Imports MarkdownExplorer.Core.Rules
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class RuleSetTests

    Private Shared Function Compile(ParamArray rules As ExclusionRule()) As RuleSet
        Return RuleSet.Compile(rules, Function(text) text.Replace("%LOCALAPPDATA%", "C:\Users\me\AppData\Local").Replace("%APPDATA%", "C:\Users\me\AppData\Roaming").Replace("%RELATIVE%", "relative"))
    End Function

    ''' <summary>上から順に判定して、最後の項目の結果を返す（スキャンが降りていくのと同じ）。</summary>
    Private Shared Function Walk(rules As RuleSet, ParamArray paths As String()) As RuleDecision
        Dim policy As ChildPolicy = ChildPolicy.IncludeAll
        Dim decision As RuleDecision = Nothing
        For Each path As String In paths
            decision = rules.Evaluate(policy, path, IO.Path.GetFileName(path.TrimEnd("\"c)))
            policy = decision.Children
        Next
        Return decision
    End Function

    <TestMethod>
    Public Sub ExcludeHidesItemAndDescendants()
        Dim rules As RuleSet = Compile(New ExclusionRule(ExclusionKind.Exclude, "C:\Windows"))
        Assert.IsTrue(Walk(rules, "C:\").Included)
        Assert.IsFalse(Walk(rules, "C:\", "C:\Windows").Included)
        Assert.IsFalse(Walk(rules, "C:\", "C:\Windows", "C:\Windows\System32").Included)
        Assert.IsTrue(Walk(rules, "C:\", "C:\Users").Included)
        ' 大文字小文字・末尾の区切り・\\?\ の違いは同じに扱う
        Assert.IsFalse(Walk(rules, "C:\", "c:\WINDOWS\").Included)
        Assert.IsFalse(Walk(rules, "C:\", "\\?\C:\Windows").Included)
    End Sub

    <TestMethod>
    Public Sub ExcludeContentsKeepsFolderOnly()
        Dim rules As RuleSet = Compile(New ExclusionRule(ExclusionKind.ExcludeContents, "node_modules"))
        Dim folder As RuleDecision = Walk(rules, "D:\src", "D:\src\app", "D:\src\app\node_modules")
        Assert.IsTrue(folder.Included)
        Assert.AreEqual(ChildMode.ExcludeAll, folder.Children.Mode)
        Assert.IsFalse(Walk(rules, "D:\src", "D:\src\app", "D:\src\app\node_modules", "D:\src\app\node_modules\lodash").Included)
        ' 名前は大文字小文字を区別しない
        Assert.IsTrue(Walk(rules, "D:\src", "D:\src\Node_Modules").MatchedRule)
    End Sub

    ''' <summary>階層制限: 指定フォルダから N 階層下まで（02 §2.3 の Program Files → 1 階層）。</summary>
    <TestMethod>
    Public Sub DepthLimitStopsBelowLevel()
        Dim rules As RuleSet = Compile(New ExclusionRule(ExclusionKind.DepthLimit, "C:\Program Files", 1))
        Assert.IsTrue(Walk(rules, "C:\", "C:\Program Files").Included)
        Assert.IsTrue(Walk(rules, "C:\", "C:\Program Files", "C:\Program Files\App").Included)
        Assert.IsFalse(Walk(rules, "C:\", "C:\Program Files", "C:\Program Files\App", "C:\Program Files\App\bin").Included)
        ' 深さ 0 は指定フォルダ自体だけ
        Dim zero As RuleSet = Compile(New ExclusionRule(ExclusionKind.DepthLimit, "C:\Only", 0))
        Assert.IsTrue(Walk(zero, "C:\", "C:\Only").Included)
        Assert.IsFalse(Walk(zero, "C:\", "C:\Only", "C:\Only\x").Included)
    End Sub

    ''' <summary>深い（具体的な）パスのルールが優先する。無制限の階層制限は、上位の階層制限を上書きする。</summary>
    <TestMethod>
    Public Sub DeeperRuleWins()
        Dim rules As RuleSet = Compile(
            New ExclusionRule(ExclusionKind.DepthLimit, "C:\Program Files", 1),
            New ExclusionRule(ExclusionKind.DepthLimit, "C:\Program Files\Big", Nothing),
            New ExclusionRule(ExclusionKind.DepthLimit, "%APPDATA%", 2))
        Assert.IsTrue(Walk(rules, "C:\", "C:\Program Files", "C:\Program Files\Big", "C:\Program Files\Big\bin", "C:\Program Files\Big\bin\x.dll").Included)
        Assert.IsFalse(Walk(rules, "C:\", "C:\Program Files", "C:\Program Files\Other", "C:\Program Files\Other\bin").Included)
        Dim roaming As String() = {"C:\", "C:\Users", "C:\Users\me", "C:\Users\me\AppData", "C:\Users\me\AppData\Roaming"}
        Assert.IsTrue(Walk(rules, roaming.Concat({"C:\Users\me\AppData\Roaming\Code", "C:\Users\me\AppData\Roaming\Code\User"}).ToArray()).Included)
        Assert.IsFalse(Walk(rules, roaming.Concat({"C:\Users\me\AppData\Roaming\Code", "C:\Users\me\AppData\Roaming\Code\User", "C:\Users\me\AppData\Roaming\Code\User\x"}).ToArray()).Included)
    End Sub

    ''' <summary>同じ書き方のルールが同じ項目に当てはまるときは、例外 &gt; 完全除外 &gt; 中身を除外 &gt; 階層制限（02 §2.3）。</summary>
    <TestMethod>
    Public Sub PriorityAtSameItem()
        Dim excludeOverContents As RuleSet = Compile(
            New ExclusionRule(ExclusionKind.ExcludeContents, "D:\data\cache"),
            New ExclusionRule(ExclusionKind.Exclude, "D:\data\cache"))
        Assert.IsFalse(Walk(excludeOverContents, "D:\data", "D:\data\cache").Included)
        Dim contentsOverLimit As RuleSet = Compile(
            New ExclusionRule(ExclusionKind.DepthLimit, "cache", 3),
            New ExclusionRule(ExclusionKind.ExcludeContents, "cach?"))
        Dim decision As RuleDecision = Walk(contentsOverLimit, "D:\data", "D:\data\cache")
        Assert.IsTrue(decision.Included)
        Assert.AreEqual(ChildMode.ExcludeAll, decision.Children.Mode)
        Dim excludeOverLimit As RuleSet = Compile(
            New ExclusionRule(ExclusionKind.DepthLimit, "cache", 3),
            New ExclusionRule(ExclusionKind.Exclude, "*he"))
        Assert.IsFalse(Walk(excludeOverLimit, "D:\data", "D:\data\cache").Included)
        Dim exceptionOverExclude As RuleSet = Compile(
            New ExclusionRule(ExclusionKind.Exclude, "D:\data\keep"),
            New ExclusionRule(ExclusionKind.Exception, "D:\data\keep"))
        Assert.IsTrue(Walk(exceptionOverExclude, "D:\data", "D:\data\keep").Included)
    End Sub

    ''' <summary>パス（環境変数入りを含む）で指定したルールは、同じ項目の名前・ワイルドカードのルールより優先する（07 §1 の 19）。</summary>
    <TestMethod>
    Public Sub PathRuleBeatsNameRule()
        Dim rules As RuleSet = Compile(
            New ExclusionRule(ExclusionKind.ExcludeContents, "bin"),
            New ExclusionRule(ExclusionKind.DepthLimit, "D:\proj\bin", 2),
            New ExclusionRule(ExclusionKind.Exclude, "cache"),
            New ExclusionRule(ExclusionKind.ExcludeContents, "%LOCALAPPDATA%\cache"),
            New ExclusionRule(ExclusionKind.Exclude, "keep*"),
            New ExclusionRule(ExclusionKind.Exception, "D:\data\keep"))
        Assert.IsTrue(Walk(rules, "D:\proj", "D:\proj\bin", "D:\proj\bin\Debug", "D:\proj\bin\Debug\net48").Included)
        Assert.IsFalse(Walk(rules, "D:\proj", "D:\proj\bin", "D:\proj\bin\Debug", "D:\proj\bin\Debug\net48", "D:\proj\bin\Debug\net48\x.dll").Included)
        Assert.IsFalse(Walk(rules, "D:\other", "D:\other\bin", "D:\other\bin\Debug").Included, "ほかの場所の bin には名前のルールが効く")
        Dim cache As RuleDecision = Walk(rules, "C:\Users\me\AppData\Local", "C:\Users\me\AppData\Local\cache")
        Assert.IsTrue(cache.Included)
        Assert.AreEqual(ChildMode.ExcludeAll, cache.Children.Mode)
        Assert.IsFalse(Walk(rules, "D:\data", "D:\data\cache").Included)
        Assert.IsTrue(Walk(rules, "D:\data", "D:\data\keep").Included)
        Assert.IsFalse(Walk(rules, "D:\data", "D:\data\keeper").Included)
    End Sub

    ''' <summary>名前・ワイルドカードの階層制限は、当てはまるフォルダごとに効く。上位の階層制限の中でも、当てはまったフォルダから数え直す。</summary>
    <TestMethod>
    Public Sub NameDepthLimitAppliesPerFolder()
        Dim rules As RuleSet = Compile(
            New ExclusionRule(ExclusionKind.DepthLimit, "foo", 1),
            New ExclusionRule(ExclusionKind.DepthLimit, "D:\lim", 1),
            New ExclusionRule(ExclusionKind.DepthLimit, "cache*", 0))
        Assert.IsTrue(Walk(rules, "D:\a", "D:\a\foo", "D:\a\foo\x").Included)
        Assert.IsFalse(Walk(rules, "D:\a", "D:\a\foo", "D:\a\foo\x", "D:\a\foo\x\y").Included)
        Assert.IsTrue(Walk(rules, "D:\b", "D:\b\c", "D:\b\c\foo", "D:\b\c\foo\x").Included)
        Assert.IsFalse(Walk(rules, "D:\b", "D:\b\c", "D:\b\c\foo", "D:\b\c\foo\x", "D:\b\c\foo\x\y").Included)
        Assert.IsTrue(Walk(rules, "D:\", "D:\lim", "D:\lim\foo", "D:\lim\foo\x").Included)
        Assert.IsFalse(Walk(rules, "D:\", "D:\lim", "D:\lim\bar", "D:\lim\bar\x").Included)
        Assert.IsTrue(Walk(rules, "D:\a", "D:\a\cache1").Included)
        Assert.IsFalse(Walk(rules, "D:\a", "D:\a\cache1", "D:\a\cache1\x").Included)
    End Sub

    ''' <summary>階層制限の範囲の中でも、例外は無制限に戻し、中身を除外はその配下を除く。</summary>
    <TestMethod>
    Public Sub RulesInsideDepthLimit()
        Dim rules As RuleSet = Compile(
            New ExclusionRule(ExclusionKind.DepthLimit, "D:\lim", 3),
            New ExclusionRule(ExclusionKind.Exception, "D:\lim\keep"),
            New ExclusionRule(ExclusionKind.ExcludeContents, "obj"))
        Assert.IsTrue(Walk(rules, "D:\", "D:\lim", "D:\lim\keep", "D:\lim\keep\a", "D:\lim\keep\a\b", "D:\lim\keep\a\b\c").Included)
        Assert.IsFalse(Walk(rules, "D:\", "D:\lim", "D:\lim\src", "D:\lim\src\a", "D:\lim\src\a\b", "D:\lim\src\a\b\c").Included)
        Assert.IsTrue(Walk(rules, "D:\", "D:\lim", "D:\lim\obj").Included)
        Assert.IsFalse(Walk(rules, "D:\", "D:\lim", "D:\lim\obj", "D:\lim\obj\x").Included)
        Assert.IsTrue(Walk(rules, "D:\", "D:\lim", "D:\lim\src", "D:\lim\src\x").Included)
    End Sub

    ''' <summary>パスは「/」の区切り、\\?\UNC\ の形、ドライブのルートも同じ項目として扱う。パスや名前がなくても例外にならない。</summary>
    <TestMethod>
    Public Sub NormalizesPaths()
        Dim rules As RuleSet = Compile(
            New ExclusionRule(ExclusionKind.Exclude, "D:/data/x"),
            New ExclusionRule(ExclusionKind.Exclude, "\\nas\share\old\"),
            New ExclusionRule(ExclusionKind.DepthLimit, "E:\", 1))
        Assert.IsFalse(Walk(rules, "D:\data", "D:\data\x").Included)
        Assert.IsFalse(Walk(rules, "D:\data", "D:/data/X").Included)
        Assert.IsFalse(Walk(rules, "\\nas\share", "\\?\UNC\nas\share\old").Included)
        Assert.IsTrue(Walk(rules, "\\nas\share", "\\nas\share\new").Included)
        Assert.IsTrue(Walk(rules, "E:\", "E:\a").Included)
        Assert.IsFalse(Walk(rules, "E:\", "E:\a", "E:\a\b").Included)
        Dim none As RuleDecision = rules.Evaluate(ChildPolicy.IncludeAll, Nothing, Nothing)
        Assert.IsTrue(none.Included)
        Assert.AreEqual(ChildMode.IncludeAll, none.Children.Mode)
    End Sub

    ''' <summary>除外された範囲の中で含め直せるのは例外だけ。例外の配下でも、さらに深いルールは効く。</summary>
    <TestMethod>
    Public Sub OnlyExceptionReincludes()
        Dim rules As RuleSet = Compile(
            New ExclusionRule(ExclusionKind.Exclude, "C:\Windows"),
            New ExclusionRule(ExclusionKind.Exception, "C:\Windows\Fonts"),
            New ExclusionRule(ExclusionKind.DepthLimit, "C:\Windows\Logs", Nothing),
            New ExclusionRule(ExclusionKind.Exclude, "*.tmp"))
        Assert.IsTrue(Walk(rules, "C:\", "C:\Windows", "C:\Windows\Fonts").Included)
        Assert.IsTrue(Walk(rules, "C:\", "C:\Windows", "C:\Windows\Fonts", "C:\Windows\Fonts\Meiryo.ttc").Included)
        Assert.IsFalse(Walk(rules, "C:\", "C:\Windows", "C:\Windows\Fonts", "C:\Windows\Fonts\cache.TMP").Included)
        Assert.IsFalse(Walk(rules, "C:\", "C:\Windows", "C:\Windows\Logs").Included, "例外でないルールは、除外された範囲の中では含め直さない")
    End Sub

    <TestMethod>
    Public Sub WildcardAndNameMatchFiles()
        Dim rules As RuleSet = Compile(
            New ExclusionRule(ExclusionKind.Exclude, "~$*"),
            New ExclusionRule(ExclusionKind.Exclude, "Thumbs.db"))
        Assert.IsFalse(Walk(rules, "D:\docs", "D:\docs\~$report.docx").Included)
        Assert.IsFalse(Walk(rules, "D:\docs", "D:\docs\thumbs.DB").Included)
        Assert.IsTrue(Walk(rules, "D:\docs", "D:\docs\report.docx").Included)
        Assert.IsFalse(Walk(rules, "D:\docs", "D:\docs\report.docx").MatchedRule)
    End Sub

    ''' <summary>使えないルールと、環境変数を展開できないルールは、警告を残して飛ばす。</summary>
    <TestMethod>
    Public Sub SkipsInvalidAndUnexpandableRules()
        Dim rules As RuleSet = Compile(
            New ExclusionRule(ExclusionKind.Exception, "node_modules"),
            New ExclusionRule(ExclusionKind.Unknown, "D:\x"),
            New ExclusionRule(ExclusionKind.Exclude, "%UNDEFINED_VAR%\x"),
            New ExclusionRule(ExclusionKind.Exclude, "%RELATIVE%\x"),
            New ExclusionRule(ExclusionKind.Exclude, "%LOCALAPPDATA%\Temp"))
        Assert.AreEqual(4, rules.Warnings.Count)
        Assert.IsTrue(Walk(rules, "D:\", "D:\x").Included)
        Assert.IsFalse(Walk(rules, "C:\Users\me\AppData\Local", "C:\Users\me\AppData\Local\Temp").Included)
        Assert.IsTrue(Walk(rules, "D:\src", "D:\src\node_modules").Included)
    End Sub

End Class

<TestClass>
Public Class WildcardPatternTests

    <TestMethod>
    Public Sub MatchesStarAndQuestion()
        Assert.IsTrue(New WildcardPattern("*.tmp").IsMatch("a.tmp"))
        Assert.IsTrue(New WildcardPattern("*.tmp").IsMatch("A.TMP"))
        Assert.IsTrue(New WildcardPattern("*.tmp").IsMatch(".tmp"))
        Assert.IsFalse(New WildcardPattern("*.tmp").IsMatch("a.tmp.bak"))
        Assert.IsTrue(New WildcardPattern("~$*").IsMatch("~$report.docx"))
        Assert.IsFalse(New WildcardPattern("~$*").IsMatch("report~$.docx"))
        Assert.IsTrue(New WildcardPattern("file?.log").IsMatch("file1.log"))
        Assert.IsFalse(New WildcardPattern("file?.log").IsMatch("file10.log"))
        Assert.IsTrue(New WildcardPattern("*a*b*c").IsMatch("xxaxxbxxc"))
        Assert.IsFalse(New WildcardPattern("*a*b*c").IsMatch("xxaxxcxxb"))
        Assert.IsTrue(New WildcardPattern("*").IsMatch(""))
        Assert.IsFalse(New WildcardPattern("?").IsMatch(""))
        Assert.IsFalse(New WildcardPattern("a").IsMatch(Nothing))
        Assert.IsTrue(New WildcardPattern("*b").IsMatch("*ab"), "パターンの「*」は、名前の「*」とも文字として合わせず、0 文字以上として扱う")
        Assert.IsTrue(New WildcardPattern("a*").IsMatch("a*"))
    End Sub

End Class
