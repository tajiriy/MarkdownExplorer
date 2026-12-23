Imports System.ComponentModel
Imports System.IO
Imports System.Runtime.InteropServices
Imports MarkdownExplorer.Core.FileSystem

Namespace Platform

    ''' <summary>
    ''' 項目の属性を読む（ルートの接続確認。02 §2.7、M1-49）。属性・サイズ・更新日時も読む（変更監視の反映。M1-52）。長いパスに対応するため、<c>\\?\</c>（UNC は <c>\\?\UNC\</c>）を付けて
    ''' <c>GetFileAttributesExW</c> を呼ぶ（04 §4.3）。エラーは Win32 のエラー番号から、IFileAttributesReader の取り決めの例外にする
    ''' （列挙の Win32DirectoryEnumerator とそろえる。ドライブがない〔ERROR_INVALID_DRIVE〕も「見つからない」に含め、「フォルダがない」と「未接続」を確実に分ける）。
    ''' 切断したネットワークでは長く止まることがあるので、呼び出し側（Core の RootConnectionChecker）が専用のスレッドで呼ぶ。
    ''' </summary>
    Friend NotInheritable Class FileAttributesReader
        Implements IFileAttributesReader, IFileEntryReader

        Private Const ERROR_FILE_NOT_FOUND As Integer = 2
        Private Const ERROR_PATH_NOT_FOUND As Integer = 3
        Private Const ERROR_ACCESS_DENIED As Integer = 5
        Private Const ERROR_INVALID_DRIVE As Integer = 15
        Private Const ERROR_INVALID_NAME As Integer = 123
        Private Const ERROR_BAD_PATHNAME As Integer = 161
        Private Const GetFileExInfoStandard As Integer = 0

        ' FILETIME は DWORD 2 つで、4 バイト境界に並ぶ（Long のまま 8 バイト境界にすると、日時とサイズの位置がずれる）
        <StructLayout(LayoutKind.Sequential, Pack:=4)>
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
            Return AttributesOf(Read(path))
        End Function

        ''' <summary>項目の情報（変更監視の反映。M1-52）。属性・サイズ・更新日時は、同じ GetFileAttributesExW で読む（中身は読まない）。</summary>
        Public Function GetEntry(path As String) As FileEntry Implements IFileEntryReader.GetEntry
            Dim data As WIN32_FILE_ATTRIBUTE_DATA = Read(path)
            Dim attributes As FileAttributes = AttributesOf(data)
            Dim name As String = FolderPath.GetName(path)
            ' 列挙（Win32DirectoryEnumerator）とそろえる: フォルダのサイズは 0、範囲外の日時は DateTime.MinValue
            Dim size As Long = If((attributes And FileAttributes.Directory) <> 0, 0L, (CLng(data.nFileSizeHigh) << 32) Or CLng(data.nFileSizeLow))
            Return New FileEntry(If(name, path), attributes, size, Win32DirectoryEnumerator.ToUtc(data.ftLastWriteTime))
        End Function

        Private Shared Function Read(path As String) As WIN32_FILE_ATTRIBUTE_DATA
            Dim extended As String = LongPath.ToExtended(path)
            Dim data As New WIN32_FILE_ATTRIBUTE_DATA()
            If GetFileAttributesEx(extended, GetFileExInfoStandard, data) Then Return data
            Throw ToException(Marshal.GetLastWin32Error(), path)
        End Function

        Private Shared Function AttributesOf(data As WIN32_FILE_ATTRIBUTE_DATA) As FileAttributes
            Return CType(CInt(data.dwFileAttributes And &H7FFFFFFFUI), FileAttributes)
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
                Case ERROR_INVALID_NAME, ERROR_BAD_PATHNAME
                    ' 名前・パスの形が正しくない（その名前のものは存在し得ない）。見つからないと同じ型で投げる（IOException の仲間なので、呼び出し元は
                    ' 今までどおり。LocationChecker はドライブ・共有に届くなら、リンク切れとして扱う）
                    Return New FileNotFoundException(message)
                Case Else
                    ' ネットワークのパス・共有が見つからない（53・67）など。未接続として扱う
                    Return New IOException(message, New Win32Exception(errorCode))
            End Select
        End Function

    End Class

End Namespace
