<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class ShortcutsSettingsPage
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
        Me.NoteLabel = New System.Windows.Forms.Label()
        Me.ExplorerCaptionLabel = New System.Windows.Forms.Label()
        Me.ExplorerList = New System.Windows.Forms.ListView()
        Me.ExplorerKeysColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.ExplorerActionColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.ViewerCaptionLabel = New System.Windows.Forms.Label()
        Me.ViewerList = New System.Windows.Forms.ListView()
        Me.ViewerKeysColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.ViewerActionColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.SuspendLayout()
        '
        'NoteLabel
        '
        Me.NoteLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.NoteLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.NoteLabel.Location = New System.Drawing.Point(0, 0)
        Me.NoteLabel.Name = "NoteLabel"
        Me.NoteLabel.Size = New System.Drawing.Size(600, 44)
        Me.NoteLabel.TabIndex = 0
        Me.NoteLabel.Text = "キーは変えられません（表示だけ）。検索ボックス・アドレスバーなどの入力中とプレビュー・ビューワの本文では、文字の編集のキー（Ctrl+C・Ctrl+A・矢印など）はその場の動作になります。"
        '
        'ExplorerCaptionLabel
        '
        Me.ExplorerCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ExplorerCaptionLabel.Font = New System.Drawing.Font("Yu Gothic UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.ExplorerCaptionLabel.Location = New System.Drawing.Point(0, 44)
        Me.ExplorerCaptionLabel.Name = "ExplorerCaptionLabel"
        Me.ExplorerCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.ExplorerCaptionLabel.TabIndex = 1
        Me.ExplorerCaptionLabel.Text = "エクスプローラウィンドウ"
        '
        'ExplorerList
        '
        Me.ExplorerList.AccessibleName = "エクスプローラウィンドウのキーボードショートカット"
        Me.ExplorerList.Columns.AddRange(New System.Windows.Forms.ColumnHeader() {Me.ExplorerKeysColumn, Me.ExplorerActionColumn})
        Me.ExplorerList.Dock = System.Windows.Forms.DockStyle.Fill
        Me.ExplorerList.FullRowSelect = True
        Me.ExplorerList.HeaderStyle = System.Windows.Forms.ColumnHeaderStyle.Nonclickable
        Me.ExplorerList.HideSelection = False
        Me.ExplorerList.Location = New System.Drawing.Point(0, 68)
        Me.ExplorerList.MultiSelect = False
        Me.ExplorerList.Name = "ExplorerList"
        Me.ExplorerList.Size = New System.Drawing.Size(600, 172)
        Me.ExplorerList.TabIndex = 2
        Me.ExplorerList.UseCompatibleStateImageBehavior = False
        Me.ExplorerList.View = System.Windows.Forms.View.Details
        '
        'ExplorerKeysColumn
        '
        Me.ExplorerKeysColumn.Text = "キー"
        Me.ExplorerKeysColumn.Width = 220
        '
        'ExplorerActionColumn
        '
        Me.ExplorerActionColumn.Text = "動作"
        Me.ExplorerActionColumn.Width = 350
        '
        'ViewerCaptionLabel
        '
        Me.ViewerCaptionLabel.Dock = System.Windows.Forms.DockStyle.Bottom
        Me.ViewerCaptionLabel.Font = New System.Drawing.Font("Yu Gothic UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.ViewerCaptionLabel.Location = New System.Drawing.Point(0, 240)
        Me.ViewerCaptionLabel.Name = "ViewerCaptionLabel"
        Me.ViewerCaptionLabel.Padding = New System.Windows.Forms.Padding(0, 8, 0, 0)
        Me.ViewerCaptionLabel.Size = New System.Drawing.Size(600, 30)
        Me.ViewerCaptionLabel.TabIndex = 3
        Me.ViewerCaptionLabel.Text = "ビューワウィンドウ"
        '
        'ViewerList
        '
        Me.ViewerList.AccessibleName = "ビューワウィンドウのキーボードショートカット"
        Me.ViewerList.Columns.AddRange(New System.Windows.Forms.ColumnHeader() {Me.ViewerKeysColumn, Me.ViewerActionColumn})
        Me.ViewerList.Dock = System.Windows.Forms.DockStyle.Bottom
        Me.ViewerList.FullRowSelect = True
        Me.ViewerList.HeaderStyle = System.Windows.Forms.ColumnHeaderStyle.Nonclickable
        Me.ViewerList.HideSelection = False
        Me.ViewerList.Location = New System.Drawing.Point(0, 270)
        Me.ViewerList.MultiSelect = False
        Me.ViewerList.Name = "ViewerList"
        Me.ViewerList.Size = New System.Drawing.Size(600, 150)
        Me.ViewerList.TabIndex = 4
        Me.ViewerList.UseCompatibleStateImageBehavior = False
        Me.ViewerList.View = System.Windows.Forms.View.Details
        '
        'ViewerKeysColumn
        '
        Me.ViewerKeysColumn.Text = "キー"
        Me.ViewerKeysColumn.Width = 220
        '
        'ViewerActionColumn
        '
        Me.ViewerActionColumn.Text = "動作"
        Me.ViewerActionColumn.Width = 350
        '
        'ShortcutsSettingsPage
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.Controls.Add(Me.ExplorerList)
        Me.Controls.Add(Me.ExplorerCaptionLabel)
        Me.Controls.Add(Me.ViewerCaptionLabel)
        Me.Controls.Add(Me.ViewerList)
        Me.Controls.Add(Me.NoteLabel)
        Me.Font = New System.Drawing.Font("Yu Gothic UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.Name = "ShortcutsSettingsPage"
        Me.Size = New System.Drawing.Size(600, 420)
        Me.ResumeLayout(False)

    End Sub

    Friend WithEvents NoteLabel As System.Windows.Forms.Label
    Friend WithEvents ExplorerCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents ExplorerList As System.Windows.Forms.ListView
    Friend WithEvents ExplorerKeysColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents ExplorerActionColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents ViewerCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents ViewerList As System.Windows.Forms.ListView
    Friend WithEvents ViewerKeysColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents ViewerActionColumn As System.Windows.Forms.ColumnHeader
End Class
