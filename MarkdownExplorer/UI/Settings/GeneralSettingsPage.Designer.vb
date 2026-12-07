<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class GeneralSettingsPage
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
        Me.UiFontCaptionLabel = New System.Windows.Forms.Label()
        Me.UiFontPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.UiFontComboBox = New System.Windows.Forms.ComboBox()
        Me.UiFontSizeUpDown = New System.Windows.Forms.NumericUpDown()
        Me.UiFontSizeLabel = New System.Windows.Forms.Label()
        Me.UiFontSampleLabel = New System.Windows.Forms.Label()
        Me.UiFontNoteLabel = New System.Windows.Forms.Label()
        Me.StartupCaptionLabel = New System.Windows.Forms.Label()
        Me.LastFolderRadioButton = New System.Windows.Forms.RadioButton()
        Me.FixedFolderPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.FixedFolderRadioButton = New System.Windows.Forms.RadioButton()
        Me.StartupFolderTextBox = New System.Windows.Forms.TextBox()
        Me.BrowseStartupButton = New System.Windows.Forms.Button()
        Me.StartupNoteLabel = New System.Windows.Forms.Label()
        Me.ViewerCaptionLabel = New System.Windows.Forms.Label()
        Me.ReuseViewerCheckBox = New System.Windows.Forms.CheckBox()
        Me.ViewerNoteLabel = New System.Windows.Forms.Label()
        Me.ExtensionsCaptionLabel = New System.Windows.Forms.Label()
        Me.ExtensionsTextBox = New System.Windows.Forms.TextBox()
        Me.ExtensionsButtonPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.ResetExtensionsButton = New System.Windows.Forms.Button()
        Me.ExtensionsNoteLabel = New System.Windows.Forms.Label()
        Me.LogCaptionLabel = New System.Windows.Forms.Label()
        Me.LogPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.LogLevelComboBox = New System.Windows.Forms.ComboBox()
        Me.LogNoteLabel = New System.Windows.Forms.Label()
        Me.UpdateCaptionLabel = New System.Windows.Forms.Label()
        Me.CheckForUpdatesCheckBox = New System.Windows.Forms.CheckBox()
        Me.UpdateNowPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.CheckNowButton = New System.Windows.Forms.Button()
        Me.CurrentVersionLabel = New System.Windows.Forms.Label()
        Me.UpdateNoteLabel = New System.Windows.Forms.Label()
        Me.TransferCaptionLabel = New System.Windows.Forms.Label()
        Me.TransferPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.ExportSettingsButton = New System.Windows.Forms.Button()
        Me.ImportSettingsButton = New System.Windows.Forms.Button()
        Me.TransferNoteLabel = New System.Windows.Forms.Label()
        Me.UiFontPanel.SuspendLayout()
        CType(Me.UiFontSizeUpDown, System.ComponentModel.ISupportInitialize).BeginInit()
        Me.FixedFolderPanel.SuspendLayout()
        Me.ExtensionsButtonPanel.SuspendLayout()
        Me.LogPanel.SuspendLayout()
        Me.UpdateNowPanel.SuspendLayout()
        Me.TransferPanel.SuspendLayout()
        Me.SuspendLayout()
        '
        'UiFontCaptionLabel
        '
        Me.UiFontCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.UiFontCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.UiFontCaptionLabel.Location = New System.Drawing.Point(0, 0)
        Me.UiFontCaptionLabel.Name = "UiFontCaptionLabel"
        Me.UiFontCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.UiFontCaptionLabel.TabIndex = 0
        Me.UiFontCaptionLabel.Text = "画面のフォント"
        '
        'UiFontPanel
        '
        Me.UiFontPanel.AutoSize = True
        Me.UiFontPanel.Controls.Add(Me.UiFontComboBox)
        Me.UiFontPanel.Controls.Add(Me.UiFontSizeUpDown)
        Me.UiFontPanel.Controls.Add(Me.UiFontSizeLabel)
        Me.UiFontPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.UiFontPanel.Location = New System.Drawing.Point(0, 24)
        Me.UiFontPanel.Name = "UiFontPanel"
        Me.UiFontPanel.Size = New System.Drawing.Size(600, 29)
        Me.UiFontPanel.TabIndex = 1
        '
        'UiFontComboBox
        '
        Me.UiFontComboBox.AccessibleName = "画面のフォント"
        Me.UiFontComboBox.AutoCompleteMode = System.Windows.Forms.AutoCompleteMode.SuggestAppend
        Me.UiFontComboBox.AutoCompleteSource = System.Windows.Forms.AutoCompleteSource.ListItems
        Me.UiFontComboBox.FormattingEnabled = True
        Me.UiFontComboBox.Location = New System.Drawing.Point(3, 3)
        Me.UiFontComboBox.Name = "UiFontComboBox"
        Me.UiFontComboBox.Size = New System.Drawing.Size(240, 23)
        Me.UiFontComboBox.TabIndex = 0
        '
        'UiFontSizeUpDown
        '
        Me.UiFontSizeUpDown.AccessibleName = "画面の文字の大きさ"
        Me.UiFontSizeUpDown.DecimalPlaces = 1
        Me.UiFontSizeUpDown.Increment = New Decimal(New Integer() {5, 0, 0, 65536})
        Me.UiFontSizeUpDown.Location = New System.Drawing.Point(249, 3)
        Me.UiFontSizeUpDown.Maximum = New Decimal(New Integer() {12, 0, 0, 0})
        Me.UiFontSizeUpDown.Minimum = New Decimal(New Integer() {8, 0, 0, 0})
        Me.UiFontSizeUpDown.Name = "UiFontSizeUpDown"
        Me.UiFontSizeUpDown.Size = New System.Drawing.Size(60, 23)
        Me.UiFontSizeUpDown.TabIndex = 1
        Me.UiFontSizeUpDown.Value = New Decimal(New Integer() {9, 0, 0, 0})
        '
        'UiFontSizeLabel
        '
        Me.UiFontSizeLabel.AutoSize = True
        Me.UiFontSizeLabel.Location = New System.Drawing.Point(315, 0)
        Me.UiFontSizeLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.UiFontSizeLabel.MinimumSize = New System.Drawing.Size(0, 29)
        Me.UiFontSizeLabel.Name = "UiFontSizeLabel"
        Me.UiFontSizeLabel.Size = New System.Drawing.Size(120, 29)
        Me.UiFontSizeLabel.TabIndex = 2
        Me.UiFontSizeLabel.Text = "pt（8〜12。既定 9）"
        Me.UiFontSizeLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'UiFontSampleLabel
        '
        Me.UiFontSampleLabel.AutoSize = True
        Me.UiFontSampleLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.UiFontSampleLabel.Location = New System.Drawing.Point(0, 53)
        Me.UiFontSampleLabel.Name = "UiFontSampleLabel"
        Me.UiFontSampleLabel.Padding = New System.Windows.Forms.Padding(3, 4, 3, 6)
        Me.UiFontSampleLabel.Size = New System.Drawing.Size(600, 25)
        Me.UiFontSampleLabel.TabIndex = 2
        Me.UiFontSampleLabel.Text = "あいうえお 漢字 ABC abc 123"
        '
        'UiFontNoteLabel
        '
        Me.UiFontNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.UiFontNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.UiFontNoteLabel.Location = New System.Drawing.Point(0, 78)
        Me.UiFontNoteLabel.Name = "UiFontNoteLabel"
        Me.UiFontNoteLabel.Size = New System.Drawing.Size(600, 56)
        Me.UiFontNoteLabel.TabIndex = 3
        Me.UiFontNoteLabel.Text = "アプリのウィンドウの文字です（既定は Meiryo UI の 9pt）。適用したら、開いているエクスプローラ・ビューワにすぐ効きます（設定ウィンドウは次に開いたときから）。メッセージ・OS のダイアログ・シェルの右クリックメニューには効きません。"
        '
        'StartupCaptionLabel
        '
        Me.StartupCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.StartupCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.StartupCaptionLabel.Location = New System.Drawing.Point(0, 0)
        Me.StartupCaptionLabel.Name = "StartupCaptionLabel"
        Me.StartupCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.StartupCaptionLabel.TabIndex = 4
        Me.StartupCaptionLabel.Text = "起動時のフォルダ"
        '
        'LastFolderRadioButton
        '
        Me.LastFolderRadioButton.Dock = System.Windows.Forms.DockStyle.Top
        Me.LastFolderRadioButton.Location = New System.Drawing.Point(0, 24)
        Me.LastFolderRadioButton.Name = "LastFolderRadioButton"
        Me.LastFolderRadioButton.Padding = New System.Windows.Forms.Padding(3, 0, 0, 0)
        Me.LastFolderRadioButton.Size = New System.Drawing.Size(600, 24)
        Me.LastFolderRadioButton.TabIndex = 5
        Me.LastFolderRadioButton.TabStop = True
        Me.LastFolderRadioButton.Text = "前回のフォルダ（最後に閉じたウィンドウで出していたフォルダ）"
        Me.LastFolderRadioButton.UseVisualStyleBackColor = True
        '
        'FixedFolderPanel
        '
        Me.FixedFolderPanel.AutoSize = True
        Me.FixedFolderPanel.Controls.Add(Me.FixedFolderRadioButton)
        Me.FixedFolderPanel.Controls.Add(Me.StartupFolderTextBox)
        Me.FixedFolderPanel.Controls.Add(Me.BrowseStartupButton)
        Me.FixedFolderPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.FixedFolderPanel.Location = New System.Drawing.Point(0, 48)
        Me.FixedFolderPanel.Name = "FixedFolderPanel"
        Me.FixedFolderPanel.Size = New System.Drawing.Size(600, 35)
        Me.FixedFolderPanel.TabIndex = 6
        '
        'FixedFolderRadioButton
        '
        Me.FixedFolderRadioButton.AutoSize = True
        Me.FixedFolderRadioButton.Location = New System.Drawing.Point(3, 3)
        Me.FixedFolderRadioButton.Margin = New System.Windows.Forms.Padding(3, 3, 3, 3)
        Me.FixedFolderRadioButton.MinimumSize = New System.Drawing.Size(0, 29)
        Me.FixedFolderRadioButton.Name = "FixedFolderRadioButton"
        Me.FixedFolderRadioButton.Padding = New System.Windows.Forms.Padding(3, 0, 0, 0)
        Me.FixedFolderRadioButton.Size = New System.Drawing.Size(90, 29)
        Me.FixedFolderRadioButton.TabIndex = 0
        Me.FixedFolderRadioButton.TabStop = True
        Me.FixedFolderRadioButton.Text = "このフォルダ"
        Me.FixedFolderRadioButton.UseVisualStyleBackColor = True
        '
        'StartupFolderTextBox
        '
        Me.StartupFolderTextBox.AccessibleName = "起動時のフォルダ"
        Me.StartupFolderTextBox.Enabled = False
        Me.StartupFolderTextBox.Location = New System.Drawing.Point(99, 6)
        Me.StartupFolderTextBox.Margin = New System.Windows.Forms.Padding(3, 6, 3, 3)
        Me.StartupFolderTextBox.Name = "StartupFolderTextBox"
        Me.StartupFolderTextBox.Size = New System.Drawing.Size(390, 23)
        Me.StartupFolderTextBox.TabIndex = 1
        '
        'BrowseStartupButton
        '
        Me.BrowseStartupButton.AutoSize = True
        Me.BrowseStartupButton.Enabled = False
        Me.BrowseStartupButton.Location = New System.Drawing.Point(495, 3)
        Me.BrowseStartupButton.MinimumSize = New System.Drawing.Size(80, 29)
        Me.BrowseStartupButton.Name = "BrowseStartupButton"
        Me.BrowseStartupButton.Size = New System.Drawing.Size(80, 29)
        Me.BrowseStartupButton.TabIndex = 2
        Me.BrowseStartupButton.Text = "参照..."
        Me.BrowseStartupButton.UseVisualStyleBackColor = True
        '
        'StartupNoteLabel
        '
        Me.StartupNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.StartupNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.StartupNoteLabel.Location = New System.Drawing.Point(0, 83)
        Me.StartupNoteLabel.Name = "StartupNoteLabel"
        Me.StartupNoteLabel.Size = New System.Drawing.Size(600, 28)
        Me.StartupNoteLabel.TabIndex = 7
        Me.StartupNoteLabel.Text = "引数なしで起動したとき（スタートメニューなど）と、新しいウィンドウ（--new-window）で開くフォルダです。"
        '
        'ViewerCaptionLabel
        '
        Me.ViewerCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ViewerCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.ViewerCaptionLabel.Location = New System.Drawing.Point(0, 111)
        Me.ViewerCaptionLabel.Name = "ViewerCaptionLabel"
        Me.ViewerCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.ViewerCaptionLabel.TabIndex = 8
        Me.ViewerCaptionLabel.Text = "ビューワのウィンドウ"
        '
        'ReuseViewerCheckBox
        '
        Me.ReuseViewerCheckBox.Dock = System.Windows.Forms.DockStyle.Top
        Me.ReuseViewerCheckBox.Location = New System.Drawing.Point(0, 135)
        Me.ReuseViewerCheckBox.Name = "ReuseViewerCheckBox"
        Me.ReuseViewerCheckBox.Padding = New System.Windows.Forms.Padding(3, 0, 0, 0)
        Me.ReuseViewerCheckBox.Size = New System.Drawing.Size(600, 24)
        Me.ReuseViewerCheckBox.TabIndex = 9
        Me.ReuseViewerCheckBox.Text = "Markdown を、最後に使ったビューワのウィンドウで開く（オフなら毎回新しいウィンドウ）"
        Me.ReuseViewerCheckBox.UseVisualStyleBackColor = True
        '
        'ViewerNoteLabel
        '
        Me.ViewerNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ViewerNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.ViewerNoteLabel.Location = New System.Drawing.Point(0, 159)
        Me.ViewerNoteLabel.Name = "ViewerNoteLabel"
        Me.ViewerNoteLabel.Size = New System.Drawing.Size(600, 28)
        Me.ViewerNoteLabel.TabIndex = 10
        Me.ViewerNoteLabel.Text = "ビューワの中のリンク・ファイルパネルから開くときは、いつもそのビューワで開きます。"
        '
        'ExtensionsCaptionLabel
        '
        Me.ExtensionsCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ExtensionsCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.ExtensionsCaptionLabel.Location = New System.Drawing.Point(0, 187)
        Me.ExtensionsCaptionLabel.Name = "ExtensionsCaptionLabel"
        Me.ExtensionsCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.ExtensionsCaptionLabel.TabIndex = 11
        Me.ExtensionsCaptionLabel.Text = "Markdown の拡張子"
        '
        'ExtensionsTextBox
        '
        Me.ExtensionsTextBox.AccessibleName = "Markdown の拡張子"
        Me.ExtensionsTextBox.Dock = System.Windows.Forms.DockStyle.Top
        Me.ExtensionsTextBox.Location = New System.Drawing.Point(0, 211)
        Me.ExtensionsTextBox.Name = "ExtensionsTextBox"
        Me.ExtensionsTextBox.Size = New System.Drawing.Size(600, 23)
        Me.ExtensionsTextBox.TabIndex = 12
        '
        'ExtensionsButtonPanel
        '
        Me.ExtensionsButtonPanel.AutoSize = True
        Me.ExtensionsButtonPanel.Controls.Add(Me.ResetExtensionsButton)
        Me.ExtensionsButtonPanel.Controls.Add(Me.ExtensionsNoteLabel)
        Me.ExtensionsButtonPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ExtensionsButtonPanel.Location = New System.Drawing.Point(0, 234)
        Me.ExtensionsButtonPanel.Name = "ExtensionsButtonPanel"
        Me.ExtensionsButtonPanel.Padding = New System.Windows.Forms.Padding(0, 2, 0, 8)
        Me.ExtensionsButtonPanel.Size = New System.Drawing.Size(600, 53)
        Me.ExtensionsButtonPanel.TabIndex = 13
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
        Me.ExtensionsNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.ExtensionsNoteLabel.Location = New System.Drawing.Point(109, 2)
        Me.ExtensionsNoteLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.ExtensionsNoteLabel.Name = "ExtensionsNoteLabel"
        Me.ExtensionsNoteLabel.Size = New System.Drawing.Size(470, 43)
        Me.ExtensionsNoteLabel.TabIndex = 1
        Me.ExtensionsNoteLabel.Text = "空白で区切ります。プレビュー・ビューワ・検索の Markdown のモード・本文索引に効きます（変えると、本文索引の対象も合わせ直します）。"
        Me.ExtensionsNoteLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'LogCaptionLabel
        '
        Me.LogCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.LogCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.LogCaptionLabel.Location = New System.Drawing.Point(0, 287)
        Me.LogCaptionLabel.Name = "LogCaptionLabel"
        Me.LogCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.LogCaptionLabel.TabIndex = 14
        Me.LogCaptionLabel.Text = "ログの詳細度"
        '
        'LogPanel
        '
        Me.LogPanel.AutoSize = True
        Me.LogPanel.Controls.Add(Me.LogLevelComboBox)
        Me.LogPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.LogPanel.Location = New System.Drawing.Point(0, 311)
        Me.LogPanel.Name = "LogPanel"
        Me.LogPanel.Size = New System.Drawing.Size(600, 29)
        Me.LogPanel.TabIndex = 15
        '
        'LogLevelComboBox
        '
        Me.LogLevelComboBox.AccessibleName = "ログの詳細度"
        Me.LogLevelComboBox.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList
        Me.LogLevelComboBox.FormattingEnabled = True
        Me.LogLevelComboBox.Items.AddRange(New Object() {"Info（ふだん）", "Debug（詳しく）"})
        Me.LogLevelComboBox.Location = New System.Drawing.Point(3, 3)
        Me.LogLevelComboBox.Name = "LogLevelComboBox"
        Me.LogLevelComboBox.Size = New System.Drawing.Size(200, 23)
        Me.LogLevelComboBox.TabIndex = 0
        '
        'LogNoteLabel
        '
        Me.LogNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.LogNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.LogNoteLabel.Location = New System.Drawing.Point(0, 340)
        Me.LogNoteLabel.Name = "LogNoteLabel"
        Me.LogNoteLabel.Size = New System.Drawing.Size(600, 40)
        Me.LogNoteLabel.TabIndex = 16
        Me.LogNoteLabel.Text = "Debug は、困ったことを調べるときだけ使います（ログが大きくなります）。適用したら、すぐ記録に効きます。ログは %LOCALAPPDATA%\MarkdownExplorer\logs にあります。"
        '
        'UpdateCaptionLabel
        '
        Me.UpdateCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.UpdateCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.UpdateCaptionLabel.Location = New System.Drawing.Point(0, 380)
        Me.UpdateCaptionLabel.Name = "UpdateCaptionLabel"
        Me.UpdateCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.UpdateCaptionLabel.TabIndex = 17
        Me.UpdateCaptionLabel.Text = "更新"
        '
        'CheckForUpdatesCheckBox
        '
        Me.CheckForUpdatesCheckBox.Dock = System.Windows.Forms.DockStyle.Top
        Me.CheckForUpdatesCheckBox.Location = New System.Drawing.Point(0, 404)
        Me.CheckForUpdatesCheckBox.Name = "CheckForUpdatesCheckBox"
        Me.CheckForUpdatesCheckBox.Padding = New System.Windows.Forms.Padding(3, 0, 0, 0)
        Me.CheckForUpdatesCheckBox.Size = New System.Drawing.Size(600, 26)
        Me.CheckForUpdatesCheckBox.TabIndex = 18
        Me.CheckForUpdatesCheckBox.Text = "起動時に新しい版を確かめる（GitHub に接続します）"
        Me.CheckForUpdatesCheckBox.UseVisualStyleBackColor = True
        '
        'UpdateNowPanel
        '
        Me.UpdateNowPanel.AutoSize = True
        Me.UpdateNowPanel.Controls.Add(Me.CheckNowButton)
        Me.UpdateNowPanel.Controls.Add(Me.CurrentVersionLabel)
        Me.UpdateNowPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.UpdateNowPanel.Location = New System.Drawing.Point(0, 430)
        Me.UpdateNowPanel.Name = "UpdateNowPanel"
        Me.UpdateNowPanel.Size = New System.Drawing.Size(600, 35)
        Me.UpdateNowPanel.TabIndex = 19
        '
        'CheckNowButton
        '
        Me.CheckNowButton.AutoSize = True
        Me.CheckNowButton.Location = New System.Drawing.Point(3, 3)
        Me.CheckNowButton.MinimumSize = New System.Drawing.Size(110, 29)
        Me.CheckNowButton.Name = "CheckNowButton"
        Me.CheckNowButton.Size = New System.Drawing.Size(110, 29)
        Me.CheckNowButton.TabIndex = 0
        Me.CheckNowButton.Text = "今すぐ確かめる"
        Me.CheckNowButton.UseVisualStyleBackColor = True
        '
        'CurrentVersionLabel
        '
        Me.CurrentVersionLabel.AutoSize = True
        Me.CurrentVersionLabel.Location = New System.Drawing.Point(119, 0)
        Me.CurrentVersionLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.CurrentVersionLabel.MinimumSize = New System.Drawing.Size(0, 35)
        Me.CurrentVersionLabel.Name = "CurrentVersionLabel"
        Me.CurrentVersionLabel.Size = New System.Drawing.Size(55, 35)
        Me.CurrentVersionLabel.TabIndex = 1
        Me.CurrentVersionLabel.Text = "今の版:"
        Me.CurrentVersionLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'UpdateNoteLabel
        '
        Me.UpdateNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.UpdateNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.UpdateNoteLabel.Location = New System.Drawing.Point(0, 465)
        Me.UpdateNoteLabel.Name = "UpdateNoteLabel"
        Me.UpdateNoteLabel.Size = New System.Drawing.Size(600, 40)
        Me.UpdateNoteLabel.TabIndex = 20
        Me.UpdateNoteLabel.Text = "オンにすると、起動のたびに GitHub のリリースで新しい版を確かめ、あれば更新するかを聞きます（確かめられないときは何も出しません）。「今すぐ確かめる」は、OK・適用を待たずにすぐ確かめます。この設定は、設定のインポートで写しません。"
        '
        'TransferCaptionLabel
        '
        Me.TransferCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.TransferCaptionLabel.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.TransferCaptionLabel.Location = New System.Drawing.Point(0, 505)
        Me.TransferCaptionLabel.Name = "TransferCaptionLabel"
        Me.TransferCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.TransferCaptionLabel.TabIndex = 21
        Me.TransferCaptionLabel.Text = "設定のエクスポート／インポート"
        '
        'TransferPanel
        '
        Me.TransferPanel.AutoSize = True
        Me.TransferPanel.Controls.Add(Me.ExportSettingsButton)
        Me.TransferPanel.Controls.Add(Me.ImportSettingsButton)
        Me.TransferPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.TransferPanel.Location = New System.Drawing.Point(0, 529)
        Me.TransferPanel.Name = "TransferPanel"
        Me.TransferPanel.Size = New System.Drawing.Size(600, 35)
        Me.TransferPanel.TabIndex = 22
        '
        'ExportSettingsButton
        '
        Me.ExportSettingsButton.AutoSize = True
        Me.ExportSettingsButton.Location = New System.Drawing.Point(3, 3)
        Me.ExportSettingsButton.MinimumSize = New System.Drawing.Size(110, 29)
        Me.ExportSettingsButton.Name = "ExportSettingsButton"
        Me.ExportSettingsButton.Size = New System.Drawing.Size(110, 29)
        Me.ExportSettingsButton.TabIndex = 0
        Me.ExportSettingsButton.Text = "エクスポート..."
        Me.ExportSettingsButton.UseVisualStyleBackColor = True
        '
        'ImportSettingsButton
        '
        Me.ImportSettingsButton.AutoSize = True
        Me.ImportSettingsButton.Location = New System.Drawing.Point(119, 3)
        Me.ImportSettingsButton.MinimumSize = New System.Drawing.Size(110, 29)
        Me.ImportSettingsButton.Name = "ImportSettingsButton"
        Me.ImportSettingsButton.Size = New System.Drawing.Size(110, 29)
        Me.ImportSettingsButton.TabIndex = 1
        Me.ImportSettingsButton.Text = "インポート..."
        Me.ImportSettingsButton.UseVisualStyleBackColor = True
        '
        'TransferNoteLabel
        '
        Me.TransferNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.TransferNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.TransferNoteLabel.Location = New System.Drawing.Point(0, 564)
        Me.TransferNoteLabel.Name = "TransferNoteLabel"
        Me.TransferNoteLabel.Size = New System.Drawing.Size(600, 60)
        Me.TransferNoteLabel.TabIndex = 23
        Me.TransferNoteLabel.Text = "インポートした値は各ページに入るだけで、OK・適用を押すまで適用しません。ピン・利用の記録と、端末ごとの値（起動時のフォルダ・外部アプリ・独自 CSS のパス・記録しない場所・確かめない exe など）は取り込みません。"
        '
        'GeneralSettingsPage
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.AutoScroll = True
        Me.Controls.Add(Me.TransferNoteLabel)
        Me.Controls.Add(Me.TransferPanel)
        Me.Controls.Add(Me.TransferCaptionLabel)
        Me.Controls.Add(Me.UpdateNoteLabel)
        Me.Controls.Add(Me.UpdateNowPanel)
        Me.Controls.Add(Me.CheckForUpdatesCheckBox)
        Me.Controls.Add(Me.UpdateCaptionLabel)
        Me.Controls.Add(Me.LogNoteLabel)
        Me.Controls.Add(Me.LogPanel)
        Me.Controls.Add(Me.LogCaptionLabel)
        Me.Controls.Add(Me.ExtensionsButtonPanel)
        Me.Controls.Add(Me.ExtensionsTextBox)
        Me.Controls.Add(Me.ExtensionsCaptionLabel)
        Me.Controls.Add(Me.ViewerNoteLabel)
        Me.Controls.Add(Me.ReuseViewerCheckBox)
        Me.Controls.Add(Me.ViewerCaptionLabel)
        Me.Controls.Add(Me.StartupNoteLabel)
        Me.Controls.Add(Me.FixedFolderPanel)
        Me.Controls.Add(Me.LastFolderRadioButton)
        Me.Controls.Add(Me.StartupCaptionLabel)
        Me.Controls.Add(Me.UiFontNoteLabel)
        Me.Controls.Add(Me.UiFontSampleLabel)
        Me.Controls.Add(Me.UiFontPanel)
        Me.Controls.Add(Me.UiFontCaptionLabel)
        Me.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.Name = "GeneralSettingsPage"
        Me.Size = New System.Drawing.Size(600, 625)
        Me.UiFontPanel.ResumeLayout(False)
        Me.UiFontPanel.PerformLayout()
        CType(Me.UiFontSizeUpDown, System.ComponentModel.ISupportInitialize).EndInit()
        Me.FixedFolderPanel.ResumeLayout(False)
        Me.FixedFolderPanel.PerformLayout()
        Me.ExtensionsButtonPanel.ResumeLayout(False)
        Me.ExtensionsButtonPanel.PerformLayout()
        Me.LogPanel.ResumeLayout(False)
        Me.UpdateNowPanel.ResumeLayout(False)
        Me.UpdateNowPanel.PerformLayout()
        Me.TransferPanel.ResumeLayout(False)
        Me.TransferPanel.PerformLayout()
        Me.ResumeLayout(False)
        Me.PerformLayout()

    End Sub

    Friend WithEvents StartupCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents LastFolderRadioButton As System.Windows.Forms.RadioButton
    Friend WithEvents FixedFolderPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents FixedFolderRadioButton As System.Windows.Forms.RadioButton
    Friend WithEvents StartupFolderTextBox As System.Windows.Forms.TextBox
    Friend WithEvents BrowseStartupButton As System.Windows.Forms.Button
    Friend WithEvents StartupNoteLabel As System.Windows.Forms.Label
    Friend WithEvents ViewerCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents ReuseViewerCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents ViewerNoteLabel As System.Windows.Forms.Label
    Friend WithEvents ExtensionsCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents ExtensionsTextBox As System.Windows.Forms.TextBox
    Friend WithEvents ExtensionsButtonPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents ResetExtensionsButton As System.Windows.Forms.Button
    Friend WithEvents ExtensionsNoteLabel As System.Windows.Forms.Label
    Friend WithEvents LogCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents LogPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents LogLevelComboBox As System.Windows.Forms.ComboBox
    Friend WithEvents LogNoteLabel As System.Windows.Forms.Label
    Friend WithEvents UpdateCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents CheckForUpdatesCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents UpdateNowPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents CheckNowButton As System.Windows.Forms.Button
    Friend WithEvents CurrentVersionLabel As System.Windows.Forms.Label
    Friend WithEvents UpdateNoteLabel As System.Windows.Forms.Label
    Friend WithEvents TransferCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents TransferPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents ExportSettingsButton As System.Windows.Forms.Button
    Friend WithEvents ImportSettingsButton As System.Windows.Forms.Button
    Friend WithEvents TransferNoteLabel As System.Windows.Forms.Label
    Friend WithEvents UiFontCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents UiFontPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents UiFontComboBox As System.Windows.Forms.ComboBox
    Friend WithEvents UiFontSizeUpDown As System.Windows.Forms.NumericUpDown
    Friend WithEvents UiFontSizeLabel As System.Windows.Forms.Label
    Friend WithEvents UiFontSampleLabel As System.Windows.Forms.Label
    Friend WithEvents UiFontNoteLabel As System.Windows.Forms.Label
End Class
