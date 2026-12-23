Imports System.Threading
Imports MarkdownExplorer.Core.Index

Namespace Search

    ''' <summary>
    ''' 拡張子（<c>ext:</c>。02 §3.4、M1-68）: ファイルの検索用の名前が「<c>.</c> + 拡張子」で終わるか（<c>;</c> 区切りで書いた拡張子のどれか）。拡張子には
    ''' 名前と同じ正規化をかけて比べる（大文字小文字・全角半角を区別しない）。<c>tar.gz</c> のように <c>.</c> を含む拡張子も書ける（<c>ext:gz</c> も
    ''' <c>a.tar.gz</c> に一致する）。フォルダは一致しない（07 §1 #50）。一致の質は部分一致（02 §3.7）。
    ''' </summary>
    Friend NotInheritable Class ExtensionTermMatcher
        Inherits TermMatcher

        ''' <summary>「<c>.</c> + 正規化した拡張子」（重複と空を除く）。</summary>
        Private ReadOnly _suffixes As Char()()

        ''' <param name="normalizedExtensions">正規化した拡張子（先頭の <c>.</c> は外したもの）。</param>
        Public Sub New(normalizedExtensions As IEnumerable(Of String))
            If normalizedExtensions Is Nothing Then Throw New ArgumentNullException(NameOf(normalizedExtensions))
            _suffixes = normalizedExtensions.Where(Function(extension) extension.Length > 0).Distinct(StringComparer.Ordinal).
                Select(Function(extension) ("." & extension).ToCharArray()).ToArray()
        End Sub

        Public Overrides Function Match(entry As EntryCursor) As MatchQuality
            If (entry.Flags And EntryFlags.Directory) <> 0 Then Return MatchQuality.None
            For Each suffix As Char() In _suffixes
                If EndsWith(entry.NormalizedChars, entry.NormalizedStart, entry.NormalizedLength, suffix) Then Return MatchQuality.Substring
            Next
            Return MatchQuality.None
        End Function

        Private Shared Function EndsWith(chars As Char(), start As Integer, length As Integer, suffix As Char()) As Boolean
            If length < suffix.Length Then Return False
            Dim offset As Integer = start + length - suffix.Length
            For i As Integer = 0 To suffix.Length - 1
                If chars(offset + i) <> suffix(i) Then Return False
            Next
            Return True
        End Function

    End Class

End Namespace
