Imports MarkdownExplorer.Core.Rules
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Namespace Index

    ''' <summary>ルートの種類（02 §2.2）。追加したときに判定して保存する（起動のたびに判定し直さない。ドライブが外れていても種類を保つため）。</summary>
    Public Enum RootKind
        ''' <summary>任意のローカルフォルダ。</summary>
        Folder
        ''' <summary>ローカル固定ドライブ（<c>C:\</c>）。</summary>
        Drive
        ''' <summary>UNC パス、またはネットワークドライブ。</summary>
        Network
        ''' <summary>OneDrive などのクラウド同期フォルダ。</summary>
        Synced
    End Enum

    ''' <summary>再スキャンの方針（02 §2.2）。</summary>
    Public Enum RescanPolicy
        ''' <summary>起動時に毎回。</summary>
        OnStartup
        ''' <summary>N 時間ごと（<see cref="IndexRoot.RescanIntervalHours"/>）。</summary>
        Interval
        ''' <summary>手動のみ。</summary>
        Manual
    End Enum

    ''' <summary>
    ''' 索引のルート 1 つとその設定（02 §2.2、M1-34）。設定ファイル（<c>settings.json</c> の Indexing.Roots）に保存する。
    ''' 種類と再スキャンの方針は名前の文字列で保存し、知らない名前（新しい版の値・書き誤り）でも設定ファイル全体が読めなくならないようにする
    ''' （知らない名前は、そのまま書き戻す）。種類によって既定が変わる項目（再スキャン・変更監視・本文索引）は、設定ファイルになければ種類の既定を使う。
    ''' </summary>
    Public NotInheritable Class IndexRoot

        ''' <summary>ネットワークのルートの、再スキャンの間隔の既定（02 §2.2）。</summary>
        Public Const DefaultIntervalHours As Integer = 24

        ''' <summary>ルートのパス（<see cref="RootPath.Normalize"/> でそろえた形。ドライブは <c>C:\</c>、ほかは末尾の区切りなし）。</summary>
        Public Property Path As String

        ''' <summary>種類。設定ファイルの名前が知らないものなら <see cref="RootKind.Folder"/> として扱う（名前はそのまま書き戻す）。</summary>
        <JsonIgnore>
        Public Property Kind As RootKind
            Get
                Return ParseName(KindName, RootKind.Folder)
            End Get
            Set(value As RootKind)
                KindName = value.ToString()
            End Set
        End Property

        <JsonProperty("Kind", NullValueHandling:=NullValueHandling.Ignore)>
        Private Property KindName As String

        ''' <summary>索引の対象にするか（一時的に外すときは False。外しても、内側の範囲は外側のルートに含めない）。</summary>
        Public Property Enabled As Boolean = True

        ''' <summary>最大階層（ルートの直下を 1 とする。Nothing なら無制限）。</summary>
        Public Property MaxDepth As Integer?

        ''' <summary>再スキャンの方針。設定ファイルの名前が知らないものなら、種類の既定として扱う（名前はそのまま書き戻す）。</summary>
        <JsonIgnore>
        Public Property Rescan As RescanPolicy
            Get
                Return ParseName(RescanName, DefaultRescan(Kind))
            End Get
            Set(value As RescanPolicy)
                RescanName = value.ToString()
            End Set
        End Property

        <JsonProperty("Rescan", NullValueHandling:=NullValueHandling.Ignore)>
        Private Property RescanName As String

        ''' <summary>再スキャンの間隔（時間。<see cref="RescanPolicy.Interval"/> のとき使う）。</summary>
        Public Property RescanIntervalHours As Integer = DefaultIntervalHours

        ''' <summary>変更監視（起動中のリアルタイム反映）。設定ファイルになければ、種類の既定（ネットワークは OFF、ほかは ON）。</summary>
        <JsonIgnore>
        Public Property Watch As Boolean
            Get
                Return If(WatchValue, Kind <> RootKind.Network)
            End Get
            Set(value As Boolean)
                WatchValue = value
            End Set
        End Property

        <JsonProperty("Watch", NullValueHandling:=NullValueHandling.Ignore)>
        Private Property WatchValue As Boolean?

        ''' <summary>本文索引（Markdown の本文を取り込むか）。設定ファイルになければ、種類の既定（ネットワークは OFF、ほかは ON）。</summary>
        <JsonIgnore>
        Public Property FullText As Boolean
            Get
                Return If(FullTextValue, Kind <> RootKind.Network)
            End Get
            Set(value As Boolean)
                FullTextValue = value
            End Set
        End Property

        <JsonProperty("FullText", NullValueHandling:=NullValueHandling.Ignore)>
        Private Property FullTextValue As Boolean?

        ''' <summary>隠し・システムの項目を含めるか（既定は含めない。02 §2.3）。</summary>
        Public Property IncludeHidden As Boolean

        ''' <summary>この版が知らない項目（そのまま書き戻す）。</summary>
        <JsonExtensionData>
        Public Property Unknown As IDictionary(Of String, JToken)

        ''' <summary>種類ごとの既定値でルートを作る（02 §2.2 の表）。path は <see cref="RootPath.Normalize"/> でそろえる。</summary>
        ''' <exception cref="ArgumentException">path が絶対パス（ドライブか UNC の共有）でない。</exception>
        Public Shared Function Create(path As String, kind As RootKind) As IndexRoot
            Dim normalized As String = RootPath.Normalize(path)
            If normalized Is Nothing Then Throw New ArgumentException("ルートにできるパスではありません: " & path, NameOf(path))
            Dim network As Boolean = kind = RootKind.Network
            Return New IndexRoot With {
                .Path = normalized,
                .Kind = kind,
                .Rescan = DefaultRescan(kind),
                .Watch = Not network,
                .FullText = Not network,
                .IncludeHidden = False}
        End Function

        ''' <summary>ルートの直下の項目を判定するときに、親として渡す扱い（最大階層。<see cref="RuleSet.Evaluate"/>）。</summary>
        Public Function TopPolicy() As ChildPolicy
            Return If(MaxDepth.HasValue, ChildPolicy.Limited(MaxDepth.Value), ChildPolicy.IncludeAll)
        End Function

        ''' <summary>使えない値を既定に戻す（パスは変えない。使えないパスのルートは、使うときに記録して飛ばす。<see cref="RootLayout"/>）。</summary>
        Public Sub Normalize()
            If MaxDepth.HasValue AndAlso MaxDepth.Value < 0 Then MaxDepth = Nothing
            If RescanIntervalHours < 1 Then RescanIntervalHours = DefaultIntervalHours
        End Sub

        Private Shared Function DefaultRescan(kind As RootKind) As RescanPolicy
            Return If(kind = RootKind.Network, RescanPolicy.Interval, RescanPolicy.OnStartup)
        End Function

        ''' <summary>名前（大文字小文字を区別しない）から列挙の値にする。知らない名前・空なら fallback。</summary>
        Private Shared Function ParseName(Of T As Structure)(name As String, fallback As T) As T
            If String.IsNullOrWhiteSpace(name) Then Return fallback
            For Each candidate As String In [Enum].GetNames(GetType(T))
                If String.Equals(candidate, name.Trim(), StringComparison.OrdinalIgnoreCase) Then Return DirectCast([Enum].Parse(GetType(T), candidate), T)
            Next
            Return fallback
        End Function

    End Class

End Namespace
