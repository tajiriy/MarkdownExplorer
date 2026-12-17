# 08. アプリでの確認の手引き

画面を変えたタスクで、Claude がアプリを起動して動きを確かめるときの、守ること・道具・効くやり方の記録。2026-12-12 に、それまで Claude のメモリ（ユーザーからは見えない場所）にあった知見をここへ移し、道具（`tools/appcheck/AppCheck.psm1`）にまとめた。新しく分かったことは、メモリではなくここに足す。

- 道具: [`tools/appcheck/AppCheck.psm1`](../tools/appcheck/AppCheck.psm1)（関数ごとの説明は、ファイルの中のコメント）
- 見本: [`tools/appcheck/Sample-Check.ps1`](../tools/appcheck/Sample-Check.ps1)（エクスプローラとビューワを開いて画像を撮る。道具が動くことの確かめにも使う）
- 確かめのスクリプト: [`tools/appcheck/Check-Explorer.ps1`](../tools/appcheck/Check-Explorer.ps1)（エクスプローラの主な動き〔一覧・移動・並べ替え・検索・タブ・アドレスバー・レイアウト・監視・ペイン〕と 07 §3 の #94〜#97 を、64 の確かめで走らせる。`-Only` で組〔`'@core'`・`'@p95'` など〕か ID〔`'NAV-*'`〕を選ぶ。ビルドの後に写した exe を `-ExePath` で渡す。全部で 4 分ほど。M4-199）。ExplorerForm を変えたら `-Only '@core'` を走らせ、要望の終わりに全部を走らせる
- Windows PowerShell 5.1 と PowerShell 7 のどちらでも動く（2026-12-12 に両方で見本を確かめた。2026-12-14 に、利用者のアプリの代わり〔見分けが Release と同じ古い Debug〕を起動したまま、両方で見本を確かめた。M4-198）

## 1. 守ること

どれも、実際に起きたことから決めた。道具が守れるものは、道具の中で確かめて止める。

| 守ること | 道具がすること | きっかけ |
|---|---|---|
| 利用者の保存データ（`%LOCALAPPDATA%\MarkdownExplorer`）を変えない | Debug ビルドを、一時フォルダの保存先（環境変数 `MDEXPLORER_DEBUG_DATA_DIR`）で起動する。Debug かどうかは exe の中身（`#If DEBUG` の中にだけある環境変数の名前と、Debug の GUID）で確かめ、Release は断る。窓が出たら、アプリが確認用の保存先の印（名前付きミューテックス。04 §10）を取ったかを確かめ、取っていなければ止める。終わったら、本物の保存先のファイルの一覧・大きさ・更新日時を比べる。変わっていても、利用者のアプリが起動していたときは、どちらが書いたか分からないので `RealDataUnchanged` を `$null`（比べられない）にする | M4 から利用者がアプリを使っている（07 §1 の 263。M4-00）。印の確かめは、利用者のアプリが起動中で比べが効かないときの代わり（M4-198） |
| 利用者のアプリ（Release）は起動したままでよい。同じ見分けの MarkdownExplorer が起動していれば確かめない | Debug ビルドは、単一インスタンスの見分け（アセンブリの GUID）が Release と違う（M4-197。`AssemblyInfo.vb` の `#If DEBUG`）。起動の前に、ほかの MarkdownExplorer の exe の見分けを読み、Debug か見分けられないもの（exe を読めない、GUID が見つからない）があれば断る。Release だけなら、そう知らせて並べて起動する | 同じ見分けのアプリが起動していると、引数がそちらに渡る。M4-197 の前は利用者のアプリが起動中だと確かめられず、29〜31 回目の要望の確かめが止まった（M4-171 の不具合が 32 回目まで main に残った） |
| 確認用のフォルダの外を消さない | `New-AppCheckWorkspace` は、名前が `mdx-check-` で始まり、まだないか空のフォルダだけを使い、印のファイル（`.appcheck-workspace`）を置く。`-RemoveWorkDir` は、一時フォルダの中にあって印のあるフォルダだけを消す | 2026-12-12 の code-reviewer の指摘（一時フォルダそのものを渡すと、全体を消せた） |
| Markdown 以外のファイルを開かない。確認用のフォルダの外のファイルを渡さない | 引数と `Assert-SafeToOpen` で、フォルダと `.md` 以外を断る。ファイルの引数は確認用のフォルダの中のものだけ（ビューワの編集モードで書き換えうる） | 2026-12-03、Enter で開いた readme.md が、ユーザーの VS Code で開いた（アプリのビューワができる前）。今も `.md` 以外はユーザーの既定のアプリで開く |
| 利用者のクリップボードを黙って上書きしない | `Start-AppCheck` が、起動の前に利用者のクリップボード（テキスト・HTML・RTF・ファイルの一覧と切り取りの印・画像と、中身がバイト列か文字列のほかの形式）を退避する。`Stop-AppCheck` は、確かめの間に変わっていて、最後に書いたのが確認用のアプリか確かめのスクリプトなら元に戻し、`ClipboardRestored` で返す（変わっていなければ `$null`、戻したら `$true`）。最後に書いたのがほかのプロセス（利用者がコピーしたかもしれない）か、分からない（持ち主がない。書いたプロセスがクリップボードを手放した）なら戻さず、`$false` にして知らせる（戻らなかったクリップボードは、確かめで入れた中身のまま残る）。戻せない形式（Office の表の描画など）があれば、`Test-UserClipboardRestorable` が `$false` を返すので、クリップボードを使う確かめ（Ctrl+C・Ctrl+X・パスのコピーなど）は Skip にする | 利用者のアプリが起動したままでも確かめられるようにした（M4-198）。利用者が PC の前にいれば、コピーした中身が確かめで消える |
| ほかのアプリの窓をクリックしない・キーを送らない・落とさない | クリックの位置の窓、キーを送るときの前面の窓、ハンドルで送るときの窓が、起動したアプリのものかを確かめる。ドラッグは、元・先・離す直前のカーソルの下を確かめ、外なら元へ戻して Esc で取り消す | — |
| ファイルのダイアログで、名前の欄を確かめずに OK を押さない | `Set-FileDialogPath` が、確認用のフォルダの中のパスだけを入れ、読み戻して一致したときだけ OK を押す。だめならキャンセルして止める | 2026-12-04、名前の欄が見つからないまま OK を押し、ユーザーの OneDrive のドキュメントに設定のファイルを書いた（すぐ消した） |
| フォルダの選択で、選んだパスを確かめずに索引を始めない | 同上（フォルダの選択も ID 1148 の欄） | 2026-12-03、初回セットアップの確かめで、ユーザーの OneDrive のドキュメントを索引した（読むだけ） |
| 一時フォルダの外のファイル・OneDrive の状態・レジストリを変えない | — | 07 §3 に積んで、ユーザーに頼む（06 §1.3） |
| 確認が失敗しても、アプリを残さない | `Invoke-AppCheck` が後始末をする（押したままの修飾キーを離し、窓を閉じ、だめなら起動したプロセスだけを止める。マウスのボタンは、本物のクリック・ドラッグの関数が自分で離す） | 失敗したまま残った Debug のアプリが、次のビルドを止めた |
| 確認のスクリプトの出力を `Select-Object -First` などで切らない | — | 途中で止まり、後始末（アプリの終了・一時フォルダの削除）が走らなかった |

