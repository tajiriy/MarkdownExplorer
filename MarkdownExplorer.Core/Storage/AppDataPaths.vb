Imports System.IO

Namespace Storage

    ''' <summary>
    ''' 保存データの置き場所を 1 か所で決める（04 §11）。既定の根は <c>%LOCALAPPDATA%\MarkdownExplorer\</c>。
    ''' 根を引数で受け取るので、テストでは一時フォルダに向けられる（実際の保存先を読み書きしない。CLAUDE.md）。
    ''' このクラスはパスを組み立てるだけで、ファイルやフォルダには触れない（作るのは使う側）。
    ''' </summary>
    Public NotInheritable Class AppDataPaths

        ''' <summary>%LOCALAPPDATA% の下に作るフォルダの名前。</summary>
        Public Const FolderName As String = "MarkdownExplorer"

        ''' <summary>保存データの根（絶対パス）を指定して作る。</summary>
        ''' <exception cref="ArgumentException">根が空か、絶対パスでない。</exception>
        Public Sub New(root As String)
            If String.IsNullOrWhiteSpace(root) Then Throw New ArgumentException("保存先の根が空です。", NameOf(root))
            If Not IsFullyQualified(root) Then Throw New ArgumentException("保存先の根は絶対パスで指定します: " & root, NameOf(root))
            Me.Root = Path.GetFullPath(root)
        End Sub

        ''' <summary>
        ''' ドライブ名と区切りで始まる（<c>C:\…</c>）か、UNC（<c>\\server\share…</c>）か。
        ''' <c>Path.IsPathRooted</c> は <c>\foo</c>・<c>C:foo</c> も真にするが、これらは現在のドライブ・フォルダで解釈されるので受け付けない。
        ''' </summary>
        Private Shared Function IsFullyQualified(target As String) As Boolean
            If target.Length >= 3 AndAlso Char.IsLetter(target(0)) AndAlso target(1) = ":"c AndAlso IsSeparator(target(2)) Then Return True
            Return target.Length >= 3 AndAlso IsSeparator(target(0)) AndAlso IsSeparator(target(1)) AndAlso Not IsSeparator(target(2))
        End Function

        Private Shared Function IsSeparator(c As Char) As Boolean
            Return c = Path.DirectorySeparatorChar OrElse c = Path.AltDirectorySeparatorChar
        End Function

        ''' <summary>既定の保存先（<c>%LOCALAPPDATA%\MarkdownExplorer\</c>）で作る。</summary>
        Public Shared Function CreateDefault() As AppDataPaths
            Dim localAppData As String = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            Return New AppDataPaths(Path.Combine(localAppData, FolderName))
        End Function

        ''' <summary>保存データの根。</summary>
        Public ReadOnly Property Root As String

        ''' <summary>
        ''' 保存データを使っている印の名前付きミューテックスの名前（04 §10、M2-00f。版・ビルドの違う exe が、同じ保存データを同時に使わないように）。
        ''' 根のパス（大文字小文字・末尾の区切りの違いは同じとみなす）の SHA-256 の先頭 16 桁。Local\ なので、同じセッションの中だけで効く（同じユーザーが
        ''' 別のセッション〔リモート デスクトップと手元の画面など〕で同時に起動したときは効かない。単一インスタンスの仕組みも同じ。個人用のツールなので受け入れる）。
        ''' </summary>
        Public ReadOnly Property DataLockName As String
            Get
                Dim key As String = Root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).ToUpperInvariant()
                Using sha As Security.Cryptography.SHA256 = Security.Cryptography.SHA256.Create()
                    Dim hash As Byte() = sha.ComputeHash(Text.Encoding.UTF8.GetBytes(key))
                    Return "Local\MarkdownExplorer.Data." & String.Concat(hash.Take(8).Select(Function(b) b.ToString("x2", Globalization.CultureInfo.InvariantCulture)))
                End Using
            End Get
        End Property

        ''' <summary>設定、索引ルート、除外ルール、ウィンドウの状態（JSON）。</summary>
        Public ReadOnly Property SettingsFile As String
            Get
                Return Path.Combine(Root, "settings.json")
            End Get
        End Property

        ''' <summary>名前索引のスナップショットを置くフォルダ。</summary>
        Public ReadOnly Property IndexFolder As String
            Get
                Return Path.Combine(Root, "index")
            End Get
        End Property

        ''' <summary>名前索引のスナップショット（独自バイナリ。04 §4.5）。</summary>
        Public ReadOnly Property IndexSnapshotFile As String
            Get
                Return Path.Combine(IndexFolder, "index.bin")
            End Get
        End Property

        ''' <summary>ピン・グループ、利用履歴（SQLite）。</summary>
        Public ReadOnly Property AppDatabaseFile As String
            Get
                Return Path.Combine(Root, "app.db")
            End Get
        End Property

        ''' <summary>本文索引（SQLite FTS5）。</summary>
        Public ReadOnly Property FullTextDatabaseFile As String
            Get
                Return Path.Combine(Root, "fulltext.db")
            End Get
        End Property

        ''' <summary>WebView2 のユーザーデータ（exe の隣に作らせない。04 §7）。</summary>
        Public ReadOnly Property WebView2Folder As String
            Get
                Return Path.Combine(Root, "WebView2")
            End Get
        End Property

        ''' <summary>ログ（日ごと、7 日間保持。04 §12）。</summary>
        Public ReadOnly Property LogsFolder As String
            Get
                Return Path.Combine(Root, "logs")
            End Get
        End Property

        ''' <summary>
        ''' 起動の JIT の記録（.NET Framework の Multicore JIT のプロファイル。起動のしかた〔ビューワ・エクスプローラ〕ごとに 1 つ。消しても、次の起動が
        ''' 少し遅くなるだけ。04 §10・§11、M2-57）。
        ''' </summary>
        Public ReadOnly Property JitProfileFolder As String
            Get
                Return Path.Combine(Root, "jit")
            End Get
        End Property

        ''' <summary>独自スタイルの既定のフォルダ（02 §7.8・04 §11。M4-73。追加するとき・開くときに作る。アプリは中身を消さない）。</summary>
        Public ReadOnly Property StylesFolder As String
            Get
                Return Path.Combine(Root, "styles")
            End Get
        End Property

        ''' <summary>ピン・グループの自動バックアップ（直近 10 世代）。</summary>
        Public ReadOnly Property BackupsFolder As String
            Get
                Return Path.Combine(Root, "backups")
            End Get
        End Property

        ''' <summary>更新のダウンロード・展開したもの・置き換えの記録（02 §11.3。04 §10.1・§11。M4-64）。</summary>
        Public ReadOnly Property UpdateFolder As String
            Get
                Return Path.Combine(Root, "update")
            End Get
        End Property

        ''' <summary>
        ''' 一時フォルダ（02 §5.6・04 §11・§15。M4-106。zip の中のファイルを取り出す置き場など。起動ごとのフォルダ〔<c>run-&lt;乱数&gt;</c>〕を下に作る）。
        ''' この下のパスは、利用として記録しない（04 §15）。
        ''' </summary>
        Public ReadOnly Property TempFolder As String
            Get
                Return Path.Combine(Root, "temp")
            End Get
        End Property

        ''' <summary>起動ごとの一時フォルダの名前の頭（<c>run-&lt;乱数&gt;</c>）。</summary>
        Public Const RunFolderPrefix As String = "run-"

        ''' <summary>
        ''' 起動ごとの一時フォルダ（<c>temp\run-&lt;runId&gt;</c>。04 §11・§15。M4-107。初めて要ったときに作る。前の起動のものは、次の起動のときに消す）。
        ''' runId は英数字だけ（<see cref="TempFolderCleaner.NewRunId"/>）。
        ''' </summary>
        ''' <exception cref="ArgumentException">runId が空か、英数字でない文字を含む。</exception>
        Public Function RunTempFolder(runId As String) As String
            If String.IsNullOrEmpty(runId) OrElse Not runId.All(Function(c) c < ChrW(128) AndAlso Char.IsLetterOrDigit(c)) Then
                Throw New ArgumentException("起動ごとの一時フォルダの名前は英数字だけにします: " & runId, NameOf(runId))
            End If
            Return Path.Combine(TempFolder, RunFolderPrefix & runId)
        End Function

        ''' <summary>置き換えの記録（更新用の exe が書き、終えたら消す。残っていれば途中で止まった。02 §11.4）。</summary>
        Public ReadOnly Property UpdateJournalFile As String
            Get
                Return Path.Combine(UpdateFolder, "journal.txt")
            End Get
        End Property

    End Class

End Namespace
