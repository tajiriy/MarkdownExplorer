<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class AssociationSettingsPage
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
        Me.DescriptionLabel = New System.Windows.Forms.Label()
        Me.ExeLabel = New System.Windows.Forms.Label()
        Me.StateCaptionLabel = New System.Windows.Forms.Label()
        Me.StateLabel = New System.Windows.Forms.Label()
        Me.ButtonPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.RegisterButton = New System.Windows.Forms.Button()
        Me.UnregisterButton = New System.Windows.Forms.Button()
        Me.DefaultAppsButton = New System.Windows.Forms.Button()
        Me.GuideLabel = New System.Windows.Forms.Label()
        Me.ButtonPanel.SuspendLayout()
        Me.SuspendLayout()
        '
        'DescriptionLabel
        '
        Me.DescriptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.DescriptionLabel.Location = New System.Drawing.Point(0, 0)
        Me.DescriptionLabel.Name = "DescriptionLabel"
        Me.DescriptionLabel.Size = New System.Drawing.Size(600, 56)
        Me.DescriptionLabel.TabIndex = 0
        Me.DescriptionLabel.Text = ".md・.markdown を MarkdownExplorer で開けるように、Windows に登録します。ユーザー単位の登録なので、管理者権限は要りません。登録しても、ほかのアプリの登録は変わりません。"
        '
        'ExeLabel
        '
        Me.ExeLabel.AutoEllipsis = True
        Me.ExeLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ExeLabel.ForeColor = System.Drawing.SystemColors.GrayText
        Me.ExeLabel.Location = New System.Drawing.Point(0, 56)
        Me.ExeLabel.Name = "ExeLabel"
        Me.ExeLabel.Size = New System.Drawing.Size(600, 32)
        Me.ExeLabel.TabIndex = 1
        Me.ExeLabel.Text = "このアプリ:"
        '
        'StateCaptionLabel
        '
        Me.StateCaptionLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.StateCaptionLabel.Font = New System.Drawing.Font("Yu Gothic UI", 9.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.StateCaptionLabel.Location = New System.Drawing.Point(0, 88)
        Me.StateCaptionLabel.Name = "StateCaptionLabel"
        Me.StateCaptionLabel.Size = New System.Drawing.Size(600, 24)
        Me.StateCaptionLabel.TabIndex = 2
        Me.StateCaptionLabel.Text = "今の状態"
        '
        'StateLabel
        '
        Me.StateLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.StateLabel.Location = New System.Drawing.Point(0, 112)
        Me.StateLabel.Name = "StateLabel"
        Me.StateLabel.Size = New System.Drawing.Size(600, 76)
        Me.StateLabel.TabIndex = 3
        Me.StateLabel.Text = "確かめています..."
        '
        'ButtonPanel
        '
        Me.ButtonPanel.AutoSize = True
        Me.ButtonPanel.Controls.Add(Me.RegisterButton)
        Me.ButtonPanel.Controls.Add(Me.UnregisterButton)
        Me.ButtonPanel.Controls.Add(Me.DefaultAppsButton)
        Me.ButtonPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ButtonPanel.Location = New System.Drawing.Point(0, 188)
        Me.ButtonPanel.Name = "ButtonPanel"
        Me.ButtonPanel.Padding = New System.Windows.Forms.Padding(0, 4, 0, 12)
        Me.ButtonPanel.Size = New System.Drawing.Size(600, 51)
        Me.ButtonPanel.TabIndex = 4
        '
        'RegisterButton
        '
        Me.RegisterButton.AutoSize = True
        Me.RegisterButton.Enabled = False
        Me.RegisterButton.Location = New System.Drawing.Point(3, 7)
        Me.RegisterButton.MinimumSize = New System.Drawing.Size(100, 29)
        Me.RegisterButton.Name = "RegisterButton"
        Me.RegisterButton.Size = New System.Drawing.Size(100, 29)
        Me.RegisterButton.TabIndex = 0
        Me.RegisterButton.Text = "登録する"
        Me.RegisterButton.UseVisualStyleBackColor = True
        '
        'UnregisterButton
        '
        Me.UnregisterButton.AutoSize = True
        Me.UnregisterButton.Enabled = False
        Me.UnregisterButton.Location = New System.Drawing.Point(109, 7)
        Me.UnregisterButton.MinimumSize = New System.Drawing.Size(100, 29)
        Me.UnregisterButton.Name = "UnregisterButton"
        Me.UnregisterButton.Size = New System.Drawing.Size(117, 29)
        Me.UnregisterButton.TabIndex = 1
        Me.UnregisterButton.Text = "登録を解除する"
        Me.UnregisterButton.UseVisualStyleBackColor = True
        '
        'DefaultAppsButton
        '
        Me.DefaultAppsButton.AutoSize = True
        Me.DefaultAppsButton.Enabled = False
        Me.DefaultAppsButton.Location = New System.Drawing.Point(232, 7)
        Me.DefaultAppsButton.MinimumSize = New System.Drawing.Size(100, 29)
        Me.DefaultAppsButton.Name = "DefaultAppsButton"
        Me.DefaultAppsButton.Size = New System.Drawing.Size(186, 29)
        Me.DefaultAppsButton.TabIndex = 2
        Me.DefaultAppsButton.Text = "既定のアプリの設定を開く"
        Me.DefaultAppsButton.UseVisualStyleBackColor = True
        '
        'GuideLabel
        '
        Me.GuideLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.GuideLabel.Location = New System.Drawing.Point(0, 239)
        Me.GuideLabel.Name = "GuideLabel"
        Me.GuideLabel.Size = New System.Drawing.Size(600, 120)
        Me.GuideLabel.TabIndex = 5
        Me.GuideLabel.Text = "登録しただけでは、.md を開くアプリは変わりません（Windows 10/11 では、アプリが既定のアプリを変えられないため）。Windows の「既定のアプリ」の設定で、.md と .markdown を開くアプリに MarkdownExplorer を選んでください。登録すると、その設定画面を開きます。" & Global.Microsoft.VisualBasic.ChrW(13) & Global.Microsoft.VisualBasic.ChrW(10) & Global.Microsoft.VisualBasic.ChrW(13) & Global.Microsoft.VisualBasic.ChrW(10) & "標準エクスプローラで .md を右クリックし、「プログラムから開く」から選ぶこともできます。登録を解除すると、MarkdownExplorer を選んでいた拡張子は、次に開くときに Windows がアプリを選び直させます。"
        '
        'AssociationSettingsPage
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.Controls.Add(Me.GuideLabel)
        Me.Controls.Add(Me.ButtonPanel)
        Me.Controls.Add(Me.StateLabel)
        Me.Controls.Add(Me.StateCaptionLabel)
        Me.Controls.Add(Me.ExeLabel)
        Me.Controls.Add(Me.DescriptionLabel)
        Me.Font = New System.Drawing.Font("Yu Gothic UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.Name = "AssociationSettingsPage"
        Me.Size = New System.Drawing.Size(600, 420)
        Me.ButtonPanel.ResumeLayout(False)
        Me.ButtonPanel.PerformLayout()
        Me.ResumeLayout(False)
        Me.PerformLayout()

    End Sub

    Friend WithEvents DescriptionLabel As System.Windows.Forms.Label
    Friend WithEvents ExeLabel As System.Windows.Forms.Label
    Friend WithEvents StateCaptionLabel As System.Windows.Forms.Label
    Friend WithEvents StateLabel As System.Windows.Forms.Label
    Friend WithEvents ButtonPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents RegisterButton As System.Windows.Forms.Button
    Friend WithEvents UnregisterButton As System.Windows.Forms.Button
    Friend WithEvents DefaultAppsButton As System.Windows.Forms.Button
    Friend WithEvents GuideLabel As System.Windows.Forms.Label
End Class