## 2. 道具の使い方

```powershell
Import-Module .\tools\appcheck\AppCheck.psm1 -Force

# 一時フォルダ（data・files・shots）を作り、初回セットアップを済ませた settings.json を置く
$ws = New-AppCheckWorkspace -WithSampleFiles
# 設定を変えて起動したいとき（最上位の項目ごと。ハッシュテーブルどうしは中の項目を足す）
# Set-WorkspaceSetting -Workspace $ws -Name General -Value @{ UiFontSize = 10.0 }

$result = Invoke-AppCheck -Workspace $ws -Arguments @($ws.FilesDir) -Body {
    param($s)   # $s.MainWindow・$s.DataDir・$s.FilesDir・$s.ShotsDir・$s.LogsDir
    Save-WindowImage -Handle $s.MainWindow -Path (Join-Path $s.ShotsDir 'before.png')
    Set-AppForeground -Session $s
    Send-Keys -Session $s -Keys 'Ctrl+B'
    Save-WindowImage -Handle $s.MainWindow -Path (Join-Path $s.ShotsDir 'after.png')
}
$result.Stop.RealDataUnchanged   # False なら、ユーザーに報告する。$null は比べられなかった（利用者のアプリが起動中。確認用の保存先を使ったことは印で確かめてある）
```

- 画像は Claude が Read で開いて見る。`Save-WindowImage` は窓が隠れていても撮れる。
- 確かめ終えた一時フォルダは `-RemoveWorkDir` で消す（ログや `app.db` を後で読むなら残す）。
- 自動更新を確かめるときは `-UpdateUrl http://127.0.0.1:<port>/...`（偽のサーバー）、再起動まで確かめるときは `-CopyBuild`（Debug の出力を一時フォルダに写してから起動する。更新がビルドの出力を置き換えないように。04 §13）。
- 外部エディタ・VS Code の代わりは `New-FakeEditor`（渡された引数をログに書くだけの exe）。
- 確かめの間に、起動中のアプリの exe を置き換えない（道具は、ほかの MarkdownExplorer の見分けを、ディスクにある exe の中身で読む）。確かめとビルドを並べて進めるときは `-CopyBuild`（起動のたびに `bin\Debug` を確認用のフォルダの中に写す。`-RemoveWorkDir` で消える）で起動する（`bin\Debug` から起動していると、ビルドは exe のロックで失敗する。M4-198 のレビュー）。ビルドの途中に写すと新旧の DLL が混ざるので、写すのはビルドが終わってから。1 つのビルドで多くの確かめを走らせるとき（確かめのスクリプトなど）は、ビルドの後に 1 度だけ一時フォルダへ写した exe を `-ExePath` で渡してよい（写した先は、終えたら自分で消す）。
- 前の版と見た目・時間を比べるとき（同梱の JS を替えたときなど）は、`bin\Debug` をスクラッチパッドなどに写し、替えたファイルだけを main の中身に戻して（`git show main:<パス> > <写した先>`。Bash で書けばバイトがそのまま残る）、その exe を `-ExePath` で渡す（見分けは Debug のままなので、道具が受け付ける）。同じ確かめのスクリプトを、新しい版（`-CopyBuild`）と前の版（`-ExePath`）で走らせて比べる（M4-244 で、Mermaid 11.17.2 と 12.4.1 の図の時間と PDF を比べた）。

## 3. 操作の送り方

