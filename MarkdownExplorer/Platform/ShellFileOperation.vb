Imports System.Runtime.InteropServices
Imports System.Threading.Tasks
Imports MarkdownExplorer.Core.Logging

Namespace Platform

    ''' <summary>シェルのファイル操作の結果（<see cref="ShellFileOperation.RunAsync"/>）。</summary>
    Friend Enum FileOperationOutcome
        ''' <summary>すべて終えた。</summary>
        Completed
        ''' <summary>利用者が取り消した（進捗ダイアログの「キャンセル」、競合の確かめで「スキップ」・取り消しなど）。一部は済んでいることがある。</summary>
        Canceled
        ''' <summary>エラーで止まった（アクセス拒否・ディスクがいっぱい・見つからないなど）。一部は済んでいることがある。</summary>
        Failed
    End Enum

    ''' <summary>シェルのファイル操作の結果と、失敗のときの HRESULT・理由。</summary>
    Friend NotInheritable Class FileOperationResult

        Friend Sub New(outcome As FileOperationOutcome, hresult As Integer, message As String)
            Me.Outcome = outcome
            Me.HResult = hresult
            Me.Message = message
        End Sub

        Friend ReadOnly Property Outcome As FileOperationOutcome
        Friend ReadOnly Property HResult As Integer
        ''' <summary>失敗の理由（成功・取り消しなら Nothing）。</summary>
        Friend ReadOnly Property Message As String

    End Class

    ''' <summary>
    ''' <c>IFileOperation</c>（04 §9・§14。M3-12）: コピー・移動・削除・名前の変更・新しいフォルダを、OS 標準の進捗ダイアログ・競合確認ダイアログで行う
    ''' （自前で実装しない。02 §5.4）。親フォルダの違う複数の項目も、1 回の <c>PerformOperations</c> で 1 つの進捗ダイアログにまとめる（技術検証 T5 の M0-23）。
    ''' UI スレッドを止めないよう、呼ぶたびにバックグラウンドの STA スレッドで行い（<see cref="StaWorker"/>）、進捗ダイアログの親は <c>SetOwnerWindow</c> で
    ''' 呼び出し元のウィンドウにする。パスには <c>\\?\</c> を付けない（シェル API は付けると失敗する。技術検証 T5 の M0-24）。
    ''' </summary>
    Friend NotInheritable Class ShellFileOperation
        Implements IDisposable

        ''' <summary>元に戻せるようにする（削除はごみ箱へ）。</summary>
        Friend Const FOF_ALLOWUNDO As UInteger = &H40UI
        ''' <summary>進捗・確かめ・エラーの画面を出さない（テスト用）。FOF_SILENT | FOF_NOCONFIRMATION | FOF_NOERRORUI | FOF_NOCONFIRMMKDIR。</summary>
        Friend Const FOF_NO_UI As UInteger = &H614UI
        ''' <summary>フォルダを作るときに確かめない。</summary>
        Friend Const FOF_NOCONFIRMMKDIR As UInteger = &H200UI
        ''' <summary>確かめない（完全に削除する前の確認も出さない）。</summary>
        Friend Const FOF_NOCONFIRMATION As UInteger = &H10UI
        ''' <summary>名前が重なったら「コピー」などの名前を付ける。</summary>
        Friend Const FOF_RENAMEONCOLLISION As UInteger = &H8UI
        ''' <summary>ごみ箱に入らないときに、完全に削除する前の警告を出す。</summary>
        Friend Const FOF_WANTNUKEWARNING As UInteger = &H4000UI
        ''' <summary>元に戻す記録を残す（エクスプローラの「元に戻す」に載せる）。</summary>
        Friend Const FOFX_ADDUNDORECORD As UInteger = &H20000000UI

        ''' <summary>利用者の取り消し（COPYENGINE_E_USER_CANCELLED）と、操作を止めた（E_ABORT・ERROR_CANCELLED）。</summary>
        Private Const COPYENGINE_E_USER_CANCELLED As Integer = &H80270000
        Private Const E_ABORT As Integer = &H80004004
        Private Const HRESULT_ERROR_CANCELLED As Integer = &H800704C7

        Private Shared ReadOnly CLSID_FileOperation As New Guid("3AD05575-8857-4850-9277-11B85BDB8E09")
        Private Shared ReadOnly IID_IShellItem As New Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")

        <ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
        Private Interface IFileOperation
            <PreserveSig> Function Advise(pfops As IFileOperationProgressSink, ByRef pdwCookie As UInteger) As Integer
            <PreserveSig> Function Unadvise(dwCookie As UInteger) As Integer
            <PreserveSig> Function SetOperationFlags(dwOperationFlags As UInteger) As Integer
            <PreserveSig> Function SetProgressMessage(<MarshalAs(UnmanagedType.LPWStr)> pszMessage As String) As Integer
            <PreserveSig> Function SetProgressDialog(popd As IntPtr) As Integer
            <PreserveSig> Function SetProperties(pproparray As IntPtr) As Integer
            <PreserveSig> Function SetOwnerWindow(hwndOwner As IntPtr) As Integer
            <PreserveSig> Function ApplyPropertiesToItem(psiItem As IntPtr) As Integer
            <PreserveSig> Function ApplyPropertiesToItems(punkItems As IntPtr) As Integer
            <PreserveSig> Function RenameItem(psiItem As IShellItem, <MarshalAs(UnmanagedType.LPWStr)> pszNewName As String, pfopsItem As IntPtr) As Integer
            <PreserveSig> Function RenameItems(pUnkItems As IntPtr, <MarshalAs(UnmanagedType.LPWStr)> pszNewName As String) As Integer
            <PreserveSig> Function MoveItem(psiItem As IShellItem, psiDestinationFolder As IShellItem, <MarshalAs(UnmanagedType.LPWStr)> pszNewName As String, pfopsItem As IntPtr) As Integer
            <PreserveSig> Function MoveItems(punkItems As IntPtr, psiDestinationFolder As IShellItem) As Integer
            <PreserveSig> Function CopyItem(psiItem As IShellItem, psiDestinationFolder As IShellItem, <MarshalAs(UnmanagedType.LPWStr)> pszCopyName As String, pfopsItem As IntPtr) As Integer
            <PreserveSig> Function CopyItems(punkItems As IntPtr, psiDestinationFolder As IShellItem) As Integer
            <PreserveSig> Function DeleteItem(psiItem As IShellItem, pfopsItem As IntPtr) As Integer
            <PreserveSig> Function DeleteItems(punkItems As IntPtr) As Integer
            <PreserveSig> Function NewItem(psiDestinationFolder As IShellItem, dwFileAttributes As UInteger, <MarshalAs(UnmanagedType.LPWStr)> pszName As String,
                                           <MarshalAs(UnmanagedType.LPWStr)> pszTemplateName As String, pfopsItem As IntPtr) As Integer
            <PreserveSig> Function PerformOperations() As Integer
            <PreserveSig> Function GetAnyOperationsAborted(<MarshalAs(UnmanagedType.Bool)> ByRef pfAnyOperationsAborted As Boolean) As Integer
        End Interface

        <ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
        Private Interface IShellItem
            ' 呼ばないので中身は宣言しない（引数として渡すだけ）
        End Interface

        ''' <summary>操作の進み具合の知らせを受ける口（項目ごとの結果の HRESULT を受け取り、取り消しとエラーを分けるのに使う）。</summary>
        <ComImport, Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
        Friend Interface IFileOperationProgressSink
            <PreserveSig> Function StartOperations() As Integer
            <PreserveSig> Function FinishOperations(hrResult As Integer) As Integer
            <PreserveSig> Function PreRenameItem(dwFlags As UInteger, psiItem As IntPtr, <MarshalAs(UnmanagedType.LPWStr)> pszNewName As String) As Integer
            <PreserveSig> Function PostRenameItem(dwFlags As UInteger, psiItem As IntPtr, <MarshalAs(UnmanagedType.LPWStr)> pszNewName As String, hrRename As Integer, psiNewlyCreated As IntPtr) As Integer
            <PreserveSig> Function PreMoveItem(dwFlags As UInteger, psiItem As IntPtr, psiDestinationFolder As IntPtr, <MarshalAs(UnmanagedType.LPWStr)> pszNewName As String) As Integer
            <PreserveSig> Function PostMoveItem(dwFlags As UInteger, psiItem As IntPtr, psiDestinationFolder As IntPtr, <MarshalAs(UnmanagedType.LPWStr)> pszNewName As String, hrMove As Integer, psiNewlyCreated As IntPtr) As Integer
            <PreserveSig> Function PreCopyItem(dwFlags As UInteger, psiItem As IntPtr, psiDestinationFolder As IntPtr, <MarshalAs(UnmanagedType.LPWStr)> pszNewName As String) As Integer
            <PreserveSig> Function PostCopyItem(dwFlags As UInteger, psiItem As IntPtr, psiDestinationFolder As IntPtr, <MarshalAs(UnmanagedType.LPWStr)> pszNewName As String, hrCopy As Integer, psiNewlyCreated As IntPtr) As Integer
            <PreserveSig> Function PreDeleteItem(dwFlags As UInteger, psiItem As IntPtr) As Integer
            <PreserveSig> Function PostDeleteItem(dwFlags As UInteger, psiItem As IntPtr, hrDelete As Integer, psiNewlyCreated As IntPtr) As Integer
            <PreserveSig> Function PreNewItem(dwFlags As UInteger, psiDestinationFolder As IntPtr, <MarshalAs(UnmanagedType.LPWStr)> pszNewName As String) As Integer
            <PreserveSig> Function PostNewItem(dwFlags As UInteger, psiDestinationFolder As IntPtr, <MarshalAs(UnmanagedType.LPWStr)> pszNewName As String,
                                               <MarshalAs(UnmanagedType.LPWStr)> pszTemplateName As String, dwFileAttributes As UInteger, hrNew As Integer, psiNewItem As IntPtr) As Integer
            <PreserveSig> Function UpdateProgress(iWorkTotal As UInteger, iWorkSoFar As UInteger) As Integer
            <PreserveSig> Function ResetTimer() As Integer
            <PreserveSig> Function PauseTimer() As Integer
            <PreserveSig> Function ResumeTimer() As Integer
        End Interface

        ''' <summary>項目ごとの結果を覚える（最初のエラーと、利用者が取り消したか）。操作と同じ STA スレッドで呼ばれる。</summary>
        <ComVisible(True), ClassInterface(ClassInterfaceType.None)>
        Friend NotInheritable Class ProgressSink
            Implements IFileOperationProgressSink

            ''' <summary>最初の、取り消しでない失敗の HRESULT（なければ 0）。</summary>
            Friend Property FirstError As Integer
            ''' <summary>項目の結果に、利用者の取り消しがあった。</summary>
            Friend Property UserCanceled As Boolean

            Private Function Record(hr As Integer) As Integer
                If hr < 0 Then
                    If IsCancel(hr) Then
                        UserCanceled = True
                    ElseIf FirstError = 0 Then
                        FirstError = hr
                    End If
                End If
                Return 0
            End Function

            Public Function StartOperations() As Integer Implements IFileOperationProgressSink.StartOperations
                Return 0
            End Function
            Public Function FinishOperations(hrResult As Integer) As Integer Implements IFileOperationProgressSink.FinishOperations
                Return 0
            End Function
            Public Function PreRenameItem(dwFlags As UInteger, psiItem As IntPtr, pszNewName As String) As Integer Implements IFileOperationProgressSink.PreRenameItem
                Return 0
            End Function
            Public Function PostRenameItem(dwFlags As UInteger, psiItem As IntPtr, pszNewName As String, hrRename As Integer, psiNewlyCreated As IntPtr) As Integer Implements IFileOperationProgressSink.PostRenameItem
                Return Record(hrRename)
            End Function
            Public Function PreMoveItem(dwFlags As UInteger, psiItem As IntPtr, psiDestinationFolder As IntPtr, pszNewName As String) As Integer Implements IFileOperationProgressSink.PreMoveItem
                Return 0
            End Function
            Public Function PostMoveItem(dwFlags As UInteger, psiItem As IntPtr, psiDestinationFolder As IntPtr, pszNewName As String, hrMove As Integer, psiNewlyCreated As IntPtr) As Integer Implements IFileOperationProgressSink.PostMoveItem
                Return Record(hrMove)
            End Function
            Public Function PreCopyItem(dwFlags As UInteger, psiItem As IntPtr, psiDestinationFolder As IntPtr, pszNewName As String) As Integer Implements IFileOperationProgressSink.PreCopyItem
                Return 0
            End Function
            Public Function PostCopyItem(dwFlags As UInteger, psiItem As IntPtr, psiDestinationFolder As IntPtr, pszNewName As String, hrCopy As Integer, psiNewlyCreated As IntPtr) As Integer Implements IFileOperationProgressSink.PostCopyItem
                Return Record(hrCopy)
            End Function
            Public Function PreDeleteItem(dwFlags As UInteger, psiItem As IntPtr) As Integer Implements IFileOperationProgressSink.PreDeleteItem
                Return 0
            End Function
            Public Function PostDeleteItem(dwFlags As UInteger, psiItem As IntPtr, hrDelete As Integer, psiNewlyCreated As IntPtr) As Integer Implements IFileOperationProgressSink.PostDeleteItem
                Return Record(hrDelete)
            End Function
            Public Function PreNewItem(dwFlags As UInteger, psiDestinationFolder As IntPtr, pszNewName As String) As Integer Implements IFileOperationProgressSink.PreNewItem
                Return 0
            End Function
            Public Function PostNewItem(dwFlags As UInteger, psiDestinationFolder As IntPtr, pszNewName As String, pszTemplateName As String, dwFileAttributes As UInteger,
                                        hrNew As Integer, psiNewItem As IntPtr) As Integer Implements IFileOperationProgressSink.PostNewItem
                Return Record(hrNew)
            End Function
            Public Function UpdateProgress(iWorkTotal As UInteger, iWorkSoFar As UInteger) As Integer Implements IFileOperationProgressSink.UpdateProgress
                Return 0
            End Function
            Public Function ResetTimer() As Integer Implements IFileOperationProgressSink.ResetTimer
                Return 0
            End Function
            Public Function PauseTimer() As Integer Implements IFileOperationProgressSink.PauseTimer
                Return 0
            End Function
            Public Function ResumeTimer() As Integer Implements IFileOperationProgressSink.ResumeTimer
                Return 0
            End Function

        End Class

        ''' <summary>利用者の取り消し・操作を止めた HRESULT か。</summary>
        Friend Shared Function IsCancel(hr As Integer) As Boolean
            Return hr = COPYENGINE_E_USER_CANCELLED OrElse hr = E_ABORT OrElse hr = HRESULT_ERROR_CANCELLED
        End Function

        ''' <summary>
        ''' 操作の結果を分ける: 項目の結果に取り消しでない失敗があれば失敗（その HRESULT）。そうでなく、全体の結果か項目の結果が取り消しか、途中で
        ''' 止めた（GetAnyOperationsAborted）なら取り消し。全体の結果が失敗なら失敗。どれでもなければ終えた。
        ''' </summary>
        Friend Shared Function Classify(performResult As Integer, aborted As Boolean, firstItemError As Integer, userCanceled As Boolean) As FileOperationResult
            If firstItemError < 0 Then Return New FileOperationResult(FileOperationOutcome.Failed, firstItemError, ReasonOf(firstItemError))
            If IsCancel(performResult) OrElse userCanceled OrElse aborted Then Return New FileOperationResult(FileOperationOutcome.Canceled, performResult, Nothing)
            If performResult < 0 Then Return New FileOperationResult(FileOperationOutcome.Failed, performResult, ReasonOf(performResult))
            Return New FileOperationResult(FileOperationOutcome.Completed, performResult, Nothing)
        End Function

        ''' <summary>HRESULT の理由の文（OS の文。分からなければ HRESULT の値）。</summary>
        Private Shared Function ReasonOf(hr As Integer) As String
            Dim exception As Exception = Marshal.GetExceptionForHR(hr)
            Return If(exception Is Nothing OrElse String.IsNullOrWhiteSpace(exception.Message),
                      String.Format(Globalization.CultureInfo.InvariantCulture, "0x{0:X8}", hr), exception.Message)
        End Function

        <DllImport("shell32.dll", CharSet:=CharSet.Unicode, ExactSpelling:=True)>
        Private Shared Function SHCreateItemFromParsingName(pszPath As String, pbc As IntPtr, ByRef riid As Guid,
                                                            <MarshalAs(UnmanagedType.Interface)> ByRef ppv As IShellItem) As Integer
        End Function

        Private _operation As IFileOperation
        Private ReadOnly _items As New List(Of IShellItem)()

        Private Sub New(owner As IntPtr, flags As UInteger)
            Dim instance As Object = Activator.CreateInstance(Type.GetTypeFromCLSID(CLSID_FileOperation))
            _operation = CType(instance, IFileOperation)
            Try
                Marshal.ThrowExceptionForHR(_operation.SetOwnerWindow(owner))
                Marshal.ThrowExceptionForHR(_operation.SetOperationFlags(flags))
            Catch
                ' Using に入る前なので、ここで放す
                Marshal.ReleaseComObject(_operation)
                _operation = Nothing
                Throw
            End Try
        End Sub

        Private Function CreateItem(path As String) As IShellItem
            Dim iid As Guid = IID_IShellItem
            Dim item As IShellItem = Nothing
            Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(path, IntPtr.Zero, iid, item))
            _items.Add(item)
            Return item
        End Function

        ''' <summary>行き先のフォルダの IShellItem（パスごとに 1 つ作って使い回す。1 万件のコピーで、同じ行き先を 1 万回解決しない。B-PF-02。M4-322）。</summary>
        Private ReadOnly _destinations As New Dictionary(Of String, IShellItem)(StringComparer.OrdinalIgnoreCase)

        Private Function DestinationItem(folder As String) As IShellItem
            Dim item As IShellItem = Nothing
            If _destinations.TryGetValue(folder, item) Then Return item
            item = CreateItem(folder)
            _destinations(folder) = item
            Return item
        End Function

        ''' <summary>source をフォルダ destinationFolder へコピーする操作を積む（newName があれば、その名前にする）。</summary>
        Friend Sub QueueCopy(source As String, destinationFolder As String, Optional newName As String = Nothing)
            Marshal.ThrowExceptionForHR(_operation.CopyItem(CreateItem(source), DestinationItem(destinationFolder), newName, IntPtr.Zero))
        End Sub

        ''' <summary>source をフォルダ destinationFolder へ移す操作を積む。</summary>
        Friend Sub QueueMove(source As String, destinationFolder As String, Optional newName As String = Nothing)
            Marshal.ThrowExceptionForHR(_operation.MoveItem(CreateItem(source), DestinationItem(destinationFolder), newName, IntPtr.Zero))
        End Sub

        ''' <summary>path を消す操作を積む（FOF_ALLOWUNDO ならごみ箱へ）。</summary>
        Friend Sub QueueDelete(path As String)
            Marshal.ThrowExceptionForHR(_operation.DeleteItem(CreateItem(path), IntPtr.Zero))
        End Sub

        ''' <summary>path の名前を newName にする操作を積む。</summary>
        Friend Sub QueueRename(path As String, newName As String)
            Marshal.ThrowExceptionForHR(_operation.RenameItem(CreateItem(path), newName, IntPtr.Zero))
        End Sub

        ''' <summary>フォルダ destinationFolder に、新しいフォルダ name を作る操作を積む。</summary>
        Friend Sub QueueNewFolder(destinationFolder As String, name As String)
            Marshal.ThrowExceptionForHR(_operation.NewItem(DestinationItem(destinationFolder), CUInt(IO.FileAttributes.Directory), name, Nothing, IntPtr.Zero))
        End Sub

        ''' <summary>フォルダ destinationFolder に、空の新しいファイル name（0 バイト）を作る操作を積む（右クリックの「新規作成」。M4-71）。</summary>
        Friend Sub QueueNewFile(destinationFolder As String, name As String)
            Marshal.ThrowExceptionForHR(_operation.NewItem(DestinationItem(destinationFolder), CUInt(IO.FileAttributes.Normal), name, Nothing, IntPtr.Zero))
        End Sub

        ''' <summary>積んだ操作をまとめて行う（進捗ダイアログは 1 つ）。</summary>
        Private Function Perform() As FileOperationResult
            ' 項目ごとの結果を受け取る口をつなぐ（取り消しとエラーを分けるため。エラーの画面を出さないときも、全体の結果は成功になりうる）
            Dim sink As New ProgressSink()
            Dim cookie As UInteger = 0
            Dim advised As Boolean = False
            Try
                advised = _operation.Advise(sink, cookie) >= 0
                Dim hr As Integer = _operation.PerformOperations()
                Dim aborted As Boolean = False
                _operation.GetAnyOperationsAborted(aborted)
                Return Classify(hr, aborted, sink.FirstError, sink.UserCanceled)
            Finally
                If advised Then _operation.Unadvise(cookie)
            End Try
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            For Each item As IShellItem In _items
                Marshal.ReleaseComObject(item)
            Next
            _items.Clear()
            If _operation IsNot Nothing Then
                Marshal.ReleaseComObject(_operation)
                _operation = Nothing
            End If
        End Sub

        ''' <summary>
        ''' build で操作を積み、まとめて行う（バックグラウンドの STA スレッドで。owner は進捗ダイアログの親のウィンドウ）。積む途中で失敗したら（項目が
        ''' 見つからない・パスが不正など）、その例外で終わる。結果はログに残す（取り消しは情報、失敗は警告）。
        ''' </summary>
        Friend Shared Function RunAsync(name As String, owner As IntPtr, flags As UInteger, build As Action(Of ShellFileOperation), log As ILog) As Task(Of FileOperationResult)
            If build Is Nothing Then Throw New ArgumentNullException(NameOf(build))
            Return StaWorker.RunAsync("FileOperation",
                Function() As FileOperationResult
                    Using operation As New ShellFileOperation(owner, flags)
                        build(operation)
                        Dim result As FileOperationResult = operation.Perform()
                        If log IsNot Nothing Then
                            Select Case result.Outcome
                                Case FileOperationOutcome.Completed
                                    log.Write(LogLevel.Info, "ファイル操作を終えた: " & name)
                                Case FileOperationOutcome.Canceled
                                    log.Write(LogLevel.Info, String.Format(Globalization.CultureInfo.InvariantCulture, "ファイル操作を取り消した: {0}（0x{1:X8}）", name, result.HResult))
                                Case Else
                                    log.Write(LogLevel.Warning, String.Format(Globalization.CultureInfo.InvariantCulture, "ファイル操作が失敗した: {0}（0x{1:X8}、{2}）", name, result.HResult, result.Message))
                            End Select
                        End If
                        Return result
                    End Using
                End Function)
        End Function

    End Class

End Namespace
