# CLAUDE.md

このリポジトリで作業する Claude Code（および開発者）向けのガイド。

## プロジェクト概要

MarkdownExplorer は、快適なファイルエクスプローラと Markdown プレビューワを一体化した Windows デスクトップアプリ。コンセプトは「辿らずに、打って飛ぶ。開かずに、選んで読む。」

- 自前の索引（名前索引 + Markdown の本文索引）によるインクリメンタル検索で、階層をたどらずに目的のフォルダ・ファイルへ飛ぶ
- 使用実績で育つクイックアクセス（よく使う・最近使った・グループ分けできるピン）
- Markdown は選ぶだけでプレビューし、ダブルクリックで専用のビューワで読む。`.md` を関連付けて、単体の Markdown ビューワとしても使う。ビューワの編集モード（簡易編集）で、表示のまま文字を直し、段落を削除し、表の列を寄せて保存できる（本格的なエディタは持たない）
- 個人用のツール。常駐しない、管理者権限は不要、外部と通信しない（利用者が ON にしたときの更新の確認を除く。既定は OFF）、zip 展開で配布する

**現状（2026-12-08）:** M0（技術検証）、M1（索引・検索・クイックアクセス・設定画面〔索引〕・初回セットアップ）、M2（プレビューペイン・ビューワ・外部エディタ・単一インスタンスとコマンドライン・`.md` の関連付け）、M3（本文検索・ファイル操作・OS 標準の右クリックメニュー・検索の拡張・設定画面の完成・設定とピンのエクスポート／インポート）が終わり、それぞれマイルストーンのレビューを経て main にマージした（v1.0 の範囲の実装がそろった）。M4（使ってみての改善。2026-12-05 にユーザーが使ってみて出した要望: タブ・アイコン・画面のフォント・Markdown のスタイル・クイックアクセスの並びの安定・検索ボックスの候補表示・範囲「このフォルダ直下」など。05 §1・06 §7）も、マイルストーンのレビューを経て main にマージした。その後の 2 回目の要望（版を 0.9.0 にしてタイトルバーに出す・サイドバーのファイルはクリックで場所を出す・「ピン留め」の節を「クイックアクセス」にする・プレビューの表示切替のボタン。06 §7.6）も、レビューを経て main にマージした。3 回目の要望（検索ボックスの高さ・行の間・ドライブ／ネットワークのツリー。06 §7.7）も、要望ごとにレビューを経て main にマージした。4 回目の要望（ビューワの PDF 出力。用紙・文字の大きさ・画像のページ送りなどの設定と、設定を映したプレビュー。02 §7.6・06 §7.8）も、タスクごとのレビューと仕様のレビューを経て main にマージした。5 回目の要望（ビューワの簡易編集。編集モードと閲覧モードの切り替え、表示のまま文字を直す・段落などの削除・表の列の寄せ・ソースの編集、Ctrl+S で保存・元に戻す・離れるときの確かめ。02 §7.7・06 §7.9。01 §5.3 と D6 を、本格的なエディタは持たない形で改めた）も、技術検証（T9）・タスクごとのレビューと仕様のレビューを経て main にマージした（画面のタスク M4-54〜M4-56 は 1 つのコミットにした。07 §1 の 292。ユーザーが見直す論点）。0.9.0 を会社の PC で使って見つかった不具合（GAC の古い Newtonsoft.Json が読まれ、プレビューとビューワを用意できなかった。06 §7.10・07 §1 の 302）も、レビューを経て直し、main にマージした（M4-58）。同じ日の要望（親フォルダへ戻ると一覧が先頭に戻る。上のフォルダへ移ったら、来た道のフォルダを選んで見える位置にする。02 §5.1・06 §7.10）も、レビューを経て main にマージした（M4-59）。続く要望の、最近使ったにもフォルダだけ・ファイルだけを出す切り替え（02 §4.4・06 §7.10）も、レビューを経て main にマージした（M4-60）。もう 1 つの要望の自動更新（設定で ON にすると、起動時に GitHub の最新のリリースを確かめ、新しい版があれば聞いてから、更新用の exe で置き換えて再起動する。既定は OFF。リポジトリが非公開の間は何も出さない。02 §11・04 §10.1・06 §7.11）も、技術検証（T10）・仕様のレビュー・タスクごとのレビューを経て main にマージした（M4-61〜M4-67。M4-65〜M4-67 は 1 つのコミットにした。07 §1 の 311）。0.9.1 を会社の PC で使って出た 8 回目の要望（右クリックを Windows 11 風にする〔アプリのメニューをすぐ出し、OS 標準のメニューは「その他のオプションを確認」と Shift+右クリック。D4 を改めた〕・空いた所の右クリックの新規作成〔フォルダー・テキスト・Markdown〕・割り当てたドライブで使った場所をクイックアクセスにドライブの表記で出す〔app.db の版 4〕。06 §7.12・07 §1 の 313〜315）も、仕様のレビュー・タスクごとのレビューを経て main にマージした（M4-68〜M4-71）。9 回目の要望（独自 CSS を、スタイルのフォルダの `.css` から名前で選ぶ独自スタイルにした。ビューワのツールバーの [スタイル] からも切り替え、ひな形から追加して外部エディタで開き、フォルダを見張って保存したらすぐ反映する。M4 までの独自 CSS はフォルダと名前に移し替える。発端の「`.less` も使いたい」は、Markdown Preview Enhanced と本文のクラスが違って変換しても効かないので、ユーザーが見送った。02 §7.8・06 §7.13・07 §1 の 316〜321）も、仕様のレビュー・タスクごとのレビューを経て main にマージした（M4-72〜M4-76）。10 回目の要望（設定の索引のルートの入力欄に例を薄く出し、空の間は「追加」を押せなくする。続けて、除外ルールの対象とスタイルのフォルダの欄にも例を出す。03 §3・06 §7.14・07 §1 の 322・323）も、レビューを経て main にマージした（M4-77・M4-78）。11 回目の不具合（サイドバーのツリーで、行の文字の右の余白をクリックすると、メインペインは移るのに選択の色が前の行に残る。ビューワのファイルパネルも同じ。03 §4・06 §7.15）も、レビューを経て直し、main にマージした（M4-79）。結果は `docs/05-roadmap.md` §1、Claude の判断は `docs/07-decision-log.md` §1、ユーザーに頼む実機での確認は同 §3（06 の「状態」が「実機確認待ち」のタスク。M4 の分は #50〜#64。サイドバーのファイルのクリック〔M4-30〕は #50）、ユーザーの判断を待つ論点は同 §4。最初のリリースの版は 0.9.0 に決まった（07 §4 の 7。M4-29）。1.0.0 の前に決めるとよい論点は 07 §4 の 3（メモリの目標）・5・12 など（0.9.0 は試用の版。仕様書の「v1.0」は範囲の名前。01 §8）。M5（v1.1 以降。05 §1 の候補と、M4 の区切りで記録した技術的負債）は着手するときに分解する。リリースは頼まれたときに `release.ps1` で作る（最初のリリースは 0.9.0。タグ `v0.9.0`。2026-12-06。2 回目は 0.9.1。タグ `v0.9.1`。3 回目は 0.9.2。タグ `v0.9.2`。どちらも 2026-12-07）。

