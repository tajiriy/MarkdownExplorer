<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class PdfExportForm
    Inherits System.Windows.Forms.Form

    'フォームがコンポーネントの一覧をクリーンアップするために dispose をオーバーライドします。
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
        Me.SettingsPanel = New System.Windows.Forms.Panel()
        Me.PaperLabel = New System.Windows.Forms.Label()
        Me.PaperComboBox = New System.Windows.Forms.ComboBox()
        Me.OrientationLabel = New System.Windows.Forms.Label()
        Me.PortraitRadioButton = New System.Windows.Forms.RadioButton()
        Me.LandscapeRadioButton = New System.Windows.Forms.RadioButton()
        Me.VerticalMarginLabel = New System.Windows.Forms.Label()
        Me.VerticalMarginUpDown = New System.Windows.Forms.NumericUpDown()
        Me.VerticalMarginUnitLabel = New System.Windows.Forms.Label()
        Me.HorizontalMarginLabel = New System.Windows.Forms.Label()
        Me.HorizontalMarginUpDown = New System.Windows.Forms.NumericUpDown()
        Me.HorizontalMarginUnitLabel = New System.Windows.Forms.Label()
        Me.FontSizeLabel = New System.Windows.Forms.Label()
        Me.FontSizeUpDown = New System.Windows.Forms.NumericUpDown()
        Me.FontSizeUnitLabel = New System.Windows.Forms.Label()
        Me.KeepImagesCheckBox = New System.Windows.Forms.CheckBox()
        Me.KeepImagesNoteLabel = New System.Windows.Forms.Label()
        Me.KeepBlocksCheckBox = New System.Windows.Forms.CheckBox()
        Me.HeadingBreakLabel = New System.Windows.Forms.Label()
        Me.HeadingBreakComboBox = New System.Windows.Forms.ComboBox()
        Me.WrapCodeCheckBox = New System.Windows.Forms.CheckBox()
        Me.BackgroundsCheckBox = New System.Windows.Forms.CheckBox()
        Me.DetailsCheckBox = New System.Windows.Forms.CheckBox()
        Me.PageNumbersCheckBox = New System.Windows.Forms.CheckBox()
        Me.HeaderCheckBox = New System.Windows.Forms.CheckBox()
        Me.RuntimeNoteLabel = New System.Windows.Forms.Label()
        Me.ResetButton = New System.Windows.Forms.Button()
        Me.PreviewPanel = New System.Windows.Forms.Panel()
        Me.PagesHost = New System.Windows.Forms.Panel()
        Me.PagesView = New MarkdownExplorer.PdfPagesView()
        Me.SourceView = New Microsoft.Web.WebView2.WinForms.WebView2()
        Me.PreviewToolStrip = New System.Windows.Forms.ToolStrip()
        Me.FitWidthButton = New System.Windows.Forms.ToolStripButton()
        Me.FitPageButton = New System.Windows.Forms.ToolStripButton()
        Me.PageCountLabel = New System.Windows.Forms.ToolStripLabel()
        Me.ButtonPanel = New System.Windows.Forms.Panel()
        Me.StatusLabel = New System.Windows.Forms.Label()
        Me.SaveButton = New System.Windows.Forms.Button()
        Me.CloseButton = New System.Windows.Forms.Button()
        Me.SettingsTimer = New System.Windows.Forms.Timer(Me.components)
        Me.SettingsToolTip = New System.Windows.Forms.ToolTip(Me.components)
        Me.SettingsPanel.SuspendLayout()
        CType(Me.VerticalMarginUpDown, System.ComponentModel.ISupportInitialize).BeginInit()
        CType(Me.HorizontalMarginUpDown, System.ComponentModel.ISupportInitialize).BeginInit()
        CType(Me.FontSizeUpDown, System.ComponentModel.ISupportInitialize).BeginInit()
        Me.PreviewPanel.SuspendLayout()
        Me.PagesHost.SuspendLayout()
        CType(Me.SourceView, System.ComponentModel.ISupportInitialize).BeginInit()
        Me.PreviewToolStrip.SuspendLayout()
        Me.ButtonPanel.SuspendLayout()
        Me.SuspendLayout()
        '
        'SettingsPanel
        '
        Me.SettingsPanel.AutoScroll = True
        Me.SettingsPanel.Controls.Add(Me.PaperLabel)
        Me.SettingsPanel.Controls.Add(Me.PaperComboBox)
        Me.SettingsPanel.Controls.Add(Me.OrientationLabel)
        Me.SettingsPanel.Controls.Add(Me.PortraitRadioButton)
        Me.SettingsPanel.Controls.Add(Me.LandscapeRadioButton)
        Me.SettingsPanel.Controls.Add(Me.VerticalMarginLabel)
        Me.SettingsPanel.Controls.Add(Me.VerticalMarginUpDown)
        Me.SettingsPanel.Controls.Add(Me.VerticalMarginUnitLabel)
        Me.SettingsPanel.Controls.Add(Me.HorizontalMarginLabel)
        Me.SettingsPanel.Controls.Add(Me.HorizontalMarginUpDown)
        Me.SettingsPanel.Controls.Add(Me.HorizontalMarginUnitLabel)
        Me.SettingsPanel.Controls.Add(Me.FontSizeLabel)
        Me.SettingsPanel.Controls.Add(Me.FontSizeUpDown)
        Me.SettingsPanel.Controls.Add(Me.FontSizeUnitLabel)
        Me.SettingsPanel.Controls.Add(Me.KeepImagesCheckBox)
        Me.SettingsPanel.Controls.Add(Me.KeepImagesNoteLabel)
        Me.SettingsPanel.Controls.Add(Me.KeepBlocksCheckBox)
        Me.SettingsPanel.Controls.Add(Me.HeadingBreakLabel)
        Me.SettingsPanel.Controls.Add(Me.HeadingBreakComboBox)
        Me.SettingsPanel.Controls.Add(Me.WrapCodeCheckBox)
        Me.SettingsPanel.Controls.Add(Me.BackgroundsCheckBox)
        Me.SettingsPanel.Controls.Add(Me.DetailsCheckBox)
        Me.SettingsPanel.Controls.Add(Me.PageNumbersCheckBox)
        Me.SettingsPanel.Controls.Add(Me.HeaderCheckBox)
        Me.SettingsPanel.Controls.Add(Me.RuntimeNoteLabel)
        Me.SettingsPanel.Controls.Add(Me.ResetButton)
        Me.SettingsPanel.Dock = System.Windows.Forms.DockStyle.Left
        Me.SettingsPanel.Location = New System.Drawing.Point(0, 0)
        Me.SettingsPanel.Name = "SettingsPanel"
        Me.SettingsPanel.Size = New System.Drawing.Size(300, 637)
        Me.SettingsPanel.TabIndex = 0
        '
        'PaperLabel
        '
        Me.PaperLabel.AutoSize = True
        Me.PaperLabel.Location = New System.Drawing.Point(12, 18)
        Me.PaperLabel.Name = "PaperLabel"
        Me.PaperLabel.Size = New System.Drawing.Size(55, 15)
        Me.PaperLabel.TabIndex = 0
        Me.PaperLabel.Text = "用紙(&P)"
        '
        'PaperComboBox
        '
        Me.PaperComboBox.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList
        Me.PaperComboBox.FormattingEnabled = True
        Me.PaperComboBox.Location = New System.Drawing.Point(140, 14)
        Me.PaperComboBox.Name = "PaperComboBox"
        Me.PaperComboBox.Size = New System.Drawing.Size(140, 23)
        Me.PaperComboBox.TabIndex = 1
        '
        'OrientationLabel
        '
        Me.OrientationLabel.AutoSize = True
        Me.OrientationLabel.Location = New System.Drawing.Point(12, 50)
        Me.OrientationLabel.Name = "OrientationLabel"
        Me.OrientationLabel.Size = New System.Drawing.Size(31, 15)
        Me.OrientationLabel.TabIndex = 2
        Me.OrientationLabel.Text = "向き"
        '
        'PortraitRadioButton
        '
        Me.PortraitRadioButton.AutoSize = True
        Me.PortraitRadioButton.Location = New System.Drawing.Point(140, 48)
        Me.PortraitRadioButton.Name = "PortraitRadioButton"
        Me.PortraitRadioButton.Size = New System.Drawing.Size(56, 19)
        Me.PortraitRadioButton.TabIndex = 3
        Me.PortraitRadioButton.TabStop = True
        Me.PortraitRadioButton.Text = "縦(&V)"
        Me.PortraitRadioButton.UseVisualStyleBackColor = True
        '
        'LandscapeRadioButton
        '
        Me.LandscapeRadioButton.AutoSize = True
        Me.LandscapeRadioButton.Location = New System.Drawing.Point(204, 48)
        Me.LandscapeRadioButton.Name = "LandscapeRadioButton"
        Me.LandscapeRadioButton.Size = New System.Drawing.Size(56, 19)
        Me.LandscapeRadioButton.TabIndex = 4
        Me.LandscapeRadioButton.Text = "横(&H)"
        Me.LandscapeRadioButton.UseVisualStyleBackColor = True
        '
        'VerticalMarginLabel
        '
        Me.VerticalMarginLabel.AutoSize = True
        Me.VerticalMarginLabel.Location = New System.Drawing.Point(12, 82)
        Me.VerticalMarginLabel.Name = "VerticalMarginLabel"
        Me.VerticalMarginLabel.Size = New System.Drawing.Size(90, 15)
        Me.VerticalMarginLabel.TabIndex = 5
        Me.VerticalMarginLabel.Text = "余白 上下(&M)"
        '
        'VerticalMarginUpDown
        '
        Me.VerticalMarginUpDown.Location = New System.Drawing.Point(140, 78)
        Me.VerticalMarginUpDown.Maximum = New Decimal(New Integer() {50, 0, 0, 0})
        Me.VerticalMarginUpDown.Name = "VerticalMarginUpDown"
        Me.VerticalMarginUpDown.Size = New System.Drawing.Size(60, 23)
        Me.VerticalMarginUpDown.TabIndex = 6
        Me.VerticalMarginUpDown.TextAlign = System.Windows.Forms.HorizontalAlignment.Right
        '
        'VerticalMarginUnitLabel
        '
        Me.VerticalMarginUnitLabel.AutoSize = True
        Me.VerticalMarginUnitLabel.Location = New System.Drawing.Point(206, 82)
        Me.VerticalMarginUnitLabel.Name = "VerticalMarginUnitLabel"
        Me.VerticalMarginUnitLabel.Size = New System.Drawing.Size(27, 15)
        Me.VerticalMarginUnitLabel.TabIndex = 7
        Me.VerticalMarginUnitLabel.Text = "mm"
        '
        'HorizontalMarginLabel
        '
        Me.HorizontalMarginLabel.AutoSize = True
        Me.HorizontalMarginLabel.Location = New System.Drawing.Point(12, 114)
        Me.HorizontalMarginLabel.Name = "HorizontalMarginLabel"
        Me.HorizontalMarginLabel.Size = New System.Drawing.Size(88, 15)
        Me.HorizontalMarginLabel.TabIndex = 8
        Me.HorizontalMarginLabel.Text = "余白 左右(&R)"
        '
        'HorizontalMarginUpDown
        '
        Me.HorizontalMarginUpDown.Location = New System.Drawing.Point(140, 110)
        Me.HorizontalMarginUpDown.Maximum = New Decimal(New Integer() {50, 0, 0, 0})
        Me.HorizontalMarginUpDown.Name = "HorizontalMarginUpDown"
        Me.HorizontalMarginUpDown.Size = New System.Drawing.Size(60, 23)
        Me.HorizontalMarginUpDown.TabIndex = 9
        Me.HorizontalMarginUpDown.TextAlign = System.Windows.Forms.HorizontalAlignment.Right
        '
        'HorizontalMarginUnitLabel
        '
        Me.HorizontalMarginUnitLabel.AutoSize = True
        Me.HorizontalMarginUnitLabel.Location = New System.Drawing.Point(206, 114)
        Me.HorizontalMarginUnitLabel.Name = "HorizontalMarginUnitLabel"
        Me.HorizontalMarginUnitLabel.Size = New System.Drawing.Size(27, 15)
        Me.HorizontalMarginUnitLabel.TabIndex = 10
        Me.HorizontalMarginUnitLabel.Text = "mm"
        '
        'FontSizeLabel
        '
        Me.FontSizeLabel.AutoSize = True
        Me.FontSizeLabel.Location = New System.Drawing.Point(12, 146)
        Me.FontSizeLabel.Name = "FontSizeLabel"
        Me.FontSizeLabel.Size = New System.Drawing.Size(102, 15)
        Me.FontSizeLabel.TabIndex = 11
        Me.FontSizeLabel.Text = "文字の大きさ(&F)"
        '
        'FontSizeUpDown
        '
        Me.FontSizeUpDown.DecimalPlaces = 1
        Me.FontSizeUpDown.Increment = New Decimal(New Integer() {5, 0, 0, 65536})
        Me.FontSizeUpDown.Location = New System.Drawing.Point(140, 142)
        Me.FontSizeUpDown.Maximum = New Decimal(New Integer() {24, 0, 0, 0})
        Me.FontSizeUpDown.Minimum = New Decimal(New Integer() {6, 0, 0, 0})
        Me.FontSizeUpDown.Name = "FontSizeUpDown"
        Me.FontSizeUpDown.Size = New System.Drawing.Size(60, 23)
        Me.FontSizeUpDown.TabIndex = 12
        Me.FontSizeUpDown.TextAlign = System.Windows.Forms.HorizontalAlignment.Right
        Me.FontSizeUpDown.Value = New Decimal(New Integer() {105, 0, 0, 65536})
        '
        'FontSizeUnitLabel
        '
        Me.FontSizeUnitLabel.AutoSize = True
        Me.FontSizeUnitLabel.Location = New System.Drawing.Point(206, 146)
        Me.FontSizeUnitLabel.Name = "FontSizeUnitLabel"
        Me.FontSizeUnitLabel.Size = New System.Drawing.Size(18, 15)
        Me.FontSizeUnitLabel.TabIndex = 13
        Me.FontSizeUnitLabel.Text = "pt"
        '
        'KeepImagesCheckBox
        '
        Me.KeepImagesCheckBox.AutoSize = True
        Me.KeepImagesCheckBox.Location = New System.Drawing.Point(14, 180)
        Me.KeepImagesCheckBox.Name = "KeepImagesCheckBox"
        Me.KeepImagesCheckBox.Size = New System.Drawing.Size(134, 19)
        Me.KeepImagesCheckBox.TabIndex = 14
        Me.KeepImagesCheckBox.Text = "画像のページ送り(&I)"
        Me.SettingsToolTip.SetToolTip(Me.KeepImagesCheckBox, "オン: ページの残りに収まらない画像・図は次のページへ送り、1 ページに収まらないものは縮めます。" & Global.Microsoft.VisualBasic.ChrW(13) & Global.Microsoft.VisualBasic.ChrW(10) & "オフ: 送らずに続けて置き、ページの境目で分けます。")
        Me.KeepImagesCheckBox.UseVisualStyleBackColor = True
        '
        'KeepImagesNoteLabel
        '
        Me.KeepImagesNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.KeepImagesNoteLabel.Location = New System.Drawing.Point(32, 202)
        Me.KeepImagesNoteLabel.Name = "KeepImagesNoteLabel"
        Me.KeepImagesNoteLabel.Size = New System.Drawing.Size(250, 34)
        Me.KeepImagesNoteLabel.TabIndex = 15
        Me.KeepImagesNoteLabel.Text = "収まらない画像・図を次のページへ送ります（オフにすると、ページの境目で分けます）"
        '
        'KeepBlocksCheckBox
        '
        Me.KeepBlocksCheckBox.AutoSize = True
        Me.KeepBlocksCheckBox.Location = New System.Drawing.Point(14, 242)
        Me.KeepBlocksCheckBox.Name = "KeepBlocksCheckBox"
        Me.KeepBlocksCheckBox.Size = New System.Drawing.Size(158, 19)
        Me.KeepBlocksCheckBox.TabIndex = 16
        Me.KeepBlocksCheckBox.Text = "表・コードを分けない(&T)"
        Me.SettingsToolTip.SetToolTip(Me.KeepBlocksCheckBox, "表・コードブロック・引用を、なるべくページの途中で分けません（1 ページより長いものは分けます）。")
        Me.KeepBlocksCheckBox.UseVisualStyleBackColor = True
        '
        'HeadingBreakLabel
        '
        Me.HeadingBreakLabel.AutoSize = True
        Me.HeadingBreakLabel.Location = New System.Drawing.Point(12, 276)
        Me.HeadingBreakLabel.Name = "HeadingBreakLabel"
        Me.HeadingBreakLabel.Size = New System.Drawing.Size(118, 15)
        Me.HeadingBreakLabel.TabIndex = 17
        Me.HeadingBreakLabel.Text = "見出しで改ページ(&B)"
        '
        'HeadingBreakComboBox
        '
        Me.HeadingBreakComboBox.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList
        Me.HeadingBreakComboBox.FormattingEnabled = True
        Me.HeadingBreakComboBox.Location = New System.Drawing.Point(140, 272)
        Me.HeadingBreakComboBox.Name = "HeadingBreakComboBox"
        Me.HeadingBreakComboBox.Size = New System.Drawing.Size(140, 23)
        Me.HeadingBreakComboBox.TabIndex = 18
        '
        'WrapCodeCheckBox
        '
        Me.WrapCodeCheckBox.AutoSize = True
        Me.WrapCodeCheckBox.Location = New System.Drawing.Point(14, 308)
        Me.WrapCodeCheckBox.Name = "WrapCodeCheckBox"
        Me.WrapCodeCheckBox.Size = New System.Drawing.Size(193, 19)
        Me.WrapCodeCheckBox.TabIndex = 19
        Me.WrapCodeCheckBox.Text = "コードの長い行を折り返す(&W)"
        Me.WrapCodeCheckBox.UseVisualStyleBackColor = True
        '
        'BackgroundsCheckBox
        '
        Me.BackgroundsCheckBox.AutoSize = True
        Me.BackgroundsCheckBox.Location = New System.Drawing.Point(14, 336)
        Me.BackgroundsCheckBox.Name = "BackgroundsCheckBox"
        Me.BackgroundsCheckBox.Size = New System.Drawing.Size(158, 19)
        Me.BackgroundsCheckBox.TabIndex = 20
        Me.BackgroundsCheckBox.Text = "背景の色を出力する(&G)"
        Me.BackgroundsCheckBox.UseVisualStyleBackColor = True
        '
        'DetailsCheckBox
        '
        Me.DetailsCheckBox.AutoSize = True
        Me.DetailsCheckBox.Location = New System.Drawing.Point(14, 364)
        Me.DetailsCheckBox.Name = "DetailsCheckBox"
        Me.DetailsCheckBox.Size = New System.Drawing.Size(134, 19)
        Me.DetailsCheckBox.TabIndex = 21
        Me.DetailsCheckBox.Text = "折りたたみを開く(&D)"
        Me.DetailsCheckBox.UseVisualStyleBackColor = True
        '
        'PageNumbersCheckBox
        '
        Me.PageNumbersCheckBox.AutoSize = True
        Me.PageNumbersCheckBox.Location = New System.Drawing.Point(14, 392)
        Me.PageNumbersCheckBox.Name = "PageNumbersCheckBox"
        Me.PageNumbersCheckBox.Size = New System.Drawing.Size(102, 19)
        Me.PageNumbersCheckBox.TabIndex = 22
        Me.PageNumbersCheckBox.Text = "ページ番号(&N)"
        Me.SettingsToolTip.SetToolTip(Me.PageNumbersCheckBox, "フッターの中央に「ページ / 全体のページ数」を出します。")
        Me.PageNumbersCheckBox.UseVisualStyleBackColor = True
        '
        'HeaderCheckBox
        '
        Me.HeaderCheckBox.AutoSize = True
        Me.HeaderCheckBox.Location = New System.Drawing.Point(14, 420)
        Me.HeaderCheckBox.Name = "HeaderCheckBox"
        Me.HeaderCheckBox.Size = New System.Drawing.Size(206, 19)
        Me.HeaderCheckBox.TabIndex = 23
        Me.HeaderCheckBox.Text = "ヘッダー（ファイル名・日付）(&E)"
        Me.SettingsToolTip.SetToolTip(Me.HeaderCheckBox, "ヘッダーの左に文書のファイル名、右に書き出した日付を出します。")
        Me.HeaderCheckBox.UseVisualStyleBackColor = True
        '
        'RuntimeNoteLabel
        '
        Me.RuntimeNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.RuntimeNoteLabel.Location = New System.Drawing.Point(32, 444)
        Me.RuntimeNoteLabel.Name = "RuntimeNoteLabel"
        Me.RuntimeNoteLabel.Size = New System.Drawing.Size(250, 34)
        Me.RuntimeNoteLabel.TabIndex = 24
        Me.RuntimeNoteLabel.Text = "WebView2 ランタイムが古いため、ページ番号・ヘッダーは使えません。"
        Me.RuntimeNoteLabel.Visible = False
        '
        'ResetButton
        '
        Me.ResetButton.Location = New System.Drawing.Point(14, 486)
        Me.ResetButton.Name = "ResetButton"
        Me.ResetButton.Size = New System.Drawing.Size(120, 27)
        Me.ResetButton.TabIndex = 25
        Me.ResetButton.Text = "既定に戻す(&U)"
        Me.ResetButton.UseVisualStyleBackColor = True
        '
        'PreviewPanel
        '
        Me.PreviewPanel.Controls.Add(Me.PagesHost)
        Me.PreviewPanel.Controls.Add(Me.PreviewToolStrip)
        Me.PreviewPanel.Dock = System.Windows.Forms.DockStyle.Fill
        Me.PreviewPanel.Location = New System.Drawing.Point(300, 0)
        Me.PreviewPanel.Name = "PreviewPanel"
        Me.PreviewPanel.Size = New System.Drawing.Size(684, 637)
        Me.PreviewPanel.TabIndex = 1
        '
        'PagesHost
        '
        Me.PagesHost.Controls.Add(Me.PagesView)
        Me.PagesHost.Controls.Add(Me.SourceView)
        Me.PagesHost.Dock = System.Windows.Forms.DockStyle.Fill
        Me.PagesHost.Location = New System.Drawing.Point(0, 25)
        Me.PagesHost.Name = "PagesHost"
        Me.PagesHost.Size = New System.Drawing.Size(684, 612)
        Me.PagesHost.TabIndex = 1
        '
        'PagesView
        '
        Me.PagesView.Dock = System.Windows.Forms.DockStyle.Fill
        Me.PagesView.Location = New System.Drawing.Point(0, 0)
        Me.PagesView.Name = "PagesView"
        Me.PagesView.Size = New System.Drawing.Size(684, 612)
        Me.PagesView.TabIndex = 0
        '
        'SourceView
        '
        Me.SourceView.AccessibleName = "PDF の印刷元（表示しない）"
        Me.SourceView.AllowExternalDrop = False
        Me.SourceView.CreationProperties = Nothing
        Me.SourceView.DefaultBackgroundColor = System.Drawing.Color.White
        Me.SourceView.Dock = System.Windows.Forms.DockStyle.Fill
        Me.SourceView.Location = New System.Drawing.Point(0, 0)
        Me.SourceView.Name = "SourceView"
        Me.SourceView.Size = New System.Drawing.Size(684, 612)
        Me.SourceView.TabIndex = 1
        Me.SourceView.TabStop = False
        Me.SourceView.ZoomFactor = 1.0R
        '
        'PreviewToolStrip
        '
        Me.PreviewToolStrip.AccessibleName = "プレビューの表示"
        Me.PreviewToolStrip.GripStyle = System.Windows.Forms.ToolStripGripStyle.Hidden
        Me.PreviewToolStrip.Items.AddRange(New System.Windows.Forms.ToolStripItem() {Me.FitWidthButton, Me.FitPageButton, Me.PageCountLabel})
        Me.PreviewToolStrip.Location = New System.Drawing.Point(0, 0)
        Me.PreviewToolStrip.Name = "PreviewToolStrip"
        Me.PreviewToolStrip.Size = New System.Drawing.Size(684, 25)
        Me.PreviewToolStrip.TabIndex = 0
        Me.PreviewToolStrip.TabStop = True
        '
        'FitWidthButton
        '
        Me.FitWidthButton.AccessibleName = "幅に合わせる"
        Me.FitWidthButton.Checked = True
        Me.FitWidthButton.CheckState = System.Windows.Forms.CheckState.Checked
        Me.FitWidthButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.FitWidthButton.Name = "FitWidthButton"
        Me.FitWidthButton.Size = New System.Drawing.Size(80, 22)
        Me.FitWidthButton.Text = "幅に合わせる"
        Me.FitWidthButton.ToolTipText = "ページの幅をプレビューの幅に合わせる"
        '
        'FitPageButton
        '
        Me.FitPageButton.AccessibleName = "ページ全体"
        Me.FitPageButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.FitPageButton.Name = "FitPageButton"
        Me.FitPageButton.Size = New System.Drawing.Size(68, 22)
        Me.FitPageButton.Text = "ページ全体"
        Me.FitPageButton.ToolTipText = "1 ページ全体をプレビューに収める"
        '
        'PageCountLabel
        '
        Me.PageCountLabel.Alignment = System.Windows.Forms.ToolStripItemAlignment.Right
        Me.PageCountLabel.Name = "PageCountLabel"
        Me.PageCountLabel.Size = New System.Drawing.Size(0, 22)
        '
        'ButtonPanel
        '
        Me.ButtonPanel.Controls.Add(Me.StatusLabel)
        Me.ButtonPanel.Controls.Add(Me.SaveButton)
        Me.ButtonPanel.Controls.Add(Me.CloseButton)
        Me.ButtonPanel.Dock = System.Windows.Forms.DockStyle.Bottom
        Me.ButtonPanel.Location = New System.Drawing.Point(0, 637)
        Me.ButtonPanel.Name = "ButtonPanel"
        Me.ButtonPanel.Size = New System.Drawing.Size(984, 44)
        Me.ButtonPanel.TabIndex = 2
        '
        'StatusLabel
        '
        Me.StatusLabel.Anchor = CType(((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Left) _
            Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.StatusLabel.AutoEllipsis = True
        Me.StatusLabel.Location = New System.Drawing.Point(12, 14)
        Me.StatusLabel.Name = "StatusLabel"
        Me.StatusLabel.Size = New System.Drawing.Size(754, 18)
        Me.StatusLabel.TabIndex = 2
        '
        'SaveButton
        '
        Me.SaveButton.Anchor = CType((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.SaveButton.Enabled = False
        Me.SaveButton.Location = New System.Drawing.Point(780, 9)
        Me.SaveButton.Name = "SaveButton"
        Me.SaveButton.Size = New System.Drawing.Size(100, 27)
        Me.SaveButton.TabIndex = 0
        Me.SaveButton.Text = "保存(&S)..."
        Me.SaveButton.UseVisualStyleBackColor = True
        '
        'CloseButton
        '
        Me.CloseButton.Anchor = CType((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.CloseButton.Location = New System.Drawing.Point(886, 9)
        Me.CloseButton.Name = "CloseButton"
        Me.CloseButton.Size = New System.Drawing.Size(86, 27)
        Me.CloseButton.TabIndex = 1
        Me.CloseButton.Text = "閉じる"
        Me.CloseButton.UseVisualStyleBackColor = True
        '
        'SettingsTimer
        '
        Me.SettingsTimer.Interval = 300
        '
        'PdfExportForm
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.CancelButton = Me.CloseButton
        Me.ClientSize = New System.Drawing.Size(984, 681)
        Me.Controls.Add(Me.PreviewPanel)
        Me.Controls.Add(Me.SettingsPanel)
        Me.Controls.Add(Me.ButtonPanel)
        Me.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.MinimizeBox = False
        Me.MinimumSize = New System.Drawing.Size(720, 560)
        Me.Name = "PdfExportForm"
        Me.ShowIcon = True
        Me.ShowInTaskbar = False
        Me.StartPosition = System.Windows.Forms.FormStartPosition.Manual
        Me.Text = "PDF に出力"
        Me.SettingsPanel.ResumeLayout(False)
        Me.SettingsPanel.PerformLayout()
        CType(Me.VerticalMarginUpDown, System.ComponentModel.ISupportInitialize).EndInit()
        CType(Me.HorizontalMarginUpDown, System.ComponentModel.ISupportInitialize).EndInit()
        CType(Me.FontSizeUpDown, System.ComponentModel.ISupportInitialize).EndInit()
        Me.PreviewPanel.ResumeLayout(False)
        Me.PreviewPanel.PerformLayout()
        Me.PagesHost.ResumeLayout(False)
        CType(Me.SourceView, System.ComponentModel.ISupportInitialize).EndInit()
        Me.PreviewToolStrip.ResumeLayout(False)
        Me.PreviewToolStrip.PerformLayout()
        Me.ButtonPanel.ResumeLayout(False)
        Me.ResumeLayout(False)

    End Sub

    Friend WithEvents SettingsPanel As System.Windows.Forms.Panel
    Friend WithEvents PaperLabel As System.Windows.Forms.Label
    Friend WithEvents PaperComboBox As System.Windows.Forms.ComboBox
    Friend WithEvents OrientationLabel As System.Windows.Forms.Label
    Friend WithEvents PortraitRadioButton As System.Windows.Forms.RadioButton
    Friend WithEvents LandscapeRadioButton As System.Windows.Forms.RadioButton
    Friend WithEvents VerticalMarginLabel As System.Windows.Forms.Label
    Friend WithEvents VerticalMarginUpDown As System.Windows.Forms.NumericUpDown
    Friend WithEvents VerticalMarginUnitLabel As System.Windows.Forms.Label
    Friend WithEvents HorizontalMarginLabel As System.Windows.Forms.Label
    Friend WithEvents HorizontalMarginUpDown As System.Windows.Forms.NumericUpDown
    Friend WithEvents HorizontalMarginUnitLabel As System.Windows.Forms.Label
    Friend WithEvents FontSizeLabel As System.Windows.Forms.Label
    Friend WithEvents FontSizeUpDown As System.Windows.Forms.NumericUpDown
    Friend WithEvents FontSizeUnitLabel As System.Windows.Forms.Label
    Friend WithEvents KeepImagesCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents KeepImagesNoteLabel As System.Windows.Forms.Label
    Friend WithEvents KeepBlocksCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents HeadingBreakLabel As System.Windows.Forms.Label
    Friend WithEvents HeadingBreakComboBox As System.Windows.Forms.ComboBox
    Friend WithEvents WrapCodeCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents BackgroundsCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents DetailsCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents PageNumbersCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents HeaderCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents RuntimeNoteLabel As System.Windows.Forms.Label
    Friend WithEvents ResetButton As System.Windows.Forms.Button
    Friend WithEvents PreviewPanel As System.Windows.Forms.Panel
    Friend WithEvents PagesHost As System.Windows.Forms.Panel
    Friend WithEvents PagesView As MarkdownExplorer.PdfPagesView
    Friend WithEvents SourceView As Microsoft.Web.WebView2.WinForms.WebView2
    Friend WithEvents PreviewToolStrip As System.Windows.Forms.ToolStrip
    Friend WithEvents FitWidthButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents FitPageButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents PageCountLabel As System.Windows.Forms.ToolStripLabel
    Friend WithEvents ButtonPanel As System.Windows.Forms.Panel
    Friend WithEvents StatusLabel As System.Windows.Forms.Label
    Friend WithEvents SaveButton As System.Windows.Forms.Button
    Friend WithEvents CloseButton As System.Windows.Forms.Button
    Friend WithEvents SettingsTimer As System.Windows.Forms.Timer
    Friend WithEvents SettingsToolTip As System.Windows.Forms.ToolTip
End Class
