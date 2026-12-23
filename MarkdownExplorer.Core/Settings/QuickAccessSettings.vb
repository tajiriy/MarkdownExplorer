Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Logging
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Namespace Settings

    ''' <summary>
    ''' クイックアクセスの設定（02 §4.3・§4.4・§10 の「クイックアクセス」。M3-36）。表示件数はサイドバーと候補表示（02 §3.1）の両方に効く（07 §1 #184）。
    ''' 範囲の外の値は、読むときに範囲に収める。
    ''' </summary>
    Public NotInheritable Class QuickAccessSettings

        ''' <summary>表示件数の下限・上限（02 §10）。</summary>
        Public Const MinCount As Integer = 5
        Public Const MaxCount As Integer = 50

        ''' <summary>「よく使う」の表示件数の既定（02 §4.3 の上位 15 件）。</summary>
        Public Const DefaultFrequentCount As Integer = 15

        ''' <summary>「最近使った」の表示件数の既定（02 §4.4 の最新 20 件）。</summary>
        Public Const DefaultRecentCount As Integer = 20

        ''' <summary>半減期（日）の下限・上限・既定（02 §4.3）。</summary>
        Public Const MinHalfLifeDays As Integer = 1
        Public Const MaxHalfLifeDays As Integer = 90
        Public Const DefaultHalfLifeDays As Integer = 14

        ''' <summary>「よく使う」の表示件数（<see cref="MinCount"/>〜<see cref="MaxCount"/>）。</summary>
        Public Property FrequentCount As Integer
            Get
                Return _frequentCount
            End Get
            Set(value As Integer)
                _frequentCount = Clamp(value, MinCount, MaxCount)
            End Set
        End Property

        Private _frequentCount As Integer = DefaultFrequentCount

        ''' <summary>「最近使った」の表示件数（<see cref="MinCount"/>〜<see cref="MaxCount"/>）。</summary>
        Public Property RecentCount As Integer
            Get
                Return _recentCount
            End Get
            Set(value As Integer)
                _recentCount = Clamp(value, MinCount, MaxCount)
            End Set
        End Property

        Private _recentCount As Integer = DefaultRecentCount

        ''' <summary>
        ''' 「よく使う」のスコアの半減期（日。<see cref="MinHalfLifeDays"/>〜<see cref="MaxHalfLifeDays"/>）。変えると、それまでのスコアも新しい半減期で減っていく
        ''' （<see cref="QuickAccess.UsageStore.HalfLife"/>）。
        ''' </summary>
        Public Property HalfLifeDays As Integer
            Get
                Return _halfLifeDays
            End Get
            Set(value As Integer)
                _halfLifeDays = Clamp(value, MinHalfLifeDays, MaxHalfLifeDays)
            End Set
        End Property

        Private _halfLifeDays As Integer = DefaultHalfLifeDays

        ''' <summary>半減期（<see cref="HalfLifeDays"/> の日数）。</summary>
        <JsonIgnore>
        Public ReadOnly Property HalfLife As TimeSpan
            Get
                Return TimeSpan.FromDays(HalfLifeDays)
            End Get
        End Property

        ''' <summary>
        ''' この場所の履歴を記録しない（02 §4.5。M3-37）: この場所と配下を使っても、よく使う・最近使ったに記録しない。端末ごとの値（設定のインポートでは
        ''' 今の値を残す。02 §10）。読むときに空の要素を除く。書き換えるときは、新しいリストを入れる（ほかのスレッドが読んでいる間に、中身を変えない）。
        ''' </summary>
        Public Property ExcludedLocations As New List(Of String)()

        ''' <summary>読み込んだ後に、値を使える形にそろえる（null を空のリストに、空の要素を除く）。</summary>
        Public Sub Normalize()
            ExcludedLocations = If(ExcludedLocations, New List(Of String)()).Where(Function(location) Not String.IsNullOrWhiteSpace(location)).ToList()
        End Sub

        ''' <summary>この版が知らない項目（そのまま書き戻す）。</summary>
        <JsonExtensionData>
        Public Property Unknown As IDictionary(Of String, JToken)

        Private Shared Function Clamp(value As Integer, minimum As Integer, maximum As Integer) As Integer
            Return Math.Max(minimum, Math.Min(maximum, value))
        End Function

    End Class

End Namespace
