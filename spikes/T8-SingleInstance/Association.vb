Imports System.Runtime.InteropServices
Imports Microsoft.Win32

''' <summary>
''' .md・.markdown を、ユーザー単位（HKCU。管理者権限は不要）で「プログラムから開く」の候補として登録・解除する（02 §9、M0-35）。
''' Windows 10/11 では、アプリが既定のアプリを直接変えることはできない（UserChoice はユーザーが選ぶ）。
''' 登録すると「既定のアプリ」の設定画面にこのアプリが出るように、RegisteredApplications と Capabilities も書く。
''' スパイクなので ProgID などの名前に「Spike」を付け、本体の登録とぶつからないようにする。
''' </summary>
Friend NotInheritable Class Association

    Private Sub New()
    End Sub

    Friend Const ProgId As String = "MarkdownExplorer.Spike.Markdown"
    Friend Const ApplicationRegistrationName As String = "MarkdownExplorer.Spike"
    Private Const CapabilitiesKey As String = "Software\MarkdownExplorer.Spike\Capabilities"
    Private Const ApplicationKey As String = "Software\MarkdownExplorer.Spike"
    Private Shared ReadOnly Extensions As String() = {".md", ".markdown"}

    Private Const SHCNE_ASSOCCHANGED As Integer = &H8000000
    Private Const SHCNF_IDLIST As UInteger = &H0UI

    <DllImport("shell32.dll")>
    Private Shared Sub SHChangeNotify(wEventId As Integer, uFlags As UInteger, dwItem1 As IntPtr, dwItem2 As IntPtr)
    End Sub

    ''' <summary>書き込む内容（HKCU の下のキー、値の名前〔空なら既定値〕、値）。dry-run で表示し、Register で書く。</summary>
    Friend Shared Function PlannedWrites(exePath As String) As List(Of Tuple(Of String, String, String))
        Dim writes As New List(Of Tuple(Of String, String, String))()
        Dim classKey As String = "Software\Classes\" & ProgId
        writes.Add(Tuple.Create(classKey, "", "Markdown（MarkdownExplorer スパイク）"))
        writes.Add(Tuple.Create(classKey & "\DefaultIcon", "", """" & exePath & """,0"))
        ' 「プログラムから開く」に出るアプリ名（書かないと exe のバージョン情報の説明が使われる）
        writes.Add(Tuple.Create(classKey & "\shell\open", "FriendlyAppName", "MarkdownExplorer（スパイク）"))
        writes.Add(Tuple.Create(classKey & "\shell\open\command", "", """" & exePath & """ ""%1"""))
        For Each extension As String In Extensions
            writes.Add(Tuple.Create("Software\Classes\" & extension & "\OpenWithProgids", ProgId, ""))
        Next
        writes.Add(Tuple.Create(CapabilitiesKey, "ApplicationName", "MarkdownExplorer（スパイク）"))
        writes.Add(Tuple.Create(CapabilitiesKey, "ApplicationDescription", "Markdown のビューワ（技術検証 T8）"))
        For Each extension As String In Extensions
            writes.Add(Tuple.Create(CapabilitiesKey & "\FileAssociations", extension, ProgId))
        Next
        writes.Add(Tuple.Create("Software\RegisteredApplications", ApplicationRegistrationName, CapabilitiesKey))
        Return writes
    End Function

    ''' <summary>登録する。ユーザーの環境を変えるので、ユーザーが実行する（07 §3）。</summary>
    Friend Shared Sub Register(exePath As String)
        For Each write As Tuple(Of String, String, String) In PlannedWrites(exePath)
            Using key As RegistryKey = Registry.CurrentUser.CreateSubKey(write.Item1)
                key.SetValue(write.Item2, write.Item3, RegistryValueKind.String)
            End Using
        Next
        SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero)
    End Sub

    ''' <summary>
    ''' 登録を解除する。このアプリが書いたものだけを消す（.md のキーそのものや、ほかのアプリの OpenWithProgids には触れない）。
    ''' ユーザーがこのアプリを既定に選んでいた場合、UserChoice は残るが、ProgID が消えるので、次に開くときに Windows がアプリを選び直させる。
    ''' </summary>
    Friend Shared Sub Unregister()
        Registry.CurrentUser.DeleteSubKeyTree("Software\Classes\" & ProgId, False)
        For Each extension As String In Extensions
            Using key As RegistryKey = Registry.CurrentUser.OpenSubKey("Software\Classes\" & extension & "\OpenWithProgids", True)
                If key IsNot Nothing Then key.DeleteValue(ProgId, False)
            End Using
            ' 登録で作られて空になったキーは消す（値も子のキーもないときだけ。ほかのアプリの値があれば残す。M0 のレビュー）
            DeleteKeyIfEmpty("Software\Classes\" & extension & "\OpenWithProgids")
            DeleteKeyIfEmpty("Software\Classes\" & extension)
        Next
        Registry.CurrentUser.DeleteSubKeyTree(ApplicationKey, False)
        Using key As RegistryKey = Registry.CurrentUser.OpenSubKey("Software\RegisteredApplications", True)
            If key IsNot Nothing Then key.DeleteValue(ApplicationRegistrationName, False)
        End Using
        SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero)
    End Sub

    ''' <summary>HKCU の下のキーが、値（既定値を含む）も子のキーも持たなければ消す。</summary>
    Private Shared Sub DeleteKeyIfEmpty(subKey As String)
        Dim empty As Boolean
        Using key As RegistryKey = Registry.CurrentUser.OpenSubKey(subKey)
            If key Is Nothing Then Return
            empty = key.ValueCount = 0 AndAlso key.SubKeyCount = 0
        End Using
        If empty Then Registry.CurrentUser.DeleteSubKey(subKey, False)
    End Sub

    ''' <summary>今の状態を読むだけで返す（レジストリを変えない）。</summary>
    Friend Shared Function Describe() As List(Of String)
        Dim lines As New List(Of String)()
        Using key As RegistryKey = Registry.CurrentUser.OpenSubKey("Software\Classes\" & ProgId & "\shell\open\command")
            lines.Add("ProgID の開くコマンド: " & If(key Is Nothing, "（登録なし）", CStr(key.GetValue(""))))
        End Using
        For Each extension As String In Extensions
            Using key As RegistryKey = Registry.CurrentUser.OpenSubKey("Software\Classes\" & extension & "\OpenWithProgids")
                lines.Add(String.Format("{0} の OpenWithProgids にこのアプリ: {1}", extension, key IsNot Nothing AndAlso key.GetValueNames().Contains(ProgId)))
            End Using
            Using key As RegistryKey = Registry.CurrentUser.OpenSubKey("Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\" & extension & "\UserChoice")
                lines.Add(String.Format("{0} の既定（UserChoice）: {1}", extension, If(key Is Nothing, "（なし）", CStr(key.GetValue("ProgId")))))
            End Using
        Next
        Using key As RegistryKey = Registry.CurrentUser.OpenSubKey("Software\RegisteredApplications")
            lines.Add("RegisteredApplications にこのアプリ: " & (key IsNot Nothing AndAlso key.GetValueNames().Contains(ApplicationRegistrationName)).ToString())
        End Using
        Return lines
    End Function

    ''' <summary>「既定のアプリ」の設定画面の、このアプリのページの URI（登録の後に開いて、ユーザーに選んでもらう。02 §9）。</summary>
    Friend Shared ReadOnly Property DefaultAppsSettingsUri As String
        Get
            Return "ms-settings:defaultapps?registeredAppUser=" & ApplicationRegistrationName
        End Get
    End Property

End Class
