<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class MainForm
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
        Me.PreviewPanel = New System.Windows.Forms.Panel()
        Me.LogBox = New System.Windows.Forms.TextBox()
        Me.SuspendLayout()
        '
        'PreviewPanel
        '
        Me.PreviewPanel.BackColor = System.Drawing.Color.White
        Me.PreviewPanel.Dock = System.Windows.Forms.DockStyle.Fill
        Me.PreviewPanel.Location = New System.Drawing.Point(0, 0)
        Me.PreviewPanel.Name = "PreviewPanel"
        Me.PreviewPanel.Size = New System.Drawing.Size(984, 511)
        Me.PreviewPanel.TabIndex = 0
        '
        'LogBox
        '
        Me.LogBox.Dock = System.Windows.Forms.DockStyle.Bottom
        Me.LogBox.Location = New System.Drawing.Point(0, 511)
        Me.LogBox.Multiline = True
        Me.LogBox.Name = "LogBox"
        Me.LogBox.ReadOnly = True
        Me.LogBox.ScrollBars = System.Windows.Forms.ScrollBars.Both
        Me.LogBox.Size = New System.Drawing.Size(984, 150)
        Me.LogBox.TabIndex = 1
        Me.LogBox.WordWrap = False
        '
        'MainForm
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(7.0!, 15.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font
        Me.ClientSize = New System.Drawing.Size(984, 661)
        Me.Controls.Add(Me.PreviewPanel)
        Me.Controls.Add(Me.LogBox)
        Me.Name = "MainForm"
        Me.Text = "T6: プレビューハンドラ"
        Me.ResumeLayout(False)
        Me.PerformLayout()

    End Sub

    Friend WithEvents PreviewPanel As System.Windows.Forms.Panel
    Friend WithEvents LogBox As System.Windows.Forms.TextBox
End Class
