# CLAUDE.md

このリポジトリで作業する Claude Code（および開発者）向けのガイド。

## プロジェクト概要

MarkdownExplorer は、快適なファイルエクスプローラと Markdown プレビューワを一体化した Windows デスクトップアプリ。コンセプトは「辿らずに、打って飛ぶ。開かずに、選んで読む。」

- 自前の索引（名前索引 + Markdown の本文索引）によるインクリメンタル検索で、階層をたどらずに目的のフォルダ・ファイルへ飛ぶ
- 使用実績で育つクイックアクセス（よく使う・最近使った・グループ分けできるピン）
- Markdown は選ぶだけでプレビューし、ダブルクリックで専用のビューワで読む。`.md` を関連付けて、単体の Markdown ビューワとしても使う。ビューワの編集モード（簡易編集）で、表示のまま文字を直し、段落・行・項目を削除したり足したりし、表の列を寄せ、図（Mermaid）をソースと並べて直して保存できる（本格的なエディタは持たない）
- 個人用のツール。常駐しない、管理者権限は不要、外部と通信しない（利用者が ON にしたときの更新の確認を除く。既定は OFF）、zip 展開で配布する

**現状（2026-12-24）:** M0〜M3（v1.0 の範囲）と M4（使ってみての改善。46 回目の要望〔アドレスバーをクリックしてもパスが出ない不具合。M4-381〜M4-383〕まで）を終え、それぞれレビューを経て main にマージした。今の版は 0.9.24（25 回目のリリース。2026-12-24）。要望ごとの中身は `docs/05-roadmap.md` §1 の M4 の表、終えたタスクは `docs/06-tasks-archive.md`、Claude の判断は `docs/07-decision-log.md` §1（382 までは `docs/07-decision-log-archive.md`）、ユーザーに頼む実機での確認は 07 §3、ユーザーの判断を待つ論点は 07 §4。07 §4 で残る論点は 9・14・15〜22・24（0.9.x は試用の版。仕様書の「v1.0」は範囲の名前。01 §8）。M5（v1.1 以降。05 §1 の候補と、M4 の区切りで記録した技術的負債）は着手するときに分解する。この段落は短く保つ（要望を終えたら、最後の要望と日付と版だけを書き換える。経緯は 05 §1 と git log にある）。

## 仕様書（実装の前に必ず読む）

| ファイル | 読むとき |
|---|---|
| `docs/README.md` | 最初に。壁打ちでの決定事項（D1〜D12）と、こちらから提案した仕様（要レビュー）の一覧 |
| `docs/01-requirements.md` | スコープ（v1.0／v1.1 以降／対象外）、動作環境、性能目標（§7.1）、信頼性・安全性（§7.2） |
| `docs/02-functional-spec.md` | 機能を実装するとき（索引、検索、クイックアクセス、エクスプローラ、プレビュー、ビューワ、関連付け、設定） |
| `docs/03-ui-spec.md` | 画面構成とキー操作 |
| `docs/04-architecture.md` | プロジェクト構成、内部設計（データ構造・SQL・WebView2 の構成・シェル連携）、保存データ、テスト方針 |
| `docs/05-roadmap.md` | マイルストーン（M0〜M5）、技術検証（T1〜T8。M4 の簡易編集の T9・自動更新の T10・zip の T11 は §2 のリスクと `spikes/README.md`）、リスク、未決事項（Q1〜Q17）、見送った案 |
| `docs/06-tasks.md` | 作業に着手するとき。1 タスク = 1 コミットのタスク一覧、進め方（§1。タスクの流れ、マイルストーンの区切り、ユーザーがいない間の判断）。終えたタスク（リリースのたびに移す。移した範囲は 06 §7 の冒頭）は `docs/06-tasks-archive.md` |
| `docs/07-decision-log.md` | ユーザーに見直してほしい判断（書く範囲は §1 の冒頭）、追加したライブラリ、ユーザーに頼む確認の記録。判断の 1〜382 は `docs/07-decision-log-archive.md` |
| `docs/08-app-checks.md` | 画面を変えたタスクで、アプリを起動して確かめるとき（守ること、道具の使い方、効く操作の送り方、作業の環境の注意） |
| `docs/09-review-2026-12.md` | 全体レビュー（2026-12。44 回目の要望）の指摘と対応の経緯を調べるとき、M5 の候補（§8）を分解するとき。指摘（ID・場所・起きること・直し方）と対応。Grep で指摘の ID を探して、その行だけを読む |

