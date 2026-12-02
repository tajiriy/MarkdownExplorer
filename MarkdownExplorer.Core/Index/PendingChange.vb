Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Rules

Namespace Index

    ''' <summary>変更監視のイベントをまとめた後の、索引への反映のしかた（04 §4.4、M1-51a）。</summary>
    Public Enum ChangeAction
        ''' <summary>
        ''' <see cref="PendingChange.Path"/> の項目を実物に合わせ直す（作成・変更・削除をまとめたもの）。反映する側が実在と属性を確かめ、
        ''' あれば足すか書き換え（新しいフォルダなら配下をスキャン）、なければ配下ごと消す（M1-52・M1-53）。
        ''' </summary>
        Refresh
        ''' <summary>
        ''' <see cref="PendingChange.OldPath"/> から <see cref="PendingChange.Path"/> への名前の変更・移動。索引の名前の差し替えで済ませる
        ''' （フォルダなら配下はそのまま。04 §4.4）。変更前の項目が索引になければ、両方を <see cref="Refresh"/> として扱う（M1-52）。
        ''' </summary>
        Rename
        ''' <summary>監視のエラー（バッファあふれ・切断など）。そのルートの再スキャンを予約する（M1-54）。</summary>
        WatchError
    End Enum

    ''' <summary>
    ''' 変更監視のイベントを 200ms ごとにまとめ、除外ルールで絞った、索引への反映 1 件（<see cref="ChangeBatcher"/>。04 §4.4、M1-51a）。
    ''' 1 回のまとまりの中では、名前の変更（起きた順）を先に、合わせ直し（<see cref="ChangeAction.Refresh"/>）を後に当てる。
    ''' 合わせ直しのパスは、後に起きた名前の変更の後のパスに付け替えてある。
    ''' </summary>
    Public NotInheritable Class PendingChange

        Friend Sub New(root As IndexRoot, source As IFileWatcher, action As ChangeAction, path As String, oldPath As String, parentPolicy As ChildPolicy, failure As Exception, rules As RuleSet)
            Me.Root = root
            Me.Source = source
            Me.Action = action
            Me.Path = path
            Me.OldPath = oldPath
            Me.ParentPolicy = parentPolicy
            Me.Failure = failure
            Me.Rules = rules
        End Sub

        ''' <summary>判定に使った除外ルール（反映する側が、同じルールで判定し直す）。</summary>
        Public ReadOnly Property Rules As RuleSet

        ''' <summary>項目を受け持つルート（設定の並びの中のもの）。</summary>
        Public ReadOnly Property Root As IndexRoot

        ''' <summary>知らせた監視。</summary>
        Public ReadOnly Property Source As IFileWatcher

        Public ReadOnly Property Action As ChangeAction

        ''' <summary>項目のフルパス（名前の変更では変更後。エラーではルートのパス）。</summary>
        Public ReadOnly Property Path As String

        ''' <summary>名前の変更の、変更前のフルパス。</summary>
        Public ReadOnly Property OldPath As String

        ''' <summary>
        ''' <see cref="Path"/> の親フォルダの子の扱い。反映する側は、項目の属性（隠し・システム）を確かめてから、これを親にして
        ''' <see cref="RuleSet.Evaluate"/> で判定し直す（まとめる段階では、項目の属性を見ずに、隠しでないとして判定している）。エラーでは使わない。
        ''' </summary>
        Public ReadOnly Property ParentPolicy As ChildPolicy

        ''' <summary>エラーの例外。</summary>
        Public ReadOnly Property Failure As Exception

        Public Overrides Function ToString() As String
            Select Case Action
                Case ChangeAction.Rename
                    Return "Rename " & OldPath & " -> " & Path
                Case ChangeAction.WatchError
                    Return "WatchError " & Path
                Case Else
                    Return "Refresh " & Path
            End Select
        End Function

    End Class

End Namespace
