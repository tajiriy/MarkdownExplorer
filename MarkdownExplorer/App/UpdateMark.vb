Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading

''' <summary>
''' 更新中の印（04 §10.1。M4-66）。更新用の exe が置き換えている間、名前付きミューテックス <c>Local\MarkdownExplorer.Update.&lt;キー&gt;</c> を持つ。
''' 本体は、VB のアプリケーションフレームワークの <c>OnInitialize</c>（Core を読む前）でこの印を確かめ、持たれていれば起動の引数を残して何も開かずに終わる
''' （置き換えを妨げないため。新旧の DLL を混ぜて読まないため）。<c>OnInitialize</c> から使うので、Core の型を使わない。
''' </summary>
Friend NotInheritable Class UpdateMark

    Private Sub New()
    End Sub

    ''' <summary>
    ''' exe のあるフォルダ（置き換える先）。<c>AppDomain.CurrentDomain.BaseDirectory</c> から末尾の <c>\</c> を除く。ドライブの根は <c>D:\</c> のまま返す
    ''' （<c>D:</c> は「D ドライブの今のフォルダ」になり、更新用の exe が引数を断って、アプリを閉じたきり止まった。B-UP-01）。
    ''' 更新の段取りでは、exe のフォルダをこの関数で求める（<c>OnInitialize</c> から使うので、Core の型を使わない）。
    ''' </summary>
    Friend Shared Function AppFolder() As String
        Return TrimFolder(AppDomain.CurrentDomain.BaseDirectory)
    End Function

    ''' <summary>フォルダのフルパスから末尾の <c>\</c> を除く（ドライブの根と UNC の共有の根は <c>\</c> を残す）。Core の同名の関数と同じ規則（Core を読めないので写している）。</summary>
    Friend Shared Function TrimFolder(folder As String) As String
        Dim full As String = Path.GetFullPath(folder)
        Dim root As String = Path.GetPathRoot(full)
        Dim trimmed As String = full.TrimEnd("\"c)
        If trimmed.Length <= root.TrimEnd("\"c).Length Then Return root.TrimEnd("\"c) & "\"
        Return trimmed
    End Function

    ''' <summary>
    ''' exe のあるフォルダのキー: <c>Path.GetFullPath</c> にし、末尾の <c>\</c> を除き、大文字にそろえた文字列の SHA-256 の先頭 16 文字（16 進の小文字）。
    ''' 更新用の exe には、これで作った名前を引数で渡す（計算し直させない）。
    ''' </summary>
    Friend Shared Function Key(folder As String) As String
        Dim normal As String = TrimFolder(folder).ToUpperInvariant()
        Using hash As SHA256 = SHA256.Create()
            Dim bytes As Byte() = hash.ComputeHash(Encoding.UTF8.GetBytes(normal))
            Return String.Concat(bytes.Take(8).Select(Function(b) b.ToString("x2", Globalization.CultureInfo.InvariantCulture)))
        End Using
    End Function

    ''' <summary>更新中の印のミューテックスの名前。</summary>
    Friend Shared Function MutexName(folder As String) As String
        Return "Local\MarkdownExplorer.Update." & Key(folder)
    End Function

    ''' <summary>更新中に起動されたときの引数を残すファイル（1 行に 1 回の起動）。</summary>
    Friend Shared Function ArgsFile(folder As String) As String
        Return Path.Combine(Path.GetTempPath(), "MarkdownExplorer.Update." & Key(folder) & ".args")
    End Function

    ' ---- 置き換えの途中で止まった後の知らせ（B-UP-02。M4-332） ----

    ''' <summary>
    ''' 置き換えの途中で止まったことを知らせた（この起動で。<c>OnInitialize</c> の知らせ）。起動後の片付け（<c>UpdateCoordinator.StartStartupMaintenance</c>）が、
    ''' 同じ知らせを重ねて出さないために見る。
    ''' </summary>
    Friend Shared Property InterruptedNoticeShown As Boolean

    ''' <summary>
    ''' 置き換えの記録（<c>update\journal.txt</c>。更新用の exe が置き換えの間だけ持つ）の場所。<c>OnInitialize</c> から使うので、Core の保存データの置き場所の型
    ''' （<c>AppDataPaths</c>）を使わずに、同じ場所を求める（Debug ビルドは、環境変数 <c>MDEXPLORER_DEBUG_DATA_DIR</c> に従う。ApplicationEvents の DataPaths と同じ）。
    ''' </summary>
    Friend Shared Function JournalFile() As String
        Dim root As String = Nothing
#If DEBUG Then
        root = Environment.GetEnvironmentVariable("MDEXPLORER_DEBUG_DATA_DIR")
#End If
        If String.IsNullOrEmpty(root) Then root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarkdownExplorer")
        Return Path.Combine(root, "update", "journal.txt")
    End Function

    ''' <summary>知らせの文（配布フォルダか、リリースのページの zip を展開し直す案内。取得元の設定は、Core を読む前なので見ない）。</summary>
    Friend Shared Function InterruptedNoticeText(folder As String) As String
        Return "前回の更新が途中で止まりました。新しい版と古い版のファイルが混ざり、動かないことがあります。" & vbCrLf & vbCrLf &
               "動かないときは、配布フォルダかリリースのページの zip を、次のフォルダに展開し直してください。" & vbCrLf &
               "（置き換える前のファイルは、このフォルダに *.old-update の名前で残っています）" & vbCrLf & vbCrLf & folder
    End Function

    ''' <summary>
    ''' 置き換えの記録が残っていれば（更新が途中で止まった）、起動の最初（<c>OnInitialize</c>。更新中の印が持たれていないときだけ）に知らせて、True を返す。
    ''' Core の型を使わない最小の作り（メッセージボックス）にして、新旧の混ざった本体が最初のウィンドウまで起動できなくても、利用者に届くようにする。
    ''' 記録の名前替え・一時のファイルの片付けは、起動できたときの片付けが行う。show は知らせを出す関数（単体テストで差し替える）。
    ''' </summary>
    Friend Shared Function NoticeInterruptedUpdate(journal As String, folder As String, show As Action(Of String)) As Boolean
        Try
            If IsHeld(folder) OrElse Not File.Exists(journal) Then Return False
            InterruptedNoticeShown = True
            show(InterruptedNoticeText(folder))
            Return True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is WaitHandleCannotBeOpenedException OrElse
                                   TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is Security.SecurityException
            ' 確かめられない。ふつうに起動する（起動後の片付けが、もう一度確かめる）
            Return False
        End Try
    End Function

    ''' <summary><c>OnInitialize</c> から呼ぶ。置き換えの途中で止まった後の最初の起動なら、メッセージボックスで知らせる。</summary>
    Friend Shared Sub NoticeInterruptedUpdate()
        NoticeInterruptedUpdate(JournalFile(), AppFolder(),
                                Sub(text As String)
                                    System.Windows.Forms.MessageBox.Show(text, "MarkdownExplorer の更新", System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Warning)
                                End Sub)
    End Sub

    ''' <summary>印が持たれているか（ほかのプロセスが持っていれば True）。</summary>
    Friend Shared Function IsHeld(folder As String) As Boolean
        Dim mark As Mutex = Nothing
        If Not Mutex.TryOpenExisting(MutexName(folder), mark) Then Return False
        Using mark
            Try
                If mark.WaitOne(0) Then
                    mark.ReleaseMutex()
                    Return False
                End If
                Return True
            Catch ex As AbandonedMutexException
                ' 持っていたプロセスが終わっていた（印は取れた）
                mark.ReleaseMutex()
                Return False
            End Try
        End Using
    End Function

    ''' <summary>
    ''' 起動を見送るか（<c>OnInitialize</c> から呼ぶ）。<c>--updated-from=</c>・<c>--update-failed</c> の起動（更新用の exe が起動したもの）は見送らない。
    ''' 印が持たれていれば、起動の引数をファイルに残して True（何も開かずに終わる）。確かめられないとき（想定外）は、ふつうに起動する。
    ''' </summary>
    Friend Shared Function ShouldDefer(arguments As IEnumerable(Of String)) As Boolean
        Dim items As List(Of String) = If(arguments, Enumerable.Empty(Of String)()).ToList()
        If items.Any(Function(item) item IsNot Nothing AndAlso (item.StartsWith("--updated-from=", StringComparison.OrdinalIgnoreCase) OrElse
                                                                 String.Equals(item, "--update-failed", StringComparison.OrdinalIgnoreCase))) Then Return False
        Try
            Dim folder As String = AppFolder()
            If Not IsHeld(folder) Then Return False
            File.AppendAllText(ArgsFile(folder), Update.CommandLineText.Join(items) & Environment.NewLine, New UTF8Encoding(False))
            Return True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is WaitHandleCannotBeOpenedException OrElse
                                   TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is Security.SecurityException
            ' 確かめられない（記録する先もまだない）。ふつうに起動する
            Return False
        End Try
    End Function

End Class
