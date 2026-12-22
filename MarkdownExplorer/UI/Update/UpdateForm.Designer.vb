<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class UpdateForm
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
        Me.HeadlineLabel = New System.Windows.Forms.Label()
        Me.NotesTextBox = New System.Windows.Forms.TextBox()
        Me.StatusPanel = New System.Windows.Forms.Panel()
        Me.StatusLabel = New System.Windows.Forms.Label()
        Me.DownloadProgressBar = New System.Windows.Forms.ProgressBar()
        Me.CopyToFolderCheckBox = New System.Windows.Forms.CheckBox()
        Me.ButtonPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.UpdateButton = New System.Windows.Forms.Button()
        Me.RestartButton = New System.Windows.Forms.Button()
        Me.LaterButton = New System.Windows.Forms.Button()
        Me.StopButton = New System.Windows.Forms.Button()
        Me.CloseButton = New System.Windows.Forms.Button()
        Me.SkipButton = New System.Windows.Forms.Button()
        Me.OpenPageButton = New System.Windows.Forms.Button()
        Me.StatusPanel.SuspendLayout()
        Me.ButtonPanel.SuspendLayout()
        Me.SuspendLayout()
        '
        'HeadlineLabel
        '
        Me.HeadlineLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.HeadlineLabel.Font = New System.Drawing.Font("Meiryo UI", 10.5!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.HeadlineLabel.Location = New System.Drawing.Point(12, 12)
        Me.HeadlineLabel.Name = "HeadlineLabel"
        Me.HeadlineLabel.Padding = New System.Windows.Forms.Padding(0, 0, 0, 8)
        Me.HeadlineLabel.Size = New System.Drawing.Size(536, 40)
        Me.HeadlineLabel.TabIndex = 0
        Me.HeadlineLabel.Text = "MarkdownExplorer の新しい版があります"
        '
        'NotesTextBox
        '
        Me.NotesTextBox.AccessibleName = "リリースノート"
        Me.NotesTextBox.BackColor = System.Drawing.SystemColors.Window
        Me.NotesTextBox.Dock = System.Windows.Forms.DockStyle.Fill
        Me.NotesTextBox.Location = New System.Drawing.Point(12, 52)
        Me.NotesTextBox.Multiline = True
        Me.NotesTextBox.Name = "NotesTextBox"
        Me.NotesTextBox.ReadOnly = True
        Me.NotesTextBox.ScrollBars = System.Windows.Forms.ScrollBars.Vertical
        Me.NotesTextBox.Size = New System.Drawing.Size(536, 209)
        Me.NotesTextBox.TabIndex = 1
        '
        'StatusPanel
        '
        Me.StatusPanel.Controls.Add(Me.StatusLabel)
        Me.StatusPanel.Controls.Add(Me.DownloadProgressBar)
        Me.StatusPanel.Controls.Add(Me.CopyToFolderCheckBox)
        Me.StatusPanel.Dock = System.Windows.Forms.DockStyle.Bottom
        Me.StatusPanel.Location = New System.Drawing.Point(12, 261)
        Me.StatusPanel.Name = "StatusPanel"
        Me.StatusPanel.Padding = New System.Windows.Forms.Padding(0, 8, 0, 0)
        Me.StatusPanel.Size = New System.Drawing.Size(536, 88)
        Me.StatusPanel.TabIndex = 2
        '
        'StatusLabel
        '
        Me.StatusLabel.Dock = System.Windows.Forms.DockStyle.Fill
        Me.StatusLabel.Location = New System.Drawing.Point(0, 28)
        Me.StatusLabel.Name = "StatusLabel"
        Me.StatusLabel.Size = New System.Drawing.Size(536, 36)
        Me.StatusLabel.TabIndex = 1
        Me.StatusLabel.UseMnemonic = False
        '
        'DownloadProgressBar
        '
        Me.DownloadProgressBar.Dock = System.Windows.Forms.DockStyle.Top
        Me.DownloadProgressBar.Location = New System.Drawing.Point(0, 8)
        Me.DownloadProgressBar.Name = "DownloadProgressBar"
        Me.DownloadProgressBar.Size = New System.Drawing.Size(536, 20)
        Me.DownloadProgressBar.TabIndex = 0
        Me.DownloadProgressBar.Visible = False
        '
        'CopyToFolderCheckBox
        '
        Me.CopyToFolderCheckBox.AutoEllipsis = True
        Me.CopyToFolderCheckBox.Checked = True
        Me.CopyToFolderCheckBox.CheckState = System.Windows.Forms.CheckState.Checked
        Me.CopyToFolderCheckBox.Dock = System.Windows.Forms.DockStyle.Top
        Me.CopyToFolderCheckBox.Location = New System.Drawing.Point(0, 8)
        Me.CopyToFolderCheckBox.Name = "CopyToFolderCheckBox"
        Me.CopyToFolderCheckBox.Size = New System.Drawing.Size(536, 24)
        Me.CopyToFolderCheckBox.TabIndex = 2
        Me.CopyToFolderCheckBox.Text = "配布フォルダにもコピーする"
        Me.CopyToFolderCheckBox.UseMnemonic = False
        Me.CopyToFolderCheckBox.UseVisualStyleBackColor = True
        Me.CopyToFolderCheckBox.Visible = False
        '
        'ButtonPanel
        '
        Me.ButtonPanel.AutoSize = True
        Me.ButtonPanel.Controls.Add(Me.UpdateButton)
        Me.ButtonPanel.Controls.Add(Me.RestartButton)
        Me.ButtonPanel.Controls.Add(Me.LaterButton)
        Me.ButtonPanel.Controls.Add(Me.StopButton)
        Me.ButtonPanel.Controls.Add(Me.CloseButton)
        Me.ButtonPanel.Controls.Add(Me.SkipButton)
        Me.ButtonPanel.Controls.Add(Me.OpenPageButton)
        Me.ButtonPanel.Dock = System.Windows.Forms.DockStyle.Bottom
        Me.ButtonPanel.FlowDirection = System.Windows.Forms.FlowDirection.RightToLeft
        Me.ButtonPanel.Location = New System.Drawing.Point(12, 349)
        Me.ButtonPanel.Name = "ButtonPanel"
        Me.ButtonPanel.Padding = New System.Windows.Forms.Padding(0, 8, 0, 0)
        Me.ButtonPanel.Size = New System.Drawing.Size(536, 43)
        Me.ButtonPanel.TabIndex = 3
        '
        'UpdateButton
        '
        Me.UpdateButton.AutoSize = True
        Me.UpdateButton.Location = New System.Drawing.Point(443, 11)
        Me.UpdateButton.MinimumSize = New System.Drawing.Size(90, 29)
        Me.UpdateButton.Name = "UpdateButton"
        Me.UpdateButton.Size = New System.Drawing.Size(90, 29)
        Me.UpdateButton.TabIndex = 0
        Me.UpdateButton.Text = "更新する"
        Me.UpdateButton.UseVisualStyleBackColor = True
        '
        'RestartButton
        '
        Me.RestartButton.AutoSize = True
        Me.RestartButton.Location = New System.Drawing.Point(322, 11)
        Me.RestartButton.MinimumSize = New System.Drawing.Size(90, 29)
        Me.RestartButton.Name = "RestartButton"
        Me.RestartButton.Size = New System.Drawing.Size(115, 29)
        Me.RestartButton.TabIndex = 1
        Me.RestartButton.Text = "再起動して更新"
        Me.RestartButton.UseVisualStyleBackColor = True
        Me.RestartButton.Visible = False
        '
        'LaterButton
        '
        Me.LaterButton.AutoSize = True
        Me.LaterButton.Location = New System.Drawing.Point(226, 11)
        Me.LaterButton.MinimumSize = New System.Drawing.Size(90, 29)
        Me.LaterButton.Name = "LaterButton"
        Me.LaterButton.Size = New System.Drawing.Size(90, 29)
        Me.LaterButton.TabIndex = 2
        Me.LaterButton.Text = "後で"
        Me.LaterButton.UseVisualStyleBackColor = True
        '
        'StopButton
        '
        Me.StopButton.AutoSize = True
        Me.StopButton.Location = New System.Drawing.Point(130, 11)
        Me.StopButton.MinimumSize = New System.Drawing.Size(90, 29)
        Me.StopButton.Name = "StopButton"
        Me.StopButton.Size = New System.Drawing.Size(90, 29)
        Me.StopButton.TabIndex = 3
        Me.StopButton.Text = "やめる"
        Me.StopButton.UseVisualStyleBackColor = True
        Me.StopButton.Visible = False
        '
        'CloseButton
        '
        Me.CloseButton.AutoSize = True
        Me.CloseButton.Location = New System.Drawing.Point(34, 11)
        Me.CloseButton.MinimumSize = New System.Drawing.Size(90, 29)
        Me.CloseButton.Name = "CloseButton"
        Me.CloseButton.Size = New System.Drawing.Size(90, 29)
        Me.CloseButton.TabIndex = 4
        Me.CloseButton.Text = "閉じる"
        Me.CloseButton.UseVisualStyleBackColor = True
        Me.CloseButton.Visible = False
        '
        'SkipButton
        '
        Me.SkipButton.AutoSize = True
        Me.SkipButton.Location = New System.Drawing.Point(415, 46)
        Me.SkipButton.MinimumSize = New System.Drawing.Size(90, 29)
        Me.SkipButton.Name = "SkipButton"
        Me.SkipButton.Size = New System.Drawing.Size(118, 29)
        Me.SkipButton.TabIndex = 5
        Me.SkipButton.Text = "この版を飛ばす"
        Me.SkipButton.UseVisualStyleBackColor = True
        '
        'OpenPageButton
        '
        Me.OpenPageButton.AutoSize = True
        Me.OpenPageButton.Location = New System.Drawing.Point(258, 46)
        Me.OpenPageButton.MinimumSize = New System.Drawing.Size(90, 29)
        Me.OpenPageButton.Name = "OpenPageButton"
        Me.OpenPageButton.Size = New System.Drawing.Size(151, 29)
        Me.OpenPageButton.TabIndex = 6
        Me.OpenPageButton.Text = "リリースのページを開く"
        Me.OpenPageButton.UseVisualStyleBackColor = True
        '
        'UpdateForm
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.ClientSize = New System.Drawing.Size(560, 428)
        Me.Controls.Add(Me.NotesTextBox)
        Me.Controls.Add(Me.StatusPanel)
        Me.Controls.Add(Me.ButtonPanel)
        Me.Controls.Add(Me.HeadlineLabel)
        Me.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.MinimumSize = New System.Drawing.Size(480, 320)
        Me.Name = "UpdateForm"
        Me.Padding = New System.Windows.Forms.Padding(12)
        Me.StartPosition = System.Windows.Forms.FormStartPosition.Manual
        Me.Text = "MarkdownExplorer の更新"
        Me.StatusPanel.ResumeLayout(False)
        Me.ButtonPanel.ResumeLayout(False)
        Me.ButtonPanel.PerformLayout()
        Me.ResumeLayout(False)
        Me.PerformLayout()

    End Sub

    Friend WithEvents HeadlineLabel As System.Windows.Forms.Label
    Friend WithEvents NotesTextBox As System.Windows.Forms.TextBox
    Friend WithEvents StatusPanel As System.Windows.Forms.Panel
    Friend WithEvents StatusLabel As System.Windows.Forms.Label
    Friend WithEvents DownloadProgressBar As System.Windows.Forms.ProgressBar
    Friend WithEvents CopyToFolderCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents ButtonPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents UpdateButton As System.Windows.Forms.Button
    Friend WithEvents RestartButton As System.Windows.Forms.Button
    Friend WithEvents LaterButton As System.Windows.Forms.Button
    Friend WithEvents StopButton As System.Windows.Forms.Button
    Friend WithEvents CloseButton As System.Windows.Forms.Button
    Friend WithEvents SkipButton As System.Windows.Forms.Button
    Friend WithEvents OpenPageButton As System.Windows.Forms.Button
End Class
