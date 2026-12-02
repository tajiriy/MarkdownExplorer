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

### 確かめていないこと（画面のロック中のため。07 §3 #7）

- 見えるウィンドウ（`DocumentForm`）がタスクバーと Alt + Tab に出て、非表示の `HostForm` は出ないこと。
- 2 つ目の起動で開いたウィンドウが前面に出ること。`StartupNextInstance` では `e.BringToForeground = False` にして、開いたウィンドウを `Activate()` している。前面に出す制限（フォアグラウンドのロック）で、タスクバーの点滅だけになる可能性がある。2 つ目のプロセスで `AllowSetForegroundWindow` を呼ぶなどの対策が要るかを、目で確かめて決める。

### 本体に持ち込むときの注意

- `HostForm` はハンドルを作るので `Application.OpenForms` に入る。`OpenForms` を順に見る処理や、`OpenForms(0)` を持ち主にする処理では、`HostForm` を除く。
- ログオフ・シャットダウンでは、すべてのフォームに閉じる要求が届く。最後のウィンドウが閉じた後の保存（スナップショット）を `Async Sub` の中で待っていると、終わる前にプロセスが終わることがある。`FormClosing` の `CloseReason`（`WindowsShutDown`）を見て、そのときは同期で保存する。
- `Async Sub` の例外は呼び出し元に伝わらないので、本体では中身を Try/Catch で囲んでログに残す。
