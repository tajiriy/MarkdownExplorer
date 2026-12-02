# T8 の結果（単一インスタンスと `.md` の関連付け）

## 環境

| 項目 | 内容 |
|---|---|
| OS | Windows 11 Pro 10.0.26300 |
| ビルド | Visual Studio 2026 の MSBuild、旧形式の vbproj（net48、AnyCPU、`Prefer32Bit=false`、`MyType=WindowsForms`）、Debug |
| 状態 | 画面はロック中。ウィンドウを閉じる操作は、`--auto-close=<ms>`（ウィンドウが自分で閉じる）で再現した |

## M0-33: 単一インスタンスで、2 つ目の起動の引数を受け取る

### 作り

- VB のアプリケーションフレームワークを使う（`My Project\Application.myapp` で `SingleInstance` = true、`ShutdownMode` = 0〔メインフォームが閉じたら終了〕。`Application.Designer.vb` は、Visual Studio のプロジェクトデザイナが生成するのと同じ内容にそろえた〔05 §3 の Q14〕）。
- **メインフォームは常に非表示の `HostForm` にする。** `SetVisibleCore` を上書きして、ハンドルは作るが表示しない。アプリの寿命と、2 つ目の起動からの要求の受け口だけを受け持つ。見えるウィンドウ（`DocumentForm`。本体のビューワ・エクスプローラウィンドウの代わり）は、`HostForm` が起動の引数と `StartupNextInstance` の引数に従って開く。
- `ApplicationEvents.vb`（`MyApplication` の部分クラス。自動生成ではない）で、`Startup`・`StartupNextInstance`・`Shutdown` を受ける。`StartupNextInstance` では `e.BringToForeground = False` にする（隠しの `HostForm` を前面に出そうとしないため）。
- 比べるために、もう 1 つの方法（`Startup` イベントの中で `Me.MainForm` に別のフォームを入れる。`--direct`）も試した。
- 記録は `%LOCALAPPDATA%\MarkdownExplorer.Spikes\T8-SingleInstance\t8.log` に、時刻（ミリ秒）と PID を付けて追記する。

### 結果

| 確かめたこと | 結果 |
|---|---|
| 2 つ目の起動（B）が引数を渡して終わる | B は 74〜79 ms で終了した（終了コード 0）。1 つ目（A）は、B の起動から 74 ms 後に `StartupNextInstance`（引数 `b.md --auto-close=3000`）を受け取り、92 ms 後にウィンドウを表示した |
| `StartupNextInstance` のスレッド | UI スレッド（スレッド 1。`InvokeRequired` = False）。メインフォーム（非表示の `HostForm`）のスレッドで呼ばれるので、そのままフォームを開ける |
| 引数で最初に開くフォームを選ぶ方法 1（推奨） | 非表示の `HostForm` をメインフォームにし、`HostForm` が引数を見て見えるウィンドウを開く。`Application.myapp` の `MainForm` は `HostForm` のまま変えなくてよい（自動生成のファイルを引数のために変える必要がない） |
| 方法 2 | `Startup` イベントの中で `Me.MainForm = New DocumentForm(…)` とすると、自動生成の `OnCreateMainForm` は呼ばれず、そのフォームがメインフォームになった（`OnRun` は `MainForm` が空のときだけ `OnCreateMainForm` を呼ぶ）。ただし、そのフォームを閉じるとアプリが終わる（`ShutdownMode` = 0）ので、ビューワとエクスプローラウィンドウを行き来する本体には向かない |
| 起動の時間（参考） | プロセスの起動 → `Startup` 47〜85 ms、→ 最初のウィンドウの表示 86〜137 ms（Debug。中身のない小さなフォーム） |

- **完了の条件を満たす。** 2 つ目のプロセスは引数を渡してすぐに終わり、引数によって開くウィンドウを選ぶ方法（方法 1）は、`My Project` の自動生成のファイルを手で変えずに済む。
- 方法 1 は、メインフォームが閉じない（非表示のまま）ので、`ShutdownMode` を「すべてのフォームが閉じたら」にしなくてよく、終了の判断（最後の見えるウィンドウが閉じた → 保存 → 終了）をアプリ側で持てる。`HostForm` を閉じるまでは、`StartupNextInstance` を取りこぼさない。閉じる瞬間の競合は M0-34 で確かめる。
- 終了処理（最後のウィンドウが閉じた後の保存と、その間の起動要求での取りやめ）のコードもこのスパイクに入っているが、確かめるのは M0-34。
- **2 つ目の起動の相対パスは、そのまま渡る**（M0-35 の作業中に確かめた）。カレントフォルダの違う 2 つ目のプロセスから `rel\b.md` を渡すと、1 つ目の `StartupNextInstance` には `rel\b.md` のまま届き、2 つ目のカレントフォルダは渡らなかった。VB のアプリケーションフレームワークは引数だけを渡すので、1 つ目では正しく解釈できない。関連付けと標準エクスプローラからは絶対パスが来るので、困るのはコマンドラインで相対パスを打った場合だけ。本体では、2 つ目の起動から相対パスが届いたら、開かずに「フルパスで指定してください」と通知する（1 つ目のカレントフォルダで解釈すると、同じ名前の別のファイルを黙って開くことがあるため。M2-56。M0 のレビュー）。

