<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class TargetForm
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
        Me.components = New System.ComponentModel.Container()
        Me.DropLabel = New System.Windows.Forms.Label()
        Me.LogBox = New System.Windows.Forms.TextBox()
        Me.DelayTimer = New System.Windows.Forms.Timer(Me.components)
        Me.SuspendLayout()
        '
        'DropLabel
        '
        Me.DropLabel.AllowDrop = True
        Me.DropLabel.BorderStyle = System.Windows.Forms.BorderStyle.Fixed3D
        Me.DropLabel.Location = New System.Drawing.Point(12, 9)
        Me.DropLabel.Name = "DropLabel"
        Me.DropLabel.Size = New System.Drawing.Size(360, 110)
        Me.DropLabel.TabIndex = 0
        Me.DropLabel.Text = "ここにファイル・フォルダを落とすと、落とす先のフォルダへ移す（Ctrl ならコピー）。標準エクスプローラの代わり。"
        Me.DropLabel.TextAlign = System.Drawing.ContentAlignment.MiddleCenter
        '
        'LogBox
        '
        Me.LogBox.Location = New System.Drawing.Point(12, 128)
        Me.LogBox.Multiline = True
        Me.LogBox.Name = "LogBox"
        Me.LogBox.ReadOnly = True
        Me.LogBox.ScrollBars = System.Windows.Forms.ScrollBars.Vertical
        Me.LogBox.Size = New System.Drawing.Size(360, 160)
        Me.LogBox.TabIndex = 1
        '
        'DelayTimer
        '
        '
        'TargetForm
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.ClientSize = New System.Drawing.Size(384, 300)
        Me.Controls.Add(Me.LogBox)
        Me.Controls.Add(Me.DropLabel)
        Me.Font = New System.Drawing.Font("Meiryo UI", 9.0!)
        Me.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedSingle
        Me.MaximizeBox = False
        Me.Name = "TargetForm"
        Me.Text = "T12 落とす先"
        Me.ResumeLayout(False)
        Me.PerformLayout()

    End Sub

    Friend WithEvents DropLabel As System.Windows.Forms.Label
    Friend WithEvents LogBox As System.Windows.Forms.TextBox
    Friend WithEvents DelayTimer As System.Windows.Forms.Timer
End Class