## 仕様書（実装の前に必ず読む）

| ファイル | 読むとき |
|---|---|
| `docs/README.md` | 最初に。壁打ちでの決定事項（D1〜D12）と、こちらから提案した仕様（要レビュー）の一覧 |
| `docs/01-requirements.md` | スコープ（v1.0／v1.1 以降／対象外）、動作環境、性能目標（§7.1）、信頼性・安全性（§7.2） |
| `docs/02-functional-spec.md` | 機能を実装するとき（索引、検索、クイックアクセス、エクスプローラ、プレビュー、ビューワ、関連付け、設定） |
| `docs/03-ui-spec.md` | 画面構成とキー操作 |
| `docs/04-architecture.md` | プロジェクト構成、内部設計（データ構造・SQL・WebView2 の構成・シェル連携）、保存データ、テスト方針 |
| `docs/05-roadmap.md` | マイルストーン（M0〜M5）、技術検証（T1〜T8。M4 の簡易編集の T9 と自動更新の T10 は §2 のリスクと `spikes/README.md`）、リスク、未決事項（Q1〜Q17）、見送った案 |
| `docs/06-tasks.md` | 作業に着手するとき。1 タスク = 1 コミットのタスク一覧、進め方（§1。タスクの流れ、マイルストーンの区切り、ユーザーがいない間の判断）、未決事項が必要になるタスク |
| `docs/07-decision-log.md` | ユーザーがいない間に Claude が下した判断、追加したライブラリ、ユーザーに頼む確認の記録。判断をしたら追記する |

