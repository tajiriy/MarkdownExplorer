# spikes（技術検証）

M0 の技術検証（[05-roadmap.md](../docs/05-roadmap.md) §1 の T1〜T8）で作る、検証用の小さなプログラムを置く。タスクは [06-tasks.md](../docs/06-tasks.md) §3。

## 決まり

- **本体とは別扱い。** 本体のソリューション（`MarkdownExplorer.slnx`）に含めず、`build.ps1` の対象外にする（05 §3 の Q17、CLAUDE.md）。
- **1 つの検証に 1 つのフォルダ。** フォルダ名は `T<番号>-<短い名前>`。フォルダの直下にプロジェクト（`.vbproj`）を 1 つだけ置く。
- **本体と同じ条件で作る。** 結果を本体に当てはめられるようにするため。
  - プロジェクトは本体と同じ旧形式（非 SDK 形式）の vbproj にする。SDK 形式とは、NuGet のネイティブ DLL の出力のされ方や、VB のアプリケーションフレームワークの扱いが違うため
  - .NET Framework 4.8。本体と同じく `PlatformTarget` を `AnyCPU`、`Prefer32Bit` を `false` にして、64bit で動かす。起動時に 64bit で動いていること（`Environment.Is64BitProcess`）を表示・出力する
  - `Option Strict On`・`Option Explicit On`・`Option Infer Off`
  - 画面を出すスパイク（WinForms）は、作ったときの本体と同じく、モニターごとの DPI に対応させてある（`App.config` の `DpiAwareness` = `PerMonitorV2` と、`app.manifest` の `supportedOS`〔Windows 10〕。本体は 2026-12-23 に `System` へ替えた。04 §1。スパイクは作ったときのまま。新しく作るスパイクは、本体に合わせて `System` にする）。DPI に対応しないと、ほかのプロセスのウィンドウ（プレビューハンドラ）の配置や、WebView2・メニューの描画が本体と変わる（T6、M0 のレビュー）
  - 書き方の規則（CLAUDE.md の「VB の書き方」「WinForms: デザイナとコードを分ける」）も本体と同じ。単体テストと完成度は問わない
- **本体へはコードをコピーしない。** 検証で分かったこと（API の使い方、測定値、落とし穴）をもとに、本体では設計どおりに書き直す。スパイクは M0 の後も参照用に残す。
- **ユーザーの環境を変える確認はしない。** レジストリ、OneDrive のファイルの状態、一時フォルダの外のファイルを変える確認は、06 §1.3 に従って [07-decision-log.md](../docs/07-decision-log.md) §3 に回す。検証の対象として作るファイル（ファイル操作など）は一時フォルダの中で作る。
- **スパイク自身のデータの置き場所。** WebView2 のユーザーデータなど、スパイクが動くために作るデータは `%LOCALAPPDATA%\MarkdownExplorer.Spikes\<フォルダ名>\` に置く。本体の保存先（`%LOCALAPPDATA%\MarkdownExplorer\`）は使わない。

## ビルドと実行

```powershell
# ビルド（vswhere で最新の MSBuild を見つけ、NuGet を復元してビルドする）
.\spikes\build-spike.ps1 T1-WebView2
.\spikes\build-spike.ps1 T1-WebView2 Release

