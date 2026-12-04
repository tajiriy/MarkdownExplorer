<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class SearchSettingsPage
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
        Me.ModeCaptionLabel = New System.Windows.Forms.Label()
        Me.ModePanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.ModeComboBox = New System.Windows.Forms.ComboBox()
        Me.ModeNoteLabel = New System.Windows.Forms.Label()
        Me.LimitCaptionLabel = New System.Windows.Forms.Label()
        Me.LimitPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.LimitUpDown = New System.Windows.Forms.NumericUpDown()
        Me.LimitUnitLabel = New System.Windows.Forms.Label()
        Me.FuzzyCaptionLabel = New System.Windows.Forms.Label()
        Me.FuzzyCheckBox = New System.Windows.Forms.CheckBox()
        Me.FuzzyNoteLabel = New System.Windows.Forms.Label()
        Me.KanaCaptionLabel = New System.Windows.Forms.Label()
        Me.KanaCheckBox = New System.Windows.Forms.CheckBox()
        Me.KanaNoteLabel = New System.Windows.Forms.Label()
        Me.ModePanel.SuspendLayout()
        Me.LimitPanel.SuspendLayout()
        CType(Me.LimitUpDown, System.ComponentModel.ISupportInitialize).BeginInit()
        Me.SuspendLayout()
        '
        'ModeCaptionLabel
        '
        Me.ModeCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ModeCaptionLabel.Font = New System.Drawing.Font("Yu Gothic UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.ModeCaptionLabel.Location = New System.Drawing.Point(0, 0)
        Me.ModeCaptionLabel.Name = "ModeCaptionLabel"
        Me.ModeCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.ModeCaptionLabel.TabIndex = 0
        Me.ModeCaptionLabel.Text = "起動時のモード"
        '
        'ModePanel
        '
        Me.ModePanel.AutoSize = True
        Me.ModePanel.Controls.Add(Me.ModeComboBox)
        Me.ModePanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ModePanel.Location = New System.Drawing.Point(0, 24)
        Me.ModePanel.Name = "ModePanel"
        Me.ModePanel.Size = New System.Drawing.Size(600, 29)
        Me.ModePanel.TabIndex = 1
        '
        'ModeComboBox
        '
        Me.ModeComboBox.AccessibleName = "起動時のモード"
        Me.ModeComboBox.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList
        Me.ModeComboBox.FormattingEnabled = True
        Me.ModeComboBox.Items.AddRange(New Object() {"前回のモード", "すべて", "フォルダ", "ファイル", "Markdown", "本文"})
        Me.ModeComboBox.Location = New System.Drawing.Point(3, 3)
        Me.ModeComboBox.Name = "ModeComboBox"
        Me.ModeComboBox.Size = New System.Drawing.Size(200, 23)
        Me.ModeComboBox.TabIndex = 0
        '
        'ModeNoteLabel
        '
        Me.ModeNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ModeNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.ModeNoteLabel.Location = New System.Drawing.Point(0, 53)
        Me.ModeNoteLabel.Name = "ModeNoteLabel"
        Me.ModeNoteLabel.Size = New System.Drawing.Size(600, 44)
        Me.ModeNoteLabel.TabIndex = 2
        Me.ModeNoteLabel.Text = "新しく開くエクスプローラウィンドウの検索モードです。「前回のモード」なら、最後に使ったモードから始めます。"
        '
        'LimitCaptionLabel
        '
        Me.LimitCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.LimitCaptionLabel.Font = New System.Drawing.Font("Yu Gothic UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.LimitCaptionLabel.Location = New System.Drawing.Point(0, 97)
        Me.LimitCaptionLabel.Name = "LimitCaptionLabel"
        Me.LimitCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.LimitCaptionLabel.TabIndex = 3
        Me.LimitCaptionLabel.Text = "最大表示件数"
        '
        'LimitPanel
        '
        Me.LimitPanel.AutoSize = True
        Me.LimitPanel.Controls.Add(Me.LimitUpDown)
        Me.LimitPanel.Controls.Add(Me.LimitUnitLabel)
        Me.LimitPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.LimitPanel.Location = New System.Drawing.Point(0, 121)
        Me.LimitPanel.Name = "LimitPanel"
        Me.LimitPanel.Padding = New System.Windows.Forms.Padding(0, 0, 0, 12)
        Me.LimitPanel.Size = New System.Drawing.Size(600, 41)
        Me.LimitPanel.TabIndex = 4
        '
        'LimitUpDown
        '
        Me.LimitUpDown.AccessibleName = "最大表示件数"
        Me.LimitUpDown.Increment = New Decimal(New Integer() {100, 0, 0, 0})
        Me.LimitUpDown.Location = New System.Drawing.Point(3, 3)
        Me.LimitUpDown.Maximum = New Decimal(New Integer() {10000, 0, 0, 0})
        Me.LimitUpDown.Minimum = New Decimal(New Integer() {100, 0, 0, 0})
        Me.LimitUpDown.Name = "LimitUpDown"
        Me.LimitUpDown.Size = New System.Drawing.Size(100, 23)
        Me.LimitUpDown.TabIndex = 0
        Me.LimitUpDown.ThousandsSeparator = True
        Me.LimitUpDown.Value = New Decimal(New Integer() {1000, 0, 0, 0})
        '
        'LimitUnitLabel
        '
        Me.LimitUnitLabel.AutoSize = True
        Me.LimitUnitLabel.Location = New System.Drawing.Point(109, 0)
        Me.LimitUnitLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.LimitUnitLabel.MinimumSize = New System.Drawing.Size(0, 29)
        Me.LimitUnitLabel.Name = "LimitUnitLabel"
        Me.LimitUnitLabel.Size = New System.Drawing.Size(305, 29)
        Me.LimitUnitLabel.TabIndex = 1
        Me.LimitUnitLabel.Text = "件（100〜10,000。名前検索と本文検索の結果に効く）"
        Me.LimitUnitLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'FuzzyCaptionLabel
        '
        Me.FuzzyCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.FuzzyCaptionLabel.Font = New System.Drawing.Font("Yu Gothic UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.FuzzyCaptionLabel.Location = New System.Drawing.Point(0, 162)
        Me.FuzzyCaptionLabel.Name = "FuzzyCaptionLabel"
        Me.FuzzyCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.FuzzyCaptionLabel.TabIndex = 5
        Me.FuzzyCaptionLabel.Text = "あいまい検索"
        '
        'FuzzyCheckBox
        '
        Me.FuzzyCheckBox.Dock = System.Windows.Forms.DockStyle.Top
        Me.FuzzyCheckBox.Location = New System.Drawing.Point(0, 186)
        Me.FuzzyCheckBox.Name = "FuzzyCheckBox"
        Me.FuzzyCheckBox.Padding = New System.Windows.Forms.Padding(3, 0, 0, 0)
        Me.FuzzyCheckBox.Size = New System.Drawing.Size(600, 24)
        Me.FuzzyCheckBox.TabIndex = 6
        Me.FuzzyCheckBox.Text = "あいまい検索を使う"
        Me.FuzzyCheckBox.UseVisualStyleBackColor = True
        '
        'FuzzyNoteLabel
        '
        Me.FuzzyNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.FuzzyNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.FuzzyNoteLabel.Location = New System.Drawing.Point(0, 210)
        Me.FuzzyNoteLabel.Name = "FuzzyNoteLabel"
        Me.FuzzyNoteLabel.Size = New System.Drawing.Size(600, 44)
        Me.FuzzyNoteLabel.TabIndex = 7
        Me.FuzzyNoteLabel.Text = "名前の語が 3 文字以上のとき、語の文字を飛び飛びに順番どおり含む名前も、部分一致の下に区切って出します（例: mdexp で MarkdownExplorer）。"
        '
        'KanaCaptionLabel
        '
        Me.KanaCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.KanaCaptionLabel.Font = New System.Drawing.Font("Yu Gothic UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.KanaCaptionLabel.Location = New System.Drawing.Point(0, 254)
        Me.KanaCaptionLabel.Name = "KanaCaptionLabel"
        Me.KanaCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.KanaCaptionLabel.TabIndex = 8
        Me.KanaCaptionLabel.Text = "ひらがなとカタカナ"
        '
        'KanaCheckBox
        '
        Me.KanaCheckBox.Dock = System.Windows.Forms.DockStyle.Top
        Me.KanaCheckBox.Location = New System.Drawing.Point(0, 278)
        Me.KanaCheckBox.Name = "KanaCheckBox"
        Me.KanaCheckBox.Padding = New System.Windows.Forms.Padding(3, 0, 0, 0)
        Me.KanaCheckBox.Size = New System.Drawing.Size(600, 24)
        Me.KanaCheckBox.TabIndex = 9
        Me.KanaCheckBox.Text = "ひらがなとカタカナを区別しない"
        Me.KanaCheckBox.UseVisualStyleBackColor = True
        '
        'KanaNoteLabel
        '
        Me.KanaNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.KanaNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.KanaNoteLabel.Location = New System.Drawing.Point(0, 302)
        Me.KanaNoteLabel.Name = "KanaNoteLabel"
        Me.KanaNoteLabel.Size = New System.Drawing.Size(600, 44)
        Me.KanaNoteLabel.TabIndex = 10
        Me.KanaNoteLabel.Text = "名前検索と本文検索の両方に効きます。変えると、名前の索引の検索用の名前を作り直します（索引が大きいと数秒かかります）。"
        '
        'SearchSettingsPage
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.AutoScroll = True
        Me.Controls.Add(Me.KanaNoteLabel)
        Me.Controls.Add(Me.KanaCheckBox)
        Me.Controls.Add(Me.KanaCaptionLabel)
        Me.Controls.Add(Me.FuzzyNoteLabel)
        Me.Controls.Add(Me.FuzzyCheckBox)
        Me.Controls.Add(Me.FuzzyCaptionLabel)
        Me.Controls.Add(Me.LimitPanel)
        Me.Controls.Add(Me.LimitCaptionLabel)
        Me.Controls.Add(Me.ModeNoteLabel)
        Me.Controls.Add(Me.ModePanel)
        Me.Controls.Add(Me.ModeCaptionLabel)
        Me.Font = New System.Drawing.Font("Yu Gothic UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.Name = "SearchSettingsPage"
        Me.Size = New System.Drawing.Size(600, 420)
        Me.ModePanel.ResumeLayout(False)
        Me.LimitPanel.ResumeLayout(False)
        Me.LimitPanel.PerformLayout()
        CType(Me.LimitUpDown, System.ComponentModel.ISupportInitialize).EndInit()
        Me.ResumeLayout(False)
        Me.PerformLayout()

    End Sub

    Friend WithEvents ModeCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents ModePanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents ModeComboBox As System.Windows.Forms.ComboBox
    Friend WithEvents ModeNoteLabel As System.Windows.Forms.Label
    Friend WithEvents LimitCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents LimitPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents LimitUpDown As System.Windows.Forms.NumericUpDown
    Friend WithEvents LimitUnitLabel As System.Windows.Forms.Label
    Friend WithEvents FuzzyCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents FuzzyCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents FuzzyNoteLabel As System.Windows.Forms.Label
    Friend WithEvents KanaCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents KanaCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents KanaNoteLabel As System.Windows.Forms.Label
End Class
