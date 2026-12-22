Imports MarkdownExplorer.Core.Rules
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class RuleSetTests

    Private Shared Function Compile(ParamArray rules As ExclusionRule()) As RuleSet
        Return RuleSet.Compile(rules, Function(text) text.Replace("%LOCALAPPDATA%", "C:\Users\me\AppData\Local").Replace("%APPDATA%", "C:\Users\me\AppData\Roaming").Replace("%USERPROFILE%", "C:\Users\me").Replace("%RELATIVE%", "relative"))
    End Function

    ''' <summary>上から順に判定して、最後の項目の結果を返す（スキャンが降りていくのと同じ）。</summary>
    Private Shared Function Walk(rules As RuleSet, ParamArray paths As String()) As RuleDecision
        Return WalkHidden(rules, New String() {}, paths)
    End Function

    ''' <summary><see cref="Walk"/> と同じ。hiddenPaths に挙げた項目は、隠し・システムの項目（ルートが隠しを含めない）として判定する。</summary>
    Private Shared Function WalkHidden(rules As RuleSet, hiddenPaths As String(), ParamArray paths As String()) As RuleDecision
        Dim policy As ChildPolicy = ChildPolicy.IncludeAll
        Dim decision As RuleDecision = Nothing
        For Each path As String In paths
            decision = rules.Evaluate(policy, path, IO.Path.GetFileName(path.TrimEnd("\"c)), hiddenPaths.Contains(path))
            policy = decision.Children
        Next
        Return decision
    End Function

    ''' <summary>
    ''' 保存済みの設定に、空の階層・「.」・「..」を含むパスのルールがあっても、設定の読み込みは壊れない。ルールは捨てずに残り（次の保存で消さない）、
    ''' 判定するとき（Compile）に 1 行ずつ警告を残して飛ばす。ほかのルールは効く（B-IX-09）。
    ''' </summary>
    <TestMethod>
    Public Sub KeepsButSkipsSavedRulesWithBadPathSegments()
        Dim settings As New MarkdownExplorer.Core.Settings.AppSettings()
        settings.Indexing.Rules.Add(New ExclusionRule(ExclusionKind.Exclude, "D:\work\\tmp"))
        settings.Indexing.Rules.Add(New ExclusionRule(ExclusionKind.Exclude, "D:\a\..\b"))
        settings.Indexing.Rules.Add(New ExclusionRule(ExclusionKind.Exclude, "D:\ok"))
        Dim loaded As MarkdownExplorer.Core.Settings.AppSettings = MarkdownExplorer.Core.Settings.SettingsSerializer.Deserialize(MarkdownExplorer.Core.Settings.SettingsSerializer.Serialize(settings))
        Assert.AreEqual(3, loaded.Indexing.Rules.Count, "捨てずに残す")
        Dim compiled As RuleSet = Compile(loaded.Indexing.Rules.ToArray())
        Assert.AreEqual(2, compiled.Warnings.Count, "飛ばしたルールごとに 1 行")
        Assert.IsFalse(Walk(compiled, "D:\", "D:\ok").Included)
    End Sub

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
        Assert.AreEqual(ChildMode.ExcludeAll, Walk(rules, "D:\src", "D:\src\Node_Modules").Children.Mode)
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
        Dim none As RuleDecision = rules.Evaluate(ChildPolicy.IncludeAll, Nothing, Nothing, False)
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

    ''' <summary>中身を除外した node_modules の配下にある例外へは、経路のフォルダだけを索引に入れて降りる（02 §2.3、04 §4.3）。</summary>
    <TestMethod>
    Public Sub ExceptionUnderExcludedContents()
        Dim rules As RuleSet = Compile(
            New ExclusionRule(ExclusionKind.ExcludeContents, "node_modules"),
            New ExclusionRule(ExclusionKind.Exception, "D:\src\app\node_modules\mylib\docs"))
        Dim modules As String() = {"D:\src", "D:\src\app", "D:\src\app\node_modules"}
        Dim mylib As String() = modules.Concat({"D:\src\app\node_modules\mylib"}).ToArray()
        Assert.IsTrue(Walk(rules, "D:\src").Descend, "ふつうのフォルダには降りる")

        Dim modulesDecision As RuleDecision = Walk(rules, modules)
        Assert.IsTrue(modulesDecision.Included)
        Assert.AreEqual(ChildMode.ExcludeAll, modulesDecision.Children.Mode)
        Assert.IsTrue(modulesDecision.Descend, "例外へ向かう経路なので、中を列挙する")
        Dim mylibDecision As RuleDecision = Walk(rules, mylib)
        Assert.IsTrue(mylibDecision.Included)
        Assert.IsTrue(mylibDecision.Descend)
        Dim docs As RuleDecision = Walk(rules, mylib.Concat({"D:\src\app\node_modules\mylib\docs"}).ToArray())
        Assert.IsTrue(docs.Included)
        Assert.AreEqual(ChildMode.IncludeAll, docs.Children.Mode)
        Assert.IsTrue(Walk(rules, mylib.Concat({"D:\src\app\node_modules\mylib\docs", "D:\src\app\node_modules\mylib\docs\guide", "D:\src\app\node_modules\mylib\docs\guide\a.md"}).ToArray()).Included)

        ' 経路から外れた項目は入れず、降りない
        Dim lodash As RuleDecision = Walk(rules, modules.Concat({"D:\src\app\node_modules\lodash"}).ToArray())
        Assert.IsFalse(lodash.Included)
        Assert.IsFalse(lodash.Descend)
        Assert.IsFalse(Walk(rules, mylib.Concat({"D:\src\app\node_modules\mylib\src"}).ToArray()).Included)
        Assert.IsFalse(Walk(rules, mylib.Concat({"D:\src\app\node_modules\mylib\package.json"}).ToArray()).Included)
        ' ほかの node_modules には降りない
        Dim other As RuleDecision = Walk(rules, "D:\src", "D:\src\web", "D:\src\web\node_modules")
        Assert.IsTrue(other.Included)
        Assert.IsFalse(other.Descend)
    End Sub

    ''' <summary>経路上のフォルダは、完全除外・隠し・階層制限を超えた所でも索引に入れる。UNC と環境変数のパスでも同じ。</summary>
    <TestMethod>
    Public Sub ExceptionPathThroughExcludedAndHidden()
        Dim rules As RuleSet = Compile(
            New ExclusionRule(ExclusionKind.Exclude, "C:\Windows"),
            New ExclusionRule(ExclusionKind.Exception, "C:\Windows\Fonts"),
            New ExclusionRule(ExclusionKind.DepthLimit, "%USERPROFILE%\AppData", 1),
            New ExclusionRule(ExclusionKind.Exception, "%APPDATA%\Code\User"),
            New ExclusionRule(ExclusionKind.Exception, "D:\hid\keep"),
            New ExclusionRule(ExclusionKind.Exclude, "\\nas\share\old"),
            New ExclusionRule(ExclusionKind.Exception, "\\nas\share\old\keep"))

        ' C:\Windows 自体は入るが、その中のほかの項目は入らない（02 §2.3 の例）
        Dim windows As RuleDecision = Walk(rules, "C:\", "C:\Windows")
        Assert.IsTrue(windows.Included)
        Assert.IsTrue(windows.Descend)
        Dim system32 As RuleDecision = Walk(rules, "C:\", "C:\Windows", "C:\Windows\System32")
        Assert.IsFalse(system32.Included)
        Assert.IsFalse(system32.Descend)
        Assert.IsTrue(Walk(rules, "C:\", "C:\Windows", "C:\Windows\Fonts", "C:\Windows\Fonts\meiryo.ttc").Included)

        ' 階層制限を超えた所（Roaming\Code）も、経路なら入る
        Dim roaming As String() = {"C:\", "C:\Users", "C:\Users\me", "C:\Users\me\AppData", "C:\Users\me\AppData\Roaming"}
        Dim appData As String() = {"C:\Users\me\AppData"}
        Dim code As RuleDecision = WalkHidden(rules, appData, roaming.Concat({"C:\Users\me\AppData\Roaming\Code"}).ToArray())
        Assert.IsTrue(code.Included)
        Assert.IsTrue(code.Descend)
        Dim user As RuleDecision = WalkHidden(rules, appData, roaming.Concat({"C:\Users\me\AppData\Roaming\Code", "C:\Users\me\AppData\Roaming\Code\User"}).ToArray())
        Assert.IsTrue(user.Included)
        Assert.AreEqual(ChildMode.IncludeAll, user.Children.Mode)
        Assert.IsFalse(WalkHidden(rules, appData, roaming.Concat({"C:\Users\me\AppData\Roaming\Other"}).ToArray()).Included)
        Assert.IsFalse(WalkHidden(rules, appData, roaming.Concat({"C:\Users\me\AppData\Roaming\Code", "C:\Users\me\AppData\Roaming\Code\Cache"}).ToArray()).Included)

        ' ルールのない隠しのフォルダも、経路なら入る
        Dim hid As RuleDecision = WalkHidden(rules, {"D:\hid"}, "D:\", "D:\hid")
        Assert.IsTrue(hid.Included)
        Assert.IsTrue(hid.Descend)
        Assert.IsFalse(WalkHidden(rules, {"D:\hid"}, "D:\", "D:\hid", "D:\hid\x").Included)
        Assert.IsTrue(WalkHidden(rules, {"D:\hid"}, "D:\", "D:\hid", "D:\hid\keep").Included)

        ' UNC（\\?\UNC\ の形でも同じ）
        Assert.IsTrue(Walk(rules, "\\nas\share", "\\nas\share\old").Descend)
        Assert.IsTrue(Walk(rules, "\\nas\share", "\\?\UNC\nas\share\old", "\\?\UNC\nas\share\old\keep").Included)
        Assert.IsFalse(Walk(rules, "\\nas\share", "\\nas\share\old", "\\nas\share\old\y").Included)
        Assert.IsTrue(rules.Evaluate(ChildPolicy.ExcludeAll, "\\nas\share", "share", False).Included)
        Assert.IsFalse(rules.Evaluate(ChildPolicy.ExcludeAll, "\\nas", "nas", False).Included, "\\server はフォルダではないので経路にしない")
        Assert.IsFalse(rules.Evaluate(ChildPolicy.ExcludeAll, Nothing, "Windows", False).Included)
    End Sub

    ''' <summary>例外が入れ子になっていても、階層制限の途中に経路があっても、経路と例外だけが入る。展開できない例外は経路を作らない。</summary>
    <TestMethod>
    Public Sub NestedExceptionsAndPathInsideDepthLimit()
        Dim nested As RuleSet = Compile(
            New ExclusionRule(ExclusionKind.Exclude, "C:\a"),
            New ExclusionRule(ExclusionKind.Exception, "C:\a\b"),
            New ExclusionRule(ExclusionKind.Exclude, "C:\a\b\c"),
            New ExclusionRule(ExclusionKind.Exception, "C:\a\b\c\d"))
        Assert.IsTrue(Walk(nested, "C:\", "C:\a", "C:\a\b", "C:\a\b\y").Included)
        Dim c As RuleDecision = Walk(nested, "C:\", "C:\a", "C:\a\b", "C:\a\b\c")
        Assert.IsTrue(c.Included)
        Assert.IsTrue(c.Descend)
        Assert.IsFalse(Walk(nested, "C:\", "C:\a", "C:\a\b", "C:\a\b\c", "C:\a\b\c\x").Included)
        Assert.IsTrue(Walk(nested, "C:\", "C:\a", "C:\a\b", "C:\a\b\c", "C:\a\b\c\d", "C:\a\b\c\d\x").Included)

        ' 階層制限が残っている所は、経路でもふつうに含める（ほかの子も入る）。制限を超えた所から経路だけになる
        Dim limited As RuleSet = Compile(
            New ExclusionRule(ExclusionKind.DepthLimit, "D:\lim", 2),
            New ExclusionRule(ExclusionKind.Exception, "D:\lim\a\b\c\d"))
        Dim a As RuleDecision = Walk(limited, "D:\", "D:\lim", "D:\lim\a")
        Assert.AreEqual(ChildPolicy.Limited(1), a.Children)
        Assert.IsTrue(Walk(limited, "D:\", "D:\lim", "D:\lim\a", "D:\lim\a\other").Included)
        Assert.IsTrue(Walk(limited, "D:\", "D:\lim", "D:\lim\a", "D:\lim\a\b", "D:\lim\a\b\c").Descend)
        Assert.IsFalse(Walk(limited, "D:\", "D:\lim", "D:\lim\a", "D:\lim\a\b", "D:\lim\a\b\x").Included)
        Assert.IsTrue(Walk(limited, "D:\", "D:\lim", "D:\lim\a", "D:\lim\a\b", "D:\lim\a\b\c", "D:\lim\a\b\c\d").Included)

        Dim unexpandable As RuleSet = Compile(
            New ExclusionRule(ExclusionKind.Exclude, "D:\x"),
            New ExclusionRule(ExclusionKind.Exception, "%RELATIVE%\keep"))
        Assert.AreEqual(1, unexpandable.Warnings.Count)
        Assert.IsFalse(unexpandable.Evaluate(ChildPolicy.ExcludeAll, "relative", "relative", False).Included)
    End Sub

    <TestMethod>
    Public Sub WildcardAndNameMatchFiles()
        Dim rules As RuleSet = Compile(
            New ExclusionRule(ExclusionKind.Exclude, "~$*"),
            New ExclusionRule(ExclusionKind.Exclude, "Thumbs.db"))
        Assert.IsFalse(Walk(rules, "D:\docs", "D:\docs\~$report.docx").Included)
        Assert.IsFalse(Walk(rules, "D:\docs", "D:\docs\thumbs.DB").Included)
        Assert.IsTrue(Walk(rules, "D:\docs", "D:\docs\report.docx").Included)
    End Sub

    ''' <summary>
    ''' 隠し・システムの項目は、パスか名前で指定したルールがなければ索引せず、配下にも降りない（02 §2.3）。
    ''' AppData・ProgramData（隠しフォルダ）は推奨プリセットの階層制限の範囲で、.git は名前の「中身を除外」でフォルダ自体が索引される。
    ''' </summary>
    <TestMethod>
    Public Sub HiddenItemsNeedPathOrNameRule()
        Dim rules As RuleSet = Compile(
            New ExclusionRule(ExclusionKind.DepthLimit, "%USERPROFILE%\AppData", 2),
            New ExclusionRule(ExclusionKind.DepthLimit, "C:\ProgramData", 1),
            New ExclusionRule(ExclusionKind.ExcludeContents, ".git"),
            New ExclusionRule(ExclusionKind.DepthLimit, ".c*", 1))
        Dim appData As String() = {"C:\Users\me\AppData"}
        Dim profile As String() = {"C:\", "C:\Users", "C:\Users\me", "C:\Users\me\AppData"}
        Dim decision As RuleDecision = WalkHidden(rules, appData, profile)
        Assert.IsTrue(decision.Included)
        Assert.AreEqual(ChildPolicy.Limited(2), decision.Children)
        Assert.IsTrue(WalkHidden(rules, appData, profile.Concat({"C:\Users\me\AppData\Roaming", "C:\Users\me\AppData\Roaming\Code"}).ToArray()).Included)
        Assert.IsFalse(WalkHidden(rules, appData, profile.Concat({"C:\Users\me\AppData\Roaming", "C:\Users\me\AppData\Roaming\Code", "C:\Users\me\AppData\Roaming\Code\User"}).ToArray()).Included)
        ' 範囲の中でも、ルールのない隠しの項目は索引しない
        Assert.IsFalse(WalkHidden(rules, {"C:\Users\me\AppData", "C:\Users\me\AppData\Local\secret"}, profile.Concat({"C:\Users\me\AppData\Local", "C:\Users\me\AppData\Local\secret"}).ToArray()).Included)

        Dim programData As String() = {"C:\ProgramData"}
        Assert.IsTrue(WalkHidden(rules, programData, "C:\", "C:\ProgramData", "C:\ProgramData\App").Included)
        Assert.IsFalse(WalkHidden(rules, programData, "C:\", "C:\ProgramData", "C:\ProgramData\App", "C:\ProgramData\App\x").Included)

        Dim git As RuleDecision = WalkHidden(rules, {"D:\src\.git"}, "D:\src", "D:\src\.git")
        Assert.IsTrue(git.Included)
        Assert.AreEqual(ChildMode.ExcludeAll, git.Children.Mode)

        ' ルールのない隠しの項目は、配下（隠しでなくても）も索引しない
        Assert.IsFalse(WalkHidden(rules, {"D:\src\secret"}, "D:\src", "D:\src\secret").Included)
        Assert.IsFalse(WalkHidden(rules, {"D:\src\secret"}, "D:\src", "D:\src\secret", "D:\src\secret\a.md").Included)
        Assert.IsTrue(Walk(rules, "D:\src", "D:\src\secret", "D:\src\secret\a.md").Included, "隠しでなければ索引する")
        Assert.IsFalse(WalkHidden(rules, {"D:\src\desktop.ini"}, "D:\src", "D:\src\desktop.ini").Included, "隠しのファイルも同じ")

        ' ワイルドカードのルールでは含め直さない
        Assert.IsFalse(WalkHidden(rules, {"D:\src\.cache"}, "D:\src", "D:\src\.cache").Included)
        Assert.IsTrue(Walk(rules, "D:\src", "D:\src\.cache").Included)
    End Sub

    ''' <summary>隠しの項目に当てはまるパス・名前のルールは、種類ごとに隠しでない項目と同じに効く（例外・完全除外・中身を除外、名前の大文字小文字、ファイル）。</summary>
    <TestMethod>
    Public Sub HiddenItemsFollowTheirRules()
        Dim rules As RuleSet = Compile(
            New ExclusionRule(ExclusionKind.Exception, "C:\hide\keep"),
            New ExclusionRule(ExclusionKind.ExcludeContents, ".git"),
            New ExclusionRule(ExclusionKind.Exclude, "D:\x\.git"),
            New ExclusionRule(ExclusionKind.ExcludeContents, "D:\y\.cache"))
        Dim keep As RuleDecision = WalkHidden(rules, {"C:\hide\keep"}, "C:\", "C:\hide", "C:\hide\keep")
        Assert.IsTrue(keep.Included)
        Assert.AreEqual(ChildMode.IncludeAll, keep.Children.Mode)
        Assert.IsFalse(WalkHidden(rules, {"D:\x\.git"}, "D:\x", "D:\x\.git").Included, "パスの完全除外が、名前の中身を除外より優先する")
        Dim cache As RuleDecision = WalkHidden(rules, {"D:\y\.cache"}, "D:\y", "D:\y\.cache")
        Assert.IsTrue(cache.Included)
        Assert.AreEqual(ChildMode.ExcludeAll, cache.Children.Mode)
        Assert.IsTrue(WalkHidden(rules, {"D:\z\.GIT"}, "D:\z", "D:\z\.GIT").Included, "名前は大文字小文字を区別しない")
        ' サブモジュールの .git はファイル（隠し）。名前のルールがあれば索引する
        Assert.IsTrue(WalkHidden(rules, {"D:\sub\.git"}, "D:\sub", "D:\sub\.git").Included)
    End Sub

    ''' <summary>隠しの項目にルールがあっても、隠しでない場合より広くは含めない（ほかのルールが勝てばそちらに従う）。</summary>
    <TestMethod>
    Public Sub HiddenNeverIncludesMoreThanVisible()
        Dim rules As RuleSet = Compile(
            New ExclusionRule(ExclusionKind.ExcludeContents, ".git"),
            New ExclusionRule(ExclusionKind.Exclude, ".g*"),
            New ExclusionRule(ExclusionKind.Exclude, "D:\data"),
            New ExclusionRule(ExclusionKind.DepthLimit, "D:\data\.vs", Nothing))
        Assert.IsFalse(WalkHidden(rules, {"D:\src\.git"}, "D:\src", "D:\src\.git").Included)
        Assert.IsFalse(Walk(rules, "D:\src", "D:\src\.git").Included)
        Assert.IsFalse(WalkHidden(rules, {"D:\data\.vs"}, "D:\", "D:\data", "D:\data\.vs").Included, "除外された範囲の中では、例外でなければ含め直さない")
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
