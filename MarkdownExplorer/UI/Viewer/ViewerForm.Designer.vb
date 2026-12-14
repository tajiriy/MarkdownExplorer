<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class ViewerForm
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
        Me.ViewerToolStrip = New System.Windows.Forms.ToolStrip()
        Me.BackButton = New System.Windows.Forms.ToolStripButton()
        Me.ForwardButton = New System.Windows.Forms.ToolStripButton()
        Me.NavigationSeparator = New System.Windows.Forms.ToolStripSeparator()
        Me.PathLabel = New System.Windows.Forms.ToolStripLabel()
        Me.PanelsButton = New System.Windows.Forms.ToolStripDropDownButton()
        Me.FilePanelItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.TocPanelItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.ThemeButton = New System.Windows.Forms.ToolStripDropDownButton()
        Me.ThemeSystemItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.ThemeLightItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.ThemeDarkItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.StyleButton = New System.Windows.Forms.ToolStripDropDownButton()
        Me.StyleReadableItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.StyleGitHubItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.StyleBaseSeparator = New System.Windows.Forms.ToolStripSeparator()
        Me.UserStyleNoneItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.UserStyleCommandSeparator = New System.Windows.Forms.ToolStripSeparator()
        Me.UserStyleEditItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.UserStyleCssItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.UserStyleAddItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.UserStyleFolderItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.LocateButton = New System.Windows.Forms.ToolStripButton()
        Me.PdfButton = New System.Windows.Forms.ToolStripButton()
        Me.EditButton = New System.Windows.Forms.ToolStripButton()
        Me.EditModeButton = New System.Windows.Forms.ToolStripButton()
        Me.SaveButton = New System.Windows.Forms.ToolStripButton()
        Me.MainSplit = New System.Windows.Forms.SplitContainer()
        Me.FileTree = New System.Windows.Forms.TreeView()
        Me.ContentSplit = New System.Windows.Forms.SplitContainer()
        Me.ViewerPanel = New System.Windows.Forms.Panel()
        Me.ViewerView = New Microsoft.Web.WebView2.WinForms.WebView2()
        Me.FindStrip = New System.Windows.Forms.ToolStrip()
        Me.FindBox = New System.Windows.Forms.ToolStripTextBox()
        Me.FindPrevButton = New System.Windows.Forms.ToolStripButton()
        Me.FindNextButton = New System.Windows.Forms.ToolStripButton()
        Me.FindCountLabel = New System.Windows.Forms.ToolStripLabel()
        Me.FindCloseButton = New System.Windows.Forms.ToolStripButton()
        Me.ViewerGuidePanel = New System.Windows.Forms.Panel()
        Me.ViewerStoppedLabel = New System.Windows.Forms.Label()
        Me.ViewerFailedLabel = New System.Windows.Forms.Label()
        Me.ViewerRuntimeLink = New System.Windows.Forms.LinkLabel()
        Me.ViewerRuntimeLabel = New System.Windows.Forms.Label()
        Me.TocTree = New System.Windows.Forms.TreeView()
        Me.StatusBar = New System.Windows.Forms.StatusStrip()
        Me.EditModeLabel = New System.Windows.Forms.ToolStripStatusLabel()
        Me.EncodingLabel = New System.Windows.Forms.ToolStripStatusLabel()
        Me.FileSizeLabel = New System.Windows.Forms.ToolStripStatusLabel()
        Me.ModifiedLabel = New System.Windows.Forms.ToolStripStatusLabel()
        Me.AutoReloadLabel = New System.Windows.Forms.ToolStripStatusLabel()
        Me.ZoomLabel = New System.Windows.Forms.ToolStripStatusLabel()
        Me.MessageLabel = New System.Windows.Forms.ToolStripStatusLabel()
        Me.ReloadTimer = New System.Windows.Forms.Timer(Me.components)
        Me.FindTimer = New System.Windows.Forms.Timer(Me.components)
        Me.EditMenu = New System.Windows.Forms.ContextMenuStrip(Me.components)
        Me.EditUndoItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditRedoItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditMenuSeparator1 = New System.Windows.Forms.ToolStripSeparator()
        Me.EditDiagramItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditSourceItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditDeleteItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditDeleteRowItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditDeleteLineItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditMenuSeparator5 = New System.Windows.Forms.ToolStripSeparator()
        Me.EditLinkItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditUnlinkItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditMenuSeparator3 = New System.Windows.Forms.ToolStripSeparator()
        Me.EditAddParagraphItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditAddParagraphAboveItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditAddParagraphBelowItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditAddParagraphEndItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditAddMarkdownItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditAddMarkdownAboveItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditAddMarkdownBelowItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditAddMarkdownEndItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditAddItemItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditAddItemAboveItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditAddItemBelowItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditAddLineItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditAddLineAboveItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditAddLineBelowItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditAddRowItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditAddRowAboveItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditAddRowBelowItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditMenuSeparator4 = New System.Windows.Forms.ToolStripSeparator()
        Me.EditAlignItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditAlignLeftItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditAlignCenterItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditAlignRightItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditAlignNoneItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditNoWrapItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditNumericItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditMenuSeparator2 = New System.Windows.Forms.ToolStripSeparator()
        Me.EditSaveItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.EditLeaveItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.ViewerToolStrip.SuspendLayout()
        CType(Me.MainSplit, System.ComponentModel.ISupportInitialize).BeginInit()
        Me.MainSplit.Panel1.SuspendLayout()
        Me.MainSplit.Panel2.SuspendLayout()
        Me.MainSplit.SuspendLayout()
        CType(Me.ContentSplit, System.ComponentModel.ISupportInitialize).BeginInit()
        Me.ContentSplit.Panel1.SuspendLayout()
        Me.ContentSplit.Panel2.SuspendLayout()
        Me.ContentSplit.SuspendLayout()
        Me.ViewerPanel.SuspendLayout()
        CType(Me.ViewerView, System.ComponentModel.ISupportInitialize).BeginInit()
        Me.FindStrip.SuspendLayout()
        Me.ViewerGuidePanel.SuspendLayout()
        Me.StatusBar.SuspendLayout()
        Me.EditMenu.SuspendLayout()
        Me.SuspendLayout()
        '
        'ViewerToolStrip
        '
        Me.ViewerToolStrip.AccessibleName = "ビューワのツールバー"
        Me.ViewerToolStrip.GripStyle = System.Windows.Forms.ToolStripGripStyle.Hidden
        Me.ViewerToolStrip.Items.AddRange(New System.Windows.Forms.ToolStripItem() {Me.BackButton, Me.ForwardButton, Me.NavigationSeparator, Me.PathLabel, Me.EditModeButton, Me.SaveButton, Me.EditButton, Me.LocateButton, Me.PdfButton, Me.StyleButton, Me.ThemeButton, Me.PanelsButton})
        Me.ViewerToolStrip.Location = New System.Drawing.Point(0, 0)
        Me.ViewerToolStrip.Name = "ViewerToolStrip"
        Me.ViewerToolStrip.Padding = New System.Windows.Forms.Padding(2, 0, 2, 0)
        Me.ViewerToolStrip.Size = New System.Drawing.Size(1100, 25)
        Me.ViewerToolStrip.TabIndex = 1
        Me.ViewerToolStrip.TabStop = True
        '
        'BackButton
        '
        Me.BackButton.AccessibleName = "戻る"
        Me.BackButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.BackButton.Enabled = False
        Me.BackButton.Name = "BackButton"
        Me.BackButton.Size = New System.Drawing.Size(23, 22)
        Me.BackButton.Text = "←"
        Me.BackButton.ToolTipText = "戻る（Alt+←）"
        '
        'ForwardButton
        '
        Me.ForwardButton.AccessibleName = "進む"
        Me.ForwardButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.ForwardButton.Enabled = False
        Me.ForwardButton.Name = "ForwardButton"
        Me.ForwardButton.Size = New System.Drawing.Size(23, 22)
        Me.ForwardButton.Text = "→"
        Me.ForwardButton.ToolTipText = "進む（Alt+→）"
        '
        'NavigationSeparator
        '
        Me.NavigationSeparator.Name = "NavigationSeparator"
        Me.NavigationSeparator.Size = New System.Drawing.Size(6, 25)
        '
        'PathLabel
        '
        Me.PathLabel.AccessibleName = "ファイルのパス"
        Me.PathLabel.AutoSize = False
        Me.PathLabel.AutoToolTip = False
        Me.PathLabel.Name = "PathLabel"
        Me.PathLabel.Size = New System.Drawing.Size(0, 22)
        Me.PathLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        Me.PathLabel.ToolTipText = "クリックでパスをコピー（Ctrl+Shift+C）"
        '
        'PanelsButton
        '
        Me.PanelsButton.AccessibleName = "パネル"
        Me.PanelsButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.PanelsButton.DropDownItems.AddRange(New System.Windows.Forms.ToolStripItem() {Me.FilePanelItem, Me.TocPanelItem})
        Me.PanelsButton.Name = "PanelsButton"
        Me.PanelsButton.Size = New System.Drawing.Size(51, 22)
        Me.PanelsButton.Text = "パネル"
        Me.PanelsButton.ToolTipText = "パネルの表示を切り替える（ファイル Ctrl+B、目次 Ctrl+Shift+B）"
        '
        'FilePanelItem
        '
        Me.FilePanelItem.Name = "FilePanelItem"
        Me.FilePanelItem.ShortcutKeyDisplayString = "Ctrl+B"
        Me.FilePanelItem.Size = New System.Drawing.Size(220, 22)
        Me.FilePanelItem.Text = "ファイルパネル"
        '
        'TocPanelItem
        '
        Me.TocPanelItem.Name = "TocPanelItem"
        Me.TocPanelItem.ShortcutKeyDisplayString = "Ctrl+Shift+B"
        Me.TocPanelItem.Size = New System.Drawing.Size(220, 22)
        Me.TocPanelItem.Text = "目次パネル"
        '
        'ThemeButton
        '
        Me.ThemeButton.AccessibleName = "配色"
        Me.ThemeButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.ThemeButton.DropDownItems.AddRange(New System.Windows.Forms.ToolStripItem() {Me.ThemeSystemItem, Me.ThemeLightItem, Me.ThemeDarkItem})
        Me.ThemeButton.Name = "ThemeButton"
        Me.ThemeButton.Size = New System.Drawing.Size(44, 22)
        Me.ThemeButton.Text = "配色"
        Me.ThemeButton.ToolTipText = "本文の配色を切り替える（ライト・ダーク・OS の設定に従う。プレビューにも効く）"
        '
        'ThemeSystemItem
        '
        Me.ThemeSystemItem.Name = "ThemeSystemItem"
        Me.ThemeSystemItem.Size = New System.Drawing.Size(180, 22)
        Me.ThemeSystemItem.Text = "OS の設定に従う"
        '
        'ThemeLightItem
        '
        Me.ThemeLightItem.Name = "ThemeLightItem"
        Me.ThemeLightItem.Size = New System.Drawing.Size(180, 22)
        Me.ThemeLightItem.Text = "ライト"
        '
        'ThemeDarkItem
        '
        Me.ThemeDarkItem.Name = "ThemeDarkItem"
        Me.ThemeDarkItem.Size = New System.Drawing.Size(180, 22)
        Me.ThemeDarkItem.Text = "ダーク"
        '
        'StyleButton
        '
        Me.StyleButton.AccessibleName = "スタイル"
        Me.StyleButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.StyleButton.DropDownItems.AddRange(New System.Windows.Forms.ToolStripItem() {Me.StyleReadableItem, Me.StyleGitHubItem, Me.StyleBaseSeparator, Me.UserStyleNoneItem, Me.UserStyleCommandSeparator, Me.UserStyleEditItem, Me.UserStyleCssItem, Me.UserStyleAddItem, Me.UserStyleFolderItem})
        Me.StyleButton.Name = "StyleButton"
        Me.StyleButton.Size = New System.Drawing.Size(56, 22)
        Me.StyleButton.Text = "スタイル"
        Me.StyleButton.ToolTipText = "本文のスタイルと独自スタイルを切り替える（プレビューにも効く）"
        '
        'StyleReadableItem
        '
        Me.StyleReadableItem.Name = "StyleReadableItem"
        Me.StyleReadableItem.Size = New System.Drawing.Size(220, 22)
        Me.StyleReadableItem.Text = "読みやすさ重視"
        '
        'StyleGitHubItem
        '
        Me.StyleGitHubItem.Name = "StyleGitHubItem"
        Me.StyleGitHubItem.Size = New System.Drawing.Size(220, 22)
        Me.StyleGitHubItem.Text = "GitHub"
        '
        'StyleBaseSeparator
        '
        Me.StyleBaseSeparator.Name = "StyleBaseSeparator"
        Me.StyleBaseSeparator.Size = New System.Drawing.Size(217, 6)
        '
        'UserStyleNoneItem
        '
        Me.UserStyleNoneItem.Name = "UserStyleNoneItem"
        Me.UserStyleNoneItem.Size = New System.Drawing.Size(220, 22)
        Me.UserStyleNoneItem.Text = "独自スタイルなし"
        '
        'UserStyleCommandSeparator
        '
        Me.UserStyleCommandSeparator.Name = "UserStyleCommandSeparator"
        Me.UserStyleCommandSeparator.Size = New System.Drawing.Size(217, 6)
        '
        'UserStyleEditItem
        '
        Me.UserStyleEditItem.Name = "UserStyleEditItem"
        Me.UserStyleEditItem.Size = New System.Drawing.Size(220, 22)
        Me.UserStyleEditItem.Text = "独自スタイルを編集..."
        '
        'UserStyleCssItem
        '
        Me.UserStyleCssItem.Name = "UserStyleCssItem"
        Me.UserStyleCssItem.Size = New System.Drawing.Size(220, 22)
        Me.UserStyleCssItem.Text = "CSS をエディタで開く"
        '
        'UserStyleAddItem
        '
        Me.UserStyleAddItem.Name = "UserStyleAddItem"
        Me.UserStyleAddItem.Size = New System.Drawing.Size(220, 22)
        Me.UserStyleAddItem.Text = "独自スタイルを追加..."
        '
        'UserStyleFolderItem
        '
        Me.UserStyleFolderItem.Name = "UserStyleFolderItem"
        Me.UserStyleFolderItem.Size = New System.Drawing.Size(220, 22)
        Me.UserStyleFolderItem.Text = "スタイルのフォルダを開く"
        '
        'LocateButton
        '
        Me.LocateButton.AccessibleName = "場所を開く"
        Me.LocateButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.LocateButton.Name = "LocateButton"
        Me.LocateButton.Size = New System.Drawing.Size(59, 22)
        Me.LocateButton.Text = "場所を開く"
        Me.LocateButton.ToolTipText = "ファイルの場所をエクスプローラウィンドウで開く（Ctrl+Shift+O）"
        '
        'PdfButton
        '
        Me.PdfButton.AccessibleName = "PDF に出力"
        Me.PdfButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.PdfButton.Enabled = False
        Me.PdfButton.Name = "PdfButton"
        Me.PdfButton.Size = New System.Drawing.Size(31, 22)
        Me.PdfButton.Text = "PDF"
        Me.PdfButton.ToolTipText = "PDF に出力（Ctrl+Shift+S）"
        '
        'EditButton
        '
        Me.EditButton.AccessibleName = "外部エディタで開く"
        Me.EditButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.EditButton.Name = "EditButton"
        Me.EditButton.Size = New System.Drawing.Size(47, 22)
        Me.EditButton.Text = "エディタ"
        Me.EditButton.ToolTipText = "外部エディタで開く（Ctrl+Shift+E）"
        '
        'EditModeButton
        '
        Me.EditModeButton.AccessibleName = "編集モード"
        Me.EditModeButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.EditModeButton.Enabled = False
        Me.EditModeButton.Name = "EditModeButton"
        Me.EditModeButton.Size = New System.Drawing.Size(35, 22)
        Me.EditModeButton.Text = "編集"
        Me.EditModeButton.ToolTipText = "編集モードの切り替え（Ctrl+E）。表示のまま文字を直し、右クリックで段落の削除・表の列の寄せなどができる"
        '
        'SaveButton
        '
        Me.SaveButton.AccessibleName = "保存"
        Me.SaveButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.SaveButton.Enabled = False
        Me.SaveButton.Name = "SaveButton"
        Me.SaveButton.Size = New System.Drawing.Size(35, 22)
        Me.SaveButton.Text = "保存"
        Me.SaveButton.ToolTipText = "保存（Ctrl+S）"
        Me.SaveButton.Visible = False
        '
        'MainSplit
        '
        Me.MainSplit.Dock = System.Windows.Forms.DockStyle.Fill
        Me.MainSplit.FixedPanel = System.Windows.Forms.FixedPanel.Panel1
        Me.MainSplit.Location = New System.Drawing.Point(0, 25)
        Me.MainSplit.Name = "MainSplit"
        '
        'MainSplit.Panel1
        '
        Me.MainSplit.Panel1.Controls.Add(Me.FileTree)
        '
        'MainSplit.Panel2
        '
        Me.MainSplit.Panel2.Controls.Add(Me.ContentSplit)
        Me.MainSplit.Size = New System.Drawing.Size(1100, 711)
        Me.MainSplit.SplitterDistance = 220
        Me.MainSplit.TabIndex = 0
        '
        'FileTree
        '
        Me.FileTree.AccessibleName = "ファイル"
        Me.FileTree.BorderStyle = System.Windows.Forms.BorderStyle.None
        Me.FileTree.Dock = System.Windows.Forms.DockStyle.Fill
        Me.FileTree.HideSelection = False
        Me.FileTree.Location = New System.Drawing.Point(0, 0)
        Me.FileTree.Name = "FileTree"
        Me.FileTree.ShowLines = False
        Me.FileTree.ShowNodeToolTips = True
        Me.FileTree.Size = New System.Drawing.Size(220, 711)
        Me.FileTree.TabIndex = 0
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
        Me.ContentSplit.Panel1.Controls.Add(Me.ViewerPanel)
        '
        'ContentSplit.Panel2
        '
        Me.ContentSplit.Panel2.Controls.Add(Me.TocTree)
        Me.ContentSplit.Size = New System.Drawing.Size(876, 711)
        Me.ContentSplit.SplitterDistance = 652
        Me.ContentSplit.TabIndex = 0
        '
        'ViewerPanel
        '
        Me.ViewerPanel.BackColor = System.Drawing.SystemColors.Window
        Me.ViewerPanel.Controls.Add(Me.ViewerView)
        Me.ViewerPanel.Controls.Add(Me.ViewerGuidePanel)
        Me.ViewerPanel.Controls.Add(Me.FindStrip)
        Me.ViewerPanel.Dock = System.Windows.Forms.DockStyle.Fill
        Me.ViewerPanel.Location = New System.Drawing.Point(0, 0)
        Me.ViewerPanel.Name = "ViewerPanel"
        Me.ViewerPanel.Size = New System.Drawing.Size(652, 711)
        Me.ViewerPanel.TabIndex = 0
        '
        'ViewerView
        '
        Me.ViewerView.AccessibleName = "本文"
        Me.ViewerView.AllowExternalDrop = False
        Me.ViewerView.CreationProperties = Nothing
        Me.ViewerView.DefaultBackgroundColor = System.Drawing.Color.White
        Me.ViewerView.Dock = System.Windows.Forms.DockStyle.Fill
        Me.ViewerView.Location = New System.Drawing.Point(0, 0)
        Me.ViewerView.Name = "ViewerView"
        Me.ViewerView.Size = New System.Drawing.Size(652, 711)
        Me.ViewerView.TabIndex = 0
        Me.ViewerView.ZoomFactor = 1.0R
        '
        'FindStrip
        '
        Me.FindStrip.GripStyle = System.Windows.Forms.ToolStripGripStyle.Hidden
        Me.FindStrip.Items.AddRange(New System.Windows.Forms.ToolStripItem() {Me.FindBox, Me.FindPrevButton, Me.FindNextButton, Me.FindCountLabel, Me.FindCloseButton})
        Me.FindStrip.Location = New System.Drawing.Point(0, 0)
        Me.FindStrip.Name = "FindStrip"
        Me.FindStrip.Padding = New System.Windows.Forms.Padding(2, 0, 2, 0)
        Me.FindStrip.Size = New System.Drawing.Size(652, 25)
        Me.FindStrip.TabIndex = 2
        Me.FindStrip.Visible = False
        '
        'FindBox
        '
        Me.FindBox.AccessibleName = "ページ内検索"
        Me.FindBox.AutoSize = False
        Me.FindBox.Name = "FindBox"
        Me.FindBox.Size = New System.Drawing.Size(240, 23)
        Me.FindBox.ToolTipText = "ページ内検索（Enter で次、Shift+Enter で前、Esc で閉じる）"
        '
        'FindPrevButton
        '
        Me.FindPrevButton.AccessibleName = "前の一致"
        Me.FindPrevButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.FindPrevButton.Name = "FindPrevButton"
        Me.FindPrevButton.Size = New System.Drawing.Size(35, 22)
        Me.FindPrevButton.Text = "前へ"
        Me.FindPrevButton.ToolTipText = "前の一致（Shift+F3）"
        '
        'FindNextButton
        '
        Me.FindNextButton.AccessibleName = "次の一致"
        Me.FindNextButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.FindNextButton.Name = "FindNextButton"
        Me.FindNextButton.Size = New System.Drawing.Size(35, 22)
        Me.FindNextButton.Text = "次へ"
        Me.FindNextButton.ToolTipText = "次の一致（F3）"
        '
        'FindCountLabel
        '
        Me.FindCountLabel.Name = "FindCountLabel"
        Me.FindCountLabel.Size = New System.Drawing.Size(0, 22)
        '
        'FindCloseButton
        '
        Me.FindCloseButton.AccessibleName = "ページ内検索を閉じる"
        Me.FindCloseButton.Alignment = System.Windows.Forms.ToolStripItemAlignment.Right
        Me.FindCloseButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text
        Me.FindCloseButton.Name = "FindCloseButton"
        Me.FindCloseButton.Size = New System.Drawing.Size(47, 22)
        Me.FindCloseButton.Text = "閉じる"
        Me.FindCloseButton.ToolTipText = "閉じる（Esc）"
        '
        'ViewerGuidePanel
        '
        Me.ViewerGuidePanel.Controls.Add(Me.ViewerStoppedLabel)
        Me.ViewerGuidePanel.Controls.Add(Me.ViewerFailedLabel)
        Me.ViewerGuidePanel.Controls.Add(Me.ViewerRuntimeLink)
        Me.ViewerGuidePanel.Controls.Add(Me.ViewerRuntimeLabel)
        Me.ViewerGuidePanel.Dock = System.Windows.Forms.DockStyle.Fill
        Me.ViewerGuidePanel.Location = New System.Drawing.Point(0, 0)
        Me.ViewerGuidePanel.Name = "ViewerGuidePanel"
        Me.ViewerGuidePanel.Padding = New System.Windows.Forms.Padding(16)
        Me.ViewerGuidePanel.Size = New System.Drawing.Size(652, 711)
        Me.ViewerGuidePanel.TabIndex = 1
        Me.ViewerGuidePanel.Visible = False
        '
        'ViewerStoppedLabel
        '
        Me.ViewerStoppedLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ViewerStoppedLabel.Location = New System.Drawing.Point(16, 167)
        Me.ViewerStoppedLabel.Name = "ViewerStoppedLabel"
        Me.ViewerStoppedLabel.Size = New System.Drawing.Size(620, 72)
        Me.ViewerStoppedLabel.TabIndex = 3
        Me.ViewerStoppedLabel.Text = "ビューワが止まりました。ウィンドウを閉じて、文書を開き直してください。"
        Me.ViewerStoppedLabel.Visible = False
        '
        'ViewerFailedLabel
        '
        Me.ViewerFailedLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ViewerFailedLabel.Location = New System.Drawing.Point(16, 95)
        Me.ViewerFailedLabel.Name = "ViewerFailedLabel"
        Me.ViewerFailedLabel.Size = New System.Drawing.Size(620, 72)
        Me.ViewerFailedLabel.TabIndex = 2
        Me.ViewerFailedLabel.Text = "ビューワを用意できませんでした（ログを確認してください）。"
        Me.ViewerFailedLabel.Visible = False
        '
        'ViewerRuntimeLink
        '
        Me.ViewerRuntimeLink.AutoSize = True
        Me.ViewerRuntimeLink.Dock = System.Windows.Forms.DockStyle.Top
        Me.ViewerRuntimeLink.Location = New System.Drawing.Point(16, 80)
        Me.ViewerRuntimeLink.Name = "ViewerRuntimeLink"
        Me.ViewerRuntimeLink.Size = New System.Drawing.Size(240, 15)
        Me.ViewerRuntimeLink.TabIndex = 1
        Me.ViewerRuntimeLink.TabStop = True
        Me.ViewerRuntimeLink.Text = "WebView2 ランタイムの入手方法（ブラウザで開く）"
        '
        'ViewerRuntimeLabel
        '
        Me.ViewerRuntimeLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.ViewerRuntimeLabel.Location = New System.Drawing.Point(16, 16)
        Me.ViewerRuntimeLabel.Name = "ViewerRuntimeLabel"
        Me.ViewerRuntimeLabel.Size = New System.Drawing.Size(620, 64)
        Me.ViewerRuntimeLabel.TabIndex = 0
        Me.ViewerRuntimeLabel.Text = "Markdown を表示するには、Microsoft Edge WebView2 ランタイムが必要です。" & Global.Microsoft.VisualBasic.ChrW(13) & Global.Microsoft.VisualBasic.ChrW(10) & "ランタイムを入れてから、MarkdownExplorer を起動し直してください。"
        '
        'TocTree
        '
        Me.TocTree.AccessibleName = "目次"
        Me.TocTree.BorderStyle = System.Windows.Forms.BorderStyle.None
        Me.TocTree.Dock = System.Windows.Forms.DockStyle.Fill
        Me.TocTree.FullRowSelect = True
        Me.TocTree.HideSelection = False
        Me.TocTree.Location = New System.Drawing.Point(0, 0)
        Me.TocTree.Name = "TocTree"
        Me.TocTree.ShowLines = False
        Me.TocTree.ShowNodeToolTips = True
        Me.TocTree.Size = New System.Drawing.Size(220, 711)
        Me.TocTree.TabIndex = 0
        '
        'StatusBar
        '
        Me.StatusBar.Items.AddRange(New System.Windows.Forms.ToolStripItem() {Me.EditModeLabel, Me.EncodingLabel, Me.FileSizeLabel, Me.ModifiedLabel, Me.AutoReloadLabel, Me.ZoomLabel, Me.MessageLabel})
        Me.StatusBar.Location = New System.Drawing.Point(0, 736)
        Me.StatusBar.Name = "StatusBar"
        Me.StatusBar.Size = New System.Drawing.Size(1100, 24)
        Me.StatusBar.TabIndex = 2
        '
        'EditModeLabel
        '
        Me.EditModeLabel.BorderSides = System.Windows.Forms.ToolStripStatusLabelBorderSides.Right
        Me.EditModeLabel.Name = "EditModeLabel"
        Me.EditModeLabel.Size = New System.Drawing.Size(70, 19)
        Me.EditModeLabel.Text = "編集モード"
        Me.EditModeLabel.Visible = False
        '
        'EncodingLabel
        '
        Me.EncodingLabel.BorderSides = System.Windows.Forms.ToolStripStatusLabelBorderSides.Right
        Me.EncodingLabel.Name = "EncodingLabel"
        Me.EncodingLabel.Size = New System.Drawing.Size(0, 19)
        '
        'FileSizeLabel
        '
        Me.FileSizeLabel.BorderSides = System.Windows.Forms.ToolStripStatusLabelBorderSides.Right
        Me.FileSizeLabel.Name = "FileSizeLabel"
        Me.FileSizeLabel.Size = New System.Drawing.Size(0, 19)
        '
        'ModifiedLabel
        '
        Me.ModifiedLabel.BorderSides = System.Windows.Forms.ToolStripStatusLabelBorderSides.Right
        Me.ModifiedLabel.Name = "ModifiedLabel"
        Me.ModifiedLabel.Size = New System.Drawing.Size(0, 19)
        '
        'AutoReloadLabel
        '
        Me.AutoReloadLabel.BorderSides = System.Windows.Forms.ToolStripStatusLabelBorderSides.Right
        Me.AutoReloadLabel.Name = "AutoReloadLabel"
        Me.AutoReloadLabel.Size = New System.Drawing.Size(0, 19)
        Me.AutoReloadLabel.Visible = False
        '
        'ZoomLabel
        '
        Me.ZoomLabel.BorderSides = System.Windows.Forms.ToolStripStatusLabelBorderSides.Right
        Me.ZoomLabel.Name = "ZoomLabel"
        Me.ZoomLabel.Size = New System.Drawing.Size(0, 19)
        Me.ZoomLabel.ToolTipText = "表示の倍率（Ctrl+0 で 100% に戻す）"
        Me.ZoomLabel.Visible = False
        '
        'MessageLabel
        '
        Me.MessageLabel.Name = "MessageLabel"
        Me.MessageLabel.Size = New System.Drawing.Size(1085, 19)
        Me.MessageLabel.Spring = True
        Me.MessageLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        '
        'ReloadTimer
        '
        Me.ReloadTimer.Interval = 200
        '
        'FindTimer
        '
        Me.FindTimer.Interval = 150
        '
        'EditMenu
        '
        Me.EditMenu.AccessibleName = "編集のメニュー"
        Me.EditMenu.Items.AddRange(New System.Windows.Forms.ToolStripItem() {Me.EditUndoItem, Me.EditRedoItem, Me.EditMenuSeparator1, Me.EditDiagramItem, Me.EditSourceItem, Me.EditDeleteItem, Me.EditDeleteRowItem, Me.EditDeleteLineItem, Me.EditMenuSeparator5, Me.EditLinkItem, Me.EditUnlinkItem, Me.EditMenuSeparator3,Me.EditAddParagraphItem, Me.EditAddParagraphEndItem, Me.EditAddMarkdownItem, Me.EditAddMarkdownEndItem, Me.EditAddItemItem, Me.EditAddLineItem, Me.EditAddRowItem, Me.EditMenuSeparator4, Me.EditAlignItem, Me.EditNoWrapItem, Me.EditNumericItem, Me.EditMenuSeparator2, Me.EditSaveItem, Me.EditLeaveItem})
        Me.EditMenu.Name = "EditMenu"
        Me.EditMenu.Size = New System.Drawing.Size(221, 214)
        '
        'EditUndoItem
        '
        Me.EditUndoItem.Name = "EditUndoItem"
        Me.EditUndoItem.ShortcutKeyDisplayString = "Ctrl+Z"
        Me.EditUndoItem.Size = New System.Drawing.Size(220, 22)
        Me.EditUndoItem.Text = "元に戻す(&U)"
        '
        'EditRedoItem
        '
        Me.EditRedoItem.Name = "EditRedoItem"
        Me.EditRedoItem.ShortcutKeyDisplayString = "Ctrl+Y"
        Me.EditRedoItem.Size = New System.Drawing.Size(220, 22)
        Me.EditRedoItem.Text = "やり直す(&R)"
        '
        'EditMenuSeparator1
        '
        Me.EditMenuSeparator1.Name = "EditMenuSeparator1"
        Me.EditMenuSeparator1.Size = New System.Drawing.Size(217, 6)
        '
        'EditDiagramItem
        '
        Me.EditDiagramItem.Name = "EditDiagramItem"
        Me.EditDiagramItem.Size = New System.Drawing.Size(220, 22)
        Me.EditDiagramItem.Text = "図を編集(&G)"
        '
        'EditSourceItem
        '
        Me.EditSourceItem.Name = "EditSourceItem"
        Me.EditSourceItem.Size = New System.Drawing.Size(220, 22)
        Me.EditSourceItem.Text = "ソースを編集(&E)"
        '
        'EditDeleteItem
        '
        Me.EditDeleteItem.Name = "EditDeleteItem"
        Me.EditDeleteItem.Size = New System.Drawing.Size(220, 22)
        Me.EditDeleteItem.Text = "段落を削除(&D)"
        '
        'EditDeleteRowItem
        '
        Me.EditDeleteRowItem.Name = "EditDeleteRowItem"
        Me.EditDeleteRowItem.Size = New System.Drawing.Size(220, 22)
        Me.EditDeleteRowItem.Text = "行を削除(&W)"
        '
        'EditDeleteLineItem
        '
        Me.EditDeleteLineItem.Name = "EditDeleteLineItem"
        Me.EditDeleteLineItem.Size = New System.Drawing.Size(220, 22)
        Me.EditDeleteLineItem.Text = "行を削除(&W)"
        '
        'EditMenuSeparator5
        '
        Me.EditMenuSeparator5.Name = "EditMenuSeparator5"
        Me.EditMenuSeparator5.Size = New System.Drawing.Size(217, 6)
        '
        'EditLinkItem
        '
        Me.EditLinkItem.Name = "EditLinkItem"
        Me.EditLinkItem.ShortcutKeyDisplayString = "Ctrl+K"
        Me.EditLinkItem.Size = New System.Drawing.Size(220, 22)
        Me.EditLinkItem.Text = "リンクを設定(&H)..."
        '
        'EditUnlinkItem
        '
        Me.EditUnlinkItem.Name = "EditUnlinkItem"
        Me.EditUnlinkItem.Size = New System.Drawing.Size(220, 22)
        Me.EditUnlinkItem.Text = "リンクを外す(&X)"
        '
        'EditMenuSeparator3
        '
        Me.EditMenuSeparator3.Name = "EditMenuSeparator3"
        Me.EditMenuSeparator3.Size = New System.Drawing.Size(217, 6)
        '
        'EditAddParagraphItem
        '
        Me.EditAddParagraphItem.DropDownItems.AddRange(New System.Windows.Forms.ToolStripItem() {Me.EditAddParagraphAboveItem, Me.EditAddParagraphBelowItem})
        Me.EditAddParagraphItem.Name = "EditAddParagraphItem"
        Me.EditAddParagraphItem.Size = New System.Drawing.Size(220, 22)
        Me.EditAddParagraphItem.Text = "段落を追加(&P)"
        '
        'EditAddParagraphAboveItem
        '
        Me.EditAddParagraphAboveItem.Name = "EditAddParagraphAboveItem"
        Me.EditAddParagraphAboveItem.Size = New System.Drawing.Size(220, 22)
        Me.EditAddParagraphAboveItem.Text = "上に(&A)"
        '
        'EditAddParagraphBelowItem
        '
        Me.EditAddParagraphBelowItem.Name = "EditAddParagraphBelowItem"
        Me.EditAddParagraphBelowItem.Size = New System.Drawing.Size(220, 22)
        Me.EditAddParagraphBelowItem.Text = "下に(&B)"
        '
        'EditAddParagraphEndItem
        '
        Me.EditAddParagraphEndItem.Name = "EditAddParagraphEndItem"
        Me.EditAddParagraphEndItem.Size = New System.Drawing.Size(220, 22)
        Me.EditAddParagraphEndItem.Text = "最後に段落を追加(&P)"
        '
        'EditAddMarkdownItem
        '
        Me.EditAddMarkdownItem.DropDownItems.AddRange(New System.Windows.Forms.ToolStripItem() {Me.EditAddMarkdownAboveItem, Me.EditAddMarkdownBelowItem})
        Me.EditAddMarkdownItem.Name = "EditAddMarkdownItem"
        Me.EditAddMarkdownItem.Size = New System.Drawing.Size(220, 22)
        Me.EditAddMarkdownItem.Text = "Markdown を追加(&K)"
        '
        'EditAddMarkdownAboveItem
        '
        Me.EditAddMarkdownAboveItem.Name = "EditAddMarkdownAboveItem"
        Me.EditAddMarkdownAboveItem.Size = New System.Drawing.Size(220, 22)
        Me.EditAddMarkdownAboveItem.Text = "上に(&A)"
        '
        'EditAddMarkdownBelowItem
        '
        Me.EditAddMarkdownBelowItem.Name = "EditAddMarkdownBelowItem"
        Me.EditAddMarkdownBelowItem.Size = New System.Drawing.Size(220, 22)
        Me.EditAddMarkdownBelowItem.Text = "下に(&B)"
        '
        'EditAddMarkdownEndItem
        '
        Me.EditAddMarkdownEndItem.Name = "EditAddMarkdownEndItem"
        Me.EditAddMarkdownEndItem.Size = New System.Drawing.Size(220, 22)
        Me.EditAddMarkdownEndItem.Text = "最後に Markdown を追加(&K)"
        '
        'EditAddItemItem
        '
        Me.EditAddItemItem.DropDownItems.AddRange(New System.Windows.Forms.ToolStripItem() {Me.EditAddItemAboveItem, Me.EditAddItemBelowItem})
        Me.EditAddItemItem.Name = "EditAddItemItem"
        Me.EditAddItemItem.Size = New System.Drawing.Size(220, 22)
        Me.EditAddItemItem.Text = "項目を追加(&I)"
        '
        'EditAddItemAboveItem
        '
        Me.EditAddItemAboveItem.Name = "EditAddItemAboveItem"
        Me.EditAddItemAboveItem.Size = New System.Drawing.Size(220, 22)
        Me.EditAddItemAboveItem.Text = "上に(&A)"
        '
        'EditAddItemBelowItem
        '
        Me.EditAddItemBelowItem.Name = "EditAddItemBelowItem"
        Me.EditAddItemBelowItem.Size = New System.Drawing.Size(220, 22)
        Me.EditAddItemBelowItem.Text = "下に(&B)"
        '
        'EditAddLineItem
        '
        Me.EditAddLineItem.DropDownItems.AddRange(New System.Windows.Forms.ToolStripItem() {Me.EditAddLineAboveItem, Me.EditAddLineBelowItem})
        Me.EditAddLineItem.Name = "EditAddLineItem"
        Me.EditAddLineItem.Size = New System.Drawing.Size(220, 22)
        Me.EditAddLineItem.Text = "行を追加(&L)"
        '
        'EditAddLineAboveItem
        '
        Me.EditAddLineAboveItem.Name = "EditAddLineAboveItem"
        Me.EditAddLineAboveItem.Size = New System.Drawing.Size(220, 22)
        Me.EditAddLineAboveItem.Text = "上に(&A)"
        '
        'EditAddLineBelowItem
        '
        Me.EditAddLineBelowItem.Name = "EditAddLineBelowItem"
        Me.EditAddLineBelowItem.Size = New System.Drawing.Size(220, 22)
        Me.EditAddLineBelowItem.Text = "下に(&B)"
        '
        'EditAddRowItem
        '
        Me.EditAddRowItem.DropDownItems.AddRange(New System.Windows.Forms.ToolStripItem() {Me.EditAddRowAboveItem, Me.EditAddRowBelowItem})
        Me.EditAddRowItem.Name = "EditAddRowItem"
        Me.EditAddRowItem.Size = New System.Drawing.Size(220, 22)
        Me.EditAddRowItem.Text = "行を追加(&L)"
        '
        'EditAddRowAboveItem
        '
        Me.EditAddRowAboveItem.Name = "EditAddRowAboveItem"
        Me.EditAddRowAboveItem.Size = New System.Drawing.Size(220, 22)
        Me.EditAddRowAboveItem.Text = "上に(&A)"
        '
        'EditAddRowBelowItem
        '
        Me.EditAddRowBelowItem.Name = "EditAddRowBelowItem"
        Me.EditAddRowBelowItem.Size = New System.Drawing.Size(220, 22)
        Me.EditAddRowBelowItem.Text = "下に(&B)"
        '
        'EditMenuSeparator4
        '
        Me.EditMenuSeparator4.Name = "EditMenuSeparator4"
        Me.EditMenuSeparator4.Size = New System.Drawing.Size(217, 6)
        '
        'EditAlignItem
        '
        Me.EditAlignItem.DropDownItems.AddRange(New System.Windows.Forms.ToolStripItem() {Me.EditAlignLeftItem, Me.EditAlignCenterItem, Me.EditAlignRightItem, Me.EditAlignNoneItem})
        Me.EditAlignItem.Name = "EditAlignItem"
        Me.EditAlignItem.Size = New System.Drawing.Size(220, 22)
        Me.EditAlignItem.Text = "列の寄せ(&A)"
        '
        'EditAlignLeftItem
        '
        Me.EditAlignLeftItem.Name = "EditAlignLeftItem"
        Me.EditAlignLeftItem.Size = New System.Drawing.Size(220, 22)
        Me.EditAlignLeftItem.Text = "左寄せ(&L)"
        '
        'EditAlignCenterItem
        '
        Me.EditAlignCenterItem.Name = "EditAlignCenterItem"
        Me.EditAlignCenterItem.Size = New System.Drawing.Size(220, 22)
        Me.EditAlignCenterItem.Text = "中央寄せ(&C)"
        '
        'EditAlignRightItem
        '
        Me.EditAlignRightItem.Name = "EditAlignRightItem"
        Me.EditAlignRightItem.Size = New System.Drawing.Size(220, 22)
        Me.EditAlignRightItem.Text = "右寄せ(&R)"
        '
        'EditAlignNoneItem
        '
        Me.EditAlignNoneItem.Name = "EditAlignNoneItem"
        Me.EditAlignNoneItem.Size = New System.Drawing.Size(220, 22)
        Me.EditAlignNoneItem.Text = "指定なし(&N)"
        '
        'EditNoWrapItem
        '
        Me.EditNoWrapItem.Name = "EditNoWrapItem"
        Me.EditNoWrapItem.Size = New System.Drawing.Size(220, 22)
        Me.EditNoWrapItem.Text = "列を折り返さない(&N)"
        '
        'EditNumericItem
        '
        Me.EditNumericItem.Name = "EditNumericItem"
        Me.EditNumericItem.Size = New System.Drawing.Size(220, 22)
        Me.EditNumericItem.Text = "数値の列を右寄せ(&M)"
        '
        'EditMenuSeparator2
        '
        Me.EditMenuSeparator2.Name = "EditMenuSeparator2"
        Me.EditMenuSeparator2.Size = New System.Drawing.Size(217, 6)
        '
        'EditSaveItem
        '
        Me.EditSaveItem.Name = "EditSaveItem"
        Me.EditSaveItem.ShortcutKeyDisplayString = "Ctrl+S"
        Me.EditSaveItem.Size = New System.Drawing.Size(220, 22)
        Me.EditSaveItem.Text = "保存(&S)"
        '
        'EditLeaveItem
        '
        Me.EditLeaveItem.Name = "EditLeaveItem"
        Me.EditLeaveItem.ShortcutKeyDisplayString = "Ctrl+E"
        Me.EditLeaveItem.Size = New System.Drawing.Size(220, 22)
        Me.EditLeaveItem.Text = "編集モードを終える(&Q)"
        '
        'ViewerForm
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.ClientSize = New System.Drawing.Size(1100, 760)
        Me.Controls.Add(Me.MainSplit)
        Me.Controls.Add(Me.ViewerToolStrip)
        Me.Controls.Add(Me.StatusBar)
        Me.Font = New System.Drawing.Font("Meiryo UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.KeyPreview = True
        Me.MinimumSize = New System.Drawing.Size(480, 320)
        Me.Name = "ViewerForm"
        Me.StartPosition = System.Windows.Forms.FormStartPosition.WindowsDefaultLocation
        Me.Text = "MarkdownExplorer ビューワ"
        Me.ViewerToolStrip.ResumeLayout(False)
        Me.ViewerToolStrip.PerformLayout()
        Me.MainSplit.Panel1.ResumeLayout(False)
        Me.MainSplit.Panel2.ResumeLayout(False)
        CType(Me.MainSplit, System.ComponentModel.ISupportInitialize).EndInit()
        Me.MainSplit.ResumeLayout(False)
        Me.ContentSplit.Panel1.ResumeLayout(False)
        Me.ContentSplit.Panel2.ResumeLayout(False)
        CType(Me.ContentSplit, System.ComponentModel.ISupportInitialize).EndInit()
        Me.ContentSplit.ResumeLayout(False)
        Me.ViewerPanel.ResumeLayout(False)
        Me.ViewerPanel.PerformLayout()
        CType(Me.ViewerView, System.ComponentModel.ISupportInitialize).EndInit()
        Me.FindStrip.ResumeLayout(False)
        Me.FindStrip.PerformLayout()
        Me.ViewerGuidePanel.ResumeLayout(False)
        Me.ViewerGuidePanel.PerformLayout()
        Me.EditMenu.ResumeLayout(False)
        Me.StatusBar.ResumeLayout(False)
        Me.StatusBar.PerformLayout()
        Me.ResumeLayout(False)
        Me.PerformLayout()

    End Sub

    Friend WithEvents ViewerToolStrip As System.Windows.Forms.ToolStrip
    Friend WithEvents BackButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents ForwardButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents NavigationSeparator As System.Windows.Forms.ToolStripSeparator
    Friend WithEvents PathLabel As System.Windows.Forms.ToolStripLabel
    Friend WithEvents PanelsButton As System.Windows.Forms.ToolStripDropDownButton
    Friend WithEvents ThemeButton As System.Windows.Forms.ToolStripDropDownButton
    Friend WithEvents LocateButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents PdfButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents EditButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents MainSplit As System.Windows.Forms.SplitContainer
    Friend WithEvents FileTree As System.Windows.Forms.TreeView
    Friend WithEvents ContentSplit As System.Windows.Forms.SplitContainer
    Friend WithEvents ViewerPanel As System.Windows.Forms.Panel
    Friend WithEvents ViewerView As Microsoft.Web.WebView2.WinForms.WebView2
    Friend WithEvents ViewerGuidePanel As System.Windows.Forms.Panel
    Friend WithEvents ViewerStoppedLabel As System.Windows.Forms.Label
    Friend WithEvents ViewerFailedLabel As System.Windows.Forms.Label
    Friend WithEvents ViewerRuntimeLink As System.Windows.Forms.LinkLabel
    Friend WithEvents ViewerRuntimeLabel As System.Windows.Forms.Label
    Friend WithEvents TocTree As System.Windows.Forms.TreeView
    Friend WithEvents StatusBar As System.Windows.Forms.StatusStrip
    Friend WithEvents EncodingLabel As System.Windows.Forms.ToolStripStatusLabel
    Friend WithEvents FileSizeLabel As System.Windows.Forms.ToolStripStatusLabel
    Friend WithEvents ModifiedLabel As System.Windows.Forms.ToolStripStatusLabel
    Friend WithEvents AutoReloadLabel As System.Windows.Forms.ToolStripStatusLabel
    Friend WithEvents ZoomLabel As System.Windows.Forms.ToolStripStatusLabel
    Friend WithEvents MessageLabel As System.Windows.Forms.ToolStripStatusLabel
    Friend WithEvents ReloadTimer As System.Windows.Forms.Timer
    Friend WithEvents ThemeSystemItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents ThemeLightItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents ThemeDarkItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents StyleButton As System.Windows.Forms.ToolStripDropDownButton
    Friend WithEvents StyleReadableItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents StyleGitHubItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents StyleBaseSeparator As System.Windows.Forms.ToolStripSeparator
    Friend WithEvents UserStyleNoneItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents UserStyleCommandSeparator As System.Windows.Forms.ToolStripSeparator
    Friend WithEvents UserStyleEditItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents UserStyleCssItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents UserStyleAddItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents UserStyleFolderItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents FindStrip As System.Windows.Forms.ToolStrip
    Friend WithEvents FindBox As System.Windows.Forms.ToolStripTextBox
    Friend WithEvents FindPrevButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents FindNextButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents FindCountLabel As System.Windows.Forms.ToolStripLabel
    Friend WithEvents FindCloseButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents FindTimer As System.Windows.Forms.Timer
    Friend WithEvents FilePanelItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents TocPanelItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditModeButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents SaveButton As System.Windows.Forms.ToolStripButton
    Friend WithEvents EditModeLabel As System.Windows.Forms.ToolStripStatusLabel
    Friend WithEvents EditMenu As System.Windows.Forms.ContextMenuStrip
    Friend WithEvents EditUndoItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditRedoItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditMenuSeparator1 As System.Windows.Forms.ToolStripSeparator
    Friend WithEvents EditDiagramItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditSourceItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditDeleteItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditDeleteRowItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditDeleteLineItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditAlignItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditAlignLeftItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditAlignCenterItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditAlignRightItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditAlignNoneItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditNoWrapItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditNumericItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditMenuSeparator2 As System.Windows.Forms.ToolStripSeparator
    Friend WithEvents EditSaveItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditLeaveItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditMenuSeparator3 As System.Windows.Forms.ToolStripSeparator
    Friend WithEvents EditAddParagraphItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditAddParagraphAboveItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditAddParagraphBelowItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditAddParagraphEndItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditAddMarkdownItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditAddMarkdownAboveItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditAddMarkdownBelowItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditAddMarkdownEndItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditAddItemItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditAddItemAboveItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditAddItemBelowItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditAddLineItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditAddLineAboveItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditAddLineBelowItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditAddRowItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditAddRowAboveItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditAddRowBelowItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditMenuSeparator4 As System.Windows.Forms.ToolStripSeparator
    Friend WithEvents EditMenuSeparator5 As System.Windows.Forms.ToolStripSeparator
    Friend WithEvents EditLinkItem As System.Windows.Forms.ToolStripMenuItem
    Friend WithEvents EditUnlinkItem As System.Windows.Forms.ToolStripMenuItem
End Class
