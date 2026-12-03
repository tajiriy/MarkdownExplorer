''' <summary>
''' チェックボックス付きの TreeView（設定ウィンドウの推奨プリセット。M1-101）。チェックボックスをダブルクリックすると、表示と <see cref="TreeNode.Checked"/>
''' がずれる（AfterCheck が届かない）コモンコントロールの不具合を避けるため、チェックボックスの上のダブルクリックは 1 回のクリックとして扱う。
''' </summary>
Public Class CheckTreeView
    Inherits TreeView

    Private Const WM_LBUTTONDBLCLK As Integer = &H203

    Protected Overrides Sub WndProc(ByRef m As Message)
        If m.Msg = WM_LBUTTONDBLCLK AndAlso CheckBoxes Then
            Dim lParam As Long = m.LParam.ToInt64()
            Dim x As Integer = CInt(lParam And &HFFFFL)
            Dim y As Integer = CInt((lParam >> 16) And &HFFFFL)
            If x > Short.MaxValue Then x -= &H10000
            If y > Short.MaxValue Then y -= &H10000
            ' 1 回目のクリックで、もう切り替わっている。2 回目（ダブルクリック）は捨てる
            If HitTest(x, y).Location = TreeViewHitTestLocations.StateImage Then Return
        End If
        MyBase.WndProc(m)
    End Sub

End Class
