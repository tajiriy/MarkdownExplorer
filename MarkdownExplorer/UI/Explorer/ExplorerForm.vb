''' <summary>
''' エクスプローラウィンドウ（03 §1）。配置はデザイナ（ExplorerForm.Designer.vb）にあり、ここにはイベントの処理と表示のロジックだけを書く。
''' 中身（フォルダの一覧、検索、サイドバーなど）は、M1 の各タスクで足していく。
''' </summary>
Public Class ExplorerForm

    Private Sub ExplorerForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        ' 検索の範囲は「全体」から始める（03 §1.1 の (2)）
        ScopeComboBox.SelectedIndex = 0
    End Sub

End Class
