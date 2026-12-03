<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class SetupForm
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
        Me.IntroLabel = New System.Windows.Forms.Label()
        Me.CandidateList = New System.Windows.Forms.ListView()
        Me.CandidatePathColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.CandidateKindColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.CandidateNoteColumn = CType(New System.Windows.Forms.ColumnHeader(), System.Windows.Forms.ColumnHeader)
        Me.SetupButtonPanel = New System.Windows.Forms.Panel()
        Me.AddFolderButton = New System.Windows.Forms.Button()
        Me.StartButton = New System.Windows.Forms.Button()
        Me.LaterButton = New System.Windows.Forms.Button()
        Me.SetupButtonPanel.SuspendLayout()
        Me.SuspendLayout()
        '
        'IntroLabel
        '
        Me.IntroLabel.Dock = System.Windows.Forms.DockStyle.Top
        Me.IntroLabel.Location = New System.Drawing.Point(12, 12)
        Me.IntroLabel.Name = "IntroLabel"
        Me.IntroLabel.Size = New System.Drawing.Size(536, 64)
        Me.IntroLabel.TabIndex = 0
        Me.IntroLabel.Text = "索引するドライブ・フォルダを選んでください。索引すると、名前の一部を打つだけで、フォルダやファイルへ飛べます。" & Global.Microsoft.VisualBasic.ChrW(13) & Global.Microsoft.VisualBasic.ChrW(10) & "Windows のシステムフォルダなどは、推奨の除外ルールで除きます。あとから設定（Ctrl+,）で変えられます。"
        '
        'CandidateList
        '
        Me.CandidateList.AccessibleName = "索引の候補"
        Me.CandidateList.CheckBoxes = True
        Me.CandidateList.Columns.AddRange(New System.Windows.Forms.ColumnHeader() {Me.CandidatePathColumn, Me.CandidateKindColumn, Me.CandidateNoteColumn})
        Me.CandidateList.Dock = System.Windows.Forms.DockStyle.Fill
        Me.CandidateList.FullRowSelect = True
        Me.CandidateList.HideSelection = False
        Me.CandidateList.Location = New System.Drawing.Point(12, 76)
        Me.CandidateList.MultiSelect = False
        Me.CandidateList.Name = "CandidateList"
        Me.CandidateList.ShowItemToolTips = True
        Me.CandidateList.Size = New System.Drawing.Size(536, 268)
        Me.CandidateList.TabIndex = 1
        Me.CandidateList.UseCompatibleStateImageBehavior = False
        Me.CandidateList.View = System.Windows.Forms.View.Details
        '
        'CandidatePathColumn
        '
        Me.CandidatePathColumn.Text = "場所"
        Me.CandidatePathColumn.Width = 300
        '
        'CandidateKindColumn
        '
        Me.CandidateKindColumn.Text = "種類"
        Me.CandidateKindColumn.Width = 100
        '
        'CandidateNoteColumn
        '
        Me.CandidateNoteColumn.Text = "備考"
        Me.CandidateNoteColumn.Width = 110
        '
        'SetupButtonPanel
        '
        Me.SetupButtonPanel.Controls.Add(Me.AddFolderButton)
        Me.SetupButtonPanel.Controls.Add(Me.StartButton)
        Me.SetupButtonPanel.Controls.Add(Me.LaterButton)
        Me.SetupButtonPanel.Dock = System.Windows.Forms.DockStyle.Bottom
        Me.SetupButtonPanel.Location = New System.Drawing.Point(12, 344)
        Me.SetupButtonPanel.Name = "SetupButtonPanel"
        Me.SetupButtonPanel.Size = New System.Drawing.Size(536, 44)
        Me.SetupButtonPanel.TabIndex = 2
        '
        'AddFolderButton
        '
        Me.AddFolderButton.Enabled = False
        Me.AddFolderButton.Location = New System.Drawing.Point(0, 12)
        Me.AddFolderButton.Name = "AddFolderButton"
        Me.AddFolderButton.Size = New System.Drawing.Size(130, 29)
        Me.AddFolderButton.TabIndex = 0
        Me.AddFolderButton.Text = "フォルダを追加..."
        Me.AddFolderButton.UseVisualStyleBackColor = True
        '
        'StartButton
        '
        Me.StartButton.Anchor = CType((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.StartButton.Enabled = False
        Me.StartButton.Location = New System.Drawing.Point(318, 12)
        Me.StartButton.Name = "StartButton"
        Me.StartButton.Size = New System.Drawing.Size(116, 29)
        Me.StartButton.TabIndex = 1
        Me.StartButton.Text = "索引を始める"
        Me.StartButton.UseVisualStyleBackColor = True
        '
        'LaterButton
        '
        Me.LaterButton.Anchor = CType((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.LaterButton.DialogResult = System.Windows.Forms.DialogResult.Cancel
        Me.LaterButton.Location = New System.Drawing.Point(440, 12)
        Me.LaterButton.Name = "LaterButton"
        Me.LaterButton.Size = New System.Drawing.Size(96, 29)
        Me.LaterButton.TabIndex = 2
        Me.LaterButton.Text = "後で"
        Me.LaterButton.UseVisualStyleBackColor = True
        '
        'SetupForm
        '
        Me.AcceptButton = Me.StartButton
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi
        Me.CancelButton = Me.LaterButton
        Me.ClientSize = New System.Drawing.Size(560, 400)
        Me.Controls.Add(Me.CandidateList)
        Me.Controls.Add(Me.SetupButtonPanel)
        Me.Controls.Add(Me.IntroLabel)
        Me.Font = New System.Drawing.Font("Yu Gothic UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, CType(128, Byte))
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.MinimumSize = New System.Drawing.Size(480, 320)
        Me.Name = "SetupForm"
        Me.Padding = New System.Windows.Forms.Padding(12)
        Me.ShowIcon = False
        Me.ShowInTaskbar = False
        Me.StartPosition = System.Windows.Forms.FormStartPosition.CenterParent
        Me.Text = "はじめの設定 - MarkdownExplorer"
        Me.SetupButtonPanel.ResumeLayout(False)
        Me.ResumeLayout(False)

    End Sub

    Friend WithEvents IntroLabel As System.Windows.Forms.Label
    Friend WithEvents CandidateList As System.Windows.Forms.ListView
    Friend WithEvents CandidatePathColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents CandidateKindColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents CandidateNoteColumn As System.Windows.Forms.ColumnHeader
    Friend WithEvents SetupButtonPanel As System.Windows.Forms.Panel
    Friend WithEvents AddFolderButton As System.Windows.Forms.Button
    Friend WithEvents StartButton As System.Windows.Forms.Button
    Friend WithEvents LaterButton As System.Windows.Forms.Button
End Class
