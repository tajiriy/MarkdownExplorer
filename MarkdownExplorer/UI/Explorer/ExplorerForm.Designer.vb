<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class ExplorerForm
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
        Me.ToolbarPanel = New System.Windows.Forms.Panel()
        Me.AddressBarPanel = New System.Windows.Forms.Panel()
        Me.BreadcrumbToolStrip = New System.Windows.Forms.ToolStrip()
        Me.AddressTextBox = New System.Windows.Forms.TextBox()
        Me.TabBar = New MarkdownExplorer.TabStripBar()
        Me.TabMenu = New System.Windows.Forms.ContextMenuStrip(Me.components)
        Me.CloseTabMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.CloseOtherTabsMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.CloseTabsToRightMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.TabMenuSeparator = New System.Windows.Forms.ToolStripSeparator()
        Me.DuplicateTabMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.CommandToolStrip = New System.Windows.Forms.ToolStrip()
        Me.RefreshButton = New System.Windows.Forms.ToolStripButton()
        Me.PreviewButton = New System.Windows.Forms.ToolStripButton()
        Me.PreviewPositionButton = New System.Windows.Forms.ToolStripDropDownButton()
        Me.PreviewRightItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.PreviewBottomItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.SettingsButton = New System.Windows.Forms.ToolStripButton()
        Me.NavigationToolStrip = New System.Windows.Forms.ToolStrip()
        Me.BackButton = New System.Windows.Forms.ToolStripButton()
        Me.ForwardButton = New System.Windows.Forms.ToolStripButton()
        Me.UpButton = New System.Windows.Forms.ToolStripButton()
        Me.SearchBarPanel = New System.Windows.Forms.Panel()
        Me.SearchBoxFrame = New System.Windows.Forms.Panel()
        Me.SearchBox = New System.Windows.Forms.TextBox()
        Me.SearchOptionsToolStrip = New System.Windows.Forms.ToolStrip()
        Me.ScopeComboBox = New System.Windows.Forms.ToolStripComboBox()
        Me.RegexButton = New System.Windows.Forms.ToolStripButton()
        Me.FullPathButton = New System.Windows.Forms.ToolStripButton()
        Me.SearchModeToolStrip = New System.Windows.Forms.ToolStrip()
        Me.SidebarButton = New System.Windows.Forms.ToolStripButton()
        Me.SidebarButtonSeparator = New System.Windows.Forms.ToolStripSeparator()
        Me.AllModeButton = New System.Windows.Forms.ToolStripButton()
        Me.FolderModeButton = New System.Windows.Forms.ToolStripButton()
        Me.FileModeButton = New System.Windows.Forms.ToolStripButton()
        Me.MarkdownModeButton = New System.Windows.Forms.ToolStripButton()
        Me.ContentModeButton = New System.Windows.Forms.ToolStripButton()
        Me.MainSplit = New System.Windows.Forms.SplitContainer()
        Me.SidebarTree = New System.Windows.Forms.TreeView()
        Me.ContentSplit = New System.Windows.Forms.SplitContainer()
        Me.ItemList1 = New System.Windows.Forms.ListView()
        Me.NameColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.ModifiedColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.TypeColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.SizeColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.LocationColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.SnippetColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.PreviewPanel = New System.Windows.Forms.Panel()
        Me.PreviewHandlerPanel = New System.Windows.Forms.Panel()
        Me.PreviewView = New Microsoft.Web.WebView2.WinForms.WebView2()
        Me.PreviewGuidePanel = New System.Windows.Forms.Panel()
        Me.PreviewRuntimeLabel = New System.Windows.Forms.Label()
        Me.PreviewRuntimeLink = New System.Windows.Forms.LinkLabel()
        Me.PreviewFailedLabel = New System.Windows.Forms.Label()
        Me.PreviewStoppedLabel = New System.Windows.Forms.Label()
        Me.StatusBar = New System.Windows.Forms.StatusStrip()
        Me.ItemCountLabel = New System.Windows.Forms.ToolStripStatusLabel()
        Me.SelectionLabel = New System.Windows.Forms.ToolStripStatusLabel()
        Me.PreviewZoomLabel = New System.Windows.Forms.ToolStripStatusLabel()
        Me.MessageLabel = New System.Windows.Forms.ToolStripStatusLabel()
        Me.IndexStatusLabel = New System.Windows.Forms.ToolStripStatusLabel()
        Me.WatchStatusLabel = New System.Windows.Forms.ToolStripStatusLabel()
        Me.FolderWatchLabel = New System.Windows.Forms.ToolStripStatusLabel()
        Me.ScanStatusLabel = New System.Windows.Forms.ToolStripStatusLabel()
        Me.FullTextStatusLabel = New System.Windows.Forms.ToolStripStatusLabel()
        Me.WatchRefreshTimer = New System.Windows.Forms.Timer(Me.components)
        Me.SidebarRefreshTimer = New System.Windows.Forms.Timer(Me.components)
        Me.SearchDelayTimer = New System.Windows.Forms.Timer(Me.components)
        Me.SnippetTimer = New System.Windows.Forms.Timer(Me.components)
        Me.AddressCompletionList = New System.Windows.Forms.ListBox()
        Me.AddressCompletionTimer = New System.Windows.Forms.Timer(Me.components)
        Me.PreviewReloadTimer = New System.Windows.Forms.Timer(Me.components)
        Me.ClickRenameTimer = New System.Windows.Forms.Timer(Me.components)
        Me.SidebarImageList = New System.Windows.Forms.ImageList(Me.components)
        Me.ListIconImageList = New System.Windows.Forms.ImageList(Me.components)
        Me.SidebarMenu = New System.Windows.Forms.ContextMenuStrip(Me.components)
        Me.NewGroupMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.RenameGroupMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.AliasMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.RelinkMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.DeleteGroupMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.UnpinMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.FrequentAllMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.FrequentFoldersMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.FrequentFilesMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.FrequentMenuSeparator = New System.Windows.Forms.ToolStripSeparator()
        Me.RecentAllMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.RecentFoldersMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.RecentFilesMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.RecentMenuSeparator = New System.Windows.Forms.ToolStripSeparator()
        Me.HideFrequentMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.RemoveRecentMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.ClearRecentMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.MoveToGroupMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.PinEntryMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.PinTransferMenuSeparator = New System.Windows.Forms.ToolStripSeparator()
        Me.ExportPinsMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.ImportPinsMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.PinCurrentFolderMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.PasteSidebarMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.PasteSidebarMenuSeparator = New System.Windows.Forms.ToolStripSeparator()
        Me.ToolbarPanel.SuspendLayout()
        Me.AddressBarPanel.SuspendLayout()
        Me.BreadcrumbToolStrip.SuspendLayout()
        Me.CommandToolStrip.SuspendLayout()
        Me.NavigationToolStrip.SuspendLayout()
        Me.SearchBarPanel.SuspendLayout()
        Me.SearchBoxFrame.SuspendLayout()
        Me.SearchOptionsToolStrip.SuspendLayout()
        Me.SearchModeToolStrip.SuspendLayout()
        CType(Me.MainSplit, System.ComponentModel.ISupportInitialize).BeginInit()
        Me.MainSplit.Panel1.SuspendLayout()
        Me.MainSplit.Panel2.SuspendLayout()
        Me.MainSplit.SuspendLayout()
        CType(Me.ContentSplit, System.ComponentModel.ISupportInitialize).BeginInit()
        CType(Me.PreviewView, System.ComponentModel.ISupportInitialize).BeginInit()
        Me.ContentSplit.Panel1.SuspendLayout()
        Me.ContentSplit.Panel2.SuspendLayout()
        Me.ContentSplit.SuspendLayout()
        Me.StatusBar.SuspendLayout()
        Me.SidebarMenu.SuspendLayout()
        Me.TabMenu.SuspendLayout()
        Me.PreviewPanel.SuspendLayout()
        Me.PreviewGuidePanel.SuspendLayout()
        Me.SuspendLayout()
        '
        'ToolbarPanel
        '
        Me.ToolbarPanel.Controls.Add(Me.AddressBarPanel)
        Me.ToolbarPanel.Controls.Add(Me.CommandToolStrip)
        Me.ToolbarPanel.Controls.Add(Me.NavigationToolStrip)
        Me.ToolbarPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ToolbarPanel.Location = New System.Drawing.Point(0, 0)
        Me.ToolbarPanel.Name = "ToolbarPanel"
        Me.ToolbarPanel.Padding = New System.Windows.Forms.Padding(2)
        Me.ToolbarPanel.Size = New System.Drawing.Size(1184, 32)
        Me.ToolbarPanel.TabIndex = 0
        '
        'AddressBarPanel
        '
        Me.AddressBarPanel.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle
        Me.AddressBarPanel.Controls.Add(Me.BreadcrumbToolStrip)
        Me.AddressBarPanel.Controls.Add(Me.AddressTextBox)
        Me.AddressBarPanel.Dock = System.Windows.Forms.DockStyle.Fill
        Me.AddressBarPanel.Location = New System.Drawing.Point(86, 2)
        Me.AddressBarPanel.Name = "AddressBarPanel"
        Me.AddressBarPanel.Size = New System.Drawing.Size(1038, 28)
        Me.AddressBarPanel.TabIndex = 1
        '
        'BreadcrumbToolStrip
        '
        Me.BreadcrumbToolStrip.AccessibleName = "アドレスバー"
        Me.BreadcrumbToolStrip.AllowDrop = True
        Me.BreadcrumbToolStrip.BackColor = System.Drawing.SystemColors.Window
        Me.BreadcrumbToolStrip.CanOverflow = False
        Me.BreadcrumbToolStrip.Dock = System.Windows.Forms.DockStyle.Fill
        Me.BreadcrumbToolStrip.GripStyle = System.Windows.Forms.ToolStripGripStyle.Hidden
        Me.BreadcrumbToolStrip.Location = New System.Drawing.Point(0, 0)
        Me.BreadcrumbToolStrip.Name = "BreadcrumbToolStrip"
        Me.BreadcrumbToolStrip.RenderMode = System.Windows.Forms.ToolStripRenderMode.System
        Me.BreadcrumbToolStrip.Size = New System.Drawing.Size(1036, 26)
        Me.BreadcrumbToolStrip.TabIndex = 0
        '
        'AddressTextBox
        '
        Me.AddressTextBox.AccessibleName = "アドレス"
        Me.AddressTextBox.Anchor = CType(((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Left) _
            Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.AddressTextBox.BorderStyle = System.Windows.Forms.BorderStyle.None
        Me.AddressTextBox.Location = New System.Drawing.Point(4, 5)
        Me.AddressTextBox.Name = "AddressTextBox"
        Me.AddressTextBox.Size = New System.Drawing.Size(1028, 16)
        Me.AddressTextBox.TabIndex = 1
        Me.AddressTextBox.Visible = False
        '
        'CommandToolStrip
        '
        Me.CommandToolStrip.Dock = System.Windows.Forms.DockStyle.Right
        Me.CommandToolStrip.GripStyle = System.Windows.Forms.ToolStripGripStyle.Hidden
        Me.CommandToolStrip.LayoutStyle = System.Windows.Forms.ToolStripLayoutStyle.HorizontalStackWithOverflow
        Me.CommandToolStrip.Items.AddRange(New System.Windows.Forms.ToolStripItem() {Me.RefreshButton, Me.PreviewButton, Me.PreviewPositionButton, Me.SettingsButton})
        Me.CommandToolStrip.Location = New System.Drawing.Point(1101, 2)
        Me.CommandToolStrip.Name = "CommandToolStrip"
        Me.CommandToolStrip.Size = New System.Drawing.Size(81, 28)
        Me.CommandToolStrip.TabIndex = 2
        '
        'RefreshButton
        '
        Me.RefreshButton.AccessibleName = "再読み込み"
        Me.RefreshButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.RefreshButton.Name = "RefreshButton"
        Me.RefreshButton.Size = New System.Drawing.Size(23, 25)
        Me.RefreshButton.Text = "⟳"
        Me.RefreshButton.ToolTipText = "再読み込み（F5）"
        '
        'PreviewButton
        '
        Me.PreviewButton.AccessibleName = "プレビューペイン"
        Me.PreviewButton.Checked = True
        Me.PreviewButton.CheckState = System.Windows.Forms.CheckState.Checked
        Me.PreviewButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.PreviewButton.Name = "PreviewButton"
        Me.PreviewButton.Size = New System.Drawing.Size(23, 25)
        Me.PreviewButton.Text = "◨"
        Me.PreviewButton.ToolTipText = "プレビューペイン（Alt+P）"
        '
        'PreviewPositionButton
        '
        Me.PreviewPositionButton.AccessibleName = "プレビューの位置"
        Me.PreviewPositionButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.None
        Me.PreviewPositionButton.DropDownItems.AddRange(New System.Windows.Forms.ToolStripItem() {Me.PreviewRightItem, Me.PreviewBottomItem})
        Me.PreviewPositionButton.Name = "PreviewPositionButton"
        Me.PreviewPositionButton.Size = New System.Drawing.Size(13, 25)
        Me.PreviewPositionButton.ToolTipText = "プレビューの位置"
        '
        'PreviewRightItem
        '
        Me.PreviewRightItem.Name = "PreviewRightItem"
        Me.PreviewRightItem.Size = New System.Drawing.Size(180, 22)
        Me.PreviewRightItem.Text = "右に表示"
        '
        'PreviewBottomItem
        '
        Me.PreviewBottomItem.Name = "PreviewBottomItem"
        Me.PreviewBottomItem.Size = New System.Drawing.Size(180, 22)
        Me.PreviewBottomItem.Text = "下に表示"
        '
        'SettingsButton
        '
        Me.SettingsButton.AccessibleName = "設定"
        Me.SettingsButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.SettingsButton.Name = "SettingsButton"
        Me.SettingsButton.Size = New System.Drawing.Size(23, 25)
        Me.SettingsButton.Text = "⚙"
        Me.SettingsButton.ToolTipText = "設定（Ctrl+,）"
        '
        'NavigationToolStrip
        '
        Me.NavigationToolStrip.Dock = System.Windows.Forms.DockStyle.Left
        Me.NavigationToolStrip.GripStyle = System.Windows.Forms.ToolStripGripStyle.Hidden
        Me.NavigationToolStrip.LayoutStyle = System.Windows.Forms.ToolStripLayoutStyle.HorizontalStackWithOverflow
        Me.NavigationToolStrip.Items.AddRange(New System.Windows.Forms.ToolStripItem() {Me.BackButton, Me.ForwardButton, Me.UpButton})
        Me.NavigationToolStrip.Location = New System.Drawing.Point(2, 2)
        Me.NavigationToolStrip.Name = "NavigationToolStrip"
        Me.NavigationToolStrip.Size = New System.Drawing.Size(84, 28)
        Me.NavigationToolStrip.TabIndex = 0
        '
        'BackButton
        '
        Me.BackButton.AccessibleName = "戻る"
        Me.BackButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.BackButton.Name = "BackButton"
        Me.BackButton.Size = New System.Drawing.Size(23, 25)
        Me.BackButton.Text = "←"
        Me.BackButton.ToolTipText = "戻る（Alt+←）"
        '
        'ForwardButton
        '
        Me.ForwardButton.AccessibleName = "進む"
        Me.ForwardButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.ForwardButton.Name = "ForwardButton"
        Me.ForwardButton.Size = New System.Drawing.Size(23, 25)
        Me.ForwardButton.Text = "→"
        Me.ForwardButton.ToolTipText = "進む（Alt+→）"
        '
        'UpButton
        '
        Me.UpButton.AccessibleName = "上へ"
        Me.UpButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.UpButton.Name = "UpButton"
        Me.UpButton.Size = New System.Drawing.Size(23, 25)
        Me.UpButton.Text = "↑"
        Me.UpButton.ToolTipText = "上へ（Alt+↑）"
        '
        'SearchBarPanel
        '
        Me.SearchBarPanel.Controls.Add(Me.SearchBoxFrame)
        Me.SearchBarPanel.Controls.Add(Me.SearchOptionsToolStrip)
        Me.SearchBarPanel.Controls.Add(Me.SearchModeToolStrip)
        Me.SearchBarPanel.Dock = System.Windows.Forms.DockStyle.Top
        Me.SearchBarPanel.Location = New System.Drawing.Point(0, 32)
        Me.SearchBarPanel.Name = "SearchBarPanel"
        Me.SearchBarPanel.Padding = New System.Windows.Forms.Padding(2)
        Me.SearchBarPanel.Size = New System.Drawing.Size(1184, 32)
        Me.SearchBarPanel.TabIndex = 1
        '
        'SearchBoxFrame
        '
        Me.SearchBoxFrame.BackColor = System.Drawing.SystemColors.Window
        Me.SearchBoxFrame.Controls.Add(Me.SearchBox)
        Me.SearchBoxFrame.Cursor = System.Windows.Forms.Cursors.IBeam
        Me.SearchBoxFrame.Dock = System.Windows.Forms.DockStyle.Fill
        Me.SearchBoxFrame.Location = New System.Drawing.Point(303, 2)
        Me.SearchBoxFrame.Name = "SearchBoxFrame"
        Me.SearchBoxFrame.Padding = New System.Windows.Forms.Padding(6, 6, 6, 0)
        Me.SearchBoxFrame.Size = New System.Drawing.Size(665, 28)
        Me.SearchBoxFrame.TabIndex = 1
        '
        'SearchBox
        '
        Me.SearchBox.BorderStyle = System.Windows.Forms.BorderStyle.None
        Me.SearchBox.Dock = System.Windows.Forms.DockStyle.Fill
        Me.SearchBox.Location = New System.Drawing.Point(6, 6)
        Me.SearchBox.Name = "SearchBox"
        Me.SearchBox.Size = New System.Drawing.Size(653, 16)
        Me.SearchBox.TabIndex = 0
        '
        'SearchOptionsToolStrip
        '
        Me.SearchOptionsToolStrip.Dock = System.Windows.Forms.DockStyle.Right
        Me.SearchOptionsToolStrip.GripStyle = System.Windows.Forms.ToolStripGripStyle.Hidden
        Me.SearchOptionsToolStrip.LayoutStyle = System.Windows.Forms.ToolStripLayoutStyle.HorizontalStackWithOverflow
        Me.SearchOptionsToolStrip.Items.AddRange(New System.Windows.Forms.ToolStripItem() {Me.ScopeComboBox, Me.RegexButton, Me.FullPathButton})
        Me.SearchOptionsToolStrip.Location = New System.Drawing.Point(968, 2)
        Me.SearchOptionsToolStrip.Name = "SearchOptionsToolStrip"
        Me.SearchOptionsToolStrip.Size = New System.Drawing.Size(214, 28)
        Me.SearchOptionsToolStrip.TabIndex = 2
        '
        'ScopeComboBox
        '
        Me.ScopeComboBox.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList
        Me.ScopeComboBox.Items.AddRange(New Object() {"全体", "このフォルダ以下", "このフォルダ直下"})
        Me.ScopeComboBox.Name = "ScopeComboBox"
        Me.ScopeComboBox.Size = New System.Drawing.Size(121, 28)
        Me.ScopeComboBox.ToolTipText = "検索の範囲"
        '
        'RegexButton
        '
        Me.RegexButton.CheckOnClick = True
        Me.RegexButton.AccessibleName = "正規表現"
        Me.RegexButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.RegexButton.Name = "RegexButton"
        Me.RegexButton.Size = New System.Drawing.Size(23, 25)
        Me.RegexButton.Text = ".*"
        Me.RegexButton.ToolTipText = "正規表現（ext: 以外の語を正規表現として照合する）"
        '
        'FullPathButton
        '
        Me.FullPathButton.CheckOnClick = True
        Me.FullPathButton.AccessibleName = "フルパスで照合"
        Me.FullPathButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.FullPathButton.Name = "FullPathButton"
        Me.FullPathButton.Size = New System.Drawing.Size(36, 25)
        Me.FullPathButton.Text = "パス"
        Me.FullPathButton.ToolTipText = "フルパスで照合する（すべての語をフルパスに当てる）"
        '
        'SearchModeToolStrip
        '
        Me.SearchModeToolStrip.Dock = System.Windows.Forms.DockStyle.Left
        Me.SearchModeToolStrip.GripStyle = System.Windows.Forms.ToolStripGripStyle.Hidden
        Me.SearchModeToolStrip.LayoutStyle = System.Windows.Forms.ToolStripLayoutStyle.HorizontalStackWithOverflow
        Me.SearchModeToolStrip.Items.AddRange(New System.Windows.Forms.ToolStripItem() {Me.SidebarButton, Me.SidebarButtonSeparator, Me.AllModeButton, Me.FolderModeButton, Me.FileModeButton, Me.MarkdownModeButton, Me.ContentModeButton})
        Me.SearchModeToolStrip.Location = New System.Drawing.Point(2, 2)
        Me.SearchModeToolStrip.Name = "SearchModeToolStrip"
        Me.SearchModeToolStrip.Size = New System.Drawing.Size(301, 28)
        Me.SearchModeToolStrip.TabIndex = 0
        '
        'SidebarButton
        '
        Me.SidebarButton.AccessibleName = "サイドバー"
        Me.SidebarButton.Checked = True
        Me.SidebarButton.CheckState = System.Windows.Forms.CheckState.Checked
        Me.SidebarButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.SidebarButton.Name = "SidebarButton"
        Me.SidebarButton.Size = New System.Drawing.Size(23, 25)
        Me.SidebarButton.Text = "◧"
        Me.SidebarButton.ToolTipText = "サイドバー（Ctrl+B）"
        '
        'SidebarButtonSeparator
        '
        Me.SidebarButtonSeparator.Name = "SidebarButtonSeparator"
        Me.SidebarButtonSeparator.Size = New System.Drawing.Size(6, 28)
        '
        'AllModeButton
        '
        Me.AllModeButton.Checked = True
        Me.AllModeButton.CheckState = System.Windows.Forms.CheckState.Checked
        Me.AllModeButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.AllModeButton.Name = "AllModeButton"
        Me.AllModeButton.Size = New System.Drawing.Size(48, 25)
        Me.AllModeButton.Text = "すべて"
        Me.AllModeButton.ToolTipText = "フォルダとファイルを探す"
        '
        'FolderModeButton
        '
        Me.FolderModeButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.FolderModeButton.Name = "FolderModeButton"
        Me.FolderModeButton.Size = New System.Drawing.Size(48, 25)
        Me.FolderModeButton.Text = "フォルダ"
        Me.FolderModeButton.ToolTipText = "フォルダだけを探す"
        '
        'FileModeButton
        '
        Me.FileModeButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.FileModeButton.Name = "FileModeButton"
        Me.FileModeButton.Size = New System.Drawing.Size(48, 25)
        Me.FileModeButton.Text = "ファイル"
        Me.FileModeButton.ToolTipText = "ファイルだけを探す"
        '
        'MarkdownModeButton
        '
        Me.MarkdownModeButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.MarkdownModeButton.Name = "MarkdownModeButton"
        Me.MarkdownModeButton.Size = New System.Drawing.Size(62, 25)
        Me.MarkdownModeButton.Text = "Markdown"
        Me.MarkdownModeButton.ToolTipText = "Markdown のファイルだけを探す"
        '
        'ContentModeButton
        '
        Me.ContentModeButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.ContentModeButton.Name = "ContentModeButton"
        Me.ContentModeButton.Size = New System.Drawing.Size(36, 25)
        Me.ContentModeButton.Text = "本文"
        Me.ContentModeButton.ToolTipText = "Markdown の本文を探す"
        '
        'MainSplit
        '
        Me.MainSplit.Dock = System.Windows.Forms.DockStyle.Fill
        Me.MainSplit.FixedPanel = System.Windows.Forms.FixedPanel.Panel1
        Me.MainSplit.Location = New System.Drawing.Point(0, 64)
        Me.MainSplit.Name = "MainSplit"
        '
        'MainSplit.Panel1
        '
        Me.MainSplit.Panel1.Controls.Add(Me.SidebarTree)
        '
        'MainSplit.Panel2
        '
        Me.MainSplit.Panel2.Controls.Add(Me.ContentSplit)
        Me.MainSplit.Size = New System.Drawing.Size(1184, 653)
        Me.MainSplit.SplitterDistance = 220
        Me.MainSplit.TabIndex = 2
        Me.MainSplit.TabStop = False
        '
        'SidebarTree
        '
        Me.SidebarTree.AllowDrop = True
        Me.SidebarTree.BorderStyle = System.Windows.Forms.BorderStyle.None
        Me.SidebarTree.ContextMenuStrip = Me.SidebarMenu
        Me.SidebarTree.Dock = System.Windows.Forms.DockStyle.Fill
        Me.SidebarTree.HideSelection = False
        Me.SidebarTree.ImageIndex = 0
        Me.SidebarTree.ImageList = Me.SidebarImageList
        Me.SidebarTree.Location = New System.Drawing.Point(0, 0)
        Me.SidebarTree.Name = "SidebarTree"
        Me.SidebarTree.SelectedImageIndex = 0
        Me.SidebarTree.ShowLines = False
        Me.SidebarTree.ShowNodeToolTips = True
        Me.SidebarTree.Size = New System.Drawing.Size(220, 653)
        Me.SidebarTree.TabIndex = 0
        '
        'ContentSplit
        '
        Me.ContentSplit.Dock = System.Windows.Forms.DockStyle.Fill
        Me.ContentSplit.FixedPanel = System.Windows.Forms.FixedPanel.Panel2
        Me.ContentSplit.Location = New System.Drawing.Point(0, 0)
        Me.ContentSplit.Name = "ContentSplit"
        '
        'ContentSplit.Panel1
        '
        Me.ContentSplit.Panel1.Controls.Add(Me.ItemList1)
        '
        'ContentSplit.Panel2
        '
        Me.ContentSplit.Panel2.Controls.Add(Me.PreviewPanel)
        Me.ContentSplit.Size = New System.Drawing.Size(960, 653)
        Me.ContentSplit.SplitterDistance = 600
        Me.ContentSplit.TabIndex = 0
        Me.ContentSplit.TabStop = False
        '
        'ItemList1
        '
        Me.ItemList1.AllowDrop = True
        Me.ItemList1.BorderStyle = System.Windows.Forms.BorderStyle.None
        Me.ItemList1.Columns.AddRange(New System.Windows.Forms.ColumnHeader() {Me.NameColumn, Me.ModifiedColumn, Me.TypeColumn, Me.SizeColumn, Me.LocationColumn, Me.SnippetColumn})
        Me.ItemList1.Dock = System.Windows.Forms.DockStyle.Fill
        Me.ItemList1.FullRowSelect = True
        Me.ItemList1.HideSelection = False
        Me.ItemList1.Location = New System.Drawing.Point(0, 0)
        Me.ItemList1.Name = "ItemList1"
        Me.ItemList1.OwnerDraw = True
        Me.ItemList1.Size = New System.Drawing.Size(600, 653)
        Me.ItemList1.SmallImageList = Me.ListIconImageList
        Me.ItemList1.TabIndex = 0
        Me.ItemList1.UseCompatibleStateImageBehavior = False
        Me.ItemList1.View = System.Windows.Forms.View.Details
        Me.ItemList1.VirtualMode = True
        '
        'NameColumn
        '
        Me.NameColumn.Text = "名前"
        Me.NameColumn.Width = 220
        '
        'ModifiedColumn
        '
        Me.ModifiedColumn.Text = "更新日時"
        Me.ModifiedColumn.Width = 160
        '
        'TypeColumn
        '
        Me.TypeColumn.Text = "種類"
        Me.TypeColumn.Width = 120
        '
        'SizeColumn
        '
        Me.SizeColumn.Text = "サイズ"
        Me.SizeColumn.TextAlign = System.Windows.Forms.HorizontalAlignment.Right
        Me.SizeColumn.Width = 80
        '
        'LocationColumn
        '
        Me.LocationColumn.Text = "場所"
        Me.LocationColumn.Width = 260
        '
        'SnippetColumn
        '
        Me.SnippetColumn.Text = "抜粋"
        Me.SnippetColumn.Width = 360
        '
        'PreviewPanel
        '
        Me.PreviewPanel.BackColor = System.Drawing.SystemColors.Window
        Me.PreviewPanel.Controls.Add(Me.PreviewHandlerPanel)
        Me.PreviewPanel.Controls.Add(Me.PreviewView)
        Me.PreviewPanel.Controls.Add(Me.PreviewGuidePanel)
        Me.PreviewPanel.Dock = System.Windows.Forms.DockStyle.Fill
        Me.PreviewPanel.Location = New System.Drawing.Point(0, 0)
        Me.PreviewPanel.Name = "PreviewPanel"
        Me.PreviewPanel.Size = New System.Drawing.Size(356, 653)
        Me.PreviewPanel.TabIndex = 0
        '
        'PreviewHandlerPanel
        '
        Me.PreviewHandlerPanel.AccessibleName = "プレビュー（Office 等）"
        Me.PreviewHandlerPanel.Dock = System.Windows.Forms.DockStyle.Fill
        Me.PreviewHandlerPanel.Location = New System.Drawing.Point(0, 0)
        Me.PreviewHandlerPanel.Name = "PreviewHandlerPanel"
        Me.PreviewHandlerPanel.Size = New System.Drawing.Size(356, 653)
        Me.PreviewHandlerPanel.TabIndex = 2
        Me.PreviewHandlerPanel.Visible = False
        '
        'PreviewView
        '
        Me.PreviewView.AccessibleName = "プレビュー"
        Me.PreviewView.AllowExternalDrop = False
        Me.PreviewView.CreationProperties = Nothing
        Me.PreviewView.DefaultBackgroundColor = System.Drawing.Color.White
        Me.PreviewView.Dock = System.Windows.Forms.DockStyle.Fill
        Me.PreviewView.Location = New System.Drawing.Point(0, 0)
        Me.PreviewView.Name = "PreviewView"
        Me.PreviewView.Size = New System.Drawing.Size(356, 653)
        Me.PreviewView.TabIndex = 0
        Me.PreviewView.ZoomFactor = 1.0R
        '
        'PreviewGuidePanel
        '
        Me.PreviewGuidePanel.Controls.Add(Me.PreviewStoppedLabel)
        Me.PreviewGuidePanel.Controls.Add(Me.PreviewFailedLabel)
        Me.PreviewGuidePanel.Controls.Add(Me.PreviewRuntimeLink)
        Me.PreviewGuidePanel.Controls.Add(Me.PreviewRuntimeLabel)
        Me.PreviewGuidePanel.Dock = System.Windows.Forms.DockStyle.Fill
        Me.PreviewGuidePanel.Location = New System.Drawing.Point(0, 0)
        Me.PreviewGuidePanel.Name = "PreviewGuidePanel"
        Me.PreviewGuidePanel.Padding = New System.Windows.Forms.Padding(12)
        Me.PreviewGuidePanel.Size = New System.Drawing.Size(356, 653)
        Me.PreviewGuidePanel.TabIndex = 1
        Me.PreviewGuidePanel.Visible = False
        '
        'PreviewRuntimeLabel
        '
        Me.PreviewRuntimeLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.PreviewRuntimeLabel.Location = New System.Drawing.Point(12, 12)
        Me.PreviewRuntimeLabel.Name = "PreviewRuntimeLabel"
        Me.PreviewRuntimeLabel.Size = New System.Drawing.Size(332, 96)
        Me.PreviewRuntimeLabel.TabIndex = 0
        Me.PreviewRuntimeLabel.Text = "プレビューを表示するには、Microsoft Edge WebView2 ランタイムが必要です。" & Global.Microsoft.VisualBasic.ChrW(13) & Global.Microsoft.VisualBasic.ChrW(10) & "ランタイムを入れてから、MarkdownExplorer を起動し直してください（フォルダの閲覧・検索・クイックアクセスは、このまま使えます）。"
        '
        'PreviewRuntimeLink
        '
        Me.PreviewRuntimeLink.AutoSize = True
        Me.PreviewRuntimeLink.Dock = System.Windows.Forms.DockStyle.Top
        Me.PreviewRuntimeLink.Location = New System.Drawing.Point(12, 108)
        Me.PreviewRuntimeLink.Name = "PreviewRuntimeLink"
        Me.PreviewRuntimeLink.Size = New System.Drawing.Size(240, 15)
        Me.PreviewRuntimeLink.TabIndex = 1
        Me.PreviewRuntimeLink.TabStop = True
        Me.PreviewRuntimeLink.Text = "WebView2 ランタイムの入手方法（ブラウザで開く）"
        '
        'PreviewFailedLabel
        '
        Me.PreviewFailedLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.PreviewFailedLabel.Location = New System.Drawing.Point(12, 123)
        Me.PreviewFailedLabel.Name = "PreviewFailedLabel"
        Me.PreviewFailedLabel.Size = New System.Drawing.Size(332, 96)
        Me.PreviewFailedLabel.TabIndex = 2
        Me.PreviewFailedLabel.Text = "プレビューを用意できませんでした（ログを確認してください）。フォルダの閲覧・検索・クイックアクセスは、このまま使えます。"
        Me.PreviewFailedLabel.Visible = False
        '
        'PreviewStoppedLabel
        '
        Me.PreviewStoppedLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.PreviewStoppedLabel.Location = New System.Drawing.Point(12, 219)
        Me.PreviewStoppedLabel.Name = "PreviewStoppedLabel"
        Me.PreviewStoppedLabel.Size = New System.Drawing.Size(332, 96)
        Me.PreviewStoppedLabel.TabIndex = 3
        Me.PreviewStoppedLabel.Text = "プレビューが止まりました。新しいウィンドウ（Ctrl+N）で開き直すと、また使えます（フォルダの閲覧・検索・クイックアクセスは、このウィンドウでもこのまま使えます）。"
        Me.PreviewStoppedLabel.Visible = False
        '
        'StatusBar
        '
        Me.StatusBar.Items.AddRange(New System.Windows.Forms.ToolStripItem() {Me.ItemCountLabel, Me.SelectionLabel, Me.PreviewZoomLabel, Me.MessageLabel, Me.IndexStatusLabel, Me.WatchStatusLabel, Me.FolderWatchLabel, Me.ScanStatusLabel, Me.FullTextStatusLabel})
        Me.StatusBar.Location = New System.Drawing.Point(0, 717)
        Me.StatusBar.Name = "StatusBar"
        Me.StatusBar.Size = New System.Drawing.Size(1184, 24)
        Me.StatusBar.TabIndex = 3
        '
        'ItemCountLabel
        '
        Me.ItemCountLabel.Name = "ItemCountLabel"
        Me.ItemCountLabel.Size = New System.Drawing.Size(0, 19)
        '
        'SelectionLabel
        '
        Me.SelectionLabel.Name = "SelectionLabel"
        Me.SelectionLabel.Size = New System.Drawing.Size(0, 19)
        '
        'PreviewZoomLabel
        '
        Me.PreviewZoomLabel.Name = "PreviewZoomLabel"
        Me.PreviewZoomLabel.Size = New System.Drawing.Size(0, 19)
        Me.PreviewZoomLabel.ToolTipText = "プレビューの表示の倍率（プレビューで Ctrl+0 を押すと 100% に戻す）"
        Me.PreviewZoomLabel.Visible = False
        '
        'MessageLabel
        '
        Me.MessageLabel.Name = "MessageLabel"
        Me.MessageLabel.Size = New System.Drawing.Size(1169, 19)
        Me.MessageLabel.Spring = True
        Me.MessageLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'IndexStatusLabel
        '
        Me.IndexStatusLabel.Name = "IndexStatusLabel"
        Me.IndexStatusLabel.Size = New System.Drawing.Size(0, 19)
        '
        'WatchStatusLabel
        '
        Me.WatchStatusLabel.Name = "WatchStatusLabel"
        Me.WatchStatusLabel.Size = New System.Drawing.Size(0, 19)
        '
        'FolderWatchLabel
        '
        Me.FolderWatchLabel.Name = "FolderWatchLabel"
        Me.FolderWatchLabel.Size = New System.Drawing.Size(0, 19)
        '
        'ScanStatusLabel
        '
        Me.ScanStatusLabel.Name = "ScanStatusLabel"
        Me.ScanStatusLabel.Size = New System.Drawing.Size(0, 19)
        '
        'FullTextStatusLabel
        '
        Me.FullTextStatusLabel.Name = "FullTextStatusLabel"
        Me.FullTextStatusLabel.Size = New System.Drawing.Size(0, 19)
        '
        'WatchRefreshTimer
        '
        Me.WatchRefreshTimer.Interval = 500
        '
        'SidebarRefreshTimer
        '
        Me.SidebarRefreshTimer.Interval = 300
        '
        'SearchDelayTimer
        '
        Me.SearchDelayTimer.Interval = 30
        '
        'SnippetTimer
        '
        Me.SnippetTimer.Interval = 30
        '
        'AddressCompletionList
        '
        Me.AddressCompletionList.AccessibleName = "アドレスの候補"
        Me.AddressCompletionList.FormattingEnabled = True
        Me.AddressCompletionList.IntegralHeight = False
        Me.AddressCompletionList.ItemHeight = 15
        Me.AddressCompletionList.Location = New System.Drawing.Point(8, 36)
        Me.AddressCompletionList.Name = "AddressCompletionList"
        Me.AddressCompletionList.Size = New System.Drawing.Size(600, 184)
        Me.AddressCompletionList.TabIndex = 4
        Me.AddressCompletionList.TabStop = False
        Me.AddressCompletionList.Visible = False
        '
        'AddressCompletionTimer
        '
        Me.AddressCompletionTimer.Interval = 120
        '
        'PreviewReloadTimer
        '
        Me.PreviewReloadTimer.Interval = 200
        '
        'ClickRenameTimer
        '
        Me.ClickRenameTimer.Interval = 500
        '
        'SidebarImageList
        '
        Me.SidebarImageList.ColorDepth = System.Windows.Forms.ColorDepth.Depth32Bit
        Me.SidebarImageList.ImageSize = New System.Drawing.Size(16, 16)
        Me.SidebarImageList.TransparentColor = System.Drawing.Color.Transparent
        '
        'ListIconImageList
        '
        Me.ListIconImageList.ColorDepth = System.Windows.Forms.ColorDepth.Depth32Bit
        Me.ListIconImageList.ImageSize = New System.Drawing.Size(1, 16)
        Me.ListIconImageList.TransparentColor = System.Drawing.Color.Transparent
        '
        'SidebarMenu
        '
        Me.SidebarMenu.Items.AddRange(New System.Windows.Forms.ToolStripItem() {Me.PasteSidebarMenuItem, Me.PasteSidebarMenuSeparator, Me.PinCurrentFolderMenuItem, Me.NewGroupMenuItem, Me.RenameGroupMenuItem, Me.AliasMenuItem, Me.MoveToGroupMenuItem, Me.RelinkMenuItem, Me.DeleteGroupMenuItem, Me.UnpinMenuItem, Me.PinTransferMenuSeparator, Me.ExportPinsMenuItem, Me.ImportPinsMenuItem, Me.FrequentAllMenuItem, Me.FrequentFoldersMenuItem, Me.FrequentFilesMenuItem, Me.FrequentMenuSeparator, Me.RecentAllMenuItem, Me.RecentFoldersMenuItem, Me.RecentFilesMenuItem, Me.RecentMenuSeparator, Me.PinEntryMenuItem, Me.HideFrequentMenuItem, Me.RemoveRecentMenuItem, Me.ClearRecentMenuItem})
        Me.SidebarMenu.Name = "SidebarMenu"
        Me.SidebarMenu.Size = New System.Drawing.Size(325, 330)
        '
        'PasteSidebarMenuItem
        '
        Me.PasteSidebarMenuItem.Name = "PasteSidebarMenuItem"
        Me.PasteSidebarMenuItem.ShortcutKeyDisplayString = "Ctrl+V"
        Me.PasteSidebarMenuItem.Size = New System.Drawing.Size(324, 22)
        Me.PasteSidebarMenuItem.Text = "貼り付け"
        '
        'PasteSidebarMenuSeparator
        '
        Me.PasteSidebarMenuSeparator.Name = "PasteSidebarMenuSeparator"
        Me.PasteSidebarMenuSeparator.Size = New System.Drawing.Size(321, 6)
        '
        'PinCurrentFolderMenuItem
        '
        Me.PinCurrentFolderMenuItem.Name = "PinCurrentFolderMenuItem"
        Me.PinCurrentFolderMenuItem.Size = New System.Drawing.Size(324, 22)
        Me.PinCurrentFolderMenuItem.Text = "現在のフォルダをクイックアクセスにピン留めする"
        '
        'NewGroupMenuItem
        '
        Me.NewGroupMenuItem.Name = "NewGroupMenuItem"
        Me.NewGroupMenuItem.Size = New System.Drawing.Size(200, 22)
        Me.NewGroupMenuItem.Text = "新しいグループ"
        '
        'RenameGroupMenuItem
        '
        Me.RenameGroupMenuItem.Name = "RenameGroupMenuItem"
        Me.RenameGroupMenuItem.ShortcutKeyDisplayString = "F2"
        Me.RenameGroupMenuItem.Size = New System.Drawing.Size(200, 22)
        Me.RenameGroupMenuItem.Text = "名前を変える"
        '
        'AliasMenuItem
        '
        Me.AliasMenuItem.Name = "AliasMenuItem"
        Me.AliasMenuItem.ShortcutKeyDisplayString = "F2"
        Me.AliasMenuItem.Size = New System.Drawing.Size(200, 22)
        Me.AliasMenuItem.Text = "別名を付ける"
        '
        'RelinkMenuItem
        '
        Me.RelinkMenuItem.Name = "RelinkMenuItem"
        Me.RelinkMenuItem.Size = New System.Drawing.Size(200, 22)
        Me.RelinkMenuItem.Text = "付け替える..."
        '
        'DeleteGroupMenuItem
        '
        Me.DeleteGroupMenuItem.Name = "DeleteGroupMenuItem"
        Me.DeleteGroupMenuItem.ShortcutKeyDisplayString = "Delete"
        Me.DeleteGroupMenuItem.Size = New System.Drawing.Size(200, 22)
        Me.DeleteGroupMenuItem.Text = "グループを消す"
        '
        'UnpinMenuItem
        '
        Me.UnpinMenuItem.Name = "UnpinMenuItem"
        Me.UnpinMenuItem.ShortcutKeyDisplayString = "Delete"
        Me.UnpinMenuItem.Size = New System.Drawing.Size(200, 22)
        Me.UnpinMenuItem.Text = "クイックアクセスからピン留めを外す"
        '
        'FrequentAllMenuItem
        '
        Me.FrequentAllMenuItem.Name = "FrequentAllMenuItem"
        Me.FrequentAllMenuItem.Size = New System.Drawing.Size(200, 22)
        Me.FrequentAllMenuItem.Text = "すべて表示"
        '
        'FrequentFoldersMenuItem
        '
        Me.FrequentFoldersMenuItem.Name = "FrequentFoldersMenuItem"
        Me.FrequentFoldersMenuItem.Size = New System.Drawing.Size(200, 22)
        Me.FrequentFoldersMenuItem.Text = "フォルダだけ表示"
        '
        'FrequentFilesMenuItem
        '
        Me.FrequentFilesMenuItem.Name = "FrequentFilesMenuItem"
        Me.FrequentFilesMenuItem.Size = New System.Drawing.Size(200, 22)
        Me.FrequentFilesMenuItem.Text = "ファイルだけ表示"
        '
        'FrequentMenuSeparator
        '
        Me.FrequentMenuSeparator.Name = "FrequentMenuSeparator"
        Me.FrequentMenuSeparator.Size = New System.Drawing.Size(197, 6)
        '
        'RecentAllMenuItem
        '
        Me.RecentAllMenuItem.Name = "RecentAllMenuItem"
        Me.RecentAllMenuItem.Size = New System.Drawing.Size(200, 22)
        Me.RecentAllMenuItem.Text = "すべて表示"
        '
        'RecentFoldersMenuItem
        '
        Me.RecentFoldersMenuItem.Name = "RecentFoldersMenuItem"
        Me.RecentFoldersMenuItem.Size = New System.Drawing.Size(200, 22)
        Me.RecentFoldersMenuItem.Text = "フォルダだけ表示"
        '
        'RecentFilesMenuItem
        '
        Me.RecentFilesMenuItem.Name = "RecentFilesMenuItem"
        Me.RecentFilesMenuItem.Size = New System.Drawing.Size(200, 22)
        Me.RecentFilesMenuItem.Text = "ファイルだけ表示"
        '
        'RecentMenuSeparator
        '
        Me.RecentMenuSeparator.Name = "RecentMenuSeparator"
        Me.RecentMenuSeparator.Size = New System.Drawing.Size(197, 6)
        '
        'HideFrequentMenuItem
        '
        Me.HideFrequentMenuItem.Name = "HideFrequentMenuItem"
        Me.HideFrequentMenuItem.ShortcutKeyDisplayString = "Delete"
        Me.HideFrequentMenuItem.Size = New System.Drawing.Size(200, 22)
        Me.HideFrequentMenuItem.Text = "よく使うから外す"
        '
        'RemoveRecentMenuItem
        '
        Me.RemoveRecentMenuItem.Name = "RemoveRecentMenuItem"
        Me.RemoveRecentMenuItem.ShortcutKeyDisplayString = "Delete"
        Me.RemoveRecentMenuItem.Size = New System.Drawing.Size(220, 22)
        Me.RemoveRecentMenuItem.Text = "履歴から削除"
        '
        'ClearRecentMenuItem
        '
        Me.ClearRecentMenuItem.Name = "ClearRecentMenuItem"
        Me.ClearRecentMenuItem.Size = New System.Drawing.Size(220, 22)
        Me.ClearRecentMenuItem.Text = "最近使った履歴を消去..."
        '
        'MoveToGroupMenuItem
        '
        Me.MoveToGroupMenuItem.Name = "MoveToGroupMenuItem"
        Me.MoveToGroupMenuItem.Size = New System.Drawing.Size(220, 22)
        Me.MoveToGroupMenuItem.Text = "グループへ移動"
        '
        'PinEntryMenuItem
        '
        Me.PinEntryMenuItem.Name = "PinEntryMenuItem"
        Me.PinEntryMenuItem.ShortcutKeyDisplayString = "Ctrl+Shift+P"
        Me.PinEntryMenuItem.Size = New System.Drawing.Size(220, 22)
        Me.PinEntryMenuItem.Text = "クイックアクセスにピン留めする"
        '
        'PinTransferMenuSeparator
        '
        Me.PinTransferMenuSeparator.Name = "PinTransferMenuSeparator"
        Me.PinTransferMenuSeparator.Size = New System.Drawing.Size(217, 6)
        '
        'ExportPinsMenuItem
        '
        Me.ExportPinsMenuItem.Name = "ExportPinsMenuItem"
        Me.ExportPinsMenuItem.Size = New System.Drawing.Size(220, 22)
        Me.ExportPinsMenuItem.Text = "ピンをエクスポート..."
        '
        'ImportPinsMenuItem
        '
        Me.ImportPinsMenuItem.Name = "ImportPinsMenuItem"
        Me.ImportPinsMenuItem.Size = New System.Drawing.Size(220, 22)
        Me.ImportPinsMenuItem.Text = "ピンをインポート..."
        '
        'TabBar
        '
        Me.TabBar.AccessibleName = "タブ"
        Me.TabBar.ContextMenuStrip = Me.TabMenu
        Me.TabBar.Dock = System.Windows.Forms.DockStyle.Top
        Me.TabBar.Location = New System.Drawing.Point(0, 0)
        Me.TabBar.Name = "TabBar"
        Me.TabBar.Size = New System.Drawing.Size(1184, 32)
        Me.TabBar.TabIndex = 5
        Me.TabBar.TabStop = False
        '
        'TabMenu
        '
        Me.TabMenu.Items.AddRange(New System.Windows.Forms.ToolStripItem() {Me.CloseTabMenuItem, Me.CloseOtherTabsMenuItem, Me.CloseTabsToRightMenuItem, Me.TabMenuSeparator, Me.DuplicateTabMenuItem})
        Me.TabMenu.Name = "TabMenu"
        Me.TabMenu.Size = New System.Drawing.Size(221, 98)
        '
        'CloseTabMenuItem
        '
        Me.CloseTabMenuItem.Name = "CloseTabMenuItem"
        Me.CloseTabMenuItem.ShortcutKeyDisplayString = "Ctrl+W"
        Me.CloseTabMenuItem.Size = New System.Drawing.Size(220, 22)
        Me.CloseTabMenuItem.Text = "タブを閉じる"
        '
        'CloseOtherTabsMenuItem
        '
        Me.CloseOtherTabsMenuItem.Name = "CloseOtherTabsMenuItem"
        Me.CloseOtherTabsMenuItem.Size = New System.Drawing.Size(220, 22)
        Me.CloseOtherTabsMenuItem.Text = "ほかのタブを閉じる"
        '
        'CloseTabsToRightMenuItem
        '
        Me.CloseTabsToRightMenuItem.Name = "CloseTabsToRightMenuItem"
        Me.CloseTabsToRightMenuItem.Size = New System.Drawing.Size(220, 22)
        Me.CloseTabsToRightMenuItem.Text = "右側のタブを閉じる"
        '
        'TabMenuSeparator
        '
        Me.TabMenuSeparator.Name = "TabMenuSeparator"
        Me.TabMenuSeparator.Size = New System.Drawing.Size(217, 6)
        '
        'DuplicateTabMenuItem
        '
        Me.DuplicateTabMenuItem.Name = "DuplicateTabMenuItem"
        Me.DuplicateTabMenuItem.Size = New System.Drawing.Size(220, 22)
        Me.DuplicateTabMenuItem.Text = "タブを複製"
        '
        'ExplorerForm
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.ClientSize = New System.Drawing.Size(1184, 741)
        Me.Controls.Add(Me.AddressCompletionList)
        Me.Controls.Add(Me.MainSplit)
        Me.Controls.Add(Me.SearchBarPanel)
        Me.Controls.Add(Me.ToolbarPanel)
        Me.Controls.Add(Me.TabBar)
        Me.Controls.Add(Me.StatusBar)
        Me.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.KeyPreview = True
        Me.MinimumSize = New System.Drawing.Size(640, 400)
        Me.Name = "ExplorerForm"
        Me.StartPosition = System.Windows.Forms.FormStartPosition.WindowsDefaultLocation
        Me.Text = "MarkdownExplorer"
        Me.ToolbarPanel.ResumeLayout(False)
        Me.ToolbarPanel.PerformLayout()
        Me.AddressBarPanel.ResumeLayout(False)
        Me.AddressBarPanel.PerformLayout()
        Me.BreadcrumbToolStrip.ResumeLayout(False)
        Me.BreadcrumbToolStrip.PerformLayout()
        Me.CommandToolStrip.ResumeLayout(False)
        Me.CommandToolStrip.PerformLayout()
        Me.NavigationToolStrip.ResumeLayout(False)
        Me.NavigationToolStrip.PerformLayout()
        Me.SearchBarPanel.ResumeLayout(False)
        Me.SearchBarPanel.PerformLayout()
        Me.SearchBoxFrame.ResumeLayout(False)
        Me.SearchBoxFrame.PerformLayout()
        Me.SearchOptionsToolStrip.ResumeLayout(False)
        Me.SearchOptionsToolStrip.PerformLayout()
        Me.SearchModeToolStrip.ResumeLayout(False)
        Me.SearchModeToolStrip.PerformLayout()
        Me.MainSplit.Panel1.ResumeLayout(False)
        Me.MainSplit.Panel2.ResumeLayout(False)
        CType(Me.MainSplit, System.ComponentModel.ISupportInitialize).EndInit()
        Me.MainSplit.ResumeLayout(False)
        Me.ContentSplit.Panel1.ResumeLayout(False)
        Me.ContentSplit.Panel2.ResumeLayout(False)
        CType(Me.ContentSplit, System.ComponentModel.ISupportInitialize).EndInit()
        CType(Me.PreviewView, System.ComponentModel.ISupportInitialize).EndInit()
        Me.ContentSplit.ResumeLayout(False)
        Me.StatusBar.ResumeLayout(False)
        Me.StatusBar.PerformLayout()
        Me.SidebarMenu.ResumeLayout(False)
        Me.TabMenu.ResumeLayout(False)
        Me.PreviewPanel.ResumeLayout(False)
        Me.PreviewGuidePanel.ResumeLayout(False)
        Me.PreviewGuidePanel.PerformLayout()
        Me.ResumeLayout(False)
        Me.PerformLayout()

    End Sub

    Friend WithEvents ToolbarPanel As System.Windows.Forms.Panel
    Friend WithEvents TabBar As MarkdownExplorer.TabStripBar
    Friend WithEvents TabMenu As System.Windows.Forms.ContextMenuStrip
    Friend WithEvents CloseTabMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents CloseOtherTabsMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents CloseTabsToRightMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents TabMenuSeparator As System.Windows.Forms.ToolStripSeparator
    Friend WithEvents DuplicateTabMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents AddressBarPanel As System.Windows.Forms.Panel
    Friend WithEvents BreadcrumbToolStrip As System.Windows.Forms.ToolStrip
    Friend WithEvents AddressTextBox As System.Windows.Forms.TextBox
    Friend WithEvents CommandToolStrip As System.Windows.Forms.ToolStrip
    Friend WithEvents RefreshButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents SettingsButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents NavigationToolStrip As System.Windows.Forms.ToolStrip
    Friend WithEvents BackButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents ForwardButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents UpButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents SearchBarPanel As System.Windows.Forms.Panel
    Friend WithEvents SearchBox As System.Windows.Forms.TextBox
    Friend WithEvents SearchOptionsToolStrip As System.Windows.Forms.ToolStrip
    Friend WithEvents ScopeComboBox As System.Windows.Forms.ToolStripComboBox
    Friend WithEvents RegexButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents FullPathButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents SearchModeToolStrip As System.Windows.Forms.ToolStrip
    Friend WithEvents AllModeButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents FolderModeButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents FileModeButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents MarkdownModeButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents ContentModeButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents MainSplit As System.Windows.Forms.SplitContainer
    Friend WithEvents SidebarTree As System.Windows.Forms.TreeView
    Friend WithEvents ContentSplit As System.Windows.Forms.SplitContainer
    Friend WithEvents ItemList1 As System.Windows.Forms.ListView
    Friend WithEvents NameColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents ModifiedColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents TypeColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents SizeColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents LocationColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents SnippetColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents PreviewPanel As System.Windows.Forms.Panel
    Friend WithEvents PreviewHandlerPanel As System.Windows.Forms.Panel
    Friend WithEvents PreviewView As Microsoft.Web.WebView2.WinForms.WebView2
    Friend WithEvents PreviewGuidePanel As System.Windows.Forms.Panel
    Friend WithEvents PreviewRuntimeLabel As System.Windows.Forms.Label
    Friend WithEvents PreviewRuntimeLink As System.Windows.Forms.LinkLabel
    Friend WithEvents PreviewFailedLabel As System.Windows.Forms.Label
    Friend WithEvents PreviewStoppedLabel As System.Windows.Forms.Label
    Friend WithEvents StatusBar As System.Windows.Forms.StatusStrip
    Friend WithEvents ItemCountLabel As System.Windows.Forms.ToolStripStatusLabel
    Friend WithEvents SelectionLabel As System.Windows.Forms.ToolStripStatusLabel
    Friend WithEvents PreviewZoomLabel As System.Windows.Forms.ToolStripStatusLabel
    Friend WithEvents MessageLabel As System.Windows.Forms.ToolStripStatusLabel
    Friend WithEvents IndexStatusLabel As System.Windows.Forms.ToolStripStatusLabel
    Friend WithEvents WatchStatusLabel As System.Windows.Forms.ToolStripStatusLabel
    Friend WithEvents FolderWatchLabel As System.Windows.Forms.ToolStripStatusLabel
    Friend WithEvents ScanStatusLabel As System.Windows.Forms.ToolStripStatusLabel
    Friend WithEvents FullTextStatusLabel As System.Windows.Forms.ToolStripStatusLabel
    Friend WithEvents WatchRefreshTimer As System.Windows.Forms.Timer
    Friend WithEvents SearchDelayTimer As System.Windows.Forms.Timer
    Friend WithEvents SnippetTimer As System.Windows.Forms.Timer
    Friend WithEvents AddressCompletionList As System.Windows.Forms.ListBox
    Friend WithEvents AddressCompletionTimer As System.Windows.Forms.Timer
    Friend WithEvents SidebarImageList As System.Windows.Forms.ImageList
    Friend WithEvents SidebarMenu As System.Windows.Forms.ContextMenuStrip
    Friend WithEvents NewGroupMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents RenameGroupMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents AliasMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents RelinkMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents DeleteGroupMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents UnpinMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents FrequentAllMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents FrequentFoldersMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents FrequentFilesMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents FrequentMenuSeparator As System.Windows.Forms.ToolStripSeparator
    Friend WithEvents RecentAllMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents RecentFoldersMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents RecentFilesMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents RecentMenuSeparator As System.Windows.Forms.ToolStripSeparator
    Friend WithEvents HideFrequentMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents RemoveRecentMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents ClearRecentMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents MoveToGroupMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents PinEntryMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents PinTransferMenuSeparator As System.Windows.Forms.ToolStripSeparator
    Friend WithEvents ExportPinsMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents ImportPinsMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents PreviewReloadTimer As System.Windows.Forms.Timer
    Friend WithEvents PreviewButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents PreviewPositionButton As System.Windows.Forms.ToolStripDropDownButton
    Friend WithEvents PreviewRightItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents PreviewBottomItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents SearchBoxFrame As System.Windows.Forms.Panel
    Friend WithEvents ListIconImageList As System.Windows.Forms.ImageList
    Friend WithEvents SidebarButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents SidebarButtonSeparator As System.Windows.Forms.ToolStripSeparator
    Friend WithEvents PinCurrentFolderMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents ClickRenameTimer As System.Windows.Forms.Timer
    Friend WithEvents PasteSidebarMenuItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents PasteSidebarMenuSeparator As System.Windows.Forms.ToolStripSeparator
    Friend WithEvents SidebarRefreshTimer As System.Windows.Forms.Timer
End Class