### 確かめていないこと（画面のロック中のため。07 §3 #7）

- 見えるウィンドウ（`DocumentForm`）がタスクバーと Alt + Tab に出て、非表示の `HostForm` は出ないこと。
- 2 つ目の起動で開いたウィンドウが前面に出ること。`StartupNextInstance` では `e.BringToForeground = False` にして、開いたウィンドウを `Activate()` している。前面に出す制限（フォアグラウンドのロック）で、タスクバーの点滅だけになる可能性がある。2 つ目のプロセスで `AllowSetForegroundWindow` を呼ぶなどの対策が要るかを、目で確かめて決める。

### 本体に持ち込むときの注意

- `HostForm` はハンドルを作るので `Application.OpenForms` に入る。`OpenForms` を順に見る処理や、`OpenForms(0)` を持ち主にする処理では、`HostForm` を除く。
- ログオフ・シャットダウンでは、すべてのフォームに閉じる要求が届く。最後のウィンドウが閉じた後の保存（スナップショット）を `Async Sub` の中で待っていると、終わる前にプロセスが終わることがある。`FormClosing` の `CloseReason`（`WindowsShutDown`）を見て、そのときは同期で保存する。
- `Async Sub` の例外は呼び出し元に伝わらないので、本体では中身を Try/Catch で囲んでログに残す。

## M0-34: 終了処理中に起動要求が来たときに、終了を取りやめる

### 作り（M0-33 のコードのまま）

- 最後の見えるウィンドウが閉じたら、`HostForm` が保存（本体ではスナップショットの保存。スパイクでは `--save=<ms>` の間待つ）を始め、終わったら `HostForm` を閉じてアプリを終える。保存は UI スレッドを止めずに待つので、その間も `StartupNextInstance` を受けられる。
- 保存中に `StartupNextInstance` が来たら、ウィンドウを開く。保存が終わったときに開いているウィンドウがあれば、終了しない。

### 結果

**保存中に 2 つ目を起動した場合**（`a.md --auto-close=2000 --save=4000` の 4 秒後に `b.md` を起動）:

```
19:22:07.361 最後のウィンドウが閉じた。保存を始める（4000 ms）
19:22:09.355 StartupNextInstance（スレッド 1、UI スレッド True）: b.md --auto-close=2000
19:22:09.375 保存中（終了処理中）に起動要求が来たので、ウィンドウを開いた。保存の後も終了しない
19:22:09.377 ウィンドウを表示した: b.md
19:22:11.373 保存が終わった。ウィンドウが開いているので終了しない
19:22:11.389 最後のウィンドウが閉じた。保存を始める（4000 ms）
19:22:15.396 保存が終わった。終了する
```

- **終了処理中（保存中）に起動しても、ウィンドウが開き、終了を取りやめた（完了の条件を満たす）。** 2 つ目のプロセスは 74 ms で終わった。

**保存が終わる前後に 2 つ目を起動した場合**（A の起動から 5.9〜6.5 秒後に B を起動。A は約 6.1 秒で保存を終えて閉じる。各 1 回、計 12 回）:

| A の起動から B の起動まで | 結果 |
|---|---|
| 5,900・5,950・6,000 ms | A が受け取ってウィンドウを開いた（終了を取りやめた） |
| 6,025〜6,500 ms（8 回） | B が新しい 1 つ目のプロセスとして起動し、ウィンドウを開いた |

- 12 回とも、起動要求は失われなかった（A が受け取るか、B が自分で開くかのどちらか）。6,025 ms の回は、B の起動が A の `Shutdown` の記録より 44 ms 前だったが、B が 1 つ目として起動した（A は `HostForm` を閉じた時点で、受け付けをやめていた）。
- ただし、境目を 25 ms 刻みで各 1 回試しただけで、失われる隙間がないとまでは言えない。.NET Framework の実装では、1 つ目が `HostForm` を閉じてから単一インスタンスの受け付けをやめるまでの間に届いた引数は、メインフォームに渡せずに捨てられる可能性がある。本体では、保存が終わってから `HostForm` を閉じるまでの処理を最小にする（保存の後に重い後片付けをしない）。

