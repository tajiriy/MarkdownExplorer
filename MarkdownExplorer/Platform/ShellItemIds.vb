Imports System.Runtime.InteropServices
Imports MarkdownExplorer.Core.FileSystem

Namespace Platform

    ''' <summary>
    ''' シェルの項目の ID リスト（PIDL）を作る・解放する（標準エクスプローラで開く・プロパティ。M3-20・M3-22）。シェル API なので <c>\\?\</c> を付けない
    ''' （ふだんの形にして渡す）。ネットワークで待つことがあるので、UI スレッドの外の STA スレッドで呼ぶ（04 §14）。
    ''' </summary>
    Friend NotInheritable Class ShellItemIds

        Private Sub New()
        End Sub

        ''' <summary>path の PIDL（呼び出し側が <see cref="Free"/> で解放する）。作れなければ COMException など（見つからない・つながらないなど。HRESULT による型）。</summary>
        Friend Shared Function Parse(path As String) As IntPtr
            Dim pidl As IntPtr = IntPtr.Zero
            Dim attributes As UInteger
            Marshal.ThrowExceptionForHR(SHParseDisplayName(LongPath.ToNormal(path), IntPtr.Zero, pidl, 0UI, attributes))
            Return pidl
        End Function

        ''' <summary>pidl の最後の項目（親からの相対。pidl の中を指すので、解放しない）。</summary>
        Friend Shared Function LastId(pidl As IntPtr) As IntPtr
            Return ILFindLastID(pidl)
        End Function

        ''' <summary><see cref="Parse"/> で作った PIDL を解放する（IntPtr.Zero なら何もしない）。</summary>
        Friend Shared Sub Free(pidl As IntPtr)
            If pidl <> IntPtr.Zero Then ILFree(pidl)
        End Sub

        <DllImport("shell32.dll", CharSet:=CharSet.Unicode, ExactSpelling:=True)>
        Private Shared Function SHParseDisplayName(name As String, bindingContext As IntPtr, ByRef pidl As IntPtr, attributesIn As UInteger, ByRef attributesOut As UInteger) As Integer
        End Function

        <DllImport("shell32.dll", ExactSpelling:=True)>
        Private Shared Function ILFindLastID(pidl As IntPtr) As IntPtr
        End Function

        <DllImport("shell32.dll", ExactSpelling:=True)>
        Private Shared Sub ILFree(pidl As IntPtr)
        End Sub

    End Class

End Namespace
