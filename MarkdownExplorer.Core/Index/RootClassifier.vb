Imports System.IO

Namespace Index

    ''' <summary>
    ''' ルートの種類を判定する（02 §2.2、M1-34）。ドライブの種類と同期フォルダの一覧は、呼び出し側（本体の Platform）が OS から取って渡す
    ''' （ネットワークドライブの問い合わせは止まることがあるので、UI スレッドの外で呼ぶ）。
    ''' </summary>
    Public NotInheritable Class RootClassifier

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 種類を判定する。UNC と割り当てたネットワークドライブはネットワーク、同期フォルダ（とその中）は同期フォルダ、
        ''' ローカル固定ドライブの直下はドライブ、それ以外はフォルダ。
        ''' ルートにできないもの（リムーバブル・光学ドライブ〔02 §2.2〕、ドライブがない・種類が分からない、パスが正しくない）は Nothing。
        ''' </summary>
        ''' <param name="driveTypeOf">ドライブの直下（<c>C:\</c>）の種類を返す。</param>
        ''' <param name="syncedFolders">OneDrive などの同期フォルダのパス。</param>
        Public Shared Function Classify(path As String, driveTypeOf As Func(Of String, DriveType), syncedFolders As IEnumerable(Of String)) As RootKind?
            If driveTypeOf Is Nothing Then Throw New ArgumentNullException(NameOf(driveTypeOf))
            Dim normalized As String = RootPath.Normalize(path)
            If normalized Is Nothing Then Return Nothing
            If RootPath.IsUnc(normalized) Then Return RootKind.Network
            Select Case driveTypeOf(normalized.Substring(0, 3))
                Case DriveType.Network
                    Return RootKind.Network
                Case DriveType.Fixed, DriveType.Ram
                    If syncedFolders IsNot Nothing Then
                        For Each synced As String In syncedFolders
                            If RootPath.IsSameOrInside(normalized, RootPath.Normalize(synced)) Then Return RootKind.Synced
                        Next
                    End If
                    Return If(RootPath.IsDriveRoot(normalized), RootKind.Drive, RootKind.Folder)
                Case Else
                    Return Nothing
            End Select
        End Function

    End Class

End Namespace