- 決定事項（D1〜D12）は前提として扱う。制約にぶつかって変えたほうがよい場合は、根拠を示してユーザーに相談する。
- 未決事項（05 §3）と、README の「仕様に盛り込んだ提案（要レビュー）」は、推奨案（仕様書の「提案」）で実装し、`docs/07-decision-log.md` に記録する。仕様にない判断が必要になったときも同じ。ユーザーがあとでまとめて見直す（06 §1.3）。
- 技術検証の結果（数値・採否）、設計の変更、未決事項の結論は、同じターンで該当するドキュメントに反映する（ドキュメントとコードをずらさない）。
- ドキュメントは今のファイル名（番号付き）のまま更新する。新しく作るときは `docs/` に置き、`docs/README.md` の表に追加する。
- 仕様を追加・変更したとき、実装に着手する前、マイルストーンの区切りでは、サブエージェント `spec-reviewer`（`.claude/agents/spec-reviewer.md`。読み取り専用）で仕様書をレビューする。
- リポジトリの作業ルール（ビルド・規約・Git）は、この CLAUDE.md が正。

## ビルド・テスト・実行

```powershell
.\build.ps1                 # MarkdownExplorer.slnx を Debug でビルドし、単体テストを実行
.\build.ps1 Release         # Release でビルドし、単体テストを実行
.\build.ps1 -SkipTests      # 単体テストを省略
.\build.ps1 -Detailed       # 単体テストの出力を詳しくする（性能テストの測定値を表示する）
.\build.ps1 -SkipPerformanceTests  # 性能テスト（TestCategory が Performance）だけを省略する（PC の状態で時間の目標を測れないとき）

# 実行（.md を渡すとビューワ、フォルダを渡すとそのフォルダを開く。機能の実装後）
.\MarkdownExplorer\bin\Debug\MarkdownExplorer.exe [パス]
```

- 本体は旧形式（非 SDK 形式）の vbproj なので、`dotnet build` ではなく Visual Studio の MSBuild でビルドする。`build.ps1` が vswhere で環境内の最新の MSBuild を見つける。MSBuild や vstest.console.exe を直接呼ばず、`build.ps1` を使う。
- 単体テストは `MarkdownExplorer.Tests/MarkdownExplorer.Tests.vbproj` を `build.ps1` が実行する（Visual Studio 同梱の `vstest.console.exe`、64bit のプロセス。実行した件数は、画面の出力ではなく TRX の集計で確かめる）。
- Windows PowerShell 5.1 と PowerShell 7 のどちらでも動く。
- 技術検証のコード（`spikes/`。M0 などで作る検証用の小さなプログラム。M4 の T9・T10 を含む）は本体とは別扱いにする。本体のソリューションに含めず、`build.ps1` の対象外とし、Visual Studio の MSBuild（`build.ps1` と同じく vswhere で見つける）で直接ビルドしてよい。ビルドの方法は `spikes/README.md` に書く。
- ビルドが MSB3027 / MSB3021（exe がロックされてコピーできない）で失敗したら、起動中の `MarkdownExplorer.exe` が原因。コードの問題ではない。動作確認で自分が起動したものなら終了させ、そうでなければユーザーにアプリの終了を頼む。

## 開発の進め方

