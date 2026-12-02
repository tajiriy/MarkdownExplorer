Namespace Rules

    ''' <summary>フォルダの子の扱い（親から子へ受け渡す。M1-30）。</summary>
    Public Enum ChildMode
        ''' <summary>子を含める（ルールがなければ、そのまま下へ）。</summary>
        IncludeAll
        ''' <summary>子を含めない（例外と、例外のパスへ向かう経路だけが含め直せる）。</summary>
        ExcludeAll
        ''' <summary>あと N 階層まで含める（階層制限）。</summary>
        Limited
    End Enum

    ''' <summary>フォルダの子の扱い。<see cref="ChildMode.Limited"/> のときは、あと何階層まで含めるか（1 以上）を持つ。</summary>
    Public Structure ChildPolicy

        Private Sub New(mode As ChildMode, remaining As Integer)
            Me.Mode = mode
            Me.Remaining = remaining
        End Sub

        Public ReadOnly Property Mode As ChildMode
        Public ReadOnly Property Remaining As Integer

        Public Shared ReadOnly Property IncludeAll As ChildPolicy
            Get
                Return New ChildPolicy(ChildMode.IncludeAll, 0)
            End Get
        End Property

        Public Shared ReadOnly Property ExcludeAll As ChildPolicy
            Get
                Return New ChildPolicy(ChildMode.ExcludeAll, 0)
            End Get
        End Property

        ''' <summary>あと levels 階層まで含める。0 なら <see cref="ExcludeAll"/>。</summary>
        Public Shared Function Limited(levels As Integer) As ChildPolicy
            If levels < 0 Then Throw New ArgumentOutOfRangeException(NameOf(levels))
            Return If(levels = 0, ExcludeAll, New ChildPolicy(ChildMode.Limited, levels))
        End Function

        Public Overrides Function ToString() As String
            Return If(Mode = ChildMode.Limited, "Limited(" & Remaining.ToString(Globalization.CultureInfo.InvariantCulture) & ")", Mode.ToString())
        End Function

    End Structure

    ''' <summary>項目 1 つの判定の結果。</summary>
    Public Structure RuleDecision

        Public Sub New(included As Boolean, children As ChildPolicy)
            Me.New(included, children, children.Mode <> ChildMode.ExcludeAll)
        End Sub

        Private Sub New(included As Boolean, children As ChildPolicy, descend As Boolean)
            Me.Included = included
            Me.Children = children
            Me.Descend = descend
        End Sub

        ''' <summary>索引しない（配下も）。</summary>
        Public Shared ReadOnly Property Excluded As RuleDecision
            Get
                Return New RuleDecision(False, ChildPolicy.ExcludeAll)
            End Get
        End Property

        ''' <summary>
        ''' 例外のパスへ向かう経路上のフォルダ。除外・隠しであっても索引に入れ（木構造をつなぐため）、中を列挙する。子は子を含めない扱いで
        ''' 判定するので、経路と例外だけが含まれる（02 §2.3、04 §4.3、M1-32）。
        ''' </summary>
        Public Shared ReadOnly Property ExceptionPath As RuleDecision
            Get
                Return New RuleDecision(True, ChildPolicy.ExcludeAll, True)
            End Get
        End Property

        ''' <summary>この項目を索引するか。</summary>
        Public ReadOnly Property Included As Boolean

        ''' <summary>この項目（フォルダ）の子の扱い。</summary>
        Public ReadOnly Property Children As ChildPolicy

        ''' <summary>
        ''' この項目がフォルダなら、中を列挙するか。子を含めないフォルダでは False（降りない）。ただし、例外のパスへ向かう経路上のフォルダは
        ''' True（<see cref="ExceptionPath"/>）。ファイルでも True になることがある（フォルダかどうかは見ていない）。
        ''' 呼び出し側（スキャン M1-43、変更監視 M1-51a）は次の順で使う:
        ''' (1) <see cref="Included"/> が False なら索引に入れない。(2) フォルダで、再解析ポイントでなく（04 §4.3）、Descend が True のときだけ列挙する。
        ''' (3) 子は、この項目の <see cref="Children"/> を parent にして <see cref="RuleSet.Evaluate"/> で判定する（深い所のパスだけを判定するときも、
        ''' ルートから順に Evaluate をつなぐ）。
        ''' </summary>
        Public ReadOnly Property Descend As Boolean

    End Structure

    ''' <summary>
    ''' 除外ルールを判定できる形にしたもの（02 §2.3、04 §4.3、M1-30）。パスの辞書・名前の辞書・ワイルドカードの一覧にしておき、
    ''' スキャンが上から降りるときに、項目ごとに「親から受け取った子の扱い」と「その項目に当てはまるルール」から判定する。
    '''
    ''' - 項目ごとに判定するので、深い（具体的な）パスのルールが、浅いルールより優先する。
    ''' - 同じ項目に複数のルールが当てはまるときは、パス（環境変数入りを含む）で指定したルールが、名前・ワイルドカードのルールより優先する
    '''   （そのフォルダだけを指定したほうが具体的なため。例: 名前の「中身を除外: bin」より、「階層制限: D:\proj\bin」）。
    '''   同じ書き方の中では、例外 &gt; 完全除外 &gt; 中身を除外 &gt; 階層制限。
    ''' - 除外された範囲（完全除外・中身を除外の配下、階層制限を超えた所）の中で含め直せるのは、例外だけ（02 §2.3 の「上位で除外・制限されていても索引する」）。
    '''   例外の配下でも、さらに深い所のルールは効く。
    ''' - 名前・ワイルドカードのルールは、どの階層の、その名前のフォルダ・ファイルにも当てはまる（階層制限も、当てはまるフォルダごとに効く）。
    ''' - 隠し・システムの項目（ルートが隠しを含めないとき）は、その項目にパスか名前で指定したルールがなければ索引せず、配下にも降りない。
    '''   ルールがあれば、隠しでない項目と同じに判定する（02 §2.3。ワイルドカードのルールでは含め直さない。M1-31）。
    ''' - 例外のパスへ向かう経路上のフォルダは、完全除外・中身を除外・隠し・階層制限を超えた所であっても索引に入れ、経路だけを降りる
    '''   （経路から外れた項目は入れない。02 §2.3、04 §4.3。M1-32）。
    ''' </summary>
    Public NotInheritable Class RuleSet

        ''' <summary>例外のパスの祖先（経路上のフォルダ。正規化したパス）。</summary>
        Private ReadOnly _exceptionAncestors As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Private ReadOnly _byPath As New Dictionary(Of String, List(Of ExclusionRule))(StringComparer.OrdinalIgnoreCase)
        Private ReadOnly _byName As New Dictionary(Of String, List(Of ExclusionRule))(StringComparer.OrdinalIgnoreCase)
        Private ReadOnly _wildcards As New List(Of Tuple(Of WildcardPattern, ExclusionRule))()
        Private ReadOnly _warnings As New List(Of String)()

        Private Sub New()
        End Sub

        ''' <summary>
        ''' ルールを判定できる形にする。使えないルール（<see cref="ExclusionRule.IsValid"/> が False）と、環境変数を展開できない・
        ''' 展開しても絶対パスにならないルールは飛ばして、<see cref="Warnings"/> に残す（呼び出し側が記録する）。
        ''' expandEnvironment は環境変数の展開（テストで差し替える。既定は <see cref="Environment.ExpandEnvironmentVariables"/>）。
        ''' </summary>
        Public Shared Function Compile(rules As IEnumerable(Of ExclusionRule), Optional expandEnvironment As Func(Of String, String) = Nothing) As RuleSet
            If rules Is Nothing Then Throw New ArgumentNullException(NameOf(rules))
            Dim expand As Func(Of String, String) = If(expandEnvironment, New Func(Of String, String)(AddressOf Environment.ExpandEnvironmentVariables))
            Dim result As New RuleSet()
            For Each rule As ExclusionRule In rules
                If rule Is Nothing Then Continue For
                If Not rule.IsValid Then
                    result._warnings.Add(String.Format("使えないルールを飛ばした（種類 {0}、対象 {1}）", rule.Kind, rule.Target))
                    Continue For
                End If
                Dim target As String = rule.Target.Trim()
                Select Case rule.TargetKind
                    Case RuleTargetKind.Path, RuleTargetKind.EnvironmentPath
                        Dim resolved As String = ResolvePath(rule, expand)
                        If resolved Is Nothing Then
                            result._warnings.Add(String.Format("環境変数を展開できないルールを飛ばした（種類 {0}、対象 {1}、展開した結果 {2}）", rule.Kind, rule.Target, expand(target)))
                            Continue For
                        End If
                        result.AddPathRule(NormalizePath(resolved), rule)
                    Case RuleTargetKind.Name
                        AddTo(result._byName, target, rule)
                    Case RuleTargetKind.Wildcard
                        result._wildcards.Add(Tuple.Create(New WildcardPattern(target), rule))
                End Select
            Next
            Return result
        End Function

        ''' <summary>
        ''' パスで指定したルール（絶対パス・環境変数入りのパス）の対象を、使える絶対パスにする（環境変数は展開する）。
        ''' 展開できない・展開しても絶対パスにならないなら Nothing。ルールの判定（<see cref="Compile"/>）と、ルートの設定のハッシュ（M1-42）で同じ決まりにするため。
        ''' </summary>
        Friend Shared Function ResolvePath(rule As ExclusionRule, expand As Func(Of String, String)) As String
            Dim target As String = rule.Target.Trim()
            If rule.TargetKind = RuleTargetKind.Path Then Return target
            If rule.TargetKind <> RuleTargetKind.EnvironmentPath Then Return Nothing
            Dim expanded As String = expand(target)
            If expanded Is Nothing OrElse expanded.IndexOf("%"c) >= 0 OrElse ExclusionRule.ClassifyTarget(expanded) <> RuleTargetKind.Path Then Return Nothing
            Return expanded
        End Function

        ''' <summary>飛ばしたルールの説明（記録用）。</summary>
        Public ReadOnly Property Warnings As IReadOnlyList(Of String)
            Get
                Return _warnings
            End Get
        End Property

        ''' <summary>
        ''' 項目 1 つを判定する。parent は親フォルダの <see cref="RuleDecision.Children"/>（ルートそのものを判定するときは <see cref="ChildPolicy.IncludeAll"/>）。
        ''' fullPath は項目のパス（\\?\ なしの形）、name はその名前。hidden は、項目が隠し・システムの属性を持ち、ルートの設定が
        ''' 隠しを含めない（既定）なら True（隠しを含めるルートでは、常に False を渡す）。
        ''' ルートより上の祖先にあるルールは見ない（ルートの扱いは M1-34・M1-43 で決める）。
        ''' </summary>
        Public Function Evaluate(parent As ChildPolicy, fullPath As String, name As String, hidden As Boolean) As RuleDecision
            ' 例外の祖先は、パスのルールがあるときだけできる
            Dim key As String = If(fullPath Is Nothing OrElse _byPath.Count = 0, Nothing, NormalizePath(fullPath))
            Dim decision As RuleDecision = Decide(parent, key, name, hidden)
            ' 中に降りないフォルダ（除外された項目を含む）でも、例外のパスへ向かう経路上なら、索引に入れて経路だけを降りる
            If Not decision.Descend AndAlso key IsNot Nothing AndAlso _exceptionAncestors.Contains(key) Then Return RuleDecision.ExceptionPath
            Return decision
        End Function

        ''' <summary>経路を考えずに判定する。key は正規化したパス（パスのルールがなければ Nothing でよい）。</summary>
        Private Function Decide(parent As ChildPolicy, key As String, name As String, hidden As Boolean) As RuleDecision
            ' 親から受け継ぐ扱い
            Dim inherited As Boolean
            Dim defaultChildren As ChildPolicy
            Select Case parent.Mode
                Case ChildMode.IncludeAll
                    inherited = True
                    defaultChildren = ChildPolicy.IncludeAll
                Case ChildMode.Limited
                    inherited = True
                    defaultChildren = ChildPolicy.Limited(parent.Remaining - 1)
                Case Else
                    inherited = False
                    defaultChildren = ChildPolicy.ExcludeAll
            End Select

            Dim specific As Boolean
            Dim winner As ExclusionRule = WinningRule(key, name, specific)

            ' 除外された範囲の中で含め直せるのは、例外だけ
            If winner IsNot Nothing AndAlso winner.Kind = ExclusionKind.Exception Then Return New RuleDecision(True, ChildPolicy.IncludeAll)
            If Not inherited Then Return RuleDecision.Excluded
            ' 隠し・システムの項目は、パスか名前で指定したルールがなければ索引しない。あれば、隠しでない項目と同じに判定する
            ' （隠しであることで、隠しでない場合より広く含まれることはない）
            If hidden AndAlso Not specific Then Return RuleDecision.Excluded
            If winner Is Nothing Then Return New RuleDecision(True, defaultChildren)
            Select Case winner.Kind
                Case ExclusionKind.Exclude
                    Return RuleDecision.Excluded
                Case ExclusionKind.ExcludeContents
                    Return New RuleDecision(True, ChildPolicy.ExcludeAll)
                Case Else
                    ' 階層制限。深さがなければ無制限（上位の階層制限を上書きする）
                    Dim children As ChildPolicy = If(winner.Depth.HasValue, ChildPolicy.Limited(winner.Depth.Value), ChildPolicy.IncludeAll)
                    Return New RuleDecision(True, children)
            End Select
        End Function

        ''' <summary>
        ''' 項目に当てはまるルールのうち、優先するもの。パスで指定したルールが当てはまれば、その中から選ぶ。なければ名前・ワイルドカードの
        ''' ルールから選ぶ。どちらも 例外 &gt; 完全除外 &gt; 中身を除外 &gt; 階層制限 の順。当てはまるものがなければ Nothing。
        ''' specific は、パスか名前で指定したルールが当てはまったか（隠し・システムの項目の扱いで使う）。
        ''' </summary>
        Private Function WinningRule(key As String, name As String, ByRef specific As Boolean) As ExclusionRule
            specific = False
            Dim candidates As List(Of ExclusionRule) = Nothing
            If key IsNot Nothing AndAlso _byPath.Count > 0 AndAlso _byPath.TryGetValue(key, candidates) Then
                specific = True
                Return Better(Nothing, candidates)
            End If
            If name Is Nothing Then Return Nothing
            Dim winner As ExclusionRule = Nothing
            If _byName.Count > 0 AndAlso _byName.TryGetValue(name, candidates) Then
                specific = True
                winner = Better(winner, candidates)
            End If
            For Each wildcard As Tuple(Of WildcardPattern, ExclusionRule) In _wildcards
                If wildcard.Item1.IsMatch(name) Then winner = Better(winner, wildcard.Item2)
            Next
            Return winner
        End Function

        Private Shared Function Better(current As ExclusionRule, candidates As List(Of ExclusionRule)) As ExclusionRule
            For Each candidate As ExclusionRule In candidates
                current = Better(current, candidate)
            Next
            Return current
        End Function

        Private Shared Function Better(current As ExclusionRule, candidate As ExclusionRule) As ExclusionRule
            If current Is Nothing Then Return candidate
            Return If(Priority(candidate.Kind) > Priority(current.Kind), candidate, current)
        End Function

        Private Shared Function Priority(kind As ExclusionKind) As Integer
            Select Case kind
                Case ExclusionKind.Exception
                    Return 4
                Case ExclusionKind.Exclude
                    Return 3
                Case ExclusionKind.ExcludeContents
                    Return 2
                Case ExclusionKind.DepthLimit
                    Return 1
                Case Else
                    Return 0
            End Select
        End Function

        ''' <summary>
        ''' パスの比べ方をそろえる（\\?\ を外し、「/」を「\」に、末尾の区切りを除く。大文字小文字は辞書が区別しない）。
        ''' 変えるものがなければ同じ文字列を返す（スキャンで項目ごとに呼ぶため）。
        ''' </summary>
        Friend Shared Function NormalizePath(path As String) As String
            Dim normal As String = FileSystem.LongPath.ToNormal(path)
            If normal.IndexOf("/"c) >= 0 Then normal = normal.Replace("/"c, "\"c)
            If normal.EndsWith("\", StringComparison.Ordinal) Then normal = normal.TrimEnd("\"c)
            Return normal
        End Function

        ''' <summary>パスのルールを足す。例外なら、その祖先（C:\Windows\Fonts なら C:\Windows と C:）を経路として覚える。</summary>
        Private Sub AddPathRule(path As String, rule As ExclusionRule)
            AddTo(_byPath, path, rule)
            If rule.Kind <> ExclusionKind.Exception Then Return
            Dim ancestor As String = path
            Dim index As Integer = ancestor.LastIndexOf("\"c)
            ' ドライブは「C:」まで、UNC は「\\server\share」まで（\\server はフォルダではない）
            Dim minimum As Integer = 1
            If ancestor.StartsWith("\\", StringComparison.Ordinal) Then minimum = Math.Max(1, ancestor.IndexOf("\"c, 2))
            While index > minimum
                ancestor = ancestor.Substring(0, index)
                _exceptionAncestors.Add(ancestor)
                index = ancestor.LastIndexOf("\"c)
            End While
        End Sub

        Private Shared Sub AddTo(map As Dictionary(Of String, List(Of ExclusionRule)), key As String, rule As ExclusionRule)
            Dim list As List(Of ExclusionRule) = Nothing
            If Not map.TryGetValue(key, list) Then
                list = New List(Of ExclusionRule)()
                map(key) = list
            End If
            list.Add(rule)
        End Sub

    End Class

End Namespace
