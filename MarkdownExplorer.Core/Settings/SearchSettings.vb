Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Logging
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Namespace Settings

    ''' <summary>検索の設定（02 §3、§10）。</summary>
    Public NotInheritable Class SearchSettings

        ''' <summary>ひらがなとカタカナを区別しない（02 §3.5。既定 ON）。変えたら名前の索引を作り直す（04 §4.2）。</summary>
        Public Property UnifyKana As Boolean = True

        ''' <summary>
        ''' あいまい検索を使う（02 §3.6。既定 ON。名前の語が 3 文字以上のとき、部分一致の下に、区切り線で分けてあいまい一致を出す。M3-31）。
        ''' 設定画面の項目は M3-35。
        ''' </summary>
        Public Property FuzzySearch As Boolean = True

        ''' <summary>
        ''' 最後に使った検索モード（02 §3.2 の「前回のモード」。M1-84b）。すべてのウィンドウで共通。設定ファイルには名前で書き、知らない名前
        ''' （新しい版で足したモードなど）は「すべて」として扱う（名前はそのまま書き戻す）。起動時のモードを固定にする設定は M3-35 で足す。
        ''' </summary>
        <JsonIgnore>
        Public Property LastMode As Search.SearchMode
            Get
                If String.IsNullOrWhiteSpace(LastModeName) Then Return Search.SearchMode.All
                For Each candidate As String In [Enum].GetNames(GetType(Search.SearchMode))
                    If String.Equals(candidate, LastModeName.Trim(), StringComparison.OrdinalIgnoreCase) Then
                        Return DirectCast([Enum].Parse(GetType(Search.SearchMode), candidate), Search.SearchMode)
                    End If
                Next
                Return Search.SearchMode.All
            End Get
            Set(value As Search.SearchMode)
                LastModeName = value.ToString()
            End Set
        End Property

        <JsonProperty("LastMode", NullValueHandling:=NullValueHandling.Ignore)>
        Private Property LastModeName As String

        ''' <summary>
        ''' 最後に選んだ検索の範囲（02 §3.3 の「前回の範囲」。M4-03）。新しいエクスプローラウィンドウ・タブはこの範囲から始める。設定のページには出さない
        ''' （設定のインポートでは今の値を残す）。設定ファイルには名前で書き、知らない名前は「全体」として扱う（名前はそのまま書き戻す）。
        ''' </summary>
        <JsonIgnore>
        Public Property LastScope As Search.SearchScope
            Get
                If String.IsNullOrWhiteSpace(LastScopeName) Then Return Search.SearchScope.All
                For Each candidate As String In [Enum].GetNames(GetType(Search.SearchScope))
                    If String.Equals(candidate, LastScopeName.Trim(), StringComparison.OrdinalIgnoreCase) Then
                        Return DirectCast([Enum].Parse(GetType(Search.SearchScope), candidate), Search.SearchScope)
                    End If
                Next
                Return Search.SearchScope.All
            End Get
            Set(value As Search.SearchScope)
                LastScopeName = value.ToString()
            End Set
        End Property

        <JsonProperty("LastScope", NullValueHandling:=NullValueHandling.Ignore)>
        Private Property LastScopeName As String

        ''' <summary>
        ''' 起動時のモード（02 §3.2 の「前回のモード」か「固定のモード」。M3-35）。Nothing なら前回のモード（<see cref="LastMode"/>）。設定ファイルには名前で書き
        ''' （前回のモードなら項目を書かない）、知らない名前（新しい版で足したモードなど）は前回のモードとして扱う（名前はそのまま書き戻す）。
        ''' </summary>
        <JsonIgnore>
        Public Property StartupMode As Search.SearchMode?
            Get
                If String.IsNullOrWhiteSpace(StartupModeName) Then Return Nothing
                For Each candidate As String In [Enum].GetNames(GetType(Search.SearchMode))
                    If String.Equals(candidate, StartupModeName.Trim(), StringComparison.OrdinalIgnoreCase) Then
                        Return DirectCast([Enum].Parse(GetType(Search.SearchMode), candidate), Search.SearchMode)
                    End If
                Next
                Return Nothing
            End Get
            Set(value As Search.SearchMode?)
                StartupModeName = If(value.HasValue, value.Value.ToString(), Nothing)
            End Set
        End Property

        <JsonProperty("StartupMode", NullValueHandling:=NullValueHandling.Ignore)>
        Private Property StartupModeName As String

        ''' <summary>新しく開くエクスプローラウィンドウの検索モード（固定のモードがあればそれ、なければ前回のモード）。</summary>
        <JsonIgnore>
        Public ReadOnly Property InitialMode As Search.SearchMode
            Get
                Dim fixedMode As Search.SearchMode? = StartupMode
                Return If(fixedMode.HasValue, fixedMode.Value, LastMode)
            End Get
        End Property

        ''' <summary>最大表示件数の下限・上限・既定（02 §10。M3-35）。</summary>
        Public Const MinResultLimit As Integer = 100
        Public Const MaxResultLimit As Integer = 10000
        Public Const DefaultResultLimit As Integer = 1000

        ''' <summary>
        ''' 検索結果の最大表示件数（02 §3.1・§3.9・§10。名前検索と本文検索の両方。既定 1,000 件、<see cref="MinResultLimit"/>〜<see cref="MaxResultLimit"/>。
        ''' 範囲の外の値は、読むときに範囲に収める）。
        ''' </summary>
        Public Property ResultLimit As Integer
            Get
                Return _resultLimit
            End Get
            Set(value As Integer)
                _resultLimit = Math.Max(MinResultLimit, Math.Min(MaxResultLimit, value))
            End Set
        End Property

        Private _resultLimit As Integer = DefaultResultLimit

        ''' <summary>この版が知らない項目（そのまま書き戻す）。</summary>
        <JsonExtensionData>
        Public Property Unknown As IDictionary(Of String, JToken)

    End Class

End Namespace
