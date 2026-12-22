Imports System.ComponentModel
Imports System.IO
Imports System.Runtime.InteropServices
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.Win32.SafeHandles

Namespace Platform

    ''' <summary>
    ''' 「インターネットから来た」印（ダウンロードしたファイルに付く代替データストリーム <c>Zone.Identifier</c>）を、zip から取り出したファイルへ写す
    ''' （02 §5.6。04 §15。M4-108。標準エクスプローラと同じ。開くときに OS が確かめを出す）。.NET Framework の FileStream はストリームの名前（<c>:</c>）を
    ''' 受け付けないので、<c>CreateFileW</c> で開く。ファイルに触れるので、UI スレッドから呼ばない。
    ''' </summary>
    Friend NotInheritable Class ZoneIdentifier

        Private Sub New()
        End Sub

        ''' <summary>印のストリームの名前（ファイルのパスの後ろに付ける）。</summary>
        Private Const StreamSuffix As String = ":Zone.Identifier"

        ''' <summary>読む印の大きさの上限（ふつうは数百バイト。これより大きい印は壊れているとみなして写さない）。</summary>
        Private Const MaxBytes As Integer = 64 * 1024

        Private Const GENERIC_READ As UInteger = &H80000000UI
        Private Const GENERIC_WRITE As UInteger = &H40000000UI
        Private Const FILE_SHARE_ALL As UInteger = &H7UI
        Private Const OPEN_EXISTING As UInteger = 3UI
        Private Const CREATE_ALWAYS As UInteger = 2UI
        Private Const FILE_ATTRIBUTE_NORMAL As UInteger = &H80UI

        ''' <summary>ボリュームの機能: 名前付きストリーム（代替データストリーム）を持てる。</summary>
        Private Const FILE_NAMED_STREAMS As UInteger = &H40000UI

        Private Const ERROR_FILE_NOT_FOUND As Integer = 2
        Private Const ERROR_PATH_NOT_FOUND As Integer = 3
        Private Const ERROR_NOT_SUPPORTED As Integer = 50
        Private Const ERROR_INVALID_PARAMETER As Integer = 87
        Private Const ERROR_INVALID_NAME As Integer = 123

        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True)>
        Private Shared Function CreateFileW(fileName As String, desiredAccess As UInteger, shareMode As UInteger, securityAttributes As IntPtr,
                                            creationDisposition As UInteger, flagsAndAttributes As UInteger, templateFile As IntPtr) As SafeFileHandle
        End Function

        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True, EntryPoint:="GetVolumeInformationW")>
        Private Shared Function GetVolumeInformation(rootPathName As String, volumeNameBuffer As Text.StringBuilder, volumeNameSize As UInteger, ByRef volumeSerialNumber As UInteger,
                                                     ByRef maximumComponentLength As UInteger, ByRef fileSystemFlags As UInteger, fileSystemNameBuffer As Text.StringBuilder,
                                                     fileSystemNameSize As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        ''' <summary>
        ''' path のボリュームが、名前付きストリーム（代替データストリーム）を持てるか。持てないと分かったときだけ False（NAS・FAT など。エラー番号を決め打ちして
        ''' 「印がない」と見分けると、ほかの番号を返す共有で、その共有の zip がすべて失敗する。B-ZP-09）。ボリュームの情報を読めなければ（形の違うパス・切断など）、
        ''' True として、開いたときのエラーで見分ける。
        ''' </summary>
        Friend Shared Function SupportsNamedStreams(path As String) As Boolean
            Dim root As String
            Try
                root = Core.FileSystem.LongPath.ToNormal(path)
                root = IO.Path.GetPathRoot(root)
            Catch ex As ArgumentException
                Return True
            End Try
            If String.IsNullOrEmpty(root) Then Return True
            If Not root.EndsWith("\", StringComparison.Ordinal) Then root &= "\"
            Dim serial As UInteger
            Dim maximum As UInteger
            Dim flags As UInteger
            If Not GetVolumeInformation(root, Nothing, 0UI, serial, maximum, flags, Nothing, 0UI) Then Return True
            Return (flags And FILE_NAMED_STREAMS) <> 0
        End Function

        ''' <summary>
        ''' source（zip）に印があれば、destination（取り出したファイル）へ写す（<see cref="Core.Archives.ZipCache"/> の取り出した後の口）。source に印がない・
        ''' 代替データストリームのないファイルシステム（FAT など）なら何もしない。印を読めない（アクセス拒否・切断など）・書けないときは <see cref="IOException"/>
        ''' （取り出したファイルは、呼び出し側が消す。印のないまま使わせない）。
        ''' </summary>
        Friend Shared Sub CopyMark(source As String, destination As String)
            Dim mark As Byte() = ReadMark(source)
            If mark Is Nothing Then Return
            WriteMark(destination, mark)
        End Sub

        ''' <summary>path の印の中身（ない・写さないなら Nothing）。</summary>
        Friend Shared Function ReadMark(path As String) As Byte()
            ' 代替データストリームを持てないボリュームには、印がない（NAS などで、エラー番号の違いに頼らない。B-ZP-09）
            If Not SupportsNamedStreams(path) Then Return Nothing
            Using handle As SafeFileHandle = CreateFileW(LongPath.ToExtended(path) & StreamSuffix, GENERIC_READ, FILE_SHARE_ALL, IntPtr.Zero, OPEN_EXISTING,
                                                         FILE_ATTRIBUTE_NORMAL, IntPtr.Zero)
                If handle.IsInvalid Then
                    Dim code As Integer = Marshal.GetLastWin32Error()
                    Select Case code
                        Case ERROR_FILE_NOT_FOUND, ERROR_PATH_NOT_FOUND, ERROR_NOT_SUPPORTED, ERROR_INVALID_PARAMETER, ERROR_INVALID_NAME
                            ' 印がない・ストリームを持てないファイルシステム
                            Return Nothing
                    End Select
                    Throw New IOException("「インターネットから来た」印を読めません: " & path & "（" & New Win32Exception(code).Message & "）", New Win32Exception(code))
                End If
                Using stream As New FileStream(handle, FileAccess.Read)
                    If stream.Length > MaxBytes Then Throw New IOException("「インターネットから来た」印が大きすぎます: " & path)
                    Dim bytes(CInt(stream.Length) - 1) As Byte
                    Dim offset As Integer = 0
                    While offset < bytes.Length
                        Dim received As Integer = stream.Read(bytes, offset, bytes.Length - offset)
                        If received = 0 Then Exit While
                        offset += received
                    End While
                    If offset < bytes.Length Then ReDim Preserve bytes(offset - 1)
                    Return bytes
                End Using
            End Using
        End Function

        ''' <summary>path に印 mark を書く（あれば置き換える）。書けなければ <see cref="IOException"/>。</summary>
        Friend Shared Sub WriteMark(path As String, mark As Byte())
            Using handle As SafeFileHandle = CreateFileW(LongPath.ToExtended(path) & StreamSuffix, GENERIC_WRITE, 0UI, IntPtr.Zero, CREATE_ALWAYS,
                                                         FILE_ATTRIBUTE_NORMAL, IntPtr.Zero)
                If handle.IsInvalid Then
                    Dim code As Integer = Marshal.GetLastWin32Error()
                    Throw New IOException("「インターネットから来た」印を書けません: " & path & "（" & New Win32Exception(code).Message & "）", New Win32Exception(code))
                End If
                Using stream As New FileStream(handle, FileAccess.Write)
                    stream.Write(mark, 0, mark.Length)
                End Using
            End Using
        End Sub

    End Class

End Namespace