| 操作 | 効くやり方（関数） | 効かない・危ないやり方 |
|---|---|---|
| 座標 | 道具は読み込むときに、PowerShell のプロセスを PerMonitorV2 にする（アプリと同じ）。座標はすべて実際の画素 | DPI に対応していないプロセスから測ると、拡大率の分だけ座標がずれ、画像も右下が切れる（2026-12-12 に分かった） |
| ボタン | `Invoke-ButtonClick`（BM_CLICK。モーダルのダイアログの中でも効く。CheckBox・RadioButton も切り替わる） | ハンドラで窓を開くボタンの UIA の Invoke は、ハンドラの例外が NullReferenceException に化ける。そのときは `Send-RealClick` |
| テキストボックス | `Set-ControlText`（WM_SETTEXT。TextChanged が起きる。読み戻して確かめる）。Leave は、ほかのフォーカスを持てる部品を `Send-PostedClick` で押して起こす | — |
| CheckBox・RadioButton の状態 | `Get-MsaaInfo`（Checked） | BM_GETCHECK はいつも 0 を返す |
| タブのページ | `Select-UiaTab` | TCM_GETITEMRECT などをほかのプロセスへ送ると、アプリが何も残さずに落ちる（WM_USER 以上のメッセージはポインタが渡らない。2026-12-08） |
| ツールバーのボタン・メニューの項目・ToolStrip の一覧 | `Send-PostedClickAtScreen`（画像の座標から、いちばん深い子の窓へクリックを送る）。ToolStripDropDown の一覧は、題が空で、クラスが `WindowsForms10.Window.20808...` のトップレベルの窓になる | モーダルのダイアログを開くメニューの項目に UIA の Invoke を使うと、ダイアログが閉じるまで止まり、時間切れになる |
| 前面でない窓のツールバーのボタン・ドロップダウンの項目 | ツールバー（ToolStrip）の窓を `Find-ChildWindow` で探し、`Send-PostedClick`（クライアント座標。位置は画像で測る）。一覧（ToolStripDropDown）が出ないことがあるので、出なければもう一度押す。一覧の項目は `Find-UiaElement -Root <一覧の窓> -Name` で位置を取り、一覧の窓へ `Send-PostedClick`（画面の座標から一覧の窓の左上を引く）（M4-140） | `Send-PostedClickAtScreen` は、その位置に利用者の窓が重なっていると止まる |
| 前面でない窓のツールバーの、ドロップダウンでないボタン（[PDF] など） | UIA の Invoke を `Start-ThreadJob` の中で呼ぶ（ジョブの中で `Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes` し、窓のハンドルから名前で探す。モーダルのダイアログを開くボタンでも、スクリプトは止まらない）。PDF の窓の題は「PDF に出力 - <ファイル名>」（M4-143）。ビューワの [PDF] の UIA の名前は「PDF に出力」（AccessibleName。表示の文字の「PDF」では見つからない）。PDF の窓の [保存(&S)...]・[閉じる] は普通のボタンなので `Find-ChildWindow -Text` を `Invoke-ButtonClick`（保存のダイアログが出ても止まらない）、その後に `Set-FileDialogPath`。保存すると PDF の窓は閉じる（M4-244） | `Send-PostedClick` では押せない（何度送っても窓が出なかった。WinForms の ToolStrip は、アクティブでない窓の最初のクリックをボタンに渡さない） |
| 前面の窓のツールバーのドロップダウン（ToolStripDropDownButton。ペインの並べ方など） | UIA の `ExpandCollapsePattern.Expand()` で一覧を出し、項目を `Find-UiaElement -Root <一覧の窓> -Name` で探して `InvokePattern.Invoke()`（M4-185） | `Send-PostedClickAtScreen` では一覧が出なかった（2026-12-13） |
| 一覧の右クリックのメニュー（アプリのメニュー・OS 標準のメニュー。Win32 のポップアップのメニュー） | 一覧の行を `Send-PostedClick` で選び、`Send-Keys` で `Apps`（アプリのメニュー）か `Shift+Apps`（OS 標準のメニュー）。タブの帯のメニューは、タブの位置へ `Send-PostedClick -Button Right`。メニューはクラス `#32768` のトップレベルの窓（`Get-AppWindow -Class '#32768'`）。`Get-PopupMenuItems` で項目の文字（タブの後ろはショートカットキー）・淡いか・印・画面の位置を読む（MN_GETHMENU で HMENU を取る。HMENU はほかのプロセスからも読める。M4-218）。項目は `Send-RealClick` で押す。サブメニューは、新しく出た `#32768` の窓で同じことをする。閉じるのは Esc（M4-185）。本物の入力なしでは、キーの経路は一覧へ WM_CONTEXTMENU（lParam -1）、マウスの経路は WM_RBUTTONDOWN・UP の後に画面の座標で WM_CONTEXTMENU を送って出し、項目はメニューの窓へ MN_SELECTITEM の後に Enter で選ぶ。サイドバーのメニュー（ContextMenuStrip）は `Invoke-MsaaChild` で押す（M4-199a）。OS 標準のメニューを出している間は、シェルがそのフォルダを開いていて、ほかのアプリからそのフォルダの名前を変えられない（Windows が断る。M4-219） | UIA の `Find-UiaElement -ControlType MenuItem -All` は何も返さない |
| PropertyGrid の値 | 値の列（`PropertyGridView` の窓の右側）を `Send-PostedClick` すると入力欄（子の EDIT）が出る。`Set-ControlText` で入れ、入力欄へ WM_KEYDOWN・WM_KEYUP（VK_RETURN）を `PostMessageW` で送ると確定する。行の高さは画像で測る（表示スケール 150% で 26px）。値の列のクリックで入力欄が出ないことがあるので、出なければもう一度押す。スタイルエディタの部位と行の番号は、`Add-Type -Path .\MarkdownExplorer\bin\Debug\MarkdownExplorer.Core.dll` で `[MarkdownExplorer.Core.Documents.StyleEditorCatalog]::Parts` の項目の Id から数える（M4-140・M4-143） | 受け付けない値で確定すると「プロパティ値が無効です」のモーダルのダイアログが出て、同じ UI スレッドのほかの窓（ビューワのツールバーなど）も押せなくなる |
| 設定ウィンドウのページ（左の一覧） | 一覧は OwnerDrawFixed の ListBox（クラス `*LISTBOX*`。ほかの ListBox とは、LB_GETCOUNT が 9 なことで見分ける）。設定ウィンドウは索引のページ（行 1）で開く（M4-199a）。行の高さを LB_GETITEMHEIGHT（0x01A1。ポインタを渡さない）を `SendMessageW` で読み、行 n（0 から。全般・索引・検索・クイックアクセス・プレビュー・ビューワ…の順）の真ん中を `Send-PostedClick`（前面でなくても選べる。表示スケール 150% で高さ 38px）。設定ウィンドウは、エクスプローラの「設定」（⚙）のボタンを `Find-UiaElement -Name '設定'` で探し、そのツールバーの窓へ `Send-PostedClick` で開く（M4-142） | 項目は UIA に出ない（ListItem で探しても見つからない） |
| 一覧（ListView） | 行は `Send-PostedClick`（前面でなくても選べる）。行の名前・選択・画面の位置は `Get-MsaaChildren`（仮想モードでも、OS の一覧の代理が返す。位置から行のクリックの座標を出せる。M4-199）。選んでいる行の番号は `Get-ListViewInfo`。中ボタン（フォルダを新しいタブで開く）は `Send-PostedClick -Button Middle`。選んでいる項目の名前のクリックで名前の変更を始める確かめは、外からの変更の自動の読み直しで取り消されることがあるので、変更の後は読み直しを待ってから押す | 一覧は仮想モードなので UIA に項目が出ない。LVM_GETITEMTEXT・LVM_GETITEMRECT はポインタを渡すので使わない（落ちる） |
| サイドバー・ファイルパネルのツリー | ▸ とアイコンには `Send-PostedClick` が効く。行の文字は `Get-TreeRowPoint` + `Send-RealClick`（本物のクリック）か、ツリーにフォーカスを置いて Home・↓ のキー。選択が動いたかは `Get-TreeViewInfo` の Caret を前後で比べる | 行の文字へのメッセージのクリックでは NodeMouseClick が起きない（comctl32 のドラッグの判定。WinForms は本物のカーソルの位置で項目を探す）。メッセージのクリックは選ぶだけなので、移るときは、選んでからツリーへ Enter を `Send-PostedKey` で送る（本物のカーソルはツリーの外へ逃がしておく）。行は UIA に出ない。MSAA の子（`Get-MsaaChildren`。子の ID は HTREEITEM）は、項目が多いと 2〜6 秒かかる。速く読むときは、アプリのプロセスにメモリを取って（VirtualAllocEx）TVM_GETNEXTITEM・TVM_GETITEMW・TVM_GETITEMRECT を送り、ReadProcessMemory で読む（約 150 ms。スクロールは TVM_ENSUREVISIBLE。M4-199a） |
| キー | `Set-AppForeground` → 部品の空いた所を `Send-PostedClick` → `Get-FocusedHandle` で確かめる → `Send-Keys`（本物のキー）。Ctrl などのない 1 つのキー（一覧の F2・F5・F6・Enter・↑↓、名前の欄・検索ボックスの Esc）は `Send-PostedKey`（部品へ WM_KEYDOWN・WM_KEYUP。前面でなくても効き、フォームの ProcessCmdKey も通る。M4-136・M4-218） | UIA の SetFocus は WinForms では「フォーカスを受け取れない」で失敗する。メッセージで送る WM_KEYDOWN では Ctrl などが効かない |
| ToolStrip・ステータスバー・タブの帯・パンくず・補完の一覧の項目 | `Get-MsaaChildren`（名前・状態〔淡い・押した・選んだ〕・画面の位置）と `Invoke-MsaaChild`（既定の動作。ボタンは押す、ドロップダウンは開く、タブは選ぶ。前面でなくても効く）。部品の窓は、MSAA の名前（`Get-MsaaInfo`）で見分ける。隠している部品（補完の一覧など）は、出るまで窓がない（M4-199） | モーダルのダイアログを開く項目に `Invoke-MsaaChild` を使うと、閉じるまで返らない |
| プレビュー・ビューワの本文（WebView2） | `Find-ChildWindow -Class 'Chrome_WidgetWin_1'` の窓に、クリック（余白。右端から 30px ほど）とキーを送る。本物のクリックは `Send-RealClick` でよい（WebView2 の窓は msedgewebview2 のプロセスのものだが、いちばん上の祖先〔GA_ROOT〕がアプリの窓なら押す。M4-218） | `Chrome_RenderWidgetHostHWND` に送ったキー（F5 など）はアプリに届かない |
| ビューワ・プレビューの拡大・縮小 | 前面に出してから `Send-Keys` の `Ctrl+Plus`・`Ctrl+Minus`（OemPlus・OemMinus）。倍率はステータスバーの「倍率 n%」（画像で読む）。倍率は窓ごとで、ファイルパネルで別の文書へ移っても保つ。図のラベルは描いたときの倍率で測るので、拡大した状態で図を描かせるときは、拡大してから別の文書へ移る（ファイルパネルの行を `Get-TreeRowPoint` + `Send-RealClick`。M4-244） | F5 は前に描いた同じ図を使い回すので、拡大した後の F5 では図を描き直さない |
| 文字の入力 | `Send-PostedChars`（WM_CHAR。IME を通さない） | IME の変換中の Enter・Esc は確かめられない（07 §3 に積む） |
| ビューワの編集モード（本文の文字・右クリックのメニュー・ダイアログ） | 本文の位置は UIA で取る（`Find-UiaElement -Root <ビューワの窓> -Name <文字>`。段落の文字は名前がその文字の `Text`、リンクは `Hyperlink`、表のセルは見出しも `DataItem`〔セルの中の文字は別の要素に出ないので、セルの左端の少し内側（見出しは中央）を `Send-RealClick` してから End で文字の終わりへ〕）。文字の終わりは、`Text` の右端の 2px 内側を押す。選ぶのは Ctrl+Shift+← などの本物のキー。打つのは `Send-WebViewChars`（`Chrome_RenderWidgetHostHWND` へ WM_CHAR。いちばん上の祖先がアプリの窓のときだけ送る）。右クリックのメニュー（ContextMenuStrip）は、題が空でクラスが `WindowsForms10.Window.20808*` のトップレベルの窓（サブメニューは新しく出た窓）。項目の位置は `Find-UiaElement -Root <メニューの窓> -ControlType MenuItem -All` の名前（`リンクを外す(X)` のように `&` が `(X)` になる）で取り、`Send-RealClick` で押す（隠れた項目も返すので、出ている項目は画像で見る）。ダイアログは `Wait-AppWindow -Title`、入力欄は `Find-ChildWindow -Class '*EDIT*'` に `Set-ControlText`、OK は `Find-ChildWindow -Text 'OK'` を `Invoke-ButtonClick`。結果は Ctrl+S で保存してファイルを読む（未保存を残さない。§4）。M4-232。右クリックのメニューは、ホストが後に回して、そのときのカーソルの位置に出すので、本物の右クリック（`SetCursorPos` の後に `mouse_event` の右ボタンの押す・離す）の後は、メニューの窓が出るまで（700 ms ほど）カーソルを戻さない。押す位置は本文（`Chrome_WidgetWin_1` の窓）の中かを確かめる（ホイールの後はスクロールが続き、UIA で取った位置がずれる。題のバーを右クリックするとシステムのメニュー〔`#32768`〕が出て、次のクリックを吸う。ホイールの後は 1.2 秒ほど待ってから位置を取り直す）。メニューを出している間のキー（↑↓・→ のサブメニュー・Esc・下線の英字・Enter）は `Send-Keys` の本物のキーで効く（ページとホストがメニューの窓へ回す）。キーで出したメニュー（Shift+F10）では ↓ が淡い項目も選ぶので、項目を数えるときは淡い項目も含める。→ はサブメニューのない項目ではメニューを閉じる。Shift だけを押す確かめは `keybd_event`（`Send-Keys` は修飾キーだけを送れない）。メニューの窓へ WM_KEYDOWN・WM_KEYUP を `PostMessageW` で送っても、同じように選べる（M4-240） | `Send-PostedChars` は、msedgewebview2 のプロセスの窓に送らない（断る）。`Send-RealClick` で右クリックすると、押した直後にカーソルを戻すので、メニューが戻した位置（利用者のカーソルの所）に出て、後のクリックがメニューに当たる |
| ドラッグ・アンド・ドロップ、分割線 | 先に `Test-RealInputReady`（前面に出し、元・先の位置がアプリの窓かを確かめる。使えなければわけを返すので、その確かめは Skip にする）。`Send-RealDrag`（本物のマウスで小さく刻んで動かす）。押している間の見た目は、`-OnHover` の中で `Save-ScreenImage`。`-Cancel` で Esc（DragLeave が起きる） | — |
| 外からのドロップ（ファイル・実体のないもの・画像） | ドラッグの元には、技術検証 T12 の見本（`spikes/T12-VirtualDrop` の `source`。ファイル・`FileGroupDescriptorW` + `FileContents`〔HGLOBAL・IStream・IStorage〕・PNG・ビットマップを渡す窓）を確認の中で起動し、その窓からアプリの一覧・ツリー・パンくずへ `Send-RealDrag` で落とす。見本の窓も起動したプロセスなので、確かめの終わりに止める。実体のあるファイルは、見本の `source --files <フォルダ>` の「Files」が、標準エクスプローラと同じ形（`SHDoDragDrop`。ドラッグの絵つき）で渡す（ほかの見本は絵を渡さない）。アプリから外へのドラッグは、見本の落とす先 `target <フォルダ> --only <確認用のフォルダ> [--delay <ミリ秒>]` で受ける（`--only` がなければ何も動かさない）。見本の窓は最前面（HWND_TOPMOST）に置き、押す前にその位置の窓が見本のものかを確かめる（アプリを前に出すと見本が隠れ、アプリをドラッグしてしまう）。見本のコンソールの出力は、確かめの出力に混ざる。%TEMP% の下は、ほかのプロセスが絶えずフォルダを作り消しするので、ツリーの行が数秒ごとにずれる。ドラッグは着いてから項目の今の位置へ寄せ直す（M4-199a。`spikes/T12-VirtualDrop/RESULTS.md`） | 利用者の標準エクスプローラ・Outlook・ブラウザの窓をドラッグの元にしない（ほかのアプリの窓を操作しない。§1）。それらとの比べは 07 §3 に積む |
| ファイルのダイアログ・フォルダの選択 | `Set-FileDialogPath`（開く・フォルダの選択は ID 1148 の ComboBoxEx32 の中の Edit、保存〔IFileSaveDialog〕は DirectUIHWND の中の ComboBox の中の ID 1001 の Edit。あるフォルダのパスを入れると、保存せずにその中へ移る。名前の欄が見つからなければ、ダイアログをキャンセルして止める）。設定のエクスポート（保存）とインポート（開く）で動かした（M4-199a・M4-221） | 名前の欄は ダイアログの直下の子ではない（GetDlgItem では取れない）。UIA にも出ないことがある |
| メッセージボックス・シェルの確かめ | `Close-MessageBox`（BM_CLICK のあと、閉じたことを確かめる）。シェルの「ファイルの削除」は はい=6・いいえ=2 | WM_COMMAND で推測の ID（7）を送ると、閉じても消えてしまった（2026-12-04）。OK だけのメッセージボックスで、ボタン 1 の BM_CLICK が効かないことがあった（道具は、ボタン 1 がなければボタン 2 を押し、押しても閉じなければ止める） |
| ドライブの並べ直し | `Send-DriveChange`（メインの窓に WM_DEVICECHANGE〔0x219、wParam 0x8000〕を送る。機器を挿さずに確かめる） | — |
| ウィンドウを閉じる | メインの窓へ WM_CLOSE（0x10）を `PostMessageW` で送り、`$s.Process.WaitForExit(ミリ秒)` で終わるまでの時間を測る（前面でなくても効く） | — |
| OS のプレビューハンドラ（Office） | 利用者の Office のアプリ（`EXCEL`・`WINWORD`・`POWERPNT`）が動いていれば確かめない。確かめで起動した Office は、`Get-CimInstance Win32_Process` のコマンドラインの `-Embedding` と、確かめを始めた後の作成時刻で見分け、それだけを止める（Word は表示を終えても残る）。応答しないハンドラは、そのプロセスを `NtSuspendProcess`（ntdll）で止めて作り、finally で `NtResumeProcess`。表示の後のフォーカスは `Get-FocusedHandle`（入力のつながりで、ハンドラのウィンドウ〔Excel は `XLMAIN`〕も返る）。表示の後も残す（M4-149）ので、確かめの途中で `Invoke-AppCheck` が失敗しても止められるよう、Office を止める処理は `try`〜`finally` に置く（アプリを閉じると、残した Excel・PowerPoint は 5 秒ほどで終わる。Word は残る）。使い回したときの中身を確かめる見本は、中身の違うファイルにする（`%TEMP%\mdexplorer-t6` の `sample2.*` は `sample.*` と同じ中身。`sample3.*` は違う）。速さはログの「プレビューハンドラで表示した（…）」の内訳で見る（使い回すと「使い回し・作成 0 ms」） | 利用者が起動した Office（`-Embedding` が付かない）を止めない。ハンドラのウィンドウ（別のプロセス）へクリック・キーを送らない |
| 2 つ目の起動（スタートメニュー・関連付けからの起動） | `Invoke-SecondLaunch -Session $s`（`-Arguments` を付けなければ引数なし。同じ exe を同じ保存先で起動し、引数を渡して終わるのを待つ）。どのウィンドウを選んだかは、前面に出せないときにも分かるように、先にウィンドウを最小化して（WM_SYSCOMMAND 0x112、wParam 0xF020 を `PostMessageW`）から送り、`IsIconic` で戻ったものを見る。エクスプローラの窓は、題に `.md - ` がなく、一覧（`*SysListView32*`）を持つもので見分ける（設定の窓も一覧を持つので、題の `設定*` を除く）。終了時の保存の途中に送るときは、`$env:MDEXPLORER_DEBUG_SAVE_DELAY`（ミリ秒）を入れてから `Invoke-AppCheck` を呼ぶ（起動するアプリに移る）。この PC では、確認のスクリプトからの 2 つ目の起動でも、開いた・戻したウィンドウが前面に出た（M4-151） | 2 つ目の起動で開く窓が出る前に Body を終えると、`Stop-AppCheck` はその時に見えている窓だけを閉じるので、後から出た窓が残り、15 秒後にアプリを止めることになる（窓が出るのを待ってから終える） |
| 設定ウィンドウの数値の欄（NumericUpDown） | `Find-ChildWindow -Parent <設定の窓>` の子の窓を `Get-MsaaInfo` の Name（AccessibleName）で探し、その子の EDIT（`Find-ChildWindow -Class '*EDIT*'`）へ WM_KEYDOWN・WM_KEYUP（VK_DOWN 0x28・VK_UP 0x26）を `PostMessageW` で送ると、1 ずつ変わる（前面でなくても効く）。値は `Get-ControlText`、選べるかは `Get-MsaaInfo` の State の 1（STATE_SYSTEM_UNAVAILABLE）。ページの下の方を撮るときは、欄の祖先の窓へ WM_VSCROLL（0x115、wParam 7 = SB_BOTTOM）を送ってから `Save-WindowImage`（M4-149） | UIA の `Find-UiaElement -Name <AccessibleName>` では見つからなかった |
| 設定ウィンドウの入力欄・ボタン（索引のページのルートの追加など） | ボタンは `Find-ChildWindow -Parent <設定の窓> -Text '追加' -VisibleOnly`（OK・キャンセルも文字で探す）を `Invoke-ButtonClick`。入力欄は、見えている `'*EDIT*'` を `Sort-Object Top` で並べたいちばん上（索引のページの「パスを入力して追加」）に `Set-ControlText`。設定ウィンドウは `Send-Keys` の `Ctrl+Comma` でも開く（M4-193） | UIA の `Find-UiaElement -AutomationId 'AddPathTextBox'`（コントロールの名前）では見つからなかった |
| 使った記録を作る（候補表示・よく使う・最近使った） | 一覧の行で Enter してから 3.8 秒ほど待ってから戻る（一覧からの移動は、3 秒表示し続けたら数える。`UsagePolicy.DwellTime`）。候補表示は、空の検索ボックスで ↓、Tab で一覧へ（M4-193） | すぐに Alt+↑ で戻ると、記録に残らず候補に出ない |
| 設定を壊した起動・設定のない起動（索引の更新を止めている間の確かめ） | 一度ふつうに起動して索引を保存させ（`data\index\index.bin`）、同じ確認用のフォルダで起動し直す（`Invoke-AppCheck` は同じフォルダで何度でも呼べる）。壊すときは `$ws.SettingsPath` に途中で切れた JSON を書き、`settings.json.bak` を消す（残すと「前回正常に読めた設定で起動しますか？」が出る。いいえ=7 で既定の設定になる）。消すと初回セットアップが出る（道具が警告を出すが、それでよい）。起動時のメッセージボックスの題は「MarkdownExplorer」なので、道具の `$s.MainWindow` がメッセージボックスになる。`Close-MessageBox` で閉じ、`Get-AppWindow -Title '*MarkdownExplorer*'` のうちクラスが `#32770` でなく題が「はじめの設定」で始まらない窓を `$s.MainWindow` に入れ直す。保存しなかったことは `index.bin` の大きさと更新日時で確かめる（M4-193） | — |