## M0-35: `.md` の関連付けを HKCU に登録・解除する

### 作り

- `Association.vb`: `.md`・`.markdown` を、ユーザー単位（HKCU。管理者権限は不要）で「プログラムから開く」の候補として登録・解除する（02 §9）。Windows 10/11 では、アプリが既定のアプリ（`UserChoice`）を直接変えることはできないので、登録の後に「既定のアプリ」の設定画面（`ms-settings:defaultapps?registeredAppUser=<登録名>`）を開き、ユーザーに選んでもらう。
- 書き込むもの（スパイクでは名前に「Spike」を付けて、本体の登録とぶつからないようにした）:

| キー（HKCU の下） | 値の名前 | 値 |
|---|---|---|
| `Software\Classes\MarkdownExplorer.Spike.Markdown` | （既定） | 種類の表示名 |
| `…\MarkdownExplorer.Spike.Markdown\DefaultIcon` | （既定） | `"<exe>",0` |
| `…\MarkdownExplorer.Spike.Markdown\shell\open` | `FriendlyAppName` | 「プログラムから開く」に出るアプリ名（書かないと exe のバージョン情報の説明が使われる） |
| `…\MarkdownExplorer.Spike.Markdown\shell\open\command` | （既定） | `"<exe>" "%1"` |
| `Software\Classes\.md\OpenWithProgids`・`Software\Classes\.markdown\OpenWithProgids` | `MarkdownExplorer.Spike.Markdown` | （空） |
| `Software\MarkdownExplorer.Spike\Capabilities` | `ApplicationName`・`ApplicationDescription` | アプリ名・説明（「既定のアプリ」の設定画面に出る） |
| `Software\MarkdownExplorer.Spike\Capabilities\FileAssociations` | `.md`・`.markdown` | `MarkdownExplorer.Spike.Markdown` |
| `Software\RegisteredApplications` | `MarkdownExplorer.Spike` | `Software\MarkdownExplorer.Spike\Capabilities` |

- 書いたら `SHChangeNotify(SHCNE_ASSOCCHANGED)` でシェルに知らせる。
- 解除は、このアプリが書いたものだけを消す（`.md` のキーそのものや、ほかのアプリの `OpenWithProgids` には触れない）。ユーザーがこのアプリを既定に選んでいた場合、`UserChoice` は残るが ProgID が消えるので、次に開くときに Windows がアプリを選び直させる見込み。
- `T8-SingleInstance.exe --association-status`（読むだけ）、`--register [--dry-run]`、`--unregister [--dry-run]`。`--dry-run` は、書き込む・消す内容を記録するだけで、レジストリを変えない。

### 結果

- **状態の表示と dry-run だけを実行した**（登録・解除の本番は HKCU のレジストリを変えるので、06 §1.3 に従って実行せず、07 §3 #8 に手順を積んだ）。状態の表示では、この PC の `.md`・`.markdown` に `UserChoice` はなく、スパイクの登録もなかった。dry-run で上の表のとおりの書き込みが記録され、実行の前後で `HKCU\Software\Classes\.md` が変わっていないことを `reg query` で確かめた。
- 完了の条件（標準エクスプローラから .md を開くとスパイクが起動し、解除で元に戻る）は、07 §3 #8 の結果を待つ。
- 実機で確かめるまで分からないこと（M2-59 に引き継ぐ）: `Applications\<exe 名>` キー（`SupportedTypes` など）がなくても「プログラムから開く」に出るか、`OpenWithProgids` の値を空の文字列（`REG_SZ`）で書いてよいか、Windows 11 の「既定のアプリ」の設定画面にこのアプリが出るか。なお、HKCU に `.md` のキーがなかったときに登録で作られるキー（`Software\Classes\.md\OpenWithProgids` など）は、解除で空になったら消すようにした（値も子のキーもないときだけ。M0 のレビュー）。

## M0-36: .md からの起動時間

- T1 のスパイクに単一インスタンスを組み込んで測った。結果は `spikes/T1-WebView2/RESULTS.md` の M0-36（プロセスの起動 → 本文の表示が 0.76〜0.99 秒。ビルドの直後の 1 回目は 2.2 秒。起動中のアプリへの 2 つ目の起動は 0.1〜0.25 秒で表示）。T8 の全体の結果は 05 §1 の T8 の行。
