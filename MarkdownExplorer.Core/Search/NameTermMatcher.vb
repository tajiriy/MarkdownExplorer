Imports System.Threading
Imports MarkdownExplorer.Core.Index

Namespace Search

    ''' <summary>
    ''' 名前に当てる部分一致の語（M1-65）。ピンの別名（M1-80）にも当て、名前に一致しなくても別名に一致すれば部分一致の質で満たす。
    ''' 別名に語を含む項目は <see cref="Prepare"/> で 1 回だけ求め、項目の番号のビットで印を付けておく（走査では、名前に一致しなかった項目のビットを見るだけ）。
    ''' </summary>
    Friend NotInheritable Class NameTermMatcher
        Inherits TermMatcher

        Private ReadOnly _matcher As SubstringMatcher

        ''' <summary>あいまい一致（試さないなら Nothing。別名には当てない。02 §4.2・07 §1 #63）。</summary>
        Private ReadOnly _fuzzy As FuzzyMatcher

        ''' <summary>ピンの別名（なければ Nothing）。</summary>
        Private ReadOnly _aliases As IReadOnlyList(Of PinAlias)

        ''' <summary>別名に語を含む項目の印（項目の番号のビット。<see cref="Prepare"/> で作る。そういう項目がなければ Nothing）。</summary>
        Private _aliasBits As Long()

        Public Sub New(matcher As SubstringMatcher, Optional aliases As IReadOnlyList(Of PinAlias) = Nothing, Optional fuzzy As FuzzyMatcher = Nothing)
            _matcher = matcher
            _aliases = aliases
            _fuzzy = fuzzy
        End Sub

        Public Overrides ReadOnly Property CanMatchFuzzy As Boolean
            Get
                Return _fuzzy IsNot Nothing
            End Get
        End Property

        Public Overrides Function MatchFuzzy(entry As EntryCursor, ByRef score As Integer) As Boolean
            score = 0
            If _fuzzy Is Nothing Then Return False
            Return _fuzzy.Match(entry.NormalizedChars, entry.NormalizedStart, entry.NormalizedLength,
                                entry.DisplayChars, entry.DisplayStart, entry.DisplayLength, score)
        End Function

        Public Overrides Sub Prepare(index As NameIndex, cancellationToken As CancellationToken)
            Dim bits As Long() = Nothing
            If _aliases IsNot Nothing Then
                For Each [alias] As PinAlias In _aliases
                    cancellationToken.ThrowIfCancellationRequested()
                    If [alias].Entry < 0 OrElse [alias].Entry >= index.Count Then Continue For
                    If _matcher.IndexOf([alias].Normalized, 0, [alias].Normalized.Length) < 0 Then Continue For
                    If bits Is Nothing Then bits = New Long((index.Count + 63) \ 64 - 1) {}
                    bits([alias].Entry >> 6) = bits([alias].Entry >> 6) Or (1L << ([alias].Entry And 63))
                Next
            End If
            _aliasBits = bits
        End Sub

        Public Overrides Function Match(entry As EntryCursor) As MatchQuality
            Dim quality As MatchQuality = _matcher.Match(entry.NormalizedChars, entry.NormalizedStart, entry.NormalizedLength,
                                                         entry.DisplayChars, entry.DisplayStart, entry.DisplayLength, (entry.Flags And EntryFlags.Directory) = 0)
            If quality = MatchQuality.None AndAlso _aliasBits IsNot Nothing Then
                Dim number As Integer = entry.EntryIndex
                If (number >> 6) < _aliasBits.Length AndAlso (_aliasBits(number >> 6) And (1L << (number And 63))) <> 0 Then Return MatchQuality.Substring
            End If
            Return quality
        End Function

    End Class

End Namespace
