Imports System.IO
Imports System.Runtime.InteropServices
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports ComTypes = System.Runtime.InteropServices.ComTypes

Namespace Platform

    ''' <summary>ドロップ・貼り付けの中身の種類（<see cref="DropPayload"/>）。</summary>
    Friend Enum DropPayloadKind
        ''' <summary>受け取れるものがない。</summary>
        None
        ''' <summary>ファイル・フォルダのパス（<c>CF_HDROP</c>）。</summary>
        Files
        ''' <summary>実体のないもの（<c>FileGroupDescriptorW</c> + <c>FileContents</c>。メール・添付ファイル・ブラウザの画像など）。</summary>
        Virtual
        ''' <summary>名前のない画像（<c>PNG</c>・ビットマップ）。</summary>
        Image
    End Enum

    ''' <summary>
    ''' アプリへのドロップ・貼り付けの中身（02 §5.4 の「アプリへのドロップ」。04 §9。M4-155。技術検証 T12）。形は、ファイルのパス（<c>CF_HDROP</c>）→
    ''' 実体のないもの（<c>FileGroupDescriptorW</c>、なければ ANSI の <c>FileGroupDescriptor</c>）→ 画像（<c>PNG</c>→<c>CF_DIBV5</c>→<c>CF_DIB</c>）の順に選ぶ。
    ''' 実体のないものは、元のアプリが落とした間にしか渡さないことがあるので、DragDrop・貼り付けの中で UI スレッドから <see cref="WriteVirtual"/> で一時フォルダへ
    ''' 書き出す（04 §14。07 §1 の 408）。中身（<c>FileContents</c>）は <c>lindex</c> で 1 つずつ求め、<c>TYMED_HGLOBAL</c>・<c>TYMED_ISTREAM</c>・
    ''' <c>TYMED_ISTORAGE</c>（Outlook のメール。複合ファイルを作って写す）のどれでも受ける。
    ''' </summary>
    Friend NotInheritable Class DropPayload

        Private Const FileGroupDescriptorWFormat As String = "FileGroupDescriptorW"
        Private Const FileGroupDescriptorFormat As String = "FileGroupDescriptor"
        Private Const FileContentsFormat As String = "FileContents"
        Private Const PngFormat As String = "PNG"
        Private Const CF_DIB As Short = 8
        Private Const CF_DIBV5 As Short = 17

        Private Shared ReadOnly NoneInstance As New DropPayload(DropPayloadKind.None, Nothing, Array.Empty(Of String)(), Array.Empty(Of DroppedEntry)())

        Private ReadOnly _data As IDataObject

        Private Sub New(kind As DropPayloadKind, data As IDataObject, paths As IReadOnlyList(Of String), entries As IReadOnlyList(Of DroppedEntry))
            Me.Kind = kind
            _data = data
            Me.Paths = paths
            Me.Entries = entries
            HasText = data IsNot Nothing AndAlso data.GetDataPresent(DataFormats.UnicodeText, False)
        End Sub

        ''' <summary>
        ''' 文字（<c>CF_UNICODETEXT</c>）もあるか。貼り付けでは、文字もある画像は画像として扱わない（Excel のセルのコピーなど。02 §5.4。07 §1 の 419）。
        ''' </summary>
        Friend ReadOnly Property HasText As Boolean

        ''' <summary>受け取れるものがない中身（調べられなかったときに使う）。</summary>
        Friend Shared ReadOnly Property Empty As DropPayload
            Get
                Return NoneInstance
            End Get
        End Property

        ''' <summary>中身の種類。</summary>
        Friend ReadOnly Property Kind As DropPayloadKind

        ''' <summary>ファイル・フォルダのパス（<see cref="DropPayloadKind.Files"/> のとき。元のアプリの形のまま）。ほかは空。</summary>
        Friend ReadOnly Property Paths As IReadOnlyList(Of String)

        ''' <summary>実体のないもの（<see cref="DropPayloadKind.Virtual"/> のとき）。ほかは空。</summary>
        Friend ReadOnly Property Entries As IReadOnlyList(Of DroppedEntry)

        ''' <summary>実体のないもの entries を持つ中身を作る（単体テストが、元のアプリの代わりの data で <see cref="WriteVirtual"/> を確かめるため）。</summary>
        Friend Shared Function ForVirtual(data As IDataObject, entries As IReadOnlyList(Of DroppedEntry)) As DropPayload
            If data Is Nothing Then Throw New ArgumentNullException(NameOf(data))
            If entries Is Nothing Then Throw New ArgumentNullException(NameOf(entries))
            Return New DropPayload(DropPayloadKind.Virtual, data, Array.Empty(Of String)(), entries)
        End Function

        ''' <summary>
        ''' data の中身を調べる（DragEnter・貼り付けで、UI スレッドから。ファイルには触れない。読むのはパスの一覧・実体のないものの名前の一覧と、形があるか
        ''' だけ）。受け取れるものがなければ <see cref="DropPayloadKind.None"/>。元のアプリが応えなければ <see cref="ExternalException"/>。
        ''' </summary>
        Friend Shared Function Inspect(data As IDataObject) As DropPayload
            If data Is Nothing Then Return NoneInstance
            If data.GetDataPresent(DataFormats.FileDrop, False) Then
                Dim files As String() = TryCast(data.GetData(DataFormats.FileDrop, False), String())
                If files IsNot Nothing AndAlso files.Length > 0 Then Return New DropPayload(DropPayloadKind.Files, data, files, Array.Empty(Of DroppedEntry)())
            End If
            If TypeOf data Is ComTypes.IDataObject Then
                Dim entries As List(Of DroppedEntry) = Nothing
                If data.GetDataPresent(FileGroupDescriptorWFormat, False) Then
                    entries = ReadDescriptor(data, FileGroupDescriptorWFormat, Nothing)
                ElseIf data.GetDataPresent(FileGroupDescriptorFormat, False) Then
                    entries = ReadDescriptor(data, FileGroupDescriptorFormat, Text.Encoding.Default)
                End If
                If entries IsNot Nothing AndAlso entries.Count > 0 AndAlso data.GetDataPresent(FileContentsFormat, False) Then
                    Return New DropPayload(DropPayloadKind.Virtual, data, Array.Empty(Of String)(), entries)
                End If
                If data.GetDataPresent(PngFormat, False) OrElse data.GetDataPresent(DataFormats.Dib, False) OrElse
                   HasFormat(DirectCast(data, ComTypes.IDataObject), CF_DIBV5) Then
                    Return New DropPayload(DropPayloadKind.Image, data, Array.Empty(Of String)(), Array.Empty(Of DroppedEntry)())
                End If
            End If
            Return NoneInstance
        End Function

        ''' <summary>
        ''' data に、ファイルのないときに貼り付けられる形（実体のないもの〔名前の一覧と中身〕か、文字のない画像）があるか（空いた所のメニューの「貼り付け」を
        ''' 選べるか。M4-157）。形があるかだけを見て、中身は読まない（メニューを開くたびに元のアプリを待たない）。元のアプリが応えなければ
        ''' <see cref="ExternalException"/>。
        ''' </summary>
        Friend Shared Function HasReceivableFormat(data As IDataObject) As Boolean
            If data Is Nothing OrElse TypeOf data IsNot ComTypes.IDataObject Then Return False
            If (data.GetDataPresent(FileGroupDescriptorWFormat, False) OrElse data.GetDataPresent(FileGroupDescriptorFormat, False)) AndAlso
               data.GetDataPresent(FileContentsFormat, False) Then Return True
            If data.GetDataPresent(DataFormats.UnicodeText, False) Then Return False
            Return data.GetDataPresent(PngFormat, False) OrElse data.GetDataPresent(DataFormats.Dib, False) OrElse
                   HasFormat(DirectCast(data, ComTypes.IDataObject), CF_DIBV5)
        End Function

        ''' <summary>名前の一覧の形（<c>FileGroupDescriptorW</c> など）を読む（ansi は ANSI の形の文字コード。読めなければ Nothing）。</summary>
        Private Shared Function ReadDescriptor(data As IDataObject, format As String, ansi As Text.Encoding) As List(Of DroppedEntry)
            Dim bytes As Byte() = ToBytes(data.GetData(format, False))
            Return If(bytes Is Nothing, Nothing, DroppedNames.ParseDescriptor(bytes, ansi))
        End Function

        ''' <summary>WinForms が渡す値（MemoryStream・Stream・Byte()）の中身。</summary>
        Private Shared Function ToBytes(value As Object) As Byte()
            Dim memory As MemoryStream = TryCast(value, MemoryStream)
            If memory IsNot Nothing Then Return memory.ToArray()
            Dim stream As Stream = TryCast(value, Stream)
            If stream IsNot Nothing Then
                Using copy As New MemoryStream()
                    If stream.CanSeek Then stream.Position = 0
                    stream.CopyTo(copy)
                    Return copy.ToArray()
                End Using
            End If
            Return TryCast(value, Byte())
        End Function

        ''' <summary>書き出すパスの長さの上限（MAX_PATH の 260 から終わりの NUL を除く。シェルのコピーが長いパスを受けないことがあるため。02 §5.4）。</summary>
        Private Const MaxTempPath As Integer = 259

        ''' <summary>
        ''' 実体のないものを folder（一時フォルダ。なければ作る）へ書き出す（UI スレッドから、DragDrop・貼り付けの中で呼ぶ。02 §5.4。04 §14）。名前は
        ''' <see cref="DroppedNames.ToRelativePath"/> で整え、入る先の外を指す名前の項目は落とさない。1 回の中で同じ名前のファイルが重なれば「 (2)」…を
        ''' 付け、フルパスが 259 文字を超える名前は縮める。「&lt;名前&gt;:Zone.Identifier」の項目は、その項目の「インターネットから来た」印として書く。
        ''' 想定内の失敗（元のアプリが中身を渡さない・書けない）は項目ごとにログに残して飛ばす。書き出す前に、項目の数と、元のアプリが渡した大きさの合計を、
        ''' 上限と書き出す先の空きに比べ、超えるなら何も書かずに <see cref="IOException"/>（知らせの文が Message。S-24。M4-323）。書きながらも合計を数え、
        ''' 上限を超える項目は失敗にする。「インターネットから来た」印を書けなかった項目は、印のないまま使わせないよう、書いたファイルを消して失敗にする。
        ''' </summary>
        Friend Function WriteVirtual(folder As String, log As ILog) As VirtualWriteResult
            If Kind <> DropPayloadKind.Virtual Then Throw New InvalidOperationException("実体のないものがない")
            If log Is Nothing Then Throw New ArgumentNullException(NameOf(log))
            Dim result As New VirtualWriteResult()
            Dim root As String = folder.TrimEnd("\"c)
            Directory.CreateDirectory(LongPath.ToExtended(root))
            Dim declared As Long = 0
            For Each entry As DroppedEntry In Entries
                If entry.Size.HasValue AndAlso entry.Size.Value > 0 Then declared = If(declared > Long.MaxValue - entry.Size.Value, Long.MaxValue, declared + entry.Size.Value)
            Next
            Dim problem As VirtualDropProblem = VirtualDropLimits.Check(Entries.Count, declared, FreeSpaceOf(root))
            If problem <> VirtualDropProblem.None Then
                log.Write(LogLevel.Warning, "受け取る実体のないものが上限を超えるので書き出さない（" & problem.ToString() & "。" & Entries.Count.ToString(Globalization.CultureInfo.InvariantCulture) &
                          " 件、" & declared.ToString(Globalization.CultureInfo.InvariantCulture) & " バイト）")
                Throw New IOException(VirtualDropLimits.Describe(problem))
            End If
            Dim totalWritten As Long = 0
            Dim com As ComTypes.IDataObject = DirectCast(_data, ComTypes.IDataObject)
            Dim topLevel As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            ' 書いた項目 → 書いたファイル（印の項目を付ける先）
            Dim written As New Dictionary(Of DroppedEntry, String)()
            Dim marks As New List(Of DroppedEntry)()
            For Each entry As DroppedEntry In Entries
                If Not entry.IsFolder AndAlso DroppedNames.ZoneIdentifierOwner(entry.Name) IsNot Nothing Then
                    marks.Add(entry)
                    Continue For
                End If
                Dim relative As String = DroppedNames.ToRelativePath(entry.Name)
                If relative Is Nothing Then
                    log.Write(LogLevel.Warning, "入る先の外を指す名前なので、落とさない: " & entry.Name)
                    result.Refused.Add(entry.Name)
                    Continue For
                End If
                Dim target As String = root & "\" & relative
                Try
                    If entry.IsFolder Then
                        If target.Length > MaxTempPath Then Throw New PathTooLongException("フォルダのパスが長すぎる: " & target)
                        Directory.CreateDirectory(LongPath.ToExtended(target))
                    Else
                        Dim parent As String = target.Substring(0, target.LastIndexOf("\"c))
                        Dim name As String = DroppedNames.FitName(parent, target.Substring(parent.Length + 1), MaxTempPath)
                        If name Is Nothing Then Throw New PathTooLongException("パスが長すぎる: " & target)
                        Directory.CreateDirectory(LongPath.ToExtended(parent))
                        name = FileNameRules.UniqueFileName(name, Function(candidate) ItemExists(parent & "\" & candidate))
                        If name Is Nothing Then Throw New IOException("同じ名前が多すぎる: " & target)
                        ' 「 (2)」で延びた分も収める
                        name = DroppedNames.FitName(parent, name, MaxTempPath)
                        If name Is Nothing OrElse ItemExists(parent & "\" & name) Then Throw New PathTooLongException("パスが長すぎる: " & target)
                        target = parent & "\" & name
                        relative = target.Substring(root.Length + 1)
                        totalWritten += WriteContents(com, entry, target, root, log, VirtualDropLimits.MaxTotalBytes - totalWritten)
                        written(entry) = target
                    End If
                Catch ex As COMException
                    log.Write(LogLevel.Warning, "元のアプリが中身を渡さなかった: " & entry.Name, ex)
                    result.Failed.Add(entry.Name)
                    Continue For
                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                    log.Write(LogLevel.Warning, "受け取った中身を一時フォルダに書けなかった: " & entry.Name, ex)
                    result.Failed.Add(entry.Name)
                    Continue For
                Catch ex As Exception When TypeOf ex Is InvalidCastException OrElse TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotImplementedException
                    ' 元のアプリの渡し方が想定と違う（媒体の型・HRESULT の変換。ほかの項目は続ける）
                    log.Write(LogLevel.Warning, "元のアプリが想定と違う形で中身を渡した: " & entry.Name, ex)
                    result.Failed.Add(entry.Name)
                    Continue For
                End Try
                Dim first As String = relative.Split("\"c)(0)
                If topLevel.Add(first) Then result.TopLevel.Add(root & "\" & first)
            Next
            ' 印は、付ける先のファイルを書いた後で（項目の順によらない）
            For Each entry As DroppedEntry In marks
                Dim owner As String = MarkOwner(entry, written)
                If owner Is Nothing Then
                    log.Write(LogLevel.Info, "印を付けるファイルがないので、印の項目を使わない: " & entry.Name)
                    Continue For
                End If
                Try
                    ZoneIdentifier.WriteMark(owner, ReadSmallContents(com, entry))
                Catch ex As Exception When TypeOf ex Is COMException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                           TypeOf ex Is InvalidCastException OrElse TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotImplementedException
                    ' 印を付けられなかったファイルは、印のないまま使わせない（zip の取り出しと同じ。02 §5.6）。書いたファイルを消して、失敗に入れる
                    log.Write(LogLevel.Warning, "印を付けられなかったので、受け取ったファイルを使わない: " & owner & "（" & entry.Name & "）", ex)
                    DeletePartial(owner, log)
                    result.TopLevel.Remove(owner)
                    result.Failed.Add(DroppedNames.ZoneIdentifierOwner(entry.Name))
                End Try
            Next
            Return result
        End Function

        ''' <summary>
        ''' 印の項目 mark を付けるファイル（印の名前の前の部分と同じ名前の項目のうち、mark の直前のもの。なければ直後のもの。同じ名前の項目が重なるときは、
        ''' 印は前の項目のものなので）。書いていなければ Nothing。
        ''' </summary>
        Private Function MarkOwner(mark As DroppedEntry, written As Dictionary(Of DroppedEntry, String)) As String
            Dim ownerName As String = DroppedNames.ZoneIdentifierOwner(mark.Name)
            Dim position As Integer = -1
            For index As Integer = 0 To Entries.Count - 1
                If Entries(index) Is mark Then position = index
            Next
            Dim before As String = Nothing
            Dim after As String = Nothing
            For index As Integer = 0 To Entries.Count - 1
                Dim entry As DroppedEntry = Entries(index)
                Dim target As String = Nothing
                If Not String.Equals(entry.Name, ownerName, StringComparison.OrdinalIgnoreCase) OrElse Not written.TryGetValue(entry, target) Then Continue For
                If index < position Then
                    before = target
                ElseIf after Is Nothing Then
                    after = target
                End If
            Next
            Return If(before, after)
        End Function

        ''' <summary>印の大きさの上限（ふつうは数百バイト）。</summary>
        Private Const MaxMarkBytes As Integer = 64 * 1024

        ''' <summary>entry の中身（小さいもの。印）をバイト列で読む。元のアプリが渡さなければ <see cref="COMException"/>、大きすぎれば <see cref="IOException"/>。</summary>
        Private Shared Function ReadSmallContents(com As ComTypes.IDataObject, entry As DroppedEntry) As Byte()
            Dim medium As ComTypes.STGMEDIUM = GetContents(com, entry.Index)
            Try
                Select Case medium.tymed
                    Case ComTypes.TYMED.TYMED_HGLOBAL
                        Dim bytes As Byte() = FromHGlobal(medium.unionmember)
                        If entry.Size.HasValue AndAlso entry.Size.Value < bytes.Length Then Array.Resize(bytes, CInt(entry.Size.Value))
                        If bytes.Length > MaxMarkBytes Then Throw New IOException("印が大きすぎる: " & entry.Name)
                        Return bytes
                    Case ComTypes.TYMED.TYMED_ISTREAM
                        Dim stream As ComTypes.IStream = DirectCast(Marshal.GetObjectForIUnknown(medium.unionmember), ComTypes.IStream)
                        Try
                            Using memory As New MemoryStream()
                                CopyStream(stream, memory, MaxMarkBytes)
                                Return memory.ToArray()
                            End Using
                        Finally
                            Marshal.ReleaseComObject(stream)
                        End Try
                    Case Else
                        Throw New COMException("印に想定していない媒体: " & medium.tymed.ToString(), DV_E_TYMED)
                End Select
            Finally
                ReleaseStgMedium(medium)
            End Try
        End Function

        ''' <summary>一時フォルダ runTemp の下に作る、1 回のドロップ・貼り付けの入れ物のパス（<c>drop\&lt;乱数&gt;</c>。作らない。04 §11）。</summary>
        Friend Shared Function NewTempFolder(runTemp As String) As String
            If runTemp Is Nothing Then Throw New ArgumentNullException(NameOf(runTemp))
            Return Path.Combine(runTemp, "drop", Guid.NewGuid().ToString("N").Substring(0, 8))
        End Function

        ''' <summary>
        ''' 書き出した入れ物 folder を、UI スレッドの外で消す（入る先へのコピーを終えた後。取り消し・失敗でも）。消せなければログに残す（起動時の一時フォルダの
        ''' 片付けでも消える）。
        ''' </summary>
        Friend Shared Sub DeleteTempLater(folder As String, log As ILog)
            If folder Is Nothing Then Return
            If log Is Nothing Then Throw New ArgumentNullException(NameOf(log))
            Task.Run(Sub()
                         Try
                             Dim extended As String = LongPath.ToExtended(folder)
                             If Directory.Exists(extended) Then Directory.Delete(extended, True)
                         Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                             log.Write(LogLevel.Warning, "ドロップ・貼り付けの一時フォルダを消せなかった: " & folder, ex)
                         Catch ex As Exception
                             log.Write(LogLevel.Error, "ドロップ・貼り付けの一時フォルダを消す途中で想定外のエラー: " & folder, ex)
                         End Try
                     End Sub)
        End Sub

        ''' <summary>path にファイルかフォルダがあるか（一時フォルダの中。ローカル）。</summary>
        Private Shared Function ItemExists(path As String) As Boolean
            Dim extended As String = LongPath.ToExtended(path)
            Return File.Exists(extended) OrElse Directory.Exists(extended)
        End Function

        ''' <summary>
        ''' entry の中身を求めて target に書く（scratch は複合ファイルを作る短いパスのフォルダ）。元のアプリが渡さなければ <see cref="COMException"/>、
        ''' 書けなければ <see cref="IOException"/> など。失敗したら、書きかけの target を消してから投げ直す（失敗した項目を入る先へ写さない）。
        ''' </summary>
        Private Shared Function WriteContents(com As ComTypes.IDataObject, entry As DroppedEntry, target As String, scratch As String, log As ILog, budget As Long) As Long
            Dim medium As ComTypes.STGMEDIUM = GetContents(com, entry.Index)
            Dim total As Long = 0
            Try
                Select Case medium.tymed
                    Case ComTypes.TYMED.TYMED_HGLOBAL
                        ' HGLOBAL は、ロックしたまま少しずつ書く（全体をもう 1 つのバイト列に写さない。S-24）。メモリの区切りの分だけ大きいことがあるので、大きさが分かれば、そこまで
                        Dim size As Long = GlobalSize(medium.unionmember).ToInt64()
                        If size = 0 AndAlso Not (entry.Size.HasValue AndAlso entry.Size.Value = 0) Then Throw New IOException("中身が空で渡された: " & entry.Name)
                        Dim count As Long = If(entry.Size.HasValue AndAlso entry.Size.Value < size, entry.Size.Value, size)
                        If count > budget Then Throw New IOException("中身が大きすぎる: " & entry.Name)
                        Using output As New FileStream(LongPath.ToExtended(target), FileMode.CreateNew, FileAccess.Write)
                            WriteHGlobal(medium.unionmember, count, output)
                        End Using
                        total = count
                    Case ComTypes.TYMED.TYMED_ISTREAM
                        Dim stream As ComTypes.IStream = DirectCast(Marshal.GetObjectForIUnknown(medium.unionmember), ComTypes.IStream)
                        Try
                            Using output As New FileStream(LongPath.ToExtended(target), FileMode.CreateNew, FileAccess.Write)
                                total = CopyStream(stream, output, budget)
                            End Using
                        Finally
                            Marshal.ReleaseComObject(stream)
                        End Try
                    Case ComTypes.TYMED.TYMED_ISTORAGE
                        Dim storage As IStorage = DirectCast(Marshal.GetObjectForIUnknown(medium.unionmember), IStorage)
                        Try
                            CopyStorage(storage, target, scratch, log)
                        Finally
                            Marshal.ReleaseComObject(storage)
                        End Try
                        ' 複合ファイルは、書き終えてから大きさを確かめる（超えていれば消して失敗にする）
                        Dim length As Long = New FileInfo(LongPath.ToExtended(target)).Length
                        If length > budget Then Throw New IOException("中身が大きすぎる: " & entry.Name)
                        total = length
                    Case Else
                        Throw New COMException("想定していない媒体: " & medium.tymed.ToString(), DV_E_TYMED)
                End Select
                Return total
            Catch
                DeletePartial(target, log)
                Throw
            Finally
                ReleaseStgMedium(medium)
            End Try
        End Function

        ''' <summary>書きかけのファイル path を消す（なければ何もしない）。消せなければログに残す（一時フォルダは、コピーの後と次の起動で消える）。</summary>
        Private Shared Sub DeletePartial(path As String, log As ILog)
            Try
                Dim extended As String = LongPath.ToExtended(path)
                If File.Exists(extended) Then File.Delete(extended)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                log.Write(LogLevel.Warning, "書きかけのファイルを消せなかった: " & path, ex)
            End Try
        End Sub

        Private Const DV_E_TYMED As Integer = &H80040069

        ''' <summary>
        ''' index 番の中身を求める（媒体の組を変えて求め直す。元のアプリによっては、受けられる媒体をすべて並べた求めを断る）。どれも断られれば、最後の
        ''' <see cref="COMException"/>。
        ''' </summary>
        Private Shared Function GetContents(com As ComTypes.IDataObject, index As Integer) As ComTypes.STGMEDIUM
            Dim format As Short = ClipboardFormat(FileContentsFormat)
            Dim all As ComTypes.TYMED = ComTypes.TYMED.TYMED_HGLOBAL Or ComTypes.TYMED.TYMED_ISTREAM Or ComTypes.TYMED.TYMED_ISTORAGE
            Dim lastError As COMException = Nothing
            For Each tymed As ComTypes.TYMED In {all, ComTypes.TYMED.TYMED_ISTREAM, ComTypes.TYMED.TYMED_HGLOBAL, ComTypes.TYMED.TYMED_ISTORAGE}
                Dim request As New ComTypes.FORMATETC With {.cfFormat = format, .dwAspect = ComTypes.DVASPECT.DVASPECT_CONTENT, .lindex = index,
                                                            .ptd = IntPtr.Zero, .tymed = tymed}
                Dim medium As New ComTypes.STGMEDIUM()
                Try
                    com.GetData(request, medium)
                    Return medium
                Catch ex As COMException
                    lastError = ex
                End Try
            Next
            Throw lastError
        End Function

        ''' <summary>
        ''' IStream を頭から（頭へ戻せなければ今の位置から）終わりまで output へ写し、写した大きさを返す（元のアプリは、書き終えた位置のまま渡すことがある。T12）。limit
        ''' バイトを超えれば <see cref="IOException"/>。
        ''' </summary>
        Private Shared Function CopyStream(stream As ComTypes.IStream, output As Stream, limit As Long) As Long
            Try
                stream.Seek(0, 0, IntPtr.Zero)
            Catch ex As COMException
                ' 戻せないストリーム（今の位置から読む）
            End Try
            Dim buffer(81919) As Byte
            Dim total As Long = 0
            Dim readPointer As IntPtr = Marshal.AllocCoTaskMem(4)
            Try
                Do
                    Marshal.WriteInt32(readPointer, 0)
                    stream.Read(buffer, buffer.Length, readPointer)
                    Dim count As Integer = Marshal.ReadInt32(readPointer)
                    If count <= 0 Then Exit Do
                    total += count
                    If total > limit Then Throw New IOException("中身が大きすぎる")
                    output.Write(buffer, 0, count)
                Loop
            Finally
                Marshal.FreeCoTaskMem(readPointer)
            End Try
            Return total
        End Function

        Private Const STGM_READWRITE As Integer = 2
        Private Const STGM_SHARE_EXCLUSIVE As Integer = &H10
        Private Const STGM_FAILIFTHERE As Integer = 0
        Private Const STGFMT_STORAGE As Integer = 0
        Private Shared ReadOnly IID_IStorage As New Guid("0000000b-0000-0000-C000-000000000046")

        ''' <summary>
        ''' IStorage（Outlook のメールなど）を、複合ファイルとして target へ写す。複合ファイルの API は長いパスを受けないので、scratch（入れ物の直下。
        ''' 短いパス）に仮の名前で作ってから、target へ移す。失敗したら仮のファイルを消してから投げ直す。
        ''' </summary>
        Private Shared Sub CopyStorage(source As IStorage, target As String, scratch As String, log As ILog)
            Dim temporary As String = Path.Combine(scratch, "~" & Guid.NewGuid().ToString("N").Substring(0, 8) & ".tmp")
            Try
                Dim destination As IStorage = Nothing
                Dim iid As Guid = IID_IStorage
                Marshal.ThrowExceptionForHR(StgCreateStorageEx(temporary, STGM_FAILIFTHERE Or STGM_READWRITE Or STGM_SHARE_EXCLUSIVE, STGFMT_STORAGE, 0,
                                                               IntPtr.Zero, IntPtr.Zero, iid, destination))
                Try
                    source.CopyTo(0, IntPtr.Zero, IntPtr.Zero, destination)
                    destination.Commit(0)
                Finally
                    Marshal.ReleaseComObject(destination)
                End Try
                File.Move(LongPath.ToExtended(temporary), LongPath.ToExtended(target))
            Catch
                DeletePartial(temporary, log)
                Throw
            End Try
        End Sub

        ''' <summary>
        ''' 名前のない画像を読む（UI スレッドから、DragDrop・貼り付けの中で。<c>PNG</c> はそのまま、ビットマップは BMP の形で受け取り、PNG にするのは
        ''' <see cref="DroppedImage.SavePng"/>）。読めなければ Nothing。元のアプリが応えなければ <see cref="ExternalException"/>。
        ''' </summary>
        Friend Function ReadImage() As DroppedImage
            If Kind <> DropPayloadKind.Image Then Throw New InvalidOperationException("画像がない")
            Dim com As ComTypes.IDataObject = DirectCast(_data, ComTypes.IDataObject)
            Dim png As Byte() = GetHGlobal(com, ClipboardFormat(PngFormat))
            Dim length As Integer = DroppedImages.PngLength(png)
            If length > 0 Then
                Array.Resize(png, length)
                Return New DroppedImage(png, isPng:=True)
            End If
            For Each format As Short In {CF_DIBV5, CF_DIB}
                Dim bmp As Byte() = DroppedImages.DibToBmpFile(GetHGlobal(com, format))
                If bmp IsNot Nothing Then Return New DroppedImage(bmp, isPng:=False)
            Next
            Return Nothing
        End Function

        ''' <summary>format の中身を HGLOBAL で読む（なければ・断られれば Nothing）。</summary>
        Private Shared Function GetHGlobal(com As ComTypes.IDataObject, format As Short) As Byte()
            Dim request As New ComTypes.FORMATETC With {.cfFormat = format, .dwAspect = ComTypes.DVASPECT.DVASPECT_CONTENT, .lindex = -1,
                                                        .ptd = IntPtr.Zero, .tymed = ComTypes.TYMED.TYMED_HGLOBAL}
            If com.QueryGetData(request) <> 0 Then Return Nothing
            Dim medium As New ComTypes.STGMEDIUM()
            Try
                com.GetData(request, medium)
            Catch ex As COMException
                Return Nothing
            End Try
            Try
                Return If(medium.tymed = ComTypes.TYMED.TYMED_HGLOBAL, FromHGlobal(medium.unionmember), Nothing)
            Catch ex As IOException
                ' 読めない形は、次の形を試す
                Return Nothing
            Finally
                ReleaseStgMedium(medium)
            End Try
        End Function

        Private Const PerformedDropEffectFormat As String = "Performed DropEffect"
        Private Const GMEM_MOVEABLE As UInteger = &H2UI

        ''' <summary>
        ''' 元のアプリへ、落とした結果（<c>Performed DropEffect</c>）を知らせる（移動はアプリが自分で移すので「なし」を入れ、元が原本を消さないようにする。
        ''' Microsoft の Shell のデータ転送の決まり。02 §5.4。04 §9。07 §1 の 417）。元が受けない（アプリの中のドラッグなど）なら何もしない。
        ''' </summary>
        Friend Shared Sub ReportPerformedEffect(data As IDataObject, effect As DragDropEffects, log As ILog)
            If log Is Nothing Then Throw New ArgumentNullException(NameOf(log))
            Dim com As ComTypes.IDataObject = TryCast(data, ComTypes.IDataObject)
            If com Is Nothing Then Return
            Dim handle As IntPtr = GlobalAlloc(GMEM_MOVEABLE, New UIntPtr(4UI))
            If handle = IntPtr.Zero Then Return
            Dim pointer As IntPtr = GlobalLock(handle)
            If pointer = IntPtr.Zero Then
                GlobalFree(handle)
                Return
            End If
            Marshal.WriteInt32(pointer, CInt(effect))
            GlobalUnlock(handle)
            Dim format As New ComTypes.FORMATETC With {.cfFormat = ClipboardFormat(PerformedDropEffectFormat), .dwAspect = ComTypes.DVASPECT.DVASPECT_CONTENT,
                                                       .lindex = -1, .ptd = IntPtr.Zero, .tymed = ComTypes.TYMED.TYMED_HGLOBAL}
            Dim medium As New ComTypes.STGMEDIUM With {.tymed = ComTypes.TYMED.TYMED_HGLOBAL, .unionmember = handle, .pUnkForRelease = Nothing}
            Try
                ' 受けたら、元が HGLOBAL を放す
                com.SetData(format, medium, True)
            Catch ex As Exception
                ' 元のアプリの SetData は、COMException・NotImplementedException のほか、いろいろな型の例外で失敗しうる（どれでも、この結果の通知はなくてよい。
                ' 受け取れなかった HGLOBAL は呼び出し側のものなので放す。B-PF-04。M4-322）
                GlobalFree(handle)
                log.Write(LogLevel.Debug, "元のアプリが落とした結果を受けなかった", ex)
            End Try
        End Sub

        ''' <summary>format の形を HGLOBAL で渡せるか。</summary>
        Private Shared Function HasFormat(com As ComTypes.IDataObject, format As Short) As Boolean
            Dim request As New ComTypes.FORMATETC With {.cfFormat = format, .dwAspect = ComTypes.DVASPECT.DVASPECT_CONTENT, .lindex = -1,
                                                        .ptd = IntPtr.Zero, .tymed = ComTypes.TYMED.TYMED_HGLOBAL}
            Return com.QueryGetData(request) = 0
        End Function

        ''' <summary>登録した形の番号（0xC000〜0xFFFF）を FORMATETC の Short にする（そのままの CShort はあふれる）。</summary>
        Private Shared Function ClipboardFormat(name As String) As Short
            Dim id As Integer = DataFormats.GetFormat(name).Id
            Return If(id > Short.MaxValue, CShort(id - 65536), CShort(id))
        End Function

        ''' <summary>HGLOBAL の先頭から count バイトを、ロックしたまま少しずつ output へ書く（読めなければ <see cref="IOException"/>）。</summary>
        Private Shared Sub WriteHGlobal(handle As IntPtr, count As Long, output As Stream)
            If count <= 0 Then Return
            Dim pointer As IntPtr = GlobalLock(handle)
            If pointer = IntPtr.Zero Then Throw New IOException("渡された中身を読めない（GlobalLock）")
            Try
                Dim buffer(81919) As Byte
                Dim offset As Long = 0
                While offset < count
                    Dim chunk As Integer = CInt(Math.Min(buffer.Length, count - offset))
                    Marshal.Copy(New IntPtr(pointer.ToInt64() + offset), buffer, 0, chunk)
                    output.Write(buffer, 0, chunk)
                    offset += chunk
                End While
            Finally
                GlobalUnlock(handle)
            End Try
        End Sub

        ''' <summary>folder（書き出す先。できていなければ、上の存在するフォルダ）のあるドライブの空き（求められなければ Nothing）。</summary>
        Private Shared Function FreeSpaceOf(folder As String) As Long?
            Try
                Dim root As String = Path.GetPathRoot(folder)
                If String.IsNullOrEmpty(root) OrElse root.StartsWith("\\", StringComparison.Ordinal) Then Return Nothing
                Return New DriveInfo(root).AvailableFreeSpace
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is ArgumentException OrElse TypeOf ex Is UnauthorizedAccessException
                Return Nothing
            End Try
        End Function

        ''' <summary>HGLOBAL の中身（大きさ 0 なら空）。大きすぎる・読めなければ <see cref="IOException"/>。</summary>
        Private Shared Function FromHGlobal(handle As IntPtr) As Byte()
            Dim size As Long = GlobalSize(handle).ToInt64()
            If size <= 0 Then Return Array.Empty(Of Byte)()
            If size > Integer.MaxValue Then Throw New IOException("渡された中身が大きすぎる（" & size.ToString(Globalization.CultureInfo.InvariantCulture) & " バイト）")
            Dim bytes(CInt(size) - 1) As Byte
            Dim pointer As IntPtr = GlobalLock(handle)
            If pointer = IntPtr.Zero Then Throw New IOException("渡された中身を読めない（GlobalLock）")
            Try
                Marshal.Copy(pointer, bytes, 0, bytes.Length)
            Finally
                GlobalUnlock(handle)
            End Try
            Return bytes
        End Function

        <DllImport("ole32.dll")>
        Private Shared Sub ReleaseStgMedium(ByRef medium As ComTypes.STGMEDIUM)
        End Sub

        <DllImport("ole32.dll", CharSet:=CharSet.Unicode)>
        Private Shared Function StgCreateStorageEx(name As String, mode As Integer, format As Integer, attributes As Integer, options As IntPtr, security As IntPtr,
                                                   ByRef iid As Guid, <MarshalAs(UnmanagedType.Interface)> ByRef storage As IStorage) As Integer
        End Function

        <DllImport("kernel32.dll")>
        Private Shared Function GlobalLock(handle As IntPtr) As IntPtr
        End Function

        <DllImport("kernel32.dll")>
        Private Shared Function GlobalUnlock(handle As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("kernel32.dll")>
        Private Shared Function GlobalSize(handle As IntPtr) As IntPtr
        End Function

        <DllImport("kernel32.dll")>
        Private Shared Function GlobalAlloc(flags As UInteger, size As UIntPtr) As IntPtr
        End Function

        <DllImport("kernel32.dll")>
        Private Shared Function GlobalFree(handle As IntPtr) As IntPtr
        End Function

        ''' <summary>複合ファイルの入れ物（<c>IStorage</c>）。使うのは CopyTo と Commit だけ（並びは vtable の順のまま）。</summary>
        <ComImport, Guid("0000000b-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
        Friend Interface IStorage
            Sub CreateStream(<MarshalAs(UnmanagedType.LPWStr)> name As String, mode As Integer, reserved1 As Integer, reserved2 As Integer, ByRef stream As ComTypes.IStream)
            Sub OpenStream(<MarshalAs(UnmanagedType.LPWStr)> name As String, reserved1 As IntPtr, mode As Integer, reserved2 As Integer, ByRef stream As ComTypes.IStream)
            Sub CreateStorage(<MarshalAs(UnmanagedType.LPWStr)> name As String, mode As Integer, reserved1 As Integer, reserved2 As Integer, ByRef storage As IStorage)
            Sub OpenStorage(<MarshalAs(UnmanagedType.LPWStr)> name As String, priority As IntPtr, mode As Integer, exclude As IntPtr, reserved As Integer, ByRef storage As IStorage)
            Sub CopyTo(excludeCount As Integer, excludeIids As IntPtr, excludeNames As IntPtr, destination As IStorage)
            Sub MoveElementTo(<MarshalAs(UnmanagedType.LPWStr)> name As String, destination As IStorage, <MarshalAs(UnmanagedType.LPWStr)> newName As String, flags As Integer)
            Sub Commit(flags As Integer)
            Sub Revert()
            Sub EnumElements(reserved1 As Integer, reserved2 As IntPtr, reserved3 As Integer, ByRef enumerator As IntPtr)
            Sub DestroyElement(<MarshalAs(UnmanagedType.LPWStr)> name As String)
            Sub RenameElement(<MarshalAs(UnmanagedType.LPWStr)> oldName As String, <MarshalAs(UnmanagedType.LPWStr)> newName As String)
            Sub SetElementTimes(<MarshalAs(UnmanagedType.LPWStr)> name As String, created As IntPtr, accessed As IntPtr, modified As IntPtr)
            Sub SetClass(ByRef clsid As Guid)
            Sub SetStateBits(bits As Integer, mask As Integer)
            Sub Stat(ByRef stat As ComTypes.STATSTG, flags As Integer)
        End Interface

    End Class

    ''' <summary>実体のないものを書き出した結果（<see cref="DropPayload.WriteVirtual"/>）。</summary>
    Friend NotInheritable Class VirtualWriteResult

        ''' <summary>書き出したもののうち、一時フォルダの直下の項目（入る先へコピーするもの）。</summary>
        Friend ReadOnly Property TopLevel As New List(Of String)()

        ''' <summary>入る先の外を指すので落とさなかった名前。</summary>
        Friend ReadOnly Property Refused As New List(Of String)()

        ''' <summary>中身を受け取れなかった・書けなかった名前。</summary>
        Friend ReadOnly Property Failed As New List(Of String)()

    End Class

    ''' <summary>受け取った名前のない画像（<see cref="DropPayload.ReadImage"/>）。PNG のバイト列か、BMP のファイルの形のバイト列。</summary>
    Friend NotInheritable Class DroppedImage

        Private ReadOnly _bytes As Byte()
        Private ReadOnly _isPng As Boolean

        Friend Sub New(bytes As Byte(), isPng As Boolean)
            _bytes = bytes
            _isPng = isPng
        End Sub

        ''' <summary>
        ''' PNG で path へ書く（PNG はそのまま、ビットマップは PNG にしてから書く。UI スレッドの外で呼んでよい）。すでにある・書けない・ビットマップを
        ''' PNG にできない（System.Drawing が読めない形）ときは <see cref="IOException"/>（壊れたファイルを残さない）。
        ''' </summary>
        Friend Sub SavePng(path As String)
            Dim png As Byte() = _bytes
            If Not _isPng Then
                Try
                    Using input As New MemoryStream(_bytes, writable:=False)
                        Using image As New Drawing.Bitmap(input)
                            Using output As New MemoryStream()
                                image.Save(output, Drawing.Imaging.ImageFormat.Png)
                                png = output.ToArray()
                            End Using
                        End Using
                    End Using
                Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is ExternalException
                    ' 読めないビットマップ（GDI+ の一般エラーは ExternalException）
                    Throw New IOException("画像を PNG にできません（" & ex.Message & "）", ex)
                End Try
            End If
            Using output As New FileStream(LongPath.ToExtended(path), FileMode.CreateNew, FileAccess.Write)
                output.Write(png, 0, png.Length)
            End Using
        End Sub

    End Class

End Namespace
