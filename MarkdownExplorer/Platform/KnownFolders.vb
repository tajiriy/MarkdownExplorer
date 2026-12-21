Imports System.Runtime.InteropServices

Namespace Platform

    ''' <summary>
    ''' OS の既知のフォルダ（デスクトップ・ダウンロード。サイドバーのドライブ／ネットワークの節の先頭。02 §4.1。M4-259）の場所。<c>SHGetKnownFolderPath</c> に
    ''' <c>KF_FLAG_DONT_VERIFY</c> を付けて取る（フォルダに触れず、登録された場所を返すだけなので、UI スレッドで呼んでよい。OneDrive などへ移していれば、
    ''' 移した先）。
    ''' </summary>
    Friend NotInheritable Class KnownFolders

        Private Sub New()
        End Sub

        <DllImport("shell32.dll", CharSet:=CharSet.Unicode, ExactSpelling:=True)>
        Private Shared Function SHGetKnownFolderPath(<MarshalAs(UnmanagedType.LPStruct)> rfid As Guid, dwFlags As UInteger, hToken As IntPtr,
                                                     ByRef ppszPath As IntPtr) As Integer
        End Function

        Private Const KF_FLAG_DONT_VERIFY As UInteger = &H4000UI

        ''' <summary>デスクトップ（FOLDERID_Desktop）。</summary>
        Friend Shared ReadOnly Desktop As New Guid("B4BFCC3A-DB2C-424C-B029-7FE99A87C641")

        ''' <summary>ダウンロード（FOLDERID_Downloads）。</summary>
        Friend Shared ReadOnly Downloads As New Guid("374DE290-123F-4565-9164-39C4925E467B")

        ''' <summary>既知のフォルダ id の場所（取れなければ Nothing。記録は呼び出し側）。</summary>
        Friend Shared Function PathOf(id As Guid) As String
            Dim buffer As IntPtr = IntPtr.Zero
            Try
                Dim result As Integer = SHGetKnownFolderPath(id, KF_FLAG_DONT_VERIFY, IntPtr.Zero, buffer)
                If result <> 0 OrElse buffer = IntPtr.Zero Then Return Nothing
                Dim path As String = Marshal.PtrToStringUni(buffer)
                Return If(String.IsNullOrEmpty(path), Nothing, path)
            Finally
                ' 失敗しても、渡された領域は呼び出し側が解放する（SHGetKnownFolderPath の決まり）
                If buffer <> IntPtr.Zero Then Marshal.FreeCoTaskMem(buffer)
            End Try
        End Function

    End Class

End Namespace
