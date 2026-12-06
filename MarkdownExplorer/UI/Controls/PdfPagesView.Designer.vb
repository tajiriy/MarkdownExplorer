<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class PdfPagesView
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
        Me.components = New System.ComponentModel.Container()
        Me.PageScrollBar = New System.Windows.Forms.VScrollBar()
        Me.RenderTimer = New System.Windows.Forms.Timer(Me.components)
        Me.SuspendLayout()
        '
        'PageScrollBar
        '
        Me.PageScrollBar.AccessibleName = "プレビューのスクロールバー"
        Me.PageScrollBar.Dock = System.Windows.Forms.DockStyle.Right
        Me.PageScrollBar.Enabled = False
        Me.PageScrollBar.Location = New System.Drawing.Point(383, 0)
        Me.PageScrollBar.Name = "PageScrollBar"
        Me.PageScrollBar.Size = New System.Drawing.Size(17, 300)
        Me.PageScrollBar.TabIndex = 0
        Me.PageScrollBar.TabStop = False
        '
        'RenderTimer
        '
        Me.RenderTimer.Interval = 200
        '
        'PdfPagesView
        '
        Me.AccessibleName = "PDF のプレビュー"
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.BackColor = System.Drawing.Color.FromArgb(CType(CType(128, Byte), Integer), CType(CType(128, Byte), Integer), CType(CType(128, Byte), Integer))
        Me.Controls.Add(Me.PageScrollBar)
        Me.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.Name = "PdfPagesView"
        Me.Size = New System.Drawing.Size(400, 300)
        Me.ResumeLayout(False)

    End Sub

    Friend WithEvents PageScrollBar As System.Windows.Forms.VScrollBar
    Friend WithEvents RenderTimer As System.Windows.Forms.Timer
End Class
