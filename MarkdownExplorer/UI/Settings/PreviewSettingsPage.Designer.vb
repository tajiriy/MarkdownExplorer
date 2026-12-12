<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class PreviewSettingsPage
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
        Me.PositionCaptionLabel = New System.Windows.Forms.Label()
        Me.PositionPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.RightRadioButton = New System.Windows.Forms.RadioButton()
        Me.BottomRadioButton = New System.Windows.Forms.RadioButton()
        Me.PositionNoteLabel = New System.Windows.Forms.Label()
        Me.LimitCaptionLabel = New System.Windows.Forms.Label()
        Me.LimitPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.LimitUpDown = New System.Windows.Forms.NumericUpDown()
        Me.LimitUnitLabel = New System.Windows.Forms.Label()
        Me.LimitNoteLabel = New System.Windows.Forms.Label()
        Me.DelayCaptionLabel = New System.Windows.Forms.Label()
        Me.DelayPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.DelayUpDown = New System.Windows.Forms.NumericUpDown()
        Me.DelayUnitLabel = New System.Windows.Forms.Label()
        Me.DelayNoteLabel = New System.Windows.Forms.Label()
        Me.ReadmeCaptionLabel = New System.Windows.Forms.Label()
        Me.ReadmeCheckBox = New System.Windows.Forms.CheckBox()
        Me.HandlersCaptionLabel = New System.Windows.Forms.Label()
        Me.HandlersCheckBox = New System.Windows.Forms.CheckBox()
        Me.KeepPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.KeepLabel = New System.Windows.Forms.Label()
        Me.KeepUpDown = New System.Windows.Forms.NumericUpDown()
        Me.KeepUnitLabel = New System.Windows.Forms.Label()
        Me.HandlersNoteLabel = New System.Windows.Forms.Label()
        Me.ImagesCaptionLabel = New System.Windows.Forms.Label()
        Me.ImagesCheckBox = New System.Windows.Forms.CheckBox()
        Me.ImagesNoteLabel = New System.Windows.Forms.Label()
        Me.ExtensionsCaptionLabel = New System.Windows.Forms.Label()
        Me.ExtensionsTextBox = New System.Windows.Forms.TextBox()
        Me.ExtensionsButtonPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.ResetExtensionsButton = New System.Windows.Forms.Button()
        Me.ExtensionsNoteLabel = New System.Windows.Forms.Label()
        Me.PositionPanel.SuspendLayout()
        Me.LimitPanel.SuspendLayout()
        CType(Me.LimitUpDown, System.ComponentModel.ISupportInitialize).BeginInit()
        Me.DelayPanel.SuspendLayout()
        CType(Me.DelayUpDown, System.ComponentModel.ISupportInitialize).BeginInit()
        Me.KeepPanel.SuspendLayout()
        CType(Me.KeepUpDown, System.ComponentModel.ISupportInitialize).BeginInit()
        Me.ExtensionsButtonPanel.SuspendLayout()
        Me.SuspendLayout()
        '
        'PositionCaptionLabel
        '
        Me.PositionCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.PositionCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.PositionCaptionLabel.Location = New System.Drawing.Point(0, 0)
        Me.PositionCaptionLabel.Name = "PositionCaptionLabel"
        Me.PositionCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.PositionCaptionLabel.TabIndex = 0
        Me.PositionCaptionLabel.Text = "プレビューの位置"
        '
        'PositionPanel
        '
        Me.PositionPanel.AutoSize = True
        Me.PositionPanel.Controls.Add(Me.RightRadioButton)
        Me.PositionPanel.Controls.Add(Me.BottomRadioButton)
        Me.PositionPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.PositionPanel.Location = New System.Drawing.Point(0, 24)
        Me.PositionPanel.Name = "PositionPanel"
        Me.PositionPanel.Size = New System.Drawing.Size(600, 29)
        Me.PositionPanel.TabIndex = 1
        '
        'RightRadioButton
        '
        Me.RightRadioButton.AutoSize = True
        Me.RightRadioButton.Location = New System.Drawing.Point(6, 3)
        Me.RightRadioButton.Margin = New System.Windows.Forms.Padding(6, 3, 12, 3)
        Me.RightRadioButton.MinimumSize = New System.Drawing.Size(0, 23)
        Me.RightRadioButton.Name = "RightRadioButton"
        Me.RightRadioButton.Size = New System.Drawing.Size(115, 23)
        Me.RightRadioButton.TabIndex = 0
        Me.RightRadioButton.TabStop = True
        Me.RightRadioButton.Text = "一覧の右（既定）"
        Me.RightRadioButton.UseVisualStyleBackColor = True
        '
        'BottomRadioButton
        '
        Me.BottomRadioButton.AutoSize = True
        Me.BottomRadioButton.Location = New System.Drawing.Point(136, 3)
        Me.BottomRadioButton.MinimumSize = New System.Drawing.Size(0, 23)
        Me.BottomRadioButton.Name = "BottomRadioButton"
        Me.BottomRadioButton.Size = New System.Drawing.Size(73, 23)
        Me.BottomRadioButton.TabIndex = 1
        Me.BottomRadioButton.TabStop = True
        Me.BottomRadioButton.Text = "一覧の下"
        Me.BottomRadioButton.UseVisualStyleBackColor = True
        '
        'PositionNoteLabel
        '
        Me.PositionNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.PositionNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.PositionNoteLabel.Location = New System.Drawing.Point(0, 53)
        Me.PositionNoteLabel.Name = "PositionNoteLabel"
        Me.PositionNoteLabel.Size = New System.Drawing.Size(600, 40)
        Me.PositionNoteLabel.TabIndex = 2
        Me.PositionNoteLabel.Text = "下に出すと、プレビューを幅いっぱいに出せます。エクスプローラのツールバーの ▾ でも替えられ、すべてのウィンドウに効きます。この PC だけの設定で、エクスポート／インポートでは移しません。"
        '
        'LimitCaptionLabel
        '
        Me.LimitCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.LimitCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.LimitCaptionLabel.Location = New System.Drawing.Point(0, 93)
        Me.LimitCaptionLabel.Name = "LimitCaptionLabel"
        Me.LimitCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.LimitCaptionLabel.TabIndex = 3
        Me.LimitCaptionLabel.Text = "Markdown・テキストの表示の上限"
        '
        'LimitPanel
        '
        Me.LimitPanel.AutoSize = True
        Me.LimitPanel.Controls.Add(Me.LimitUpDown)
        Me.LimitPanel.Controls.Add(Me.LimitUnitLabel)
        Me.LimitPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.LimitPanel.Location = New System.Drawing.Point(0, 117)
        Me.LimitPanel.Name = "LimitPanel"
        Me.LimitPanel.Size = New System.Drawing.Size(600, 29)
        Me.LimitPanel.TabIndex = 4
        '
        'LimitUpDown
        '
        Me.LimitUpDown.AccessibleName = "Markdown・テキストの表示の上限（KB）"
        Me.LimitUpDown.Increment = New Decimal(New Integer() {256, 0, 0, 0})
        Me.LimitUpDown.Location = New System.Drawing.Point(3, 3)
        Me.LimitUpDown.Maximum = New Decimal(New Integer() {10240, 0, 0, 0})
        Me.LimitUpDown.Minimum = New Decimal(New Integer() {256, 0, 0, 0})
        Me.LimitUpDown.Name = "LimitUpDown"
        Me.LimitUpDown.Size = New System.Drawing.Size(80, 23)
        Me.LimitUpDown.TabIndex = 0
        Me.LimitUpDown.ThousandsSeparator = True
        Me.LimitUpDown.Value = New Decimal(New Integer() {1024, 0, 0, 0})
        '
        'LimitUnitLabel
        '
        Me.LimitUnitLabel.AutoSize = True
        Me.LimitUnitLabel.Location = New System.Drawing.Point(89, 0)
        Me.LimitUnitLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.LimitUnitLabel.MinimumSize = New System.Drawing.Size(0, 29)
        Me.LimitUnitLabel.Name = "LimitUnitLabel"
        Me.LimitUnitLabel.Size = New System.Drawing.Size(260, 29)
        Me.LimitUnitLabel.TabIndex = 1
        Me.LimitUnitLabel.Text = "KB（256〜10,240。既定 1,024 KB = 1 MB）"
        Me.LimitUnitLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'LimitNoteLabel
        '
        Me.LimitNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.LimitNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.LimitNoteLabel.Location = New System.Drawing.Point(0, 146)
        Me.LimitNoteLabel.Name = "LimitNoteLabel"
        Me.LimitNoteLabel.Size = New System.Drawing.Size(600, 40)
        Me.LimitNoteLabel.TabIndex = 5
        Me.LimitNoteLabel.Text = "Markdown はこれより大きいとプレビューせず、ファイル情報と「ビューワで開く」を出します。テキスト・コードは先頭のこの大きさまでを出します。"
        '
        'DelayCaptionLabel
        '
        Me.DelayCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.DelayCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.DelayCaptionLabel.Location = New System.Drawing.Point(0, 186)
        Me.DelayCaptionLabel.Name = "DelayCaptionLabel"
        Me.DelayCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.DelayCaptionLabel.TabIndex = 6
        Me.DelayCaptionLabel.Text = "表示までの待ち時間"
        '
        'DelayPanel
        '
        Me.DelayPanel.AutoSize = True
        Me.DelayPanel.Controls.Add(Me.DelayUpDown)
        Me.DelayPanel.Controls.Add(Me.DelayUnitLabel)
        Me.DelayPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.DelayPanel.Location = New System.Drawing.Point(0, 210)
        Me.DelayPanel.Name = "DelayPanel"
        Me.DelayPanel.Size = New System.Drawing.Size(600, 29)
        Me.DelayPanel.TabIndex = 7
        '
        'DelayUpDown
        '
        Me.DelayUpDown.AccessibleName = "表示までの待ち時間（ミリ秒）"
        Me.DelayUpDown.Increment = New Decimal(New Integer() {50, 0, 0, 0})
        Me.DelayUpDown.Location = New System.Drawing.Point(3, 3)
        Me.DelayUpDown.Maximum = New Decimal(New Integer() {1000, 0, 0, 0})
        Me.DelayUpDown.Name = "DelayUpDown"
        Me.DelayUpDown.Size = New System.Drawing.Size(80, 23)
        Me.DelayUpDown.TabIndex = 0
        Me.DelayUpDown.ThousandsSeparator = True
        Me.DelayUpDown.Value = New Decimal(New Integer() {150, 0, 0, 0})
        '
        'DelayUnitLabel
        '
        Me.DelayUnitLabel.AutoSize = True
        Me.DelayUnitLabel.Location = New System.Drawing.Point(89, 0)
        Me.DelayUnitLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.DelayUnitLabel.MinimumSize = New System.Drawing.Size(0, 29)
        Me.DelayUnitLabel.Name = "DelayUnitLabel"
        Me.DelayUnitLabel.Size = New System.Drawing.Size(170, 29)
        Me.DelayUnitLabel.TabIndex = 1
        Me.DelayUnitLabel.Text = "ミリ秒（0〜1,000。既定 150）"
        Me.DelayUnitLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'DelayNoteLabel
        '
        Me.DelayNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.DelayNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.DelayNoteLabel.Location = New System.Drawing.Point(0, 239)
        Me.DelayNoteLabel.Name = "DelayNoteLabel"
        Me.DelayNoteLabel.Size = New System.Drawing.Size(600, 28)
        Me.DelayNoteLabel.TabIndex = 8
        Me.DelayNoteLabel.Text = "選んでから読み込むまで待ちます（↑↓ で素早く移るときに、途中の項目を読み込まないため）。"
        '
        'ReadmeCaptionLabel
        '
        Me.ReadmeCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ReadmeCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.ReadmeCaptionLabel.Location = New System.Drawing.Point(0, 267)
        Me.ReadmeCaptionLabel.Name = "ReadmeCaptionLabel"
        Me.ReadmeCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.ReadmeCaptionLabel.TabIndex = 9
        Me.ReadmeCaptionLabel.Text = "フォルダの README"
        '
        'ReadmeCheckBox
        '
        Me.ReadmeCheckBox.Dock = System.Windows.Forms.DockStyle.Top
        Me.ReadmeCheckBox.Location = New System.Drawing.Point(0, 291)
        Me.ReadmeCheckBox.Name = "ReadmeCheckBox"
        Me.ReadmeCheckBox.Padding = New System.Windows.Forms.Padding(3, 0, 0, 0)
        Me.ReadmeCheckBox.Size = New System.Drawing.Size(600, 32)
        Me.ReadmeCheckBox.TabIndex = 10
        Me.ReadmeCheckBox.Text = "フォルダを選んだとき、中の README.md をプレビューする（しないときは、中身の一覧）"
        Me.ReadmeCheckBox.UseVisualStyleBackColor = True
        '
        'ImagesCaptionLabel
        '
        Me.ImagesCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ImagesCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.ImagesCaptionLabel.Location = New System.Drawing.Point(0, 323)
        Me.ImagesCaptionLabel.Name = "ImagesCaptionLabel"
        Me.ImagesCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.ImagesCaptionLabel.TabIndex = 11
        Me.ImagesCaptionLabel.Text = "外部の画像"
        '
        'ImagesCheckBox
        '
        Me.ImagesCheckBox.Dock = System.Windows.Forms.DockStyle.Top
        Me.ImagesCheckBox.Location = New System.Drawing.Point(0, 347)
        Me.ImagesCheckBox.Name = "ImagesCheckBox"
        Me.ImagesCheckBox.Padding = New System.Windows.Forms.Padding(3, 0, 0, 0)
        Me.ImagesCheckBox.Size = New System.Drawing.Size(600, 24)
        Me.ImagesCheckBox.TabIndex = 12
        Me.ImagesCheckBox.Text = "プレビューで、Markdown の中の外部の画像（https）を読み込む"
        Me.ImagesCheckBox.UseVisualStyleBackColor = True
        '
        'ImagesNoteLabel
        '
        Me.ImagesNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ImagesNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.ImagesNoteLabel.Location = New System.Drawing.Point(0, 371)
        Me.ImagesNoteLabel.Name = "ImagesNoteLabel"
        Me.ImagesNoteLabel.Size = New System.Drawing.Size(600, 40)
        Me.ImagesNoteLabel.TabIndex = 13
        Me.ImagesNoteLabel.Text = "読み込むと、選んだだけで画像のサーバーへ要求が出ます（開いたことを知られることがあります）。ビューワで読み込むかは、ビューワのページで決めます。"
        '
        'ExtensionsCaptionLabel
        '
        Me.ExtensionsCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ExtensionsCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.ExtensionsCaptionLabel.Location = New System.Drawing.Point(0, 411)
        Me.ExtensionsCaptionLabel.Name = "ExtensionsCaptionLabel"
        Me.ExtensionsCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.ExtensionsCaptionLabel.TabIndex = 14
        Me.ExtensionsCaptionLabel.Text = "テキスト・コードとして出す拡張子"
        '
        'ExtensionsTextBox
        '
        Me.ExtensionsTextBox.AccessibleName = "テキスト・コードとして出す拡張子"
        Me.ExtensionsTextBox.Dock = System.Windows.Forms.DockStyle.Top
        Me.ExtensionsTextBox.Location = New System.Drawing.Point(0, 435)
        Me.ExtensionsTextBox.Multiline = True
        Me.ExtensionsTextBox.Name = "ExtensionsTextBox"
        Me.ExtensionsTextBox.ScrollBars = System.Windows.Forms.ScrollBars.Vertical
        Me.ExtensionsTextBox.Size = New System.Drawing.Size(600, 56)
        Me.ExtensionsTextBox.TabIndex = 15
        '
        'ExtensionsButtonPanel
        '
        Me.ExtensionsButtonPanel.AutoSize = True
        Me.ExtensionsButtonPanel.Controls.Add(Me.ResetExtensionsButton)
        Me.ExtensionsButtonPanel.Controls.Add(Me.ExtensionsNoteLabel)
        Me.ExtensionsButtonPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ExtensionsButtonPanel.Location = New System.Drawing.Point(0, 491)
        Me.ExtensionsButtonPanel.Name = "ExtensionsButtonPanel"
        Me.ExtensionsButtonPanel.Padding = New System.Windows.Forms.Padding(0, 2, 0, 0)
        Me.ExtensionsButtonPanel.Size = New System.Drawing.Size(600, 37)
        Me.ExtensionsButtonPanel.TabIndex = 16
        '
        'ResetExtensionsButton
        '
        Me.ResetExtensionsButton.AutoSize = True
        Me.ResetExtensionsButton.Location = New System.Drawing.Point(3, 5)
        Me.ResetExtensionsButton.MinimumSize = New System.Drawing.Size(100, 29)
        Me.ResetExtensionsButton.Name = "ResetExtensionsButton"
        Me.ResetExtensionsButton.Size = New System.Drawing.Size(100, 29)
        Me.ResetExtensionsButton.TabIndex = 0
        Me.ResetExtensionsButton.Text = "既定に戻す"
        Me.ResetExtensionsButton.UseVisualStyleBackColor = True
        '
        'ExtensionsNoteLabel
        '
        Me.ExtensionsNoteLabel.AutoSize = True
        Me.ExtensionsNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.ExtensionsNoteLabel.Location = New System.Drawing.Point(109, 2)
        Me.ExtensionsNoteLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.ExtensionsNoteLabel.MinimumSize = New System.Drawing.Size(0, 35)
        Me.ExtensionsNoteLabel.Name = "ExtensionsNoteLabel"
        Me.ExtensionsNoteLabel.Size = New System.Drawing.Size(420, 35)
        Me.ExtensionsNoteLabel.TabIndex = 1
        Me.ExtensionsNoteLabel.Text = "空白で区切ります。Markdown の拡張子（全般のページ）は Markdown として出します。"
        Me.ExtensionsNoteLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'HandlersCaptionLabel
        '
        Me.HandlersCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.HandlersCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.HandlersCaptionLabel.Location = New System.Drawing.Point(0, 528)
        Me.HandlersCaptionLabel.Name = "HandlersCaptionLabel"
        Me.HandlersCaptionLabel.Padding = New System.Windows.Forms.Padding(0, 6, 0, 0)
        Me.HandlersCaptionLabel.Size = New System.Drawing.Size(600, 30)
        Me.HandlersCaptionLabel.TabIndex = 17
        Me.HandlersCaptionLabel.Text = "Office 等"
        '
        'HandlersCheckBox
        '
        Me.HandlersCheckBox.Dock = System.Windows.Forms.DockStyle.Top
        Me.HandlersCheckBox.Location = New System.Drawing.Point(0, 558)
        Me.HandlersCheckBox.Name = "HandlersCheckBox"
        Me.HandlersCheckBox.Padding = New System.Windows.Forms.Padding(3, 0, 0, 0)
        Me.HandlersCheckBox.Size = New System.Drawing.Size(600, 24)
        Me.HandlersCheckBox.TabIndex = 18
        Me.HandlersCheckBox.Text = "Excel・Word などのファイルを、OS のプレビューハンドラでプレビューする"
        Me.HandlersCheckBox.UseVisualStyleBackColor = True
        '
        'KeepPanel
        '
        Me.KeepPanel.AutoSize = True
        Me.KeepPanel.Controls.Add(Me.KeepLabel)
        Me.KeepPanel.Controls.Add(Me.KeepUpDown)
        Me.KeepPanel.Controls.Add(Me.KeepUnitLabel)
        Me.KeepPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.KeepPanel.Location = New System.Drawing.Point(0, 582)
        Me.KeepPanel.Name = "KeepPanel"
        Me.KeepPanel.Size = New System.Drawing.Size(600, 29)
        Me.KeepPanel.TabIndex = 19
        '
        'KeepLabel
        '
        Me.KeepLabel.AutoSize = True
        Me.KeepLabel.Location = New System.Drawing.Point(20, 0)
        Me.KeepLabel.Margin = New System.Windows.Forms.Padding(20, 0, 3, 0)
        Me.KeepLabel.MinimumSize = New System.Drawing.Size(0, 29)
        Me.KeepLabel.Name = "KeepLabel"
        Me.KeepLabel.Size = New System.Drawing.Size(158, 29)
        Me.KeepLabel.TabIndex = 0
        Me.KeepLabel.Text = "表示の後もアプリを残す時間:"
        Me.KeepLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'KeepUpDown
        '
        Me.KeepUpDown.AccessibleName = "表示の後もアプリを残す時間（分）"
        Me.KeepUpDown.Location = New System.Drawing.Point(184, 3)
        Me.KeepUpDown.Maximum = New Decimal(New Integer() {60, 0, 0, 0})
        Me.KeepUpDown.Name = "KeepUpDown"
        Me.KeepUpDown.Size = New System.Drawing.Size(60, 23)
        Me.KeepUpDown.TabIndex = 1
        Me.KeepUpDown.Value = New Decimal(New Integer() {10, 0, 0, 0})
        '
        'KeepUnitLabel
        '
        Me.KeepUnitLabel.AutoSize = True
        Me.KeepUnitLabel.Location = New System.Drawing.Point(250, 0)
        Me.KeepUnitLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.KeepUnitLabel.MinimumSize = New System.Drawing.Size(0, 29)
        Me.KeepUnitLabel.Name = "KeepUnitLabel"
        Me.KeepUnitLabel.Size = New System.Drawing.Size(196, 29)
        Me.KeepUnitLabel.TabIndex = 2
        Me.KeepUnitLabel.Text = "分（0〜60。0 で残さない。既定 10）"
        Me.KeepUnitLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'HandlersNoteLabel
        '
        Me.HandlersNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.HandlersNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.HandlersNoteLabel.Location = New System.Drawing.Point(0, 611)
        Me.HandlersNoteLabel.Name = "HandlersNoteLabel"
        Me.HandlersNoteLabel.Size = New System.Drawing.Size(600, 76)
        Me.HandlersNoteLabel.TabIndex = 20
        Me.HandlersNoteLabel.Text = "標準エクスプローラのプレビューと同じ仕組みで、Office などのアプリを裏で起動して表示します。表示の後もアプリを残すと、次に同じ種類のファイルを選んだときに、起動を待たずに表示します（残している間、Excel・PowerPoint は 1 つあたり 150〜200 MB のメモリを使います。Word のプロセスは、この設定にかかわらず残ります）。インターネットから来たファイルは表示しません。この PC だけの設定です（設定のエクスポートでは移しません）。"
        '
        'PreviewSettingsPage
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.AutoScroll = True
        Me.Controls.Add(Me.HandlersNoteLabel)
        Me.Controls.Add(Me.KeepPanel)
        Me.Controls.Add(Me.HandlersCheckBox)
        Me.Controls.Add(Me.HandlersCaptionLabel)
        Me.Controls.Add(Me.ExtensionsButtonPanel)
        Me.Controls.Add(Me.ExtensionsTextBox)
        Me.Controls.Add(Me.ExtensionsCaptionLabel)
        Me.Controls.Add(Me.ImagesNoteLabel)
        Me.Controls.Add(Me.ImagesCheckBox)
        Me.Controls.Add(Me.ImagesCaptionLabel)
        Me.Controls.Add(Me.ReadmeCheckBox)
        Me.Controls.Add(Me.ReadmeCaptionLabel)
        Me.Controls.Add(Me.DelayNoteLabel)
        Me.Controls.Add(Me.DelayPanel)
        Me.Controls.Add(Me.DelayCaptionLabel)
        Me.Controls.Add(Me.LimitNoteLabel)
        Me.Controls.Add(Me.LimitPanel)
        Me.Controls.Add(Me.LimitCaptionLabel)
        Me.Controls.Add(Me.PositionNoteLabel)
        Me.Controls.Add(Me.PositionPanel)
        Me.Controls.Add(Me.PositionCaptionLabel)
        Me.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.Name = "PreviewSettingsPage"
        Me.Size = New System.Drawing.Size(600, 687)
        Me.PositionPanel.ResumeLayout(False)
        Me.PositionPanel.PerformLayout()
        Me.LimitPanel.ResumeLayout(False)
        Me.LimitPanel.PerformLayout()
        CType(Me.LimitUpDown, System.ComponentModel.ISupportInitialize).EndInit()
        Me.DelayPanel.ResumeLayout(False)
        Me.DelayPanel.PerformLayout()
        CType(Me.DelayUpDown, System.ComponentModel.ISupportInitialize).EndInit()
        Me.KeepPanel.ResumeLayout(False)
        Me.KeepPanel.PerformLayout()
        CType(Me.KeepUpDown, System.ComponentModel.ISupportInitialize).EndInit()
        Me.ExtensionsButtonPanel.ResumeLayout(False)
        Me.ExtensionsButtonPanel.PerformLayout()
        Me.ResumeLayout(False)
        Me.PerformLayout()

    End Sub

    Friend WithEvents LimitCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents LimitPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents LimitUpDown As System.Windows.Forms.NumericUpDown
    Friend WithEvents LimitUnitLabel As System.Windows.Forms.Label
    Friend WithEvents LimitNoteLabel As System.Windows.Forms.Label
    Friend WithEvents DelayCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents DelayPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents DelayUpDown As System.Windows.Forms.NumericUpDown
    Friend WithEvents DelayUnitLabel As System.Windows.Forms.Label
    Friend WithEvents DelayNoteLabel As System.Windows.Forms.Label
    Friend WithEvents ReadmeCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents ReadmeCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents ImagesCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents ImagesCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents ImagesNoteLabel As System.Windows.Forms.Label
    Friend WithEvents ExtensionsCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents ExtensionsTextBox As System.Windows.Forms.TextBox
    Friend WithEvents ExtensionsButtonPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents ResetExtensionsButton As System.Windows.Forms.Button
    Friend WithEvents ExtensionsNoteLabel As System.Windows.Forms.Label
    Friend WithEvents PositionCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents PositionPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents RightRadioButton As System.Windows.Forms.RadioButton
    Friend WithEvents BottomRadioButton As System.Windows.Forms.RadioButton
    Friend WithEvents PositionNoteLabel As System.Windows.Forms.Label
    Friend WithEvents HandlersCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents HandlersCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents HandlersNoteLabel As System.Windows.Forms.Label
    Friend WithEvents KeepPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents KeepLabel As System.Windows.Forms.Label
    Friend WithEvents KeepUpDown As System.Windows.Forms.NumericUpDown
    Friend WithEvents KeepUnitLabel As System.Windows.Forms.Label
End Class
