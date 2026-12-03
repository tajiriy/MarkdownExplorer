Imports System.IO

Namespace Index

    ''' <summary>固定ドライブのつなぎ方（ディスクのバスの種類から。初回セットアップの既定のチェック）。</summary>
    Public Enum DriveBus
        ''' <summary>内蔵（SATA・NVMe・SAS など）。</summary>
        Internal
        ''' <summary>USB でつながったディスク。</summary>
        Usb
        ''' <summary>分からない・仮想ドライブ（クラウドのドライブ・暗号化ボリュームなど）・そのほかの外付け。</summary>
        Other
    End Enum

    ''' <summary>初回セットアップに渡すドライブ 1 つ（本体の Platform が OS から集める。02 §2.2、M1-103）。</summary>
    Public NotInheritable Class SetupDrive

        Public Sub New(root As String, type As DriveType, bus As DriveBus, isAvailable As Boolean)
            Me.Root = root
            Me.Type = type
            Me.Bus = bus
            Me.IsAvailable = isAvailable
        End Sub

        ''' <summary>ドライブの直下（<c>C:\</c>）。</summary>
        Public ReadOnly Property Root As String

        Public ReadOnly Property Type As DriveType

        ''' <summary>固定ドライブのつなぎ方（ネットワークドライブなどでは使わない）。</summary>
        Public ReadOnly Property Bus As DriveBus

        ''' <summary>使える（固定ドライブは準備ができている、ネットワークドライブはつながっている）。</summary>
        Public ReadOnly Property IsAvailable As Boolean

    End Class

    ''' <summary>初回セットアップの候補 1 つ（02 §2.2）。</summary>
    Public NotInheritable Class SetupCandidate

        Public Sub New(path As String, kind As RootKind, isDefault As Boolean, note As String)
            Me.Path = path
            Me.Kind = kind
            Me.IsDefault = isDefault
            Me.Note = If(note, "")
        End Sub

        ''' <summary>ルートのパス（そろえた形）。</summary>
        Public ReadOnly Property Path As String

        Public ReadOnly Property Kind As RootKind

        ''' <summary>既定でチェックを付ける。</summary>
        Public ReadOnly Property IsDefault As Boolean

        ''' <summary>添える言葉（「USB 接続」「未接続」「OneDrive」。なければ空）。</summary>
        Public ReadOnly Property Note As String

        ''' <summary>ルートにする（種類ごとの既定値。<see cref="IndexRoot.Create"/>）。</summary>
        Public Function ToRoot() As IndexRoot
            Return IndexRoot.Create(Path, Kind)
        End Function

    End Class

    ''' <summary>
    ''' 初回セットアップの候補を決める（02 §2.2、M1-103）。ローカルの固定ドライブ・割り当てたネットワークドライブ・OneDrive の同期フォルダを、
    ''' ドライブの文字の順、その後に同期フォルダの順で並べる。既定のチェックは、内蔵の固定ドライブと OneDrive は ON、USB でつながった固定ドライブ・
    ''' 内蔵か分からない固定ドライブ（クラウドの仮想ドライブなど）とネットワークドライブは OFF（未接続なら「未接続」と添える）。準備のできていない固定ドライブ（ロックされたものなど）と、リムーバブル・光学などの
    ''' ドライブは出さない（索引の対象外）。
    ''' </summary>
    Public NotInheritable Class SetupCandidates

        Private Sub New()
        End Sub

        ''' <param name="drives">OS のドライブ（Platform が集める）。</param>
        ''' <param name="syncedFolders">OneDrive の同期フォルダのうち、あるもの。</param>
        Public Shared Function Build(drives As IEnumerable(Of SetupDrive), syncedFolders As IEnumerable(Of String)) As List(Of SetupCandidate)
            Dim result As New List(Of SetupCandidate)()
            Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            If drives IsNot Nothing Then
                For Each drive As SetupDrive In drives.Where(Function(item) item IsNot Nothing).OrderBy(Function(item) item.Root, StringComparer.OrdinalIgnoreCase)
                    Dim path As String = RootPath.Normalize(drive.Root)
                    If path Is Nothing OrElse Not RootPath.IsDriveRoot(path) OrElse Not seen.Add(path) Then Continue For
                    Select Case drive.Type
                        Case DriveType.Fixed
                            If Not drive.IsAvailable Then Continue For
                            Select Case drive.Bus
                                Case DriveBus.Internal
                                    result.Add(New SetupCandidate(path, RootKind.Drive, True, ""))
                                Case DriveBus.Usb
                                    result.Add(New SetupCandidate(path, RootKind.Drive, False, "USB 接続"))
                                Case Else
                                    result.Add(New SetupCandidate(path, RootKind.Drive, False, "内蔵でないドライブ"))
                            End Select
                        Case DriveType.Network
                            result.Add(New SetupCandidate(path, RootKind.Network, False, If(drive.IsAvailable, "", "未接続")))
                    End Select
                Next
            End If
            If syncedFolders IsNot Nothing Then
                For Each folder As String In syncedFolders
                    Dim path As String = RootPath.Normalize(folder)
                    If path Is Nothing OrElse Not seen.Add(path) Then Continue For
                    result.Add(New SetupCandidate(path, RootKind.Synced, True, "OneDrive"))
                Next
            End If
            Return result
        End Function

    End Class

End Namespace
