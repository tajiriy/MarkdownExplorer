<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class ZipProgressForm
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
        Me.OperationLabel = New System.Windows.Forms.Label()
        Me.ItemLabel = New System.Windows.Forms.Label()
        Me.ZipProgressBar = New System.Windows.Forms.ProgressBar()
        Me.SizeLabel = New System.Windows.Forms.Label()
        Me.CancelZipButton = New System.Windows.Forms.Button()
        Me.SuspendLayout()
        '
        'OperationLabel
        '
        Me.OperationLabel.Anchor = CType(((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Left) _
            Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.OperationLabel.AutoEllipsis = True
        Me.OperationLabel.Location = New System.Drawing.Point(12, 12)
        Me.OperationLabel.Name = "OperationLabel"
        Me.OperationLabel.Size = New System.Drawing.Size(436, 20)
        Me.OperationLabel.TabIndex = 0
        Me.OperationLabel.Text = "zip を作っています"
        Me.OperationLabel.UseMnemonic = False
        '
        'ItemLabel
        '
        Me.ItemLabel.Anchor = CType(((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Left) _
            Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.ItemLabel.Location = New System.Drawing.Point(12, 36)
        Me.ItemLabel.Name = "ItemLabel"
        Me.ItemLabel.Size = New System.Drawing.Size(436, 20)
        Me.ItemLabel.TabIndex = 1
        Me.ItemLabel.UseMnemonic = False
        '
        'ZipProgressBar
        '
        Me.ZipProgressBar.Anchor = CType(((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Left) _
            Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.ZipProgressBar.Location = New System.Drawing.Point(12, 62)
        Me.ZipProgressBar.MarqueeAnimationSpeed = 30
        Me.ZipProgressBar.Maximum = 1000
        Me.ZipProgressBar.Name = "ZipProgressBar"
        Me.ZipProgressBar.Size = New System.Drawing.Size(436, 18)
        Me.ZipProgressBar.Style = System.Windows.Forms.ProgressBarStyle.Marquee
        Me.ZipProgressBar.TabIndex = 2
        '
        'SizeLabel
        '
        Me.SizeLabel.Anchor = CType(((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Left) _
            Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.SizeLabel.Location = New System.Drawing.Point(12, 93)
        Me.SizeLabel.Name = "SizeLabel"
        Me.SizeLabel.Size = New System.Drawing.Size(334, 20)
        Me.SizeLabel.TabIndex = 3
        Me.SizeLabel.UseMnemonic = False
        '
        'CancelZipButton
        '
        Me.CancelZipButton.Anchor = CType((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.CancelZipButton.Location = New System.Drawing.Point(356, 88)
        Me.CancelZipButton.Name = "CancelZipButton"
        Me.CancelZipButton.Size = New System.Drawing.Size(92, 29)
        Me.CancelZipButton.TabIndex = 4
        Me.CancelZipButton.Text = "キャンセル"
        Me.CancelZipButton.UseVisualStyleBackColor = True
        '
        'ZipProgressForm
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.CancelButton = Me.CancelZipButton
        Me.ClientSize = New System.Drawing.Size(460, 129)
        Me.Controls.Add(Me.CancelZipButton)
        Me.Controls.Add(Me.SizeLabel)
        Me.Controls.Add(Me.ZipProgressBar)
        Me.Controls.Add(Me.ItemLabel)
        Me.Controls.Add(Me.OperationLabel)
        Me.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.Name = "ZipProgressForm"
        Me.ShowIcon = False
        Me.ShowInTaskbar = False
        Me.StartPosition = System.Windows.Forms.FormStartPosition.Manual
        Me.Text = "zip - MarkdownExplorer"
        Me.ResumeLayout(False)

    End Sub

    Friend WithEvents OperationLabel As System.Windows.Forms.Label
    Friend WithEvents ItemLabel As System.Windows.Forms.Label
    Friend WithEvents ZipProgressBar As System.Windows.Forms.ProgressBar
    Friend WithEvents SizeLabel As System.Windows.Forms.Label
    Friend WithEvents CancelZipButton As System.Windows.Forms.Button
End Class
