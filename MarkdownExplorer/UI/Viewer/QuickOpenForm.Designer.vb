<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class QuickOpenForm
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
        Me.QueryBox = New System.Windows.Forms.TextBox()
        Me.ResultList = New System.Windows.Forms.ListView()
        Me.NameColumn = New System.Windows.Forms.ColumnHeader()
        Me.LocationColumn = New System.Windows.Forms.ColumnHeader()
        Me.StatusLabel = New System.Windows.Forms.Label()
        Me.SearchTimer = New System.Windows.Forms.Timer(Me.components)
        Me.SuspendLayout()
        '
        'QueryBox
        '
        Me.QueryBox.AccessibleName = "Markdown を名前で探す"
        Me.QueryBox.Dock = System.Windows.Forms.DockStyle.Top
        Me.QueryBox.Location = New System.Drawing.Point(4, 4)
        Me.QueryBox.Name = "QueryBox"
        Me.QueryBox.Size = New System.Drawing.Size(552, 23)
        Me.QueryBox.TabIndex = 0
        '
        'ResultList
        '
        Me.ResultList.AccessibleName = "見つかった Markdown"
        Me.ResultList.Columns.AddRange(New System.Windows.Forms.ColumnHeader() {Me.NameColumn, Me.LocationColumn})
        Me.ResultList.Dock = System.Windows.Forms.DockStyle.Fill
        Me.ResultList.FullRowSelect = True
        Me.ResultList.HeaderStyle = System.Windows.Forms.ColumnHeaderStyle.None
        Me.ResultList.HideSelection = False
        Me.ResultList.Location = New System.Drawing.Point(4, 27)
        Me.ResultList.MultiSelect = False
        Me.ResultList.Name = "ResultList"
        Me.ResultList.ShowItemToolTips = True
        Me.ResultList.Size = New System.Drawing.Size(552, 307)
        Me.ResultList.TabIndex = 1
        Me.ResultList.UseCompatibleStateImageBehavior = False
        Me.ResultList.View = System.Windows.Forms.View.Details
        '
        'NameColumn
        '
        Me.NameColumn.Text = "名前"
        Me.NameColumn.Width = 200
        '
        'LocationColumn
        '
        Me.LocationColumn.Text = "場所"
        Me.LocationColumn.Width = 330
        '
        'StatusLabel
        '
        Me.StatusLabel.Dock = System.Windows.Forms.DockStyle.Bottom
        Me.StatusLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.StatusLabel.Location = New System.Drawing.Point(4, 334)
        Me.StatusLabel.Name = "StatusLabel"
        Me.StatusLabel.Size = New System.Drawing.Size(552, 22)
        Me.StatusLabel.TabIndex = 2
        Me.StatusLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'SearchTimer
        '
        Me.SearchTimer.Interval = 60
        '
        'QuickOpenForm
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.ClientSize = New System.Drawing.Size(560, 360)
        Me.Controls.Add(Me.ResultList)
        Me.Controls.Add(Me.StatusLabel)
        Me.Controls.Add(Me.QueryBox)
        Me.Font = New System.Drawing.Font("Yu Gothic UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedToolWindow
        Me.KeyPreview = True
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.Name = "QuickOpenForm"
        Me.Padding = New System.Windows.Forms.Padding(4)
        Me.ShowIcon = False
        Me.ShowInTaskbar = False
        Me.StartPosition = System.Windows.Forms.FormStartPosition.Manual
        Me.Text = "Markdown を開く（Ctrl+P）"
        Me.ResumeLayout(False)
        Me.PerformLayout()

    End Sub

    Friend WithEvents QueryBox As System.Windows.Forms.TextBox
    Friend WithEvents ResultList As System.Windows.Forms.ListView
    Friend WithEvents NameColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents LocationColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents StatusLabel As System.Windows.Forms.Label
    Friend WithEvents SearchTimer As System.Windows.Forms.Timer
End Class
