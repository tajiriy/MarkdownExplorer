Imports System.Runtime.InteropServices
Imports System.Runtime.InteropServices.ComTypes
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging

Namespace Platform

    ''' <summary>ショートカットを作る項目（パスとフォルダか。M4-113）。</summary>
    Friend NotInheritable Class ShortcutSource

        Friend Sub New(path As String, isFolder As Boolean)
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            Me.Path = path
            Me.IsFolder = isFolder
        End Sub

        ''' <summary>項目のパス（ふだんの形）。</summary>
        Friend ReadOnly Property Path As String

        ''' <summary>フォルダか（ドライブの直下・共有もフォルダ）。</summary>
        Friend ReadOnly Property IsFolder As Boolean

    End Class

    ''' <summary>ショートカットを作った結果（<see cref="ShortcutCreator.CreateAsync"/>）。</summary>
    Friend NotInheritable Class ShortcutCreation

        Friend Sub New(created As List(Of String), failure As Exception, failedSource As ShortcutSource, folderDenied As Boolean, canceled As Boolean)
            Me.Created = created
            Me.Failure = failure
            Me.FailedSource = failedSource
            Me.FolderDenied = folderDenied
            Me.Canceled = canceled
        End Sub

        ''' <summary>作ったショートカットのパス（作った順。ふだんの形）。</summary>
        Friend ReadOnly Property Created As List(Of String)

        ''' <summary>途中で作れなかったときの例外（すべて作れたら Nothing）。それまでに作ったものは残っている。</summary>
        Friend ReadOnly Property Failure As Exception

        ''' <summary>作れなかった項目（すべて作れたら Nothing）。</summary>
        Friend ReadOnly Property FailedSource As ShortcutSource

        ''' <summary>
        ''' 最初の項目の名前を押さえようとして、フォルダに書けなかった（アクセス拒否・書き込みを禁じたメディア。何も作っていない）。項目のメニューでは、
        ''' デスクトップに作るかを確かめる（02 §5.4）。
        ''' </summary>
        Friend ReadOnly Property FolderDenied As Boolean

        ''' <summary>取り消されたので、残りの項目を作らずにやめた（ウィンドウを閉じるとき。作ったものは残っている）。</summary>
        Friend ReadOnly Property Canceled As Boolean

    End Class

    ''' <summary>名前が長すぎる・パスが OS で作れない長さのときの例外（Message に知らせの文を入れる）。</summary>
    Friend NotInheritable Class ShortcutNameException
        Inherits IO.IOException

        Friend Sub New(message As String)
            MyBase.New(message)
        End Sub

    End Class

    ''' <summary>ショートカットを置くフォルダに書けない（アクセス拒否・書き込みを禁じたメディア）ときの例外。InnerException が元の例外。</summary>
    Friend NotInheritable Class ShortcutFolderDeniedException
        Inherits IO.IOException

        Friend Sub New(inner As Exception)
            MyBase.New(inner.Message, inner)
        End Sub

    End Class

    ''' <summary>
    ''' 出しているショートカットの作成ウィザード（<see cref="ShortcutCreator.StartWizardAsync"/>。M4-114）。TooLongPath があれば、ウィザードを出していない
    ''' （置くファイルのパスがウィザードに渡せない）。
    ''' </summary>
    Friend NotInheritable Class ShortcutWizard

        Friend Sub New(process As Process, placeholderPath As String, tooLongPath As String)
            Me.Process = process
            Me.PlaceholderPath = placeholderPath
            Me.TooLongPath = tooLongPath
        End Sub

        ''' <summary>ウィザードのプロセス（rundll32。出していなければ Nothing）。</summary>
        Friend ReadOnly Property Process As Process

        ''' <summary>置いたファイル（ふだんの形。出していなければ Nothing）。</summary>
        Friend ReadOnly Property PlaceholderPath As String

        ''' <summary>ウィザードに渡せないパス（渡せたら Nothing）。</summary>
        Friend ReadOnly Property TooLongPath As String

    End Class

    ''' <summary>
    ''' ショートカット（.lnk）を作る（02 §5.4、04 §9 の「ショートカットの作成」。M4-113〜M4-115）。名前は Core の <see cref="ShortcutNames"/> で決める。項目ごとに、
    ''' リンク先の ID リストを先に作り、それから最後の名前を空のファイルで押さえて、<c>IShellLinkW</c> で保存する（押さえてからは保存だけ。ショートカットの種類は
    ''' 複製する）。シェル API なので、UI スレッドの外の STA スレッドで呼ぶ（04 §14）。「新規作成 ▸ ショートカット」では、空のファイルを置いて OS の
    ''' 「ショートカットの作成」ウィザードを起こす（M4-114）。
    ''' </summary>
    Friend NotInheritable Class ShortcutCreator

        Private Sub New()
        End Sub

        ''' <summary>名前を押さえるときに、同じ名前の項目が先にできていたら、次の番号で試し直す回数。</summary>
        Private Const ReserveTries As Integer = 10

        ''' <summary>ファイルがある（ERROR_FILE_EXISTS・ERROR_ALREADY_EXISTS）。</summary>
        Private Const ErrorFileExists As Integer = 80
        Private Const ErrorAlreadyExists As Integer = 183

        ''' <summary>書き込みを禁じたメディア（ERROR_WRITE_PROTECT）。</summary>
        Private Const ErrorWriteProtect As Integer = 19

        ''' <summary>
        ''' sources のショートカットを、フォルダ folder に順に作る（STA の作業スレッドで）。途中の項目で作れなければ、そこでやめて（作ったものは残す）、
        ''' 例外と項目を結果に入れる。最初の項目の名前を押さえようとしてフォルダに書けなければ、FolderDenied を立てる（何も作っていない）。cancellation が
        ''' 取り消されたら、作っている項目を終えてから、残りを作らずにやめる（Canceled）。longPathsEnabled は OS の長いパスの設定（作れない長さかの判断に使う。
        ''' 01 §7.3）。log は、押さえたファイルを消せなかったときの記録先。
        ''' </summary>
        Friend Shared Function CreateAsync(sources As IList(Of ShortcutSource), folder As String, longPathsEnabled As Boolean, log As ILog,
                                           cancellation As CancellationToken) As Task(Of ShortcutCreation)
            If sources Is Nothing Then Throw New ArgumentNullException(NameOf(sources))
            If String.IsNullOrEmpty(folder) Then Throw New ArgumentException("パスが空です。", NameOf(folder))
            Dim items As New List(Of ShortcutSource)(sources)
            Return StaWorker.RunAsync("ShortcutCreator", Function() Create(items, folder, longPathsEnabled, log, cancellation))
        End Function

        Private Shared Function Create(sources As List(Of ShortcutSource), folder As String, longPathsEnabled As Boolean, log As ILog,
                                       cancellation As CancellationToken) As ShortcutCreation
            Dim created As New List(Of String)()
            For Each source As ShortcutSource In sources
                If cancellation.IsCancellationRequested Then Return New ShortcutCreation(created, Nothing, Nothing, folderDenied:=False, canceled:=True)
                Try
                    created.Add(CreateOne(source, folder, longPathsEnabled, log))
                Catch ex As ShortcutFolderDeniedException When created.Count = 0
                    ' 書けないフォルダ（Program Files・ドライブの直下など）。項目のメニューでは、呼び出し側がデスクトップに作るかを確かめる
                    Return New ShortcutCreation(created, ex.InnerException, source, folderDenied:=True, canceled:=False)
                Catch ex As ShortcutFolderDeniedException
                    Return New ShortcutCreation(created, ex.InnerException, source, folderDenied:=False, canceled:=False)
                Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is COMException OrElse
                                           TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException
                    ' 見つからない・つながらない・空きがない・名前が長すぎるなど（想定内。シェルの HRESULT によって例外の型が変わる）
                    Return New ShortcutCreation(created, ex, source, folderDenied:=False, canceled:=False)
                Catch ex As Exception
                    ' 想定外（HRESULT によっては NotImplementedException・InvalidCastException などになる）。記録し、それまでに作ったものを結果に入れて返す
                    ' （呼び出し側が索引に反映して知らせる。作ったものを知らないまま終わらせない）
                    log.Write(LogLevel.Error, "ショートカットを作る途中で想定外のエラー: " & source.Path & " → " & folder, ex)
                    Return New ShortcutCreation(created, ex, source, folderDenied:=False, canceled:=False)
                End Try
            Next
            Return New ShortcutCreation(created, Nothing, Nothing, folderDenied:=False, canceled:=False)
        End Function

        ''' <summary>
        ''' source のショートカットを folder に 1 つ作り、そのパスを返す。リンク先の ID リストを先に作り（作れなければ、何も押さえずに例外）、それから名前を押さえて
        ''' 保存する。保存できなければ押さえたファイルを消して例外。ショートカットの種類（.lnk など）は、あることを確かめてから押さえて複製する。
        ''' </summary>
        Private Shared Function CreateOne(source As ShortcutSource, folder As String, longPathsEnabled As Boolean, log As ILog) As String
            Dim itemName As String = FolderPath.GetName(source.Path)
            ' 根元（ドライブの直下・共有。パンくずの根元の階層）は、OS の表示名から名前を作る（M4-115）
            If itemName Is Nothing Then itemName = ShortcutNames.RootItemName(source.Path, DisplayNameOf(source.Path))
            Dim baseName As String = ShortcutNames.BaseNameFor(itemName, source.IsFolder)
            ' 名前が長すぎるものは、リンク先を確かめる前に断る（番号を付けると、もっと長くなる）
            If FileNameRules.Check(baseName) = FileNameProblem.TooLong Then Throw TooLongName()
            If ShortcutNames.IsShortcutFile(itemName, source.IsFolder) Then
                ' ショートカットは複製する（標準エクスプローラと同じ。押さえたファイルに上書きする）。ないものは押さえる前に断る
                If Not IO.File.Exists(LongPath.ToExtended(source.Path)) Then Throw New IO.FileNotFoundException("ファイルが見つかりません。", source.Path)
                Dim copyPath As String = Reserve(folder, baseName, longPathsEnabled)
                Try
                    IO.File.Copy(LongPath.ToExtended(source.Path), LongPath.ToExtended(copyPath), overwrite:=True)
                Catch
                    DeleteQuietly(copyPath, log)
                    Throw
                End Try
                Return copyPath
            End If
            Dim link As ShellLinkResolver.IShellLinkW = PrepareLink(source)
            Try
                Dim path As String = Reserve(folder, baseName, longPathsEnabled)
                Try
                    ' シェル API なので、パスには \\?\ を付けない（04 §9）
                    DirectCast(link, IPersistFile).Save(LongPath.ToNormal(path), True)
                Catch
                    DeleteQuietly(path, log)
                    Throw
                End Try
                Return path
            Finally
                Marshal.ReleaseComObject(link)
            End Try
        End Function

        ''' <summary>
        ''' folder に baseName（重なれば番号を付けた名前）の空のファイルを作って押さえ、そのパスを返す。名前を決めてから作るまでに同じ名前の項目が
        ''' できていたら、次の番号で試し直す。名前が長すぎる・OS が作れない長さなら <see cref="ShortcutNameException"/>、フォルダに書けなければ
        ''' <see cref="ShortcutFolderDeniedException"/>。
        ''' </summary>
        Private Shared Function Reserve(folder As String, baseName As String, longPathsEnabled As Boolean) As String
            For attempt As Integer = 1 To ReserveTries
                Dim name As String = FileNameRules.UniqueFileName(baseName, Function(candidate) Exists(IO.Path.Combine(folder, candidate)))
                If name Is Nothing Then Throw New ShortcutNameException("ショートカットの名前を決められませんでした")
                If FileNameRules.Check(name) = FileNameProblem.TooLong Then Throw TooLongName()
                Dim path As String = IO.Path.Combine(folder, name)
                If ShellPathLimit.IsTooLongForNewFile(path, longPathsEnabled) Then Throw New ShortcutNameException(ShellPathLimit.DescribeNewFile(path))
                Try
                    Using stream As New IO.FileStream(LongPath.ToExtended(path), IO.FileMode.CreateNew, IO.FileAccess.Write, IO.FileShare.None)
                    End Using
                    Return path
                Catch ex As IO.IOException When IsExists(ex)
                    ' 確かめた後に同じ名前の項目ができた。次の番号で試し直す
                Catch ex As UnauthorizedAccessException When Exists(path)
                    ' 確かめた後に同じ名前のフォルダができた（フォルダの名前でファイルを作ると、アクセス拒否になる）。次の番号で試し直す
                Catch ex As UnauthorizedAccessException
                    Throw New ShortcutFolderDeniedException(ex)
                Catch ex As IO.IOException When (ex.HResult And &HFFFF) = ErrorWriteProtect
                    Throw New ShortcutFolderDeniedException(ex)
                End Try
            Next
            Throw New ShortcutNameException("ショートカットの名前を決められませんでした")
        End Function

        ''' <summary>名前が長すぎるときの例外（知らせの文を入れる）。</summary>
        Private Shared Function TooLongName() As ShortcutNameException
            Return New ShortcutNameException("名前が長すぎます（" & FileNameRules.MaxLength.ToString(Globalization.CultureInfo.InvariantCulture) & " 文字まで）")
        End Function

        ''' <summary>
        ''' source を指すショートカットを、保存する前まで用意する（呼び出し側が保存し、<c>Marshal.ReleaseComObject</c> で放す）。リンク先は ID リストで、作れなければ
        ''' 例外（見つからない・アクセス拒否・つながらないなど。パスだけのリンクは作らない。02 §5.4）。ファイルなら作業フォルダを親にする（標準エクスプローラと
        ''' 同じ。260 文字以上の親は付けない）。
        ''' </summary>
        Private Shared Function PrepareLink(source As ShortcutSource) As ShellLinkResolver.IShellLinkW
            Dim link As ShellLinkResolver.IShellLinkW = DirectCast(Activator.CreateInstance(Type.GetTypeFromCLSID(ShellLinkResolver.CLSID_ShellLink)), ShellLinkResolver.IShellLinkW)
            Try
                Dim target As String = LongPath.ToNormal(source.Path)
                Dim pidl As IntPtr = ShellItemIds.Parse(target)
                Try
                    Marshal.ThrowExceptionForHR(link.SetIDList(pidl))
                Finally
                    ShellItemIds.Free(pidl)
                End Try
                If Not source.IsFolder Then
                    Dim parent As String = FolderPath.GetParent(target)
                    If parent IsNot Nothing Then
                        parent = LongPath.ToNormal(parent)
                        If parent.Length < ShellPathLimit.MaxPath Then Marshal.ThrowExceptionForHR(link.SetWorkingDirectory(parent))
                    End If
                End If
                Return link
            Catch
                Marshal.ReleaseComObject(link)
                Throw
            End Try
        End Function

        ''' <summary>根元（ドライブの直下・共有）の OS の表示名（「ローカル ディスク (C:)」など。取れなければ Nothing）。STA の作業スレッドで呼ぶ。</summary>
        Private Shared Function DisplayNameOf(root As String) As String
            Dim info As ShellDriveInfo = ShellIcons.ForDrive(LongPath.ToNormal(root))
            If info Is Nothing Then Return Nothing
            If info.Image IsNot Nothing Then info.Image.Dispose()
            Return info.DisplayName
        End Function

        ''' <summary>
        ''' 出しているウィザードの置いたファイル（ふだんの形。大文字小文字によらない）。終わるまで、次に置くファイルの名前と重ねない（ウィザードがキャンセルで
        ''' 消した直後に同じ名前で置くと、前のウィザードの片付けが新しいファイルを消すため。02 §5.4。07 §1 の 360）。
        ''' </summary>
        Private Shared ReadOnly ActivePlaceholders As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

        ''' <summary>
        ''' フォルダ folder に置くファイル（「新しいショートカット.lnk」。重なれば番号を付ける。出しているほかのウィザードの置いたファイルの名前とも重ねない）を
        ''' 作り、OS の「ショートカットの作成」ウィザードを起こす（UI スレッドの外で。M4-114）。置くファイルのパスがウィザードに渡せなければ、何もせずに
        ''' TooLongPath を入れて返す。置けない・起こせないときは例外（起こせなければ置いたファイルを消す）。ウィザードは、完了すると付けた名前でショートカットを
        ''' 作って置いたファイルを消し、キャンセルすると置いたファイルを消す（07 §1 の 359）。終わりは <see cref="WaitWizardAsync"/> で待つ。
        ''' </summary>
        Friend Shared Function StartWizardAsync(folder As String, log As ILog) As Task(Of ShortcutWizard)
            If String.IsNullOrEmpty(folder) Then Throw New ArgumentException("パスが空です。", NameOf(folder))
            Return Task.Run(Function() StartWizard(folder, log))
        End Function

        Private Shared Function StartWizard(folder As String, log As ILog) As ShortcutWizard
            Dim placeholder As String = Nothing
            For attempt As Integer = 1 To ReserveTries
                Dim name As String = FileNameRules.UniqueFileName(ShortcutNames.NewShortcutName, Function(candidate) IsPlaceholderTaken(IO.Path.Combine(folder, candidate)))
                If name Is Nothing Then Throw New ShortcutNameException("ショートカットの名前を決められませんでした")
                Dim path As String = IO.Path.Combine(folder, name)
                If Not ShortcutNames.CanUseWizard(path) Then Return New ShortcutWizard(Nothing, Nothing, path)
                Try
                    Using stream As New IO.FileStream(LongPath.ToExtended(path), IO.FileMode.CreateNew, IO.FileAccess.Write, IO.FileShare.None)
                    End Using
                    placeholder = path
                    Exit For
                Catch ex As IO.IOException When IsExists(ex)
                    ' 確かめた後に同じ名前の項目ができた。次の番号で試し直す
                End Try
            Next
            If placeholder Is Nothing Then Throw New ShortcutNameException("ショートカットの名前を決められませんでした")
            SyncLock ActivePlaceholders
                ActivePlaceholders.Add(LongPath.ToNormal(placeholder))
            End SyncLock
            ' rundll32 と appwiz.cpl は System32 の絶対パスで渡し、作業フォルダも System32 にする（今のフォルダの同じ名前の DLL を読ませない。04 §9）
            Dim system As String = Environment.GetFolderPath(Environment.SpecialFolder.System)
            Dim info As New ProcessStartInfo(IO.Path.Combine(system, "rundll32.exe"),
                                             ShortcutNames.WizardArguments(IO.Path.Combine(system, "appwiz.cpl"), placeholder)) With {
                .UseShellExecute = False,
                .WorkingDirectory = system}
            Try
                Dim process As Process = Process.Start(info)
                If process Is Nothing Then Throw New InvalidOperationException("ウィザードを起こせませんでした")
                Return New ShortcutWizard(process, placeholder, Nothing)
            Catch
                DeleteQuietly(placeholder, log)
                ForgetPlaceholder(placeholder)
                Throw
            End Try
        End Function

        ''' <summary>
        ''' ウィザードが閉じるのを待ち（スレッドを止めずに）、置いたファイルが空のまま残っていれば消す（ウィザードが途中で落ちた・終わらされたときなど。0 バイトの
        ''' ファイルだけ）。プロセスを片付け、置いたファイルの名前を放す。
        ''' </summary>
        Friend Shared Async Function WaitWizardAsync(wizard As ShortcutWizard, log As ILog) As Task
            If wizard Is Nothing OrElse wizard.Process Is Nothing Then Return
            Dim process As Process = wizard.Process
            Try
                Dim exited As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
                AddHandler process.Exited, Sub(sender, e) exited.TrySetResult(True)
                process.EnableRaisingEvents = True
                If process.HasExited Then exited.TrySetResult(True)
                Await exited.Task.ConfigureAwait(False)
                Dim leftover As New IO.FileInfo(LongPath.ToExtended(wizard.PlaceholderPath))
                If leftover.Exists AndAlso leftover.Length = 0 Then
                    log.Write(LogLevel.Info, "ショートカットのウィザードが閉じた後に、空の置いたファイルが残っていたので消す: " & wizard.PlaceholderPath)
                    DeleteQuietly(wizard.PlaceholderPath, log)
                End If
            Finally
                process.Dispose()
                ForgetPlaceholder(wizard.PlaceholderPath)
            End Try
        End Function

        ''' <summary>path が、ある項目か、出しているウィザードの置いたファイルか（置くファイルの名前に使わない）。</summary>
        Private Shared Function IsPlaceholderTaken(path As String) As Boolean
            SyncLock ActivePlaceholders
                If ActivePlaceholders.Contains(LongPath.ToNormal(path)) Then Return True
            End SyncLock
            Return Exists(path)
        End Function

        ''' <summary>置いたファイルの名前を放す（次に置くファイルの名前に使えるようにする）。</summary>
        Private Shared Sub ForgetPlaceholder(path As String)
            SyncLock ActivePlaceholders
                ActivePlaceholders.Remove(LongPath.ToNormal(path))
            End SyncLock
        End Sub

        ''' <summary>path の項目（ファイル・フォルダ・隠しも）があるか（<c>\\?\</c> を付けて調べる。04 §4.3）。</summary>
        Private Shared Function Exists(path As String) As Boolean
            Dim extended As String = LongPath.ToExtended(path)
            Return IO.File.Exists(extended) OrElse IO.Directory.Exists(extended)
        End Function

        ''' <summary>ファイルがあるための失敗か。</summary>
        Private Shared Function IsExists(ex As IO.IOException) As Boolean
            Dim code As Integer = ex.HResult And &HFFFF
            Return code = ErrorFileExists OrElse code = ErrorAlreadyExists
        End Function

        ''' <summary>押さえた・置いたファイルを消す（消せなくても、作れなかったことのほうを伝えるので、ここでは投げずに記録する）。</summary>
        Private Shared Sub DeleteQuietly(path As String, log As ILog)
            Try
                IO.File.Delete(LongPath.ToExtended(path))
            Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                ' 消せなかった（使われている・アクセス拒否）。空のファイルが残るだけ
                log.Write(LogLevel.Warning, "押さえた・置いた空のファイルを消せなかった: " & path, ex)
            End Try
        End Sub

    End Class

End Namespace
