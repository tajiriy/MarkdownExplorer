''' <summary>
''' ToolStrip・ステータスバーの項目に、利用者由来の文字（パス・ファイル名・グループ名・例外の文）を出すときの置き換え（B-EX-13。M4-329）。ToolStrip の項目は
''' アンパサンドをアクセスキーの印として扱い、消して次の文字に下線を引くので、2 つにして 1 つとして出す。
''' </summary>
Friend NotInheritable Class ToolStripText

    Private Sub New()
    End Sub

    ''' <summary>text のアンパサンドを 2 つにする（Nothing は空の文字）。幅を測るときは、置き換える前の文字を NoPrefix で測る。</summary>
    Friend Shared Function Escape(text As String) As String
        If String.IsNullOrEmpty(text) Then Return ""
        Return text.Replace("&", "&&")
    End Function

End Class
