Imports System.Globalization
Imports System.IO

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
        If args Is Nothing Then Return Nothing
        Dim values As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        For Each arg As String In args
            If arg Is Nothing OrElse Not arg.StartsWith("--", StringComparison.Ordinal) Then Continue For
            Dim separator As Integer = arg.IndexOf("="c)
            If separator <= 2 Then Continue For
            values(arg.Substring(2, separator - 2)) = arg.Substring(separator + 1)
        Next
        Dim result As New UpdaterArguments()
        Dim pid As Integer
        Dim started As Long
        If Not Integer.TryParse(ValueOf(values, "pid"), NumberStyles.None, CultureInfo.InvariantCulture, pid) OrElse pid <= 0 Then Return Nothing
        If Not Long.TryParse(ValueOf(values, "started"), NumberStyles.None, CultureInfo.InvariantCulture, started) OrElse started <= 0 Then Return Nothing
        result.ProcessId = pid
        result.ProcessStartedTicks = started
        result.DataMutex = ValueOf(values, "data-mutex")
        result.UpdateMutex = ValueOf(values, "update-mutex")
        result.FromVersion = ValueOf(values, "from")
        result.ToVersion = ValueOf(values, "to")
        If Not IsMutexName(result.DataMutex) OrElse Not IsMutexName(result.UpdateMutex) OrElse
           Not IsVersion(result.FromVersion) OrElse Not IsVersion(result.ToVersion) Then Return Nothing
        result.ArgsFile = FullPathOf(ValueOf(values, "args-file"))
        result.Source = FullPathOf(ValueOf(values, "source"))
        result.Target = FullPathOf(ValueOf(values, "target"))
        result.DataFolder = FullPathOf(ValueOf(values, "data"))
        If result.ArgsFile Is Nothing OrElse result.Source Is Nothing OrElse result.Target Is Nothing OrElse result.DataFolder Is Nothing Then Return Nothing
        Dim openValue As String = ValueOf(values, "open")
        result.OpenPath = If(String.IsNullOrEmpty(openValue), Nothing, openValue)
        ' 配布フォルダはなくてもよい（0.9.5 までの本体は渡さない）。形が違えば使わない
        result.PackageFrom = FullPathOf(ValueOf(values, "package-from"))
        ' 置き換え元と先が同じか入れ子なら、置き換えない
        If IsSameOrInside(result.Source, result.Target) OrElse IsSameOrInside(result.Target, result.Source) Then Return Nothing
        ' 自分が置き換え先の中から動いているなら、何もしない（利用者が exe のあるフォルダの更新用の exe をダブルクリックしたなど）
        Dim selfFolder As String = FullPathOf(Path.GetDirectoryName(If(selfPath, "")))
        If selfFolder Is Nothing OrElse IsSameOrInside(selfFolder, result.Target) Then Return Nothing
        If Not File.Exists(Path.Combine(result.Source, MainExeName)) OrElse Not Directory.Exists(result.Target) Then Return Nothing
        Return result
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
            Return If(full.Length > 3, full.TrimEnd("\"c), full)
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is PathTooLongException OrElse
                                   TypeOf ex Is Security.SecurityException
            Return Nothing
        End Try
    End Function

    ''' <summary>inner が outer と同じか、その中か（大文字小文字は区別しない）。</summary>
    Friend Shared Function IsSameOrInside(inner As String, outer As String) As Boolean
        If String.Equals(inner, outer, StringComparison.OrdinalIgnoreCase) Then Return True
        Dim prefix As String = If(outer.EndsWith("\", StringComparison.Ordinal), outer, outer & "\")
        Return inner.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
    End Function

End Class
