Imports System.Runtime.InteropServices
Imports MarkdownExplorer.Core.FileSystem

Namespace Platform

    ''' <summary>
    ''' 標準エクスプローラで、フォルダを開いて項目を選ぶ（04 §9 の「標準エクスプローラで開く」。M3-20）。PIDL を <c>SHParseDisplayName</c> で作り、
    ''' <c>SHOpenFolderAndSelectItems</c> で開く（成否を HRESULT で受け取れる。<c>explorer.exe /select</c> は成否が分からないので使わない）。
    ''' 選ぶ項目がなければ、フォルダそのものを開く（<see cref="ShellLauncher.ExploreAsync"/>。<c>SHOpenFolderAndSelectItems</c> は、選ぶ項目を渡さないと
    ''' フォルダを親の中で選ぶため）。シェル API なので <c>\\?\</c> を付けない。ネットワークで待つことがあるので、呼ぶたびに作る STA スレッドで呼ぶ（04 §14）。
    ''' </summary>
    Friend NotInheritable Class ShellReveal

        Private Sub New()
        End Sub

        ''' <summary>
        ''' target のフォルダを開き、項目を選ぶ。フォルダそのものを開けなかった（<c>explore</c> の動詞が使えない環境）ときは、親を開いてそのフォルダを選ぶ形に
        ''' 切り替える。開けなかったら <see cref="COMException"/>（または <see cref="ComponentModel.Win32Exception"/> など、HRESULT による型）で終わる。
        ''' </summary>
        Friend Shared Async Function OpenAsync(target As RevealTarget, owner As IntPtr) As Task
            If target Is Nothing Then Throw New ArgumentNullException(NameOf(target))
            Dim selection As RevealTarget = target
            If target.Items.Count = 0 Then
                Dim failure As ComponentModel.Win32Exception = Nothing
                Try
                    Await ShellLauncher.ExploreAsync(LongPath.ToNormal(target.Folder), owner)
                    Return
                Catch ex As ComponentModel.Win32Exception
                    failure = ex
                End Try
                Dim parent As String = FolderPath.GetParent(target.Folder)
                If parent Is Nothing Then Throw failure
                selection = New RevealTarget(parent, {target.Folder})
            End If
            Await StaWorker.RunAsync("ShellReveal", Function() Open(selection))
        End Function

        ''' <summary>STA スレッドで呼ぶ。</summary>
        Private Shared Function Open(target As RevealTarget) As Boolean
            Dim folder As IntPtr = IntPtr.Zero
            Dim items As New List(Of IntPtr)()
            Try
                folder = Parse(target.Folder)
                For Each item As String In target.Items
                    items.Add(Parse(item))
                Next
                ' 選ぶ項目は、フォルダからの相対（最後の 1 つ）で渡す
                Dim relative As IntPtr() = items.Select(Function(pidl) ILFindLastID(pidl)).ToArray()
                Marshal.ThrowExceptionForHR(SHOpenFolderAndSelectItems(folder, CUInt(relative.Length), relative, 0UI))
            Finally
                For Each pidl As IntPtr In items
                    ILFree(pidl)
                Next
                If folder <> IntPtr.Zero Then ILFree(folder)
            End Try
            Return True
        End Function

        ''' <summary>path の PIDL（呼び出し側が <c>ILFree</c> で解放する）。作れなければ COMException（見つからない・つながらないなど）。</summary>
        Private Shared Function Parse(path As String) As IntPtr
            Dim pidl As IntPtr = IntPtr.Zero
            Dim attributes As UInteger
            Marshal.ThrowExceptionForHR(SHParseDisplayName(LongPath.ToNormal(path), IntPtr.Zero, pidl, 0UI, attributes))
            Return pidl
        End Function

        <DllImport("shell32.dll", CharSet:=CharSet.Unicode, ExactSpelling:=True)>
        Private Shared Function SHParseDisplayName(name As String, bindingContext As IntPtr, ByRef pidl As IntPtr, attributesIn As UInteger, ByRef attributesOut As UInteger) As Integer
        End Function

        <DllImport("shell32.dll", ExactSpelling:=True)>
        Private Shared Function SHOpenFolderAndSelectItems(folder As IntPtr, count As UInteger, <MarshalAs(UnmanagedType.LPArray)> items As IntPtr(), flags As UInteger) As Integer
        End Function

        <DllImport("shell32.dll", ExactSpelling:=True)>
        Private Shared Function ILFindLastID(pidl As IntPtr) As IntPtr
        End Function

        <DllImport("shell32.dll", ExactSpelling:=True)>
        Private Shared Sub ILFree(pidl As IntPtr)
        End Sub

    End Class

End Namespace
