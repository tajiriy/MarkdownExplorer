<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class ExternalAppsSettingsPage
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
        Me.EditorCaptionLabel = New System.Windows.Forms.Label()
        Me.EditorPathPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.EditorPathLabel = New System.Windows.Forms.Label()
        Me.EditorPathTextBox = New System.Windows.Forms.TextBox()
        Me.BrowseEditorButton = New System.Windows.Forms.Button()
        Me.EditorArgumentsPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.EditorArgumentsLabel = New System.Windows.Forms.Label()
        Me.EditorArgumentsTextBox = New System.Windows.Forms.TextBox()
        Me.EditorNoteLabel = New System.Windows.Forms.Label()
        Me.TerminalCaptionLabel = New System.Windows.Forms.Label()
        Me.TerminalPathPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.TerminalPathLabel = New System.Windows.Forms.Label()
        Me.TerminalPathTextBox = New System.Windows.Forms.TextBox()
        Me.BrowseTerminalButton = New System.Windows.Forms.Button()
        Me.TerminalArgumentsPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.TerminalArgumentsLabel = New System.Windows.Forms.Label()
        Me.TerminalArgumentsTextBox = New System.Windows.Forms.TextBox()
        Me.TerminalNoteLabel = New System.Windows.Forms.Label()
        Me.EditorPathPanel.SuspendLayout()
        Me.EditorArgumentsPanel.SuspendLayout()
        Me.TerminalPathPanel.SuspendLayout()
        Me.TerminalArgumentsPanel.SuspendLayout()
        Me.SuspendLayout()
        '
        'EditorCaptionLabel
        '
        Me.EditorCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.EditorCaptionLabel.Font = New System.Drawing.Font("Yu Gothic UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.EditorCaptionLabel.Location = New System.Drawing.Point(0, 0)
        Me.EditorCaptionLabel.Name = "EditorCaptionLabel"
        Me.EditorCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.EditorCaptionLabel.TabIndex = 0
        Me.EditorCaptionLabel.Text = "外部エディタ"
        '
        'EditorPathPanel
        '
        Me.EditorPathPanel.AutoSize = True
        Me.EditorPathPanel.Controls.Add(Me.EditorPathLabel)
        Me.EditorPathPanel.Controls.Add(Me.EditorPathTextBox)
        Me.EditorPathPanel.Controls.Add(Me.BrowseEditorButton)
        Me.EditorPathPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.EditorPathPanel.Location = New System.Drawing.Point(0, 24)
        Me.EditorPathPanel.Name = "EditorPathPanel"
        Me.EditorPathPanel.Size = New System.Drawing.Size(600, 35)
        Me.EditorPathPanel.TabIndex = 1
        '
        'EditorPathLabel
        '
        Me.EditorPathLabel.Location = New System.Drawing.Point(3, 0)
        Me.EditorPathLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.EditorPathLabel.Name = "EditorPathLabel"
        Me.EditorPathLabel.Size = New System.Drawing.Size(80, 35)
        Me.EditorPathLabel.TabIndex = 0
        Me.EditorPathLabel.Text = "実行ファイル"
        Me.EditorPathLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'EditorPathTextBox
        '
        Me.EditorPathTextBox.AccessibleName = "外部エディタの実行ファイル"
        Me.EditorPathTextBox.Location = New System.Drawing.Point(89, 6)
        Me.EditorPathTextBox.Margin = New System.Windows.Forms.Padding(3, 6, 3, 3)
        Me.EditorPathTextBox.Name = "EditorPathTextBox"
        Me.EditorPathTextBox.Size = New System.Drawing.Size(400, 23)
        Me.EditorPathTextBox.TabIndex = 1
        '
        'BrowseEditorButton
        '
        Me.BrowseEditorButton.AutoSize = True
        Me.BrowseEditorButton.Location = New System.Drawing.Point(495, 3)
        Me.BrowseEditorButton.MinimumSize = New System.Drawing.Size(80, 29)
        Me.BrowseEditorButton.Name = "BrowseEditorButton"
        Me.BrowseEditorButton.Size = New System.Drawing.Size(80, 29)
        Me.BrowseEditorButton.TabIndex = 2
        Me.BrowseEditorButton.Text = "参照..."
        Me.BrowseEditorButton.UseVisualStyleBackColor = True
        '
        'EditorArgumentsPanel
        '
        Me.EditorArgumentsPanel.AutoSize = True
        Me.EditorArgumentsPanel.Controls.Add(Me.EditorArgumentsLabel)
        Me.EditorArgumentsPanel.Controls.Add(Me.EditorArgumentsTextBox)
        Me.EditorArgumentsPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.EditorArgumentsPanel.Location = New System.Drawing.Point(0, 59)
        Me.EditorArgumentsPanel.Name = "EditorArgumentsPanel"
        Me.EditorArgumentsPanel.Size = New System.Drawing.Size(600, 35)
        Me.EditorArgumentsPanel.TabIndex = 2
        '
        'EditorArgumentsLabel
        '
        Me.EditorArgumentsLabel.Location = New System.Drawing.Point(3, 0)
        Me.EditorArgumentsLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.EditorArgumentsLabel.Name = "EditorArgumentsLabel"
        Me.EditorArgumentsLabel.Size = New System.Drawing.Size(80, 35)
        Me.EditorArgumentsLabel.TabIndex = 0
        Me.EditorArgumentsLabel.Text = "引数"
        Me.EditorArgumentsLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'EditorArgumentsTextBox
        '
        Me.EditorArgumentsTextBox.AccessibleName = "外部エディタの引数"
        Me.EditorArgumentsTextBox.Location = New System.Drawing.Point(89, 6)
        Me.EditorArgumentsTextBox.Margin = New System.Windows.Forms.Padding(3, 6, 3, 3)
        Me.EditorArgumentsTextBox.Name = "EditorArgumentsTextBox"
        Me.EditorArgumentsTextBox.Size = New System.Drawing.Size(400, 23)
        Me.EditorArgumentsTextBox.TabIndex = 1
        '
        'EditorNoteLabel
        '
        Me.EditorNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.EditorNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.EditorNoteLabel.Location = New System.Drawing.Point(0, 94)
        Me.EditorNoteLabel.Name = "EditorNoteLabel"
        Me.EditorNoteLabel.Padding = New System.Windows.Forms.Padding(0, 0, 0, 8)
        Me.EditorNoteLabel.Size = New System.Drawing.Size(600, 52)
        Me.EditorNoteLabel.TabIndex = 3
        Me.EditorNoteLabel.Text = "実行ファイルは絶対パスで指定します。空なら、使うときに VS Code を探して入れます（なければメモ帳）。引数の {path} はファイルのパス、{line} は行の番号に置き換えます（例: VS Code は -g ""{path}:{line}""。空なら ""{path}""）。"
        '
        'TerminalCaptionLabel
        '
        Me.TerminalCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.TerminalCaptionLabel.Font = New System.Drawing.Font("Yu Gothic UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.TerminalCaptionLabel.Location = New System.Drawing.Point(0, 146)
        Me.TerminalCaptionLabel.Name = "TerminalCaptionLabel"
        Me.TerminalCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.TerminalCaptionLabel.TabIndex = 4
        Me.TerminalCaptionLabel.Text = "ターミナル"
        '
        'TerminalPathPanel
        '
        Me.TerminalPathPanel.AutoSize = True
        Me.TerminalPathPanel.Controls.Add(Me.TerminalPathLabel)
        Me.TerminalPathPanel.Controls.Add(Me.TerminalPathTextBox)
        Me.TerminalPathPanel.Controls.Add(Me.BrowseTerminalButton)
        Me.TerminalPathPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.TerminalPathPanel.Location = New System.Drawing.Point(0, 170)
        Me.TerminalPathPanel.Name = "TerminalPathPanel"
        Me.TerminalPathPanel.Size = New System.Drawing.Size(600, 35)
        Me.TerminalPathPanel.TabIndex = 5
        '
        'TerminalPathLabel
        '
        Me.TerminalPathLabel.Location = New System.Drawing.Point(3, 0)
        Me.TerminalPathLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.TerminalPathLabel.Name = "TerminalPathLabel"
        Me.TerminalPathLabel.Size = New System.Drawing.Size(80, 35)
        Me.TerminalPathLabel.TabIndex = 0
        Me.TerminalPathLabel.Text = "実行ファイル"
        Me.TerminalPathLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'TerminalPathTextBox
        '
        Me.TerminalPathTextBox.AccessibleName = "ターミナルの実行ファイル"
        Me.TerminalPathTextBox.Location = New System.Drawing.Point(89, 6)
        Me.TerminalPathTextBox.Margin = New System.Windows.Forms.Padding(3, 6, 3, 3)
        Me.TerminalPathTextBox.Name = "TerminalPathTextBox"
        Me.TerminalPathTextBox.Size = New System.Drawing.Size(400, 23)
        Me.TerminalPathTextBox.TabIndex = 1
        '
        'BrowseTerminalButton
        '
        Me.BrowseTerminalButton.AutoSize = True
        Me.BrowseTerminalButton.Location = New System.Drawing.Point(495, 3)
        Me.BrowseTerminalButton.MinimumSize = New System.Drawing.Size(80, 29)
        Me.BrowseTerminalButton.Name = "BrowseTerminalButton"
        Me.BrowseTerminalButton.Size = New System.Drawing.Size(80, 29)
        Me.BrowseTerminalButton.TabIndex = 2
        Me.BrowseTerminalButton.Text = "参照..."
        Me.BrowseTerminalButton.UseVisualStyleBackColor = True
        '
        'TerminalArgumentsPanel
        '
        Me.TerminalArgumentsPanel.AutoSize = True
        Me.TerminalArgumentsPanel.Controls.Add(Me.TerminalArgumentsLabel)
        Me.TerminalArgumentsPanel.Controls.Add(Me.TerminalArgumentsTextBox)
        Me.TerminalArgumentsPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.TerminalArgumentsPanel.Location = New System.Drawing.Point(0, 205)
        Me.TerminalArgumentsPanel.Name = "TerminalArgumentsPanel"
        Me.TerminalArgumentsPanel.Size = New System.Drawing.Size(600, 35)
        Me.TerminalArgumentsPanel.TabIndex = 6
        '
        'TerminalArgumentsLabel
        '
        Me.TerminalArgumentsLabel.Location = New System.Drawing.Point(3, 0)
        Me.TerminalArgumentsLabel.Margin = New System.Windows.Forms.Padding(3, 0, 3, 0)
        Me.TerminalArgumentsLabel.Name = "TerminalArgumentsLabel"
        Me.TerminalArgumentsLabel.Size = New System.Drawing.Size(80, 35)
        Me.TerminalArgumentsLabel.TabIndex = 0
        Me.TerminalArgumentsLabel.Text = "引数"
        Me.TerminalArgumentsLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'TerminalArgumentsTextBox
        '
        Me.TerminalArgumentsTextBox.AccessibleName = "ターミナルの引数"
        Me.TerminalArgumentsTextBox.Location = New System.Drawing.Point(89, 6)
        Me.TerminalArgumentsTextBox.Margin = New System.Windows.Forms.Padding(3, 6, 3, 3)
        Me.TerminalArgumentsTextBox.Name = "TerminalArgumentsTextBox"
        Me.TerminalArgumentsTextBox.Size = New System.Drawing.Size(400, 23)
        Me.TerminalArgumentsTextBox.TabIndex = 1
        '
        'TerminalNoteLabel
        '
        Me.TerminalNoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.TerminalNoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.TerminalNoteLabel.Location = New System.Drawing.Point(0, 240)
        Me.TerminalNoteLabel.Name = "TerminalNoteLabel"
        Me.TerminalNoteLabel.Size = New System.Drawing.Size(600, 84)
        Me.TerminalNoteLabel.TabIndex = 7
        Me.TerminalNoteLabel.Text = "空なら Windows Terminal → PowerShell 7 → Windows PowerShell の順に探します。いつも開くフォルダを作業フォルダにして起こすので、引数は省けます。引数の {path} は開くフォルダのパスに置き換えます（Windows Terminal は、パスの「;」を区切りとして扱うので、-d . を勧めます）。"
        '
        'ExternalAppsSettingsPage
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.AutoScroll = True
        Me.Controls.Add(Me.TerminalNoteLabel)
        Me.Controls.Add(Me.TerminalArgumentsPanel)
        Me.Controls.Add(Me.TerminalPathPanel)
        Me.Controls.Add(Me.TerminalCaptionLabel)
        Me.Controls.Add(Me.EditorNoteLabel)
        Me.Controls.Add(Me.EditorArgumentsPanel)
        Me.Controls.Add(Me.EditorPathPanel)
        Me.Controls.Add(Me.EditorCaptionLabel)
        Me.Font = New System.Drawing.Font("Yu Gothic UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.Name = "ExternalAppsSettingsPage"
        Me.Size = New System.Drawing.Size(600, 400)
        Me.EditorPathPanel.ResumeLayout(False)
        Me.EditorPathPanel.PerformLayout()
        Me.EditorArgumentsPanel.ResumeLayout(False)
        Me.EditorArgumentsPanel.PerformLayout()
        Me.TerminalPathPanel.ResumeLayout(False)
        Me.TerminalPathPanel.PerformLayout()
        Me.TerminalArgumentsPanel.ResumeLayout(False)
        Me.TerminalArgumentsPanel.PerformLayout()
        Me.ResumeLayout(False)
        Me.PerformLayout()

    End Sub

    Friend WithEvents EditorCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents EditorPathPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents EditorPathLabel As System.Windows.Forms.Label
    Friend WithEvents EditorPathTextBox As System.Windows.Forms.TextBox
    Friend WithEvents BrowseEditorButton As System.Windows.Forms.Button
    Friend WithEvents EditorArgumentsPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents EditorArgumentsLabel As System.Windows.Forms.Label
    Friend WithEvents EditorArgumentsTextBox As System.Windows.Forms.TextBox
    Friend WithEvents EditorNoteLabel As System.Windows.Forms.Label
    Friend WithEvents TerminalCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents TerminalPathPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents TerminalPathLabel As System.Windows.Forms.Label
    Friend WithEvents TerminalPathTextBox As System.Windows.Forms.TextBox
    Friend WithEvents BrowseTerminalButton As System.Windows.Forms.Button
    Friend WithEvents TerminalArgumentsPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents TerminalArgumentsLabel As System.Windows.Forms.Label
    Friend WithEvents TerminalArgumentsTextBox As System.Windows.Forms.TextBox
    Friend WithEvents TerminalNoteLabel As System.Windows.Forms.Label
End Class
