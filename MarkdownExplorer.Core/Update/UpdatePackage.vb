Imports System.IO
Imports System.IO.Compression
Imports System.Reflection

Namespace Update

    ''' <summary>
    ''' ダウンロードした配布 zip の確かめと展開（02 §11.3 の 5。04 §10.1）。<c>release.ps1</c> の zip は、根にフォルダ <c>MarkdownExplorer-vX.Y.Z-win-x64/</c> が
    ''' 1 つだけあり、その中が配布物の中身。ほかの根の項目・展開先の外へ出るパス・必要なファイルがない zip は受け付けない。
    ''' </summary>
    Public NotInheritable Class UpdatePackage

        Private Sub New()
        End Sub

        ''' <summary>本体の exe の名前。</summary>
        Public Const MainExeName As String = "MarkdownExplorer.exe"

        ''' <summary>更新用の exe の名前（04 §10.1）。</summary>
        Public Const UpdaterExeName As String = "MarkdownExplorer.Updater.exe"

        ''' <summary>展開した中身の合計の上限（壊れた・細工された zip で、ディスクを埋めないため）。</summary>
        Public Const MaxExtractedBytes As Long = 1024L * 1024 * 1024

        ''' <summary>
        ''' zip の項目の名前（<see cref="ZipArchiveEntry.FullName"/>）を確かめる。問題がなければ Nothing、あればわけ。rootFolder は根のフォルダの名前
        ''' （<see cref="UpdateCheck.PackageFolderName"/>）。
        ''' </summary>
        Public Shared Function Validate(entryNames As IEnumerable(Of String), rootFolder As String) As String
            If entryNames Is Nothing Then Throw New ArgumentNullException(NameOf(entryNames))
            If String.IsNullOrEmpty(rootFolder) Then Throw New ArgumentException("根のフォルダの名前が空です。", NameOf(rootFolder))
            Dim files As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            Dim count As Integer = 0
            For Each entryName As String In entryNames
                count += 1
                Dim name As String = If(entryName, "").Replace("\"c, "/"c)
                Dim problem As String = CheckEntryName(name, rootFolder)
                If problem IsNot Nothing Then Return problem
                ' 大文字小文字だけ違う同じ名前の項目は、Windows では同じファイル（どちらを書くかが決まらない）
                If Not seen.Add(name.TrimEnd("/"c)) Then Return "zip に同じ名前（大文字小文字の違いを除く）の項目があります: " & name
                If Not name.EndsWith("/", StringComparison.Ordinal) Then files.Add(name.Substring(rootFolder.Length + 1))
            Next
            If count = 0 Then Return "zip が空です"
            For Each required As String In {MainExeName, UpdaterExeName}
                If Not files.Contains(required) Then Return "zip の " & rootFolder & " に " & required & " がありません"
            Next
            Return Nothing
        End Function

        ''' <summary>項目の名前 1 つを確かめる（区切りは「/」にそろえたもの）。</summary>
        Private Shared Function CheckEntryName(name As String, rootFolder As String) As String
            If name.Length = 0 Then Return "zip に名前のない項目があります"
            If name.StartsWith("/", StringComparison.Ordinal) OrElse name.IndexOf(":"c) >= 0 Then Return "zip に絶対パスの項目があります: " & name
            Dim segments As String() = name.TrimEnd("/"c).Split("/"c)
            For Each segment As String In segments
                If segment.Length = 0 OrElse segment = "." OrElse segment = ".." Then Return "zip に展開先の外へ出るパスの項目があります: " & name
                If segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 Then Return "zip にファイル名に使えない文字の項目があります: " & name
                ' 末尾の . と空白は Windows が除くので、別の名前に化ける。CON・NUL などの装置の名前は、書くとファイルにならない
                If segment.EndsWith(".", StringComparison.Ordinal) OrElse segment.EndsWith(" ", StringComparison.Ordinal) Then Return "zip にファイル名の末尾が . か空白の項目があります: " & name
                If IsReservedDeviceName(segment) Then Return "zip に Windows の装置の名前の項目があります: " & name
            Next
            If Not String.Equals(segments(0), rootFolder, StringComparison.OrdinalIgnoreCase) Then Return "zip の根に " & rootFolder & " 以外の項目があります: " & name
            If segments.Length = 1 AndAlso Not name.EndsWith("/", StringComparison.Ordinal) Then Return "zip の根に " & rootFolder & " という名前のファイルがあります"
            Return Nothing
        End Function

        ''' <summary>Windows の装置の名前（CON・PRN・AUX・NUL・COM1〜9・LPT1〜9。拡張子があっても同じ装置）か。</summary>
        Friend Shared Function IsReservedDeviceName(segment As String) As Boolean
            Dim dot As Integer = segment.IndexOf("."c)
            Dim stem As String = If(dot >= 0, segment.Substring(0, dot), segment).TrimEnd(" "c).ToUpperInvariant()
            Select Case stem
                Case "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$"
                    Return True
            End Select
            Return stem.Length = 4 AndAlso (stem.StartsWith("COM", StringComparison.Ordinal) OrElse stem.StartsWith("LPT", StringComparison.Ordinal)) AndAlso stem(3) >= "1"c AndAlso stem(3) <= "9"c
        End Function

        ''' <summary>
        ''' zip を destination に展開し、配布物の中身のフォルダ（destination\rootFolder）を返す。項目は先に <see cref="Validate"/> で確かめ、問題があれば
        ''' <see cref="InvalidDataException"/>（展開しない）。destination は、なければ作る（中身があれば <see cref="IOException"/>。前の残りと混ぜないため）。
        ''' 各項目は、書く前に展開先の中に収まることを確かめる。実際に書いた量の合計が <see cref="MaxExtractedBytes"/> を、項目ごとに申告の大きさを超えたら
        ''' <see cref="InvalidDataException"/>。展開の途中で失敗したら、展開先を消してから例外を返す（途中の中身を残さない）。
        ''' パスに <c>\\?\</c> は付けない（展開先は保存データの <c>update\</c> の下で、中身は配布物の決まった名前なので、260 文字を超えない。07 §1 の 310）。
        ''' </summary>
        Public Shared Function Extract(zipPath As String, destination As String, rootFolder As String) As String
            Return Extract(zipPath, destination, rootFolder, MaxExtractedBytes)
        End Function

        ''' <summary><see cref="Extract(String, String, String)"/> の、合計の上限を渡せる形（テストで上限を超える場合を作るため）。</summary>
        Friend Shared Function Extract(zipPath As String, destination As String, rootFolder As String, maxBytes As Long) As String
            If String.IsNullOrEmpty(zipPath) Then Throw New ArgumentException("zip のパスが空です。", NameOf(zipPath))
            If String.IsNullOrEmpty(destination) Then Throw New ArgumentException("展開先が空です。", NameOf(destination))
            Dim fullDestination As String = Path.GetFullPath(destination).TrimEnd("\"c)
            If Directory.Exists(fullDestination) AndAlso Directory.EnumerateFileSystemEntries(fullDestination).Any() Then
                Throw New IOException("展開先が空ではありません: " & fullDestination)
            End If
            Using stream As New FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read), archive As New ZipArchive(stream, ZipArchiveMode.Read)
                Dim problem As String = Validate(archive.Entries.Select(Function(entry) entry.FullName), rootFolder)
                If problem IsNot Nothing Then Throw New InvalidDataException(problem)
                Directory.CreateDirectory(fullDestination)
                Try
                    ExtractEntries(archive, fullDestination, maxBytes)
                Catch
                    ' 途中の中身を残さない（消せなければ、呼び出し側の片付けに任せる。例外は元のものを返す）
                    Try
                        Directory.Delete(fullDestination, True)
                    Catch cleanup As Exception When TypeOf cleanup Is IOException OrElse TypeOf cleanup Is UnauthorizedAccessException
                    End Try
                    Throw
                End Try
            End Using
            Return Path.Combine(fullDestination, rootFolder)
        End Function

        ''' <summary>項目を書く（書いた量を数え、合計の上限と項目ごとの申告の大きさを超えたら止める）。</summary>
        Private Shared Sub ExtractEntries(archive As ZipArchive, fullDestination As String, maxBytes As Long)
            Dim prefix As String = fullDestination & "\"
            Dim written As Long = 0
            Dim buffer(81919) As Byte
            For Each entry As ZipArchiveEntry In archive.Entries
                Dim target As String = Path.GetFullPath(Path.Combine(fullDestination, entry.FullName.Replace("/"c, "\"c)))
                If Not target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) Then Throw New InvalidDataException("zip に展開先の外へ出るパスの項目があります: " & entry.FullName)
                If entry.FullName.EndsWith("/", StringComparison.Ordinal) Then
                    Directory.CreateDirectory(target)
                    Continue For
                End If
                Directory.CreateDirectory(Path.GetDirectoryName(target))
                Dim entryWritten As Long = 0
                Using source As Stream = entry.Open(), output As New FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None)
                    Do
                        Dim read As Integer = source.Read(buffer, 0, buffer.Length)
                        If read <= 0 Then Exit Do
                        entryWritten += read
                        written += read
                        If entryWritten > entry.Length Then Throw New InvalidDataException("zip の項目が申告の大きさを超えています: " & entry.FullName)
                        If written > maxBytes Then Throw New InvalidDataException("zip の中身が大きすぎます")
                        output.Write(buffer, 0, read)
                    Loop
                End Using
            Next
        End Sub

        ''' <summary>展開した中身の <see cref="MainExeName"/> の版（<c>AssemblyVersion</c>）。読めない（ない・.NET のアセンブリでない）ときは Nothing。</summary>
        Public Shared Function ReadMainExeVersion(packageRoot As String) As Version
            Dim exe As String = Path.Combine(packageRoot, MainExeName)
            If Not File.Exists(exe) Then Return Nothing
            Try
                Return AssemblyName.GetAssemblyName(exe).Version
            Catch ex As Exception When TypeOf ex Is BadImageFormatException OrElse TypeOf ex Is FileLoadException OrElse TypeOf ex Is IOException OrElse
                                       TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is Security.SecurityException
                Return Nothing
            End Try
        End Function

    End Class

End Namespace
