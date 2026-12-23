Imports System.IO

''' <summary>
''' このプロセスの一時フォルダ（<c>TMP</c>・<c>TEMP</c>）を、専用の空のフォルダに差し替える。<c>Path.GetTempPath()</c> の直下の固定の名前
''' （<c>mdexplorer-diag-*</c> など）を使う本体のコードを、ほかのビルド・テストと並べて走らせても、取り合わず数え間違えずに確かめるため（T-09。M4-338）。
''' <see cref="IDisposable.Dispose"/> で元に戻して消す。
''' </summary>
Friend NotInheritable Class TempIsolation
    Implements IDisposable

    Private ReadOnly _oldTmp As String
    Private ReadOnly _oldTemp As String
    Private ReadOnly _folder As TestFolder

    Public Sub New()
        _oldTmp = Environment.GetEnvironmentVariable("TMP")
        _oldTemp = Environment.GetEnvironmentVariable("TEMP")
        _folder = New TestFolder()
        Environment.SetEnvironmentVariable("TMP", _folder.Path)
        Environment.SetEnvironmentVariable("TEMP", _folder.Path)
    End Sub

    ''' <summary>差し替えた一時フォルダ。</summary>
    Public ReadOnly Property Path As String
        Get
            Return _folder.Path
        End Get
    End Property

    Public Sub Dispose() Implements IDisposable.Dispose
        Environment.SetEnvironmentVariable("TMP", _oldTmp)
        Environment.SetEnvironmentVariable("TEMP", _oldTemp)
        _folder.Dispose()
    End Sub

End Class