- 決定事項（D1〜D12）は前提として扱う。制約にぶつかって変えたほうがよい場合は、根拠を示してユーザーに相談する。
- 未決事項（05 §3）と、README の「仕様に盛り込んだ提案（要レビュー）」は、推奨案（仕様書の「提案」）で実装し、`docs/07-decision-log.md` §1 に記録する。仕様にない判断が必要になったときは、ユーザーに見直してほしいものだけを §1 に書き（範囲は §1 の冒頭）、実装の細部はコミットメッセージに書く（06 §1.3）。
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
.\build.ps1 -SkipPerformanceTests  # 性能テスト（TestCategory が Performance）だけを省略する（タスクごとのビルドの既定。06 §1.1 の 4）
.\build.ps1 -LockedRestore  # NuGet をロックファイルのとおりに復元する（ずれていれば失敗する。release.ps1 が付ける）

# 実行（.md を渡すとビューワ、フォルダを渡すとそのフォルダを開く。機能の実装後）
.\MarkdownExplorer\bin\Debug\MarkdownExplorer.exe [パス]
```

- 本体は旧形式（非 SDK 形式）の vbproj なので、`dotnet build` ではなく Visual Studio の MSBuild でビルドする。`build.ps1` が vswhere で環境内の最新の MSBuild を見つける。MSBuild や vstest.console.exe を直接呼ばず、`build.ps1` を使う。
- 単体テストは `MarkdownExplorer.Tests/MarkdownExplorer.Tests.vbproj` を `build.ps1` が実行する（Visual Studio 同梱の `vstest.console.exe`、64bit のプロセス。実行した件数は、画面の出力ではなく TRX の集計で確かめる）。
- `build.ps1` は、最後にビルドの警告の件数と、単体テストのスキップの件数（「スキップ n 件」と、機械で読む `MDX-SKIPPED=n`）を出す。どちらも 0 でなければ原因を調べる（`release.ps1` は、スキップがあれば中止する）。
- NuGet は、`nuget.config`（復元元は nuget.org だけ）と `Directory.Build.props`（ロックファイル、脆弱性の警告 NU1901〜NU1904 をエラーにする、Release の pdb に作業のパスを残さない）で固定している。各プロジェクトの `packages.lock.json` はコミットする。パッケージを足す・上げるときは、ふつうにビルドしてロックファイルを更新し、同じコミットに入れる。NU1901〜NU1904 で止まったら（使っている部品に新しい脆弱性の知らせが出た）、直った版へ上げる。すぐ上げられないときは、部品と理由を 07 §2 に書き、`Directory.Build.props` の `NuGetAuditSuppress` でその知らせだけを外す（`NuGetAudit` を丸ごと切らない）。
- Windows PowerShell 5.1 と PowerShell 7 のどちらでも動く。
- 技術検証のコード（`spikes/`。M0 などで作る検証用の小さなプログラム。M4 の T9〜T11 を含む）は本体とは別扱いにする。本体のソリューションに含めず、`build.ps1` の対象外とし、Visual Studio の MSBuild（`build.ps1` と同じく vswhere で見つける）で直接ビルドしてよい。ビルドの方法は `spikes/README.md` に書く。
- ビルドが MSB3027 / MSB3021（exe がロックされてコピーできない）で失敗したら、起動中の `MarkdownExplorer.exe` が原因。コードの問題ではない。動作確認で自分が起動したものなら終了させ、そうでなければユーザーにアプリの終了を頼む。

## 開発の進め方

- タスクは 06 §1.1 の流れ（プラン → 実装 → ビルド・テスト → 差分のレビュー〔`code-reviewer`。スレッド・ファイル操作・COM・保存データなどに触れるタスクだけ。ほかは要望の終わりにまとめて〕→ コミット）で進める。要望の区切りでは 06 §1.4、マイルストーンの区切りでは 06 §1.2 のレビュー（`milestone-reviewer`・`spec-reviewer`）を行う。ユーザーの確認を待たずに最後のタスクまで進め、判断は 06 §1.3 に従う。要望ごとに新しい会話で始める。
- 大きな文書（仕様書・06・07 とそのアーカイブ）は全体を読まず、Grep で探して Read の offset と limit で要る範囲だけを読む。サブエージェントに頼むときは、要る記述をプロンプトに入れて渡し、読み直させない。
- ソースコード（`.vb`・`.vbproj`・`.resx`・`.ps1` など）を変えたら、必ず `.\build.ps1 -SkipPerformanceTests` を実行し（索引・検索を変えたときは性能テストも。要望の区切りでは `.\build.ps1 Release` で、性能テストを含めて。06 §1.1 の 4・§1.4 の 3）、エラーがなく単体テストが通ることを確かめてから完了とする。結果は報告に含める。警告が増えたら原因を調べる。`spikes/` だけを変えたときは、そのスパイクを直接ビルドして確かめる。
- Core の処理を追加・変更したら、単体テストを追加する（対象は 04 §13）。
- 画面を変えたら、アプリを起動して確認する。手引き（守ること・効くやり方・注意）は `docs/08-app-checks.md`、道具は `tools/appcheck/AppCheck.psm1`（`Invoke-AppCheck` で起動から後始末までを囲む）。確認で新しく分かったことは、メモリではなく 08 に足す（ユーザーが読めるように）。
- アプリでの確認では、利用者の保存データ（`%LOCALAPPDATA%\MarkdownExplorer`。設定・索引・利用の記録）を書き換えない。Debug ビルドを、環境変数 `MDEXPLORER_DEBUG_DATA_DIR` に一時フォルダの絶対パスを入れて起動する（`docs/07-decision-log.md` §1 の 263。M4-00）。利用者のアプリ（Release）は起動したままでよい（Debug は単一インスタンスの見分けが違い、並べて起動できる。M4-197）。同じ見分けの MarkdownExplorer（ほかの Debug など）が起動していれば確かめない（引数がそちらに渡るため。道具が見分けて断る）。更新（02 §11）を確かめるときは、Debug ビルドで環境変数 `MDEXPLORER_DEBUG_UPDATE_URL` に `http://127.0.0.1:<port>/...` の偽のサーバーの URL を入れる（本物の GitHub にはつながない）。再起動まで確かめるときは、Debug の出力を一時フォルダに写してから起動する（更新がビルドの出力を置き換えないように。04 §13）。終わったら、本物の保存先のファイルの一覧・大きさ・更新日時が変わっていないことを確かめる（利用者のアプリが起動中なら比べられないので、アプリが確認用の保存先の印を取ったことで代える。道具がする。08 §1）。Release の exe は環境変数を読まず、本物の保存先を使うので、Release で時間を測るときは 07 §1 の 263 の一時的な変更をしてから起動し、利用者のアプリを閉じてもらう（計測用の Release は利用者のアプリと同じ見分けなので、引数がそちらに渡る。道具は Release を扱わないので見張らない）。診断のコマンド（`--diag-…`）とメモリの性能テストは別で、利用者のアプリを閉じなくてよい（単一インスタンスの判定を通さない。04 §10。M4-378。`.\build.ps1 Release` と `release.ps1` は、利用者のアプリが起動したままで走らせてよい）。
- 単体テストでは、実際の `%LOCALAPPDATA%\MarkdownExplorer` やユーザーのフォルダを読み書きしない。保存先とファイルシステムを差し替えられるようにし、一時フォルダを使う。
- Debug 用の環境変数（`MDEXPLORER_DEBUG_*`）を読むコードと、その名前の定数は、`#If DEBUG Then` の中にだけ書く（Release の exe は読まない）。`#If DEBUG` の外で `Environment.GetEnvironmentVariable` を使うときは、見張りのテスト（`RepositoryGuardTests` の `AllowedEnvironmentReads`）の一覧に足す。
- `.md` の関連付け（HKCU のレジストリ）、OneDrive のファイルの状態、一時フォルダの外のファイルなど、ユーザーの環境を変える動作確認は実行しない。`docs/07-decision-log.md` §3 に積み、ユーザーにまとめて頼む。ファイル操作の動作確認は一時フォルダの中で行う。
- NuGet パッケージと同梱する JS ライブラリは、許容的なライセンス（MIT・BSD・Apache-2.0 など）で net48 か netstandard2.0 に対応していれば、承認なしで追加してよい。理由・ライセンスをコミットメッセージと `docs/07-decision-log.md` §2 に、ライセンス表記を `THIRDPARTY-NOTICES.txt` に書く。それ以外はユーザーに確認する。足す・上げるときは、公開から日の浅い版を避け（目安は 2 週間。07 §2 の M2-17・§1 の 476）、取り込みの前にサブエージェント `malware-checker`（`.claude/agents/malware-checker.md`。読み取り専用）で実物（公式のハッシュ・署名・中身の差）を確かめる。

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
- モニターごとの DPI（PerMonitorV2）は `App.config` の `DpiAwareness` で。WinForms の DPI の変化の処理が働くように、`ApplicationEvents.vb` の `MyApplication` の共有コンストラクタで、視覚スタイルを先に有効にしている（**消さないこと**。消すと、拡大率の違うモニターで中身が主のモニターの大きさのまま出る。見張りのテストがある）。「システム」（OS に任せる）には替えない（拡大率の違うモニターで、Office のプレビューが切れる。2026-12-23 に確かめて、ユーザーが決めた。04 §1・07 §1 の 490）。Windows 10 との互換性（`supportedOS`）と長いパス（`longPathAware`）は `app.manifest` で有効にする（04 §1。M1-01・M1-01a）。
- 単一インスタンスは VB のアプリケーションフレームワーク（`My.Application` の `IsSingleInstance`・`StartupNextInstance`）で実現する。

