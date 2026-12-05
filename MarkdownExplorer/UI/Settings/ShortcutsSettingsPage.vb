Imports MarkdownExplorer.Core.Settings

''' <summary>
''' 設定ウィンドウの「ショートカット」ページ（02 §10・03 §5。M3-42）。v1.0 ではキーを変えられないので、一覧を出すだけ（変更はない）。一覧の中身は
''' Core の <see cref="ShortcutCatalog"/>（03 §5.1・§5.2 と同じ）。ウィンドウごとに一覧を分ける。配置と表示文字列（見出し・列・注記）はデザイナにあり、ここには一覧を埋める
''' ロジックだけを書く。
''' </summary>
Public Class ShortcutsSettingsPage
    Implements ISettingsPage

    ''' <summary>列の幅（96 DPI での値。WinForms は ListView の列の幅を DPI に合わせないので、コードで合わせる。CLAUDE.md）。</summary>
    Private _logicalColumnWidths As Integer()

    Public Sub New()
        InitializeComponent()
        _logicalColumnWidths = {ExplorerKeysColumn.Width, ExplorerActionColumn.Width}
    End Sub

    ''' <summary>ISettingsPage の決まりで持つ（変えられる項目がないので、起こさない）。</summary>
    Public Event DirtyChanged As EventHandler Implements ISettingsPage.DirtyChanged

    ''' <summary>変えられる項目はない。</summary>
    Public ReadOnly Property IsDirty As Boolean Implements ISettingsPage.IsDirty
        Get
            Return False
        End Get
    End Property

    ''' <summary>一覧を埋める（設定によらない。ウィンドウを開くたびに 1 回）。</summary>
    Friend Sub LoadFrom(settings As AppSettings) Implements ISettingsPage.LoadFrom
        If ExplorerList.Items.Count > 0 Then Return
        Fill(ExplorerList, ShortcutCatalog.Explorer)
        Fill(ViewerList, ShortcutCatalog.Viewer)
    End Sub

    Private Shared Sub Fill(list As ListView, entries As IEnumerable(Of ShortcutEntry))
        list.BeginUpdate()
        Try
            For Each entry As ShortcutEntry In entries
                list.Items.Add(New ListViewItem(New String() {entry.Keys, entry.Action}))
            Next
        Finally
            list.EndUpdate()
        End Try
    End Sub

    Friend Function ValidateChanges() As Boolean Implements ISettingsPage.ValidateChanges
        Return True
    End Function

    Friend Sub ApplyTo(settings As AppSettings) Implements ISettingsPage.ApplyTo
    End Sub

    ''' <summary>取り込んだ設定の値を、変更として入れる（設定のインポート。M3-45）。変えられる項目がないので、何もしない。</summary>
    Friend Sub ImportFrom(settings As AppSettings) Implements ISettingsPage.ImportFrom
    End Sub

    Friend Sub AfterApplied() Implements ISettingsPage.AfterApplied
    End Sub

    ''' <summary>列の幅を、今の DPI と画面のフォントで広げた配置に合わせる（ハンドルを作ったとき・DPI が変わったとき）。</summary>
    Private Sub ScaleColumns()
        Dim keysWidth As Integer = UiFonts.LayoutUnits(Me, _logicalColumnWidths(0))
        Dim actionWidth As Integer = UiFonts.LayoutUnits(Me, _logicalColumnWidths(1))
        ExplorerKeysColumn.Width = keysWidth
        ExplorerActionColumn.Width = actionWidth
        ViewerKeysColumn.Width = keysWidth
        ViewerActionColumn.Width = actionWidth
    End Sub

    Private Sub ShortcutsSettingsPage_HandleCreated(sender As Object, e As EventArgs) Handles Me.HandleCreated
        ScaleColumns()
    End Sub

    Private Sub ShortcutsSettingsPage_DpiChangedAfterParent(sender As Object, e As EventArgs) Handles Me.DpiChangedAfterParent
        ScaleColumns()
    End Sub

End Class
