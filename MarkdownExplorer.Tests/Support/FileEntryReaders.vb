Imports System.IO
Imports MarkdownExplorer.Core.FileSystem

''' <summary>
''' 項目の情報は実際のファイルから読み、指定したパスだけ差し替える・属性を足す読み手（クラウドのみ・大きさの食い違い・リパースポイントの再現）。
''' あちこちのテストに写しで書かれていた <c>EntryReader</c> を 1 つにしたもの（RF-20。M4-338b）。<see cref="Replaced"/>・<see cref="ExtraAttributes"/> が空なら実物のまま。
''' </summary>
Friend NotInheritable Class DiskEntryReader
    Implements IFileEntryReader

    ''' <summary>このパスは、実物を読まずにこの項目を返す。</summary>
    Public ReadOnly Replaced As New Dictionary(Of String, FileEntry)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>このパスの属性には、実物の属性にこれを足す。</summary>
    Public ReadOnly ExtraAttributes As New Dictionary(Of String, FileAttributes)(StringComparer.OrdinalIgnoreCase)

    Public Function GetEntry(path As String) As FileEntry Implements IFileEntryReader.GetEntry
        Dim entry As FileEntry = Nothing
        If Replaced.TryGetValue(path, entry) Then Return entry
        If Directory.Exists(path) Then Return New FileEntry(System.IO.Path.GetFileName(path), FileAttributes.Directory, 0, DateTime.MinValue)
        Dim info As New FileInfo(path)
        If Not info.Exists Then Throw New FileNotFoundException("ない", path)
        Dim extra As FileAttributes = 0
        ExtraAttributes.TryGetValue(path, extra)
        Return New FileEntry(info.Name, info.Attributes Or extra, info.Length, info.LastWriteTimeUtc)
    End Function

End Class

''' <summary>本物の属性を読み、<see cref="CloudPath"/> だけをクラウドのみ（FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS）にして返す読み手。</summary>
Friend NotInheritable Class CloudEntryReader
    Implements IFileEntryReader

    Private ReadOnly _inner As IFileEntryReader = New MarkdownExplorer.Platform.FileAttributesReader()

    Public Property CloudPath As String

    Public Function GetEntry(path As String) As FileEntry Implements IFileEntryReader.GetEntry
        Dim entry As FileEntry = _inner.GetEntry(path)
        If Not String.Equals(path, CloudPath, StringComparison.OrdinalIgnoreCase) Then Return entry
        Return New FileEntry(entry.Name, entry.Attributes Or CType(&H400000, FileAttributes), entry.Size, entry.LastWriteTimeUtc)
    End Function

End Class
