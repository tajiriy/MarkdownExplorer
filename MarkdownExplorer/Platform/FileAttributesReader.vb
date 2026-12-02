Imports System.ComponentModel
Imports System.IO
Imports System.Runtime.InteropServices
Imports MarkdownExplorer.Core.FileSystem

Namespace Platform

    ''' <summary>
    ''' 項目の属性を読む（ルートの接続確認。02 §2.7、M1-49）。長いパスに対応するため、<c>\\?\</c>（UNC は <c>\\?\UNC\</c>）を付けて
    ''' <c>GetFileAttributesExW</c> を呼ぶ（04 §4.3）。エラーは Win32 のエラー番号から、IFileAttributesReader の取り決めの例外にする
    ''' （列挙の Win32DirectoryEnumerator とそろえる。ドライブがない〔ERROR_INVALID_DRIVE〕も「見つからない」に含め、「フォルダがない」と「未接続」を確実に分ける）。
    ''' 切断したネットワークでは長く止まることがあるので、呼び出し側（Core の RootConnectionChecker）が専用のスレッドで呼ぶ。
    ''' </summary>
    Friend NotInheritable Class FileAttributesReader
        Implements IFileAttributesReader

        Private Const ERROR_FILE_NOT_FOUND As Integer = 2
        Private Const ERROR_PATH_NOT_FOUND As Integer = 3
        Private Const ERROR_ACCESS_DENIED As Integer = 5
        Private Const ERROR_INVALID_DRIVE As Integer = 15
        Private Const GetFileExInfoStandard As Integer = 0

        <StructLayout(LayoutKind.Sequential)>
        Private Structure WIN32_FILE_ATTRIBUTE_DATA
            Public dwFileAttributes As UInteger
            Public ftCreationTime As Long
            Public ftLastAccessTime As Long
            Public ftLastWriteTime As Long
            Public nFileSizeHigh As UInteger
            Public nFileSizeLow As UInteger
        End Structure

        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True, EntryPoint:="GetFileAttributesExW")>
        Private Shared Function GetFileAttributesEx(lpFileName As String, fInfoLevelId As Integer, ByRef lpFileInformation As WIN32_FILE_ATTRIBUTE_DATA) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        Public Function GetAttributes(path As String) As FileAttributes Implements IFileAttributesReader.GetAttributes
            Dim extended As String = LongPath.ToExtended(path)
            Dim data As New WIN32_FILE_ATTRIBUTE_DATA()
            If GetFileAttributesEx(extended, GetFileExInfoStandard, data) Then Return CType(CInt(data.dwFileAttributes And &H7FFFFFFFUI), FileAttributes)
            Throw ToException(Marshal.GetLastWin32Error(), path)
        End Function

        ''' <summary>Win32 のエラーを、呼び出し側が区別できる .NET の例外にする（IFileAttributesReader の取り決め）。</summary>
        Private Shared Function ToException(errorCode As Integer, path As String) As Exception
            Dim message As String = New Win32Exception(errorCode).Message & ": " & path
            Select Case errorCode
                Case ERROR_FILE_NOT_FOUND
                    Return New FileNotFoundException(message)
                Case ERROR_PATH_NOT_FOUND, ERROR_INVALID_DRIVE
                    Return New DirectoryNotFoundException(message)
                Case ERROR_ACCESS_DENIED
                    Return New UnauthorizedAccessException(message)
                Case Else
                    ' ネットワークのパス・共有が見つからない（53・67）など。未接続として扱う
                    Return New IOException(message, New Win32Exception(errorCode))
            End Select
        End Function

    End Class

End Namespace
