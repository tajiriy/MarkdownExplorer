Imports MarkdownExplorer.Platform
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ポップアップメニューの組み立て（B-PF-01。M4-322）。メニューは出さない（作って項目を足すだけ）。</summary>
<TestClass>
Public Class PopupMenuTests

    ''' <summary>サブメニュー・項目・区切り線を足せる（メニューのハンドルを 32 ビットに縮めず、そのまま渡す）。</summary>
    <TestMethod>
    Public Sub AddsSubmenusAndItems()
        Using menu As New PopupMenu()
            Dim sub1 As PopupMenu = menu.AddSubmenu("新規作成")
            sub1.Add(1, "フォルダ")
            sub1.Add(2, "テキスト", enabled:=False)
            menu.AddSeparator()
            menu.Add(3, "貼り付け")
            Dim sub2 As PopupMenu = sub1.AddSubmenu("さらに")
            sub2.Add(4, "項目")
        End Using
    End Sub

End Class
