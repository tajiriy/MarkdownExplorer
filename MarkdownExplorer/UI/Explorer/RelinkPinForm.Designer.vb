<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class RelinkPinForm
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
        Me.PromptLabel = New System.Windows.Forms.Label()
        Me.OriginalPathLabel = New System.Windows.Forms.Label()
        Me.CandidateList = New System.Windows.Forms.ListBox()
        Me.PathToolTip = New System.Windows.Forms.ToolTip(Me.components)
        Me.ButtonPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.CancelRelinkButton = New System.Windows.Forms.Button()
        Me.RelinkButton = New System.Windows.Forms.Button()
        Me.ButtonPanel.SuspendLayout()
        Me.SuspendLayout()
        '
        'PromptLabel
        '
        Me.PromptLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.PromptLabel.Location = New System.Drawing.Point(8, 8)
        Me.PromptLabel.Name = "PromptLabel"
        Me.PromptLabel.Size = New System.Drawing.Size(584, 34)
        Me.PromptLabel.TabIndex = 0
        Me.PromptLabel.Text = "見つからないピンを、索引にある同じ名前の場所に付け替えます。付け替える先を選んでください（近い順）。"
        '
        'OriginalPathLabel
        '
        Me.OriginalPathLabel.AutoEllipsis = True
        Me.OriginalPathLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.OriginalPathLabel.Location = New System.Drawing.Point(8, 42)
        Me.OriginalPathLabel.Name = "OriginalPathLabel"
        Me.OriginalPathLabel.Padding = New System.Windows.Forms.Padding(0, 0, 0, 6)
        Me.OriginalPathLabel.Size = New System.Drawing.Size(584, 26)
        Me.OriginalPathLabel.TabIndex = 3
        Me.OriginalPathLabel.UseMnemonic = False
        Me.OriginalPathLabel.Text = "元の場所:"
        '
        'CandidateList
        '
        Me.CandidateList.Dock = System.Windows.Forms.DockStyle.Fill
        Me.CandidateList.FormattingEnabled = True
        Me.CandidateList.HorizontalScrollbar = True
        Me.CandidateList.IntegralHeight = False
        Me.CandidateList.ItemHeight = 15
        Me.CandidateList.Location = New System.Drawing.Point(8, 68)
        Me.CandidateList.Name = "CandidateList"
        Me.CandidateList.Size = New System.Drawing.Size(584, 224)
        Me.CandidateList.TabIndex = 1
        '
        'ButtonPanel
        '
        Me.ButtonPanel.AutoSize = True
        Me.ButtonPanel.Controls.Add(Me.CancelRelinkButton)
        Me.ButtonPanel.Controls.Add(Me.RelinkButton)
        Me.ButtonPanel.Dock = System.Windows.Forms.DockStyle.Bottom
        Me.ButtonPanel.FlowDirection = System.Windows.Forms.FlowDirection.RightToLeft
        Me.ButtonPanel.Location = New System.Drawing.Point(8, 292)
        Me.ButtonPanel.Name = "ButtonPanel"
        Me.ButtonPanel.Padding = New System.Windows.Forms.Padding(0, 6, 0, 0)
        Me.ButtonPanel.Size = New System.Drawing.Size(584, 41)
        Me.ButtonPanel.TabIndex = 2
        '
        'CancelRelinkButton
        '
        Me.CancelRelinkButton.DialogResult = System.Windows.Forms.DialogResult.Cancel
        Me.CancelRelinkButton.Location = New System.Drawing.Point(489, 9)
        Me.CancelRelinkButton.Name = "CancelRelinkButton"
        Me.CancelRelinkButton.Size = New System.Drawing.Size(92, 29)
        Me.CancelRelinkButton.TabIndex = 1
        Me.CancelRelinkButton.Text = "キャンセル"
        Me.CancelRelinkButton.UseVisualStyleBackColor = True
        '
        'RelinkButton
        '
        Me.RelinkButton.DialogResult = System.Windows.Forms.DialogResult.OK
        Me.RelinkButton.Location = New System.Drawing.Point(391, 9)
        Me.RelinkButton.Name = "RelinkButton"
        Me.RelinkButton.Size = New System.Drawing.Size(92, 29)
        Me.RelinkButton.TabIndex = 0
        Me.RelinkButton.Text = "付け替える"
        Me.RelinkButton.UseVisualStyleBackColor = True
        '
        'RelinkPinForm
        '
        Me.AcceptButton = Me.RelinkButton
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.CancelButton = Me.CancelRelinkButton
        Me.ClientSize = New System.Drawing.Size(600, 341)
        Me.Controls.Add(Me.CandidateList)
        Me.Controls.Add(Me.ButtonPanel)
        Me.Controls.Add(Me.OriginalPathLabel)
        Me.Controls.Add(Me.PromptLabel)
        Me.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.MinimumSize = New System.Drawing.Size(400, 240)
        Me.Name = "RelinkPinForm"
        Me.Padding = New System.Windows.Forms.Padding(8)
        Me.ShowIcon = False
        Me.ShowInTaskbar = False
        Me.StartPosition = System.Windows.Forms.FormStartPosition.CenterParent
        Me.Text = "ピンを付け替える"
        Me.ButtonPanel.ResumeLayout(False)
        Me.ResumeLayout(False)
        Me.PerformLayout()

    End Sub

    Friend WithEvents PromptLabel As System.Windows.Forms.Label
    Friend WithEvents OriginalPathLabel As System.Windows.Forms.Label
    Friend WithEvents CandidateList As System.Windows.Forms.ListBox
    Friend WithEvents ButtonPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents CancelRelinkButton As System.Windows.Forms.Button
    Friend WithEvents RelinkButton As System.Windows.Forms.Button
    Friend WithEvents PathToolTip As System.Windows.Forms.ToolTip
End Class
