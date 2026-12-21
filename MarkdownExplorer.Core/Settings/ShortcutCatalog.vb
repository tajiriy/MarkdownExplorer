Namespace Settings

    ''' <summary>キーボードショートカットの一覧の 1 行（キーと動作）。</summary>
    Public NotInheritable Class ShortcutEntry

        Public Sub New(keys As String, action As String)
            If String.IsNullOrWhiteSpace(keys) Then Throw New ArgumentException("キーが空です。", NameOf(keys))
            If String.IsNullOrWhiteSpace(action) Then Throw New ArgumentException("動作が空です。", NameOf(action))
            Me.Keys = keys
            Me.Action = action
        End Sub

        ''' <summary>キー（「Ctrl+F／Ctrl+E／F3」のように、同じ動作のキーは「／」で並べる）。</summary>
        Public ReadOnly Property Keys As String

        ''' <summary>動作。</summary>
        Public ReadOnly Property Action As String

    End Class

    ''' <summary>
    ''' 設定ウィンドウのショートカットのページに出す一覧（03 §5.1・§5.2。M3-42）。v1.0 ではキーを変えられないので、表示するだけ（02 §10）。
    ''' 動作の文は、03 の表の文を画面に収まるよう要約したもの。キーを足したり変えたりしたら、03 §5 とこの一覧の両方を直す。
    ''' </summary>
    Public NotInheritable Class ShortcutCatalog

        Private Sub New()
        End Sub

        ''' <summary>エクスプローラウィンドウ（03 §5.1）。</summary>
        Public Shared ReadOnly Explorer As IReadOnlyList(Of ShortcutEntry) = New List(Of ShortcutEntry) From {
            New ShortcutEntry("Ctrl+F／Ctrl+E／F3", "検索ボックスへ移動"),
            New ShortcutEntry("Ctrl+1〜Ctrl+5", "検索モード（すべて／フォルダ／ファイル／Markdown／本文）"),
            New ShortcutEntry("Ctrl+Shift+F", "検索範囲の切替（全体 → このフォルダ以下 → このフォルダ直下）"),
            New ShortcutEntry("Ctrl+Shift+L", "フルパス照合の切替（名前の検索。すべての語をフルパスに当てる）"),
            New ShortcutEntry("↑／↓（検索ボックス内）", "一覧の選択を移動（空の検索ボックスの ↓ で候補表示）"),
            New ShortcutEntry("Enter（検索ボックス内）", "選択中の項目を開く"),
            New ShortcutEntry("Tab（検索ボックス内）", "一覧へフォーカスを移す"),
            New ShortcutEntry("Esc", "検索クエリを消去してフォルダ表示へ戻る → もう一度で一覧へ"),
            New ShortcutEntry("Alt+D／Ctrl+L／F4", "アドレスバーを編集"),
            New ShortcutEntry("Alt+←／Backspace", "戻る（Backspace は一覧にフォーカスがあるとき）"),
            New ShortcutEntry("Alt+→", "進む"),
            New ShortcutEntry("Alt+↑", "上のフォルダへ（ドライブ・共有の直下では、ドライブの一覧へ）"),
            New ShortcutEntry("Enter", "開く"),
            New ShortcutEntry("Ctrl+Enter", "場所を開く（検索結果・候補）／新しいタブ（フォルダ）・新しいビューワ（Markdown）で開く（フォルダ表示・サイドバー）"),
            New ShortcutEntry("Shift+Enter", "標準エクスプローラで開く"),
            New ShortcutEntry("Alt+Enter", "プロパティ"),
            New ShortcutEntry("F2", "名前の変更"),
            New ShortcutEntry("Delete／Ctrl+D", "ごみ箱へ移動"),
            New ShortcutEntry("Shift+Delete", "完全に削除"),
            New ShortcutEntry("Ctrl+C／Ctrl+X／Ctrl+V", "コピー／切り取り／貼り付け"),
            New ShortcutEntry("Ctrl+A", "すべて選択"),
            New ShortcutEntry("Ctrl+Shift+C", "パスのコピー"),
            New ShortcutEntry("Ctrl+Shift+N", "新しいフォルダ"),
            New ShortcutEntry("Ctrl+Shift+P", "クイックアクセスにピン留め／外す"),
            New ShortcutEntry("Ctrl+Shift+E", "外部エディタで開く"),
            New ShortcutEntry("Ctrl+Shift+T", "ターミナルで開く"),
            New ShortcutEntry("Ctrl+H", "隠しファイルの表示切替"),
            New ShortcutEntry("Alt+P", "プレビューペインの表示切替"),
            New ShortcutEntry("Ctrl+B", "サイドバーの表示切替"),
            New ShortcutEntry("Ctrl++／Ctrl+-／Ctrl+0", "プレビューの拡大／縮小／100% に戻す（プレビューにフォーカスがあるとき）"),
            New ShortcutEntry("F5", "再読み込み（このフォルダの索引も補正）"),
            New ShortcutEntry("Ctrl+N", "新しいウィンドウ"),
            New ShortcutEntry("Ctrl+T", "新しいタブ"),
            New ShortcutEntry("Ctrl+W", "タブを閉じる（最後のタブならウィンドウを閉じる）"),
            New ShortcutEntry("Ctrl+Tab／Ctrl+PageDown", "次のタブ"),
            New ShortcutEntry("Ctrl+Shift+Tab／Ctrl+PageUp", "前のタブ"),
            New ShortcutEntry("F6／Shift+F6", "次／前のペイン（ペインを並べたとき）"),
            New ShortcutEntry("Ctrl+,", "設定"),
            New ShortcutEntry("アプリケーションキー", "右クリックメニュー（アプリのメニュー。何も選んでいなければ空いた所のメニュー）"),
            New ShortcutEntry("Shift+F10", "OS 標準の右クリックメニュー（選んでいる項目の）")}

        ''' <summary>ビューワウィンドウ（03 §5.2）。</summary>
        Public Shared ReadOnly Viewer As IReadOnlyList(Of ShortcutEntry) = New List(Of ShortcutEntry) From {
            New ShortcutEntry("Alt+←／Alt+→", "戻る／進む（リンク遷移の履歴）"),
            New ShortcutEntry("Ctrl+P", "Markdown クイックオープン"),
            New ShortcutEntry("Ctrl+F", "ページ内検索"),
            New ShortcutEntry("F3／Shift+F3", "次／前の一致（ページ内検索、本文検索から開いたとき）"),
            New ShortcutEntry("Ctrl+Shift+E", "外部エディタで開く（表示中の位置の行）"),
            New ShortcutEntry("Ctrl+Shift+O", "ファイルの場所をエクスプローラウィンドウで開く"),
            New ShortcutEntry("Ctrl+Shift+C", "ファイルパスのコピー"),
            New ShortcutEntry("Ctrl+Shift+S", "PDF に出力（編集モードの間は何もしない）"),
            New ShortcutEntry("Ctrl+E", "編集モードの切り替え（簡易編集）"),
            New ShortcutEntry("Ctrl+S", "保存（編集モード）"),
            New ShortcutEntry("Ctrl+Z／Ctrl+Y・Ctrl+Shift+Z", "元に戻す／やり直す（編集モードで、本文にフォーカスがあるとき）"),
            New ShortcutEntry("Shift+F10／アプリケーションキー", "編集モードの右クリックメニュー（本文にフォーカスがあるとき）"),
            New ShortcutEntry("Ctrl+K", "選んだ文字をリンクにする（編集モードで。リンクの文字の中なら、リンク先を直す・外す）"),
            New ShortcutEntry("Enter", "文字の編集を終える（編集モードで文字を直しているとき。改行しない）"),
            New ShortcutEntry("Shift+Enter", "表のセルの文字の中で改行する（編集モードで文字を直しているとき。<br>。行の中のコードとほかの所では Enter と同じ）"),
            New ShortcutEntry("Ctrl+Enter", "入力欄を確定する（ソースの編集・図の編集・足す入力欄。足す入力欄は、打った分をまとめて確定する）"),
            New ShortcutEntry("ダブルクリック（図）", "図を編集する（編集モードで。ソースと図を並べて直す）"),
            New ShortcutEntry("Enter・Shift+Enter", "足す入力欄で、文字があれば下に次の入力欄を出す。空なら、打った分をまとめて確定する（表の行は、すべてのセルが空なら確定する。表の行の Shift+Enter は、セルの中で改行する）"),
            New ShortcutEntry("↑↓・Backspace", "足す入力欄で、隣の入力欄へ移る（カーソルが最初・最後の行にあるとき。表の行は同じ列のセルへ）・文字のない入力欄を消して前の入力欄へ戻る（表の行は、すべてのセルが空のとき）"),
            New ShortcutEntry("Tab・Shift+Tab", "表の行を足す入力欄で、隣のセルへ移る（行の端では次・前の行へ）"),
            New ShortcutEntry("Ctrl+B", "ファイルパネルの表示切替"),
            New ShortcutEntry("Ctrl+Shift+B", "目次パネルの表示切替"),
            New ShortcutEntry("F11", "集中モード"),
            New ShortcutEntry("Ctrl++／Ctrl+-／Ctrl+0", "拡大／縮小／100% に戻す"),
            New ShortcutEntry("F5", "再読み込み"),
            New ShortcutEntry("Esc", "検索バー → 本文検索の強調 → 集中モードの順に閉じる。クイックオープンを閉じる。編集モードでは、文字の編集・入力欄（ソースの編集・図の編集・足す入力欄）を先に終える（足す入力欄は、Enter で次へ進んだ入力欄を確定し、打ちかけの入力欄を取り消す）"),
            New ShortcutEntry("Ctrl+W", "ウィンドウを閉じる"),
            New ShortcutEntry("Ctrl+,", "設定")}

    End Class

End Namespace
