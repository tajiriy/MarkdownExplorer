Imports System.Runtime.InteropServices
Imports MarkdownExplorer.Core.Startup
Imports Microsoft.Win32

Namespace Platform

    ''' <summary>
    ''' 利用者ごとのレジストリ（HKCU）の読み書き（.md の関連付け。02 §9、M2-59）。値は文字列（REG_SZ）だけを扱う。ローカルのレジストリだが、UI スレッドの外で使う
    ''' （04 §14）。関連付けを変えたら <see cref="NotifyAssociationsChanged"/> でシェルに知らせる。
    ''' </summary>
    Friend NotInheritable Class UserRegistry
        Implements IUserRegistry

        Private Const SHCNE_ASSOCCHANGED As Integer = &H8000000
        Private Const SHCNF_IDLIST As UInteger = &H0UI

        <DllImport("shell32.dll")>
        Private Shared Sub SHChangeNotify(wEventId As Integer, uFlags As UInteger, dwItem1 As IntPtr, dwItem2 As IntPtr)
        End Sub

        ''' <summary>関連付けを変えたことをシェルに知らせる（標準エクスプローラのアイコン・「プログラムから開く」を読み直させる）。</summary>
        Friend Shared Sub NotifyAssociationsChanged()
            SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero)
        End Sub

        Public Function GetString(key As String, name As String) As String Implements IUserRegistry.GetString
            Using opened As RegistryKey = Registry.CurrentUser.OpenSubKey(key)
                If opened Is Nothing Then Return Nothing
                Return TryCast(opened.GetValue(name), String)
            End Using
        End Function

        Public Function GetValueNames(key As String) As IReadOnlyList(Of String) Implements IUserRegistry.GetValueNames
            Using opened As RegistryKey = Registry.CurrentUser.OpenSubKey(key)
                If opened Is Nothing Then Return Nothing
                Return opened.GetValueNames()
            End Using
        End Function

        Public Function GetSubKeyCount(key As String) As Integer Implements IUserRegistry.GetSubKeyCount
            Using opened As RegistryKey = Registry.CurrentUser.OpenSubKey(key)
                If opened Is Nothing Then Return -1
                Return opened.SubKeyCount
            End Using
        End Function

        Public Sub SetString(key As String, name As String, value As String) Implements IUserRegistry.SetString
            Using created As RegistryKey = Registry.CurrentUser.CreateSubKey(key)
                created.SetValue(name, value, RegistryValueKind.String)
            End Using
        End Sub

        Public Sub DeleteValue(key As String, name As String) Implements IUserRegistry.DeleteValue
            Using opened As RegistryKey = Registry.CurrentUser.OpenSubKey(key, writable:=True)
                If opened IsNot Nothing Then opened.DeleteValue(name, throwOnMissingValue:=False)
            End Using
        End Sub

        Public Sub DeleteKeyTree(key As String) Implements IUserRegistry.DeleteKeyTree
            Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey:=False)
        End Sub

    End Class

End Namespace
