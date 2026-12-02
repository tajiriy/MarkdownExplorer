Imports System.Runtime.InteropServices
Imports Microsoft.Win32.SafeHandles

''' <summary>列挙に使う Win32 API（Unicode 版）。</summary>
Friend NotInheritable Class NativeMethods

    Private Sub New()
    End Sub

    Friend Const FILE_ATTRIBUTE_HIDDEN As Integer = &H2
    Friend Const FILE_ATTRIBUTE_SYSTEM As Integer = &H4
    Friend Const FILE_ATTRIBUTE_DIRECTORY As Integer = &H10
    Friend Const FILE_ATTRIBUTE_REPARSE_POINT As Integer = &H400
    Friend Const FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS As Integer = &H400000
    Friend Const FIND_FIRST_EX_LARGE_FETCH As Integer = 2
    Friend Const ERROR_FILE_NOT_FOUND As Integer = 2
    Friend Const ERROR_NO_MORE_FILES As Integer = 18

    ''' <summary>WIN32_FIND_DATAW の大きさ（バイト）。</summary>
    Friend Const FindDataSize As Integer = 592
    ''' <summary>WIN32_FIND_DATAW の各フィールドの位置（バイト）。</summary>
    Friend Const OffsetAttributes As Integer = 0
    Friend Const OffsetLastWriteTime As Integer = 20
    Friend Const OffsetSizeHigh As Integer = 28
    Friend Const OffsetSizeLow As Integer = 32
    Friend Const OffsetFileName As Integer = 44

    Friend Enum FINDEX_INFO_LEVELS As Integer
        FindExInfoStandard = 0
        FindExInfoBasic = 1
    End Enum

    Friend Enum FINDEX_SEARCH_OPS As Integer
        FindExSearchNameMatch = 0
    End Enum

    ''' <summary>
    ''' 結果は呼び出し側が確保したバッファ（<see cref="FindDataSize"/> バイト）に受け取る。
    ''' 構造体で受けると、呼び出しのたびに 8.3 形式の名前まで文字列に変換されて遅いため。
    ''' </summary>
    <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True, ExactSpelling:=True)>
    Friend Shared Function FindFirstFileExW(lpFileName As String,
                                            fInfoLevelId As FINDEX_INFO_LEVELS,
                                            lpFindFileData As IntPtr,
                                            fSearchOp As FINDEX_SEARCH_OPS,
                                            lpSearchFilter As IntPtr,
                                            dwAdditionalFlags As Integer) As SafeFindHandle
    End Function

    <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True, ExactSpelling:=True)>
    Friend Shared Function FindNextFileW(hFindFile As SafeFindHandle, lpFindFileData As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("kernel32.dll", SetLastError:=True, ExactSpelling:=True)>
    Friend Shared Function FindClose(hFindFile As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

End Class

''' <summary>FindFirstFileExW が返す検索ハンドル。</summary>
Friend NotInheritable Class SafeFindHandle
    Inherits SafeHandleZeroOrMinusOneIsInvalid

    Public Sub New()
        MyBase.New(True)
    End Sub

    Protected Overrides Function ReleaseHandle() As Boolean
        Return NativeMethods.FindClose(handle)
    End Function

End Class