## 4. 状態の読み方

- **画像**: `Save-WindowImage`（PrintWindow。隠れていても撮れる。左端の黒い帯は窓の見えない枠）、`Save-ScreenImage`（画面から。前面で隠れていないこと）。
- **ログ**: `Get-AppLog`・`Wait-AppLog`（`data\logs\yyyy-MM-dd.log`）。具体的な文で探す（「表示した」だけだと別の行にも当たる）。`-Pattern` は部分一致で、正規表現ではない（正規表現で探すときは `Get-AppLog -Session $s | Where-Object { $_ -match '...' }`。確かめの前の行数を覚えて `Select-Object -Skip` で新しい行だけを見る）。`Wait-AppLog` は 1 行だけ見つかると配列でなく文字列を返すので、`@(Wait-AppLog ...)[0]` のように `@()` で包んでから添え字を付ける（包まないと 1 文字目になる。M4-149）。起動の後に必ず出るのは「プレビューの WebView2 を用意した」。フォルダの表示は Info のログに出ない。`Set-WorkspaceSetting -Workspace $ws -Name General -Value @{ LogLevel = 'Debug' }` で起動すると、「フォルダを表示した: <パス>、<件数> 件」「プレビュー: 表示した（…）: <パス>」が出るので、移動とプレビューを待つのに使える（M4-199）。動きが止まる所を探すときは、一時的な Debug のログをコードに足し、ビルドを写して起動する（M4-216。終えたらコードを戻す）。
- **保存データ**: `@(Invoke-AppDbQuery ...)`（`app.db` を読み取り専用で引き、1 行ずつ返す。Python の sqlite3。SQL の文字は単一引用符で書く）。表: `pin`（alias）、`pin_group`（name）、`recent`（path, used_at）、`usage`（path, use_count）。利用の記録は、アプリを閉じた後に読むと確実。
- **ボタンの押せる・押せない**: `(Get-MsaaInfo -Handle <ボタン>).State -band 1`（STATE_SYSTEM_UNAVAILABLE）が 0 なら押せる。道具が出していない `Get-WindowInfo`・`ConvertTo-Handle` は確認のスクリプトから呼べないので、題は `[MdxAppCheck.Win32]::TitleOf(<ハンドル>)`、ハンドルは `[IntPtr]` で扱う（M4-140）。
- **窓と部品**: `Get-AppWindow`・`Find-ChildWindow`（WinForms の部品のクラスは `WindowsForms10.<種類>.app.0...` の形なので `'*SysTreeView32*'` のように書く）。`Show(owner)` で開いたフォームは、UIA ではデスクトップではなく持ち主の窓の子に出る。WinForms の独自の部品は、UIA では名前のない Pane になるので `Get-MsaaInfo` で読む。ContextMenuStrip の UIA の FindAll は、隠れた項目も返すので、画像で確かめる。
- **ToolStripButton の押した状態**（検索の `.*`〔正規表現〕・パスなど、押すたびに ON・OFF が替わるボタン）: UIA の要素に Toggle がなく、`Get-MsaaInfo` は窓にしか使えない。UIA の要素から親をたどって `NativeWindowHandle` のある要素（ToolStrip の窓）を見つけ、その窓の IAccessible（`AccessibleObjectFromWindow`）の子（`accChild`）を名前で探して `accState` の 0x10（STATE_SYSTEM_CHECKED）を見る（Add-Type。`-ReferencedAssemblies Accessibility -IgnoreWarnings`。M4-185）。
- **ペインの見出し**（「1: C:\…\files\a」など。フォルダはフルパスを見出しの幅に合わせて縮めたもの。M4-235）: `Find-ChildWindow -Parent <メインの窓> -VisibleOnly` の窓のうち、`Get-ControlText` の文字が `^\d: ` に合うもの（Label も WM_GETTEXT で読める）。縮めた形は窓の大きさ・DPI で替わるので、期待値は「そのままのパスか、頭と末尾のフォルダ名を残した形か」で見る（`Check-Explorer.ps1` の `Test-HeaderPlace`）。窓を狭めると、プレビューの幅は保ったまま（固定の側）一覧の側が狭まる。見出しの幅は、`GetWindowRect` で同じペインの一覧の幅と比べられる（そろっていなければ、見出しが並べ直されていない。M4-235 で、見出しがデザイナの 300 px のまま残っていたのをこれで見つけた。画像では、ペインの幅で切れて見えるだけで気づけない）。確かめのスクリプトの結果の詳しい文は、確認用のフォルダのパスを `files`・`<確認用のフォルダ>` に置き換えて出す（M4-236 で、メニューの項目が縮んで見えて戸惑った）。タブを出し直している途中（一覧が空で、見出しに「（読み込み中）」）は、6 万ほどのファイルのフォルダ（読み込みに 0.2 秒ほど）をタブに出しておき、Ctrl+Tab の直後から `Get-ListViewInfo` の Count を短い間隔で読むと、0 → 件数 の移りが見える（M4-185）。
- **PDF の中身**: 大きさとページ数は Debug の記録の「PDF 出力: PDF を作った（… バイト、… ページ）」。図が画像になったか・文字が残ったかは、保存した PDF の `/Subtype /Image` の数と大きさ（`/Width`・`/Height`）と、FlateDecode のストリームを zlib で展開した中の文字の命令（`Tj`・`TJ`）の数で見る（Python の標準ライブラリだけで読める。この PC の Python には PDF のライブラリがない）。Chromium は、CSS の `filter`（`drop-shadow` など）の付いた SVG の図形を PDF で画像にする（Mermaid 12 の `neo` の影。文字は残る。M4-244）。
- **未保存の変更が残る窓**: ビューワの編集モード・スタイルエディタに未保存の変更を残したまま `Invoke-AppCheck` を終えると、閉じるときの確かめが出たままになり、道具は 15 秒待ってアプリを止める（警告が出る。データは一時フォルダなので害はないが、終了の確かめにならない）。確かめの終わりに保存するか、「いいえ」で閉じておく（M4-143）。
- **色で見る状態**: 並べ替えの矢印・アクティブなペインの見出し（背景が選択の色）・ドロップの先の行の強調は、MSAA に出ないので `Get-WindowPixel`（窓を画像にして 1 点の色を読む。隠れていても読める）か画像で見る（M4-199）。
- **UI スレッドの塞がり**: `Get-TreeViewInfo` などの SendMessage が返るまでの時間で測れる。道具の SendMessage は 5 秒で時間切れにして止める（`[MdxAppCheck.Win32]::TimeoutMs` で変えられる）。

