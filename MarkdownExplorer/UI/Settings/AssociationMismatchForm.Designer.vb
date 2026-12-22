<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class AssociationMismatchForm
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
        Me.MessageLabel = New System.Windows.Forms.Label()
        Me.IconMessageLabel = New System.Windows.Forms.Label()
        Me.RegisteredCaptionLabel = New System.Windows.Forms.Label()
        Me.RegisteredPathLabel = New System.Windows.Forms.Label()
        Me.CurrentCaptionLabel = New System.Windows.Forms.Label()
        Me.CurrentPathLabel = New System.Windows.Forms.Label()
        Me.DontAskCheckBox = New System.Windows.Forms.CheckBox()
        Me.UpdateButton = New System.Windows.Forms.Button()
        Me.KeepButton = New System.Windows.Forms.Button()
        Me.SuspendLayout()
        '
        'MessageLabel
        '
        Me.MessageLabel.Location = New System.Drawing.Point(16, 16)
        Me.MessageLabel.Name = "MessageLabel"
        Me.MessageLabel.Size = New System.Drawing.Size(528, 48)
        Me.MessageLabel.TabIndex = 0
        Me.MessageLabel.Text = ".md・.markdown の関連付けに、別の場所の MarkdownExplorer が登録されています（zip を別の場所に展開し直したときなど）。このアプリに登録し直しますか？"
        '
        'IconMessageLabel
        '
        Me.IconMessageLabel.Location = New System.Drawing.Point(16, 16)
        Me.IconMessageLabel.Name = "IconMessageLabel"
        Me.IconMessageLabel.Size = New System.Drawing.Size(528, 48)
        Me.IconMessageLabel.TabIndex = 1
        Me.IconMessageLabel.Text = "この版から、関連付けた .md・.markdown に文書のアイコン（紙に M↓）を使います。関連付けを登録し直して、アイコンを更新しますか？"
        Me.IconMessageLabel.Visible = False
        '
        'RegisteredCaptionLabel
        '
        Me.RegisteredCaptionLabel.AutoSize = True
        Me.RegisteredCaptionLabel.Location = New System.Drawing.Point(16, 76)
        Me.RegisteredCaptionLabel.Name = "RegisteredCaptionLabel"
        Me.RegisteredCaptionLabel.Size = New System.Drawing.Size(98, 15)
        Me.RegisteredCaptionLabel.TabIndex = 2
        Me.RegisteredCaptionLabel.Text = "登録されている exe:"
        '
        'RegisteredPathLabel
        '
        Me.RegisteredPathLabel.AutoEllipsis = True
        Me.RegisteredPathLabel.UseMnemonic = False
        Me.RegisteredPathLabel.Location = New System.Drawing.Point(32, 96)
        Me.RegisteredPathLabel.Name = "RegisteredPathLabel"
        Me.RegisteredPathLabel.Size = New System.Drawing.Size(512, 20)
        Me.RegisteredPathLabel.TabIndex = 3
        '
        'CurrentCaptionLabel
        '
        Me.CurrentCaptionLabel.AutoSize = True
        Me.CurrentCaptionLabel.Location = New System.Drawing.Point(16, 124)
        Me.CurrentCaptionLabel.Name = "CurrentCaptionLabel"
        Me.CurrentCaptionLabel.Size = New System.Drawing.Size(64, 15)
        Me.CurrentCaptionLabel.TabIndex = 4
        Me.CurrentCaptionLabel.Text = "このアプリ:"
        '
        'CurrentPathLabel
        '
        Me.CurrentPathLabel.AutoEllipsis = True
        Me.CurrentPathLabel.UseMnemonic = False
        Me.CurrentPathLabel.Location = New System.Drawing.Point(32, 144)
        Me.CurrentPathLabel.Name = "CurrentPathLabel"
        Me.CurrentPathLabel.Size = New System.Drawing.Size(512, 20)
        Me.CurrentPathLabel.TabIndex = 5
        '
        'DontAskCheckBox
        '
        Me.DontAskCheckBox.AutoSize = True
        Me.DontAskCheckBox.Location = New System.Drawing.Point(16, 178)
        Me.DontAskCheckBox.Name = "DontAskCheckBox"
        Me.DontAskCheckBox.Size = New System.Drawing.Size(196, 19)
        Me.DontAskCheckBox.TabIndex = 6
        Me.DontAskCheckBox.Text = "この exe では今後確認しない"
        Me.DontAskCheckBox.UseVisualStyleBackColor = True
        '
        'UpdateButton
        '
        Me.UpdateButton.Anchor = CType((System.Windows.Forms.AnchorStyles.Bottom Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.UpdateButton.DialogResult = System.Windows.Forms.DialogResult.Yes
        Me.UpdateButton.Location = New System.Drawing.Point(300, 214)
        Me.UpdateButton.Name = "UpdateButton"
        Me.UpdateButton.Size = New System.Drawing.Size(120, 30)
        Me.UpdateButton.TabIndex = 7
        Me.UpdateButton.Text = "登録し直す"
        Me.UpdateButton.UseVisualStyleBackColor = True
        '
        'KeepButton
        '
        Me.KeepButton.Anchor = CType((System.Windows.Forms.AnchorStyles.Bottom Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.KeepButton.DialogResult = System.Windows.Forms.DialogResult.No
        Me.KeepButton.Location = New System.Drawing.Point(424, 214)
        Me.KeepButton.Name = "KeepButton"
        Me.KeepButton.Size = New System.Drawing.Size(120, 30)
        Me.KeepButton.TabIndex = 8
        Me.KeepButton.Text = "そのままにする"
        Me.KeepButton.UseVisualStyleBackColor = True
        '
        'AssociationMismatchForm
        '
        Me.AcceptButton = Me.UpdateButton
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.CancelButton = Me.KeepButton
        Me.ClientSize = New System.Drawing.Size(560, 260)
        Me.Controls.Add(Me.KeepButton)
        Me.Controls.Add(Me.UpdateButton)
        Me.Controls.Add(Me.DontAskCheckBox)
        Me.Controls.Add(Me.CurrentPathLabel)
        Me.Controls.Add(Me.CurrentCaptionLabel)
        Me.Controls.Add(Me.RegisteredPathLabel)
        Me.Controls.Add(Me.RegisteredCaptionLabel)
        Me.Controls.Add(Me.IconMessageLabel)
        Me.Controls.Add(Me.MessageLabel)
        Me.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.Name = "AssociationMismatchForm"
        Me.ShowInTaskbar = False
        Me.StartPosition = System.Windows.Forms.FormStartPosition.CenterParent
        Me.Text = "関連付け - MarkdownExplorer"
        Me.ResumeLayout(False)
        Me.PerformLayout()

    End Sub

    Friend WithEvents MessageLabel As System.Windows.Forms.Label
    Friend WithEvents IconMessageLabel As System.Windows.Forms.Label
    Friend WithEvents RegisteredCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents RegisteredPathLabel As System.Windows.Forms.Label
    Friend WithEvents CurrentCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents CurrentPathLabel As System.Windows.Forms.Label
    Friend WithEvents DontAskCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents UpdateButton As System.Windows.Forms.Button
    Friend WithEvents KeepButton As System.Windows.Forms.Button
End Class
