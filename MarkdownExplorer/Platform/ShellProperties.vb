Imports System.ComponentModel
Imports System.Runtime.InteropServices
Imports MarkdownExplorer.Core.FileSystem

Namespace Platform

    ''' <summary>
    ''' OS 標準のプロパティ画面を出す（02 §5.4 の「プロパティ」。M3-22）。1 つなら <c>SHObjectProperties</c>（パスで渡す。プロパティ画面は OS が別のスレッドで
    ''' 出すので、呼んだスレッドはすぐ終わってよい）を、ネットワークで待つことがあるので呼ぶたびに作る STA スレッドで呼ぶ（04 §14）。同じフォルダの複数なら、
    ''' PIDL を作業のスレッドで作り（ネットワークで待つため）、データオブジェクトを作って <c>SHMultiFileProperties</c> を呼ぶのは呼び出し側（UI スレッド）で行う
    ''' （標準エクスプローラと同じ、まとめたプロパティ）。データオブジェクトは、OS がプロパティ画面のスレッドから読むので、すぐ終わるスレッドで作ると読めなくなる
    ''' （アプリで確かめた。デスクトップのプロパティが出た）。
    ''' </summary>
    Friend NotInheritable Class ShellProperties

        Private Sub New()
        End Sub

        Private Const SHOP_FILEPATH As UInteger = &H2UI

        Private Shared ReadOnly IID_IDataObject As New Guid("0000010e-0000-0000-C000-000000000046")

        ''' <summary>
        ''' paths（1 つ、または同じフォルダの複数。ふだんの形のフルパス）のプロパティ画面を出す。owner は親の窓。出せなければ例外（Win32Exception・COMException など）で
        ''' 終わる Task を返す。
        ''' </summary>
        Friend Shared Async Function ShowAsync(paths As IReadOnlyList(Of String), owner As IntPtr) As Task
            If paths Is Nothing OrElse paths.Count = 0 Then Throw New ArgumentException("項目がありません。", NameOf(paths))
            If paths.Count = 1 Then
                Await StaWorker.RunAsync("ShellProperties", Function() ShowSingle(paths(0), owner))
                Return
            End If
            Dim parent As String = FolderPath.GetParent(paths(0))
            If parent Is Nothing Then Throw New ArgumentException("親フォルダのない項目は、まとめてプロパティを出せません。", NameOf(paths))
            ' PIDL は作業のスレッドで作る（作れなかった分は、そこで解放する）
            Dim pidls As List(Of IntPtr) = Await StaWorker.RunAsync("ShellProperties", Function() ParseAll(parent, paths))
            Try
                ShowMultiple(pidls)
            Finally
                For Each pidl As IntPtr In pidls
                    ShellItemIds.Free(pidl)
                Next
            End Try
        End Function

        ''' <summary>STA スレッドで呼ぶ。</summary>
        Private Shared Function ShowSingle(path As String, owner As IntPtr) As Boolean
            If Not SHObjectProperties(owner, SHOP_FILEPATH, LongPath.ToNormal(path), Nothing) Then
                Throw New Win32Exception(0, "OS がプロパティ画面を出しませんでした")
            End If
            Return True
        End Function

        ''' <summary>親フォルダと項目の PIDL（先頭が親。呼び出し側が解放する）。途中で作れなければ、作った分を解放して例外。</summary>
        Private Shared Function ParseAll(parent As String, paths As IReadOnlyList(Of String)) As List(Of IntPtr)
            Dim pidls As New List(Of IntPtr)()
            Try
                pidls.Add(ShellItemIds.Parse(parent))
                For Each path As String In paths
                    pidls.Add(ShellItemIds.Parse(path))
                Next
                Return pidls
            Catch
                For Each pidl As IntPtr In pidls
                    ShellItemIds.Free(pidl)
                Next
                Throw
            End Try
        End Function

        ''' <summary>pidls（先頭が親、残りが項目）から、まとめたプロパティ画面を出す。データオブジェクトを読む OS のために、終わらない STA（UI スレッド）で呼ぶ。</summary>
        Private Shared Sub ShowMultiple(pidls As List(Of IntPtr))
            Dim relative As IntPtr() = pidls.Skip(1).Select(Function(pidl) ShellItemIds.LastId(pidl)).ToArray()
            Dim iid As Guid = IID_IDataObject
            Dim dataObject As IntPtr = IntPtr.Zero
            Try
                Marshal.ThrowExceptionForHR(SHCreateDataObject(pidls(0), CUInt(relative.Length), relative, IntPtr.Zero, iid, dataObject))
                Marshal.ThrowExceptionForHR(SHMultiFileProperties(dataObject, 0UI))
            Finally
                If dataObject <> IntPtr.Zero Then Marshal.Release(dataObject)
            End Try
        End Sub

        <DllImport("shell32.dll", CharSet:=CharSet.Unicode, ExactSpelling:=True)>
        Private Shared Function SHObjectProperties(owner As IntPtr, objectType As UInteger, objectName As String, propertyPage As String) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("shell32.dll", ExactSpelling:=True)>
        Private Shared Function SHCreateDataObject(folder As IntPtr, count As UInteger, <MarshalAs(UnmanagedType.LPArray)> items As IntPtr(), inner As IntPtr,
                                                   ByRef riid As Guid, ByRef dataObject As IntPtr) As Integer
        End Function

        <DllImport("shell32.dll", ExactSpelling:=True)>
        Private Shared Function SHMultiFileProperties(dataObject As IntPtr, flags As UInteger) As Integer
        End Function

    End Class

End Namespace