## 5. ユーザーに頼むもの（07 §3）

道具で確かめられないものは、手順を付けて 07 §3 に積む（06 §1.3）。画面のロック中（前面に出せない・キーを送れない）、IME の変換、本物の NAS・OneDrive・割り当てたドライブ、標準エクスプローラとの比べ、Windows 10、表示スケールが違う PC、レジストリ（`.md` の関連付け）など。

## 6. 作業の環境の注意（Claude 向け）

アプリの確認の外で、時間を取られたこと。

- **大きな書き換えの後は、アプリを起動する**: M4-181（暗黙の今のペインをやめ、ペインを引数で渡す）は単体テストがすべて通ったが、エクスプローラのウィンドウが開かなくなっていた（`InitializeComponent` の中で起きるイベントが、ペインを作る前に来た。M4-185a）。フォームのフィールドの作りを変えたら、タスクの終わりに 1 度起動して、窓が出ることとログに ERROR がないことを確かめる。`Invoke-AppCheck` に `-Arguments` を付け忘れると、アプリはホームのフォルダを開く（確かめの場所が変わる）。
- **前面が移る**: 利用者が画面を使っていなくても、確かめの途中で前面がほかの窓に移り、`Send-Keys` が止まることがあった（2026-12-13）。キーを送る前ごとに `Set-AppForeground` を呼び、少し待ってからもう一度呼ぶと進んだ。
- **build.ps1 の出力**: vstest の行は PowerShell の `*>` や Out-File では取れない。Bash から `pwsh -NoProfile -File ./build.ps1 > <ファイル> 2>&1` で取り、`成功:`・`合計数` の行を見る（日本語の一部は化ける）。Bash から `powershell.exe`（5.1）で呼ぶと、実行ポリシーで止まる（`pwsh` を使う）。
- **利用者が画面を使っているとき**: 確かめの途中で前面が利用者のアプリになると、`Send-Keys` は送らずに止まる（そのための見張り。2026-12-12 に止まった）。前面を取り戻さず、メッセージだけで進められる確かめ（一覧の行のクリック・1 つのキー・WM_CLOSE。§3）に組み直す。本物のキー・マウスが要るものは 07 §3 に積む。本物のマウス・キー（`Send-RealClick`・`Send-RealDrag`・`Send-Keys`）とクリップボードは利用者と共有している。利用者はいつでも PC の前にいるかもしれないと考え（利用者のアプリが起動していなくても）、メッセージで送るやり方と画像で確かめる。本物の入力は、メッセージでは起きない動き（OLE のドラッグ・IME など）を確かめるときだけ使い、前面を取れなければ Skip にして 07 §3 に積む。クリップボードを使う確かめは、`Test-UserClipboardRestorable` が `$true` のときだけにする（§1。M4-198）。
- **確認用のフォルダは %TEMP% の下**: `%TEMP%`（`C:\Users\<名前>\AppData\Local\Temp`）は隠しフォルダの AppData の下にある。サイドバーのツリーを表示中のフォルダまで開く確かめは、隠しファイルを表示しないと AppData の手前で止まる（02 §4.1）ので、隠しファイルを表示して起動する（M4-216）。Ctrl+H で隠すと、ツリーから AppData ごと消える。表示中のフォルダまで開いても、そのフォルダ自身は開かないので、中の項目を探すときは選んでから → で開く（M4-199a）。索引のルートに確認用のフォルダを入れるときは、`Indexing.DisabledPresets` に `'profile.temp'` を入れる（%TEMP% の除外のプリセットが当たって、索引に入らない）。
- **StrictMode の `.Count`**: 確かめのスクリプトは `Set-StrictMode` で走るので、1 つだけ返る関数の結果に `.Count` を付けるときは `@()` で包む。
- **ファイル操作の確かめの続け方**: 同じ名前のものを同じ所へ二度貼ると、OS の置き換えの確かめが隠れたまま残り、それからのファイル操作がすべて「ほかのファイル操作の途中」で断られる。手順ごとに名前を変えるか、前の手順の結果を片付ける。一覧の名前の編集中の Ctrl+H は、入力欄の Backspace として働く（M4-199a）。
- **ps1 でないファイルを dot-source しない**: 確認用のフォルダの印（`.appcheck-workspace`）などを `.` で読むと、OS の「このファイルを開く方法」（OpenWith.exe）が起動する（M4-199a）。
- **性能テストの揺れ**: `NameSearchMeetsTarget`（Debug の目標 350 ms）は、PC の負荷で main でも落ちる。変えていない所の性能テストが落ちたら、`git worktree add --detach <一時フォルダ> main` の main で同じビルドを `-Detailed` で走らせて中央値を比べ、揺れならユーザーに報告する（黙って省かない）。
- **Bash の書き込みと `\\`**: Bash の heredoc や `python -c` で書くと、`\\` が `\` に潰れる（`\\?\`・UNC・コミットメッセージ）。`\\` を含む文は Write・Edit で書き、コミットメッセージはファイルにして `git commit -F`。Python の普通の文字列の `\a`・`\b` は制御文字になるので、生の文字列（`r'...'`）を使い、`\x07`・`\x08` を grep で探す。
- **改行**: Git Bash の `sed -i` は CRLF を LF にし、`grep -c $'\r$'` ではそれに気づけない。リポジトリのファイルは Edit で直し、改行は Python でバイトの `\r\n` と `\n` の数を比べる。Python で書き換えるときも、`open(..., newline='')` で読み書きする（付けないと読むときに CRLF が LF になり、そのまま書き戻すと LF のファイルになる。M4-161 の vbproj）。Write で作ったファイルは LF なので、後で CRLF（`.vb` は BOM も）にそろえる。
- **BOM**: `encoding='utf-8-sig'` で書くと BOM が付く。`.vb`・`.ps1` には要るが、`.vbproj`・`.md` には付けない（M4-162 で vbproj に付いた。レビューで見つかった）。書いた後、`head -c 3 <ファイル> | od -c` で先頭を確かめる。確認のための使い捨ての `.ps1` も、5.1 で走らせるなら BOM を付ける（Write で作ると付かず、日本語の文字列で構文エラーになる。M4-198）。
- **git merge**: `git merge -F -` は標準入力を読まない。メッセージはファイルにし、`--graph` でマージのコミットができたのを確かめてから、CLAUDE.md の「現状」をコミットする。
- **PowerShell**: 変数の名前は大文字と小文字を区別しない（`$work` が `$Work` を上書きした）。`Get-Process ... -ErrorAction SilentlyContinue` は、見つからないと終了コード 1 になるので `&&` でつながない。`pwsh -File` は `[string[]]` の引数を分けない（`pwsh -Command "& 'x.ps1' -Only 'a','b'"` にする）。PowerShell 7 で `Add-Type -ReferencedAssemblies Accessibility` は `-IgnoreWarnings` が要る。
- **Python**: `python -I` は PYTHONIOENCODING を読まないので、日本語を出すときは `python -I -X utf8`。
- **クリップボードに書くときは `Set-CheckClipboardText`**: PowerShell 7 の `Set-Clipboard` は持ち主の窓なしで書く（持ち主の PID が 0）ので、`Stop-AppCheck` は利用者がコピーしたものと見分けられず、利用者のクリップボードを戻さない。2026-12-14 の確かめ（M4-232）で、利用者のクリップボードが確かめの URL のまま戻らなかった。`Set-CheckClipboardText` は、戻せるときだけ WinForms で書き（持ち主が確かめのプロセスになる）、終わりに戻る。
- **モニターの DPI は起動ごとに替わりうる**: 同じ日の確かめでも、窓が 150%（DPI 144）のモニターに出るときと 96 DPI のモニターに出るときがあった。決まった px の幅で窓を狭める確かめ（ADDR-01）は 96 DPI で「«」が出ずに落ちたので、`Get-WindowDpi` の比で幅を決める（M4-232）。表示スケールで結果が変わる確かめ（図のラベル・PDF など）は、窓を `[MdxAppCheck.Menus]::SetWindowPos(<ハンドル>, [IntPtr]::Zero, x, y, 0, 0, 0x15)`（SWP_NOSIZE・SWP_NOZORDER・SWP_NOACTIVATE）で決めたモニターへ動かしてから行い、`Get-WindowDpi` を記録する（2026-12-18 は、主のモニター〔左上が 0,0〕が 150%、その右のモニターが 100%。M4-244 の前半は、気づかないまま 100% のモニターで撮っていた）。
- **ツリーの項目のヒント**: 本物のカーソルを `[MdxAppCheck.Win32]::SetCursorPos` で行の上に置き、少しずつ動かすと出る（`Get-AppWindow -Class 'tooltips_class32'` の見えている窓）。行の位置は `Get-TreeRowPoint`。先に `Test-RealInputReady` で前面と位置を確かめ、終わったらカーソルを元の位置へ戻す（M4-232）。
