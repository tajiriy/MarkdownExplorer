<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class IndexSettingsPage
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
        Me.RootsLabel = New System.Windows.Forms.Label()
        Me.SuspendLayout()
        '
        'RootsLabel
        '
        Me.RootsLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.RootsLabel.Location = New System.Drawing.Point(0, 0)
        Me.RootsLabel.Name = "RootsLabel"
        Me.RootsLabel.Size = New System.Drawing.Size(600, 24)
        Me.RootsLabel.TabIndex = 0
        Me.RootsLabel.Text = "ルート"
        '
        'IndexSettingsPage
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.Controls.Add(Me.RootsLabel)
        Me.Font = New System.Drawing.Font("Yu Gothic UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.Name = "IndexSettingsPage"
        Me.Size = New System.Drawing.Size(600, 420)
        Me.ResumeLayout(False)

    End Sub

    Friend WithEvents RootsLabel As System.Windows.Forms.Label
End Class
