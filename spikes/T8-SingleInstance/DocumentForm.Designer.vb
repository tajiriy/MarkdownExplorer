<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class DocumentForm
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
        Me.PathLabel = New System.Windows.Forms.Label()
        Me.AutoCloseTimer = New System.Windows.Forms.Timer(Me.components)
        Me.SuspendLayout()
        '
        'PathLabel
        '
        Me.PathLabel.Dock = System.Windows.Forms.DockStyle.Fill
        Me.PathLabel.Location = New System.Drawing.Point(0, 0)
        Me.PathLabel.Name = "PathLabel"
        Me.PathLabel.Padding = New System.Windows.Forms.Padding(12)
        Me.PathLabel.Size = New System.Drawing.Size(484, 161)
        Me.PathLabel.TabIndex = 0
        Me.PathLabel.Text = "（パス）"
        '
        'AutoCloseTimer
        '
        '
        'DocumentForm
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(7.0!, 15.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font
        Me.ClientSize = New System.Drawing.Size(484, 161)
        Me.Controls.Add(Me.PathLabel)
        Me.Name = "DocumentForm"
        Me.Text = "T8"
        Me.ResumeLayout(False)

    End Sub

    Friend WithEvents PathLabel As System.Windows.Forms.Label
    Friend WithEvents AutoCloseTimer As System.Windows.Forms.Timer
End Class
