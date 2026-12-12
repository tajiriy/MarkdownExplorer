<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class SourceForm
    Inherits System.Windows.Forms.Form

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

    Private components As System.ComponentModel.IContainer

    <System.Diagnostics.DebuggerStepThrough()>
    Private Sub InitializeComponent()
        Me.GuideLabel = New System.Windows.Forms.Label()
        Me.SampleList = New System.Windows.Forms.ListBox()
        Me.ExpireCheckBox = New System.Windows.Forms.CheckBox()
        Me.ClipboardButton = New System.Windows.Forms.Button()
        Me.LogBox = New System.Windows.Forms.TextBox()
        Me.SuspendLayout()
        '
        'GuideLabel
        '
        Me.GuideLabel.Location = New System.Drawing.Point(12, 9)
        Me.GuideLabel.Name = "GuideLabel"
        Me.GuideLabel.Size = New System.Drawing.Size(360, 32)
        Me.GuideLabel.TabIndex = 0
        Me.GuideLabel.Text = "項目をドラッグすると、その見本を渡します。[クリップボードへ] は選んだ見本をクリップボードに入れます。"
        '
        'SampleList
        '
        Me.SampleList.FormattingEnabled = True
        Me.SampleList.IntegralHeight = False
        Me.SampleList.ItemHeight = 15
        Me.SampleList.Location = New System.Drawing.Point(12, 44)
        Me.SampleList.Name = "SampleList"
        Me.SampleList.Size = New System.Drawing.Size(360, 160)
        Me.SampleList.TabIndex = 1
        '
        'ExpireCheckBox
        '
        Me.ExpireCheckBox.AutoSize = True
        Me.ExpireCheckBox.Location = New System.Drawing.Point(12, 212)
        Me.ExpireCheckBox.Name = "ExpireCheckBox"
        Me.ExpireCheckBox.Size = New System.Drawing.Size(240, 19)
        Me.ExpireCheckBox.TabIndex = 2
        Me.ExpireCheckBox.Text = "落とした後は渡さない（Outlook の真似）"
        Me.ExpireCheckBox.UseVisualStyleBackColor = True
        '
        'ClipboardButton
        '
        Me.ClipboardButton.Location = New System.Drawing.Point(272, 208)
        Me.ClipboardButton.Name = "ClipboardButton"
        Me.ClipboardButton.Size = New System.Drawing.Size(100, 26)
        Me.ClipboardButton.TabIndex = 3
        Me.ClipboardButton.Text = "クリップボードへ"
        Me.ClipboardButton.UseVisualStyleBackColor = True
        '
        'LogBox
        '
        Me.LogBox.Location = New System.Drawing.Point(12, 240)
        Me.LogBox.Multiline = True
        Me.LogBox.Name = "LogBox"
        Me.LogBox.ReadOnly = True
        Me.LogBox.ScrollBars = System.Windows.Forms.ScrollBars.Vertical
        Me.LogBox.Size = New System.Drawing.Size(360, 140)
        Me.LogBox.TabIndex = 4
        '
        'SourceForm
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.ClientSize = New System.Drawing.Size(384, 392)
        Me.Controls.Add(Me.LogBox)
        Me.Controls.Add(Me.ClipboardButton)
        Me.Controls.Add(Me.ExpireCheckBox)
        Me.Controls.Add(Me.SampleList)
        Me.Controls.Add(Me.GuideLabel)
        Me.Font = New System.Drawing.Font("Meiryo UI", 9.0!)
        Me.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedSingle
        Me.MaximizeBox = False
        Me.Name = "SourceForm"
        Me.Text = "T12 ドラッグの元"
        Me.ResumeLayout(False)
        Me.PerformLayout()

    End Sub

    Friend WithEvents GuideLabel As System.Windows.Forms.Label
    Friend WithEvents SampleList As System.Windows.Forms.ListBox
    Friend WithEvents ExpireCheckBox As System.Windows.Forms.CheckBox
    Friend WithEvents ClipboardButton As System.Windows.Forms.Button
    Friend WithEvents LogBox As System.Windows.Forms.TextBox
End Class
