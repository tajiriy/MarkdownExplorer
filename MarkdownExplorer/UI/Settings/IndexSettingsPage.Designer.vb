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
        Me.AddPathTextBox = New System.Windows.Forms.TextBox()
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
        Me.AddPanel.SuspendLayout()
        Me.RootButtonsPanel.SuspendLayout()
        Me.RootEditorGroup.SuspendLayout()
        CType(Me.DepthUpDown, System.ComponentModel.ISupportInitialize).BeginInit()
        CType(Me.IntervalUpDown, System.ComponentModel.ISupportInitialize).BeginInit()
        Me.SuspendLayout()
        '
        'RootsLabel
        '
        Me.RootsLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.RootsLabel.Location = New System.Drawing.Point(0, 0)
        Me.RootsLabel.Name = "RootsLabel"
        Me.RootsLabel.Size = New System.Drawing.Size(600, 24)
        Me.RootsLabel.TabIndex = 0
        Me.RootsLabel.Text = "ルート（索引するフォルダ・ドライブ。チェックを外すと無効）"
        '
        'AddPanel
        '
        Me.AddPanel.Controls.Add(Me.AddPathTextBox)
        Me.AddPanel.Controls.Add(Me.BrowseButton)
        Me.AddPanel.Controls.Add(Me.AddRootButton)
        Me.AddPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.AddPanel.Location = New System.Drawing.Point(0, 24)
        Me.AddPanel.Name = "AddPanel"
        Me.AddPanel.Size = New System.Drawing.Size(600, 34)
        Me.AddPanel.TabIndex = 1
        '
        'AddPathTextBox
        '
        Me.AddPathTextBox.AccessibleName = "追加するルートのパス"
        Me.AddPathTextBox.Anchor = CType(((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Left) _
            Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.AddPathTextBox.Location = New System.Drawing.Point(0, 4)
        Me.AddPathTextBox.Name = "AddPathTextBox"
        Me.AddPathTextBox.Size = New System.Drawing.Size(400, 23)
        Me.AddPathTextBox.TabIndex = 0
        '
        'BrowseButton
        '
        Me.BrowseButton.Anchor = CType((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.BrowseButton.Location = New System.Drawing.Point(406, 2)
        Me.BrowseButton.Name = "BrowseButton"
        Me.BrowseButton.Size = New System.Drawing.Size(92, 27)
        Me.BrowseButton.TabIndex = 1
        Me.BrowseButton.Text = "参照..."
        Me.BrowseButton.UseVisualStyleBackColor = True
        '
        'AddRootButton
        '
        Me.AddRootButton.Anchor = CType((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.AddRootButton.Location = New System.Drawing.Point(504, 2)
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
        Me.RootList.Location = New System.Drawing.Point(0, 58)
        Me.RootList.MultiSelect = False
        Me.RootList.Name = "RootList"
        Me.RootList.ShowItemToolTips = True
        Me.RootList.Size = New System.Drawing.Size(600, 166)
        Me.RootList.TabIndex = 2
        Me.RootList.UseCompatibleStateImageBehavior = False
        Me.RootList.View = System.Windows.Forms.View.Details
        '
        'PathColumn
        '
        Me.PathColumn.Text = "パス"
        Me.PathColumn.Width = 190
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
        Me.RootButtonsPanel.Dock = System.Windows.Forms.DockStyle.Bottom
        Me.RootButtonsPanel.Location = New System.Drawing.Point(0, 224)
        Me.RootButtonsPanel.Name = "RootButtonsPanel"
        Me.RootButtonsPanel.Size = New System.Drawing.Size(600, 36)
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
        Me.RootEditorGroup.Location = New System.Drawing.Point(0, 260)
        Me.RootEditorGroup.Name = "RootEditorGroup"
        Me.RootEditorGroup.Size = New System.Drawing.Size(600, 160)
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
        Me.FullTextCheckBox.Enabled = False
        Me.FullTextCheckBox.Location = New System.Drawing.Point(300, 92)
        Me.FullTextCheckBox.Name = "FullTextCheckBox"
        Me.FullTextCheckBox.Size = New System.Drawing.Size(210, 19)
        Me.FullTextCheckBox.TabIndex = 9
        Me.FullTextCheckBox.Text = "Markdown の本文を索引する（まだ使えません）"
        Me.FullTextCheckBox.UseVisualStyleBackColor = True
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
        Me.Controls.Add(Me.RootList)
        Me.Controls.Add(Me.RootButtonsPanel)
        Me.Controls.Add(Me.RootEditorGroup)
        Me.Controls.Add(Me.AddPanel)
        Me.Controls.Add(Me.RootsLabel)
        Me.Font = New System.Drawing.Font("Yu Gothic UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.Name = "IndexSettingsPage"
        Me.Size = New System.Drawing.Size(600, 420)
        Me.AddPanel.ResumeLayout(False)
        Me.AddPanel.PerformLayout()
        Me.RootButtonsPanel.ResumeLayout(False)
        Me.RootEditorGroup.ResumeLayout(False)
        Me.RootEditorGroup.PerformLayout()
        CType(Me.DepthUpDown, System.ComponentModel.ISupportInitialize).EndInit()
        CType(Me.IntervalUpDown, System.ComponentModel.ISupportInitialize).EndInit()
        Me.ResumeLayout(False)

    End Sub

    Friend WithEvents RootsLabel As System.Windows.Forms.Label
    Friend WithEvents AddPanel As System.Windows.Forms.Panel
    Friend WithEvents AddPathTextBox As System.Windows.Forms.TextBox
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
End Class
