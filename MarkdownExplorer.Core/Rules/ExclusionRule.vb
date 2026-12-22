Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Namespace Rules

    ''' <summary>除外ルールの種類（02 §2.3）。</summary>
    Public Enum ExclusionKind
        ''' <summary>知らない種類（設定ファイルの書き誤り・新しい版で足された種類）。使えないルールとして扱う。</summary>
        Unknown = -1
        ''' <summary>完全除外: 対象自体を索引しない（配下も）。</summary>
        Exclude = 0
        ''' <summary>中身を除外: フォルダ自体は索引する（検索で飛べる）が、配下は索引しない。</summary>
        ExcludeContents = 1
        ''' <summary>階層制限: 指定フォルダから N 階層下まで索引する（Nothing なら無制限で、上位の制限を上書きする）。</summary>
        DepthLimit = 2
        ''' <summary>例外: 上位で除外・制限されていても索引する（パスでだけ指定できる）。</summary>
        [Exception] = 3
    End Enum

    ''' <summary>除外ルールの対象の指定方法（02 §2.3）。書き方から決まる。</summary>
    Public Enum RuleTargetKind
        ''' <summary>正しくない書き方（空・パスとして使えない文字を含むなど）。</summary>
        Invalid
        ''' <summary>絶対パス（<c>C:\Windows</c>、<c>\\server\share\dir</c>）。そのパスだけに当てはまる。</summary>
        Path
        ''' <summary>環境変数入りのパス（<c>%LOCALAPPDATA%\Temp</c>）。展開して、そのパスだけに当てはまる。</summary>
        EnvironmentPath
        ''' <summary>名前（<c>node_modules</c>）。どの階層にあっても、その名前のフォルダ・ファイルに当てはまる。</summary>
        Name
        ''' <summary>ワイルドカード（<c>*.tmp</c>、<c>~$*</c>）。名前のパターンに当てはまる。</summary>
        Wildcard
    End Enum

    ''' <summary>
    ''' 除外ルール 1 つ（02 §2.3、M1-29）。対象は利用者が書いたとおりに持ち（設定に書き戻すため）、判定はコンパイルした形で行う（M1-30）。
    ''' 使えないルール（<see cref="IsValid"/> が False）も設定には残し、判定のときに記録して飛ばす（手で書いたルールを、保存で消さないため）。
    ''' </summary>
    Public NotInheritable Class ExclusionRule

        ''' <summary>
        ''' 種類（設定ファイルでは名前の文字列。<see cref="KindName"/>）。知らない文字列なら <see cref="ExclusionKind.Unknown"/>
        ''' （1 つのルールの書き誤りで、設定ファイル全体が読めなくならないように）。
        ''' </summary>
        <JsonIgnore>
        Public Property Kind As ExclusionKind
            Get
                Dim name As String = [Enum].GetNames(GetType(ExclusionKind)).FirstOrDefault(
                    Function(candidate) candidate <> NameOf(ExclusionKind.Unknown) AndAlso String.Equals(candidate, KindName, StringComparison.OrdinalIgnoreCase))
                Return If(name Is Nothing, ExclusionKind.Unknown, DirectCast([Enum].Parse(GetType(ExclusionKind), name), ExclusionKind))
            End Get
            Set(value As ExclusionKind)
                KindName = value.ToString()
            End Set
        End Property

        ''' <summary>設定ファイルに書く種類の名前。知らない名前も、そのまま書き戻す。</summary>
        <JsonProperty("Kind")>
        Private Property KindName As String

        ''' <summary>対象（利用者が書いたとおり）。指定方法は <see cref="TargetKind"/> で決まる。</summary>
        Public Property Target As String

        ''' <summary>
        ''' 階層制限の深さ（指定フォルダの直下を 1 とし、0 は指定フォルダ自体だけ）。Nothing なら無制限（上位の階層制限を上書きする）。
        ''' ほかの種類では使わない。
        ''' </summary>
        Public Property Depth As Integer?

        ''' <summary>この版が知らない項目（そのまま書き戻す）。</summary>
        <JsonExtensionData>
        Public Property Unknown As IDictionary(Of String, JToken)

        Public Sub New()
        End Sub

        Public Sub New(kind As ExclusionKind, target As String, Optional depth As Integer? = Nothing)
            Me.Kind = kind
            Me.Target = target
            Me.Depth = depth
        End Sub

        ''' <summary>対象の指定方法。</summary>
        <JsonIgnore>
        Public ReadOnly Property TargetKind As RuleTargetKind
            Get
                Return ClassifyTarget(Target)
            End Get
        End Property

        ''' <summary>
        ''' 使えるルールか。種類を知っていて、対象が正しい書き方で、例外はパス（絶対パス・環境変数入りのパス）で指定し（02 §2.3）、
        ''' 階層制限の深さは 0 以上。
        ''' </summary>
        <JsonIgnore>
        Public ReadOnly Property IsValid As Boolean
            Get
                If Kind = ExclusionKind.Unknown Then Return False
                Dim targetKind As RuleTargetKind = Me.TargetKind
                If targetKind = RuleTargetKind.Invalid Then Return False
                If Kind = ExclusionKind.Exception AndAlso targetKind <> RuleTargetKind.Path AndAlso targetKind <> RuleTargetKind.EnvironmentPath Then Return False
                If Kind = ExclusionKind.DepthLimit AndAlso Depth.HasValue AndAlso Depth.Value < 0 Then Return False
                Return True
            End Get
        End Property

        ''' <summary>
        ''' 対象の書き方から指定方法を決める。
        ''' 「%」で始まり、閉じた「%」の直後が終わりか区切りのものは環境変数入りのパス、半角英字のドライブ名か「\\」で始まるものは絶対パス
        ''' （パスの中のワイルドカードと、ドライブ名のほかの「:」は使えない）、区切り（\ /）を含まず * ? を含むものはワイルドカード、
        ''' それ以外の区切りを含まないものは名前。相対パス（区切りを含む名前）は使えない。
        ''' </summary>
        Public Shared Function ClassifyTarget(target As String) As RuleTargetKind
            If String.IsNullOrWhiteSpace(target) Then Return RuleTargetKind.Invalid
            Dim text As String = target.Trim()
            If text.IndexOfAny(IO.Path.GetInvalidPathChars()) >= 0 Then Return RuleTargetKind.Invalid
            Dim hasWildcard As Boolean = text.IndexOfAny({"*"c, "?"c}) >= 0
            If text.StartsWith("%", StringComparison.Ordinal) Then
                Dim close As Integer = text.IndexOf("%"c, 1)
                If close <= 1 OrElse hasWildcard OrElse text.IndexOf(":"c) >= 0 Then Return RuleTargetKind.Invalid
                Dim afterClose As Integer = close + 1
                If afterClose < text.Length AndAlso text(afterClose) <> "\"c AndAlso text(afterClose) <> "/"c Then Return RuleTargetKind.Invalid
                If HasBadSegment(text, afterClose, True) Then Return RuleTargetKind.Invalid
                Return RuleTargetKind.EnvironmentPath
            End If
            Dim isDrivePath As Boolean = text.Length >= 3 AndAlso IsAsciiLetter(text(0)) AndAlso text(1) = ":"c AndAlso (text(2) = "\"c OrElse text(2) = "/"c)
            Dim isUncPath As Boolean = text.StartsWith("\\", StringComparison.Ordinal) AndAlso text.Length > 2
            If isDrivePath OrElse isUncPath Then
                Dim firstColumn As Integer = If(isDrivePath, 2, 0)
                If hasWildcard OrElse text.IndexOf(":"c, firstColumn) >= 0 Then Return RuleTargetKind.Invalid
                ' 空の階層（D:\work\\tmp）と「.」「..」は、パスの比べ方では一致しない効かないルールになるので、ルートの検証と同じく受け付けない（B-IX-09）
                If HasBadSegment(text, If(isDrivePath, 3, 2), False) Then Return RuleTargetKind.Invalid
                Return RuleTargetKind.Path
            End If
            If text.IndexOfAny({"\"c, "/"c, ":"c}) >= 0 Then Return RuleTargetKind.Invalid
            Return If(hasWildcard, RuleTargetKind.Wildcard, RuleTargetKind.Name)
        End Function

        ''' <summary>text の start 以降の階層に、空のもの（末尾の区切りは除く）・「.」・「..」があるか（startsAtSeparator: start が区切りの位置）。</summary>
        Private Shared Function HasBadSegment(text As String, start As Integer, startsAtSeparator As Boolean) As Boolean
            If start >= text.Length Then Return False
            Dim segments As String() = text.Substring(start).Split({"\"c, "/"c})
            For i As Integer = 0 To segments.Length - 1
                Dim segment As String = segments(i)
                If segment.Length = 0 Then
                    If i = segments.Length - 1 Then Continue For
                    ' 環境変数入りのパスは、閉じた「%」の直後の区切りの手前が空になる（%VAR%\x）。それは階層ではない
                    If i = 0 AndAlso startsAtSeparator Then Continue For
                    Return True
                End If
                If segment = "." OrElse segment = ".." Then Return True
            Next
            Return False
        End Function

        Private Shared Function IsAsciiLetter(c As Char) As Boolean
            Return (c >= "A"c AndAlso c <= "Z"c) OrElse (c >= "a"c AndAlso c <= "z"c)
        End Function

    End Class

End Namespace
