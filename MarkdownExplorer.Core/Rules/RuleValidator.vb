Namespace Rules

    ''' <summary>
    ''' 独自ルールの入力の検証（02 §2.3、M1-101）。設定画面でルールを足す・変えるときに、その場で使う。名前・ワイルドカードで指定した例外、
    ''' 展開できない環境変数、書き方の正しくない対象、同じルールの 2 つ目を拒む（階層制限の深さは、画面で数か「無制限」を必ず選ぶので空にならない）。
    ''' </summary>
    Public NotInheritable Class RuleValidator

        Private Sub New()
        End Sub

        ''' <summary>
        ''' rule を足せるかを確かめる。足せなければ、わけ（画面に出す文）を返し、足せるなら Nothing。others は、ほかの独自ルール
        ''' （変えるときは、変える前のルールを除いて渡す）。expandEnvironment は環境変数の展開（テストで差し替える）。
        ''' </summary>
        Public Shared Function Validate(rule As ExclusionRule, others As IEnumerable(Of ExclusionRule), expandEnvironment As Func(Of String, String)) As String
            If rule Is Nothing Then Throw New ArgumentNullException(NameOf(rule))
            If expandEnvironment Is Nothing Then Throw New ArgumentNullException(NameOf(expandEnvironment))
            If rule.Kind = ExclusionKind.Unknown Then Return "種類を選んでください。"
            If String.IsNullOrWhiteSpace(rule.Target) Then Return "対象を入力してください。"
            Select Case rule.TargetKind
                Case RuleTargetKind.Invalid
                    Return "対象の書き方が正しくありません。絶対パス（D:\archive）、環境変数入りのパス（%LOCALAPPDATA%\Temp）、名前（node_modules）、" &
                           "ワイルドカード（*.tmp）のどれかで書いてください（相対パスと、パスの中のワイルドカードは使えません）。"
                Case RuleTargetKind.Name, RuleTargetKind.Wildcard
                    If rule.Kind = ExclusionKind.Exception Then
                        Return "例外は、パス（D:\archive\keep・%APPDATA%\Code\User）でだけ指定できます（名前・ワイルドカードの例外は、除外の意味がなくなるため）。"
                    End If
                Case RuleTargetKind.EnvironmentPath
                    If RuleSet.ResolvePath(rule, expandEnvironment) Is Nothing Then
                        Return "環境変数を展開できません（展開した結果: " & expandEnvironment(rule.Target.Trim()) & "）。"
                    End If
            End Select
            If rule.Kind = ExclusionKind.DepthLimit AndAlso rule.Depth.HasValue AndAlso rule.Depth.Value < 0 Then Return "深さは 0 以上にしてください。"
            If others IsNot Nothing AndAlso others.Any(Function(other) IsSame(other, rule)) Then Return "同じルールがすでにあります。"
            Return Nothing
        End Function

        ''' <summary>
        ''' 足せるルールでも、結果が大きいものの注意（足す前に一言確かめる。B-ST-09）。すべてに当たるワイルドカード（<c>*</c>・<c>*.*</c>）の完全除外と、索引のルートそのものの
        ''' 完全除外は、索引が空になる。注意がなければ Nothing。rootPaths は今の索引のルート（そろえた形）。
        ''' </summary>
        Public Shared Function Caution(rule As ExclusionRule, rootPaths As IEnumerable(Of String), expandEnvironment As Func(Of String, String)) As String
            If rule Is Nothing Then Throw New ArgumentNullException(NameOf(rule))
            If expandEnvironment Is Nothing Then Throw New ArgumentNullException(NameOf(expandEnvironment))
            If rule.Kind <> ExclusionKind.Exclude Then Return Nothing
            Dim target As String = If(rule.Target, "").Trim()
            If rule.TargetKind = RuleTargetKind.Wildcard AndAlso MatchesEverything(target) Then
                Return "「" & target & "」はすべての名前に当たります。完全に除外すると、何も索引されなくなります。"
            End If
            If rootPaths IsNot Nothing AndAlso (rule.TargetKind = RuleTargetKind.Path OrElse rule.TargetKind = RuleTargetKind.EnvironmentPath) Then
                Dim resolved As String = RuleSet.ResolvePath(rule, expandEnvironment)
                Dim key As String = If(resolved Is Nothing, Nothing, Index.RootPath.Normalize(resolved))
                ' ルートそのものと、ルートを含むフォルダ（ルートの親）の完全除外は、そのルートが何も索引されなくなる
                If key IsNot Nothing AndAlso rootPaths.Any(Function(root) Index.RootPath.IsSameOrInside(Index.RootPath.Normalize(root), key)) Then
                    Return "「" & target & "」は索引のルートそのもの、またはルートを含むフォルダです。完全に除外すると、そのルートは何も索引されなくなります。"
                End If
            End If
            Return Nothing
        End Function

        ''' <summary>ワイルドカードが、すべての名前に当たるか（<c>*</c>・<c>**</c>・<c>*.*</c>・<c>?*</c> のように、<c>*</c> と <c>?</c> だけ、または <c>*.*</c>）。</summary>
        Private Shared Function MatchesEverything(target As String) As Boolean
            If target = "*.*" Then Return True
            Return target.Length > 0 AndAlso target.Contains("*") AndAlso target.All(Function(c) c = "*"c OrElse c = "?"c)
        End Function

        ''' <summary>種類と対象が同じルールか（対象は前後の空白と大文字小文字を区別しない。区切りの「/」は「\」とみなし、末尾の区切りは見ない）。</summary>
        Public Shared Function IsSame(a As ExclusionRule, b As ExclusionRule) As Boolean
            If a Is Nothing OrElse b Is Nothing Then Return False
            Return a.Kind = b.Kind AndAlso String.Equals(Comparable(a.Target), Comparable(b.Target), StringComparison.OrdinalIgnoreCase)
        End Function

        Private Shared Function Comparable(target As String) As String
            If target Is Nothing Then Return String.Empty
            Dim text As String = target.Trim().Replace("/"c, "\"c)
            ' ドライブの直下（C:\）と UNC の先頭（\\）は、区切りを残す
            Do While text.Length > 3 AndAlso text.EndsWith("\", StringComparison.Ordinal)
                text = text.Substring(0, text.Length - 1)
            Loop
            Return text
        End Function

    End Class

End Namespace
