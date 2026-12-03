Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class RulePresetsTests

    Private Const PresetCount As Integer = 40

    ''' <summary>環境変数の展開（このマシンの値に頼らない）。</summary>
    Private Shared Function Expand(text As String) As String
        Return text.Replace("%SystemRoot%", "C:\Windows").Replace("%SystemDrive%", "C:").
            Replace("%ProgramFiles%", "C:\Program Files").Replace("%ProgramFiles(x86)%", "C:\Program Files (x86)").Replace("%ProgramData%", "C:\ProgramData").
            Replace("%USERPROFILE%", "C:\Users\me").Replace("%LOCALAPPDATA%", "C:\Users\me\AppData\Local")
    End Function

    Private Shared Function CompilePresets(settings As IndexingSettings) As RuleSet
        Return RuleSet.Compile(RulePresets.EffectiveRules(settings), AddressOf Expand)
    End Function

    ''' <summary>上から順に判定して、最後の項目の結果を返す。hiddenPaths に挙げた項目は隠し・システムとして判定する。</summary>
    Private Shared Function Walk(rules As RuleSet, hiddenPaths As String(), ParamArray paths As String()) As RuleDecision
        Dim policy As ChildPolicy = ChildPolicy.IncludeAll
        Dim decision As RuleDecision = Nothing
        For Each path As String In paths
            decision = rules.Evaluate(policy, path, IO.Path.GetFileName(path.TrimEnd("\"c)), hiddenPaths.Contains(path))
            policy = decision.Children
        Next
        Return decision
    End Function

    ''' <summary>02 §2.3 の表のとおりのカテゴリと項目で、どれも使えるルール。ID は重複しない。</summary>
    <TestMethod>
    Public Sub PresetsMatchSpec()
        CollectionAssert.AreEqual({"windows", "apps", "profile", "dev", "temp"}, RulePresets.Categories.Select(Function(category) category.Id).ToArray())
        CollectionAssert.AreEqual({10, 3, 5, 17, 5}, RulePresets.Categories.Select(Function(category) category.Rules.Count).ToArray())
        Dim ids As New HashSet(Of String)()
        For Each category As PresetCategory In RulePresets.Categories
            Assert.IsFalse(String.IsNullOrWhiteSpace(category.Title))
            For Each preset As PresetRule In category.Rules
                Assert.IsTrue(preset.Id.StartsWith(category.Id & ".", StringComparison.Ordinal), preset.Id)
                Assert.IsTrue(ids.Add(preset.Id), "ID の重複: " & preset.Id)
                Assert.IsTrue(preset.ToRule().IsValid, preset.Target)
            Next
        Next
        Assert.AreEqual(PresetCount, ids.Count)
        Assert.AreEqual(0, CompilePresets(New IndexingSettings()).Warnings.Count)
        ' ルールは呼ぶたびに新しいものを返す（書き換えてもプリセットは変わらない）
        Dim first As PresetRule = RulePresets.Categories(0).Rules(0)
        Assert.AreNotSame(first.ToRule(), first.ToRule())
    End Sub

    ''' <summary>全項目の ID・種類・対象・深さを、02 §2.3 の表（C:\ のパスは環境変数に置き換えたもの）と突き合わせる。</summary>
    <TestMethod>
    Public Sub EveryPresetMatchesTable()
        Dim expected As String() = {
            "windows.system-root|Exclude|%SystemRoot%|",
            "windows.recycle-bin|Exclude|$Recycle.Bin|",
            "windows.system-volume-information|Exclude|System Volume Information|",
            "windows.recovery|Exclude|%SystemDrive%\Recovery|",
            "windows.perflogs|Exclude|%SystemDrive%\PerfLogs|",
            "windows.winreagent|Exclude|%SystemDrive%\$WinREAgent|",
            "windows.config-msi|Exclude|%SystemDrive%\Config.Msi|",
            "windows.pagefile|Exclude|pagefile.sys|",
            "windows.hiberfil|Exclude|hiberfil.sys|",
            "windows.swapfile|Exclude|swapfile.sys|",
            "apps.program-files|DepthLimit|%ProgramFiles%|1",
            "apps.program-files-x86|DepthLimit|%ProgramFiles(x86)%|1",
            "apps.programdata|DepthLimit|%ProgramData%|1",
            "profile.appdata|DepthLimit|%USERPROFILE%\AppData|2",
            "profile.temp|Exclude|%LOCALAPPDATA%\Temp|",
            "profile.nuget|ExcludeContents|%USERPROFILE%\.nuget|",
            "profile.vscode-extensions|ExcludeContents|%USERPROFILE%\.vscode\extensions|",
            "profile.cache|ExcludeContents|%USERPROFILE%\.cache|",
            "dev.node-modules|ExcludeContents|node_modules|",
            "dev.git|ExcludeContents|.git|",
            "dev.svn|ExcludeContents|.svn|",
            "dev.hg|ExcludeContents|.hg|",
            "dev.vs|ExcludeContents|.vs|",
            "dev.bin|ExcludeContents|bin|",
            "dev.obj|ExcludeContents|obj|",
            "dev.packages|ExcludeContents|packages|",
            "dev.pycache|ExcludeContents|__pycache__|",
            "dev.dot-venv|ExcludeContents|.venv|",
            "dev.venv|ExcludeContents|venv|",
            "dev.tox|ExcludeContents|.tox|",
            "dev.mypy-cache|ExcludeContents|.mypy_cache|",
            "dev.pytest-cache|ExcludeContents|.pytest_cache|",
            "dev.target|ExcludeContents|target|",
            "dev.gradle|ExcludeContents|.gradle|",
            "dev.idea|ExcludeContents|.idea|",
            "temp.office-owner|Exclude|~$*|",
            "temp.tmp|Exclude|*.tmp|",
            "temp.thumbs-db|Exclude|Thumbs.db|",
            "temp.desktop-ini|Exclude|desktop.ini|",
            "temp.ds-store|Exclude|.DS_Store|"}
        Dim actual As New List(Of String)()
        For Each category As PresetCategory In RulePresets.Categories
            For Each preset As PresetRule In category.Rules
                Dim depth As String = If(preset.Depth.HasValue, preset.Depth.Value.ToString(Globalization.CultureInfo.InvariantCulture), "")
                actual.Add(String.Join("|", preset.Id, preset.Kind.ToString(), preset.Target, depth))
            Next
        Next
        CollectionAssert.AreEqual(expected, actual)
    End Sub

    ''' <summary>このマシンの環境変数でも、すべてのプリセットを展開できる（64bit の Windows には %ProgramFiles(x86)% もある）。</summary>
    <TestMethod>
    Public Sub ExpandsWithRealEnvironment()
        Dim rules As RuleSet = RuleSet.Compile(RulePresets.EffectiveRules(New IndexingSettings()))
        Assert.AreEqual(0, rules.Warnings.Count, String.Join(Environment.NewLine, rules.Warnings))
    End Sub

    <TestMethod>
    Public Sub AllEnabledByDefaultAndUserRulesFollow()
        Dim settings As New IndexingSettings()
        Assert.AreEqual(PresetCount, RulePresets.EnabledRules(settings).Count)
        settings.Rules.Add(New ExclusionRule(ExclusionKind.Exclude, "D:\big"))
        Dim effective As List(Of ExclusionRule) = RulePresets.EffectiveRules(settings)
        Assert.AreEqual(PresetCount + 1, effective.Count)
        Assert.AreEqual("D:\big", effective.Last().Target)
    End Sub

    ''' <summary>カテゴリ単位・項目単位で ON／OFF でき、「推奨設定に戻す」ですべて ON に戻る（02 §2.3）。</summary>
    <TestMethod>
    Public Sub TogglesCategoriesAndItems()
        Dim settings As New IndexingSettings()
        settings.SetPresetCategoryEnabled("dev", False)
        Assert.IsFalse(settings.IsPresetCategoryEnabled("dev"))
        Assert.IsFalse(RulePresets.EnabledRules(settings).Any(Function(rule) rule.Target = "node_modules"))
        Assert.AreEqual(PresetCount - 17, RulePresets.EnabledRules(settings).Count)

        settings.SetPresetEnabled("temp.tmp", False)
        settings.SetPresetEnabled("dev.bin", False)
        settings.SetPresetEnabled("dev.bin", False)
        Assert.AreEqual(2, settings.DisabledPresets.Count, "同じ ID を 2 回 OFF にしても 1 つ")
        Assert.IsFalse(RulePresets.EnabledRules(settings).Any(Function(rule) rule.Target = "*.tmp"))

        ' カテゴリを ON に戻しても、項目ごとの OFF は残る
        settings.SetPresetCategoryEnabled("dev", True)
        Dim enabled As List(Of ExclusionRule) = RulePresets.EnabledRules(settings)
        Assert.IsTrue(enabled.Any(Function(rule) rule.Target = "node_modules"))
        Assert.IsFalse(enabled.Any(Function(rule) rule.Target = "bin"))
        Assert.AreEqual(PresetCount - 2, enabled.Count)

        settings.SetPresetEnabled("temp.tmp", True)
        Assert.AreEqual(PresetCount - 1, RulePresets.EnabledRules(settings).Count)
        settings.Rules.Add(New ExclusionRule(ExclusionKind.Exclude, "D:\big"))
        settings.ResetPresets()
        Assert.AreEqual(PresetCount, RulePresets.EnabledRules(settings).Count)
        Assert.AreEqual(1, settings.Rules.Count, "利用者のルールは残る")
        Assert.ThrowsExactly(Of ArgumentException)(Sub() settings.SetPresetEnabled(" ", False))
        ' ID の前後の空白は取る。リストが Nothing でも使える
        settings.SetPresetEnabled(" dev.obj ", False)
        Assert.IsFalse(settings.IsPresetEnabled("dev.obj"))
        settings.DisabledPresets = Nothing
        settings.DisabledPresetCategories = Nothing
        Assert.IsTrue(settings.IsPresetEnabled("dev.obj"))
        Assert.AreEqual(PresetCount, RulePresets.EnabledRules(settings).Count)
        settings.SetPresetCategoryEnabled("temp", False)
        Assert.IsFalse(settings.IsPresetCategoryEnabled("temp"))
    End Sub

    ''' <summary>
    ''' 設定には OFF にした ID だけを保存する。アプリの更新で足された項目（設定にない ID）は ON になり、知らない ID は残す。
    ''' OFF にしたカテゴリに足された項目は OFF のまま。
    ''' </summary>
    <TestMethod>
    Public Sub OnlyDisabledIdsAreSaved()
        Dim settings As AppSettings = SettingsSerializer.Deserialize(
            "{ ""Indexing"": { ""DisabledPresetCategories"": [ ""temp"", null, "" temp "" ], ""DisabledPresets"": [ ""dev.bin"", ""future.item"", """", ""dev.bin"" ] } }")
        CollectionAssert.AreEqual({"temp"}, settings.Indexing.DisabledPresetCategories)
        CollectionAssert.AreEqual({"dev.bin", "future.item"}, settings.Indexing.DisabledPresets)
        Assert.AreEqual(PresetCount - 5 - 1, RulePresets.EnabledRules(settings.Indexing).Count)
        Dim written As String = SettingsSerializer.Serialize(settings)
        StringAssert.Contains(written, "future.item")
        Dim defaults As String = SettingsSerializer.Serialize(New AppSettings())
        StringAssert.DoesNotMatch(defaults, New Text.RegularExpressions.Regex("node_modules"), "プリセットの中身は設定に書かない")
        Dim nulls As AppSettings = SettingsSerializer.Deserialize("{ ""Indexing"": { ""DisabledPresetCategories"": null, ""DisabledPresets"": null } }")
        Assert.AreEqual(PresetCount, RulePresets.EnabledRules(nulls.Indexing).Count)
    End Sub

    ''' <summary>推奨プリセットで、02 §2.3 の例のとおりに索引の範囲が決まる（隠しの AppData・ProgramData・.git を含む）。</summary>
    <TestMethod>
    Public Sub PresetsProduceSpecExamples()
        Dim rules As RuleSet = CompilePresets(New IndexingSettings())
        Dim none As String() = New String() {}
        Assert.IsFalse(Walk(rules, none, "C:\", "C:\Windows").Included)
        Assert.IsFalse(Walk(rules, {"C:\$Recycle.Bin"}, "C:\", "C:\$Recycle.Bin").Included)
        Assert.IsFalse(Walk(rules, none, "C:\", "C:\Recovery").Included)
        Assert.IsFalse(Walk(rules, {"C:\pagefile.sys"}, "C:\", "C:\pagefile.sys").Included)

        ' Program Files は各アプリのフォルダまで
        Assert.IsTrue(Walk(rules, none, "C:\", "C:\Program Files", "C:\Program Files\App").Included)
        Assert.IsFalse(Walk(rules, none, "C:\", "C:\Program Files", "C:\Program Files\App", "C:\Program Files\App\x.dll").Included)
        Assert.IsTrue(Walk(rules, {"C:\ProgramData"}, "C:\", "C:\ProgramData", "C:\ProgramData\App").Included)
        Assert.IsFalse(Walk(rules, {"C:\ProgramData"}, "C:\", "C:\ProgramData", "C:\ProgramData\App", "C:\ProgramData\App\x").Included)

        ' AppData（隠し）は Roaming\Code まで。Local\Temp は除く
        Dim appData As String() = {"C:\Users\me\AppData"}
        Dim profile As String() = {"C:\", "C:\Users", "C:\Users\me", "C:\Users\me\AppData"}
        Assert.IsTrue(Walk(rules, appData, profile.Concat({"C:\Users\me\AppData\Roaming", "C:\Users\me\AppData\Roaming\Code"}).ToArray()).Included)
        Assert.IsFalse(Walk(rules, appData, profile.Concat({"C:\Users\me\AppData\Roaming", "C:\Users\me\AppData\Roaming\Code", "C:\Users\me\AppData\Roaming\Code\User"}).ToArray()).Included)
        Assert.IsFalse(Walk(rules, appData, profile.Concat({"C:\Users\me\AppData\Local", "C:\Users\me\AppData\Local\Temp"}).ToArray()).Included)
        Dim nuget As RuleDecision = Walk(rules, none, "C:\", "C:\Users", "C:\Users\me", "C:\Users\me\.nuget")
        Assert.IsTrue(nuget.Included)
        Assert.IsFalse(nuget.Descend)

        ' 開発のフォルダは、フォルダ自体だけ（隠しの .git も）
        Dim modules As RuleDecision = Walk(rules, none, "D:\src", "D:\src\app", "D:\src\app\node_modules")
        Assert.IsTrue(modules.Included)
        Assert.IsFalse(modules.Descend)
        Dim git As RuleDecision = Walk(rules, {"D:\src\app\.git"}, "D:\src", "D:\src\app", "D:\src\app\.git")
        Assert.IsTrue(git.Included)
        Assert.IsFalse(git.Descend)

        ' 一時ファイル・OS メタデータ
        Assert.IsFalse(Walk(rules, none, "D:\docs", "D:\docs\~$report.docx").Included)
        Assert.IsFalse(Walk(rules, none, "D:\docs", "D:\docs\a.TMP").Included)
        Assert.IsFalse(Walk(rules, none, "D:\docs", "D:\docs\Thumbs.db").Included)
        Assert.IsTrue(Walk(rules, none, "D:\docs", "D:\docs\report.md").Included)

        ' カテゴリを OFF にすれば効かない
        Dim settings As New IndexingSettings()
        settings.SetPresetCategoryEnabled("windows", False)
        Assert.IsTrue(Walk(CompilePresets(settings), none, "C:\", "C:\Windows").Included)
    End Sub

End Class
