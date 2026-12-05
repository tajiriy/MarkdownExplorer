Imports System.Globalization

Namespace Startup

    ''' <summary>
    ''' エクスプローラ・ビューワのウィンドウの題（タイトルバー）。「名前 - MarkdownExplorer 0.9.0」のように、アプリの版を添える（03 §4。07 §1 #264。M4-29）。
    ''' 版は、本体の AssemblyInfo の版の先頭 3 つ。
    ''' </summary>
    Public NotInheritable Class AppTitle

        Private Sub New()
        End Sub

        ''' <summary>アプリの表示名（05 §3 の Q12。07 §1 #243）。</summary>
        Public Const AppName As String = "MarkdownExplorer"

        ''' <summary>版の表示（先頭 3 つ。0.9.0.0 なら「0.9.0」）。version が Nothing なら空。</summary>
        Public Shared Function VersionText(version As Version) As String
            If version Is Nothing Then Return ""
            Return String.Format(CultureInfo.InvariantCulture, "{0}.{1}.{2}", version.Major, version.Minor, Math.Max(0, version.Build))
        End Function

        ''' <summary>
        ''' subject（フォルダ・文書の名前）とアプリの名前・版を並べた題（subject が空なら「MarkdownExplorer 0.9.0」）。version が Nothing なら版を添えない。
        ''' </summary>
        Public Shared Function Format(subject As String, version As Version) As String
            Dim app As String = AppName
            Dim text As String = VersionText(version)
            If text.Length > 0 Then app &= " " & text
            Return If(String.IsNullOrEmpty(subject), app, subject & " - " & app)
        End Function

    End Class

End Namespace
