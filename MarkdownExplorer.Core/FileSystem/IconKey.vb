Imports System.IO

Namespace FileSystem

    ''' <summary>
    ''' アイコンの取り方を決める（04 §9、M1-12）。ほとんどの項目は拡張子ごとに同じアイコンなので、拡張子をキーにしてキャッシュする。
    ''' 実行ファイル・ショートカット・アイコンのファイルなど、ファイルごとにアイコンが違う種類だけは、ファイルから個別に取る（非同期）。
    ''' クラウドのみのファイルは、ファイルに触れない（ダウンロードを起こさない）ように、個別の種類でも拡張子のアイコンにする。
    ''' </summary>
    Public NotInheritable Class IconKey

        Private Sub New()
        End Sub

        ''' <summary>フォルダのキー（拡張子と重ならない）。</summary>
        Public Const Folder As String = "<folder>"

        ''' <summary>
        ''' ファイルごとにアイコンが違う拡張子。<c>.url</c> は含めない（インターネットショートカットの <c>IconFile=</c> が UNC だと、アイコンを取るだけで
        ''' その共有へつながりうるので、いつも拡張子のアイコンにする。S-10。M4-321）。<c>.lnk</c> は個別に取るが、印がある・アイコンの場所やリンク先が UNC の
        ''' ものは拡張子のアイコンにとどめる（<see cref="ShortcutPolicy.UseExtensionIcon"/>。取るスレッドで確かめる）。
        ''' </summary>
        Private Shared ReadOnly PerFileExtensions As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
            ".exe", ".lnk", ".ico", ".cur", ".ani", ".scr", ".msc", ".appref-ms"}

        ''' <summary>拡張子ごとのキャッシュのキー（拡張子は小文字。拡張子がなければ空）。個別に取る項目は Nothing。</summary>
        Public Shared Function ForEntry(entry As FileEntry) As String
            If entry Is Nothing Then Throw New ArgumentNullException(NameOf(entry))
            Return ForName(entry.Name, entry.IsDirectory, entry.IsCloudOnly)
        End Function

        ''' <summary>
        ''' 名前の拡張子（ピリオドを含む。なければ空）。<see cref="Path.GetExtension(String)"/> は、<c>"</c>・<c>&lt;</c>・<c>&gt;</c>・<c>|</c> などを含む名前（Samba などの共有にある）で
        ''' 例外を出すので、最後の区切りの後のピリオドから自分で取る（B-EX-12 (g)。M4-327）。
        ''' </summary>
        Public Shared Function ExtensionOf(name As String) As String
            If String.IsNullOrEmpty(name) Then Return ""
            ' 「:」を含む名前（a.txt:stream）は、Path.GetExtension と同じく空
            If name.IndexOf(":"c) >= 0 Then Return ""
            Dim dot As Integer = name.LastIndexOf("."c)
            Dim separator As Integer = Math.Max(name.LastIndexOf("\"c), name.LastIndexOf("/"c))
            If dot < 0 OrElse dot < separator OrElse dot = name.Length - 1 Then Return ""
            Return name.Substring(dot)
        End Function

        ''' <summary>名前と種類から、<see cref="ForEntry"/> と同じキーを返す（検索結果の行など、<see cref="FileEntry"/> のないとき。M1-85）。</summary>
        Public Shared Function ForName(name As String, isDirectory As Boolean, isCloudOnly As Boolean) As String
            If name Is Nothing Then Throw New ArgumentNullException(NameOf(name))
            If isDirectory Then Return Folder
            Dim extension As String = ExtensionOf(name).ToLowerInvariant()
            If PerFileExtensions.Contains(extension) AndAlso Not isCloudOnly Then Return Nothing
            Return extension
        End Function

    End Class

End Namespace