- タスクは 06 §1.1 の流れ（プラン → 実装 → ビルド・テスト → 差分のレビュー〔`code-reviewer`〕→ コミット）で進める。マイルストーンの区切りでは 06 §1.2 のレビュー（`milestone-reviewer`・`spec-reviewer`）を行う。ユーザーの確認を待たずに最後のタスクまで進め、判断は 06 §1.3 に従う。
- ソースコード（`.vb`・`.vbproj`・`.resx`・`.ps1` など）を変えたら、必ず `.\build.ps1` を実行し、エラーがなく単体テストが通ることを確かめてから完了とする。結果は報告に含める。警告が増えたら原因を調べる。`spikes/` だけを変えたときは、そのスパイクを直接ビルドして確かめる。
- Core の処理を追加・変更したら、単体テストを追加する（対象は 04 §13）。
- 画面を変えたら、アプリを起動して確認する（スクリーンショットで確かめ、キー操作は UI Automation などで送る）。
- アプリでの確認では、利用者の保存データ（`%LOCALAPPDATA%\MarkdownExplorer`。設定・索引・利用の記録）を書き換えない。Debug ビルドを、環境変数 `MDEXPLORER_DEBUG_DATA_DIR` に一時フォルダの絶対パスを入れて起動する（`docs/07-decision-log.md` §1 の 263。M4-00）。起動中の MarkdownExplorer があれば確かめない（引数が起動中のアプリに渡るため）。更新（02 §11）を確かめるときは、Debug ビルドで環境変数 `MDEXPLORER_DEBUG_UPDATE_URL` に `http://127.0.0.1:<port>/...` の偽のサーバーの URL を入れる（本物の GitHub にはつながない）。再起動まで確かめるときは、Debug の出力を一時フォルダに写してから起動する（更新がビルドの出力を置き換えないように。04 §13）。終わったら、本物の保存先のファイルの一覧・大きさ・更新日時が変わっていないことを確かめる。Release の exe は環境変数を読まず、本物の保存先を使うので、Release で時間を測るときは 07 §1 の 263 の一時的な変更をしてから起動する。
- 単体テストでは、実際の `%LOCALAPPDATA%\MarkdownExplorer` やユーザーのフォルダを読み書きしない。保存先とファイルシステムを差し替えられるようにし、一時フォルダを使う。
- `.md` の関連付け（HKCU のレジストリ）、OneDrive のファイルの状態、一時フォルダの外のファイルなど、ユーザーの環境を変える動作確認は実行しない。`docs/07-decision-log.md` §3 に積み、ユーザーにまとめて頼む。ファイル操作の動作確認は一時フォルダの中で行う。
- NuGet パッケージと同梱する JS ライブラリは、許容的なライセンス（MIT・BSD・Apache-2.0 など）で net48 か netstandard2.0 に対応していれば、承認なしで追加してよい。理由・ライセンスをコミットメッセージと `docs/07-decision-log.md` §2 に、ライセンス表記を `THIRDPARTY-NOTICES.txt` に書く。それ以外はユーザーに確認する。

## 技術スタックと制約

| 区分 | 内容 |
|---|---|
| 言語・UI | VB.NET / Windows Forms |
| ランタイム | .NET Framework 4.8。64bit で実行する |
| プロジェクト形式 | 本体は旧形式の vbproj（ToolsVersion 15.0）、ソリューションは `.slnx`。NuGet は PackageReference で管理する |
| Markdown | Markdig → HtmlSanitizer → WebView2。highlight.js・Mermaid・KaTeX・CSS は同梱し、オフラインで動かす |
| データ | SQLite（FTS5 + trigram が必須。パッケージは `Microsoft.Data.Sqlite` 10.x。11.0 以降は net48 で使えない。技術検証 T4）、設定は JSON（`Newtonsoft.Json` 13.0.1。M1-07） |
| Windows 連携 | P/Invoke（`FindFirstFileExW`、`SHGetFileInfo`、`ShellExecuteEx` など）、COM（`IContextMenu`、`IPreviewHandler`、`IFileOperation`、`IShellLink`） |

- .NET Framework 4.8 は意図して選んだもの。.NET 10・C#・WPF への移行は、具体的な制約にぶつかるまで提案しない（05 §4）。
- NuGet パッケージは net48 か netstandard2.0 に対応しているものを選ぶ。
- .NET Framework の exe は、既定で「32bit 優先」になる。64bit で動かすため、vbproj の各構成に `<Prefer32Bit>false</Prefer32Bit>` を書いている。消さないこと（`release.ps1` が exe を確認し、32bit ならリリースを中止する）。
- `Newtonsoft.Json` は 13.x の最も古い 13.0.1 を参照し、上げない。13.x はどれもアセンブリのバージョンが 13.0.0.0 で、.NET Framework は GAC から先に探すので、GAC に古い 13.x がある PC では同梱の DLL の代わりにそちらが読まれ、新しい版にしかないメソッドで落ちる（0.9.0 で、会社の PC のプレビューとビューワが動かなかった。07 §1 の 302）。単体テスト（`EnvironmentTests`）が版を見張る。ほかの NuGet パッケージも、版を上げてもアセンブリのバージョンが変わらないものは同じ注意が要る。
- モニターごとの DPI（PerMonitorV2）は `App.config` の `DpiAwareness` で、Windows 10 との互換性（`supportedOS`）と長いパス（`longPathAware`）は `app.manifest` で有効にする（04 §1。M1-01・M1-01a）。
- 単一インスタンスは VB のアプリケーションフレームワーク（`My.Application` の `IsSingleInstance`・`StartupNextInstance`）で実現する。

