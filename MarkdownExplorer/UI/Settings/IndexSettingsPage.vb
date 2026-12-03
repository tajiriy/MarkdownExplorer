Imports MarkdownExplorer.Core.Settings

''' <summary>
''' 設定ウィンドウの「索引」ページ（02 §2.2・§2.3・§2.6・§10、03 §3。M1-99 は骨格、ルートの一覧は M1-100、除外ルールは M1-101、再構築は M1-102）。
''' 配置と表示文字列はデザイナにあり、ここには設定の読み書きと表示のロジックだけを書く。
''' </summary>
Public Class IndexSettingsPage
    Implements ISettingsPage

    Public Sub New()
        InitializeComponent()
    End Sub

    Public Event DirtyChanged As EventHandler Implements ISettingsPage.DirtyChanged

    Public ReadOnly Property IsDirty As Boolean Implements ISettingsPage.IsDirty
        Get
            Return False
        End Get
    End Property

    Friend Sub LoadFrom(settings As AppSettings) Implements ISettingsPage.LoadFrom
    End Sub

    Friend Function ValidateChanges() As Boolean Implements ISettingsPage.ValidateChanges
        Return True
    End Function

    Friend Sub ApplyTo(settings As AppSettings) Implements ISettingsPage.ApplyTo
    End Sub

    ''' <summary>変更があるかが変わったことを知らせる（設定ウィンドウの適用ボタン）。</summary>
    Private Sub OnDirtyChanged()
        RaiseEvent DirtyChanged(Me, EventArgs.Empty)
    End Sub

End Class
