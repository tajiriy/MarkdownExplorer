Imports System.IO
Imports MarkdownExplorer.Core.Index

Namespace Platform

    ''' <summary>
    ''' ルートにするパスの種類を、OS から取ったドライブの種類と同期フォルダの一覧で判定する（02 §2.2、M1-100a。判定は Core の <see cref="RootClassifier"/>）。
    ''' ネットワークドライブの問い合わせは止まることがあるので、UI スレッドの外で呼ぶ。
    ''' </summary>
    Friend NotInheritable Class RootKinds

        Private Sub New()
        End Sub

        ''' <summary>path の種類（リムーバブル・光学・ドライブがない・パスが正しくないなど、ルートにできなければ Nothing）。</summary>
        Friend Shared Function Classify(path As String) As RootKind?
            Return RootClassifier.Classify(path, AddressOf DriveTypeOf, SyncedFolders())
        End Function

        ''' <summary>
        ''' ドライブの直下（<c>C:\</c>）の種類（分からなければ Unknown）。覚えている割り当て（今はつながっていないネットワークドライブ）は、
        ''' ドライブとしては見えなくても Network とする（02 §2.2。未接続のまま追加できるように）。
        ''' </summary>
        Private Shared Function DriveTypeOf(root As String) As DriveType
            Dim type As DriveType
            Try
                type = New DriveInfo(root).DriveType
            Catch ex As ArgumentException
                type = DriveType.Unknown
            End Try
            If (type = DriveType.NoRootDirectory OrElse type = DriveType.Unknown) AndAlso NetworkDriveNotation.RemoteNameOf(root.Substring(0, 2)) IsNot Nothing Then
                Return DriveType.Network
            End If
            Return type
        End Function

        ''' <summary>
        ''' メディアを入れ替えうるドライブ（リムーバブル・CD など）の直下か（ドライブの種類だけを見る。メディアは読まない。サイドバーのツリーで、
        ''' 前のメディアのフォルダを残さないため。M4-35a）。
        ''' </summary>
        Friend Shared Function IsRemovableMedia(root As String) As Boolean
            If root Is Nothing OrElse RootPath.IsUnc(root) OrElse root.Length < 3 Then Return False
            Try
                Dim type As DriveType = New DriveInfo(root.Substring(0, 3)).DriveType
                Return type = DriveType.Removable OrElse type = DriveType.CDRom
            Catch ex As ArgumentException
                Return False
            End Try
        End Function

        ''' <summary>
        ''' CD・DVD のドライブの直下か（ドライブの種類だけを見る。メディアは読まない。ドライブの一覧で空きを問い合わせない行。02 §5.7。M4-268）。
        ''' ドライブの種類は <c>GetDriveType</c>（ネットワークには問い合わせず、ふつう待たされない。<see cref="IsLocalFixed"/> と同じ）で見る。
        ''' </summary>
        Friend Shared Function IsOptical(root As String) As Boolean
            If root Is Nothing OrElse RootPath.IsUnc(root) OrElse root.Length < 3 Then Return False
            Try
                Return New DriveInfo(root.Substring(0, 3)).DriveType = DriveType.CDRom
            Catch ex As ArgumentException
                Return False
            End Try
        End Function

        ''' <summary>
        ''' ローカルの固定ドライブのパスか（ドライブの文字の種類だけを見る。<c>GetDriveType</c> なので、ネットワークには問い合わせず、ふつう待たされない）。
        ''' 「固定ドライブなら UI スレッドで触れてよい」の判定はここ 1 か所に置く（B-PF-08。M4-322）。固定ドライブの中にあるシンボリックリンク・ジャンクションの先
        ''' （NAS など）までは見ない（既知の限界。パスのすべての部分を読むと、判定が I/O になるため）。
        ''' </summary>
        Friend Shared Function IsLocalFixed(normalizedPath As String) As Boolean
            If normalizedPath Is Nothing OrElse RootPath.IsUnc(normalizedPath) OrElse normalizedPath.Length < 3 Then Return False
            Try
                Return New DriveInfo(normalizedPath.Substring(0, 3)).DriveType = DriveType.Fixed
            Catch ex As ArgumentException
                Return False
            End Try
        End Function

        ''' <summary>OneDrive の同期フォルダ（個人用・職場用。環境変数から）。</summary>
        Friend Shared Function SyncedFolders() As List(Of String)
            Dim result As New List(Of String)()
            For Each name As String In {"OneDrive", "OneDriveConsumer", "OneDriveCommercial"}
                Dim value As String = Environment.GetEnvironmentVariable(name)
                If Not String.IsNullOrEmpty(value) AndAlso Not result.Contains(value, StringComparer.OrdinalIgnoreCase) Then result.Add(value)
            Next
            Return result
        End Function

    End Class

End Namespace
