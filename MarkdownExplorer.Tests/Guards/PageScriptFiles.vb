Imports System.IO

''' <summary>
''' 表示のページのスクリプト（<c>MarkdownExplorer\Assets\web</c> の <c>page.js</c>・<c>js\*.js</c>・<c>app.js</c>。04 §7.6。M4-361）の一覧と読み込み。
''' 一覧の並びは、読み込む順（app.js の import の並び）と同じ。文字列を照合する見張りは、分けたファイルのどれかにあればよいので、まとめて読む。
''' </summary>
Friend Module PageScriptFiles

    ''' <summary>読み込む順（<c>/</c> 区切りの相対パス）。入口の app.js が、js\ の各ファイルをこの順に import する。</summary>
    Friend ReadOnly Names As String() = {"page.js", "js/base.js", "js/scroll.js", "js/math.js", "js/diagrams.js", "js/views.js", "js/outline.js", "js/print.js",
                                         "js/edit-run.js", "js/edit-menu.js", "js/edit-source.js", "js/edit-insert.js", "app.js"}

    ''' <summary>すべてのスクリプトの中身を、読み込む順につなげて返す。</summary>
    Friend Function ReadAll(webFolder As String) As String
        Dim text As New System.Text.StringBuilder()
        For Each name As String In Names
            text.Append(File.ReadAllText(Path.Combine(webFolder, name.Replace("/"c, "\"c)))).Append(vbLf)
        Next
        Return text.ToString()
    End Function

End Module
