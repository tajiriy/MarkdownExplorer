<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class StyleEditorForm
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
        Me.MainSplit = New System.Windows.Forms.SplitContainer()
        Me.PartList = New System.Windows.Forms.ListBox()
        Me.EditSplit = New System.Windows.Forms.SplitContainer()
        Me.ItemGrid = New System.Windows.Forms.PropertyGrid()
        Me.ItemMenu = New System.Windows.Forms.ContextMenuStrip(Me.components)
        Me.ResetItemMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.SampleHost = New System.Windows.Forms.Panel()
        Me.SampleView = New Microsoft.Web.WebView2.WinForms.WebView2()
        Me.SampleGuidePanel = New System.Windows.Forms.Panel()
        Me.SampleGuideLabel = New System.Windows.Forms.Label()
        Me.SampleBar = New System.Windows.Forms.Panel()
        Me.DisplayLabel = New System.Windows.Forms.Label()
        Me.DisplayComboBox = New System.Windows.Forms.ComboBox()
        Me.SchemeLabel = New System.Windows.Forms.Label()
        Me.SchemeComboBox = New System.Windows.Forms.ComboBox()
        Me.LookLabel = New System.Windows.Forms.Label()
        Me.LookComboBox = New System.Windows.Forms.ComboBox()
        Me.ButtonPanel = New System.Windows.Forms.Panel()
        Me.ResetPartButton = New System.Windows.Forms.Button()
        Me.OpenCssButton = New System.Windows.Forms.Button()
        Me.NoticeLabel = New System.Windows.Forms.Label()
        Me.SaveButton = New System.Windows.Forms.Button()
        Me.CloseButton = New System.Windows.Forms.Button()
        CType(Me.MainSplit, System.ComponentModel.ISupportInitialize).BeginInit()
        Me.MainSplit.Panel1.SuspendLayout()
        Me.MainSplit.Panel2.SuspendLayout()
        Me.MainSplit.SuspendLayout()
        CType(Me.EditSplit, System.ComponentModel.ISupportInitialize).BeginInit()
        Me.EditSplit.Panel1.SuspendLayout()
        Me.EditSplit.Panel2.SuspendLayout()
        Me.EditSplit.SuspendLayout()
        Me.ItemMenu.SuspendLayout()
        Me.SampleHost.SuspendLayout()
        CType(Me.SampleView, System.ComponentModel.ISupportInitialize).BeginInit()
        Me.SampleGuidePanel.SuspendLayout()
        Me.SampleBar.SuspendLayout()
        Me.ButtonPanel.SuspendLayout()
        Me.SuspendLayout()
        '
        'MainSplit
        '
        Me.MainSplit.Dock = System.Windows.Forms.DockStyle.Fill
        Me.MainSplit.FixedPanel = System.Windows.Forms.FixedPanel.Panel1
        Me.MainSplit.Location = New System.Drawing.Point(0, 0)
        Me.MainSplit.Name = "MainSplit"
        '
        'MainSplit.Panel1
        '
        Me.MainSplit.Panel1.Controls.Add(Me.PartList)
        Me.MainSplit.Panel1MinSize = 80
        '
        'MainSplit.Panel2
        '
        Me.MainSplit.Panel2.Controls.Add(Me.EditSplit)
        Me.MainSplit.Panel2MinSize = 300
        Me.MainSplit.Size = New System.Drawing.Size(1084, 635)
        Me.MainSplit.SplitterDistance = 150
        Me.MainSplit.TabIndex = 0
        Me.MainSplit.TabStop = False
        '
        'PartList
        '
        Me.PartList.AccessibleName = "部位"
        Me.PartList.Dock = System.Windows.Forms.DockStyle.Fill
        Me.PartList.FormattingEnabled = True
        Me.PartList.IntegralHeight = False
        Me.PartList.ItemHeight = 15
        Me.PartList.Location = New System.Drawing.Point(0, 0)
        Me.PartList.Name = "PartList"
        Me.PartList.Size = New System.Drawing.Size(150, 635)
        Me.PartList.TabIndex = 0
        '
        'EditSplit
        '
        Me.EditSplit.Dock = System.Windows.Forms.DockStyle.Fill
        Me.EditSplit.FixedPanel = System.Windows.Forms.FixedPanel.Panel1
        Me.EditSplit.Location = New System.Drawing.Point(0, 0)
        Me.EditSplit.Name = "EditSplit"
        '
        'EditSplit.Panel1
        '
        Me.EditSplit.Panel1.Controls.Add(Me.ItemGrid)
        Me.EditSplit.Panel1MinSize = 200
        '
        'EditSplit.Panel2
        '
        Me.EditSplit.Panel2.Controls.Add(Me.SampleHost)
        Me.EditSplit.Panel2.Controls.Add(Me.SampleBar)
        Me.EditSplit.Panel2MinSize = 200
        Me.EditSplit.Size = New System.Drawing.Size(930, 635)
        Me.EditSplit.SplitterDistance = 420
        Me.EditSplit.TabIndex = 0
        Me.EditSplit.TabStop = False
        '
        'ItemGrid
        '
        Me.ItemGrid.AccessibleName = "項目"
        Me.ItemGrid.ContextMenuStrip = Me.ItemMenu
        Me.ItemGrid.Dock = System.Windows.Forms.DockStyle.Fill
        Me.ItemGrid.HelpVisible = True
        Me.ItemGrid.Location = New System.Drawing.Point(0, 0)
        Me.ItemGrid.Name = "ItemGrid"
        Me.ItemGrid.PropertySort = System.Windows.Forms.PropertySort.NoSort
        Me.ItemGrid.Size = New System.Drawing.Size(420, 635)
        Me.ItemGrid.TabIndex = 0
        Me.ItemGrid.ToolbarVisible = False
        '
        'ItemMenu
        '
        Me.ItemMenu.Items.AddRange(New System.Windows.Forms.ToolStripItem() {Me.ResetItemMenuItem})
        Me.ItemMenu.Name = "ItemMenu"
        Me.ItemMenu.Size = New System.Drawing.Size(137, 26)
        '
        'ResetItemMenuItem
        '
        Me.ResetItemMenuItem.Name = "ResetItemMenuItem"
        Me.ResetItemMenuItem.Size = New System.Drawing.Size(136, 22)
        Me.ResetItemMenuItem.Text = "既定に戻す"
        '
        'SampleHost
        '
        Me.SampleHost.Controls.Add(Me.SampleView)
        Me.SampleHost.Controls.Add(Me.SampleGuidePanel)
        Me.SampleHost.Dock = System.Windows.Forms.DockStyle.Fill
        Me.SampleHost.Location = New System.Drawing.Point(0, 34)
        Me.SampleHost.Name = "SampleHost"
        Me.SampleHost.Size = New System.Drawing.Size(506, 601)
        Me.SampleHost.TabIndex = 1
        '
        'SampleView
        '
        Me.SampleView.AccessibleName = "見本"
        Me.SampleView.AllowExternalDrop = False
        Me.SampleView.CreationProperties = Nothing
        Me.SampleView.DefaultBackgroundColor = System.Drawing.Color.White
        Me.SampleView.Dock = System.Windows.Forms.DockStyle.Fill
        Me.SampleView.Location = New System.Drawing.Point(0, 0)
        Me.SampleView.Name = "SampleView"
        Me.SampleView.Size = New System.Drawing.Size(506, 601)
        Me.SampleView.TabIndex = 0
        Me.SampleView.ZoomFactor = 1.0R
        '
        'SampleGuidePanel
        '
        Me.SampleGuidePanel.Controls.Add(Me.SampleGuideLabel)
        Me.SampleGuidePanel.Dock = System.Windows.Forms.DockStyle.Fill
        Me.SampleGuidePanel.Location = New System.Drawing.Point(0, 0)
        Me.SampleGuidePanel.Name = "SampleGuidePanel"
        Me.SampleGuidePanel.Padding = New System.Windows.Forms.Padding(16)
        Me.SampleGuidePanel.Size = New System.Drawing.Size(506, 601)
        Me.SampleGuidePanel.TabIndex = 1
        Me.SampleGuidePanel.Visible = False
        '
        'SampleGuideLabel
        '
        Me.SampleGuideLabel.Dock = System.Windows.Forms.DockStyle.Fill
        Me.SampleGuideLabel.Location = New System.Drawing.Point(16, 16)
        Me.SampleGuideLabel.Name = "SampleGuideLabel"
        Me.SampleGuideLabel.Size = New System.Drawing.Size(474, 569)
        Me.SampleGuideLabel.TabIndex = 0
        Me.SampleGuideLabel.Text = "見本を出せません。項目の編集と保存はできます。"
        '
        'SampleBar
        '
        Me.SampleBar.Controls.Add(Me.DisplayLabel)
        Me.SampleBar.Controls.Add(Me.DisplayComboBox)
        Me.SampleBar.Controls.Add(Me.SchemeLabel)
        Me.SampleBar.Controls.Add(Me.SchemeComboBox)
        Me.SampleBar.Controls.Add(Me.LookLabel)
        Me.SampleBar.Controls.Add(Me.LookComboBox)
        Me.SampleBar.Dock = System.Windows.Forms.DockStyle.Top
        Me.SampleBar.Location = New System.Drawing.Point(0, 0)
        Me.SampleBar.Name = "SampleBar"
        Me.SampleBar.Size = New System.Drawing.Size(506, 34)
        Me.SampleBar.TabIndex = 0
        '
        'DisplayLabel
        '
        Me.DisplayLabel.AutoSize = True
        Me.DisplayLabel.Location = New System.Drawing.Point(6, 10)
        Me.DisplayLabel.Name = "DisplayLabel"
        Me.DisplayLabel.Size = New System.Drawing.Size(34, 15)
        Me.DisplayLabel.TabIndex = 0
        Me.DisplayLabel.Text = "表示:"
        '
        'DisplayComboBox
        '
        Me.DisplayComboBox.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList
        Me.DisplayComboBox.FormattingEnabled = True
        Me.DisplayComboBox.Items.AddRange(New Object() {"ビューワ", "プレビュー"})
        Me.DisplayComboBox.Location = New System.Drawing.Point(44, 6)
        Me.DisplayComboBox.Name = "DisplayComboBox"
        Me.DisplayComboBox.Size = New System.Drawing.Size(92, 23)
        Me.DisplayComboBox.TabIndex = 1
        '
        'SchemeLabel
        '
        Me.SchemeLabel.AutoSize = True
        Me.SchemeLabel.Location = New System.Drawing.Point(148, 10)
        Me.SchemeLabel.Name = "SchemeLabel"
        Me.SchemeLabel.Size = New System.Drawing.Size(34, 15)
        Me.SchemeLabel.TabIndex = 2
        Me.SchemeLabel.Text = "配色:"
        '
        'SchemeComboBox
        '
        Me.SchemeComboBox.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList
        Me.SchemeComboBox.FormattingEnabled = True
        Me.SchemeComboBox.Items.AddRange(New Object() {"ライト", "ダーク"})
        Me.SchemeComboBox.Location = New System.Drawing.Point(186, 6)
        Me.SchemeComboBox.Name = "SchemeComboBox"
        Me.SchemeComboBox.Size = New System.Drawing.Size(80, 23)
        Me.SchemeComboBox.TabIndex = 3
        '
        'LookLabel
        '
        Me.LookLabel.AutoSize = True
        Me.LookLabel.Location = New System.Drawing.Point(278, 10)
        Me.LookLabel.Name = "LookLabel"
        Me.LookLabel.Size = New System.Drawing.Size(46, 15)
        Me.LookLabel.TabIndex = 4
        Me.LookLabel.Text = "スタイル:"
        '
        'LookComboBox
        '
        Me.LookComboBox.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList
        Me.LookComboBox.FormattingEnabled = True
        Me.LookComboBox.Items.AddRange(New Object() {"読みやすさ重視", "GitHub"})
        Me.LookComboBox.Location = New System.Drawing.Point(328, 6)
        Me.LookComboBox.Name = "LookComboBox"
        Me.LookComboBox.Size = New System.Drawing.Size(120, 23)
        Me.LookComboBox.TabIndex = 5
        '
        'ButtonPanel
        '
        Me.ButtonPanel.Controls.Add(Me.ResetPartButton)
        Me.ButtonPanel.Controls.Add(Me.OpenCssButton)
        Me.ButtonPanel.Controls.Add(Me.NoticeLabel)
        Me.ButtonPanel.Controls.Add(Me.SaveButton)
        Me.ButtonPanel.Controls.Add(Me.CloseButton)
        Me.ButtonPanel.Dock = System.Windows.Forms.DockStyle.Bottom
        Me.ButtonPanel.Location = New System.Drawing.Point(0, 635)
        Me.ButtonPanel.Name = "ButtonPanel"
        Me.ButtonPanel.Size = New System.Drawing.Size(1084, 46)
        Me.ButtonPanel.TabIndex = 1
        '
        'ResetPartButton
        '
        Me.ResetPartButton.Location = New System.Drawing.Point(12, 9)
        Me.ResetPartButton.Name = "ResetPartButton"
        Me.ResetPartButton.Size = New System.Drawing.Size(150, 27)
        Me.ResetPartButton.TabIndex = 0
        Me.ResetPartButton.Text = "この部位を既定に戻す"
        Me.ResetPartButton.UseVisualStyleBackColor = True
        '
        'OpenCssButton
        '
        Me.OpenCssButton.Location = New System.Drawing.Point(168, 9)
        Me.OpenCssButton.Name = "OpenCssButton"
        Me.OpenCssButton.Size = New System.Drawing.Size(150, 27)
        Me.OpenCssButton.TabIndex = 1
        Me.OpenCssButton.Text = "CSS をエディタで開く"
        Me.OpenCssButton.UseVisualStyleBackColor = True
        '
        'NoticeLabel
        '
        Me.NoticeLabel.Anchor = CType(((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Left) _
            Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.NoticeLabel.AutoEllipsis = True
        Me.NoticeLabel.UseMnemonic = False
        Me.NoticeLabel.Location = New System.Drawing.Point(328, 9)
        Me.NoticeLabel.Name = "NoticeLabel"
        Me.NoticeLabel.Size = New System.Drawing.Size(552, 27)
        Me.NoticeLabel.TabIndex = 2
        Me.NoticeLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'SaveButton
        '
        Me.SaveButton.Anchor = CType((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.SaveButton.Location = New System.Drawing.Point(894, 9)
        Me.SaveButton.Name = "SaveButton"
        Me.SaveButton.Size = New System.Drawing.Size(86, 27)
        Me.SaveButton.TabIndex = 3
        Me.SaveButton.Text = "保存"
        Me.SaveButton.UseVisualStyleBackColor = True
        '
        'CloseButton
        '
        Me.CloseButton.Anchor = CType((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.CloseButton.Location = New System.Drawing.Point(986, 9)
        Me.CloseButton.Name = "CloseButton"
        Me.CloseButton.Size = New System.Drawing.Size(86, 27)
        Me.CloseButton.TabIndex = 4
        Me.CloseButton.Text = "閉じる"
        Me.CloseButton.UseVisualStyleBackColor = True
        '
        'StyleEditorForm
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.ClientSize = New System.Drawing.Size(1084, 681)
        Me.Controls.Add(Me.MainSplit)
        Me.Controls.Add(Me.ButtonPanel)
        Me.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.MinimumSize = New System.Drawing.Size(760, 480)
        Me.Name = "StyleEditorForm"
        Me.ShowIcon = True
        Me.StartPosition = System.Windows.Forms.FormStartPosition.Manual
        Me.Text = "スタイルエディタ"
        Me.MainSplit.Panel1.ResumeLayout(False)
        Me.MainSplit.Panel2.ResumeLayout(False)
        CType(Me.MainSplit, System.ComponentModel.ISupportInitialize).EndInit()
        Me.MainSplit.ResumeLayout(False)
        Me.EditSplit.Panel1.ResumeLayout(False)
        Me.EditSplit.Panel2.ResumeLayout(False)
        CType(Me.EditSplit, System.ComponentModel.ISupportInitialize).EndInit()
        Me.EditSplit.ResumeLayout(False)
        Me.ItemMenu.ResumeLayout(False)
        Me.SampleHost.ResumeLayout(False)
        CType(Me.SampleView, System.ComponentModel.ISupportInitialize).EndInit()
        Me.SampleGuidePanel.ResumeLayout(False)
        Me.SampleBar.ResumeLayout(False)
        Me.SampleBar.PerformLayout()
        Me.ButtonPanel.ResumeLayout(False)
        Me.ResumeLayout(False)

    End Sub

    Friend WithEvents MainSplit As System.Windows.Forms.SplitContainer
    Friend WithEvents PartList As System.Windows.Forms.ListBox
    Friend WithEvents EditSplit As System.Windows.Forms.SplitContainer
    Friend WithEvents ItemGrid As System.Windows.Forms.PropertyGrid
    Friend WithEvents ItemMenu As System.Windows.Forms.ContextMenuStrip
    Friend WithEvents ResetItemMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents SampleHost As System.Windows.Forms.Panel
    Friend WithEvents SampleView As Microsoft.Web.WebView2.WinForms.WebView2
    Friend WithEvents SampleGuidePanel As System.Windows.Forms.Panel
    Friend WithEvents SampleGuideLabel As System.Windows.Forms.Label
    Friend WithEvents SampleBar As System.Windows.Forms.Panel
    Friend WithEvents DisplayLabel As System.Windows.Forms.Label
    Friend WithEvents DisplayComboBox As System.Windows.Forms.ComboBox
    Friend WithEvents SchemeLabel As System.Windows.Forms.Label
    Friend WithEvents SchemeComboBox As System.Windows.Forms.ComboBox
    Friend WithEvents LookLabel As System.Windows.Forms.Label
    Friend WithEvents LookComboBox As System.Windows.Forms.ComboBox
    Friend WithEvents ButtonPanel As System.Windows.Forms.Panel
    Friend WithEvents ResetPartButton As System.Windows.Forms.Button
    Friend WithEvents OpenCssButton As System.Windows.Forms.Button
    Friend WithEvents NoticeLabel As System.Windows.Forms.Label
    Friend WithEvents SaveButton As System.Windows.Forms.Button
    Friend WithEvents CloseButton As System.Windows.Forms.Button
End Class
