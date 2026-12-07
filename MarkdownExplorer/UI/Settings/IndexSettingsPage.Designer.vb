<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class IndexSettingsPage
    Inherits System.Windows.Forms.UserControl

    'UserControl はコンポーネント一覧をクリーンアップするために dispose をオーバーライドします。
    <System.Diagnostics.DebuggerNonUserCode()>
    Protected Overrides Sub Dispose(ByVal disposing As Boolean)
        Try
            If disposing AndAlso components IsNot Nothing Then
                components.Dispose()
            End If
        Finally
            MyBase.Dispose(disposing)
        End Try
    End Sub

    'Windows フォーム デザイナーで必要です。
    Private components As System.ComponentModel.IContainer

    'メモ: 以下のプロシージャは Windows フォーム デザイナーで必要です。
    'Windows フォーム デザイナーを使用して変更できます。
    'コード エディターを使って変更しないでください。
    <System.Diagnostics.DebuggerStepThrough()>
    Private Sub InitializeComponent()
        Me.components = New System.ComponentModel.Container()
        Me.RootsLabel = New System.Windows.Forms.Label()
        Me.AddPanel = New System.Windows.Forms.Panel()
        Me.AddPathTextBox = New MarkdownExplorer.CueTextBox()
        Me.BrowseButton = New System.Windows.Forms.Button()
        Me.AddRootButton = New System.Windows.Forms.Button()
        Me.RootList = New System.Windows.Forms.ListView()
        Me.PathColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.KindColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.StatusColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.DepthColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.RescanColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.WatchColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.HiddenColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.RootButtonsPanel = New System.Windows.Forms.Panel()
        Me.RemoveRootButton = New System.Windows.Forms.Button()
        Me.RescanRootButton = New System.Windows.Forms.Button()
        Me.RebuildAllButton = New System.Windows.Forms.Button()
        Me.RebuildFullTextButton = New System.Windows.Forms.Button()
        Me.RootEditorGroup = New System.Windows.Forms.GroupBox()
        Me.DepthCheckBox = New System.Windows.Forms.CheckBox()
        Me.DepthUpDown = New System.Windows.Forms.NumericUpDown()
        Me.DepthUnitLabel = New System.Windows.Forms.Label()
        Me.RescanLabel = New System.Windows.Forms.Label()
        Me.RescanComboBox = New System.Windows.Forms.ComboBox()
        Me.IntervalUpDown = New System.Windows.Forms.NumericUpDown()
        Me.IntervalLabel = New System.Windows.Forms.Label()
        Me.WatchCheckBox = New System.Windows.Forms.CheckBox()
        Me.HiddenCheckBox = New System.Windows.Forms.CheckBox()
        Me.FullTextCheckBox = New System.Windows.Forms.CheckBox()
        Me.StatusTimer = New System.Windows.Forms.Timer(Me.components)
        Me.IndexTabs = New System.Windows.Forms.TabControl()
        Me.RootsTab = New System.Windows.Forms.TabPage()
        Me.RulesTab = New System.Windows.Forms.TabPage()
        Me.StatsTab = New System.Windows.Forms.TabPage()
        Me.StatsLabel = New System.Windows.Forms.Label()
        Me.StatsList = New System.Windows.Forms.ListView()
        Me.StatsRootColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.StatsFoldersColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.StatsFilesColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.StatsLastScanColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.StatsDurationColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.StatsSkippedColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.StatsStateColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.SizesLabel = New System.Windows.Forms.Label()
        Me.StatsButtonsPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.RefreshStatsButton = New System.Windows.Forms.Button()
        Me.StatsNoteLabel = New System.Windows.Forms.Label()
        Me.TopFoldersLabel = New System.Windows.Forms.Label()
        Me.TopFoldersList = New System.Windows.Forms.ListView()
        Me.TopFolderPathColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.TopFolderCountColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.TopFolderChildrenColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.TopFoldersMenu = New System.Windows.Forms.ContextMenuStrip(Me.components)
        Me.ExcludeTopFolderMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.ExcludeContentsTopFolderMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.LimitDepthTopFolderMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.PresetsLabel = New System.Windows.Forms.Label()
        Me.PresetTree = New MarkdownExplorer.CheckTreeView()
        Me.PresetButtonsPanel = New System.Windows.Forms.Panel()
        Me.ResetPresetsButton = New System.Windows.Forms.Button()
        Me.CustomRulesLabel = New System.Windows.Forms.Label()
        Me.RuleList = New System.Windows.Forms.ListView()
        Me.RuleKindColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.RuleTargetColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.RuleDepthColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.RuleEditPanel = New System.Windows.Forms.Panel()
        Me.RuleKindComboBox = New System.Windows.Forms.ComboBox()
        Me.RuleTargetTextBox = New MarkdownExplorer.CueTextBox()
        Me.RuleDepthUpDown = New System.Windows.Forms.NumericUpDown()
        Me.RuleDepthUnlimitedCheckBox = New System.Windows.Forms.CheckBox()
        Me.AddRuleButton = New System.Windows.Forms.Button()
        Me.ReplaceRuleButton = New System.Windows.Forms.Button()
        Me.RemoveRuleButton = New System.Windows.Forms.Button()
        Me.AddPanel.SuspendLayout()
        Me.RootButtonsPanel.SuspendLayout()
        Me.RootEditorGroup.SuspendLayout()
        CType(Me.DepthUpDown, System.ComponentModel.ISupportInitialize).BeginInit()
        CType(Me.IntervalUpDown, System.ComponentModel.ISupportInitialize).BeginInit()
        Me.IndexTabs.SuspendLayout()
        Me.RootsTab.SuspendLayout()
        Me.RulesTab.SuspendLayout()
        Me.StatsTab.SuspendLayout()
        Me.StatsButtonsPanel.SuspendLayout()
        Me.TopFoldersMenu.SuspendLayout()
        Me.PresetButtonsPanel.SuspendLayout()
        Me.RuleEditPanel.SuspendLayout()
        CType(Me.RuleDepthUpDown, System.ComponentModel.ISupportInitialize).BeginInit()
        Me.SuspendLayout()
        '
        'IndexTabs
        '
        Me.IndexTabs.Controls.Add(Me.RootsTab)
        Me.IndexTabs.Controls.Add(Me.RulesTab)
        Me.IndexTabs.Controls.Add(Me.StatsTab)
        Me.IndexTabs.Dock = System.Windows.Forms.DockStyle.Fill
        Me.IndexTabs.Location = New System.Drawing.Point(0, 0)
        Me.IndexTabs.Name = "IndexTabs"
        Me.IndexTabs.SelectedIndex = 0
        Me.IndexTabs.Size = New System.Drawing.Size(600, 420)
        Me.IndexTabs.TabIndex = 0
        '
        'RootsTab
        '
        Me.RootsTab.Controls.Add(Me.RootList)
        Me.RootsTab.Controls.Add(Me.RootButtonsPanel)
        Me.RootsTab.Controls.Add(Me.RootEditorGroup)
        Me.RootsTab.Controls.Add(Me.AddPanel)
        Me.RootsTab.Controls.Add(Me.RootsLabel)
        Me.RootsTab.Location = New System.Drawing.Point(4, 24)
        Me.RootsTab.Name = "RootsTab"
        Me.RootsTab.Padding = New System.Windows.Forms.Padding(3)
        Me.RootsTab.Size = New System.Drawing.Size(592, 392)
        Me.RootsTab.TabIndex = 0
        Me.RootsTab.Text = "ルート"
        Me.RootsTab.UseVisualStyleBackColor = True
        '
        'RootsLabel
        '
        Me.RootsLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.RootsLabel.Location = New System.Drawing.Point(3, 3)
        Me.RootsLabel.Name = "RootsLabel"
        Me.RootsLabel.Size = New System.Drawing.Size(586, 24)
        Me.RootsLabel.TabIndex = 0
        Me.RootsLabel.Text = "ルート（索引するフォルダ・ドライブ。チェックを外すと無効）"
        '
        'AddPanel
        '
        Me.AddPanel.Controls.Add(Me.AddPathTextBox)
        Me.AddPanel.Controls.Add(Me.BrowseButton)
        Me.AddPanel.Controls.Add(Me.AddRootButton)
        Me.AddPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.AddPanel.Location = New System.Drawing.Point(3, 27)
        Me.AddPanel.Name = "AddPanel"
        Me.AddPanel.Size = New System.Drawing.Size(586, 34)
        Me.AddPanel.TabIndex = 1
        '
        'AddPathTextBox
        '
        Me.AddPathTextBox.AccessibleName = "追加するルートのパス"
        Me.AddPathTextBox.Anchor = CType(((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Left) _
            Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.AddPathTextBox.CueBanner = "パスを入力して追加（例: D:\work、\\server\share）"
        Me.AddPathTextBox.Location = New System.Drawing.Point(0, 4)
        Me.AddPathTextBox.Name = "AddPathTextBox"
        Me.AddPathTextBox.Size = New System.Drawing.Size(386, 23)
        Me.AddPathTextBox.TabIndex = 0
        '
        'BrowseButton
        '
        Me.BrowseButton.Anchor = CType((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.BrowseButton.Location = New System.Drawing.Point(392, 2)
        Me.BrowseButton.Name = "BrowseButton"
        Me.BrowseButton.Size = New System.Drawing.Size(92, 27)
        Me.BrowseButton.TabIndex = 1
        Me.BrowseButton.Text = "参照..."
        Me.BrowseButton.UseVisualStyleBackColor = True
        '
        'AddRootButton
        '
        Me.AddRootButton.Anchor = CType((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.AddRootButton.Enabled = False
        Me.AddRootButton.Location = New System.Drawing.Point(490, 2)
        Me.AddRootButton.Name = "AddRootButton"
        Me.AddRootButton.Size = New System.Drawing.Size(92, 27)
        Me.AddRootButton.TabIndex = 2
        Me.AddRootButton.Text = "追加"
        Me.AddRootButton.UseVisualStyleBackColor = True
        '
        'RootList
        '
        Me.RootList.AccessibleName = "ルート"
        Me.RootList.CheckBoxes = True
        Me.RootList.Columns.AddRange(New System.Windows.Forms.ColumnHeader() {Me.PathColumn, Me.KindColumn, Me.StatusColumn, Me.DepthColumn, Me.RescanColumn, Me.WatchColumn, Me.HiddenColumn})
        Me.RootList.Dock = System.Windows.Forms.DockStyle.Fill
        Me.RootList.FullRowSelect = True
        Me.RootList.HideSelection = False
        Me.RootList.Location = New System.Drawing.Point(3, 61)
        Me.RootList.MultiSelect = False
        Me.RootList.Name = "RootList"
        Me.RootList.ShowItemToolTips = True
        Me.RootList.Size = New System.Drawing.Size(586, 132)
        Me.RootList.TabIndex = 2
        Me.RootList.UseCompatibleStateImageBehavior = False
        Me.RootList.View = System.Windows.Forms.View.Details
        '
        'PathColumn
        '
        Me.PathColumn.Text = "パス"
        Me.PathColumn.Width = 170
        '
        'KindColumn
        '
        Me.KindColumn.Text = "種類"
        Me.KindColumn.Width = 70
        '
        'StatusColumn
        '
        Me.StatusColumn.Text = "状態"
        Me.StatusColumn.Width = 124
        '
        'DepthColumn
        '
        Me.DepthColumn.Text = "階層"
        Me.DepthColumn.Width = 50
        '
        'RescanColumn
        '
        Me.RescanColumn.Text = "再スキャン"
        Me.RescanColumn.Width = 76
        '
        'WatchColumn
        '
        Me.WatchColumn.Text = "監視"
        Me.WatchColumn.Width = 40
        '
        'HiddenColumn
        '
        Me.HiddenColumn.Text = "隠し"
        Me.HiddenColumn.Width = 40
        '
        'RootButtonsPanel
        '
        Me.RootButtonsPanel.Controls.Add(Me.RemoveRootButton)
        Me.RootButtonsPanel.Controls.Add(Me.RescanRootButton)
        Me.RootButtonsPanel.Controls.Add(Me.RebuildAllButton)
        Me.RootButtonsPanel.Controls.Add(Me.RebuildFullTextButton)
        Me.RootButtonsPanel.Dock = System.Windows.Forms.DockStyle.Bottom
        Me.RootButtonsPanel.Location = New System.Drawing.Point(3, 193)
        Me.RootButtonsPanel.Name = "RootButtonsPanel"
        Me.RootButtonsPanel.Size = New System.Drawing.Size(586, 36)
        Me.RootButtonsPanel.TabIndex = 3
        '
        'RemoveRootButton
        '
        Me.RemoveRootButton.Enabled = False
        Me.RemoveRootButton.Location = New System.Drawing.Point(0, 4)
        Me.RemoveRootButton.Name = "RemoveRootButton"
        Me.RemoveRootButton.Size = New System.Drawing.Size(140, 27)
        Me.RemoveRootButton.TabIndex = 0
        Me.RemoveRootButton.Text = "選んだルートを外す"
        Me.RemoveRootButton.UseVisualStyleBackColor = True
        '
        'RescanRootButton
        '
        Me.RescanRootButton.Enabled = False
        Me.RescanRootButton.Location = New System.Drawing.Point(146, 4)
        Me.RescanRootButton.Name = "RescanRootButton"
        Me.RescanRootButton.Size = New System.Drawing.Size(170, 27)
        Me.RescanRootButton.TabIndex = 1
        Me.RescanRootButton.Text = "選んだルートを再スキャン"
        Me.RescanRootButton.UseVisualStyleBackColor = True
        '
        'RebuildAllButton
        '
        Me.RebuildAllButton.Anchor = CType((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.RebuildAllButton.Enabled = False
        Me.RebuildAllButton.Location = New System.Drawing.Point(462, 4)
        Me.RebuildAllButton.Name = "RebuildAllButton"
        Me.RebuildAllButton.Size = New System.Drawing.Size(124, 27)
        Me.RebuildAllButton.TabIndex = 3
        Me.RebuildAllButton.Text = "すべて再構築..."
        Me.RebuildAllButton.UseVisualStyleBackColor = True
        '
        'RebuildFullTextButton
        '
        Me.RebuildFullTextButton.Anchor = CType((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.RebuildFullTextButton.Enabled = False
        Me.RebuildFullTextButton.Location = New System.Drawing.Point(322, 4)
        Me.RebuildFullTextButton.Name = "RebuildFullTextButton"
        Me.RebuildFullTextButton.Size = New System.Drawing.Size(134, 27)
        Me.RebuildFullTextButton.TabIndex = 2
        Me.RebuildFullTextButton.Text = "本文索引の再構築..."
        Me.RebuildFullTextButton.UseVisualStyleBackColor = True
        '
        'RootEditorGroup
        '
        Me.RootEditorGroup.Controls.Add(Me.DepthCheckBox)
        Me.RootEditorGroup.Controls.Add(Me.DepthUpDown)
        Me.RootEditorGroup.Controls.Add(Me.DepthUnitLabel)
        Me.RootEditorGroup.Controls.Add(Me.RescanLabel)
        Me.RootEditorGroup.Controls.Add(Me.RescanComboBox)
        Me.RootEditorGroup.Controls.Add(Me.IntervalUpDown)
        Me.RootEditorGroup.Controls.Add(Me.IntervalLabel)
        Me.RootEditorGroup.Controls.Add(Me.WatchCheckBox)
        Me.RootEditorGroup.Controls.Add(Me.HiddenCheckBox)
        Me.RootEditorGroup.Controls.Add(Me.FullTextCheckBox)
        Me.RootEditorGroup.Dock = System.Windows.Forms.DockStyle.Bottom
        Me.RootEditorGroup.Enabled = False
        Me.RootEditorGroup.Location = New System.Drawing.Point(3, 229)
        Me.RootEditorGroup.Name = "RootEditorGroup"
        Me.RootEditorGroup.Size = New System.Drawing.Size(586, 160)
        Me.RootEditorGroup.TabIndex = 4
        Me.RootEditorGroup.TabStop = False
        Me.RootEditorGroup.Text = "選んだルートの設定"
        '
        'DepthCheckBox
        '
        Me.DepthCheckBox.AutoSize = True
        Me.DepthCheckBox.Location = New System.Drawing.Point(14, 26)
        Me.DepthCheckBox.Name = "DepthCheckBox"
        Me.DepthCheckBox.Size = New System.Drawing.Size(110, 19)
        Me.DepthCheckBox.TabIndex = 0
        Me.DepthCheckBox.Text = "階層を制限する"
        Me.DepthCheckBox.UseVisualStyleBackColor = True
        '
        'DepthUpDown
        '
        Me.DepthUpDown.Location = New System.Drawing.Point(150, 24)
        Me.DepthUpDown.Maximum = New Decimal(New Integer() {99, 0, 0, 0})
        Me.DepthUpDown.Minimum = New Decimal(New Integer() {1, 0, 0, 0})
        Me.DepthUpDown.Name = "DepthUpDown"
        Me.DepthUpDown.Size = New System.Drawing.Size(60, 23)
        Me.DepthUpDown.TabIndex = 1
        Me.DepthUpDown.Value = New Decimal(New Integer() {3, 0, 0, 0})
        '
        'DepthUnitLabel
        '
        Me.DepthUnitLabel.AutoSize = True
        Me.DepthUnitLabel.Location = New System.Drawing.Point(216, 27)
        Me.DepthUnitLabel.Name = "DepthUnitLabel"
        Me.DepthUnitLabel.Size = New System.Drawing.Size(55, 15)
        Me.DepthUnitLabel.TabIndex = 2
        Me.DepthUnitLabel.Text = "階層まで"
        '
        'RescanLabel
        '
        Me.RescanLabel.AutoSize = True
        Me.RescanLabel.Location = New System.Drawing.Point(14, 59)
        Me.RescanLabel.Name = "RescanLabel"
        Me.RescanLabel.Size = New System.Drawing.Size(61, 15)
        Me.RescanLabel.TabIndex = 3
        Me.RescanLabel.Text = "再スキャン"
        '
        'RescanComboBox
        '
        Me.RescanComboBox.AccessibleName = "再スキャン"
        Me.RescanComboBox.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList
        Me.RescanComboBox.FormattingEnabled = True
        Me.RescanComboBox.Items.AddRange(New Object() {"起動時に毎回", "一定の時間ごと", "手動のみ"})
        Me.RescanComboBox.Location = New System.Drawing.Point(150, 55)
        Me.RescanComboBox.Name = "RescanComboBox"
        Me.RescanComboBox.Size = New System.Drawing.Size(140, 23)
        Me.RescanComboBox.TabIndex = 4
        '
        'IntervalUpDown
        '
        Me.IntervalUpDown.AccessibleName = "再スキャンの間隔（時間）"
        Me.IntervalUpDown.Location = New System.Drawing.Point(300, 55)
        Me.IntervalUpDown.Maximum = New Decimal(New Integer() {720, 0, 0, 0})
        Me.IntervalUpDown.Minimum = New Decimal(New Integer() {1, 0, 0, 0})
        Me.IntervalUpDown.Name = "IntervalUpDown"
        Me.IntervalUpDown.Size = New System.Drawing.Size(60, 23)
        Me.IntervalUpDown.TabIndex = 5
        Me.IntervalUpDown.Value = New Decimal(New Integer() {24, 0, 0, 0})
        '
        'IntervalLabel
        '
        Me.IntervalLabel.AutoSize = True
        Me.IntervalLabel.Location = New System.Drawing.Point(366, 59)
        Me.IntervalLabel.Name = "IntervalLabel"
        Me.IntervalLabel.Size = New System.Drawing.Size(55, 15)
        Me.IntervalLabel.TabIndex = 6
        Me.IntervalLabel.Text = "時間ごと"
        '
        'WatchCheckBox
        '
        Me.WatchCheckBox.AutoSize = True
        Me.WatchCheckBox.Location = New System.Drawing.Point(14, 92)
        Me.WatchCheckBox.Name = "WatchCheckBox"
        Me.WatchCheckBox.Size = New System.Drawing.Size(200, 19)
        Me.WatchCheckBox.TabIndex = 7
        Me.WatchCheckBox.Text = "変更を監視する（起動中にすぐ反映）"
        Me.WatchCheckBox.UseVisualStyleBackColor = True
        '
        'HiddenCheckBox
        '
        Me.HiddenCheckBox.AutoSize = True
        Me.HiddenCheckBox.Location = New System.Drawing.Point(14, 122)
        Me.HiddenCheckBox.Name = "HiddenCheckBox"
        Me.HiddenCheckBox.Size = New System.Drawing.Size(180, 19)
        Me.HiddenCheckBox.TabIndex = 8
        Me.HiddenCheckBox.Text = "隠し・システムの項目を含める"
        Me.HiddenCheckBox.UseVisualStyleBackColor = True
        '
        'FullTextCheckBox
        '
        Me.FullTextCheckBox.AutoSize = True
        Me.FullTextCheckBox.Location = New System.Drawing.Point(300, 92)
        Me.FullTextCheckBox.Name = "FullTextCheckBox"
        Me.FullTextCheckBox.Size = New System.Drawing.Size(210, 19)
        Me.FullTextCheckBox.TabIndex = 9
        Me.FullTextCheckBox.Text = "Markdown の本文を索引する"
        Me.FullTextCheckBox.UseVisualStyleBackColor = True
        '
        'RulesTab
        '
        Me.RulesTab.Controls.Add(Me.RuleList)
        Me.RulesTab.Controls.Add(Me.RuleEditPanel)
        Me.RulesTab.Controls.Add(Me.CustomRulesLabel)
        Me.RulesTab.Controls.Add(Me.PresetButtonsPanel)
        Me.RulesTab.Controls.Add(Me.PresetTree)
        Me.RulesTab.Controls.Add(Me.PresetsLabel)
        Me.RulesTab.Location = New System.Drawing.Point(4, 24)
        Me.RulesTab.Name = "RulesTab"
        Me.RulesTab.Padding = New System.Windows.Forms.Padding(3)
        Me.RulesTab.Size = New System.Drawing.Size(592, 392)
        Me.RulesTab.TabIndex = 1
        Me.RulesTab.Text = "除外ルール"
        Me.RulesTab.UseVisualStyleBackColor = True
        '
        'StatsTab
        '
        Me.StatsTab.Controls.Add(Me.TopFoldersList)
        Me.StatsTab.Controls.Add(Me.TopFoldersLabel)
        Me.StatsTab.Controls.Add(Me.StatsButtonsPanel)
        Me.StatsTab.Controls.Add(Me.SizesLabel)
        Me.StatsTab.Controls.Add(Me.StatsList)
        Me.StatsTab.Controls.Add(Me.StatsLabel)
        Me.StatsTab.Location = New System.Drawing.Point(4, 24)
        Me.StatsTab.Name = "StatsTab"
        Me.StatsTab.Padding = New System.Windows.Forms.Padding(3)
        Me.StatsTab.Size = New System.Drawing.Size(592, 392)
        Me.StatsTab.TabIndex = 2
        Me.StatsTab.Text = "統計"
        Me.StatsTab.UseVisualStyleBackColor = True
        '
        'StatsLabel
        '
        Me.StatsLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.StatsLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.StatsLabel.Location = New System.Drawing.Point(3, 3)
        Me.StatsLabel.Name = "StatsLabel"
        Me.StatsLabel.Size = New System.Drawing.Size(586, 24)
        Me.StatsLabel.TabIndex = 0
        Me.StatsLabel.Text = "ルートごとの統計（適用したルート）"
        '
        'StatsList
        '
        Me.StatsList.AccessibleName = "ルートごとの統計"
        Me.StatsList.Columns.AddRange(New System.Windows.Forms.ColumnHeader() {Me.StatsRootColumn, Me.StatsFoldersColumn, Me.StatsFilesColumn, Me.StatsLastScanColumn, Me.StatsDurationColumn, Me.StatsSkippedColumn, Me.StatsStateColumn})
        Me.StatsList.Dock = System.Windows.Forms.DockStyle.Top
        Me.StatsList.FullRowSelect = True
        Me.StatsList.HeaderStyle = System.Windows.Forms.ColumnHeaderStyle.Nonclickable
        Me.StatsList.HideSelection = False
        Me.StatsList.Location = New System.Drawing.Point(3, 27)
        Me.StatsList.MultiSelect = False
        Me.StatsList.Name = "StatsList"
        Me.StatsList.ShowItemToolTips = True
        Me.StatsList.Size = New System.Drawing.Size(586, 104)
        Me.StatsList.TabIndex = 1
        Me.StatsList.UseCompatibleStateImageBehavior = False
        Me.StatsList.View = System.Windows.Forms.View.Details
        '
        'StatsRootColumn
        '
        Me.StatsRootColumn.Text = "ルート"
        Me.StatsRootColumn.Width = 160
        '
        'StatsFoldersColumn
        '
        Me.StatsFoldersColumn.Text = "フォルダ"
        Me.StatsFoldersColumn.TextAlign = System.Windows.Forms.HorizontalAlignment.Right
        Me.StatsFoldersColumn.Width = 64
        '
        'StatsFilesColumn
        '
        Me.StatsFilesColumn.Text = "ファイル"
        Me.StatsFilesColumn.TextAlign = System.Windows.Forms.HorizontalAlignment.Right
        Me.StatsFilesColumn.Width = 72
        '
        'StatsLastScanColumn
        '
        Me.StatsLastScanColumn.Text = "最終スキャン"
        Me.StatsLastScanColumn.Width = 110
        '
        'StatsDurationColumn
        '
        Me.StatsDurationColumn.Text = "所要時間"
        Me.StatsDurationColumn.TextAlign = System.Windows.Forms.HorizontalAlignment.Right
        Me.StatsDurationColumn.Width = 70
        '
        'StatsSkippedColumn
        '
        Me.StatsSkippedColumn.Text = "スキップ"
        Me.StatsSkippedColumn.TextAlign = System.Windows.Forms.HorizontalAlignment.Right
        Me.StatsSkippedColumn.Width = 56
        '
        'StatsStateColumn
        '
        Me.StatsStateColumn.Text = "状態"
        Me.StatsStateColumn.Width = 90
        '
        'SizesLabel
        '
        Me.SizesLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.SizesLabel.Location = New System.Drawing.Point(3, 131)
        Me.SizesLabel.Name = "SizesLabel"
        Me.SizesLabel.Padding = New System.Windows.Forms.Padding(0, 6, 0, 0)
        Me.SizesLabel.Size = New System.Drawing.Size(586, 42)
        Me.SizesLabel.TabIndex = 2
        Me.SizesLabel.Text = "（読み込んでいます...）"
        '
        'StatsButtonsPanel
        '
        Me.StatsButtonsPanel.AutoSize = True
        Me.StatsButtonsPanel.Controls.Add(Me.RefreshStatsButton)
        Me.StatsButtonsPanel.Controls.Add(Me.StatsNoteLabel)
        Me.StatsButtonsPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.StatsButtonsPanel.Location = New System.Drawing.Point(3, 173)
        Me.StatsButtonsPanel.Name = "StatsButtonsPanel"
        Me.StatsButtonsPanel.Padding = New System.Windows.Forms.Padding(0, 0, 0, 4)
        Me.StatsButtonsPanel.Size = New System.Drawing.Size(586, 47)
        Me.StatsButtonsPanel.TabIndex = 3
        '
        'RefreshStatsButton
        '
        Me.RefreshStatsButton.AutoSize = True
        Me.RefreshStatsButton.Location = New System.Drawing.Point(3, 3)
        Me.RefreshStatsButton.MinimumSize = New System.Drawing.Size(100, 29)
        Me.RefreshStatsButton.Name = "RefreshStatsButton"
        Me.RefreshStatsButton.Size = New System.Drawing.Size(100, 29)
        Me.RefreshStatsButton.TabIndex = 0
        Me.RefreshStatsButton.Text = "最新にする"
        Me.RefreshStatsButton.UseVisualStyleBackColor = True
        '
        'StatsNoteLabel
        '
        Me.StatsNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.StatsNoteLabel.Location = New System.Drawing.Point(109, 0)
        Me.StatsNoteLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.StatsNoteLabel.Name = "StatsNoteLabel"
        Me.StatsNoteLabel.Size = New System.Drawing.Size(470, 43)
        Me.StatsNoteLabel.TabIndex = 1
        Me.StatsNoteLabel.Text = "スキップは、この起動でスキャンしたルートだけ出します（アクセス拒否・切断などで列挙できなかったフォルダの数）。"
        Me.StatsNoteLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'TopFoldersLabel
        '
        Me.TopFoldersLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.TopFoldersLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.TopFoldersLabel.Location = New System.Drawing.Point(3, 220)
        Me.TopFoldersLabel.Name = "TopFoldersLabel"
        Me.TopFoldersLabel.Size = New System.Drawing.Size(586, 24)
        Me.TopFoldersLabel.TabIndex = 4
        Me.TopFoldersLabel.Text = "件数の多いフォルダ TOP 20（右クリックで、除外のルールを作る）"
        '
        'TopFoldersList
        '
        Me.TopFoldersList.AccessibleName = "件数の多いフォルダ"
        Me.TopFoldersList.Columns.AddRange(New System.Windows.Forms.ColumnHeader() {Me.TopFolderPathColumn, Me.TopFolderCountColumn, Me.TopFolderChildrenColumn})
        Me.TopFoldersList.ContextMenuStrip = Me.TopFoldersMenu
        Me.TopFoldersList.Dock = System.Windows.Forms.DockStyle.Fill
        Me.TopFoldersList.FullRowSelect = True
        Me.TopFoldersList.HeaderStyle = System.Windows.Forms.ColumnHeaderStyle.Nonclickable
        Me.TopFoldersList.HideSelection = False
        Me.TopFoldersList.Location = New System.Drawing.Point(3, 244)
        Me.TopFoldersList.MultiSelect = False
        Me.TopFoldersList.Name = "TopFoldersList"
        Me.TopFoldersList.ShowItemToolTips = True
        Me.TopFoldersList.Size = New System.Drawing.Size(586, 145)
        Me.TopFoldersList.TabIndex = 5
        Me.TopFoldersList.UseCompatibleStateImageBehavior = False
        Me.TopFoldersList.View = System.Windows.Forms.View.Details
        '
        'TopFolderPathColumn
        '
        Me.TopFolderPathColumn.Text = "フォルダ"
        Me.TopFolderPathColumn.Width = 380
        '
        'TopFolderCountColumn
        '
        Me.TopFolderCountColumn.Text = "配下の件数"
        Me.TopFolderCountColumn.TextAlign = System.Windows.Forms.HorizontalAlignment.Right
        Me.TopFolderCountColumn.Width = 90
        '
        'TopFolderChildrenColumn
        '
        Me.TopFolderChildrenColumn.Text = "直下"
        Me.TopFolderChildrenColumn.TextAlign = System.Windows.Forms.HorizontalAlignment.Right
        Me.TopFolderChildrenColumn.Width = 80
        '
        'TopFoldersMenu
        '
        Me.TopFoldersMenu.Items.AddRange(New System.Windows.Forms.ToolStripItem() {Me.ExcludeTopFolderMenuItem, Me.ExcludeContentsTopFolderMenuItem, Me.LimitDepthTopFolderMenuItem})
        Me.TopFoldersMenu.Name = "TopFoldersMenu"
        Me.TopFoldersMenu.Size = New System.Drawing.Size(240, 70)
        '
        'ExcludeTopFolderMenuItem
        '
        Me.ExcludeTopFolderMenuItem.Name = "ExcludeTopFolderMenuItem"
        Me.ExcludeTopFolderMenuItem.Size = New System.Drawing.Size(239, 22)
        Me.ExcludeTopFolderMenuItem.Text = "完全除外のルールを作る..."
        '
        'ExcludeContentsTopFolderMenuItem
        '
        Me.ExcludeContentsTopFolderMenuItem.Name = "ExcludeContentsTopFolderMenuItem"
        Me.ExcludeContentsTopFolderMenuItem.Size = New System.Drawing.Size(239, 22)
        Me.ExcludeContentsTopFolderMenuItem.Text = "中身を除外のルールを作る..."
        '
        'LimitDepthTopFolderMenuItem
        '
        Me.LimitDepthTopFolderMenuItem.Name = "LimitDepthTopFolderMenuItem"
        Me.LimitDepthTopFolderMenuItem.Size = New System.Drawing.Size(239, 22)
        Me.LimitDepthTopFolderMenuItem.Text = "階層制限のルールを作る..."
        '
        'PresetsLabel
        '
        Me.PresetsLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.PresetsLabel.Location = New System.Drawing.Point(3, 3)
        Me.PresetsLabel.Name = "PresetsLabel"
        Me.PresetsLabel.Size = New System.Drawing.Size(586, 24)
        Me.PresetsLabel.TabIndex = 0
        Me.PresetsLabel.Text = "推奨プリセット（チェックを外すと、その除外をやめる。カテゴリを開くと項目が並ぶ）"
        '
        'PresetTree
        '
        Me.PresetTree.AccessibleName = "推奨プリセット"
        Me.PresetTree.CheckBoxes = True
        Me.PresetTree.Dock = System.Windows.Forms.DockStyle.Top
        Me.PresetTree.HideSelection = False
        Me.PresetTree.Location = New System.Drawing.Point(3, 27)
        Me.PresetTree.Name = "PresetTree"
        Me.PresetTree.ShowNodeToolTips = True
        Me.PresetTree.Size = New System.Drawing.Size(586, 120)
        Me.PresetTree.TabIndex = 1
        '
        'PresetButtonsPanel
        '
        Me.PresetButtonsPanel.Controls.Add(Me.ResetPresetsButton)
        Me.PresetButtonsPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.PresetButtonsPanel.Location = New System.Drawing.Point(3, 147)
        Me.PresetButtonsPanel.Name = "PresetButtonsPanel"
        Me.PresetButtonsPanel.Size = New System.Drawing.Size(586, 36)
        Me.PresetButtonsPanel.TabIndex = 2
        '
        'ResetPresetsButton
        '
        Me.ResetPresetsButton.Location = New System.Drawing.Point(0, 4)
        Me.ResetPresetsButton.Name = "ResetPresetsButton"
        Me.ResetPresetsButton.Size = New System.Drawing.Size(140, 27)
        Me.ResetPresetsButton.TabIndex = 0
        Me.ResetPresetsButton.Text = "推奨設定に戻す"
        Me.ResetPresetsButton.UseVisualStyleBackColor = True
        '
        'CustomRulesLabel
        '
        Me.CustomRulesLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.CustomRulesLabel.Location = New System.Drawing.Point(3, 183)
        Me.CustomRulesLabel.Name = "CustomRulesLabel"
        Me.CustomRulesLabel.Size = New System.Drawing.Size(586, 24)
        Me.CustomRulesLabel.TabIndex = 3
        Me.CustomRulesLabel.Text = "独自のルール（対象はパス・環境変数入りのパス・名前・ワイルドカード。例外はパスだけ）"
        '
        'RuleList
        '
        Me.RuleList.AccessibleName = "独自のルール"
        Me.RuleList.Columns.AddRange(New System.Windows.Forms.ColumnHeader() {Me.RuleKindColumn, Me.RuleTargetColumn, Me.RuleDepthColumn})
        Me.RuleList.Dock = System.Windows.Forms.DockStyle.Fill
        Me.RuleList.FullRowSelect = True
        Me.RuleList.HideSelection = False
        Me.RuleList.Location = New System.Drawing.Point(3, 207)
        Me.RuleList.MultiSelect = False
        Me.RuleList.Name = "RuleList"
        Me.RuleList.ShowItemToolTips = True
        Me.RuleList.Size = New System.Drawing.Size(586, 112)
        Me.RuleList.TabIndex = 4
        Me.RuleList.UseCompatibleStateImageBehavior = False
        Me.RuleList.View = System.Windows.Forms.View.Details
        '
        'RuleKindColumn
        '
        Me.RuleKindColumn.Text = "種類"
        Me.RuleKindColumn.Width = 100
        '
        'RuleTargetColumn
        '
        Me.RuleTargetColumn.Text = "対象"
        Me.RuleTargetColumn.Width = 380
        '
        'RuleDepthColumn
        '
        Me.RuleDepthColumn.Text = "深さ"
        Me.RuleDepthColumn.Width = 80
        '
        'RuleEditPanel
        '
        Me.RuleEditPanel.Controls.Add(Me.RuleKindComboBox)
        Me.RuleEditPanel.Controls.Add(Me.RuleTargetTextBox)
        Me.RuleEditPanel.Controls.Add(Me.RuleDepthUpDown)
        Me.RuleEditPanel.Controls.Add(Me.RuleDepthUnlimitedCheckBox)
        Me.RuleEditPanel.Controls.Add(Me.AddRuleButton)
        Me.RuleEditPanel.Controls.Add(Me.ReplaceRuleButton)
        Me.RuleEditPanel.Controls.Add(Me.RemoveRuleButton)
        Me.RuleEditPanel.Dock = System.Windows.Forms.DockStyle.Bottom
        Me.RuleEditPanel.Location = New System.Drawing.Point(3, 319)
        Me.RuleEditPanel.Name = "RuleEditPanel"
        Me.RuleEditPanel.Size = New System.Drawing.Size(586, 70)
        Me.RuleEditPanel.TabIndex = 5
        '
        'RuleKindComboBox
        '
        Me.RuleKindComboBox.AccessibleName = "ルールの種類"
        Me.RuleKindComboBox.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList
        Me.RuleKindComboBox.FormattingEnabled = True
        Me.RuleKindComboBox.Items.AddRange(New Object() {"完全除外", "中身を除外", "階層制限", "例外"})
        Me.RuleKindComboBox.Location = New System.Drawing.Point(0, 6)
        Me.RuleKindComboBox.Name = "RuleKindComboBox"
        Me.RuleKindComboBox.Size = New System.Drawing.Size(100, 23)
        Me.RuleKindComboBox.TabIndex = 0
        '
        'RuleTargetTextBox
        '
        Me.RuleTargetTextBox.AccessibleName = "ルールの対象"
        Me.RuleTargetTextBox.Anchor = CType(((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Left) _
            Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.RuleTargetTextBox.CueBanner = "パス・名前（例: C:\Windows、node_modules、*.tmp）"
        Me.RuleTargetTextBox.Location = New System.Drawing.Point(106, 6)
        Me.RuleTargetTextBox.Name = "RuleTargetTextBox"
        Me.RuleTargetTextBox.Size = New System.Drawing.Size(338, 23)
        Me.RuleTargetTextBox.TabIndex = 1
        '
        'RuleDepthUpDown
        '
        Me.RuleDepthUpDown.AccessibleName = "階層制限の深さ"
        Me.RuleDepthUpDown.Anchor = CType((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.RuleDepthUpDown.Location = New System.Drawing.Point(450, 6)
        Me.RuleDepthUpDown.Maximum = New Decimal(New Integer() {99, 0, 0, 0})
        Me.RuleDepthUpDown.Name = "RuleDepthUpDown"
        Me.RuleDepthUpDown.Size = New System.Drawing.Size(56, 23)
        Me.RuleDepthUpDown.TabIndex = 2
        Me.RuleDepthUpDown.Value = New Decimal(New Integer() {1, 0, 0, 0})
        '
        'RuleDepthUnlimitedCheckBox
        '
        Me.RuleDepthUnlimitedCheckBox.Anchor = CType((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.RuleDepthUnlimitedCheckBox.AutoSize = True
        Me.RuleDepthUnlimitedCheckBox.Location = New System.Drawing.Point(512, 8)
        Me.RuleDepthUnlimitedCheckBox.Name = "RuleDepthUnlimitedCheckBox"
        Me.RuleDepthUnlimitedCheckBox.Size = New System.Drawing.Size(62, 19)
        Me.RuleDepthUnlimitedCheckBox.TabIndex = 3
        Me.RuleDepthUnlimitedCheckBox.Text = "無制限"
        Me.RuleDepthUnlimitedCheckBox.UseVisualStyleBackColor = True
        '
        'AddRuleButton
        '
        Me.AddRuleButton.Location = New System.Drawing.Point(0, 38)
        Me.AddRuleButton.Name = "AddRuleButton"
        Me.AddRuleButton.Size = New System.Drawing.Size(92, 27)
        Me.AddRuleButton.TabIndex = 4
        Me.AddRuleButton.Text = "追加"
        Me.AddRuleButton.UseVisualStyleBackColor = True
        '
        'ReplaceRuleButton
        '
        Me.ReplaceRuleButton.Enabled = False
        Me.ReplaceRuleButton.Location = New System.Drawing.Point(98, 38)
        Me.ReplaceRuleButton.Name = "ReplaceRuleButton"
        Me.ReplaceRuleButton.Size = New System.Drawing.Size(92, 27)
        Me.ReplaceRuleButton.TabIndex = 5
        Me.ReplaceRuleButton.Text = "変更"
        Me.ReplaceRuleButton.UseVisualStyleBackColor = True
        '
        'RemoveRuleButton
        '
        Me.RemoveRuleButton.Enabled = False
        Me.RemoveRuleButton.Location = New System.Drawing.Point(196, 38)
        Me.RemoveRuleButton.Name = "RemoveRuleButton"
        Me.RemoveRuleButton.Size = New System.Drawing.Size(92, 27)
        Me.RemoveRuleButton.TabIndex = 6
        Me.RemoveRuleButton.Text = "削除"
        Me.RemoveRuleButton.UseVisualStyleBackColor = True
        '
        'StatusTimer
        '
        Me.StatusTimer.Enabled = True
        Me.StatusTimer.Interval = 3000
        '
        'IndexSettingsPage
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.Controls.Add(Me.IndexTabs)
        Me.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.Name = "IndexSettingsPage"
        Me.Size = New System.Drawing.Size(600, 420)
        Me.AddPanel.ResumeLayout(False)
        Me.AddPanel.PerformLayout()
        Me.RootButtonsPanel.ResumeLayout(False)
        Me.RootEditorGroup.ResumeLayout(False)
        Me.RootEditorGroup.PerformLayout()
        CType(Me.DepthUpDown, System.ComponentModel.ISupportInitialize).EndInit()
        CType(Me.IntervalUpDown, System.ComponentModel.ISupportInitialize).EndInit()
        Me.IndexTabs.ResumeLayout(False)
        Me.RootsTab.ResumeLayout(False)
        Me.RulesTab.ResumeLayout(False)
        Me.StatsTab.ResumeLayout(False)
        Me.StatsTab.PerformLayout()
        Me.StatsButtonsPanel.ResumeLayout(False)
        Me.StatsButtonsPanel.PerformLayout()
        Me.TopFoldersMenu.ResumeLayout(False)
        Me.PresetButtonsPanel.ResumeLayout(False)
        Me.RuleEditPanel.ResumeLayout(False)
        Me.RuleEditPanel.PerformLayout()
        CType(Me.RuleDepthUpDown, System.ComponentModel.ISupportInitialize).EndInit()
        Me.ResumeLayout(False)

    End Sub

    Friend WithEvents RootsLabel As System.Windows.Forms.Label
    Friend WithEvents AddPanel As System.Windows.Forms.Panel
    Friend WithEvents AddPathTextBox As MarkdownExplorer.CueTextBox
    Friend WithEvents BrowseButton As System.Windows.Forms.Button
    Friend WithEvents AddRootButton As System.Windows.Forms.Button
    Friend WithEvents RootList As System.Windows.Forms.ListView
    Friend WithEvents PathColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents KindColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents StatusColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents DepthColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents RescanColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents WatchColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents HiddenColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents RootButtonsPanel As System.Windows.Forms.Panel
    Friend WithEvents RemoveRootButton As System.Windows.Forms.Button
    Friend WithEvents RescanRootButton As System.Windows.Forms.Button
    Friend WithEvents RebuildAllButton As System.Windows.Forms.Button
    Friend WithEvents RebuildFullTextButton As System.Windows.Forms.Button
    Friend WithEvents RootEditorGroup As System.Windows.Forms.GroupBox
    Friend WithEvents DepthCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents DepthUpDown As System.Windows.Forms.NumericUpDown
    Friend WithEvents DepthUnitLabel As System.Windows.Forms.Label
    Friend WithEvents RescanLabel As System.Windows.Forms.Label
    Friend WithEvents RescanComboBox As System.Windows.Forms.ComboBox
    Friend WithEvents IntervalUpDown As System.Windows.Forms.NumericUpDown
    Friend WithEvents IntervalLabel As System.Windows.Forms.Label
    Friend WithEvents WatchCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents HiddenCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents FullTextCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents StatusTimer As System.Windows.Forms.Timer
    Friend WithEvents StatsTab As System.Windows.Forms.TabPage
    Friend WithEvents StatsLabel As System.Windows.Forms.Label
    Friend WithEvents StatsList As System.Windows.Forms.ListView
    Friend WithEvents StatsRootColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents StatsFoldersColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents StatsFilesColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents StatsLastScanColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents StatsDurationColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents StatsSkippedColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents StatsStateColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents SizesLabel As System.Windows.Forms.Label
    Friend WithEvents StatsButtonsPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents RefreshStatsButton As System.Windows.Forms.Button
    Friend WithEvents StatsNoteLabel As System.Windows.Forms.Label
    Friend WithEvents TopFoldersLabel As System.Windows.Forms.Label
    Friend WithEvents TopFoldersList As System.Windows.Forms.ListView
    Friend WithEvents TopFolderPathColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents TopFolderCountColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents TopFolderChildrenColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents TopFoldersMenu As System.Windows.Forms.ContextMenuStrip
    Friend WithEvents ExcludeTopFolderMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents ExcludeContentsTopFolderMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents LimitDepthTopFolderMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents IndexTabs As System.Windows.Forms.TabControl
    Friend WithEvents RootsTab As System.Windows.Forms.TabPage
    Friend WithEvents RulesTab As System.Windows.Forms.TabPage
    Friend WithEvents PresetsLabel As System.Windows.Forms.Label
    Friend WithEvents PresetTree As MarkdownExplorer.CheckTreeView
    Friend WithEvents PresetButtonsPanel As System.Windows.Forms.Panel
    Friend WithEvents ResetPresetsButton As System.Windows.Forms.Button
    Friend WithEvents CustomRulesLabel As System.Windows.Forms.Label
    Friend WithEvents RuleList As System.Windows.Forms.ListView
    Friend WithEvents RuleKindColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents RuleTargetColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents RuleDepthColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents RuleEditPanel As System.Windows.Forms.Panel
    Friend WithEvents RuleKindComboBox As System.Windows.Forms.ComboBox
    Friend WithEvents RuleTargetTextBox As MarkdownExplorer.CueTextBox
    Friend WithEvents RuleDepthUpDown As System.Windows.Forms.NumericUpDown
    Friend WithEvents RuleDepthUnlimitedCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents AddRuleButton As System.Windows.Forms.Button
    Friend WithEvents ReplaceRuleButton As System.Windows.Forms.Button
    Friend WithEvents RemoveRuleButton As System.Windows.Forms.Button
End Class
