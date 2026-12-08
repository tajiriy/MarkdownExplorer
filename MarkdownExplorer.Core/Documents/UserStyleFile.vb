Imports System.IO
Imports System.Text
Imports MarkdownExplorer.Core.FileSystem

Namespace Documents

    ''' <summary>独自スタイルを作った結果（<see cref="UserStyleFile.Create"/>）。</summary>
    Public Enum UserStyleCreateOutcome
        ''' <summary>作った。</summary>
        Created
        ''' <summary>スタイルのフォルダがない（作らなかった。設定したフォルダのとき）。</summary>
        FolderMissing
        ''' <summary>同じ名前のファイル・フォルダがある（上書きしなかった）。</summary>
        Exists
    End Enum

    ''' <summary>
    ''' 新しい独自スタイルのファイルを作る（02 §7.8 の「追加」。M4-75・M4-85）。もとにするもの（ひな形か見本。<see cref="UserStyleCatalog.Content"/>）を
    ''' UTF-8（BOM 付き）で、上書きせずに書く。呼んだスレッドで書くので、UI スレッドからは呼ばず、場所ごとの関所を通して呼ぶ。
    ''' </summary>
    Public NotInheritable Class UserStyleFile

        Private Sub New()
        End Sub

        ''' <summary>
        ''' folder に name の独自スタイルを、base（既定はひな形）から作る。createFolder（既定のフォルダ）ならフォルダがなければ作り、そうでなければ作らずに
        ''' <see cref="UserStyleCreateOutcome.FolderMissing"/> を返す。同じ名前の項目があれば <see cref="UserStyleCreateOutcome.Exists"/>。アクセス拒否・切断などは、
        ''' その例外を投げる。name は <see cref="UserStyleCatalog.CheckName"/> を通ったもの。
        ''' </summary>
        Public Shared Function Create(folder As String, name As String, createFolder As Boolean,
                                      Optional base As UserStyleBase = UserStyleBase.Template) As UserStyleCreateOutcome
            If String.IsNullOrEmpty(folder) Then Throw New ArgumentException("フォルダが空です。", NameOf(folder))
            If UserStyleCatalog.CheckName(name) <> UserStyleNameProblem.None Then Throw New ArgumentException("独自スタイルの名前に使えません。", NameOf(name))
            ' 中身は先に組み立てる（もとにするものの誤りでは、フォルダを作らない）
            Dim text As String = UserStyleCatalog.Content(name, base)
            Dim extendedFolder As String = LongPath.ToExtended(folder)
            If Not Directory.Exists(extendedFolder) Then
                If Not createFolder Then Return UserStyleCreateOutcome.FolderMissing
                Directory.CreateDirectory(extendedFolder)
            End If
            Dim path As String = LongPath.ToExtended(UserStyleCatalog.PathFor(folder, name))
            If Directory.Exists(path) Then Return UserStyleCreateOutcome.Exists
            Dim encoding As New UTF8Encoding(encoderShouldEmitUTF8Identifier:=True)
            Dim bytes As Byte() = encoding.GetPreamble().Concat(encoding.GetBytes(text)).ToArray()
            Try
                Using stream As New FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)
                    stream.Write(bytes, 0, bytes.Length)
                End Using
            Catch ex As IOException When File.Exists(path) AndAlso Not (TypeOf ex Is FileNotFoundException OrElse TypeOf ex Is DirectoryNotFoundException)
                ' すでにある（作る前に確かめた後に、ほかで作られた）
                Return UserStyleCreateOutcome.Exists
            End Try
            Return UserStyleCreateOutcome.Created
        End Function

    End Class

End Namespace
