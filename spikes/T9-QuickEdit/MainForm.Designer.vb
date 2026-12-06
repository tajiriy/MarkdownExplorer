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
        Me.FocusBox = New System.Windows.Forms.TextBox()
        Me.EventLog = New System.Windows.Forms.ListBox()
        CType(Me.WebView, System.ComponentModel.ISupportInitialize).BeginInit()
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
        Me.WebView.Size = New System.Drawing.Size(900, 420)
        Me.WebView.TabIndex = 0
        Me.WebView.ZoomFactor = 1.0R
        '
        'FocusBox
        '
        Me.FocusBox.Dock = System.Windows.Forms.DockStyle.Bottom
        Me.FocusBox.Location = New System.Drawing.Point(0, 420)
        Me.FocusBox.Name = "FocusBox"
        Me.FocusBox.Size = New System.Drawing.Size(900, 23)
        Me.FocusBox.TabIndex = 1
        Me.FocusBox.Text = "フォーカスを移すための欄"
        '
        'EventLog
        '
        Me.EventLog.Dock = System.Windows.Forms.DockStyle.Bottom
        Me.EventLog.IntegralHeight = False
        Me.EventLog.ItemHeight = 15
        Me.EventLog.Location = New System.Drawing.Point(0, 443)
        Me.EventLog.Name = "EventLog"
        Me.EventLog.Size = New System.Drawing.Size(900, 160)
        Me.EventLog.TabIndex = 2
        Me.EventLog.TabStop = False
        '
        'MainForm
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.ClientSize = New System.Drawing.Size(900, 603)
        Me.Controls.Add(Me.WebView)
        Me.Controls.Add(Me.FocusBox)
        Me.Controls.Add(Me.EventLog)
        Me.Name = "MainForm"
        Me.StartPosition = System.Windows.Forms.FormStartPosition.Manual
        Me.Location = New System.Drawing.Point(100, 100)
        Me.Text = "T9: 簡易編集の技術検証"
        CType(Me.WebView, System.ComponentModel.ISupportInitialize).EndInit()
        Me.ResumeLayout(False)
        Me.PerformLayout()

    End Sub

    Friend WithEvents WebView As Microsoft.Web.WebView2.WinForms.WebView2
    Friend WithEvents FocusBox As System.Windows.Forms.TextBox
    Friend WithEvents EventLog As System.Windows.Forms.ListBox
End Class
