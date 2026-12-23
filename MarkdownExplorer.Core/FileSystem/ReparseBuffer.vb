Imports System.Text

Namespace FileSystem

    ''' <summary>
    ''' 再解析ポイントのデータ（<c>FSCTL_GET_REPARSE_POINT</c> が返す <c>REPARSE_DATA_BUFFER</c>）から、シンボリックリンク・ジャンクションの指す先を読む
    ''' （04 §7.1。M4-288）。ほかのタグ（OneDrive などのクラウドの再解析ポイント）はリンクではないので <see cref="LinkProbeResult.Plain"/>。
    ''' </summary>
    Public NotInheritable Class ReparseBuffer

        Private Sub New()
        End Sub

        Public Const SymbolicLinkTag As UInteger = &HA000000CUI
        Public Const MountPointTag As UInteger = &HA0000003UI

        ''' <summary>buffer の先頭 length バイトを読む。壊れている（短い・範囲外）ときは <see cref="LinkProbeResult.Unavailable"/>。</summary>
        Public Shared Function Parse(buffer As Byte(), length As Integer) As LinkProbeResult
            If buffer Is Nothing OrElse length < 8 OrElse length > buffer.Length Then Return LinkProbeResult.Unavailable
            Dim tag As UInteger = BitConverter.ToUInt32(buffer, 0)
            Dim pathStart As Integer
            Dim isRelative As Boolean = False
            If tag = SymbolicLinkTag Then
                If length < 20 Then Return LinkProbeResult.Unavailable
                pathStart = 20
                isRelative = (BitConverter.ToUInt32(buffer, 16) And 1UI) <> 0UI
            ElseIf tag = MountPointTag Then
                If length < 16 Then Return LinkProbeResult.Unavailable
                pathStart = 16
            Else
                Return LinkProbeResult.Plain
            End If
            Dim offset As Integer = BitConverter.ToUInt16(buffer, 8)
            Dim size As Integer = BitConverter.ToUInt16(buffer, 10)
            If size = 0 OrElse size Mod 2 <> 0 OrElse pathStart + offset + size > length Then Return LinkProbeResult.Unavailable
            Dim name As String = Encoding.Unicode.GetString(buffer, pathStart + offset, size)
            Return LinkProbeResult.ToLink(Clean(name), isRelative)
        End Function

        ''' <summary>置換名から <c>\??\</c>（NT のパスの印）を外す。<c>UNC\server\share</c> は <c>\\server\share</c> にする。</summary>
        Friend Shared Function Clean(name As String) As String
            Dim result As String = name
            If result.StartsWith("\??\", StringComparison.Ordinal) OrElse result.StartsWith("\\?\", StringComparison.Ordinal) Then result = result.Substring(4)
            If result.StartsWith("UNC\", StringComparison.OrdinalIgnoreCase) Then result = "\\" & result.Substring(4)
            Return result
        End Function

    End Class

End Namespace
