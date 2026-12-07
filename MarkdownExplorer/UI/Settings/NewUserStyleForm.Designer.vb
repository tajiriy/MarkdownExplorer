<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class NewUserStyleForm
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
        Me.NameLabel = New System.Windows.Forms.Label()
        Me.NameTextBox = New System.Windows.Forms.TextBox()
        Me.InfoLabel = New System.Windows.Forms.Label()
        Me.CreateButton = New System.Windows.Forms.Button()
        Me.CancelCreateButton = New System.Windows.Forms.Button()
        Me.SuspendLayout()
        '
        'NameLabel
        '
        Me.NameLabel.AutoSize = True
        Me.NameLabel.Location = New System.Drawing.Point(16, 16)
        Me.NameLabel.Name = "NameLabel"
        Me.NameLabel.Size = New System.Drawing.Size(48, 15)
        Me.NameLabel.TabIndex = 0
        Me.NameLabel.Text = "名前(&N)"
        '
        'NameTextBox
        '
        Me.NameTextBox.AccessibleName = "名前"
        Me.NameTextBox.Anchor = CType(((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Left) _
            Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.NameTextBox.Location = New System.Drawing.Point(16, 36)
        Me.NameTextBox.Name = "NameTextBox"
        Me.NameTextBox.Size = New System.Drawing.Size(448, 23)
        Me.NameTextBox.TabIndex = 1
        '
        'InfoLabel
        '
        Me.InfoLabel.Anchor = CType(((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Left) _
            Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.InfoLabel.AutoEllipsis = True
        Me.InfoLabel.Location = New System.Drawing.Point(16, 68)
        Me.InfoLabel.Name = "InfoLabel"
        Me.InfoLabel.Size = New System.Drawing.Size(448, 36)
        Me.InfoLabel.TabIndex = 2
        '
        'CreateButton
        '
        Me.CreateButton.Anchor = CType((System.Windows.Forms.AnchorStyles.Bottom Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.CreateButton.Enabled = False
        Me.CreateButton.Location = New System.Drawing.Point(264, 116)
        Me.CreateButton.Name = "CreateButton"
        Me.CreateButton.Size = New System.Drawing.Size(96, 30)
        Me.CreateButton.TabIndex = 3
        Me.CreateButton.Text = "OK"
        Me.CreateButton.UseVisualStyleBackColor = True
        '
        'CancelCreateButton
        '
        Me.CancelCreateButton.Anchor = CType((System.Windows.Forms.AnchorStyles.Bottom Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.CancelCreateButton.DialogResult = System.Windows.Forms.DialogResult.Cancel
        Me.CancelCreateButton.Location = New System.Drawing.Point(368, 116)
        Me.CancelCreateButton.Name = "CancelCreateButton"
        Me.CancelCreateButton.Size = New System.Drawing.Size(96, 30)
        Me.CancelCreateButton.TabIndex = 4
        Me.CancelCreateButton.Text = "キャンセル"
        Me.CancelCreateButton.UseVisualStyleBackColor = True
        '
        'NewUserStyleForm
        '
        Me.AcceptButton = Me.CreateButton
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.CancelButton = Me.CancelCreateButton
        Me.ClientSize = New System.Drawing.Size(480, 160)
        Me.Controls.Add(Me.CancelCreateButton)
        Me.Controls.Add(Me.CreateButton)
        Me.Controls.Add(Me.InfoLabel)
        Me.Controls.Add(Me.NameTextBox)
        Me.Controls.Add(Me.NameLabel)
        Me.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.Name = "NewUserStyleForm"
        Me.ShowInTaskbar = False
        Me.StartPosition = System.Windows.Forms.FormStartPosition.CenterParent
        Me.Text = "独自スタイルを追加 - MarkdownExplorer"
        Me.ResumeLayout(False)
        Me.PerformLayout()

    End Sub

    Friend WithEvents NameLabel As System.Windows.Forms.Label
    Friend WithEvents NameTextBox As System.Windows.Forms.TextBox
    Friend WithEvents InfoLabel As System.Windows.Forms.Label
    Friend WithEvents CreateButton As System.Windows.Forms.Button
    Friend WithEvents CancelCreateButton As System.Windows.Forms.Button
End Class