## プロジェクト構成

| パス | 内容 |
|---|---|
| `MarkdownExplorer.slnx` | ソリューション |
| `MarkdownExplorer/` | 本体（WinForms / 旧形式 vbproj / net48）。エントリポイントは `My.MyApplication` → `App\HostForm`（常に非表示のメインフォーム。04 §10。起動の引数で `UI\Explorer\ExplorerForm` か `UI\Viewer\ViewerForm` を開く）。`App/`（起動・サービスの組み立て・WebView2 の共有の環境・自動更新の段取りと更新中の印・独自スタイルの一覧と見張り）、`UI/Explorer|Viewer|Settings|Update|Controls/`、`Platform/`（P/Invoke・COM・OS の実装）、`Assets/web/`（WebView2 のページ・CSS・同梱の JS） |
| `MarkdownExplorer.Core/` | UI に依存しないロジック（VB / netstandard2.0 / SDK 形式）。`Index/`（名前索引・スキャン・変更監視・索引のサービス）、`Search/`、`FullText/`（本文索引。SQLite FTS5・`fulltext.db`）、`QuickAccess/`、`Rules/`（除外ルール）、`Settings/`、`FileSystem/`（列挙・場所の確かめ・読み込みの関所など）、`Storage/`、`Logging/`、`Documents/`（文字コード・Markdown の変換・サニタイズ・ページとのやり取り）、`Preview/`、`Viewer/`、`Startup/`（起動の引数・関連付け・ウィンドウの題）、`Tabs/`（タブの帯の幅の計算）、`Export/`（PDF 出力の CSS・用紙・プレビューの配置）、`Editing/`（簡易編集。ソースとの対応・打った文字の書き方・編集の状態と元に戻す・ブロックの削除・表の操作・読み書き）、`Update/`（自動更新。リリースの読み取り・版の比べ方・zip の確かめと展開・引数の組み立て） |
| `MarkdownExplorer.Updater/` | 自動更新の更新用の exe（VB / net48 / WinExe / SDK 形式。04 §10.1。M4-63）。ほかの DLL に依存しない（引数の組み立ては Core の `Update\CommandLineText.vb` をリンクして共有する）。本体の vbproj の `ProjectReference`（参照はしない）で本体の出力にコピーされ、配布 zip に入る |
| `MarkdownExplorer.Tests/` | Core の単体テスト・性能テスト（VB / net48。MSTest）。ソリューションに入っている。更新用の exe の置き換えの処理も、プロジェクトを参照して確かめる |
| `docs/` | 仕様書 |
| `spikes/` | 技術検証のコード（M0 などで作る）。本体のソリューションに含めず、`build.ps1` の対象外 |
| `build.ps1` | ビルドと単体テスト |
| `release.ps1` | GitHub リリースの作成 |
| `tools/icon/` | アプリのアイコン（`MarkdownExplorer/AppIcon.ico`）と文書のアイコン（`MarkdownExplorer/Assets/MarkdownDocument.ico`）を描くスクリプト（`make-icon.ps1`。M4。ソリューションの外） |

構成の決まり（04 §3）:

- `MarkdownExplorer.Tests/` の名前と場所は、`build.ps1` が前提にしている
- ファイル列挙や変更監視などの OS に依存する部分は、Core にインターフェイスを置き、実装は本体の `Platform/` に置く（テストでは偽物を差し込む）
- COM interop は C# のライブラリに分けず、VB で `Platform/` に書く（05 §3 の Q7。技術検証 T5・T6）

## 実装で守ること（要件から）

