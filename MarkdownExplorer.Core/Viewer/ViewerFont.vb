Imports System.Globalization
Imports System.Text

Namespace Viewer

    ''' <summary>
    ''' ビューワの本文のフォント・文字サイズ（02 §10・03 §4。M2-46a）を、本文のページに差し込む CSS にする。設定がなければ空（ページの既定のまま）。
    ''' フォントの名前は CSS の文字列として引用し、制御文字は除く（設定のファイルを手で書き換えても、CSS の外へ出ない）。
    ''' </summary>
    Public NotInheritable Class ViewerFont

        Private Sub New()
        End Sub

        ''' <summary>文字サイズの下限・上限（px）。範囲の外は、範囲に収める。</summary>
        Public Const MinSize As Integer = 8
        Public Const MaxSize As Integer = 72

        ''' <summary>フォントの名前の長さの上限（それより長いものは使わない）。</summary>
        Public Const MaxFamilyLength As Integer = 100

        ''' <summary>
        ''' family（フォントの名前。1 つ。空なら既定）と size（px。Nothing なら既定）から、本文（<c>.markdown-body</c>）の CSS を作る。どちらもなければ空。
        ''' 名前のフォントがないときのために、ゴシック体（sans-serif）を後ろに付ける。
        ''' </summary>
        Public Shared Function ToCss(family As String, size As Integer?) As String
            Dim declarations As New List(Of String)()
            Dim name As String = CleanFamily(family)
            If name IsNot Nothing Then declarations.Add("font-family: " & Quote(name) & ", sans-serif;")
            If size.HasValue Then
                Dim pixels As Integer = Math.Max(MinSize, Math.Min(MaxSize, size.Value))
                declarations.Add("font-size: " & pixels.ToString(CultureInfo.InvariantCulture) & "px;")
            End If
            If declarations.Count = 0 Then Return ""
            Return ".markdown-body { " & String.Join(" ", declarations) & " }"
        End Function

        ''' <summary>前後の空白・制御文字を除いた名前（空・長すぎるときは Nothing）。</summary>
        Private Shared Function CleanFamily(family As String) As String
            If family Is Nothing Then Return Nothing
            Dim builder As New StringBuilder(family.Length)
            For Each c As Char In family
                If Not Char.IsControl(c) Then builder.Append(c)
            Next
            Dim name As String = builder.ToString().Trim()
            If name.Length = 0 OrElse name.Length > MaxFamilyLength Then Return Nothing
            Return name
        End Function

        ''' <summary>CSS の文字列として引用する（\ と " をエスケープする）。</summary>
        Private Shared Function Quote(name As String) As String
            Return """" & name.Replace("\", "\\").Replace("""", "\""") & """"
        End Function

    End Class

End Namespace