## プロジェクト構成

| パス | 内容 |
|---|---|
| `MarkdownExplorer.slnx` | ソリューション |
| `MarkdownExplorer/` | 本体（WinForms / 旧形式 vbproj / net48）。エントリポイントは `My.MyApplication` → `App\HostForm`（常に非表示のメインフォーム。04 §10。起動の引数で `UI\Explorer\ExplorerForm` か `UI\Viewer\ViewerForm` を開く）。`App/`（起動・サービスの組み立て・WebView2 の共有の環境・自動更新の段取りと更新中の印・独自スタイルの一覧と見張り）、`UI/Explorer|Viewer|Settings|Update|Controls/`、`Platform/`（P/Invoke・COM・OS の実装）、`Assets/web/`（WebView2 のページ・CSS・同梱の JS） |
| `MarkdownExplorer.Core/` | UI に依存しないロジック（VB / netstandard2.0 / SDK 形式）。`Index/`（名前索引・スキャン・変更監視・索引のサービス）、`Search/`、`FullText/`（本文索引。SQLite FTS5・`fulltext.db`）、`QuickAccess/`、`Rules/`（除外ルール）、`Settings/`、`FileSystem/`（列挙・場所の確かめ・読み込みの関所など）、`Storage/`、`Logging/`、`Notices/`（ステータスバーの知らせの持ち主と札）、`Documents/`（文字コード・Markdown の変換・サニタイズ・ページとのやり取り）、`Preview/`、`Viewer/`、`Startup/`（起動の引数・関連付け・ウィンドウの題）、`Tabs/`（タブ・ペインの状態と履歴の規則・タブの帯の幅の計算）、`Export/`（PDF 出力の CSS・用紙・プレビューの配置）、`Editing/`（簡易編集。ソースとの対応・打った文字の書き方・編集の状態と元に戻す・ブロックの削除と足し・段落の中の行・表の操作・図のソース・右クリックの足す項目・読み書き）、`Update/`（自動更新。リリースの読み取り・版の比べ方・zip の確かめと展開・引数の組み立て・配布フォルダの zip の選び方と `.sha256`）、`Archives/`（zip。zip の中のパスの形・目録の読み取り・取り出しと置き場・すべて展開とコピー・圧縮・中の書き直しと貼り付けの計画・CRC-32。04 §15） |
| `MarkdownExplorer.Updater/` | 自動更新の更新用の exe（VB / net48 / WinExe / SDK 形式。04 §10.1。M4-63）。ほかの DLL に依存しない（引数の組み立ては Core の `Update\CommandLineText.vb` をリンクして共有する）。本体の vbproj の `ProjectReference`（参照はしない）で本体の出力にコピーされ、配布 zip に入る |
| `MarkdownExplorer.Tests/` | Core の単体テスト・性能テスト（VB / net48。MSTest）。ソリューションに入っている。更新用の exe の置き換えの処理も、プロジェクトを参照して確かめる。`Guards/` は、リポジトリの決まりの見張り（64bit の設定、`AutoScaleMode`、Debug 用の環境変数、`.vb` の BOM、ライセンス表記、同梱の JS・CSS のハッシュの台帳 `TestData/web-lib-hashes.txt`） |
| `nuget.config`・`Directory.Build.props` | NuGet の復元元・ロックファイル・脆弱性の警告、Release の pdb のパス（全プロジェクトに効く。`spikes/` は `spikes/Directory.Build.props` で外している） |
| `docs/` | 仕様書 |
| `spikes/` | 技術検証のコード（M0 などで作る）。本体のソリューションに含めず、`build.ps1` の対象外 |
| `build.ps1` | ビルドと単体テスト |
| `release.ps1` | GitHub リリースの作成 |
| `tools/icon/` | アプリのアイコン（`MarkdownExplorer/AppIcon.ico`）と文書のアイコン（`MarkdownExplorer/Assets/MarkdownDocument.ico`）を描くスクリプト（`make-icon.ps1`。M4。ソリューションの外） |
| `tools/set-version.ps1` | 版を上げるスクリプト（`-Version X.Y.Z`。`AssemblyInfo.vb` と、Core・更新用の exe の vbproj の 7 行をまとめて書き換える。版を渡さなければ、今の値を並べるだけ。M4-362） |
| `tools/appcheck/` | アプリでの確認の道具（`AppCheck.psm1` が入口。中身は `lib\` の `.ps1` と `lib\cs\` の C#）、見本（`Sample-Check.ps1`）、エクスプローラの主な動きの確かめ（`Check-Explorer.ps1`。ExplorerForm を変えたら `-Only '@core'`、要望の終わりに全部）、拡大率の変わり目の確かめ（`Check-Dpi.ps1`）、起動の流れの確かめ（`Check-Launch.ps1`。診断のコマンドと 2 つ目の起動）。使い方は `docs/08-app-checks.md`。ソリューションの外 |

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
- `Async` の関数の例外フィルター（`Catch ... When`）では、例外・引数・フィールドだけを見て、`Await` の前に入れたローカル変数を読まない。Release のビルドではフィルターでだけ読む変数が状態機械に残らず、再開した後は空になる（Debug では気づけない。単体テスト `AsyncFilterTests` が Release で見張る。07 §1 の 333）。ローカル変数で決めることは、`End Try` の後に移す。

## WinForms: デザイナとコードを分ける

画面はデザイナで変更されることがある。デザイナで開ける状態を保つ。

- コントロールの配置・サイズ・Anchor/Dock・色・フォント・表示文字列は、`.Designer.vb`（`InitializeComponent`）に置く。`.vb` にはイベント処理と表示のロジックだけを書き、処理の本体は Core に書く。
- 実行時にコントロールを `New` して配置しない（データによって数が変わるものは除く）。
- `.Designer.vb` を手で編集するときは、デザイナが生成する書き方に合わせる（`Me.` 修飾、`SuspendLayout`/`ResumeLayout`、`Friend WithEvents` のフィールドはクラスの末尾）。ループ・条件分岐・独自メソッドの呼び出しは入れない。
- `.Designer.vb` の `Dispose` から `.vb` 側のフィールドを参照しない（デザイナが壊れる）。解放は `FormClosed` などで行う。
- 画面に出すフォームの `AutoScaleMode` は `Dpi`（`AutoScaleDimensions` は 96）にする。`Font` だと、拡大率 150% で起動したときに配置が広がらない。`ListView` の列の幅と `SplitContainer` の分割の位置は WinForms が DPI に合わせないので、起動のときと DPI が変わったとき（`DpiChanged`）にコードで合わせる（96 DPI での値で持つ）。アイコンの大きさなど、システムの DPI で決まる値（`SystemInformation.SmallIconSize` など）は直接使わず、窓の DPI で決める。画素の固定値は使わない（`LogicalToDeviceUnits`）（04 §1。M1-01b・M4-369）。
- DPI の変わり目（04 §1 の「DPI の変わり目の手当て」。M4-370・M4-371）: 画面に出すフォームは、`Load` で、窓を動かす前に `DpiHandles.SyncToMonitor(Me)` を呼ぶ（見張りのテストがある）。指定したフォント（デザイナやコードで入れたフォント）は「フォームの DPI での大きさ」で持つ。コードで出すメニューは `UiFonts.AddMenu` に入れる。持ち主の上に置く窓は `DpiHandles.PlaceAcrossMonitors` で置く。自分で `AutoScaleMode` を持つユーザーコントロールを載せるフォームは、`DpiChanged` の後に中身を `DpiHandles.ScaleLayout` で合わせる。足した部品・メニュー・ダイアログは、拡大率の違うモニターで出して撮る（08 §6。隠れている部品とメニューは、出さないと分からない）。DPI の扱い・`UiFonts`・`DpiHandles` を変えたら `tools/appcheck/Check-Dpi.ps1` を走らせる。
- 左右（上下）の両側に Anchor を付けた部品は、フォームを作っている間（`InitializeComponent` の、入れ物の `ResumeLayout(False)` の時点）に、中の部品のデザイナの位置・大きさと合わなくなる入れ物に置かない（Dock で大きさが決まり、デザイナの `Size` が親の並びと合っていない入れ物。隣が、中身で幅の決まるツールバーのパネルなど）。WinForms が、部品の左（上）の位置を壊し、入れ物の外へはみ出して置く（04 §1。M4-381。アドレスバーの入力欄で起きた）。作った後に入れ物が小さくなるのは当たらない。そういう入れ物では、Dock と Padding で並べるか、Anchor を付けずに、入れ物の `Layout` でコードで置く（上の「配置は `.Designer.vb` に置く」の例外。デザイナで Anchor を付け直さない）。両側に Anchor を付けた部品を足した画面は、出してから、道具の `Find-OutsideChild`（08 §4）で見る（部品の文字を読むだけの確かめでは気づけない）。
- フォームやユーザーコントロールを追加するときは `.vb`・`.Designer.vb`・`.resx` をそろえ、vbproj の `SubType` と `DependentUpon` を設定する。
- `My Project/` の `*.Designer.vb` は自動生成なので、手で編集しない。例外として、アプリケーションフレームワークの設定（単一インスタンス、シャットダウン モードなど）は、`Application.myapp` と `Application.Designer.vb` を、Visual Studio のプロジェクトデザイナが生成するのと同じ内容にそろえて編集してよい（05 §3 の Q14）。`Application.myapp` で表せない内容は書かない（プロジェクトのプロパティを開くと生成し直され、消えるため）。

## バージョンとリリース

- セマンティックバージョニング。バージョンの正は `MarkdownExplorer/My Project/AssemblyInfo.vb`。`AssemblyVersion` と `AssemblyFileVersion` を同じ `X.Y.Z.0` にそろえる（`release.ps1` が確認する）。Core などのプロジェクトを足したら、そちらも同時に上げる（Core と更新用の exe〔`MarkdownExplorer.Updater`〕の vbproj の `Version`・`AssemblyVersion`・`FileVersion`。`release.ps1` は更新用の exe の版も確かめる）。上げるときは `.\tools\set-version.ps1 -Version X.Y.Z` で 7 行をまとめて書き換える（そろっていないと、単体テスト `VersionConsistencyTests` が落ちる）。
- 今の版は `0.9.24.0`（25 回目のリリースの版。2026-12-24 にユーザーが決めた。版の経緯は 07 §4 の 7）。版はエクスプローラ・ビューワのウィンドウの題にも出る（先頭 3 つ。Core の `AppTitle`。03 §4）。次の版の番号はユーザーに確認する。
- リリースはユーザーに頼まれたときに作る。`release.ps1` が、Release のビルド（NuGet はロックファイルのとおりに復元）と単体テスト（スキップがあれば中止）→ exe の確認（バージョン、64bit）→ zip 化（隣に `.sha256` とリリースノートの `.md` も作る。zip の中身・リリースノートの版・追跡外のファイルも確かめる）→ タグ `vX.Y.Z` → main とタグをまとめて push → `gh release create`（3 つを添える）→ 添付の照合を行う。手順を手で再現しない。途中で失敗したら、表示された案内に従う（タグだけができていれば、もう一度実行すると続きから進む）。

```powershell
.\release.ps1 -NotesFile release-notes-vX.Y.Z.md            # リリースを作成する
.\release.ps1 -NotesFile release-notes-vX.Y.Z.md -DryRun     # zip の作成までを検証する（dist\ に残る）
.\release.ps1 -NotesFile release-notes-vX.Y.Z.md -SkipPerformanceTests  # 性能テストだけを省略する（下の「性能テストを省いてリリースするのは」。07 §1 の 312・494）
```

- 前提: `main` ブランチにいて、作業ツリーがクリーンで、リモート `origin` が設定済みで、gh にログイン済みで、同じタグがないこと。`-DryRun` ではこれらを警告にとどめる。
- 配布 zip（`dist\MarkdownExplorer-vX.Y.Z-win-x64.zip`）には、`MarkdownExplorer\bin\Release` の中身を pdb と XML ドキュメントを除いてすべて入れる。実行に必要なもの（NuGet の DLL、`runtimes\` のネイティブ DLL、`Assets\web` など）は出力フォルダにコピーされるように設定し、不要なものは出力しない。
- zip の隣の `<zip の名前>.sha256`（`<16 進 64 文字>  <zip の名前>`）と `MarkdownExplorer-vX.Y.Z-win-x64.md`（`-NotesFile` の中身）は、社内の配布フォルダ（02 §11.5）に zip と一緒に置くためのもの。リリースに添え、DryRun では `dist\` に残す（07 §1 の 332）。
- サードパーティの DLL や JS（Markdig、WebView2、highlight.js、Mermaid、KaTeX など）を同梱したら、リポジトリのルートの `THIRDPARTY-NOTICES.txt` にライセンス表記を追加する。`release.ps1` が zip に入れる（サードパーティの DLL があるのにこのファイルがなければ、リリースを中止する）。
- 性能テストを省いてリリースするのは、次のどちらかのとき。(a) ユーザーが認めた。(b) 性能テストが時間の目標を超えて落ち、原因が、この PC でほかの作業（ほかの Claude のセッションのビルド・テストなど）と CPU を取り合っていることだと確かめられた。(b) のときは、ユーザーに聞かず、空くのを待って走らせ直すこともせずに、`-SkipPerformanceTests` で進める（2026-12-24 にユーザーが決めた:「待つ方が時間がもったいない」。07 §1 の 494）。(b) で確かめること: 落ちたのが性能テストの時間の目標だけ（機能のテストはすべて通す）、ほかの作業のビルド・テストのプロセスが動いている（`Get-CimInstance Win32_Process` のコマンドラインで見る。08 §6。止めない）、索引・検索を変えていないか、同じコード（版の番号を除く）で性能テストが通った回がある（要望の区切りの `.\build.ps1 Release` など）。どれかが当てはまらなければ、ユーザーに聞く。省いたことと、確かめた中身は、報告と 07 §4 の 7 に書く。
- リリースの前の決まった手順: `-DryRun`（zip の作成までを通す）→ `malware-checker` で配布 zip とビルドの出力を確かめる → 本番（`release.ps1`）。部品を上げた要望では、リリースの前に、その版が nuget.org で非公開・非推奨になっていないかも見る（`malware-checker` が引く）。
- リリースノートは日本語で、ツールを使う人向けに書く（ダウンロードと起動の手順、主な機能・変更点）。ルートに一時ファイル `release-notes-vX.Y.Z.md` を作って `-NotesFile` で渡す（.gitignore 済み）。
- リリースを作ったら、06 §7 の終えた要望の節を `docs/06-tasks-archive.md` へ移す（06 §1。06 を今の要望だけにしておく）。
- `release.ps1` は、このリポジトリの中の exe から起動している MarkdownExplorer を終了させてからビルドする。
- GitHub のリモートは `origin`（https://github.com/tajiriy/MarkdownExplorer 。プライベート。2026-12-06 に作った）。`release.ps1` が main とタグを push する。

## Git

- 実装はマイルストーンごとのブランチ（`m0-spikes` のように `mN-<短い名前>`）で行う。M4 からは要望ごとのブランチ（`m4-<短い名前>`）にする。マイルストーンのレビュー（06 §1.2）か要望の区切り（06 §1.4）が終わったら、Claude が main にマージする（`--no-ff`）。それ以外のブランチの切り方とマージはユーザーの指示に従う。リリース（`release.ps1`）は `main` から作る。
- 実装とドキュメントのコミットは、06 §1 の流れで Claude が行う。それ以外のコミットはユーザーに頼まれたときに行う。論理的に独立した変更ごとに分ける。
- 実装のコミットは `docs/06-tasks.md` のタスク単位で作り、メッセージの 1 行目を「ID: 要約」にする（進め方は 06 §1）。
- コミットメッセージは日本語。1 行目に短い要約を書き、必要なら空行の後に理由を書く。
- `bin/`・`obj/`・`.vs/`・`dist/`・`release-notes-*.md` は .gitignore 済み。

## ファイルのエンコーディングと改行

- 改行は CRLF（`.gitattributes` で統一している。`.sh` だけ LF）。
- `.vb` など Visual Studio のファイルは BOM 付き UTF-8（`.vbproj` は BOM なし）。既存のファイルに合わせる。
- `.ps1` は BOM 付き UTF-8。BOM がないと Windows PowerShell 5.1 が日本語を Shift-JIS として読み、構文エラーになる。
- `.md` は UTF-8（BOM なし）。
- 同梱の第三者の JS・CSS（`MarkdownExplorer/Assets/web/lib/**` と `css/github-markdown.css`）は、改行を変換しない（`.gitattributes` の `-text`。公式の配布物のバイトのまま配る）。SHA-256 の台帳（`MarkdownExplorer.Tests/TestData/web-lib-hashes.txt`）を単体テスト（`WebAssetHashesTests`）が照合する。更新するときは、公式の配布物と照合してから台帳を書き換える。`-text` にする前（2026-12-23 より前）に取り出した作業ツリーでは、これらが CRLF のまま残ってテストが落ちる。そのときは取り出し直す（該当のファイルを消してから `git checkout -- MarkdownExplorer/Assets/web`）。

## 言語

ユーザーとのやり取り、ドキュメント、コードのコメント、画面の表示文字列は日本語にする。
