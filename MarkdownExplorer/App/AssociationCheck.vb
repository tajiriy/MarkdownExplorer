Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Startup
Imports MarkdownExplorer.Platform

''' <summary>
''' 起動のあとの、<c>.md</c> の関連付けの exe の違いの確かめ（02 §9。M2-61。M4-357c で <c>HostForm</c> から出した）。
''' 状態の読み書きと判断は Core の <see cref="FileAssociation"/>。ここは、確かめる時機・確かめの画面・設定への記憶を持つ。
''' </summary>
Friend NotInheritable Class AssociationCheck

    Private Sub New()
    End Sub

    ''' <summary>最初のウィンドウを開いてから、関連付けを確かめるまでの間（起動の表示を急いでいる間は、レジストリを読まない。M2-57）。</summary>
    Private Shared ReadOnly AssociationCheckDelay As TimeSpan = TimeSpan.FromSeconds(2)

    ''' <summary>
    ''' 関連付けに登録されている exe が、実行中の exe と違えば（zip を別の場所に展開し直したときなど）、または同じでもアイコンが前の版のもの（M4-16）なら、
    ''' 登録し直すかを確かめる（02 §9）。「この exe では
    ''' 今後確認しない」を選んだら、その exe を設定に覚えてすぐ保存する。レジストリの読み書きは UI スレッドの外で行い、読めなければ記録だけする。
    ''' </summary>
    Friend Shared Async Sub RunLater(isClosing As Func(Of Boolean), findOwner As Func(Of Form))
        Try
            Await Task.Delay(AssociationCheckDelay)
            If isClosing() Then Return
            ' 設定ファイルを読めなかった起動では確かめない（「今後確認しない」を覚えられない。設定が壊れている起動で、さらに確かめを出さない）
            If Not AppServices.CanSaveSettings Then Return
            Dim exe As String = Application.ExecutablePath
            Dim registry As IUserRegistry = AssociationRegistry()
            Dim state As AssociationState
            Try
                state = Await Task.Run(Function() FileAssociation.GetState(registry))
            Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is Security.SecurityException OrElse TypeOf ex Is IO.IOException
                AppServices.Log.Write(LogLevel.Warning, "関連付けの状態を読めなかったので、exe の違いを確かめない", ex)
                Return
            End Try
            Dim reason As AssociationUpdate = FileAssociation.UpdateNeeded(state, exe, AppServices.Settings.Association.IgnoredExePaths)
            If reason = AssociationUpdate.None Then Return
            Dim owner As Form = findOwner()
            If owner Is Nothing OrElse isClosing() Then Return
            If reason = AssociationUpdate.OtherExe Then
                AppServices.Log.Write(LogLevel.Info, "関連付けに別の exe が登録されている: " & state.RegisteredExePath & "（このアプリ: " & exe & "）")
            Else
                AppServices.Log.Write(LogLevel.Info, "関連付けのアイコンが前の版のもの: " & If(state.Icon, "（なし）"))
            End If
            Dim answer As DialogResult
            Dim dontAsk As Boolean
            Using dialog As New AssociationMismatchForm() With {.Reason = reason, .RegisteredExePath = If(state.RegisteredExePath, state.Command), .CurrentExePath = exe}
                answer = dialog.ShowDialog(owner)
                dontAsk = dialog.DontAskAgain
            End Using
            If answer = DialogResult.Yes Then
                Await ReregisterAsync(registry, exe, owner)
            ElseIf dontAsk Then
                AppServices.Settings.Association.IgnoredExePaths.Add(exe)
                AppServices.Log.Write(LogLevel.Info, "この exe では、関連付けの違いを今後確かめない: " & exe)
                Await AppServices.SaveSettingsAsync()
            End If
        Catch ex As Exception
            ' 想定外（記録して続ける。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "関連付けの exe の違いを確かめる途中で想定外のエラー", ex)
        End Try
    End Sub

    ''' <summary>関連付けを、実行中の exe で登録し直す（できなければ記録して知らせる）。</summary>
    Private Shared Async Function ReregisterAsync(registry As IUserRegistry, exe As String, owner As Form) As Task
        Try
            Await Task.Run(
                Sub()
                    FileAssociation.Register(registry, exe)
                    If TypeOf registry Is UserRegistry Then UserRegistry.NotifyAssociationsChanged()
                End Sub)
            AppServices.Log.Write(LogLevel.Info, "関連付けを登録し直した: " & exe)
        Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is Security.SecurityException OrElse TypeOf ex Is IO.IOException OrElse
                                   TypeOf ex Is ArgumentException
            AppServices.Log.Write(LogLevel.Error, "関連付けを登録し直せなかった: " & exe, ex)
            ShowReregisterFailure(owner, ex)
        Catch ex As Exception
            ' 想定外（シェルへの知らせの失敗など）。記録して知らせる
            AppServices.Log.Write(LogLevel.Error, "関連付けを登録し直す途中で想定外のエラー: " & exe, ex)
            ShowReregisterFailure(owner, ex)
        End Try
    End Function

    ''' <summary>登録し直せなかったことを知らせる（その間にウィンドウが閉じた〔アプリが終わりかけている〕なら、記録だけにする）。</summary>
    Private Shared Sub ShowReregisterFailure(owner As Form, ex As Exception)
        If owner.IsDisposed Then Return
        MessageBox.Show(owner, "関連付けを登録し直せませんでした。設定の「関連付け」から登録してください。" & vbCrLf & vbCrLf & ex.Message, "MarkdownExplorer",
                        MessageBoxButtons.OK, MessageBoxIcon.Error)
    End Sub

    ''' <summary>関連付けの読み書きに使うレジストリ（HKCU）。</summary>
    Private Shared Function AssociationRegistry() As IUserRegistry
#If DEBUG Then
        ' 動作確認用（Debug ビルドだけ）: 環境変数 MDEXPLORER_DEBUG_ASSOCIATED_EXE があれば、その exe が前の版で登録されている（アイコンは exe）ものとして、
        ' メモリの中だけで読み書きする（実際の HKCU を変えずに、確かめの画面を確かめる。実行中の exe なら前の版のアイコン、ほかの exe なら exe の違い。
        ' M2-61・M4-16）
        Dim pretended As String = Environment.GetEnvironmentVariable("MDEXPLORER_DEBUG_ASSOCIATED_EXE")
        If Not String.IsNullOrEmpty(pretended) Then Return New DebugAssociationRegistry(pretended)
#End If
        Return New UserRegistry()
    End Function

#If DEBUG Then
    ''' <summary>動作確認用（Debug ビルドだけ）: 開くコマンドと前の版のアイコン（exe）だけを持つ、メモリの中の HKCU（書き込みは捨てる）。</summary>
    Private NotInheritable Class DebugAssociationRegistry
        Implements IUserRegistry

        Private ReadOnly _command As String
        Private ReadOnly _icon As String

        Public Sub New(exePath As String)
            _command = FileAssociation.CommandFor(exePath)
            _icon = """" & exePath & """,0"
        End Sub

        Public Function GetString(key As String, name As String) As String Implements IUserRegistry.GetString
            If name.Length = 0 AndAlso key.EndsWith("\shell\open\command", StringComparison.OrdinalIgnoreCase) Then Return _command
            If name.Length = 0 AndAlso key.EndsWith("\DefaultIcon", StringComparison.OrdinalIgnoreCase) Then Return _icon
            Return Nothing
        End Function

        Public Function GetValueNames(key As String) As IReadOnlyList(Of String) Implements IUserRegistry.GetValueNames
            Return Nothing
        End Function

        Public Function GetSubKeyCount(key As String) As Integer Implements IUserRegistry.GetSubKeyCount
            Return -1
        End Function

        Public Sub SetString(key As String, name As String, value As String) Implements IUserRegistry.SetString
        End Sub

        Public Sub DeleteValue(key As String, name As String) Implements IUserRegistry.DeleteValue
        End Sub

        Public Sub DeleteKeyTree(key As String) Implements IUserRegistry.DeleteKeyTree
        End Sub

    End Class
#End If

End Class
