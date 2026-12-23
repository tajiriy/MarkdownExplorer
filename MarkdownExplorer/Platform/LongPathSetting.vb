Imports MarkdownExplorer.Core.Logging
Imports Microsoft.Win32

Namespace Platform

    ''' <summary>
    ''' OS の長いパスの設定（<c>HKLM\SYSTEM\CurrentControlSet\Control\FileSystem</c> の <c>LongPathsEnabled</c>）を読む（読むだけで、変えない。01 §7.3 のとおり、
    ''' この設定には頼らないが、有効なら OS が長いパスを扱えるかもしれないので、作れないと決めつけて断らないために使う。M3-29a）。
    ''' </summary>
    Friend NotInheritable Class LongPathSetting

        Private Sub New()
        End Sub

        ''' <summary>有効（1）か。値がない・読めないときは、既定の無効とみなす（読めなければ記録する）。</summary>
        Friend Shared Function IsEnabled() As Boolean
            Try
                Using key As RegistryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\CurrentControlSet\Control\FileSystem", writable:=False)
                    If key Is Nothing Then Return False
                    Dim value As Object = key.GetValue("LongPathsEnabled")
                    Return TypeOf value Is Integer AndAlso CInt(value) = 1
                End Using
            Catch ex As Exception When TypeOf ex Is Security.SecurityException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IO.IOException
                PlatformLog.Current.Write(LogLevel.Warning, "OS の長いパスの設定を読めなかった（無効とみなす）", ex)
                Return False
            End Try
        End Function

    End Class

End Namespace
