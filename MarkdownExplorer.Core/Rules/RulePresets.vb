Imports System.Collections.ObjectModel
Imports MarkdownExplorer.Core.Settings

Namespace Rules

    ''' <summary>推奨プリセットの 1 項目（02 §2.3、M1-33）。</summary>
    Public NotInheritable Class PresetRule

        Friend Sub New(id As String, kind As ExclusionKind, target As String, depth As Integer?)
            Me.Id = id
            Me.Kind = kind
            Me.Target = target
            Me.Depth = depth
        End Sub

        ''' <summary>変わらない ID（「カテゴリ.項目」）。OFF にしたことを設定に保存するときに使う。対象の書き方を変えても、ID は変えない。</summary>
        Public ReadOnly Property Id As String

        Public ReadOnly Property Kind As ExclusionKind

        ''' <summary>対象（<see cref="ExclusionRule.Target"/> と同じ書き方）。</summary>
        Public ReadOnly Property Target As String

        ''' <summary>階層制限の深さ。</summary>
        Public ReadOnly Property Depth As Integer?

        ''' <summary>判定に使うルールを作る（<see cref="ExclusionRule"/> は書き換えられるので、呼ぶたびに新しいものを返す）。</summary>
        Public Function ToRule() As ExclusionRule
            Return New ExclusionRule(Kind, Target, Depth)
        End Function

    End Class

    ''' <summary>推奨プリセットのカテゴリ（02 §2.3）。</summary>
    Public NotInheritable Class PresetCategory

        Friend Sub New(id As String, title As String, rules As IList(Of PresetRule))
            Me.Id = id
            Me.Title = title
            Me.Rules = New ReadOnlyCollection(Of PresetRule)(rules)
        End Sub

        ''' <summary>変わらない ID。OFF にしたことを設定に保存するときに使う。</summary>
        Public ReadOnly Property Id As String

        ''' <summary>表示名（設定画面の索引ページ。M1-101）。</summary>
        Public ReadOnly Property Title As String

        Public ReadOnly Property Rules As IReadOnlyList(Of PresetRule)

    End Class

    ''' <summary>
    ''' 推奨プリセット（02 §2.3、M1-33）。カテゴリ単位・項目単位で ON／OFF でき、既定はすべて ON。
    ''' 設定には OFF にしたカテゴリ・項目の ID だけを保存する（<see cref="IndexingSettings"/>）。アプリの更新で足した項目は ON になり、
    ''' 利用者が変えた ON／OFF は残る（OFF にしたカテゴリに足した項目は OFF のまま）。
    '''
    ''' - 02 の表で C:\ と書いたパスは、ドライブ文字に頼らないよう環境変数で書く（%SystemDrive%・%ProgramFiles%・%ProgramData%）。
    ''' - 「各ドライブ直下」のもの（$Recycle.Bin・System Volume Information・pagefile.sys など）は名前で書く（ドライブ直下にしかないため）。
    ''' </summary>
    Public NotInheritable Class RulePresets

        Private Sub New()
        End Sub

        ''' <summary>カテゴリの一覧（02 §2.3 の表の順）。</summary>
        Public Shared ReadOnly Property Categories As IReadOnlyList(Of PresetCategory) = CreateCategories()

        ''' <summary>有効なプリセットのルール（OFF にしたカテゴリ・項目を除く）。</summary>
        Public Shared Function EnabledRules(settings As IndexingSettings) As List(Of ExclusionRule)
            If settings Is Nothing Then Throw New ArgumentNullException(NameOf(settings))
            Dim rules As New List(Of ExclusionRule)()
            For Each category As PresetCategory In Categories
                If Not settings.IsPresetCategoryEnabled(category.Id) Then Continue For
                For Each preset As PresetRule In category.Rules
                    If settings.IsPresetEnabled(preset.Id) Then rules.Add(preset.ToRule())
                Next
            Next
            Return rules
        End Function

        ''' <summary>判定に使うすべてのルール（有効なプリセットと、利用者のルール）。<see cref="RuleSet.Compile"/> に渡す。</summary>
        Public Shared Function EffectiveRules(settings As IndexingSettings) As List(Of ExclusionRule)
            Dim rules As List(Of ExclusionRule) = EnabledRules(settings)
            If settings.Rules IsNot Nothing Then rules.AddRange(settings.Rules)
            Return rules
        End Function

        Private Shared Function CreateCategories() As IReadOnlyList(Of PresetCategory)
            Dim windows As New List(Of PresetRule) From {
                New PresetRule("windows.system-root", ExclusionKind.Exclude, "%SystemRoot%", Nothing),
                New PresetRule("windows.recycle-bin", ExclusionKind.Exclude, "$Recycle.Bin", Nothing),
                New PresetRule("windows.system-volume-information", ExclusionKind.Exclude, "System Volume Information", Nothing),
                New PresetRule("windows.recovery", ExclusionKind.Exclude, "%SystemDrive%\Recovery", Nothing),
                New PresetRule("windows.perflogs", ExclusionKind.Exclude, "%SystemDrive%\PerfLogs", Nothing),
                New PresetRule("windows.winreagent", ExclusionKind.Exclude, "%SystemDrive%\$WinREAgent", Nothing),
                New PresetRule("windows.config-msi", ExclusionKind.Exclude, "%SystemDrive%\Config.Msi", Nothing),
                New PresetRule("windows.pagefile", ExclusionKind.Exclude, "pagefile.sys", Nothing),
                New PresetRule("windows.hiberfil", ExclusionKind.Exclude, "hiberfil.sys", Nothing),
                New PresetRule("windows.swapfile", ExclusionKind.Exclude, "swapfile.sys", Nothing)}
            Dim applications As New List(Of PresetRule) From {
                New PresetRule("apps.program-files", ExclusionKind.DepthLimit, "%ProgramFiles%", 1),
                New PresetRule("apps.program-files-x86", ExclusionKind.DepthLimit, "%ProgramFiles(x86)%", 1),
                New PresetRule("apps.programdata", ExclusionKind.DepthLimit, "%ProgramData%", 1)}
            Dim profile As New List(Of PresetRule) From {
                New PresetRule("profile.appdata", ExclusionKind.DepthLimit, "%USERPROFILE%\AppData", 2),
                New PresetRule("profile.temp", ExclusionKind.Exclude, "%LOCALAPPDATA%\Temp", Nothing),
                New PresetRule("profile.nuget", ExclusionKind.ExcludeContents, "%USERPROFILE%\.nuget", Nothing),
                New PresetRule("profile.vscode-extensions", ExclusionKind.ExcludeContents, "%USERPROFILE%\.vscode\extensions", Nothing),
                New PresetRule("profile.cache", ExclusionKind.ExcludeContents, "%USERPROFILE%\.cache", Nothing)}
            Dim development As New List(Of PresetRule)()
            Dim developmentNames As String(,) = {
                {"node-modules", "node_modules"}, {"git", ".git"}, {"svn", ".svn"}, {"hg", ".hg"}, {"vs", ".vs"}, {"bin", "bin"}, {"obj", "obj"},
                {"packages", "packages"}, {"pycache", "__pycache__"}, {"dot-venv", ".venv"}, {"venv", "venv"}, {"tox", ".tox"},
                {"mypy-cache", ".mypy_cache"}, {"pytest-cache", ".pytest_cache"}, {"target", "target"}, {"gradle", ".gradle"}, {"idea", ".idea"}}
            For row As Integer = 0 To developmentNames.GetLength(0) - 1
                development.Add(New PresetRule("dev." & developmentNames(row, 0), ExclusionKind.ExcludeContents, developmentNames(row, 1), Nothing))
            Next
            Dim temporary As New List(Of PresetRule) From {
                New PresetRule("temp.office-owner", ExclusionKind.Exclude, "~$*", Nothing),
                New PresetRule("temp.tmp", ExclusionKind.Exclude, "*.tmp", Nothing),
                New PresetRule("temp.thumbs-db", ExclusionKind.Exclude, "Thumbs.db", Nothing),
                New PresetRule("temp.desktop-ini", ExclusionKind.Exclude, "desktop.ini", Nothing),
                New PresetRule("temp.ds-store", ExclusionKind.Exclude, ".DS_Store", Nothing)}
            Return New ReadOnlyCollection(Of PresetCategory)(New List(Of PresetCategory) From {
                New PresetCategory("windows", "Windows システム", windows),
                New PresetCategory("apps", "アプリケーション", applications),
                New PresetCategory("profile", "ユーザープロファイル", profile),
                New PresetCategory("dev", "開発", development),
                New PresetCategory("temp", "一時ファイル・OS メタデータ", temporary)})
        End Function

    End Class

End Namespace