- **UI スレッドで I/O をしない。** NAS の切断・アクセス拒否・タイムアウトがあっても画面を固めない（01 §7.2）。スキャン・索引の読み書き・プレビューの読み込みはバックグラウンドで行い、キャンセルできるようにする。UI スレッドでしか扱えない処理（WebView2 のイベント、右クリックメニュー、プレビューハンドラ）の扱いは 04 §14 に従う。
- **ユーザーが操作したとき以外に、ファイルを変更・削除しない。** 削除は既定でごみ箱へ移す。
- **OneDrive 等の「クラウドのみ」のファイルを勝手にダウンロードさせない。** 索引・プレビュー・本文索引で中身を読む前に、属性で判定する（04 §9）。
- **Markdown 内のスクリプトは実行しない。** サニタイズ + CSP + 遷移の制御で守る（04 §7）。
- **外部と通信しない。** 例外は Markdown 内の外部画像を設定に従って読み込むことと、利用者が ON にしたとき・押したときの更新の確認とダウンロード（GitHub。既定は OFF。02 §11・01 §7.2）だけ（WebView2 のランタイムが自分でつなぐ 1 本は、アプリから止められないので受け入れている。07 §1 の 1）。
- 260 文字を超える長いパスを前提にする。Win32 API は Unicode（`W`）版を使う。ファイル I/O は `\\?\`（UNC は `\\?\UNC\`）を付けて呼ぶ（04 §4.3）。シェル API（アイコン、右クリックメニュー、`ShellExecuteEx`、`IFileOperation` など）には `\\?\` を付けずにそのままのパスを渡す（付けると失敗する。技術検証 T5。01 §7.3・04 §9）。
- 保存データは `%LOCALAPPDATA%\MarkdownExplorer\` に置く（04 §11）。WebView2 のユーザーデータもここに置く（exe の隣に作らせない）。
- 例外を握りつぶさない。想定内のエラー（アクセス拒否、ファイルなし、切断、タイムアウト）はログに残してスキップする（04 §12）。
- 性能目標（01 §7.1）を意識する。索引・検索の処理を変えたら、合成データ（100 万件）の性能テストで確かめる（時間の目標は `.\build.ps1 Release` で確かめる。Debug では目標の 5 倍までしか見ない。04 §13）。

## VB の書き方

- `Option Strict On`・`Option Explicit On`・`Option Infer Off` にする（vbproj で設定する。プロジェクトを追加するときも同じ）。
- 変数の宣言（`Dim`・`Using`・`For`・`For Each`）には `As` で型を書く。ラムダの引数は省略してよい。
- `New` で作るときは `Dim names As New List(Of String)` のように書く（型を 2 回書かない）。
- `ReadOnly` などのキーワードと同じ名前のメンバーは、`Me.ReadOnly` のように書く。

## WinForms: デザイナとコードを分ける

画面はデザイナで変更されることがある。デザイナで開ける状態を保つ。

- コントロールの配置・サイズ・Anchor/Dock・色・フォント・表示文字列は、`.Designer.vb`（`InitializeComponent`）に置く。`.vb` にはイベント処理と表示のロジックだけを書き、処理の本体は Core に書く。
- 実行時にコントロールを `New` して配置しない（データによって数が変わるものは除く）。
- `.Designer.vb` を手で編集するときは、デザイナが生成する書き方に合わせる（`Me.` 修飾、`SuspendLayout`/`ResumeLayout`、`Friend WithEvents` のフィールドはクラスの末尾）。ループ・条件分岐・独自メソッドの呼び出しは入れない。
- `.Designer.vb` の `Dispose` から `.vb` 側のフィールドを参照しない（デザイナが壊れる）。解放は `FormClosed` などで行う。
- 画面に出すフォームの `AutoScaleMode` は `Dpi`（`AutoScaleDimensions` は 96）にする。`Font` だと PerMonitorV2 で起動したときに配置が広がらない。`ListView` の列の幅と `SplitContainer` の分割の位置は WinForms が DPI に合わせないので、コードで合わせる（04 §1。M1-01b）。
- フォームやユーザーコントロールを追加するときは `.vb`・`.Designer.vb`・`.resx` をそろえ、vbproj の `SubType` と `DependentUpon` を設定する。
- `My Project/` の `*.Designer.vb` は自動生成なので、手で編集しない。例外として、アプリケーションフレームワークの設定（単一インスタンス、シャットダウン モードなど）は、`Application.myapp` と `Application.Designer.vb` を、Visual Studio のプロジェクトデザイナが生成するのと同じ内容にそろえて編集してよい（05 §3 の Q14）。`Application.myapp` で表せない内容は書かない（プロジェクトのプロパティを開くと生成し直され、消えるため）。

## バージョンとリリース

- セマンティックバージョニング。バージョンの正は `MarkdownExplorer/My Project/AssemblyInfo.vb`。`AssemblyVersion` と `AssemblyFileVersion` を同じ `X.Y.Z.0` にそろえる（`release.ps1` が確認する）。Core などのプロジェクトを足したら、そちらも同時に上げる（Core と更新用の exe〔`MarkdownExplorer.Updater`〕の vbproj の `Version`・`AssemblyVersion`・`FileVersion`。`release.ps1` は更新用の exe の版も確かめる）。
- 今の版は `0.9.2.0`（3 回目のリリースの版。右クリックの作り直し・新規作成・クイックアクセスの表記を入れた。2026-12-07 にユーザーが決めた。最初のリリースは 0.9.0、2 回目は 0.9.1。07 §4 の 7）。版はエクスプローラ・ビューワのウィンドウの題にも出る（先頭 3 つ。Core の `AppTitle`。03 §4）。次の版の番号はユーザーに確認する。
- リリースはユーザーに頼まれたときに作る。`release.ps1` が、Release のビルドと単体テスト → exe の確認（バージョン、64bit）→ zip 化 → push → タグ `vX.Y.Z` → `gh release create` を行う。手順を手で再現しない。

```powershell
.\release.ps1 -NotesFile release-notes-vX.Y.Z.md            # リリースを作成する
.\release.ps1 -NotesFile release-notes-vX.Y.Z.md -DryRun     # zip の作成までを検証する（dist\ に残る）
.\release.ps1 -NotesFile release-notes-vX.Y.Z.md -SkipPerformanceTests  # 性能テストだけを省略する（ユーザーが認めたときだけ。07 §1 の 312）
```

- 前提: `main` ブランチにいて、作業ツリーがクリーンで、リモート `origin` が設定済みで、gh にログイン済みで、同じタグがないこと。`-DryRun` ではこれらを警告にとどめる。
- 配布 zip（`dist\MarkdownExplorer-vX.Y.Z-win-x64.zip`）には、`MarkdownExplorer\bin\Release` の中身を pdb と XML ドキュメントを除いてすべて入れる。実行に必要なもの（NuGet の DLL、`runtimes\` のネイティブ DLL、`Assets\web` など）は出力フォルダにコピーされるように設定し、不要なものは出力しない。
- サードパーティの DLL や JS（Markdig、WebView2、highlight.js、Mermaid、KaTeX など）を同梱したら、リポジトリのルートの `THIRDPARTY-NOTICES.txt` にライセンス表記を追加する。`release.ps1` が zip に入れる（サードパーティの DLL があるのにこのファイルがなければ、リリースを中止する）。
- リリースノートは日本語で、ツールを使う人向けに書く（ダウンロードと起動の手順、主な機能・変更点）。ルートに一時ファイル `release-notes-vX.Y.Z.md` を作って `-NotesFile` で渡す（.gitignore 済み）。
- `release.ps1` は、このリポジトリの中の exe から起動している MarkdownExplorer を終了させてからビルドする。
- GitHub のリモートは `origin`（https://github.com/tajiriy/MarkdownExplorer 。プライベート。2026-12-06 に作った）。`release.ps1` が main とタグを push する。

## Git

- 実装はマイルストーンごとのブランチ（`m0-spikes` のように `mN-<短い名前>`）で行う。マイルストーンのレビュー（06 §1.2）が終わったら、Claude が main にマージする（`--no-ff`）。それ以外のブランチの切り方とマージはユーザーの指示に従う。リリース（`release.ps1`）は `main` から作る。
- 実装とドキュメントのコミットは、06 §1 の流れで Claude が行う。それ以外のコミットはユーザーに頼まれたときに行う。論理的に独立した変更ごとに分ける。
- 実装のコミットは `docs/06-tasks.md` のタスク単位で作り、メッセージの 1 行目を「ID: 要約」にする（進め方は 06 §1）。
- コミットメッセージは日本語。1 行目に短い要約を書き、必要なら空行の後に理由を書く。
- `bin/`・`obj/`・`.vs/`・`dist/`・`release-notes-*.md` は .gitignore 済み。

## ファイルのエンコーディングと改行

- 改行は CRLF（`.gitattributes` で統一している。`.sh` だけ LF）。
- `.vb` など Visual Studio のファイルは BOM 付き UTF-8（`.vbproj` は BOM なし）。既存のファイルに合わせる。
- `.ps1` は BOM 付き UTF-8。BOM がないと Windows PowerShell 5.1 が日本語を Shift-JIS として読み、構文エラーになる。
- `.md` は UTF-8（BOM なし）。

## 言語

ユーザーとのやり取り、ドキュメント、コードのコメント、画面の表示文字列は日本語にする。
