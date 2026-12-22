Imports System.Globalization
Imports System.IO
Imports MarkdownExplorer.Updater.Update

''' <summary>
''' 更新用の exe の引数（04 §10.1。版をまたいで使うので固定。名前付きの 1 語の形 <c>--名前=値</c>。知らない引数は無視する）。
''' 足りない・形が違う・置き換え元と先が同じか入れ子・自分が置き換え先の中から動いている、のどれかなら <see cref="Parse"/> は Nothing（何もしない）。
''' </summary>
Public NotInheritable Class UpdaterArguments

    ''' <summary>元のプロセスの ID。</summary>
    Public Property ProcessId As Integer
    ''' <summary>元のプロセスの開始時刻（UTC の ticks。ID が別のプロセスに使い回されたときに見分ける）。</summary>
    Public Property ProcessStartedTicks As Long
    ''' <summary>元のプロセスが持つ保存データのミューテックスの名前（取れたら、元のプロセスが終わった）。</summary>
    Public Property DataMutex As String
    ''' <summary>更新中の印のミューテックスの名前（元のプロセスが作って渡す）。</summary>
    Public Property UpdateMutex As String
    ''' <summary>更新中に起動されたときの引数を残すファイル。</summary>
    Public Property ArgsFile As String
    ''' <summary>展開した新しい版のフォルダ（根のフォルダの中）。</summary>
    Public Property Source As String
    ''' <summary>exe のあるフォルダ（置き換える先）。</summary>
    Public Property Target As String
    ''' <summary>保存データの置き場所（ログ・記録を書く）。</summary>
    Public Property DataFolder As String
    ''' <summary>元の版（X.Y.Z）。</summary>
    Public Property FromVersion As String
    ''' <summary>新しい版（X.Y.Z）。</summary>
    Public Property ToVersion As String
    ''' <summary>新しい版で開くフォルダか文書（ないこともある）。</summary>
    Public Property OpenPath As String
    ''' <summary>
    ''' 配布フォルダ（配布フォルダから更新するときだけ。戻せなかったときの案内に使う。02 §11.5）。ない・形が違うときは Nothing（リリースのページを案内する）。
    ''' </summary>
    Public Property PackageFrom As String

    ''' <summary>本体の exe の名前。</summary>
    Public Const MainExeName As String = "MarkdownExplorer.exe"

    ''' <summary>
    ''' 引数を読む。selfPath は、この exe のパス（置き換え先の中から動いていないかを見る）。必須のものがそろわない・形が違うときは Nothing。
    ''' </summary>
    Public Shared Function Parse(args As IEnumerable(Of String), selfPath As String) As UpdaterArguments
        Dim problem As String = Nothing
        Return Parse(args, selfPath, problem)
    End Function

    ''' <summary>引数を読む。Nothing のとき、problem に、読めなかったわけ（ログと知らせに使う）を返す。</summary>
    Public Shared Function Parse(args As IEnumerable(Of String), selfPath As String, ByRef problem As String) As UpdaterArguments
        problem = Nothing
        Dim result As UpdaterArguments = ParseFields(args, problem)
        If result Is Nothing Then Return Nothing
        ' 置き換え元と先が同じか入れ子なら、置き換えない
        If IsSameOrInside(result.Source, result.Target) OrElse IsSameOrInside(result.Target, result.Source) Then
            problem = "置き換え元と置き換え先が重なっている"
            Return Nothing
        End If
        ' 自分は、置き換え元（展開した新しい版）のフォルダから動いているはず。置き換え先の中から動いているなら（利用者が exe のあるフォルダの更新用の exe を
        ' ダブルクリックしたなど）、何もしない（S-19）
        Dim selfFolder As String = FullPathOf(Path.GetDirectoryName(If(selfPath, "")))
        If selfFolder Is Nothing OrElse IsSameOrInside(selfFolder, result.Target) OrElse
           Not String.Equals(selfFolder, result.Source, StringComparison.OrdinalIgnoreCase) Then
            problem = "更新用の exe が、置き換え元のフォルダから動いていない"
            Return Nothing
        End If
        If Not File.Exists(Path.Combine(result.Source, MainExeName)) Then
            problem = "置き換え元に " & MainExeName & " がない"
            Return Nothing
        End If
        ' 置き換え先は、本体の exe があるフォルダ（任意のフォルダを置き換えない。S-19）
        If Not File.Exists(Path.Combine(result.Target, MainExeName)) Then
            problem = "置き換え先に " & MainExeName & " がない"
            Return Nothing
        End If
        Return result
    End Function

    ''' <summary>
    ''' 引数の形だけを読む（ファイルシステムは見ない）。必須のものがそろわない・形が違うときは Nothing（problem にわけ）。
    ''' </summary>
    Friend Shared Function ParseFields(args As IEnumerable(Of String), ByRef problem As String) As UpdaterArguments
        problem = Nothing
        If args Is Nothing Then Return Nothing
        Dim values As Dictionary(Of String, String) = ValuesOf(args)
        Dim result As New UpdaterArguments()
        Dim pid As Integer
        Dim started As Long
        If Not Integer.TryParse(ValueOf(values, UpdaterCommandLine.ProcessIdName), NumberStyles.None, CultureInfo.InvariantCulture, pid) OrElse pid <= 0 Then
            problem = "--pid の形が違う"
            Return Nothing
        End If
        If Not Long.TryParse(ValueOf(values, UpdaterCommandLine.StartedName), NumberStyles.None, CultureInfo.InvariantCulture, started) OrElse started <= 0 Then
            problem = "--started の形が違う"
            Return Nothing
        End If
        result.ProcessId = pid
        result.ProcessStartedTicks = started
        result.DataMutex = ValueOf(values, UpdaterCommandLine.DataMutexName)
        result.UpdateMutex = ValueOf(values, UpdaterCommandLine.UpdateMutexName)
        result.FromVersion = ValueOf(values, UpdaterCommandLine.FromName)
        result.ToVersion = ValueOf(values, UpdaterCommandLine.ToName)
        If Not IsMutexName(result.DataMutex) OrElse Not IsMutexName(result.UpdateMutex) OrElse
           Not IsVersion(result.FromVersion) OrElse Not IsVersion(result.ToVersion) Then
            problem = "ミューテックスの名前か版の形が違う"
            Return Nothing
        End If
        result.ArgsFile = FullPathOf(ValueOf(values, UpdaterCommandLine.ArgsFileName))
        result.Source = FullPathOf(ValueOf(values, UpdaterCommandLine.SourceName))
        result.Target = FullPathOf(ValueOf(values, UpdaterCommandLine.TargetName))
        result.DataFolder = FullPathOf(ValueOf(values, UpdaterCommandLine.DataName))
        If result.ArgsFile Is Nothing OrElse result.Source Is Nothing OrElse result.Target Is Nothing OrElse result.DataFolder Is Nothing Then
            problem = "パスの引数が足りないか、形が違う"
            Return Nothing
        End If
        ' 起動の引数のファイルは、本体が決めた名前の形だけ（引数から任意のファイルを消す道具にしない。S-19）
        If Not IsArgsFileName(Path.GetFileName(result.ArgsFile)) Then
            problem = "--args-file の名前の形が違う"
            Return Nothing
        End If
        Dim openValue As String = ValueOf(values, UpdaterCommandLine.OpenName)
        result.OpenPath = If(String.IsNullOrEmpty(openValue), Nothing, openValue)
        ' 配布フォルダはなくてもよい（0.9.5 までの本体は渡さない）。形が違えば使わない
        result.PackageFrom = FullPathOf(ValueOf(values, UpdaterCommandLine.PackageFromName))
        Return result
    End Function

    ''' <summary>
    ''' 引数が読めなかったとき、元の版を起動して知らせるための置き換え先（本体の exe のあるフォルダ）。<c>--pid</c> があって（本体が渡した引数の形）、
    ''' <c>--target</c> が絶対パスで、そこに本体の exe があるときだけ返す。ほかは Nothing（利用者がダブルクリックしたときなどは、何もしない）。
    ''' </summary>
    Friend Shared Function FindFallbackTarget(args As IEnumerable(Of String), ByRef dataFolder As String) As String
        dataFolder = Nothing
        If args Is Nothing Then Return Nothing
        Dim values As Dictionary(Of String, String) = ValuesOf(args)
        dataFolder = FullPathOf(ValueOf(values, UpdaterCommandLine.DataName))
        If ValueOf(values, UpdaterCommandLine.ProcessIdName) Is Nothing Then Return Nothing
        Dim target As String = FullPathOf(ValueOf(values, UpdaterCommandLine.TargetName))
        If target Is Nothing OrElse Not File.Exists(Path.Combine(target, MainExeName)) Then Return Nothing
        Return target
    End Function

    ''' <summary>引数から、元のプロセスの ID と開始時刻（UTC の ticks）を読む。どちらかが読めなければ False（引数全体が読めなかったときの、元のプロセスの終了待ちに使う）。</summary>
    Friend Shared Function TryFindProcess(args As IEnumerable(Of String), ByRef processId As Integer, ByRef startedTicks As Long) As Boolean
        processId = 0
        startedTicks = 0
        If args Is Nothing Then Return False
        Dim values As Dictionary(Of String, String) = ValuesOf(args)
        Return Integer.TryParse(ValueOf(values, UpdaterCommandLine.ProcessIdName), NumberStyles.None, CultureInfo.InvariantCulture, processId) AndAlso processId > 0 AndAlso
               Long.TryParse(ValueOf(values, UpdaterCommandLine.StartedName), NumberStyles.None, CultureInfo.InvariantCulture, startedTicks) AndAlso startedTicks > 0
    End Function

    ''' <summary>引数の <c>--名前=値</c> を、名前（大文字小文字を区別しない）から引ける形にする。知らない引数・形の違う引数は無視する。</summary>
    Private Shared Function ValuesOf(args As IEnumerable(Of String)) As Dictionary(Of String, String)
        Dim values As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        For Each arg As String In args
            If arg Is Nothing OrElse Not arg.StartsWith("--", StringComparison.Ordinal) Then Continue For
            Dim separator As Integer = arg.IndexOf("="c)
            If separator <= 2 Then Continue For
            values(arg.Substring(2, separator - 2)) = arg.Substring(separator + 1)
        Next
        Return values
    End Function

    ''' <summary>本体が決める起動の引数のファイルの名前の形（<c>MarkdownExplorer.Update.&lt;16 桁の 16 進&gt;.args</c>。App\UpdateMark.vb）。</summary>
    Friend Shared Function IsArgsFileName(name As String) As Boolean
        Return Not String.IsNullOrEmpty(name) AndAlso
               System.Text.RegularExpressions.Regex.IsMatch(name, "^MarkdownExplorer\.Update\.[0-9a-f]{16}\.args\z", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
    End Function

    Private Shared Function ValueOf(values As Dictionary(Of String, String), name As String) As String
        Dim value As String = Nothing
        Return If(values.TryGetValue(name, value), value.Trim(), Nothing)
    End Function

    ''' <summary>版の形（X.Y.Z。起動の引数に入れるので、空白などを含まない）。</summary>
    Private Shared Function IsVersion(value As String) As Boolean
        Return Not String.IsNullOrEmpty(value) AndAlso System.Text.RegularExpressions.Regex.IsMatch(value, "^[0-9]{1,9}\.[0-9]{1,9}\.[0-9]{1,9}\z")
    End Function

    ''' <summary>ミューテックスの名前の形（空でなく、長すぎず、制御文字を含まない）。</summary>
    Private Shared Function IsMutexName(value As String) As Boolean
        Return Not String.IsNullOrEmpty(value) AndAlso value.Length <= 200 AndAlso Not value.Any(Function(c) Char.IsControl(c))
    End Function

    ''' <summary>
    ''' ドライブ文字からの絶対パス（<c>C:\…</c>）か UNC（<c>\\server\share…</c>）なら、末尾の区切りを除いたフルパス。空・相対パス・今のドライブに依る形
    ''' （<c>\a</c>・<c>C:a</c>）・形の違うパスなら Nothing。
    ''' </summary>
    Friend Shared Function FullPathOf(path As String) As String
        If String.IsNullOrWhiteSpace(path) Then Return Nothing
        Dim isDrive As Boolean = path.Length >= 3 AndAlso Char.IsLetter(path(0)) AndAlso path(1) = ":"c AndAlso path(2) = "\"c
        Dim isUnc As Boolean = path.StartsWith("\\", StringComparison.Ordinal) AndAlso path.Length > 2 AndAlso path(2) <> "\"c AndAlso
                               Not path.StartsWith("\\?\", StringComparison.Ordinal) AndAlso Not path.StartsWith("\\.\", StringComparison.Ordinal)
        If Not isDrive AndAlso Not isUnc Then Return Nothing
        Try
            Dim full As String = IO.Path.GetFullPath(path)
            Return UpdaterCommandLine.TrimFolder(full)
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is PathTooLongException OrElse
                                   TypeOf ex Is Security.SecurityException
            Return Nothing
        End Try
    End Function

    ''' <summary>inner が outer と同じか、その中か（大文字小文字は区別しない）。</summary>
    Friend Shared Function IsSameOrInside(inner As String, outer As String) As Boolean
        Return UpdaterCommandLine.IsSameOrInside(inner, outer)
    End Function

End Class
