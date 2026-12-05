Namespace Startup

    ''' <summary>関連付けの登録で書く値（HKCU の下のキー、値の名前〔空の文字列なら既定値〕、値）。</summary>
    Public NotInheritable Class RegistryWrite

        Public Sub New(key As String, name As String, value As String)
            Me.Key = key
            Me.Name = name
            Me.Value = value
        End Sub

        Public ReadOnly Property Key As String
        Public ReadOnly Property Name As String
        Public ReadOnly Property Value As String

    End Class

    ''' <summary>起動のときに、関連付けを登録し直すかを確かめるわけ（02 §9。M2-61・M4-16。<see cref="FileAssociation.UpdateNeeded"/>）。</summary>
    Public Enum AssociationUpdate
        ''' <summary>確かめない。</summary>
        None
        ''' <summary>別の場所の exe を登録している（zip を別の場所に展開し直したときなど）。</summary>
        OtherExe
        ''' <summary>この exe を登録しているが、アイコンが文書のアイコンでない（前の版の登録は exe のアイコン。M4-16）。</summary>
        OldIcon
    End Enum

    ''' <summary>関連付けの今の状態（<see cref="FileAssociation.GetState"/>。読むだけ）。</summary>
    Public NotInheritable Class AssociationState

        Friend Sub New(command As String, icon As String, listedExtensions As IReadOnlyList(Of String), defaultExtensions As IReadOnlyList(Of String))
            Me.Command = command
            Me.Icon = icon
            RegisteredExePath = FileAssociation.ExePathFromCommand(command)
            Me.ListedExtensions = listedExtensions
            Me.DefaultExtensions = defaultExtensions
        End Sub

        ''' <summary>登録している（このアプリの ProgID に、開くコマンドがある）。</summary>
        Public ReadOnly Property IsRegistered As Boolean
            Get
                Return Command IsNot Nothing
            End Get
        End Property

        ''' <summary>登録の開くコマンド（登録していなければ Nothing）。</summary>
        Public ReadOnly Property Command As String

        ''' <summary>登録のアイコン（ProgID の DefaultIcon。なければ Nothing）。</summary>
        Public ReadOnly Property Icon As String

        ''' <summary>登録の開くコマンドの exe（取り出せなければ Nothing）。</summary>
        Public ReadOnly Property RegisteredExePath As String

        ''' <summary>「プログラムから開く」の候補に、このアプリが入っている拡張子。</summary>
        Public ReadOnly Property ListedExtensions As IReadOnlyList(Of String)

        ''' <summary>既定のアプリ（Windows の設定で利用者が選んだもの。UserChoice）が、このアプリになっている拡張子。</summary>
        Public ReadOnly Property DefaultExtensions As IReadOnlyList(Of String)

        ''' <summary>登録の exe が exePath か（大文字小文字は区別しない）。登録していなければ False。</summary>
        Public Function IsRegisteredFor(exePath As String) As Boolean
            Return RegisteredExePath IsNot Nothing AndAlso String.Equals(RegisteredExePath, exePath, StringComparison.OrdinalIgnoreCase)
        End Function

        ''' <summary>登録のアイコンが、exePath の文書のアイコン（<see cref="FileAssociation.IconValueFor"/>）か（大文字小文字は区別しない）。</summary>
        Public Function HasIconFor(exePath As String) As Boolean
            Return Icon IsNot Nothing AndAlso String.Equals(Icon, FileAssociation.IconValueFor(exePath), StringComparison.OrdinalIgnoreCase)
        End Function

    End Class

    ''' <summary>
    ''' <c>.md</c>・<c>.markdown</c> の関連付け（02 §9。M2-59）。ユーザー単位（HKCU。管理者権限は不要）で、「プログラムから開く」の候補として登録・解除する。
    ''' Windows 10/11 では、アプリが既定のアプリ（UserChoice）を直接変えることはできないので、登録の後に「既定のアプリ」の設定画面
    ''' （<see cref="DefaultAppsSettingsUri"/>）で利用者に選んでもらう。その画面にこのアプリが出るよう、Capabilities と RegisteredApplications も書く
    ''' （書くキーは技術検証 T8 の M0-35。<c>spikes/T8-SingleInstance/RESULTS.md</c>）。解除は、このアプリが書いたものだけを消す。
    ''' 関連付けの対象は、設定の「Markdown の拡張子」とは別に、<c>.md</c> と <c>.markdown</c> に固定する（02 §1）。
    ''' </summary>
    Public NotInheritable Class FileAssociation

        Private Sub New()
        End Sub

        ''' <summary>このアプリの ProgID（Markdown の文書の種類）。</summary>
        Public Const ProgId As String = "MarkdownExplorer.Markdown"

        ''' <summary>RegisteredApplications に書く名前（「既定のアプリ」の設定画面で、このアプリのページを開くのにも使う）。</summary>
        Public Const RegisteredName As String = "MarkdownExplorer"

        ''' <summary>「既定のアプリ」の設定画面の、このアプリのページ（登録の後に開いて、利用者に選んでもらう。02 §9）。</summary>
        Public Const DefaultAppsSettingsUri As String = "ms-settings:defaultapps?registeredAppUser=" & RegisteredName

        ''' <summary>関連付けの対象の拡張子（02 §1。設定の「Markdown の拡張子」とは別に固定する）。</summary>
        Public Shared ReadOnly Property Extensions As IReadOnlyList(Of String) = Array.AsReadOnly({".md", ".markdown"})

        Private Const ClassesKey As String = "Software\Classes\"
        Private Const ProgIdKey As String = ClassesKey & ProgId
        Private Const CommandKey As String = ProgIdKey & "\shell\open\command"
        Private Const ApplicationKey As String = "Software\MarkdownExplorer"
        Private Const CapabilitiesKey As String = ApplicationKey & "\Capabilities"
        Private Const RegisteredApplicationsKey As String = "Software\RegisteredApplications"

        ''' <summary>
        ''' exePath を登録できなければ、そのわけ（画面に出す文）。できれば Nothing。フルパスの exe に限る。パスに <c>%</c> を含むものは、開くコマンドの
        ''' <c>%1</c> などと取り違えられるおそれがあるので登録しない（引用符は、パスに使えない文字）。開くコマンドとアイコンはシェルが読むので、長いパスの形
        ''' （<c>\\?\</c>）・デバイスのパス（<c>\\.\</c>）・<c>/</c> の区切りは断る（04 §9）。
        ''' </summary>
        Public Shared Function CheckExePath(exePath As String) As String
            If String.IsNullOrEmpty(exePath) OrElse Not LaunchArguments.IsFullyQualified(exePath) OrElse exePath.StartsWith("\\?\", StringComparison.Ordinal) OrElse
               exePath.StartsWith("\\.\", StringComparison.Ordinal) OrElse exePath.IndexOf("/"c) >= 0 Then
                Return "実行ファイルの場所がフルパスではないので、登録できません。"
            End If
            If Not exePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) Then Return "実行ファイル（.exe）ではないので、登録できません。"
            If exePath.IndexOf("%"c) >= 0 OrElse exePath.IndexOf(""""c) >= 0 Then
                Return "実行ファイルの場所に「%」が含まれているので、登録できません。別のフォルダに置いてから登録してください: " & exePath
            End If
            Return Nothing
        End Function

        ''' <summary>関連付けた文書のアイコンのファイル（exe のフォルダの <c>Assets\MarkdownDocument.ico</c>。ビルドで出力フォルダにコピーする。M4-15・M4-16）。</summary>
        Public Shared Function DocumentIconPath(exePath As String) As String
            Return IO.Path.Combine(IO.Path.GetDirectoryName(exePath), "Assets", "MarkdownDocument.ico")
        End Function

        ''' <summary>ProgID の DefaultIcon に書く値（文書のアイコン。<c>"&lt;ico&gt;",0</c>）。exePath は <see cref="CheckExePath"/> を通ったもの。</summary>
        Public Shared Function IconValueFor(exePath As String) As String
            Return """" & DocumentIconPath(exePath) & """,0"
        End Function

        ''' <summary>開くコマンド（<c>"&lt;exe&gt;" "%1"</c>）。</summary>
        Public Shared Function CommandFor(exePath As String) As String
            Return """" & exePath & """ ""%1"""
        End Function

        ''' <summary>
        ''' 開くコマンドから exe のパスを取り出す（引用符で囲んだ先頭、または引用符がなければ、直後が末尾か空白の <c>.exe</c> までの先頭）。取り出せなければ Nothing。
        ''' </summary>
        Public Shared Function ExePathFromCommand(command As String) As String
            If String.IsNullOrWhiteSpace(command) Then Return Nothing
            Dim text As String = command.TrimStart()
            If text.StartsWith("""", StringComparison.Ordinal) Then
                Dim closing As Integer = text.IndexOf(""""c, 1)
                If closing <= 1 Then Return Nothing
                Return text.Substring(1, closing - 1)
            End If
            ' 引用符がない（ほかのアプリが書き換えたなど）。フォルダ名の中の .exe（tools.exe-old など）では切らない
            Dim extension As Integer = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase)
            While extension > 0
                Dim after As Integer = extension + ".exe".Length
                If after = text.Length OrElse Char.IsWhiteSpace(text(after)) Then Return text.Substring(0, after)
                extension = text.IndexOf(".exe", after, StringComparison.OrdinalIgnoreCase)
            End While
            Return Nothing
        End Function

        ''' <summary>登録で書く値（書く順）。exePath は <see cref="CheckExePath"/> を通ったもの。</summary>
        Public Shared Function PlannedWrites(exePath As String) As IReadOnlyList(Of RegistryWrite)
            ' FriendlyAppName は「プログラムから開く」に出るアプリ名（書かないと exe のバージョン情報の説明が使われる）
            Dim writes As New List(Of RegistryWrite) From {
                New RegistryWrite(ProgIdKey, "", "Markdown 文書"),
                New RegistryWrite(ProgIdKey & "\DefaultIcon", "", IconValueFor(exePath)),
                New RegistryWrite(ProgIdKey & "\shell\open", "FriendlyAppName", "MarkdownExplorer"),
                New RegistryWrite(CommandKey, "", CommandFor(exePath))
            }
            For Each extension As String In Extensions
                writes.Add(New RegistryWrite(ClassesKey & extension & "\OpenWithProgids", ProgId, ""))
            Next
            writes.Add(New RegistryWrite(CapabilitiesKey, "ApplicationName", "MarkdownExplorer"))
            writes.Add(New RegistryWrite(CapabilitiesKey, "ApplicationDescription", "Markdown を選ぶだけで読めるファイルエクスプローラと Markdown ビューワ"))
            For Each extension As String In Extensions
                writes.Add(New RegistryWrite(CapabilitiesKey & "\FileAssociations", extension, ProgId))
            Next
            writes.Add(New RegistryWrite(RegisteredApplicationsKey, RegisteredName, CapabilitiesKey))
            Return writes
        End Function

        ''' <summary>
        ''' 登録する（同じ名前の前の登録は上書きする）。exePath を登録できなければ <see cref="ArgumentException"/>（何も書かない）。途中で書けなかったら
        ''' （権限など。<see cref="IUserRegistry"/> の例外）、書いた分を <see cref="Unregister"/> で片付けてから、その例外を投げる（一部だけ登録した状態を残さない。
        ''' 前の登録も消える）。シェルへの知らせは呼び出し側が行う。
        ''' </summary>
        Public Shared Sub Register(registry As IUserRegistry, exePath As String)
            If registry Is Nothing Then Throw New ArgumentNullException(NameOf(registry))
            Dim problem As String = CheckExePath(exePath)
            If problem IsNot Nothing Then Throw New ArgumentException(problem, NameOf(exePath))
            Try
                For Each write As RegistryWrite In PlannedWrites(exePath)
                    registry.SetString(write.Key, write.Name, write.Value)
                Next
            Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is Security.SecurityException OrElse TypeOf ex Is IO.IOException
                Try
                    Unregister(registry)
                Catch cleanup As Exception When TypeOf cleanup Is UnauthorizedAccessException OrElse TypeOf cleanup Is Security.SecurityException OrElse
                                                TypeOf cleanup Is IO.IOException
                    ' 片付けられなかった。最初の失敗を返す（呼び出し側が記録して知らせる。解除をやり直せば片付く）
                End Try
                Throw
            End Try
        End Sub

        ''' <summary>
        ''' 登録を解除する。このアプリが書いたものだけを消す（<c>.md</c> のキーそのものや、ほかのアプリの OpenWithProgids・RegisteredApplications には
        ''' 触れない）。登録で作られて空になったキー（値も子のキーもないもの）は消す。利用者がこのアプリを既定に選んでいた場合、UserChoice は残るが、
        ''' ProgID が消えるので、次に開くときに Windows がアプリを選び直させる。登録していなければ何もしない。シェルへの知らせは呼び出し側が行う。
        ''' </summary>
        Public Shared Sub Unregister(registry As IUserRegistry)
            If registry Is Nothing Then Throw New ArgumentNullException(NameOf(registry))
            registry.DeleteKeyTree(ProgIdKey)
            For Each extension As String In Extensions
                registry.DeleteValue(ClassesKey & extension & "\OpenWithProgids", ProgId)
                DeleteKeyIfEmpty(registry, ClassesKey & extension & "\OpenWithProgids")
                DeleteKeyIfEmpty(registry, ClassesKey & extension)
            Next
            registry.DeleteKeyTree(ApplicationKey)
            registry.DeleteValue(RegisteredApplicationsKey, RegisteredName)
            ' ほかのアプリが一度も登録していなかった HKCU では、登録で作られている
            DeleteKeyIfEmpty(registry, RegisteredApplicationsKey)
        End Sub

        ''' <summary>今の状態を読む（レジストリを変えない）。</summary>
        Public Shared Function GetState(registry As IUserRegistry) As AssociationState
            If registry Is Nothing Then Throw New ArgumentNullException(NameOf(registry))
            Dim command As String = registry.GetString(CommandKey, "")
            Dim icon As String = registry.GetString(ProgIdKey & "\DefaultIcon", "")
            Dim listed As New List(Of String)()
            Dim defaults As New List(Of String)()
            For Each extension As String In Extensions
                Dim names As IReadOnlyList(Of String) = registry.GetValueNames(ClassesKey & extension & "\OpenWithProgids")
                If names IsNot Nothing AndAlso names.Contains(ProgId, StringComparer.OrdinalIgnoreCase) Then listed.Add(extension)
                Dim choice As String = registry.GetString("Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\" & extension & "\UserChoice", "ProgId")
                If String.Equals(choice, ProgId, StringComparison.OrdinalIgnoreCase) Then defaults.Add(extension)
            Next
            Return New AssociationState(command, icon, listed.AsReadOnly(), defaults.AsReadOnly())
        End Function

        ''' <summary>
        ''' 起動のときに、登録し直すかを確かめるわけ（02 §9。M2-61・M4-16）。登録していて、この exe（exePath。実行中の exe）を登録でき、「この exe では
        ''' 今後確認しない」を選んでいない（ignoredExePaths。大文字小文字は区別しない）とき、登録の exe が違えば <see cref="AssociationUpdate.OtherExe"/>、
        ''' 同じでもアイコンが文書のアイコンでなければ（前の版の登録） <see cref="AssociationUpdate.OldIcon"/>。
        ''' </summary>
        Public Shared Function UpdateNeeded(state As AssociationState, exePath As String, ignoredExePaths As IEnumerable(Of String)) As AssociationUpdate
            If state Is Nothing OrElse Not state.IsRegistered Then Return AssociationUpdate.None
            If CheckExePath(exePath) IsNot Nothing Then Return AssociationUpdate.None
            If ignoredExePaths IsNot Nothing AndAlso ignoredExePaths.Contains(exePath, StringComparer.OrdinalIgnoreCase) Then Return AssociationUpdate.None
            If Not state.IsRegisteredFor(exePath) Then Return AssociationUpdate.OtherExe
            If Not state.HasIconFor(exePath) Then Return AssociationUpdate.OldIcon
            Return AssociationUpdate.None
        End Function

        ''' <summary>起動のときに、登録し直すかを確かめるか（<see cref="UpdateNeeded"/> がわけを返すか）。</summary>
        Public Shared Function NeedsConfirmation(state As AssociationState, exePath As String, ignoredExePaths As IEnumerable(Of String)) As Boolean
            Return UpdateNeeded(state, exePath, ignoredExePaths) <> AssociationUpdate.None
        End Function

        ''' <summary>
        ''' 設定画面に出す状態の文（M2-60）。exePath は実行中の exe。登録していない・この exe を登録している（既定のアプリになっている拡張子）・別の exe を
        ''' 登録している、のどれか。
        ''' </summary>
        Public Shared Function Describe(state As AssociationState, exePath As String) As String
            If state Is Nothing Then Throw New ArgumentNullException(NameOf(state))
            If Not state.IsRegistered Then Return "登録していません。"
            If Not state.IsRegisteredFor(exePath) Then
                Return "別の場所の MarkdownExplorer を登録しています: " & If(state.RegisteredExePath, state.Command) & vbCrLf &
                       "「登録する」で、このアプリに登録し直せます。"
            End If
            If Not state.HasIconFor(exePath) Then
                Return "登録しています。関連付けのアイコンが前の版のものです（「登録する」で、文書のアイコンに登録し直せます）。"
            End If
            If state.DefaultExtensions.Count = 0 Then Return "登録しています。既定のアプリにはなっていません（Windows の「既定のアプリ」の設定で選んでください）。"
            If state.DefaultExtensions.Count = Extensions.Count Then Return "登録しています。" & String.Join("・", Extensions) & " の既定のアプリになっています。"
            Return "登録しています。" & String.Join("・", state.DefaultExtensions) & " の既定のアプリになっています（" &
                   String.Join("・", Extensions.Except(state.DefaultExtensions, StringComparer.OrdinalIgnoreCase)) & " はなっていません）。"
        End Function

        ''' <summary>key が、値（既定値を含む）も子のキーも持たなければ消す。</summary>
        Private Shared Sub DeleteKeyIfEmpty(registry As IUserRegistry, key As String)
            Dim names As IReadOnlyList(Of String) = registry.GetValueNames(key)
            If names Is Nothing OrElse names.Count > 0 Then Return
            If registry.GetSubKeyCount(key) = 0 Then registry.DeleteKeyTree(key)
        End Sub

    End Class

End Namespace
