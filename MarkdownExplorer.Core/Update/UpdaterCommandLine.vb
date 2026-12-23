Imports System.Globalization

Namespace Update

    ''' <summary>
    ''' 更新用の exe に渡す引数の名前と組み立て、置き換えの前の配置の確かめ（04 §10.1）。本体（組み立てる側）と更新用の exe（読む側）で同じ名前・規則にするため、
    ''' 更新用の exe もこのファイルを共有する（<see cref="CommandLineText"/> と同じ）。このファイルは Core にも更新用の exe にも入るので、Core のほかの型を使わない。
    ''' </summary>
    Public NotInheritable Class UpdaterCommandLine

        Private Sub New()
        End Sub

        ' ---- 引数の名前（<c>--名前=値</c>。版をまたいで使うので変えない） ----
        Public Const ProcessIdName As String = "pid"
        Public Const StartedName As String = "started"
        Public Const DataMutexName As String = "data-mutex"
        Public Const UpdateMutexName As String = "update-mutex"
        Public Const ArgsFileName As String = "args-file"
        Public Const SourceName As String = "source"
        Public Const TargetName As String = "target"
        Public Const DataName As String = "data"
        Public Const FromName As String = "from"
        Public Const ToName As String = "to"
        Public Const OpenName As String = "open"
        Public Const PackageFromName As String = "package-from"

        ''' <summary>名前 1 つの引数（<c>--名前=値</c>）。</summary>
        Public Shared Function Argument(name As String, value As String) As String
            Return "--" & name & "=" & value
        End Function

        ''' <summary>
        ''' 更新用の exe に渡す引数の一覧を組み立てる（<see cref="CommandLineText.Join"/> で 1 本の文字列にする）。open・packageFrom はなければ Nothing（足さない）。
        ''' 0.9.5 までの更新用の exe は、知らない引数（package-from）を無視する。
        ''' </summary>
        Public Shared Function Build(processId As Integer, startedTicks As Long, dataMutex As String, updateMutex As String, argsFile As String,
                                     source As String, target As String, dataFolder As String, fromVersion As String, toVersion As String,
                                     openPath As String, packageFrom As String) As List(Of String)
            Dim items As New List(Of String) From {
                Argument(ProcessIdName, processId.ToString(CultureInfo.InvariantCulture)),
                Argument(StartedName, startedTicks.ToString(CultureInfo.InvariantCulture)),
                Argument(DataMutexName, dataMutex),
                Argument(UpdateMutexName, updateMutex),
                Argument(ArgsFileName, argsFile),
                Argument(SourceName, source),
                Argument(TargetName, target),
                Argument(DataName, dataFolder),
                Argument(FromName, fromVersion),
                Argument(ToName, toVersion)}
            If openPath IsNot Nothing Then items.Add(Argument(OpenName, openPath))
            If packageFrom IsNot Nothing Then items.Add(Argument(PackageFromName, packageFrom))
            Return items
        End Function

        ''' <summary>
        ''' フォルダのフルパスから末尾の区切りを除く。ドライブの根（<c>D:\</c>）と UNC の共有の根は区切りを残す（<c>D:</c> は「D ドライブの今のフォルダ」になるため。B-UP-01）。
        ''' </summary>
        Public Shared Function TrimFolder(folder As String) As String
            Dim full As String = IO.Path.GetFullPath(folder)
            Dim root As String = IO.Path.GetPathRoot(full)
            Dim trimmed As String = full.TrimEnd("\"c)
            If trimmed.Length <= root.TrimEnd("\"c).Length Then Return root.TrimEnd("\"c) & "\"
            Return trimmed
        End Function

        ''' <summary>inner が outer と同じか、その中か（大文字小文字は区別しない）。どちらも末尾の区切りを除いたフルパス（ドライブの根は <c>D:\</c> のまま）。</summary>
        Public Shared Function IsSameOrInside(inner As String, outer As String) As Boolean
            If String.Equals(inner, outer, StringComparison.OrdinalIgnoreCase) Then Return True
            Dim prefix As String = If(outer.EndsWith("\", StringComparison.Ordinal), outer, outer & "\")
            Return inner.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
        End Function

        ''' <summary>
        ''' この配置で自動更新できるか（02 §11.3 の 1）。保存データの <c>update\</c>（展開先）と exe のあるフォルダが同じか入れ子だと、置き換え元と先が重なり、
        ''' 更新用の exe は何もせずに終わる（アプリを閉じた後で止まる）ので、準備の最初で断る。できなければ、わけ（画面に出す文）を返す。できるなら Nothing。
        ''' </summary>
        Public Shared Function CheckPlacement(appFolder As String, updateFolder As String) As String
            If String.IsNullOrEmpty(appFolder) OrElse String.IsNullOrEmpty(updateFolder) Then Return Nothing
            Dim app As String = TrimFolder(appFolder)
            Dim update As String = TrimFolder(updateFolder)
            If IsSameOrInside(update, app) OrElse IsSameOrInside(app, update) Then
                Return "MarkdownExplorer の保存データのフォルダと、exe のあるフォルダが重なっているので、自動では更新できません。"
            End If
            Return Nothing
        End Function

    End Class

End Namespace
