Imports System.IO
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging

Namespace Platform

    ''' <summary>
    ''' 初回セットアップの候補にするドライブを、OS から集める（02 §2.2、M1-103。候補と既定のチェックは Core の <see cref="SetupCandidates"/> で決める）。
    ''' ネットワークドライブの確かめは止まることがあるので、UI スレッドの外で呼ぶ（つながるかは、ドライブごとに並べて確かめ、長くても数秒で打ち切る）。
    ''' </summary>
    Friend NotInheritable Class SetupDrives

        ''' <summary>ネットワークドライブがつながるかを待つ時間（これを過ぎたら未接続とみなす）。</summary>
        Private Shared ReadOnly NetworkCheckTimeout As TimeSpan = TimeSpan.FromSeconds(3)

        Private Sub New()
        End Sub

        Friend Shared Function Collect() As List(Of SetupDrive)
            Dim result As New List(Of SetupDrive)()
            Dim network As New List(Of String)()
            Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each drive As DriveInfo In DriveInfo.GetDrives()
                Dim root As String = drive.Name
                seen.Add(root)
                Select Case drive.DriveType
                    Case DriveType.Fixed
                        result.Add(New SetupDrive(root, DriveType.Fixed, StorageVolumes.BusOf(root.Substring(0, 2), PlatformLog.Current), IsReady(drive)))
                    Case DriveType.Network
                        network.Add(root)
                    Case Else
                        result.Add(New SetupDrive(root, drive.DriveType, DriveBus.Other, False))
                End Select
            Next
            ' 覚えている割り当てで、今はつながっていないもの（ドライブとして見えないことがある。WNet の問い合わせも待つことがあるので、下の確かめと一緒に打ち切る）
            Dim unlisted As List(Of String) = Enumerable.Range(AscW("A"c), 26).Select(Function(letter) ChrW(letter) & ":\").Where(Function(root) Not seen.Contains(root)).ToList()
            Dim remembered As Task(Of List(Of String)) = Task.Run(
                Function() unlisted.Where(Function(root) NetworkDriveNotation.RemoteNameOf(root.Substring(0, 2)) IsNot Nothing).ToList())
            ' つながっているネットワークドライブ（並べて確かめ、待ちきれなければ未接続とみなす。止まった共有の確かめは、打ち切った後も裏で終わるのを待つ）
            Dim checks As Dictionary(Of String, Task(Of Boolean)) = network.ToDictionary(Function(root) root, Function(root) Task.Run(Function() Directory.Exists(root)))
            Try
                Task.WaitAll(checks.Values.Cast(Of Task)().Concat({remembered}).ToArray(), NetworkCheckTimeout)
            Catch ex As AggregateException
                ' 確かめに失敗したドライブは、未接続とみなす（下で Status を見る）
                PlatformLog.Current.Write(LogLevel.Debug, "初回セットアップで、ネットワークドライブを確かめられなかった", ex)
            End Try
            For Each pair As KeyValuePair(Of String, Task(Of Boolean)) In checks
                Dim available As Boolean = pair.Value.Status = TaskStatus.RanToCompletion AndAlso pair.Value.Result
                result.Add(New SetupDrive(pair.Key, DriveType.Network, DriveBus.Other, available))
            Next
            If remembered.Status = TaskStatus.RanToCompletion Then
                For Each root As String In remembered.Result
                    result.Add(New SetupDrive(root, DriveType.Network, DriveBus.Other, False))
                Next
            End If
            Return result
        End Function

        Private Shared Function IsReady(drive As DriveInfo) As Boolean
            Try
                Return drive.IsReady
            Catch ex As IOException
                Return False
            End Try
        End Function

    End Class

End Namespace
