<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class ViewerSettingsPage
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
        Me.StyleCaptionLabel = New System.Windows.Forms.Label()
        Me.StylePanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.StyleComboBox = New System.Windows.Forms.ComboBox()
        Me.StyleNoteLabel = New System.Windows.Forms.Label()
        Me.ThemeCaptionLabel = New System.Windows.Forms.Label()
        Me.ThemePanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.ThemeComboBox = New System.Windows.Forms.ComboBox()
        Me.ThemeNoteLabel = New System.Windows.Forms.Label()
        Me.CssCaptionLabel = New System.Windows.Forms.Label()
        Me.CssPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.CssPathTextBox = New System.Windows.Forms.TextBox()
        Me.BrowseCssButton = New System.Windows.Forms.Button()
        Me.CssNoteLabel = New System.Windows.Forms.Label()
        Me.FontCaptionLabel = New System.Windows.Forms.Label()
        Me.FontPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.FontLabel = New System.Windows.Forms.Label()
        Me.FontComboBox = New System.Windows.Forms.ComboBox()
        Me.SizeCheckBox = New System.Windows.Forms.CheckBox()
        Me.SizeUpDown = New System.Windows.Forms.NumericUpDown()
        Me.SizeUnitLabel = New System.Windows.Forms.Label()
        Me.FontSampleLabel = New System.Windows.Forms.Label()
        Me.FontNoteLabel = New System.Windows.Forms.Label()
        Me.LineBreaksCaptionLabel = New System.Windows.Forms.Label()
        Me.LineBreaksCheckBox = New System.Windows.Forms.CheckBox()
        Me.LineBreaksNoteLabel = New System.Windows.Forms.Label()
        Me.ImagesCaptionLabel = New System.Windows.Forms.Label()
        Me.ImagesCheckBox = New System.Windows.Forms.CheckBox()
        Me.ImagesNoteLabel = New System.Windows.Forms.Label()
        Me.StylePanel.SuspendLayout()
        Me.ThemePanel.SuspendLayout()
        Me.CssPanel.SuspendLayout()
        Me.FontPanel.SuspendLayout()
        CType(Me.SizeUpDown, System.ComponentModel.ISupportInitialize).BeginInit()
        Me.SuspendLayout()
        '
        'StyleCaptionLabel
        '
        Me.StyleCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.StyleCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.StyleCaptionLabel.Location = New System.Drawing.Point(0, 0)
        Me.StyleCaptionLabel.Name = "StyleCaptionLabel"
        Me.StyleCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.StyleCaptionLabel.TabIndex = 0
        Me.StyleCaptionLabel.Text = "スタイル"
        '
        'StylePanel
        '
        Me.StylePanel.AutoSize = True
        Me.StylePanel.Controls.Add(Me.StyleComboBox)
        Me.StylePanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.StylePanel.Location = New System.Drawing.Point(0, 24)
        Me.StylePanel.Name = "StylePanel"
        Me.StylePanel.Size = New System.Drawing.Size(600, 29)
        Me.StylePanel.TabIndex = 1
        '
        'StyleComboBox
        '
        Me.StyleComboBox.AccessibleName = "スタイル"
        Me.StyleComboBox.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList
        Me.StyleComboBox.FormattingEnabled = True
        Me.StyleComboBox.Items.AddRange(New Object() {"読みやすさ重視", "GitHub"})
        Me.StyleComboBox.Location = New System.Drawing.Point(3, 3)
        Me.StyleComboBox.Name = "StyleComboBox"
        Me.StyleComboBox.Size = New System.Drawing.Size(200, 23)
        Me.StyleComboBox.TabIndex = 0
        '
        'StyleNoteLabel
        '
        Me.StyleNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.StyleNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.StyleNoteLabel.Location = New System.Drawing.Point(0, 53)
        Me.StyleNoteLabel.Name = "StyleNoteLabel"
        Me.StyleNoteLabel.Size = New System.Drawing.Size(600, 40)
        Me.StyleNoteLabel.TabIndex = 2
        Me.StyleNoteLabel.Text = "プレビューとビューワの本文の見た目です。読みやすさ重視は、読むための字体（BIZ UDPゴシック）と広めの行間で、ビューワでは 1 行の長さを抑えます。GitHub は GitHub と同じ見た目です。"
        '
        'ThemeCaptionLabel
        '
        Me.ThemeCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ThemeCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.ThemeCaptionLabel.Location = New System.Drawing.Point(0, 93)
        Me.ThemeCaptionLabel.Name = "ThemeCaptionLabel"
        Me.ThemeCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.ThemeCaptionLabel.TabIndex = 3
        Me.ThemeCaptionLabel.Text = "配色"
        '
        'ThemePanel
        '
        Me.ThemePanel.AutoSize = True
        Me.ThemePanel.Controls.Add(Me.ThemeComboBox)
        Me.ThemePanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ThemePanel.Location = New System.Drawing.Point(0, 117)
        Me.ThemePanel.Name = "ThemePanel"
        Me.ThemePanel.Size = New System.Drawing.Size(600, 29)
        Me.ThemePanel.TabIndex = 4
        '
        'ThemeComboBox
        '
        Me.ThemeComboBox.AccessibleName = "配色"
        Me.ThemeComboBox.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList
        Me.ThemeComboBox.FormattingEnabled = True
        Me.ThemeComboBox.Items.AddRange(New Object() {"OS の設定に従う", "ライト", "ダーク"})
        Me.ThemeComboBox.Location = New System.Drawing.Point(3, 3)
        Me.ThemeComboBox.Name = "ThemeComboBox"
        Me.ThemeComboBox.Size = New System.Drawing.Size(200, 23)
        Me.ThemeComboBox.TabIndex = 0
        '
        'ThemeNoteLabel
        '
        Me.ThemeNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ThemeNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.ThemeNoteLabel.Location = New System.Drawing.Point(0, 146)
        Me.ThemeNoteLabel.Name = "ThemeNoteLabel"
        Me.ThemeNoteLabel.Size = New System.Drawing.Size(600, 28)
        Me.ThemeNoteLabel.TabIndex = 5
        Me.ThemeNoteLabel.Text = "プレビューとビューワの本文の配色です（ビューワの［配色］でも変えられます）。"
        '
        'CssCaptionLabel
        '
        Me.CssCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.CssCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.CssCaptionLabel.Location = New System.Drawing.Point(0, 174)
        Me.CssCaptionLabel.Name = "CssCaptionLabel"
        Me.CssCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.CssCaptionLabel.TabIndex = 6
        Me.CssCaptionLabel.Text = "独自 CSS"
        '
        'CssPanel
        '
        Me.CssPanel.AutoSize = True
        Me.CssPanel.Controls.Add(Me.CssPathTextBox)
        Me.CssPanel.Controls.Add(Me.BrowseCssButton)
        Me.CssPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.CssPanel.Location = New System.Drawing.Point(0, 198)
        Me.CssPanel.Name = "CssPanel"
        Me.CssPanel.Size = New System.Drawing.Size(600, 35)
        Me.CssPanel.TabIndex = 7
        '
        'CssPathTextBox
        '
        Me.CssPathTextBox.AccessibleName = "独自 CSS のファイル"
        Me.CssPathTextBox.Location = New System.Drawing.Point(3, 6)
        Me.CssPathTextBox.Margin = New System.Windows.Forms.Padding(3, 6, 3, 3)
        Me.CssPathTextBox.Name = "CssPathTextBox"
        Me.CssPathTextBox.Size = New System.Drawing.Size(420, 23)
        Me.CssPathTextBox.TabIndex = 0
        '
        'BrowseCssButton
        '
        Me.BrowseCssButton.AutoSize = True
        Me.BrowseCssButton.Location = New System.Drawing.Point(429, 3)
        Me.BrowseCssButton.MinimumSize = New System.Drawing.Size(80, 29)
        Me.BrowseCssButton.Name = "BrowseCssButton"
        Me.BrowseCssButton.Size = New System.Drawing.Size(80, 29)
        Me.BrowseCssButton.TabIndex = 1
        Me.BrowseCssButton.Text = "参照..."
        Me.BrowseCssButton.UseVisualStyleBackColor = True
        '
        'CssNoteLabel
        '
        Me.CssNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.CssNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.CssNoteLabel.Location = New System.Drawing.Point(0, 233)
        Me.CssNoteLabel.Name = "CssNoteLabel"
        Me.CssNoteLabel.Size = New System.Drawing.Size(600, 40)
        Me.CssNoteLabel.TabIndex = 8
        Me.CssNoteLabel.Text = "プレビューとビューワの本文に足す CSS のファイルです（ページの CSS の後に入れるので、上書きできます）。空なら使いません。外部の読み込みは止めます。"
        '
        'FontCaptionLabel
        '
        Me.FontCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.FontCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.FontCaptionLabel.Location = New System.Drawing.Point(0, 273)
        Me.FontCaptionLabel.Name = "FontCaptionLabel"
        Me.FontCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.FontCaptionLabel.TabIndex = 9
        Me.FontCaptionLabel.Text = "ビューワの文字"
        '
        'FontPanel
        '
        Me.FontPanel.AutoSize = True
        Me.FontPanel.Controls.Add(Me.FontLabel)
        Me.FontPanel.Controls.Add(Me.FontComboBox)
        Me.FontPanel.Controls.Add(Me.SizeCheckBox)
        Me.FontPanel.Controls.Add(Me.SizeUpDown)
        Me.FontPanel.Controls.Add(Me.SizeUnitLabel)
        Me.FontPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.FontPanel.Location = New System.Drawing.Point(0, 297)
        Me.FontPanel.Name = "FontPanel"
        Me.FontPanel.Size = New System.Drawing.Size(600, 32)
        Me.FontPanel.TabIndex = 10
        '
        'FontLabel
        '
        Me.FontLabel.AutoSize = True
        Me.FontLabel.Location = New System.Drawing.Point(3, 0)
        Me.FontLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.FontLabel.MinimumSize = New System.Drawing.Size(0, 32)
        Me.FontLabel.Name = "FontLabel"
        Me.FontLabel.Size = New System.Drawing.Size(48, 32)
        Me.FontLabel.TabIndex = 0
        Me.FontLabel.Text = "フォント"
        Me.FontLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'FontComboBox
        '
        Me.FontComboBox.AccessibleName = "ビューワのフォントの名前"
        Me.FontComboBox.AutoCompleteMode = System.Windows.Forms.AutoCompleteMode.SuggestAppend
        Me.FontComboBox.AutoCompleteSource = System.Windows.Forms.AutoCompleteSource.ListItems
        Me.FontComboBox.DropDownWidth = 280
        Me.FontComboBox.FormattingEnabled = True
        Me.FontComboBox.Location = New System.Drawing.Point(57, 5)
        Me.FontComboBox.Margin = New System.Windows.Forms.Padding(3, 5, 3, 3)
        Me.FontComboBox.Name = "FontComboBox"
        Me.FontComboBox.Size = New System.Drawing.Size(200, 23)
        Me.FontComboBox.TabIndex = 1
        '
        'SizeCheckBox
        '
        Me.SizeCheckBox.AutoSize = True
        Me.SizeCheckBox.Location = New System.Drawing.Point(284, 3)
        Me.SizeCheckBox.Margin = New System.Windows.Forms.Padding(24, 3, 3, 3)
        Me.SizeCheckBox.MinimumSize = New System.Drawing.Size(0, 26)
        Me.SizeCheckBox.Name = "SizeCheckBox"
        Me.SizeCheckBox.Size = New System.Drawing.Size(80, 26)
        Me.SizeCheckBox.TabIndex = 2
        Me.SizeCheckBox.Text = "文字サイズ"
        Me.SizeCheckBox.UseVisualStyleBackColor = True
        '
        'SizeUpDown
        '
        Me.SizeUpDown.AccessibleName = "ビューワの文字サイズ（px）"
        Me.SizeUpDown.Enabled = False
        Me.SizeUpDown.Location = New System.Drawing.Point(370, 5)
        Me.SizeUpDown.Margin = New System.Windows.Forms.Padding(3, 5, 3, 3)
        Me.SizeUpDown.Maximum = New Decimal(New Integer() {72, 0, 0, 0})
        Me.SizeUpDown.Minimum = New Decimal(New Integer() {8, 0, 0, 0})
        Me.SizeUpDown.Name = "SizeUpDown"
        Me.SizeUpDown.Size = New System.Drawing.Size(60, 23)
        Me.SizeUpDown.TabIndex = 3
        Me.SizeUpDown.Value = New Decimal(New Integer() {16, 0, 0, 0})
        '
        'SizeUnitLabel
        '
        Me.SizeUnitLabel.AutoSize = True
        Me.SizeUnitLabel.Location = New System.Drawing.Point(436, 0)
        Me.SizeUnitLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.SizeUnitLabel.MinimumSize = New System.Drawing.Size(0, 32)
        Me.SizeUnitLabel.Name = "SizeUnitLabel"
        Me.SizeUnitLabel.Size = New System.Drawing.Size(130, 32)
        Me.SizeUnitLabel.TabIndex = 4
        Me.SizeUnitLabel.Text = "px（8〜72。既定 16）"
        Me.SizeUnitLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'FontSampleLabel
        '
        Me.FontSampleLabel.AutoSize = True
        Me.FontSampleLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.FontSampleLabel.Location = New System.Drawing.Point(0, 329)
        Me.FontSampleLabel.Name = "FontSampleLabel"
        Me.FontSampleLabel.Padding = New System.Windows.Forms.Padding(3, 4, 3, 6)
        Me.FontSampleLabel.Size = New System.Drawing.Size(600, 25)
        Me.FontSampleLabel.TabIndex = 11
        Me.FontSampleLabel.Text = "あいうえお 漢字 ABC abc 123"
        '
        'FontNoteLabel
        '
        Me.FontNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.FontNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.FontNoteLabel.Location = New System.Drawing.Point(0, 354)
        Me.FontNoteLabel.Name = "FontNoteLabel"
        Me.FontNoteLabel.Size = New System.Drawing.Size(600, 40)
        Me.FontNoteLabel.TabIndex = 12
        Me.FontNoteLabel.Text = "一覧から選ぶか、名前を 1 つ打ちます（例: Meiryo UI）。空なら既定。ないフォントのときはゴシック体で出します。ビューワだけに効きます（プレビューは既定のまま）。"
        '
        'LineBreaksCaptionLabel
        '
        Me.LineBreaksCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.LineBreaksCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.LineBreaksCaptionLabel.Location = New System.Drawing.Point(0, 369)
        Me.LineBreaksCaptionLabel.Name = "LineBreaksCaptionLabel"
        Me.LineBreaksCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.LineBreaksCaptionLabel.TabIndex = 13
        Me.LineBreaksCaptionLabel.Text = "改行の扱い"
        '
        'LineBreaksCheckBox
        '
        Me.LineBreaksCheckBox.Dock = System.Windows.Forms.DockStyle.Top
        Me.LineBreaksCheckBox.Location = New System.Drawing.Point(0, 393)
        Me.LineBreaksCheckBox.Name = "LineBreaksCheckBox"
        Me.LineBreaksCheckBox.Padding = New System.Windows.Forms.Padding(3, 0, 0, 0)
        Me.LineBreaksCheckBox.Size = New System.Drawing.Size(600, 24)
        Me.LineBreaksCheckBox.TabIndex = 14
        Me.LineBreaksCheckBox.Text = "改行をそのまま改行として表示する"
        Me.LineBreaksCheckBox.UseVisualStyleBackColor = True
        '
        'LineBreaksNoteLabel
        '
        Me.LineBreaksNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.LineBreaksNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.LineBreaksNoteLabel.Location = New System.Drawing.Point(0, 417)
        Me.LineBreaksNoteLabel.Name = "LineBreaksNoteLabel"
        Me.LineBreaksNoteLabel.Size = New System.Drawing.Size(600, 40)
        Me.LineBreaksNoteLabel.TabIndex = 15
        Me.LineBreaksNoteLabel.Text = "オフなら CommonMark のとおり（行末の空白 2 つか「\」で改行し、ただの改行は続けて表示します）。プレビューにも効きます。"
        '
        'ImagesCaptionLabel
        '
        Me.ImagesCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ImagesCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.ImagesCaptionLabel.Location = New System.Drawing.Point(0, 457)
        Me.ImagesCaptionLabel.Name = "ImagesCaptionLabel"
        Me.ImagesCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.ImagesCaptionLabel.TabIndex = 16
        Me.ImagesCaptionLabel.Text = "外部の画像"
        '
        'ImagesCheckBox
        '
        Me.ImagesCheckBox.Dock = System.Windows.Forms.DockStyle.Top
        Me.ImagesCheckBox.Location = New System.Drawing.Point(0, 481)
        Me.ImagesCheckBox.Name = "ImagesCheckBox"
        Me.ImagesCheckBox.Padding = New System.Windows.Forms.Padding(3, 0, 0, 0)
        Me.ImagesCheckBox.Size = New System.Drawing.Size(600, 24)
        Me.ImagesCheckBox.TabIndex = 17
        Me.ImagesCheckBox.Text = "ビューワで、Markdown の中の外部の画像（https）を読み込む"
        Me.ImagesCheckBox.UseVisualStyleBackColor = True
        '
        'ImagesNoteLabel
        '
        Me.ImagesNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ImagesNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.ImagesNoteLabel.Location = New System.Drawing.Point(0, 505)
        Me.ImagesNoteLabel.Name = "ImagesNoteLabel"
        Me.ImagesNoteLabel.Size = New System.Drawing.Size(600, 28)
        Me.ImagesNoteLabel.TabIndex = 18
        Me.ImagesNoteLabel.Text = "プレビューで読み込むかは、プレビューのページで決めます。"
        '
        'ViewerSettingsPage
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.AutoScroll = True
        Me.Controls.Add(Me.ImagesNoteLabel)
        Me.Controls.Add(Me.ImagesCheckBox)
        Me.Controls.Add(Me.ImagesCaptionLabel)
        Me.Controls.Add(Me.LineBreaksNoteLabel)
        Me.Controls.Add(Me.LineBreaksCheckBox)
        Me.Controls.Add(Me.LineBreaksCaptionLabel)
        Me.Controls.Add(Me.FontNoteLabel)
        Me.Controls.Add(Me.FontSampleLabel)
        Me.Controls.Add(Me.FontPanel)
        Me.Controls.Add(Me.FontCaptionLabel)
        Me.Controls.Add(Me.CssNoteLabel)
        Me.Controls.Add(Me.CssPanel)
        Me.Controls.Add(Me.CssCaptionLabel)
        Me.Controls.Add(Me.ThemeNoteLabel)
        Me.Controls.Add(Me.ThemePanel)
        Me.Controls.Add(Me.ThemeCaptionLabel)
        Me.Controls.Add(Me.StyleNoteLabel)
        Me.Controls.Add(Me.StylePanel)
        Me.Controls.Add(Me.StyleCaptionLabel)
        Me.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.Name = "ViewerSettingsPage"
        Me.Size = New System.Drawing.Size(600, 558)
        Me.StylePanel.ResumeLayout(False)
        Me.ThemePanel.ResumeLayout(False)
        Me.CssPanel.ResumeLayout(False)
        Me.CssPanel.PerformLayout()
        Me.FontPanel.ResumeLayout(False)
        Me.FontPanel.PerformLayout()
        CType(Me.SizeUpDown, System.ComponentModel.ISupportInitialize).EndInit()
        Me.ResumeLayout(False)
        Me.PerformLayout()

    End Sub

    Friend WithEvents StyleCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents StylePanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents StyleComboBox As System.Windows.Forms.ComboBox
    Friend WithEvents StyleNoteLabel As System.Windows.Forms.Label
    Friend WithEvents ThemeCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents ThemePanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents ThemeComboBox As System.Windows.Forms.ComboBox
    Friend WithEvents ThemeNoteLabel As System.Windows.Forms.Label
    Friend WithEvents CssCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents CssPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents CssPathTextBox As System.Windows.Forms.TextBox
    Friend WithEvents BrowseCssButton As System.Windows.Forms.Button
    Friend WithEvents CssNoteLabel As System.Windows.Forms.Label
    Friend WithEvents FontCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents FontPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents FontLabel As System.Windows.Forms.Label
    Friend WithEvents FontComboBox As System.Windows.Forms.ComboBox
    Friend WithEvents SizeCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents SizeUpDown As System.Windows.Forms.NumericUpDown
    Friend WithEvents SizeUnitLabel As System.Windows.Forms.Label
    Friend WithEvents FontSampleLabel As System.Windows.Forms.Label
    Friend WithEvents FontNoteLabel As System.Windows.Forms.Label
    Friend WithEvents LineBreaksCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents LineBreaksCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents LineBreaksNoteLabel As System.Windows.Forms.Label
    Friend WithEvents ImagesCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents ImagesCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents ImagesNoteLabel As System.Windows.Forms.Label
End Class
