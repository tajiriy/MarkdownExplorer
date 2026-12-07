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
        Me.UserStyleCaptionLabel = New System.Windows.Forms.Label()
        Me.UserStylePanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.UserStyleComboBox = New System.Windows.Forms.ComboBox()
        Me.AddStyleButton = New System.Windows.Forms.Button()
        Me.EditStyleButton = New System.Windows.Forms.Button()
        Me.StylesFolderPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.StylesFolderLabel = New System.Windows.Forms.Label()
        Me.StylesFolderTextBox = New MarkdownExplorer.CueTextBox()
        Me.BrowseFolderButton = New System.Windows.Forms.Button()
        Me.OpenFolderButton = New System.Windows.Forms.Button()
        Me.UserStyleNoteLabel = New System.Windows.Forms.Label()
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
        Me.UserStylePanel.SuspendLayout()
        Me.StylesFolderPanel.SuspendLayout()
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
        'UserStyleCaptionLabel
        '
        Me.UserStyleCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.UserStyleCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.UserStyleCaptionLabel.Location = New System.Drawing.Point(0, 174)
        Me.UserStyleCaptionLabel.Name = "UserStyleCaptionLabel"
        Me.UserStyleCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.UserStyleCaptionLabel.TabIndex = 6
        Me.UserStyleCaptionLabel.Text = "独自スタイル"
        '
        'UserStylePanel
        '
        Me.UserStylePanel.AutoSize = True
        Me.UserStylePanel.Controls.Add(Me.UserStyleComboBox)
        Me.UserStylePanel.Controls.Add(Me.AddStyleButton)
        Me.UserStylePanel.Controls.Add(Me.EditStyleButton)
        Me.UserStylePanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.UserStylePanel.Location = New System.Drawing.Point(0, 198)
        Me.UserStylePanel.Name = "UserStylePanel"
        Me.UserStylePanel.Size = New System.Drawing.Size(600, 35)
        Me.UserStylePanel.TabIndex = 7
        '
        'UserStyleComboBox
        '
        Me.UserStyleComboBox.AccessibleName = "独自スタイル"
        Me.UserStyleComboBox.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList
        Me.UserStyleComboBox.FormattingEnabled = True
        Me.UserStyleComboBox.Location = New System.Drawing.Point(3, 6)
        Me.UserStyleComboBox.Margin = New System.Windows.Forms.Padding(3, 6, 3, 3)
        Me.UserStyleComboBox.Name = "UserStyleComboBox"
        Me.UserStyleComboBox.Size = New System.Drawing.Size(260, 23)
        Me.UserStyleComboBox.TabIndex = 0
        '
        'AddStyleButton
        '
        Me.AddStyleButton.AutoSize = True
        Me.AddStyleButton.Location = New System.Drawing.Point(269, 3)
        Me.AddStyleButton.MinimumSize = New System.Drawing.Size(80, 29)
        Me.AddStyleButton.Name = "AddStyleButton"
        Me.AddStyleButton.Size = New System.Drawing.Size(80, 29)
        Me.AddStyleButton.TabIndex = 1
        Me.AddStyleButton.Text = "追加..."
        Me.AddStyleButton.UseVisualStyleBackColor = True
        '
        'EditStyleButton
        '
        Me.EditStyleButton.AutoSize = True
        Me.EditStyleButton.Location = New System.Drawing.Point(355, 3)
        Me.EditStyleButton.MinimumSize = New System.Drawing.Size(80, 29)
        Me.EditStyleButton.Name = "EditStyleButton"
        Me.EditStyleButton.Size = New System.Drawing.Size(80, 29)
        Me.EditStyleButton.TabIndex = 2
        Me.EditStyleButton.Text = "編集"
        Me.EditStyleButton.UseVisualStyleBackColor = True
        '
        'StylesFolderPanel
        '
        Me.StylesFolderPanel.AutoSize = True
        Me.StylesFolderPanel.Controls.Add(Me.StylesFolderLabel)
        Me.StylesFolderPanel.Controls.Add(Me.StylesFolderTextBox)
        Me.StylesFolderPanel.Controls.Add(Me.BrowseFolderButton)
        Me.StylesFolderPanel.Controls.Add(Me.OpenFolderButton)
        Me.StylesFolderPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.StylesFolderPanel.Location = New System.Drawing.Point(0, 233)
        Me.StylesFolderPanel.Name = "StylesFolderPanel"
        Me.StylesFolderPanel.Size = New System.Drawing.Size(600, 35)
        Me.StylesFolderPanel.TabIndex = 8
        '
        'StylesFolderLabel
        '
        Me.StylesFolderLabel.AutoSize = True
        Me.StylesFolderLabel.Location = New System.Drawing.Point(3, 0)
        Me.StylesFolderLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.StylesFolderLabel.MinimumSize = New System.Drawing.Size(0, 35)
        Me.StylesFolderLabel.Name = "StylesFolderLabel"
        Me.StylesFolderLabel.Size = New System.Drawing.Size(84, 35)
        Me.StylesFolderLabel.TabIndex = 0
        Me.StylesFolderLabel.Text = "スタイルのフォルダ"
        Me.StylesFolderLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'StylesFolderTextBox
        '
        Me.StylesFolderTextBox.AccessibleName = "スタイルのフォルダ"
        Me.StylesFolderTextBox.CueBanner = "空なら既定（保存先の styles）"
        Me.StylesFolderTextBox.Location = New System.Drawing.Point(93, 6)
        Me.StylesFolderTextBox.Margin = New System.Windows.Forms.Padding(3, 6, 3, 3)
        Me.StylesFolderTextBox.Name = "StylesFolderTextBox"
        Me.StylesFolderTextBox.Size = New System.Drawing.Size(240, 23)
        Me.StylesFolderTextBox.TabIndex = 1
        '
        'BrowseFolderButton
        '
        Me.BrowseFolderButton.AutoSize = True
        Me.BrowseFolderButton.Location = New System.Drawing.Point(339, 3)
        Me.BrowseFolderButton.MinimumSize = New System.Drawing.Size(80, 29)
        Me.BrowseFolderButton.Name = "BrowseFolderButton"
        Me.BrowseFolderButton.Size = New System.Drawing.Size(80, 29)
        Me.BrowseFolderButton.TabIndex = 2
        Me.BrowseFolderButton.Text = "参照..."
        Me.BrowseFolderButton.UseVisualStyleBackColor = True
        '
        'OpenFolderButton
        '
        Me.OpenFolderButton.AutoSize = True
        Me.OpenFolderButton.Location = New System.Drawing.Point(425, 3)
        Me.OpenFolderButton.MinimumSize = New System.Drawing.Size(80, 29)
        Me.OpenFolderButton.Name = "OpenFolderButton"
        Me.OpenFolderButton.Size = New System.Drawing.Size(80, 29)
        Me.OpenFolderButton.TabIndex = 3
        Me.OpenFolderButton.Text = "開く"
        Me.OpenFolderButton.UseVisualStyleBackColor = True
        '
        'UserStyleNoteLabel
        '
        Me.UserStyleNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.UserStyleNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.UserStyleNoteLabel.Location = New System.Drawing.Point(0, 268)
        Me.UserStyleNoteLabel.Name = "UserStyleNoteLabel"
        Me.UserStyleNoteLabel.Size = New System.Drawing.Size(600, 56)
        Me.UserStyleNoteLabel.TabIndex = 9
        Me.UserStyleNoteLabel.Text = "スタイルのフォルダの .css が独自スタイルになり、選んだスタイルの上に重なります（プレビューとビューワ）。フォルダの欄が空なら、既定のフォルダ（保存先の styles）を使います。ファイルを保存すると、すぐ反映されます。「追加...」「編集」「開く」は、適用を待たずにすぐ行います。"
        '
        'FontCaptionLabel
        '
        Me.FontCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.FontCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.FontCaptionLabel.Location = New System.Drawing.Point(0, 273)
        Me.FontCaptionLabel.Name = "FontCaptionLabel"
        Me.FontCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.FontCaptionLabel.TabIndex = 10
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
        Me.FontPanel.TabIndex = 11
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
        Me.FontSampleLabel.TabIndex = 12
        Me.FontSampleLabel.Text = "あいうえお 漢字 ABC abc 123"
        '
        'FontNoteLabel
        '
        Me.FontNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.FontNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.FontNoteLabel.Location = New System.Drawing.Point(0, 354)
        Me.FontNoteLabel.Name = "FontNoteLabel"
        Me.FontNoteLabel.Size = New System.Drawing.Size(600, 40)
        Me.FontNoteLabel.TabIndex = 13
        Me.FontNoteLabel.Text = "一覧から選ぶか、名前を 1 つ打ちます（例: Meiryo UI）。空なら既定。ないフォントのときはゴシック体で出します。ビューワだけに効きます（プレビューは既定のまま）。"
        '
        'LineBreaksCaptionLabel
        '
        Me.LineBreaksCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.LineBreaksCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.LineBreaksCaptionLabel.Location = New System.Drawing.Point(0, 369)
        Me.LineBreaksCaptionLabel.Name = "LineBreaksCaptionLabel"
        Me.LineBreaksCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.LineBreaksCaptionLabel.TabIndex = 14
        Me.LineBreaksCaptionLabel.Text = "改行の扱い"
        '
        'LineBreaksCheckBox
        '
        Me.LineBreaksCheckBox.Dock = System.Windows.Forms.DockStyle.Top
        Me.LineBreaksCheckBox.Location = New System.Drawing.Point(0, 393)
        Me.LineBreaksCheckBox.Name = "LineBreaksCheckBox"
        Me.LineBreaksCheckBox.Padding = New System.Windows.Forms.Padding(3, 0, 0, 0)
        Me.LineBreaksCheckBox.Size = New System.Drawing.Size(600, 24)
        Me.LineBreaksCheckBox.TabIndex = 15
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
        Me.LineBreaksNoteLabel.TabIndex = 16
        Me.LineBreaksNoteLabel.Text = "オフなら CommonMark のとおり（行末の空白 2 つか「\」で改行し、ただの改行は続けて表示します）。プレビューにも効きます。"
        '
        'ImagesCaptionLabel
        '
        Me.ImagesCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ImagesCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.ImagesCaptionLabel.Location = New System.Drawing.Point(0, 457)
        Me.ImagesCaptionLabel.Name = "ImagesCaptionLabel"
        Me.ImagesCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.ImagesCaptionLabel.TabIndex = 17
        Me.ImagesCaptionLabel.Text = "外部の画像"
        '
        'ImagesCheckBox
        '
        Me.ImagesCheckBox.Dock = System.Windows.Forms.DockStyle.Top
        Me.ImagesCheckBox.Location = New System.Drawing.Point(0, 481)
        Me.ImagesCheckBox.Name = "ImagesCheckBox"
        Me.ImagesCheckBox.Padding = New System.Windows.Forms.Padding(3, 0, 0, 0)
        Me.ImagesCheckBox.Size = New System.Drawing.Size(600, 24)
        Me.ImagesCheckBox.TabIndex = 18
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
        Me.ImagesNoteLabel.TabIndex = 19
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
        Me.Controls.Add(Me.UserStyleNoteLabel)
        Me.Controls.Add(Me.StylesFolderPanel)
        Me.Controls.Add(Me.UserStylePanel)
        Me.Controls.Add(Me.UserStyleCaptionLabel)
        Me.Controls.Add(Me.ThemeNoteLabel)
        Me.Controls.Add(Me.ThemePanel)
        Me.Controls.Add(Me.ThemeCaptionLabel)
        Me.Controls.Add(Me.StyleNoteLabel)
        Me.Controls.Add(Me.StylePanel)
        Me.Controls.Add(Me.StyleCaptionLabel)
        Me.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.Name = "ViewerSettingsPage"
        Me.Size = New System.Drawing.Size(600, 610)
        Me.StylePanel.ResumeLayout(False)
        Me.ThemePanel.ResumeLayout(False)
        Me.UserStylePanel.ResumeLayout(False)
        Me.UserStylePanel.PerformLayout()
        Me.StylesFolderPanel.ResumeLayout(False)
        Me.StylesFolderPanel.PerformLayout()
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
    Friend WithEvents UserStyleCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents UserStylePanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents UserStyleComboBox As System.Windows.Forms.ComboBox
    Friend WithEvents AddStyleButton As System.Windows.Forms.Button
    Friend WithEvents EditStyleButton As System.Windows.Forms.Button
    Friend WithEvents StylesFolderPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents StylesFolderLabel As System.Windows.Forms.Label
    Friend WithEvents StylesFolderTextBox As MarkdownExplorer.CueTextBox
    Friend WithEvents BrowseFolderButton As System.Windows.Forms.Button
    Friend WithEvents OpenFolderButton As System.Windows.Forms.Button
    Friend WithEvents UserStyleNoteLabel As System.Windows.Forms.Label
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
