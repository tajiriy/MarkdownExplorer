<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class QuickAccessSettingsPage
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
        Me.PageNoteLabel = New System.Windows.Forms.Label()
        Me.FrequentCaptionLabel = New System.Windows.Forms.Label()
        Me.FrequentSidebarCheckBox = New System.Windows.Forms.CheckBox()
        Me.FrequentPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.FrequentCountLabel = New System.Windows.Forms.Label()
        Me.FrequentCountUpDown = New System.Windows.Forms.NumericUpDown()
        Me.FrequentCountUnitLabel = New System.Windows.Forms.Label()
        Me.HalfLifeLabel = New System.Windows.Forms.Label()
        Me.HalfLifeUpDown = New System.Windows.Forms.NumericUpDown()
        Me.HalfLifeUnitLabel = New System.Windows.Forms.Label()
        Me.FrequentKindLabel = New System.Windows.Forms.Label()
        Me.FrequentKindComboBox = New System.Windows.Forms.ComboBox()
        Me.FrequentNoteLabel = New System.Windows.Forms.Label()
        Me.RecentCaptionLabel = New System.Windows.Forms.Label()
        Me.RecentSidebarCheckBox = New System.Windows.Forms.CheckBox()
        Me.RecentPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.RecentCountLabel = New System.Windows.Forms.Label()
        Me.RecentCountUpDown = New System.Windows.Forms.NumericUpDown()
        Me.RecentCountUnitLabel = New System.Windows.Forms.Label()
        Me.RecentKindLabel = New System.Windows.Forms.Label()
        Me.RecentKindComboBox = New System.Windows.Forms.ComboBox()
        Me.CountNoteLabel = New System.Windows.Forms.Label()
        Me.TreeCaptionLabel = New System.Windows.Forms.Label()
        Me.ExpandTreeCheckBox = New System.Windows.Forms.CheckBox()
        Me.TreeNoteLabel = New System.Windows.Forms.Label()
        Me.HiddenCaptionLabel = New System.Windows.Forms.Label()
        Me.HiddenList = New System.Windows.Forms.ListBox()
        Me.HiddenButtonPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.RestoreHiddenButton = New System.Windows.Forms.Button()
        Me.HiddenStatusLabel = New System.Windows.Forms.Label()
        Me.ExcludedCaptionLabel = New System.Windows.Forms.Label()
        Me.ExcludedNoteLabel = New System.Windows.Forms.Label()
        Me.ExcludedList = New System.Windows.Forms.ListBox()
        Me.ExcludedButtonPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.ExcludedPathTextBox = New System.Windows.Forms.TextBox()
        Me.BrowseExcludedButton = New System.Windows.Forms.Button()
        Me.AddExcludedButton = New System.Windows.Forms.Button()
        Me.RemoveExcludedButton = New System.Windows.Forms.Button()
        Me.HistoryCaptionLabel = New System.Windows.Forms.Label()
        Me.HistoryButtonPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.ClearHistoryButton = New System.Windows.Forms.Button()
        Me.HistoryNoteLabel = New System.Windows.Forms.Label()
        Me.FrequentPanel.SuspendLayout()
        CType(Me.FrequentCountUpDown, System.ComponentModel.ISupportInitialize).BeginInit()
        CType(Me.HalfLifeUpDown, System.ComponentModel.ISupportInitialize).BeginInit()
        Me.RecentPanel.SuspendLayout()
        CType(Me.RecentCountUpDown, System.ComponentModel.ISupportInitialize).BeginInit()
        Me.HiddenButtonPanel.SuspendLayout()
        Me.ExcludedButtonPanel.SuspendLayout()
        Me.HistoryButtonPanel.SuspendLayout()
        Me.SuspendLayout()
        '
        'PageNoteLabel
        '
        Me.PageNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.PageNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.PageNoteLabel.Location = New System.Drawing.Point(0, 0)
        Me.PageNoteLabel.Name = "PageNoteLabel"
        Me.PageNoteLabel.Size = New System.Drawing.Size(600, 44)
        Me.PageNoteLabel.TabIndex = 21
        Me.PageNoteLabel.Text = "サイドバーの「よく使う」「最近使った」と、フォルダのツリーの設定です（クイックアクセスの節のピンは、サイドバーの右クリックで扱います）。"
        '
        'FrequentCaptionLabel
        '
        Me.FrequentCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.FrequentCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.FrequentCaptionLabel.Location = New System.Drawing.Point(0, 44)
        Me.FrequentCaptionLabel.Name = "FrequentCaptionLabel"
        Me.FrequentCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.FrequentCaptionLabel.TabIndex = 0
        Me.FrequentCaptionLabel.Text = "よく使う"
        '
        'FrequentSidebarCheckBox
        '
        Me.FrequentSidebarCheckBox.AccessibleName = "サイドバーに「よく使う」を出す"
        Me.FrequentSidebarCheckBox.Checked = True
        Me.FrequentSidebarCheckBox.CheckState = System.Windows.Forms.CheckState.Checked
        Me.FrequentSidebarCheckBox.Dock = System.Windows.Forms.DockStyle.Top
        Me.FrequentSidebarCheckBox.Location = New System.Drawing.Point(0, 68)
        Me.FrequentSidebarCheckBox.Name = "FrequentSidebarCheckBox"
        Me.FrequentSidebarCheckBox.Padding = New System.Windows.Forms.Padding(3, 0, 0, 0)
        Me.FrequentSidebarCheckBox.Size = New System.Drawing.Size(600, 26)
        Me.FrequentSidebarCheckBox.TabIndex = 1
        Me.FrequentSidebarCheckBox.Text = "サイドバーに出す"
        Me.FrequentSidebarCheckBox.UseVisualStyleBackColor = True
        '
        'FrequentPanel
        '
        Me.FrequentPanel.AutoSize = True
        Me.FrequentPanel.Controls.Add(Me.FrequentCountLabel)
        Me.FrequentPanel.Controls.Add(Me.FrequentCountUpDown)
        Me.FrequentPanel.Controls.Add(Me.FrequentCountUnitLabel)
        Me.FrequentPanel.Controls.Add(Me.HalfLifeLabel)
        Me.FrequentPanel.Controls.Add(Me.HalfLifeUpDown)
        Me.FrequentPanel.Controls.Add(Me.HalfLifeUnitLabel)
        Me.FrequentPanel.Controls.Add(Me.FrequentKindLabel)
        Me.FrequentPanel.Controls.Add(Me.FrequentKindComboBox)
        Me.FrequentPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.FrequentPanel.Location = New System.Drawing.Point(0, 94)
        Me.FrequentPanel.Name = "FrequentPanel"
        Me.FrequentPanel.Size = New System.Drawing.Size(600, 58)
        Me.FrequentPanel.TabIndex = 2
        '
        'FrequentCountLabel
        '
        Me.FrequentCountLabel.AutoSize = True
        Me.FrequentCountLabel.Location = New System.Drawing.Point(3, 0)
        Me.FrequentCountLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.FrequentCountLabel.MinimumSize = New System.Drawing.Size(0, 29)
        Me.FrequentCountLabel.Name = "FrequentCountLabel"
        Me.FrequentCountLabel.Size = New System.Drawing.Size(55, 29)
        Me.FrequentCountLabel.TabIndex = 0
        Me.FrequentCountLabel.Text = "表示件数"
        Me.FrequentCountLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'FrequentCountUpDown
        '
        Me.FrequentCountUpDown.AccessibleName = "よく使うの表示件数"
        Me.FrequentCountUpDown.Location = New System.Drawing.Point(64, 3)
        Me.FrequentCountUpDown.Maximum = New Decimal(New Integer() {50, 0, 0, 0})
        Me.FrequentCountUpDown.Minimum = New Decimal(New Integer() {5, 0, 0, 0})
        Me.FrequentCountUpDown.Name = "FrequentCountUpDown"
        Me.FrequentCountUpDown.Size = New System.Drawing.Size(60, 23)
        Me.FrequentCountUpDown.TabIndex = 1
        Me.FrequentCountUpDown.Value = New Decimal(New Integer() {15, 0, 0, 0})
        '
        'FrequentCountUnitLabel
        '
        Me.FrequentCountUnitLabel.AutoSize = True
        Me.FrequentCountUnitLabel.Location = New System.Drawing.Point(130, 0)
        Me.FrequentCountUnitLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.FrequentCountUnitLabel.MinimumSize = New System.Drawing.Size(0, 29)
        Me.FrequentCountUnitLabel.Name = "FrequentCountUnitLabel"
        Me.FrequentCountUnitLabel.Size = New System.Drawing.Size(67, 29)
        Me.FrequentCountUnitLabel.TabIndex = 2
        Me.FrequentCountUnitLabel.Text = "件（5〜50）"
        Me.FrequentCountUnitLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'HalfLifeLabel
        '
        Me.HalfLifeLabel.AutoSize = True
        Me.HalfLifeLabel.Location = New System.Drawing.Point(224, 0)
        Me.HalfLifeLabel.Margin = New System.Windows.Forms.Padding(24, 0, 3, 0)
        Me.HalfLifeLabel.MinimumSize = New System.Drawing.Size(0, 29)
        Me.HalfLifeLabel.Name = "HalfLifeLabel"
        Me.HalfLifeLabel.Size = New System.Drawing.Size(43, 29)
        Me.HalfLifeLabel.TabIndex = 3
        Me.HalfLifeLabel.Text = "半減期"
        Me.HalfLifeLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'HalfLifeUpDown
        '
        Me.HalfLifeUpDown.AccessibleName = "よく使うの半減期（日）"
        Me.HalfLifeUpDown.Location = New System.Drawing.Point(273, 3)
        Me.HalfLifeUpDown.Maximum = New Decimal(New Integer() {90, 0, 0, 0})
        Me.HalfLifeUpDown.Minimum = New Decimal(New Integer() {1, 0, 0, 0})
        Me.HalfLifeUpDown.Name = "HalfLifeUpDown"
        Me.HalfLifeUpDown.Size = New System.Drawing.Size(60, 23)
        Me.HalfLifeUpDown.TabIndex = 4
        Me.HalfLifeUpDown.Value = New Decimal(New Integer() {14, 0, 0, 0})
        '
        'HalfLifeUnitLabel
        '
        Me.FrequentPanel.SetFlowBreak(Me.HalfLifeUnitLabel, True)
        Me.HalfLifeUnitLabel.AutoSize = True
        Me.HalfLifeUnitLabel.Location = New System.Drawing.Point(339, 0)
        Me.HalfLifeUnitLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.HalfLifeUnitLabel.MinimumSize = New System.Drawing.Size(0, 29)
        Me.HalfLifeUnitLabel.Name = "HalfLifeUnitLabel"
        Me.HalfLifeUnitLabel.Size = New System.Drawing.Size(67, 29)
        Me.HalfLifeUnitLabel.TabIndex = 5
        Me.HalfLifeUnitLabel.Text = "日（1〜90）"
        Me.HalfLifeUnitLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'FrequentKindLabel
        '
        Me.FrequentKindLabel.AutoSize = True
        Me.FrequentKindLabel.Location = New System.Drawing.Point(3, 29)
        Me.FrequentKindLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.FrequentKindLabel.MinimumSize = New System.Drawing.Size(55, 29)
        Me.FrequentKindLabel.Name = "FrequentKindLabel"
        Me.FrequentKindLabel.Size = New System.Drawing.Size(55, 29)
        Me.FrequentKindLabel.TabIndex = 6
        Me.FrequentKindLabel.Text = "表示"
        Me.FrequentKindLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'FrequentKindComboBox
        '
        Me.FrequentKindComboBox.AccessibleName = "よく使うに出す種類"
        Me.FrequentKindComboBox.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList
        Me.FrequentKindComboBox.FormattingEnabled = True
        Me.FrequentKindComboBox.Items.AddRange(New Object() {"すべて", "フォルダだけ", "ファイルだけ"})
        Me.FrequentKindComboBox.Location = New System.Drawing.Point(64, 32)
        Me.FrequentKindComboBox.Name = "FrequentKindComboBox"
        Me.FrequentKindComboBox.Size = New System.Drawing.Size(110, 23)
        Me.FrequentKindComboBox.TabIndex = 7
        '
        'FrequentNoteLabel
        '
        Me.FrequentNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.FrequentNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.FrequentNoteLabel.Location = New System.Drawing.Point(0, 152)
        Me.FrequentNoteLabel.Name = "FrequentNoteLabel"
        Me.FrequentNoteLabel.Size = New System.Drawing.Size(600, 44)
        Me.FrequentNoteLabel.TabIndex = 3
        Me.FrequentNoteLabel.Text = "スコアは使うたびに上がり、半減期ごとに半分に減ります。変えると、これまでのスコアも新しい半減期で減っていきます。短くすると、古い記録は次の起動で消えます（長くしても戻りません）。"
        '
        'RecentCaptionLabel
        '
        Me.RecentCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.RecentCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.RecentCaptionLabel.Location = New System.Drawing.Point(0, 196)
        Me.RecentCaptionLabel.Name = "RecentCaptionLabel"
        Me.RecentCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.RecentCaptionLabel.TabIndex = 4
        Me.RecentCaptionLabel.Text = "最近使った"
        '
        'RecentSidebarCheckBox
        '
        Me.RecentSidebarCheckBox.AccessibleName = "サイドバーに「最近使った」を出す"
        Me.RecentSidebarCheckBox.Checked = True
        Me.RecentSidebarCheckBox.CheckState = System.Windows.Forms.CheckState.Checked
        Me.RecentSidebarCheckBox.Dock = System.Windows.Forms.DockStyle.Top
        Me.RecentSidebarCheckBox.Location = New System.Drawing.Point(0, 220)
        Me.RecentSidebarCheckBox.Name = "RecentSidebarCheckBox"
        Me.RecentSidebarCheckBox.Padding = New System.Windows.Forms.Padding(3, 0, 0, 0)
        Me.RecentSidebarCheckBox.Size = New System.Drawing.Size(600, 26)
        Me.RecentSidebarCheckBox.TabIndex = 5
        Me.RecentSidebarCheckBox.Text = "サイドバーに出す"
        Me.RecentSidebarCheckBox.UseVisualStyleBackColor = True
        '
        'RecentPanel
        '
        Me.RecentPanel.AutoSize = True
        Me.RecentPanel.Controls.Add(Me.RecentCountLabel)
        Me.RecentPanel.Controls.Add(Me.RecentCountUpDown)
        Me.RecentPanel.Controls.Add(Me.RecentCountUnitLabel)
        Me.RecentPanel.Controls.Add(Me.RecentKindLabel)
        Me.RecentPanel.Controls.Add(Me.RecentKindComboBox)
        Me.RecentPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.RecentPanel.Location = New System.Drawing.Point(0, 246)
        Me.RecentPanel.Name = "RecentPanel"
        Me.RecentPanel.Size = New System.Drawing.Size(600, 58)
        Me.RecentPanel.TabIndex = 6
        '
        'RecentCountLabel
        '
        Me.RecentCountLabel.AutoSize = True
        Me.RecentCountLabel.Location = New System.Drawing.Point(3, 0)
        Me.RecentCountLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.RecentCountLabel.MinimumSize = New System.Drawing.Size(0, 29)
        Me.RecentCountLabel.Name = "RecentCountLabel"
        Me.RecentCountLabel.Size = New System.Drawing.Size(55, 29)
        Me.RecentCountLabel.TabIndex = 0
        Me.RecentCountLabel.Text = "表示件数"
        Me.RecentCountLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'RecentCountUpDown
        '
        Me.RecentCountUpDown.AccessibleName = "最近使ったの表示件数"
        Me.RecentCountUpDown.Location = New System.Drawing.Point(64, 3)
        Me.RecentCountUpDown.Maximum = New Decimal(New Integer() {50, 0, 0, 0})
        Me.RecentCountUpDown.Minimum = New Decimal(New Integer() {5, 0, 0, 0})
        Me.RecentCountUpDown.Name = "RecentCountUpDown"
        Me.RecentCountUpDown.Size = New System.Drawing.Size(60, 23)
        Me.RecentCountUpDown.TabIndex = 1
        Me.RecentCountUpDown.Value = New Decimal(New Integer() {20, 0, 0, 0})
        '
        'RecentCountUnitLabel
        '
        Me.RecentPanel.SetFlowBreak(Me.RecentCountUnitLabel, True)
        Me.RecentCountUnitLabel.AutoSize = True
        Me.RecentCountUnitLabel.Location = New System.Drawing.Point(130, 0)
        Me.RecentCountUnitLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.RecentCountUnitLabel.MinimumSize = New System.Drawing.Size(0, 29)
        Me.RecentCountUnitLabel.Name = "RecentCountUnitLabel"
        Me.RecentCountUnitLabel.Size = New System.Drawing.Size(67, 29)
        Me.RecentCountUnitLabel.TabIndex = 2
        Me.RecentCountUnitLabel.Text = "件（5〜50）"
        Me.RecentCountUnitLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'RecentKindLabel
        '
        Me.RecentKindLabel.AutoSize = True
        Me.RecentKindLabel.Location = New System.Drawing.Point(3, 29)
        Me.RecentKindLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.RecentKindLabel.MinimumSize = New System.Drawing.Size(55, 29)
        Me.RecentKindLabel.Name = "RecentKindLabel"
        Me.RecentKindLabel.Size = New System.Drawing.Size(55, 29)
        Me.RecentKindLabel.TabIndex = 3
        Me.RecentKindLabel.Text = "表示"
        Me.RecentKindLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'RecentKindComboBox
        '
        Me.RecentKindComboBox.AccessibleName = "最近使ったに出す種類"
        Me.RecentKindComboBox.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList
        Me.RecentKindComboBox.FormattingEnabled = True
        Me.RecentKindComboBox.Items.AddRange(New Object() {"すべて", "フォルダだけ", "ファイルだけ"})
        Me.RecentKindComboBox.Location = New System.Drawing.Point(64, 32)
        Me.RecentKindComboBox.Name = "RecentKindComboBox"
        Me.RecentKindComboBox.Size = New System.Drawing.Size(110, 23)
        Me.RecentKindComboBox.TabIndex = 4
        '
        'CountNoteLabel
        '
        Me.CountNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.CountNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.CountNoteLabel.Location = New System.Drawing.Point(0, 304)
        Me.CountNoteLabel.Name = "CountNoteLabel"
        Me.CountNoteLabel.Size = New System.Drawing.Size(600, 66)
        Me.CountNoteLabel.TabIndex = 7
        Me.CountNoteLabel.Text = "表示件数は、サイドバーと、検索ボックスが空のときに出す候補の両方に効きます。「サイドバーに出す」と表示（すべて・フォルダだけ・ファイルだけ）は、サイドバーにだけ効きます（候補には、出さない節の項目も出ます。表示は、サイドバーの見出しの右クリックでも変えられます）。"
        '
        'TreeCaptionLabel
        '
        Me.TreeCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.TreeCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.TreeCaptionLabel.Location = New System.Drawing.Point(0, 370)
        Me.TreeCaptionLabel.Name = "TreeCaptionLabel"
        Me.TreeCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.TreeCaptionLabel.TabIndex = 8
        Me.TreeCaptionLabel.Text = "フォルダのツリー"
        '
        'ExpandTreeCheckBox
        '
        Me.ExpandTreeCheckBox.Dock = System.Windows.Forms.DockStyle.Top
        Me.ExpandTreeCheckBox.Location = New System.Drawing.Point(0, 394)
        Me.ExpandTreeCheckBox.Name = "ExpandTreeCheckBox"
        Me.ExpandTreeCheckBox.Padding = New System.Windows.Forms.Padding(3, 0, 0, 0)
        Me.ExpandTreeCheckBox.Size = New System.Drawing.Size(600, 26)
        Me.ExpandTreeCheckBox.TabIndex = 9
        Me.ExpandTreeCheckBox.Text = "表示中のフォルダまでツリーを開く"
        Me.ExpandTreeCheckBox.UseVisualStyleBackColor = True
        '
        'TreeNoteLabel
        '
        Me.TreeNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.TreeNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.TreeNoteLabel.Location = New System.Drawing.Point(0, 420)
        Me.TreeNoteLabel.Name = "TreeNoteLabel"
        Me.TreeNoteLabel.Size = New System.Drawing.Size(600, 44)
        Me.TreeNoteLabel.TabIndex = 10
        Me.TreeNoteLabel.Text = "フォルダを表示したときに、サイドバーのドライブ／ネットワークの節のツリーをそのフォルダまで開いて選びます（標準エクスプローラの「開いているフォルダーまで展開」）。サイドバーで操作している間は開きません。"
        '
        'HiddenCaptionLabel
        '
        Me.HiddenCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.HiddenCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.HiddenCaptionLabel.Location = New System.Drawing.Point(0, 464)
        Me.HiddenCaptionLabel.Name = "HiddenCaptionLabel"
        Me.HiddenCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.HiddenCaptionLabel.TabIndex = 11
        Me.HiddenCaptionLabel.Text = "「よく使うから外す」とした場所"
        '
        'HiddenList
        '
        Me.HiddenList.AccessibleName = "「よく使うから外す」とした場所"
        Me.HiddenList.Dock = System.Windows.Forms.DockStyle.Top
        Me.HiddenList.FormattingEnabled = True
        Me.HiddenList.HorizontalScrollbar = True
        Me.HiddenList.IntegralHeight = False
        Me.HiddenList.ItemHeight = 15
        Me.HiddenList.Location = New System.Drawing.Point(0, 488)
        Me.HiddenList.Name = "HiddenList"
        Me.HiddenList.SelectionMode = System.Windows.Forms.SelectionMode.MultiExtended
        Me.HiddenList.Size = New System.Drawing.Size(600, 72)
        Me.HiddenList.TabIndex = 12
        '
        'HiddenButtonPanel
        '
        Me.HiddenButtonPanel.AutoSize = True
        Me.HiddenButtonPanel.Controls.Add(Me.RestoreHiddenButton)
        Me.HiddenButtonPanel.Controls.Add(Me.HiddenStatusLabel)
        Me.HiddenButtonPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.HiddenButtonPanel.Location = New System.Drawing.Point(0, 560)
        Me.HiddenButtonPanel.Name = "HiddenButtonPanel"
        Me.HiddenButtonPanel.Padding = New System.Windows.Forms.Padding(0, 2, 0, 12)
        Me.HiddenButtonPanel.Size = New System.Drawing.Size(600, 49)
        Me.HiddenButtonPanel.TabIndex = 13
        '
        'RestoreHiddenButton
        '
        Me.RestoreHiddenButton.AutoSize = True
        Me.RestoreHiddenButton.Enabled = False
        Me.RestoreHiddenButton.Location = New System.Drawing.Point(3, 5)
        Me.RestoreHiddenButton.MinimumSize = New System.Drawing.Size(100, 29)
        Me.RestoreHiddenButton.Name = "RestoreHiddenButton"
        Me.RestoreHiddenButton.Size = New System.Drawing.Size(105, 29)
        Me.RestoreHiddenButton.TabIndex = 0
        Me.RestoreHiddenButton.Text = "よく使うに戻す"
        Me.RestoreHiddenButton.UseVisualStyleBackColor = True
        '
        'HiddenStatusLabel
        '
        Me.HiddenStatusLabel.AutoSize = True
        Me.HiddenStatusLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.HiddenStatusLabel.Location = New System.Drawing.Point(114, 2)
        Me.HiddenStatusLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.HiddenStatusLabel.MinimumSize = New System.Drawing.Size(0, 35)
        Me.HiddenStatusLabel.Name = "HiddenStatusLabel"
        Me.HiddenStatusLabel.Size = New System.Drawing.Size(94, 35)
        Me.HiddenStatusLabel.TabIndex = 1
        Me.HiddenStatusLabel.Text = "読み込んでいます..."
        Me.HiddenStatusLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'ExcludedCaptionLabel
        '
        Me.ExcludedCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ExcludedCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.ExcludedCaptionLabel.Location = New System.Drawing.Point(0, 609)
        Me.ExcludedCaptionLabel.Name = "ExcludedCaptionLabel"
        Me.ExcludedCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.ExcludedCaptionLabel.TabIndex = 14
        Me.ExcludedCaptionLabel.Text = "記録しない場所"
        '
        'ExcludedNoteLabel
        '
        Me.ExcludedNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ExcludedNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.ExcludedNoteLabel.Location = New System.Drawing.Point(0, 633)
        Me.ExcludedNoteLabel.Name = "ExcludedNoteLabel"
        Me.ExcludedNoteLabel.Size = New System.Drawing.Size(600, 48)
        Me.ExcludedNoteLabel.TabIndex = 15
        Me.ExcludedNoteLabel.Text = "この場所と配下（フォルダ・ファイル）を使っても、よく使う・最近使ったに記録しません。足して適用すると、これまでの記録も消します（外しても、消した記録は戻りません）。前回のフォルダ・ログには効きません。"
        '
        'ExcludedList
        '
        Me.ExcludedList.AccessibleName = "記録しない場所の一覧"
        Me.ExcludedList.Dock = System.Windows.Forms.DockStyle.Top
        Me.ExcludedList.FormattingEnabled = True
        Me.ExcludedList.HorizontalScrollbar = True
        Me.ExcludedList.IntegralHeight = False
        Me.ExcludedList.ItemHeight = 15
        Me.ExcludedList.Location = New System.Drawing.Point(0, 681)
        Me.ExcludedList.Name = "ExcludedList"
        Me.ExcludedList.SelectionMode = System.Windows.Forms.SelectionMode.MultiExtended
        Me.ExcludedList.Size = New System.Drawing.Size(600, 72)
        Me.ExcludedList.TabIndex = 16
        '
        'ExcludedButtonPanel
        '
        Me.ExcludedButtonPanel.AutoSize = True
        Me.ExcludedButtonPanel.Controls.Add(Me.ExcludedPathTextBox)
        Me.ExcludedButtonPanel.Controls.Add(Me.BrowseExcludedButton)
        Me.ExcludedButtonPanel.Controls.Add(Me.AddExcludedButton)
        Me.ExcludedButtonPanel.Controls.Add(Me.RemoveExcludedButton)
        Me.ExcludedButtonPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ExcludedButtonPanel.Location = New System.Drawing.Point(0, 753)
        Me.ExcludedButtonPanel.Name = "ExcludedButtonPanel"
        Me.ExcludedButtonPanel.Padding = New System.Windows.Forms.Padding(0, 2, 0, 12)
        Me.ExcludedButtonPanel.Size = New System.Drawing.Size(600, 49)
        Me.ExcludedButtonPanel.TabIndex = 17
        '
        'ExcludedPathTextBox
        '
        Me.ExcludedPathTextBox.AccessibleName = "記録しない場所のパス"
        Me.ExcludedPathTextBox.Location = New System.Drawing.Point(3, 8)
        Me.ExcludedPathTextBox.Margin = New System.Windows.Forms.Padding(3, 6, 3, 3)
        Me.ExcludedPathTextBox.Name = "ExcludedPathTextBox"
        Me.ExcludedPathTextBox.Size = New System.Drawing.Size(300, 23)
        Me.ExcludedPathTextBox.TabIndex = 0
        '
        'BrowseExcludedButton
        '
        Me.BrowseExcludedButton.AutoSize = True
        Me.BrowseExcludedButton.Location = New System.Drawing.Point(309, 5)
        Me.BrowseExcludedButton.MinimumSize = New System.Drawing.Size(80, 29)
        Me.BrowseExcludedButton.Name = "BrowseExcludedButton"
        Me.BrowseExcludedButton.Size = New System.Drawing.Size(80, 29)
        Me.BrowseExcludedButton.TabIndex = 1
        Me.BrowseExcludedButton.Text = "参照..."
        Me.BrowseExcludedButton.UseVisualStyleBackColor = True
        '
        'AddExcludedButton
        '
        Me.AddExcludedButton.AutoSize = True
        Me.AddExcludedButton.Location = New System.Drawing.Point(395, 5)
        Me.AddExcludedButton.MinimumSize = New System.Drawing.Size(80, 29)
        Me.AddExcludedButton.Name = "AddExcludedButton"
        Me.AddExcludedButton.Size = New System.Drawing.Size(80, 29)
        Me.AddExcludedButton.TabIndex = 2
        Me.AddExcludedButton.Text = "追加"
        Me.AddExcludedButton.UseVisualStyleBackColor = True
        '
        'RemoveExcludedButton
        '
        Me.RemoveExcludedButton.AutoSize = True
        Me.RemoveExcludedButton.Enabled = False
        Me.RemoveExcludedButton.Location = New System.Drawing.Point(481, 5)
        Me.RemoveExcludedButton.MinimumSize = New System.Drawing.Size(80, 29)
        Me.RemoveExcludedButton.Name = "RemoveExcludedButton"
        Me.RemoveExcludedButton.Size = New System.Drawing.Size(80, 29)
        Me.RemoveExcludedButton.TabIndex = 3
        Me.RemoveExcludedButton.Text = "削除"
        Me.RemoveExcludedButton.UseVisualStyleBackColor = True
        '
        'HistoryCaptionLabel
        '
        Me.HistoryCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.HistoryCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.HistoryCaptionLabel.Location = New System.Drawing.Point(0, 802)
        Me.HistoryCaptionLabel.Name = "HistoryCaptionLabel"
        Me.HistoryCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.HistoryCaptionLabel.TabIndex = 18
        Me.HistoryCaptionLabel.Text = "履歴の消去"
        '
        'HistoryButtonPanel
        '
        Me.HistoryButtonPanel.AutoSize = True
        Me.HistoryButtonPanel.Controls.Add(Me.ClearHistoryButton)
        Me.HistoryButtonPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.HistoryButtonPanel.Location = New System.Drawing.Point(0, 826)
        Me.HistoryButtonPanel.Name = "HistoryButtonPanel"
        Me.HistoryButtonPanel.Size = New System.Drawing.Size(600, 35)
        Me.HistoryButtonPanel.TabIndex = 19
        '
        'ClearHistoryButton
        '
        Me.ClearHistoryButton.AutoSize = True
        Me.ClearHistoryButton.Enabled = False
        Me.ClearHistoryButton.Location = New System.Drawing.Point(3, 3)
        Me.ClearHistoryButton.MinimumSize = New System.Drawing.Size(100, 29)
        Me.ClearHistoryButton.Name = "ClearHistoryButton"
        Me.ClearHistoryButton.Size = New System.Drawing.Size(100, 29)
        Me.ClearHistoryButton.TabIndex = 0
        Me.ClearHistoryButton.Text = "履歴を消去..."
        Me.ClearHistoryButton.UseVisualStyleBackColor = True
        '
        'HistoryNoteLabel
        '
        Me.HistoryNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.HistoryNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.HistoryNoteLabel.Location = New System.Drawing.Point(0, 861)
        Me.HistoryNoteLabel.Name = "HistoryNoteLabel"
        Me.HistoryNoteLabel.Size = New System.Drawing.Size(600, 44)
        Me.HistoryNoteLabel.TabIndex = 20
        Me.HistoryNoteLabel.Text = "よく使うのスコアと「よく使うから外す」の印、最近使ったをすべて消します（ピン留めはそのままです）。この画面の 2 つのボタンは、OK・適用を待たずにすぐ効きます。"
        '
        'QuickAccessSettingsPage
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.AutoScroll = True
        Me.Controls.Add(Me.HistoryNoteLabel)
        Me.Controls.Add(Me.HistoryButtonPanel)
        Me.Controls.Add(Me.HistoryCaptionLabel)
        Me.Controls.Add(Me.ExcludedButtonPanel)
        Me.Controls.Add(Me.ExcludedList)
        Me.Controls.Add(Me.ExcludedNoteLabel)
        Me.Controls.Add(Me.ExcludedCaptionLabel)
        Me.Controls.Add(Me.HiddenButtonPanel)
        Me.Controls.Add(Me.HiddenList)
        Me.Controls.Add(Me.HiddenCaptionLabel)
        Me.Controls.Add(Me.TreeNoteLabel)
        Me.Controls.Add(Me.ExpandTreeCheckBox)
        Me.Controls.Add(Me.TreeCaptionLabel)
        Me.Controls.Add(Me.CountNoteLabel)
        Me.Controls.Add(Me.RecentPanel)
        Me.Controls.Add(Me.RecentSidebarCheckBox)
        Me.Controls.Add(Me.RecentCaptionLabel)
        Me.Controls.Add(Me.FrequentNoteLabel)
        Me.Controls.Add(Me.FrequentPanel)
        Me.Controls.Add(Me.FrequentSidebarCheckBox)
        Me.Controls.Add(Me.FrequentCaptionLabel)
        Me.Controls.Add(Me.PageNoteLabel)
        Me.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.Name = "QuickAccessSettingsPage"
        Me.Size = New System.Drawing.Size(600, 905)
        Me.FrequentPanel.ResumeLayout(False)
        Me.FrequentPanel.PerformLayout()
        CType(Me.FrequentCountUpDown, System.ComponentModel.ISupportInitialize).EndInit()
        CType(Me.HalfLifeUpDown, System.ComponentModel.ISupportInitialize).EndInit()
        Me.RecentPanel.ResumeLayout(False)
        Me.RecentPanel.PerformLayout()
        CType(Me.RecentCountUpDown, System.ComponentModel.ISupportInitialize).EndInit()
        Me.HiddenButtonPanel.ResumeLayout(False)
        Me.HiddenButtonPanel.PerformLayout()
        Me.ExcludedButtonPanel.ResumeLayout(False)
        Me.ExcludedButtonPanel.PerformLayout()
        Me.HistoryButtonPanel.ResumeLayout(False)
        Me.HistoryButtonPanel.PerformLayout()
        Me.ResumeLayout(False)
        Me.PerformLayout()

    End Sub

    Friend WithEvents FrequentCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents FrequentPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents FrequentCountLabel As System.Windows.Forms.Label
    Friend WithEvents FrequentCountUpDown As System.Windows.Forms.NumericUpDown
    Friend WithEvents FrequentCountUnitLabel As System.Windows.Forms.Label
    Friend WithEvents HalfLifeLabel As System.Windows.Forms.Label
    Friend WithEvents HalfLifeUpDown As System.Windows.Forms.NumericUpDown
    Friend WithEvents HalfLifeUnitLabel As System.Windows.Forms.Label
    Friend WithEvents FrequentKindLabel As System.Windows.Forms.Label
    Friend WithEvents FrequentKindComboBox As System.Windows.Forms.ComboBox
    Friend WithEvents FrequentNoteLabel As System.Windows.Forms.Label
    Friend WithEvents RecentCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents RecentPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents RecentCountLabel As System.Windows.Forms.Label
    Friend WithEvents RecentCountUpDown As System.Windows.Forms.NumericUpDown
    Friend WithEvents RecentCountUnitLabel As System.Windows.Forms.Label
    Friend WithEvents RecentKindLabel As System.Windows.Forms.Label
    Friend WithEvents RecentKindComboBox As System.Windows.Forms.ComboBox
    Friend WithEvents CountNoteLabel As System.Windows.Forms.Label
    Friend WithEvents HiddenCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents HiddenList As System.Windows.Forms.ListBox
    Friend WithEvents HiddenButtonPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents RestoreHiddenButton As System.Windows.Forms.Button
    Friend WithEvents HiddenStatusLabel As System.Windows.Forms.Label
    Friend WithEvents ExcludedCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents ExcludedNoteLabel As System.Windows.Forms.Label
    Friend WithEvents ExcludedList As System.Windows.Forms.ListBox
    Friend WithEvents ExcludedButtonPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents ExcludedPathTextBox As System.Windows.Forms.TextBox
    Friend WithEvents BrowseExcludedButton As System.Windows.Forms.Button
    Friend WithEvents AddExcludedButton As System.Windows.Forms.Button
    Friend WithEvents RemoveExcludedButton As System.Windows.Forms.Button
    Friend WithEvents HistoryCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents HistoryButtonPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents ClearHistoryButton As System.Windows.Forms.Button
    Friend WithEvents HistoryNoteLabel As System.Windows.Forms.Label
    Friend WithEvents PageNoteLabel As System.Windows.Forms.Label
    Friend WithEvents TreeCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents ExpandTreeCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents TreeNoteLabel As System.Windows.Forms.Label
    Friend WithEvents FrequentSidebarCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents RecentSidebarCheckBox As System.Windows.Forms.CheckBox
End Class
