<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class SettingsForm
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
        Me.PageList = New System.Windows.Forms.ListBox()
        Me.ContentPanel = New System.Windows.Forms.Panel()
        Me.PageHost = New System.Windows.Forms.Panel()
        Me.IndexPage = New MarkdownExplorer.IndexSettingsPage()
        Me.AssociationPage = New MarkdownExplorer.AssociationSettingsPage()
        Me.SearchPage = New MarkdownExplorer.SearchSettingsPage()
        Me.QuickAccessPage = New MarkdownExplorer.QuickAccessSettingsPage()
        Me.PreviewPage = New MarkdownExplorer.PreviewSettingsPage()
        Me.ViewerPage = New MarkdownExplorer.ViewerSettingsPage()
        Me.ExternalAppsPage = New MarkdownExplorer.ExternalAppsSettingsPage()
        Me.GeneralPage = New MarkdownExplorer.GeneralSettingsPage()
        Me.ShortcutsPage = New MarkdownExplorer.ShortcutsSettingsPage()
        Me.ReadOnlyLabel = New System.Windows.Forms.Label()
        Me.PageTitleLabel = New System.Windows.Forms.Label()
        Me.ButtonPanel = New System.Windows.Forms.FlowLayoutPanel()
        Me.ApplySettingsButton = New System.Windows.Forms.Button()
        Me.CancelSettingsButton = New System.Windows.Forms.Button()
        Me.OkSettingsButton = New System.Windows.Forms.Button()
        Me.ContentPanel.SuspendLayout()
        Me.PageHost.SuspendLayout()
        Me.ButtonPanel.SuspendLayout()
        Me.SuspendLayout()
        '
        'PageList
        '
        Me.PageList.AccessibleName = "ページ"
        Me.PageList.Dock = System.Windows.Forms.DockStyle.Left
        Me.PageList.DrawMode = System.Windows.Forms.DrawMode.OwnerDrawFixed
        Me.PageList.FormattingEnabled = True
        Me.PageList.IntegralHeight = False
        Me.PageList.ItemHeight = 26
        Me.PageList.Items.AddRange(New Object() {"全般", "索引", "検索", "クイックアクセス", "プレビュー", "ビューワ", "外部アプリ", "関連付け", "ショートカット"})
        Me.PageList.Location = New System.Drawing.Point(0, 0)
        Me.PageList.Name = "PageList"
        Me.PageList.Size = New System.Drawing.Size(170, 515)
        Me.PageList.TabIndex = 0
        '
        'ContentPanel
        '
        Me.ContentPanel.Controls.Add(Me.PageHost)
        Me.ContentPanel.Controls.Add(Me.ReadOnlyLabel)
        Me.ContentPanel.Controls.Add(Me.PageTitleLabel)
        Me.ContentPanel.Dock = System.Windows.Forms.DockStyle.Fill
        Me.ContentPanel.Location = New System.Drawing.Point(170, 0)
        Me.ContentPanel.Name = "ContentPanel"
        Me.ContentPanel.Padding = New System.Windows.Forms.Padding(12, 8, 12, 0)
        Me.ContentPanel.Size = New System.Drawing.Size(630, 515)
        Me.ContentPanel.TabIndex = 1
        '
        'PageHost
        '
        Me.PageHost.Controls.Add(Me.IndexPage)
        Me.PageHost.Controls.Add(Me.AssociationPage)
        Me.PageHost.Controls.Add(Me.SearchPage)
        Me.PageHost.Controls.Add(Me.QuickAccessPage)
        Me.PageHost.Controls.Add(Me.PreviewPage)
        Me.PageHost.Controls.Add(Me.ViewerPage)
        Me.PageHost.Controls.Add(Me.ExternalAppsPage)
        Me.PageHost.Controls.Add(Me.GeneralPage)
        Me.PageHost.Controls.Add(Me.ShortcutsPage)
        Me.PageHost.Dock = System.Windows.Forms.DockStyle.Fill
        Me.PageHost.Location = New System.Drawing.Point(12, 76)
        Me.PageHost.Name = "PageHost"
        Me.PageHost.Size = New System.Drawing.Size(606, 439)
        Me.PageHost.TabIndex = 2
        '
        'IndexPage
        '
        Me.IndexPage.Dock = System.Windows.Forms.DockStyle.Fill
        Me.IndexPage.Location = New System.Drawing.Point(0, 0)
        Me.IndexPage.Name = "IndexPage"
        Me.IndexPage.Size = New System.Drawing.Size(606, 439)
        Me.IndexPage.TabIndex = 0
        '
        'AssociationPage
        '
        Me.AssociationPage.Dock = System.Windows.Forms.DockStyle.Fill
        Me.AssociationPage.Location = New System.Drawing.Point(0, 0)
        Me.AssociationPage.Name = "AssociationPage"
        Me.AssociationPage.Size = New System.Drawing.Size(606, 439)
        Me.AssociationPage.TabIndex = 1
        Me.AssociationPage.Visible = False
        '
        'SearchPage
        '
        Me.SearchPage.Dock = System.Windows.Forms.DockStyle.Fill
        Me.SearchPage.Location = New System.Drawing.Point(0, 0)
        Me.SearchPage.Name = "SearchPage"
        Me.SearchPage.Size = New System.Drawing.Size(606, 439)
        Me.SearchPage.TabIndex = 2
        Me.SearchPage.Visible = False
        '
        'QuickAccessPage
        '
        Me.QuickAccessPage.Dock = System.Windows.Forms.DockStyle.Fill
        Me.QuickAccessPage.Location = New System.Drawing.Point(0, 0)
        Me.QuickAccessPage.Name = "QuickAccessPage"
        Me.QuickAccessPage.Size = New System.Drawing.Size(606, 439)
        Me.QuickAccessPage.TabIndex = 3
        Me.QuickAccessPage.Visible = False
        '
        'PreviewPage
        '
        Me.PreviewPage.Dock = System.Windows.Forms.DockStyle.Fill
        Me.PreviewPage.Location = New System.Drawing.Point(0, 0)
        Me.PreviewPage.Name = "PreviewPage"
        Me.PreviewPage.Size = New System.Drawing.Size(606, 439)
        Me.PreviewPage.TabIndex = 4
        Me.PreviewPage.Visible = False
        '
        'ViewerPage
        '
        Me.ViewerPage.Dock = System.Windows.Forms.DockStyle.Fill
        Me.ViewerPage.Location = New System.Drawing.Point(0, 0)
        Me.ViewerPage.Name = "ViewerPage"
        Me.ViewerPage.Size = New System.Drawing.Size(606, 439)
        Me.ViewerPage.TabIndex = 5
        Me.ViewerPage.Visible = False
        '
        'ExternalAppsPage
        '
        Me.ExternalAppsPage.Dock = System.Windows.Forms.DockStyle.Fill
        Me.ExternalAppsPage.Location = New System.Drawing.Point(0, 0)
        Me.ExternalAppsPage.Name = "ExternalAppsPage"
        Me.ExternalAppsPage.Size = New System.Drawing.Size(606, 439)
        Me.ExternalAppsPage.TabIndex = 6
        Me.ExternalAppsPage.Visible = False
        '
        'GeneralPage
        '
        Me.GeneralPage.Dock = System.Windows.Forms.DockStyle.Fill
        Me.GeneralPage.Location = New System.Drawing.Point(0, 0)
        Me.GeneralPage.Name = "GeneralPage"
        Me.GeneralPage.Size = New System.Drawing.Size(606, 439)
        Me.GeneralPage.TabIndex = 7
        Me.GeneralPage.Visible = False
        '
        'ShortcutsPage
        '
        Me.ShortcutsPage.Dock = System.Windows.Forms.DockStyle.Fill
        Me.ShortcutsPage.Location = New System.Drawing.Point(0, 0)
        Me.ShortcutsPage.Name = "ShortcutsPage"
        Me.ShortcutsPage.Size = New System.Drawing.Size(606, 439)
        Me.ShortcutsPage.TabIndex = 8
        Me.ShortcutsPage.Visible = False
        '
        'ReadOnlyLabel
        '
        Me.ReadOnlyLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ReadOnlyLabel.ForeColor = System.Drawing.Color.DarkRed
        Me.ReadOnlyLabel.Location = New System.Drawing.Point(12, 40)
        Me.ReadOnlyLabel.Name = "ReadOnlyLabel"
        Me.ReadOnlyLabel.Size = New System.Drawing.Size(606, 36)
        Me.ReadOnlyLabel.TabIndex = 1
        Me.ReadOnlyLabel.Text = "設定ファイルを読めなかったので、変更は保存されません。設定は変えられません（すぐ効く操作と、表示だけが使えます）。"
        Me.ReadOnlyLabel.Visible = False
        '
        'PageTitleLabel
        '
        Me.PageTitleLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.PageTitleLabel.Font = New System.Drawing.Font("Meiryo UI", 12.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.PageTitleLabel.Location = New System.Drawing.Point(12, 8)
        Me.PageTitleLabel.Name = "PageTitleLabel"
        Me.PageTitleLabel.Size = New System.Drawing.Size(606, 32)
        Me.PageTitleLabel.TabIndex = 0
        Me.PageTitleLabel.Text = "索引"
        '
        'ButtonPanel
        '
        Me.ButtonPanel.AutoSize = True
        Me.ButtonPanel.Controls.Add(Me.ApplySettingsButton)
        Me.ButtonPanel.Controls.Add(Me.CancelSettingsButton)
        Me.ButtonPanel.Controls.Add(Me.OkSettingsButton)
        Me.ButtonPanel.Dock = System.Windows.Forms.DockStyle.Bottom
        Me.ButtonPanel.FlowDirection = System.Windows.Forms.FlowDirection.RightToLeft
        Me.ButtonPanel.Location = New System.Drawing.Point(0, 515)
        Me.ButtonPanel.Name = "ButtonPanel"
        Me.ButtonPanel.Padding = New System.Windows.Forms.Padding(8)
        Me.ButtonPanel.Size = New System.Drawing.Size(800, 51)
        Me.ButtonPanel.TabIndex = 2
        '
        'ApplySettingsButton
        '
        Me.ApplySettingsButton.Enabled = False
        Me.ApplySettingsButton.Location = New System.Drawing.Point(689, 11)
        Me.ApplySettingsButton.Name = "ApplySettingsButton"
        Me.ApplySettingsButton.Size = New System.Drawing.Size(92, 29)
        Me.ApplySettingsButton.TabIndex = 2
        Me.ApplySettingsButton.Text = "適用"
        Me.ApplySettingsButton.UseVisualStyleBackColor = True
        '
        'CancelSettingsButton
        '
        Me.CancelSettingsButton.Location = New System.Drawing.Point(591, 11)
        Me.CancelSettingsButton.Name = "CancelSettingsButton"
        Me.CancelSettingsButton.Size = New System.Drawing.Size(92, 29)
        Me.CancelSettingsButton.TabIndex = 1
        Me.CancelSettingsButton.Text = "キャンセル"
        Me.CancelSettingsButton.UseVisualStyleBackColor = True
        '
        'OkSettingsButton
        '
        Me.OkSettingsButton.Location = New System.Drawing.Point(493, 11)
        Me.OkSettingsButton.Name = "OkSettingsButton"
        Me.OkSettingsButton.Size = New System.Drawing.Size(92, 29)
        Me.OkSettingsButton.TabIndex = 0
        Me.OkSettingsButton.Text = "OK"
        Me.OkSettingsButton.UseVisualStyleBackColor = True
        '
        'SettingsForm
        '
        Me.AcceptButton = Me.OkSettingsButton
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.CancelButton = Me.CancelSettingsButton
        Me.ClientSize = New System.Drawing.Size(800, 566)
        Me.Controls.Add(Me.ContentPanel)
        Me.Controls.Add(Me.PageList)
        Me.Controls.Add(Me.ButtonPanel)
        Me.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.MinimizeBox = True
        Me.MinimumSize = New System.Drawing.Size(640, 420)
        Me.Name = "SettingsForm"
        Me.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen
        Me.Text = "設定 - MarkdownExplorer"
        Me.ContentPanel.ResumeLayout(False)
        Me.PageHost.ResumeLayout(False)
        Me.ButtonPanel.ResumeLayout(False)
        Me.ButtonPanel.PerformLayout()
        Me.ResumeLayout(False)
        Me.PerformLayout()

    End Sub

    Friend WithEvents PageList As System.Windows.Forms.ListBox
    Friend WithEvents ContentPanel As System.Windows.Forms.Panel
    Friend WithEvents PageHost As System.Windows.Forms.Panel
    Friend WithEvents IndexPage As MarkdownExplorer.IndexSettingsPage
    Friend WithEvents AssociationPage As MarkdownExplorer.AssociationSettingsPage
    Friend WithEvents SearchPage As MarkdownExplorer.SearchSettingsPage
    Friend WithEvents QuickAccessPage As MarkdownExplorer.QuickAccessSettingsPage
    Friend WithEvents PreviewPage As MarkdownExplorer.PreviewSettingsPage
    Friend WithEvents ViewerPage As MarkdownExplorer.ViewerSettingsPage
    Friend WithEvents ExternalAppsPage As MarkdownExplorer.ExternalAppsSettingsPage
    Friend WithEvents GeneralPage As MarkdownExplorer.GeneralSettingsPage
    Friend WithEvents ShortcutsPage As MarkdownExplorer.ShortcutsSettingsPage
    Friend WithEvents ReadOnlyLabel As System.Windows.Forms.Label
    Friend WithEvents PageTitleLabel As System.Windows.Forms.Label
    Friend WithEvents ButtonPanel As System.Windows.Forms.FlowLayoutPanel
    Friend WithEvents ApplySettingsButton As System.Windows.Forms.Button
    Friend WithEvents CancelSettingsButton As System.Windows.Forms.Button
    Friend WithEvents OkSettingsButton As System.Windows.Forms.Button
End Class
