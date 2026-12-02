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
        Me.WebView = New Microsoft.Web.WebView2.WinForms.WebView2()
        Me.StatusStrip = New System.Windows.Forms.StatusStrip()
        Me.StatusLabel = New System.Windows.Forms.ToolStripStatusLabel()
        Me.ImageStatusLabel = New System.Windows.Forms.ToolStripStatusLabel()
        Me.EventLog = New System.Windows.Forms.ListBox()
        CType(Me.WebView, System.ComponentModel.ISupportInitialize).BeginInit()
        Me.StatusStrip.SuspendLayout()
        Me.SuspendLayout()
        '
        'WebView
        '
        Me.WebView.AllowExternalDrop = False
        Me.WebView.CreationProperties = Nothing
        Me.WebView.DefaultBackgroundColor = System.Drawing.Color.White
        Me.WebView.Dock = System.Windows.Forms.DockStyle.Fill
        Me.WebView.Location = New System.Drawing.Point(0, 0)
        Me.WebView.Name = "WebView"
        Me.WebView.Size = New System.Drawing.Size(984, 519)
        Me.WebView.TabIndex = 0
        Me.WebView.ZoomFactor = 1.0R
        '
        'EventLog
        '
        Me.EventLog.Dock = System.Windows.Forms.DockStyle.Bottom
        Me.EventLog.IntegralHeight = False
        Me.EventLog.ItemHeight = 15
        Me.EventLog.Location = New System.Drawing.Point(0, 519)
        Me.EventLog.Name = "EventLog"
        Me.EventLog.Size = New System.Drawing.Size(984, 120)
        Me.EventLog.TabIndex = 2
        Me.EventLog.TabStop = False
        '
        'StatusStrip
        '
        Me.StatusStrip.Items.AddRange(New System.Windows.Forms.ToolStripItem() {Me.StatusLabel, Me.ImageStatusLabel})
        Me.StatusStrip.Location = New System.Drawing.Point(0, 639)
        Me.StatusStrip.Name = "StatusStrip"
        Me.StatusStrip.Size = New System.Drawing.Size(984, 22)
        Me.StatusStrip.TabIndex = 1
        '
        'StatusLabel
        '
        Me.StatusLabel.Name = "StatusLabel"
        Me.StatusLabel.Size = New System.Drawing.Size(55, 17)
        Me.StatusLabel.Text = "準備中…"
        '
        'ImageStatusLabel
        '
        Me.ImageStatusLabel.Name = "ImageStatusLabel"
        Me.ImageStatusLabel.Size = New System.Drawing.Size(0, 17)
        '
        'MainForm
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(7.0!, 15.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font
        Me.ClientSize = New System.Drawing.Size(984, 661)
        Me.Controls.Add(Me.WebView)
        Me.Controls.Add(Me.EventLog)
        Me.Controls.Add(Me.StatusStrip)
        Me.Name = "MainForm"
        Me.Text = "T1: WebView2"
        CType(Me.WebView, System.ComponentModel.ISupportInitialize).EndInit()
        Me.StatusStrip.ResumeLayout(False)
        Me.StatusStrip.PerformLayout()
        Me.ResumeLayout(False)
        Me.PerformLayout()

    End Sub

    Friend WithEvents WebView As Microsoft.Web.WebView2.WinForms.WebView2
    Friend WithEvents StatusStrip As System.Windows.Forms.StatusStrip
    Friend WithEvents StatusLabel As System.Windows.Forms.ToolStripStatusLabel
    Friend WithEvents ImageStatusLabel As System.Windows.Forms.ToolStripStatusLabel
    Friend WithEvents EventLog As System.Windows.Forms.ListBox
End Class