# 実行
.\spikes\T1-WebView2\bin\Debug\T1-WebView2.exe
```

- T1 は、ビルドの前に `.\spikes\T1-WebView2\get-libs.ps1` で JS ライブラリ（highlight.js・Mermaid・KaTeX）を `web\lib` に取得する。バージョンと整合性（SHA-512）はスクリプトに固定してある。`web\lib` は大きいので、スパイクではリポジトリに入れない（.gitignore 済み）。
- T6 は、Office（Excel・Word・PowerPoint）が入った PC で、`.\spikes\T6-PreviewHandler\make-samples.ps1` で見本（`sample.xlsx`・`sample.docx`・`sample.pptx`）を一時フォルダの `mdexplorer-t6` に作ってから動かす。Office のテンプレートを書き換えて作るので、Office のアプリは起動しない。動かすときは Office のアプリをすべて閉じておく（ハンドラが動いている Office のプロセスを使うおそれがあるため。動いていれば、スパイクは何もせずに中止する）。

## 検証用のスクリプト（`tools/`）

画面と通信の確認に使う。どれも PowerShell 7 で動かす（`pwsh -File`）。座標はウィンドウの左上からの物理ピクセル。

| スクリプト | 用途 |
|---|---|
| `capture-window.ps1 -ProcessId <PID> -OutFile <PNG>` | プロセスのメインウィンドウを PNG に保存する（`PrintWindow`） |
| `sendinput.ps1 -ProcessId <PID> -Actions "click:600,400;keys:Ctrl+P;xbutton:1@600,400;wheel:1@600,400;wait:500"` | キー・クリック・サイドボタン・Ctrl + ホイールを順に送る。ウィンドウを (100,100) に移し、対象が前面にない、またはカーソルの下が対象でないときは何も送らずに中止する（ほかのアプリへ入力しないため） |
| `net-watch.ps1 -ProcessId <PID> -Seconds 25` | プロセスとその子孫の TCP 接続（ループバック以外）を一定時間調べて、接続先の一覧を出す |

- `sendinput.ps1` は実際のマウスとキーボードの入力を送るので、動かしている間は PC を操作しない。終わるとカーソルを元の位置に戻す。
- これらは M0 の技術検証のためのもので、本体のアプリの確かめには使わない。本体は `tools/appcheck`（`docs/08-app-checks.md`）で確かめる。`sendinput.ps1` の押し方（カーソルを動かしてから、別の呼び出しで押す）は、08 §1 の今の決まり（位置を測ってから 1 回の `SendInput` で押す。利用者の入力を挟まない）より前のもの。

## 検証とフォルダの対応

| T | 検証 | フォルダ | タスク |
|---|---|---|---|
| T1 | WebView2 + Markdig の表示 | `T1-WebView2/` | M0-02〜M0-08 |
| T2 | 列挙の速度とメモリ | `T2-NameIndex/` | M0-09〜M0-11 |
| T3 | 100 万件の検索速度 | `T2-NameIndex/`（T2 の構造を使うため、同じプロジェクトにコマンドを足す） | M0-12〜M0-15 |
| T4 | SQLite FTS5 trigram | `T4-FullText/` | M0-16〜M0-20 |
| T5 | シェル連携（右クリックメニュー、`IFileOperation`、長いパス、クラウドのみのファイル） | `T5-Shell/` | M0-21〜M0-26 |
| T6 | OS のプレビューハンドラ | `T6-PreviewHandler/` | M0-27〜M0-29 |
| T7 | `FileSystemWatcher` の負荷と取りこぼし | `T7-Watcher/` | M0-30〜M0-32 |
| T8 | 単一インスタンスと `.md` の関連付け | `T8-SingleInstance/`（M0-36 の起動時間の測定だけは、06 §3 のとおり `T1-WebView2/` に組み込んで行う） | M0-33〜M0-36 |
| T9 | 簡易編集のランごとの `contenteditable`（M4。06 §7.9 の M4-47a） | `T9-QuickEdit/`（結果は `RESULTS.md`） | M4-47a |
| T10 | 自動更新（M4。06 §7.11 の M4-61a）: `File.Replace` の退避先、`HttpClient` の転送、アクティブにしない窓。`OnInitialize` と単一インスタンスはアプリで確かめる | `T10-Update/`（結果は `RESULTS.md`） | M4-61a |
| T11 | zip（M4。06 §7.26）: シェルの zip フォルダーに `IFileOperation` で任せられるか（任せられない）、`System.IO.Compression` での名前の文字コード・長いパス・速さ | `T11-Zip/`（SDK 形式のコンソール。結果は `RESULTS.md`） | M4 の 21 回目の要望 |
| T12 | アプリへのドロップ（M4。06 §7.34 の M4-153）: 実体のないもの（`FileGroupDescriptorW` + `FileContents` の HGLOBAL・IStream・IStorage）と画像（PNG・ビットマップ）を渡すドラッグの元の見本と、受け取る側の読み取り（プロセスをまたぐ直のデータ・クリップボード） | `T12-VirtualDrop/`（SDK 形式の WinForms。見本の元は `source`、読み取りは `read`・`readm`。結果は `RESULTS.md`。アプリでの確かめでもドラッグの元に使う） | M4 の 29 回目の要望 |

## 後片付け（M0 の後に消してよいもの）

| 場所 | 中身 |
|---|---|
| `%LOCALAPPDATA%\MarkdownExplorer.Spikes\` | スパイクの記録と WebView2 のユーザーデータ |
| `%TEMP%\mdexplorer-t4\` | T4 の本文索引のデータベース（最大で約 480 MB） |
| `%TEMP%\mdexplorer-t6\` | T6 の見本（xlsx・docx・pptx） |
| `%TEMP%\mdexplorer-t5\`・`%TEMP%\mdexplorer-t8\` | 07 §3 の確認でユーザーが作るもの |
| ごみ箱の `mdexplorer-t5-x1.txt`・`mdexplorer-t5-y1.txt` | M0-23 の確認でごみ箱へ移したもの |

- T8 の関連付けを登録した場合は、スパイクの exe を消す前に `--unregister` で解除する（07 §3 #8）。

## 結果の記録先

- 測定値・採否・仕様への影響の要約は、05 §1 の表の「結果」列に書く（06 の「記録」のタスクで）。
- 測定の条件（マシン、データの量、手順）と、生の測定値は、各フォルダの `RESULTS.md` に書く。05 からはそこを参照する。
- 仕様の変更が必要になったら、仕様書の修正は別のコミットにする（06 §3）。
