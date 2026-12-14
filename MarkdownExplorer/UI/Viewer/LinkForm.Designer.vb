<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class LinkForm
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
        Me.LinkTextLabel = New System.Windows.Forms.Label()
        Me.UrlLabel = New System.Windows.Forms.Label()
        Me.UrlTextBox = New System.Windows.Forms.TextBox()
        Me.RemoveHintLabel = New System.Windows.Forms.Label()
        Me.OkButton = New System.Windows.Forms.Button()
        Me.CancelLinkButton = New System.Windows.Forms.Button()
        Me.SuspendLayout()
        '
        'LinkTextLabel
        '
        Me.LinkTextLabel.Anchor = CType(((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Left) _
            Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.LinkTextLabel.AutoEllipsis = True
        Me.LinkTextLabel.Location = New System.Drawing.Point(16, 16)
        Me.LinkTextLabel.Name = "LinkTextLabel"
        Me.LinkTextLabel.Size = New System.Drawing.Size(448, 18)
        Me.LinkTextLabel.TabIndex = 0
        Me.LinkTextLabel.Text = "リンクにする文字:"
        Me.LinkTextLabel.UseMnemonic = False
        '
        'UrlLabel
        '
        Me.UrlLabel.AutoSize = True
        Me.UrlLabel.Location = New System.Drawing.Point(16, 44)
        Me.UrlLabel.Name = "UrlLabel"
        Me.UrlLabel.Size = New System.Drawing.Size(196, 15)
        Me.UrlLabel.TabIndex = 1
        Me.UrlLabel.Text = "リンク先（URL かファイルのパス）(&L):"
        '
        'UrlTextBox
        '
        Me.UrlTextBox.AccessibleName = "リンク先"
        Me.UrlTextBox.Anchor = CType(((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Left) _
            Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.UrlTextBox.Location = New System.Drawing.Point(16, 64)
        Me.UrlTextBox.Name = "UrlTextBox"
        Me.UrlTextBox.Size = New System.Drawing.Size(448, 23)
        Me.UrlTextBox.TabIndex = 2
        '
        'RemoveHintLabel
        '
        Me.RemoveHintLabel.AutoSize = True
        Me.RemoveHintLabel.Location = New System.Drawing.Point(16, 94)
        Me.RemoveHintLabel.Name = "RemoveHintLabel"
        Me.RemoveHintLabel.Size = New System.Drawing.Size(220, 15)
        Me.RemoveHintLabel.TabIndex = 3
        Me.RemoveHintLabel.Text = "空にして OK を押すと、リンクを外します。"
        Me.RemoveHintLabel.Visible = False
        '
        'OkButton
        '
        Me.OkButton.Anchor = CType((System.Windows.Forms.AnchorStyles.Bottom Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.OkButton.DialogResult = System.Windows.Forms.DialogResult.OK
        Me.OkButton.Location = New System.Drawing.Point(264, 124)
        Me.OkButton.Name = "OkButton"
        Me.OkButton.Size = New System.Drawing.Size(96, 30)
        Me.OkButton.TabIndex = 4
        Me.OkButton.Text = "OK"
        Me.OkButton.UseVisualStyleBackColor = True
        '
        'CancelLinkButton
        '
        Me.CancelLinkButton.Anchor = CType((System.Windows.Forms.AnchorStyles.Bottom Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.CancelLinkButton.DialogResult = System.Windows.Forms.DialogResult.Cancel
        Me.CancelLinkButton.Location = New System.Drawing.Point(368, 124)
        Me.CancelLinkButton.Name = "CancelLinkButton"
        Me.CancelLinkButton.Size = New System.Drawing.Size(96, 30)
        Me.CancelLinkButton.TabIndex = 5
        Me.CancelLinkButton.Text = "キャンセル"
        Me.CancelLinkButton.UseVisualStyleBackColor = True
        '
        'LinkForm
        '
        Me.AcceptButton = Me.OkButton
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.CancelButton = Me.CancelLinkButton
        Me.ClientSize = New System.Drawing.Size(480, 168)
        Me.Controls.Add(Me.CancelLinkButton)
        Me.Controls.Add(Me.OkButton)
        Me.Controls.Add(Me.RemoveHintLabel)
        Me.Controls.Add(Me.UrlTextBox)
        Me.Controls.Add(Me.UrlLabel)
        Me.Controls.Add(Me.LinkTextLabel)
        Me.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.Name = "LinkForm"
        Me.ShowInTaskbar = False
        Me.StartPosition = System.Windows.Forms.FormStartPosition.CenterParent
        Me.Text = "リンクを設定"
        Me.ResumeLayout(False)
        Me.PerformLayout()

    End Sub

    Friend WithEvents LinkTextLabel As System.Windows.Forms.Label
    Friend WithEvents UrlLabel As System.Windows.Forms.Label
    Friend WithEvents UrlTextBox As System.Windows.Forms.TextBox
    Friend WithEvents RemoveHintLabel As System.Windows.Forms.Label
    Friend WithEvents OkButton As System.Windows.Forms.Button
    Friend WithEvents CancelLinkButton As System.Windows.Forms.Button
End Class
