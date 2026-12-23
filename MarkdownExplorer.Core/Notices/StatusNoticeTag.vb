Namespace Notices

    ''' <summary>
    ''' ステータスバーの知らせの持ち主（どの機能が出した知らせか）。多くの機能が同じ 1 つの欄を使うので、「自分の知らせがまだ出ていれば消す・替える」を、
    ''' 出ている文字の比べではなく、持ち主で見分ける（文が同じでも別の機能の知らせは消さず、文を変えても見分けが壊れない。RF-09。M4-354）。
    ''' </summary>
    Public Enum StatusNoticeOwner
        ''' <summary>持ち主なし（ふつうの代入で出した知らせ。持ち主で見分ける対象にならない）。</summary>
        None = 0
        ''' <summary>場所を確かめています（アドレスバー・表示用のパスを開く・右クリック・ツリーの右クリック。どれも同じ持ち主で、確かめ終えた側が消す・替える）。</summary>
        LocationCheck
        ''' <summary>VS Code を探しています…（長引いたときだけ出す）。</summary>
        ToolSearch
        ''' <summary>ドラッグの間の「〜へ移動・コピー・リンクを作成」の添え書き。</summary>
        DropDescription
        ''' <summary>zip の別の処理が終わるのを待っています。</summary>
        ZipLockWait
        ''' <summary>ビューワの編集の「保存しています…」。</summary>
        Saving
        ''' <summary>ビューワの編集の「保存しました」。</summary>
        Saved
        ''' <summary>ビューワの本文検索の強調の知らせ（一致の番号・見つからない）。</summary>
        BodySearch
        ''' <summary>ビューワの独自スタイルを読めなかった知らせ。</summary>
        UserStyle
        ''' <summary>ビューワの自動リロードの知らせ（削除された・表示できなかったなど）。</summary>
        AutoReload
        ''' <summary>ビューワのファイルパネルの知らせ（選んだだけでは開かない・フォルダに Markdown がない・フォルダを読めない。次にパネルで選んだ・開いたときに消す。M4-363d）。</summary>
        FilePanel
    End Enum

    ''' <summary>
    ''' 今出している知らせの札（持ち主と、出した 1 回の印）。<see cref="Create"/> で作るたびに別の札になり、同じ持ち主でも、出した回ごとに見分けられる
    ''' （<see cref="IsSame"/>。同じ文を別々に出した回が、互いのものを消さないように）。
    ''' </summary>
    Public NotInheritable Class StatusNoticeTag

        ''' <summary>持ち主なしの札（ふつうの代入で出した知らせ）。</summary>
        Public Shared ReadOnly None As New StatusNoticeTag(StatusNoticeOwner.None)

        Private Sub New(owner As StatusNoticeOwner)
            Me.Owner = owner
        End Sub

        ''' <summary>持ち主。</summary>
        Public ReadOnly Property Owner As StatusNoticeOwner

        ''' <summary>owner の新しい札を作る（出すたびに作る）。<see cref="StatusNoticeOwner.None"/> なら、共有の <see cref="None"/> を返す。</summary>
        Public Shared Function Create(owner As StatusNoticeOwner) As StatusNoticeTag
            If owner = StatusNoticeOwner.None Then Return None
            Return New StatusNoticeTag(owner)
        End Function

        ''' <summary>持ち主が owner か（回は問わない）。持ち主なしを尋ねたときは、常に False。</summary>
        Public Function IsOwnedBy(owner As StatusNoticeOwner) As Boolean
            Return owner <> StatusNoticeOwner.None AndAlso Me.Owner = owner
        End Function

        ''' <summary>出した回が other と同じか（持ち主なしの札は、どれとも同じにならない）。</summary>
        Public Function IsSame(other As StatusNoticeTag) As Boolean
            Return other IsNot Nothing AndAlso Owner <> StatusNoticeOwner.None AndAlso ReferenceEquals(Me, other)
        End Function

    End Class

End Namespace
