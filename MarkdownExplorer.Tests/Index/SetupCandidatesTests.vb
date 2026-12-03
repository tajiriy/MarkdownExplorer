Imports System.IO
Imports MarkdownExplorer.Core.Index
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class SetupCandidatesTests

    ''' <summary>
    ''' 候補と既定のチェック（02 §2.2）: 内蔵の固定ドライブと OneDrive は ON、USB・内蔵か分からない（仮想など）固定ドライブとネットワークドライブは OFF（未接続なら添える）。
    ''' 準備のできていない固定ドライブ、リムーバブル・光学のドライブは出さない。ドライブの文字の順、その後に同期フォルダ。
    ''' </summary>
    <TestMethod>
    Public Sub BuildsCandidatesWithDefaults()
        Dim drives As SetupDrive() = {
            New SetupDrive("Z:\", DriveType.Network, DriveBus.Other, False),
            New SetupDrive("D:\", DriveType.Fixed, DriveBus.Usb, True),
            New SetupDrive("C:\", DriveType.Fixed, DriveBus.Internal, True),
            New SetupDrive("E:\", DriveType.Removable, DriveBus.Usb, True),
            New SetupDrive("F:\", DriveType.CDRom, DriveBus.Other, True),
            New SetupDrive("G:\", DriveType.Fixed, DriveBus.Internal, False),
            New SetupDrive("H:\", DriveType.Fixed, DriveBus.Other, True),
            New SetupDrive("Y:\", DriveType.Network, DriveBus.Other, True)}
        Dim candidates As List(Of SetupCandidate) = SetupCandidates.Build(drives, {"C:\Users\me\OneDrive", "c:\users\me\onedrive\"})
        Assert.AreEqual("C:\|Drive|True|;D:\|Drive|False|USB 接続;H:\|Drive|False|内蔵でないドライブ;Y:\|Network|False|;Z:\|Network|False|未接続;C:\Users\me\OneDrive|Synced|True|OneDrive",
                        String.Join(";", candidates.Select(Function(item) String.Join("|", item.Path, item.Kind, item.IsDefault, item.Note))))
    End Sub

    ''' <summary>ルートにするときは、種類ごとの既定値を使う（ネットワークは 24 時間ごと・監視しない）。</summary>
    <TestMethod>
    Public Sub CreatesRootsWithKindDefaults()
        Dim network As IndexRoot = New SetupCandidate("Z:\", RootKind.Network, False, "").ToRoot()
        Assert.AreEqual("Z:\", network.Path)
        Assert.AreEqual(RootKind.Network, network.Kind)
        Assert.IsFalse(network.Watch)
        Assert.AreEqual(RescanPolicy.Interval, network.Rescan)
        Assert.IsTrue(New SetupCandidate("C:\", RootKind.Drive, True, "").ToRoot().Watch)
        Assert.AreEqual(0, SetupCandidates.Build(Nothing, Nothing).Count)
    End Sub

End Class
