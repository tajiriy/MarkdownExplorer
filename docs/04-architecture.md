# 04. アーキテクチャ・内部設計

## 1. 技術スタック

| 区分 | 採用 | 備考 |
|---|---|---|
| 言語 | VB.NET | |
| UI | Windows Forms | |
| ランタイム | .NET Framework 4.8 | 64bit で実行する（`Prefer32Bit` を無効化）。大量の索引をメモリに載せるため |
| Web 表示 | Microsoft Edge WebView2（NuGet: `Microsoft.Web.WebView2`） | Evergreen Runtime（Windows 11 は標準搭載） |
| Markdown → HTML | Markdig | .NET Standard 2.0 対応のため .NET Framework 4.8 で使える |
| HTML サニタイズ | HtmlSanitizer | |
| データベース | SQLite（FTS5 + trigram トークナイザが必須） | `Microsoft.Data.Sqlite` 10.x（依存の `SQLitePCLRaw` がネイティブの SQLite を持つ。11.0 以降は netstandard2.0 をやめたので 10.x に留める。技術検証 T4） |
| 設定ファイル | JSON（`Newtonsoft.Json` 13.x） | 依存がなく 1 つの DLL で済むため（`System.Text.Json` は net48 で多くの DLL と binding redirect が要る。07 §2） |
| 同梱 JS/CSS | highlight.js、Mermaid、KaTeX、GitHub 風 CSS | オフラインで動作させるため同梱 |
| Windows API | P/Invoke: `FindFirstFileExW`、`SHGetFileInfo`、`ShellExecuteEx` など／COM: `IContextMenu`、`IPreviewHandler`、`IFileOperation`、`IShellLink` | |

- NuGet は PackageReference 形式で管理する。
- 単一インスタンスは VB のアプリケーションフレームワーク（`My.Application`）の機能を使う。
- モニターごとの DPI（PerMonitorV2）は、`App.config` の `System.Windows.Forms.ApplicationConfigurationSection` に `DpiAwareness` を書いて有効にする（.NET Framework 4.7 以降の WinForms で推奨される方法。manifest で DPI を指定すると、この設定を上書きするので使わない）。
- 画面に出すフォームは、DPI 基準で自動拡大する（`AutoScaleMode.Dpi`、`AutoScaleDimensions` は 96）。フォント基準（`Font`）では、拡大率 150% で起動したときに自動拡大の倍率が 1 になり、文字だけが大きくなって配置が 96 DPI の大きさのままだった（M1-01b。07 §1 #11）。一覧（`ListView`）の列の幅と `SplitContainer` の分割の位置は、WinForms が DPI に合わせて広げないので、96 DPI での値（デザイナの値と、利用者が変えた後の値）を持っておき、起動時と DPI が変わったとき（`DpiChanged`）に合わせる。保存するとき（M1-25）も 96 DPI での値にする。
- `app.manifest` では、Windows 10 との互換性（`supportedOS`）と、長いパス（`longPathAware`）を宣言する。`longPathAware` は OS 側で長いパスが有効なときの補助で、長いパスへの対応そのものは `\\?\` で行う（01 §7.3）。

## 2. 全体構成

```mermaid
flowchart TB
  subgraph UI["UI 層（WinForms）"]
    EW["エクスプローラウィンドウ"]
    VW["ビューワウィンドウ"]
    SW["設定ウィンドウ"]
  end
  subgraph Core["コア（UI に依存しない）"]
    IDX["名前索引サービス"]
    RULE["除外ルール"]
    SRCH["検索エンジン"]
    FTS["本文索引サービス"]
    QA["クイックアクセス・履歴"]
    MD["Markdown レンダラ"]
  end
  subgraph Platform["Windows 連携"]
    ENUM["ファイル列挙"]
    FSW["変更監視"]
    SHELL["シェル（アイコン・右クリック・開く・ファイル操作）"]
    PH["プレビューハンドラ"]
    WV["WebView2"]
  end
  subgraph Store["保存データ"]
    SNAP[("index.bin")]
    DB[("app.db")]
    FDB[("fulltext.db")]
    CFG[("settings.json")]
  end
  EW --> SRCH
  EW --> QA
  EW --> SHELL
  EW --> PH
  EW --> WV
  VW --> MD
  VW --> WV
  VW --> SRCH
  SW --> IDX
  SW --> CFG
  SRCH --> IDX
  SRCH --> FTS
  SRCH --> QA
  IDX --> RULE
  IDX --> ENUM
  IDX --> FSW
  IDX --> SNAP
  IDX -- ".md の追加・変更を通知" --> FTS
  FTS --> FDB
  QA --> DB
```

## 3. プロジェクト構成（案）

```text
MarkdownExplorer.slnx
├─ MarkdownExplorer/            VB / WinForms / net48   UI・起動・Windows 連携
│   ├─ App/                     起動、単一インスタンス、コマンドライン
│   ├─ UI/Explorer/             エクスプローラウィンドウ
│   ├─ UI/Viewer/               ビューワウィンドウ
│   ├─ UI/Settings/             設定ウィンドウ
│   ├─ UI/Controls/             共通コントロール（仮想リスト、アドレスバー等）
│   ├─ Platform/                P/Invoke・COM interop（シェル、プレビューハンドラ、ファイル列挙）
│   └─ Assets/web/              template.html、CSS、highlight.js、Mermaid、KaTeX
├─ MarkdownExplorer.Core/       VB / netstandard2.0     UI に依存しないロジック
│   ├─ FileSystem/              列挙のインターフェイス（実装は本体の Platform）、項目、長いパスの形
│   ├─ Index/                   名前索引（ルートのモデル、データ構造、スキャン、差分適用、スナップショット）
│   ├─ Rules/                   除外ルール（モデル・評価）
│   ├─ Search/                  検索用の正規化、クエリ解析、マッチング、スコアリング
│   ├─ FullText/                本文索引（SQLite FTS5）
│   ├─ QuickAccess/             ピン、履歴、frecency
│   ├─ Markdown/                Markdig パイプライン、HTML 生成
│   ├─ Text/                    文字コード判定
│   ├─ Logging/                 ログ（§12。日ごとのファイル、別のスレッドで書く）
│   ├─ Settings/                設定モデル、読み書き
│   └─ Storage/                 保存データの置き場所（§11。テストでは一時フォルダに向ける）
└─ MarkdownExplorer.Tests/      VB / net48              Core の単体テスト・性能テスト
```

- Core を .NET Standard 2.0 の別プロジェクトに分けることで、単体テストがしやすくなり、将来 .NET 10 へ移行する場合も UI 層以外はそのまま使える。
- ファイル列挙や変更監視は Core 側にインターフェイスを置き、実装は Platform に置く（テストでは偽のファイルシステムを差し込む）。
- COM interop（シェル連携・プレビューハンドラ）も VB で `Platform` に書く。C# のライブラリには分けない（05 §3 の Q7。技術検証 T5・T6 で VB で問題なく書けた）。

## 4. 名前索引

### 4.1 データ構造（メモリ常駐）

フルパスを文字列で持たず、「親への参照 + 名前」の木構造を配列で持つ。フォルダの名前変更・移動が配下の更新なしで済み、メモリも節約できる。

| フィールド | 型 | 内容 |
|---|---|---|
| ParentIndex | Int32 | 親エントリの番号（ルートは -1） |
| NameOffset／NameLength | Int32／Int16 | 表示用の名前プール内の位置と長さ |
| NormOffset／NormLength | Int32／Int16 | 検索用の名前プール内の位置と長さ（正規化で長さが変わることがあるため別に持つ） |
| Flags | UInt16 | フォルダ、隠し、システム、再解析ポイント、クラウドのみ、削除済み |
| RootId | UInt16 | 所属するルート |
| Size | Int64 | ファイルサイズ |
| LastWriteTime | Int64 | 更新日時（FILETIME） |

- 名前プール: 全エントリの名前を連結した `Char()`。表示用（元の表記）と検索用（§4.2 の正規化済み）の 2 本を持つ。
- フォルダの検索用のフルパス（§4.2 の正規化済み）は、フォルダの分だけ 1 本の `Char()` に連結してキャッシュする（位置と長さを持つ）。パスでの検索に使う。表示用のフルパスはキャッシュせず、必要なときに親をたどって組み立てる（技術検証 T2: 表示用・検索用を文字列で持つと 1 件あたり約 170 バイト増え、100 万件で目標を超えるため）。位置と長さはフォルダの分だけ持ち（フォルダの番号ごとに、エントリの番号・位置・長さ。1 フォルダ 10 バイト）、エントリの番号からフォルダの番号へは 2 分探索で引く（フォルダの番号はエントリの番号の小さい順）。検索用のフルパスが 32,767 文字を超えるフォルダは索引に入れない（M1-37）。
- 配列は 2 倍に伸ばさず、固定の大きさの塊に分けて持つ（T2: 読み込みの後に 1 件足しただけで、列と名前プールが丸ごと倍になるため）。エントリの列は 16,384 件ずつ、名前プールは 32,768 文字（64KB。大きなオブジェクトのヒープに入らない大きさ）ずつの塊にし、伸ばすときは塊を足すだけにする（Long の列の塊は 128KB で大きなオブジェクトのヒープに入るが、同じ大きさの塊を足すだけなので断片化しにくい）。1 つの名前は塊をまたがない（入りきらなければ次の塊の先頭から入れる）ので、検索の走査は塊の文字の配列を直接読める（`ChunkedArray`・`NamePool`・`NameIndex`。M1-35）。
- 引き当て: 「(親番号, 名前) → 番号」のハッシュで引く（変更監視の反映に使う）。パスからの引き当ては、ルートから名前を 1 つずつたどる。キーの比較は OS と同じ「大文字小文字だけを区別しない序数比較」とし、§4.2 の検索用の正規化は使わない（NTFS では `テスト.md` と `てすと.md`、半角の `ｱ.txt` と全角の `ア.txt` を同じフォルダに置けるため、検索用の正規化をキーにすると別のファイルを取り違える）。ハッシュは文字列を持たず、エントリ番号だけを格納する（名前は名前プールから読む）。大文字小文字を区別するフォルダ（WSL などで使う Windows の機能）では大文字小文字だけが違う項目が並ぶので、同じ (親, 名前) の項目も持てるようにし、引き当てでは表記まで同じものを優先する（07 §1 の 24）。
- 削除は「削除済み」フラグを立てるだけにし、一定量たまったらコンパクション（詰め直し）する。
- 排他制御: 更新は単一の書き込みスレッドがバッチで適用し、検索は読み取りロック（`ReaderWriterLockSlim`）で行う。1 回の検索は数十 ms のため、書き込みの待ちは短い。

メモリ（技術検証 T2 の実測。C:\ の 258 万件、うちフォルダ 12.5%、名前は平均 24.5 文字、フォルダのパスは平均 113 文字。01 §7.1 の指標〔プライベートバイトの増分〕を、GC の後に大きなオブジェクトのヒープ〔LOH〕も圧縮して測り、100 万件に換算）:

| 内訳 | 1 件あたり | 100 万件 |
|---|---|---|
| エントリ（上の表） | 36 バイト | 34MB |
| 名前プール（表示用 + 検索用） | 98 バイト | 93MB |
| 引き当てハッシュ（番号のみ、負荷率 0.5 以下） | 約 13 バイト | 約 12MB |
| フォルダの検索用のパスのキャッシュ（1 本の配列。位置と長さを含む） | 約 36 バイト | 約 34MB |
| 合計（プライベートバイトの増分） | 183 バイト | 175〜186MB |

- 定常時は、C:\ の構成では目標（01 §7.1 の 200MB）に収まる。ただし、フォルダの割合が多く、パスが長いドライブ（T2 の D:\。フォルダ 29%、パスの平均 116 文字）では、フォルダのパスの分が 1 件あたり約 76 バイトになり、プライベートバイトで約 221MB／100 万件（マネージドでは約 199MB）と目標を超える。減らすには、フォルダのパスの位置と長さの配列（全エントリ分。1 件 8 バイト）をフォルダの分だけにする（M1-37）。ただし、これで減るのは 1 件あたり約 6 バイト（100 万件で約 6MB）で、これだけでは足りない見込み。M1-83b でフォルダの多い構成でも確かめ、満たせなければ、再スキャン中と同じく目標をユーザーに相談する（07 §1 の 4）。
- 測ったときは LOH を圧縮した。本体は LOH を圧縮しない（配列を固定の大きさの塊に分けて持てば、大きな配列を作り直さないので圧縮に頼らずに済む）。M1-83b は、本体と同じ動かし方で測る。
- 再スキャンはフォルダ単位で差分を適用するため（§4.3）、索引全体の複製は作らない。それでも再スキャン中は、列挙の結果の一時的なゴミで増える（T2: 配列を少しずつ伸ばし、列挙の結果のキューに上限を付けて、最大 276MB／100 万件換算）。既存の項目の名前は列挙のバッファのまま比べるなどして一時的なゴミを減らし、M1-83b で目標を確かめる（07 §1 の 4）。

### 4.2 正規化

- 索引時と検索時に同じ正規化をかける: NFKC → 小文字化 → （設定 ON のとき）カタカナをひらがなに統一 → `/` を `\` に統一。
- 正規化で文字数が変わることがあるため、強調表示用に元の文字位置との対応を計算する。対応は、文字と後ろの結合文字（半角の濁点などを含む）をまとめた単位ごとに正規化して作る。単位ごとの結果が文字列全体の正規化と違うときは、文字列は全体の結果を正とし、対応はおおよそにする。索引と検索では対応を作らない速い形を使う（`Core.Search.TextNormalizer`。M1-27）。

### 4.3 スキャン

- `FindFirstFileExW`（`FindExInfoBasic` + `FIND_FIRST_EX_LARGE_FETCH`）を使う。.NET 標準の列挙より速く、短い名前（8.3 形式）の取得も省ける。
- 長いパスに対応するため、`\\?\`（UNC は `\\?\UNC\`）を付けて呼び出す。
- ルート単位で並列に処理する。同じ物理ドライブ内の並列度は SSD で 2〜4、HDD・ネットワークは 1。
- 除外ルールは事前にコンパイル（パス辞書・名前辞書・ワイルドカード）しておき、フォルダに降りる前に判定する（除外された配下には降りない）。ただし、例外のパスの祖先にあたるフォルダからは、例外のパスへ向かう経路だけ降りる。経路上のフォルダは索引に含める（木構造をつなぐため。件数はわずか）。
- 内側ルート（02 §2.2 のサブルート）と再解析ポイントには降りない。アクセス拒否・途中で消えたパスはスキップして記録する。
- 再スキャンはフォルダ単位で進める。フォルダを 1 つ列挙するたびに、そのフォルダ直下について索引との差分（追加・削除・更新）を書き込みスレッドへ送って適用する（索引全体の一時的な複製は作らない）。スキャン中も索引で検索できる。
- 再スキャン中は、変更監視・閲覧時補正・アプリ内のファイル操作で項目を更新した時刻を記録する（削除した項目も含む）。フォルダの差分を適用するとき、そのフォルダの列挙を始めた後に更新された項目は変更しない（遅れて届いた列挙結果で、新しい変更を巻き戻さないため）。
- スレッドの優先度を下げ、UI の操作を妨げない。列挙が止まったときの扱い（タイムアウト）は 02 §2.7 に従う。

### 4.4 変更監視

- 変更監視 ON のルートごとに `FileSystemWatcher`（`IncludeSubdirectories = True`、`InternalBufferSize = 64KB`、`NotifyFilter = FileName Or DirectoryName Or Size Or LastWrite Or Attributes`）を置く。`Attributes` は、クラウドのみ⇔ローカルの切り替わりや隠し属性の変化を反映するために使う（技術検証 T7: イベントは約 18% 増えたが、CPU 負荷の差は測れないほど小さかった）。
- イベントはキューに入れ、200ms ごとにまとめて処理する（同じ項目の連続イベントは統合し、除外ルールに該当するものは捨てる）。
- 作成・変更のイベントは、対象の実在と属性を確認してから反映する。
- `Error` イベント（バッファあふれ等）が起きたら、そのルートの再スキャンを予約する。
- フォルダの名前変更は、親参照の構造なので当該エントリの名前の差し替えだけで済む。
- フォルダが現れたとき（作成、監視範囲の外からの移動、名前変更で除外の対象から外れた場合）は、そのフォルダ以下をスキャンして反映する（FileSystemWatcher はフォルダ自体のイベントしか通知せず、配下は通知しないため）。
- フォルダが消えたとき（削除、監視範囲の外への移動）は、配下の項目もまとめて削除する。
- 表示中フォルダの自動更新（02 §5.2）とビューワの自動リロード（02 §7.4）は個別の監視で行う（索引の監視が OFF のルートでも動く）。

### 4.5 スナップショット（index.bin）

| 部分 | 内容 |
|---|---|
| ヘッダ | マジック、形式バージョン、作成日時 |
| ルート情報 | ルートごとの設定のハッシュ（ルートの設定、そのルートに適用される除外ルール、その内側にあるルート〔サブルート〕のパスの一覧から作る。サブルートを追加・削除すると外側のルートの索引の範囲が変わるため）、最終スキャン日時、所要時間、件数 |
| エントリ配列 | §4.1 の配列をそのまま書き出す |
| 名前プール | 表示用だけを保存する。検索用は読み込み時に表示用から作り直す（技術検証 T2: 100 万件で約 0.2〜0.3 秒。保存すると 100 万件で約 47MB 大きくなる。かなの同一視の設定を切り替えたときも作り直す） |
| 引き当てのハッシュ・フォルダのパスのキャッシュ | 保存せず、読み込み時に作り直す（技術検証 T2 の 33 万件で、ハッシュ 49〜70 ms・パスのキャッシュ 31 ms。100 万件に換算して約 0.25〜0.3 秒。検索用の名前プールと合わせて約 0.5〜0.6 秒〔Debug〕で、起動 → 検索可能の 2 秒〔M1-83〕に含める） |
| フッタ | チェックサム |

- 書き込みは一時ファイルに出力してから置き換える（途中で落ちても壊れない）。
- 読み込み時に形式バージョン・チェックサムが合わなければ破棄して再構築する。
- ルートごとの設定のハッシュが変わっていれば、そのルートだけを再スキャンする。

## 5. 検索エンジン

```mermaid
flowchart LR
  Q["入力"] --> P["クエリ解析"] --> F["モード・範囲・拡張子で<br/>候補を絞る"] --> M["マッチング<br/>（並列）"] --> S["スコアリング"] --> T["上位 N 件を<br/>部分ソート"] --> UI["一覧へ表示"]
```

- 並列化: エントリ配列をチャンクに分けて `Parallel.For` で走査する。新しい入力が来たら `CancellationToken` で前の検索を中断する。
- インクリメンタル最適化: 次の条件をすべて満たすときは、前回のヒット集合だけを再評価する。満たさないときは全件を走査する。
  - 正規化した後の各語が、前回の語を後ろに延長したものであるか、AND の語が加わっただけである（半角カナに濁点を足すと直前の文字が変わる〔`ﾊ` → `ﾊﾞ` で `ハ` → `バ`〕ため、正規化した後で比べる）
  - 各語の種類（名前の部分一致／パスを含む語）が前回と同じ（`docs` → `docs\` のように照合の対象が名前からフルパスに変わると、前回のヒットにない項目が一致するため）
  - クエリに除外（`!`）・OR（`|`）・ワイルドカード・`ext:`・正規表現を含まない（文字を足すとヒットが増えることがあるため。例: `*.m` → `*.md`、`ext:md` → `ext:md;txt`）
  - あいまい検索が働くかどうかが前回と同じ（語が 2 文字から 3 文字になると、あいまい一致が新たに加わるため）
  - 前回の検索の後に索引が変わっていない（変更監視で追加された項目が漏れるため）
  - 前回のヒットを、表示の上限（1,000 件）で切らずにすべて保持している
- マッチャ:
  - 部分一致: 正規化済み名前プールに対する序数比較
  - パスを含む語: フォルダのパスキャッシュ + 名前に対する部分一致
  - ワイルドカード: `*` と `?` だけを扱う専用の高速マッチャ（正規化済みの名前と、同じ正規化をかけたパターンで照合）
  - 正規表現: `Regex`（表示用の名前プール〔元の表記〕に `IgnoreCase` で照合。タイムアウト付きで、誤った入力で固まらないようにする。`RegexOptions.Compiled` は使わない〔技術検証 T3。作る時間に見合わない〕）。パターンに必ず含まれる文字列を保守的に取り出せたら、表示用の名前に大文字小文字だけを区別しない序数比較で絞ってから照合する（T3: 100 万件で 117〜201 ms → 5〜17 ms。検索用の名前で絞ると、正規化で部分文字列の関係が崩れる名前を落とすので使わない）
  - あいまい: 部分一致しなかったものだけを対象に、サブシーケンス判定 → fzf 風のスコア
- 並び順: 02 §3.7 のグループと順序に従う。frecency はクイックアクセスサービスが持つ「パス → スコア」の辞書を参照する。
- 上位 N 件はヒープで部分ソートし、全件のソートはしない。総ヒット数は数えておく。

## 6. 本文索引（SQLite FTS5）

本文索引は `fulltext.db` として独立させ、ピンや履歴（`app.db`）に影響を与えずに削除・再構築できるようにする。

```sql
-- 取り込み済みの文書
CREATE TABLE md_doc (
  id          INTEGER PRIMARY KEY,
  path        TEXT    NOT NULL UNIQUE,
  size        INTEGER NOT NULL,
  mtime       INTEGER NOT NULL,       -- FILETIME
  encoding    TEXT,
  indexed_at  INTEGER NOT NULL
);

-- 全文索引（rowid = md_doc.id）
CREATE VIRTUAL TABLE md_fts USING fts5(
  title,                              -- ファイル名 + 最初の見出し
  body,                               -- 本文（NFKC 正規化のみ）
  tokenize = 'trigram'
);
```

- trigram トークナイザは、日本語を形態素解析なしで部分一致検索できる。3 文字以上の語は `MATCH`、1〜2 文字の語は `LIKE '%語%'`（全件走査）で検索する。
- 本文は NFKC 正規化だけをかけて格納する（抜粋の表示を崩さないため、かなの統一はしない）。ひらがな／カタカナの同一視は、クエリ側で両方の表記を OR に展開して実現する。
- 抜粋は `snippet()`、並び順は `bm25()` + frecency。
- 取り込みはバックグラウンドのキューで行い、複数件を 1 トランザクションにまとめる。WAL モードを使う。
- 規模の目安: Markdown 1 万件 × 平均 8KB で本文 約 80MB。trigram の索引は本文の数倍になりうる（技術検証 T4: 1 万件・本文 79MB で索引 267MB、3.4 倍）ため、統計で可視化し、対象サイズの上限とルート単位の ON／OFF で調整する。

## 7. Markdown レンダリング

```mermaid
flowchart LR
  A[".md ファイル"] --> B["読み込み<br/>文字コード判定"] --> C["Markdig で<br/>HTML 生成"] --> C2["URL の<br/>書き換え"] --> D["サニタイズ"] --> E["テンプレートへ<br/>埋め込み"] --> F["WebView2<br/>highlight.js / Mermaid / KaTeX"]
```

- Markdig の拡張: パイプテーブル、タスクリスト、脚注、自動リンク、取り消し線、絵文字、アラート（`> [!NOTE]`）、数式、Mermaid（ダイアグラム）、YAML フロントマター、見出し ID（GitHub 互換）。
- ブロック要素にソースの行番号（`data-line` 属性）を付ける。外部エディタを「表示中の位置の行」で開く機能と、本文検索の一致位置へのスクロールに使う。
- リンク・画像の URL は、サニタイズの前に書き換える。相対パス・ローカルの絶対パス・UNC パス・ホストなしの `file:` URL は、Markdown ファイルの場所を基準に絶対パスにしてから、ローカルファイル用の仮想 URL（`https://file.mdexplorer.example/…`）に変える。読み込むかどうかの判定（§7.1）は、配信するときとクリックされたときに行う。

WebView2 の構成:

| 項目 | 方針 |
|---|---|
| 環境 | `CoreWebView2Environment` を 1 つ作り、全 WebView2 で共有する。ユーザーデータは `%LOCALAPPDATA%\MarkdownExplorer\WebView2` |
| アプリの資産 | `SetVirtualHostNameToFolderMapping` で `https://app.mdexplorer.example/` → `Assets\web` |
| ローカルファイル | `https://file.mdexplorer.example/<符号化した絶対パス>` を `WebResourceRequested` で処理して返す（ドライブ・UNC を同じ形で扱う。返すのは §7.1 で許可したものだけ）。フィルタは `CoreWebView2WebResourceContext.All` で登録し、どの経路でも（拒否・失敗・例外でも）必ず応答を設定する（設定しないと要求が外へ出て、`*.mdexplorer.example` の名前解決が起きる。技術検証 T1 の M0-05）。画像（`ResourceContext = Image`）以外の要求は拒否し、応答には `X-Content-Type-Options: nosniff` と CSP のヘッダーを付ける。要求の URL は `System.Uri` を通さずに戻し、デバイスの形のパス（`\\.\`・`\\?\` など）は拒否する |
| 表示中のファイル自体 | プレビュー・ビューワで表示しているファイル（PDF、画像など）は `https://view.mdexplorer.example/<トークン>` で返す。トークンはその時点の表示対象の 1 ファイルに結び付け、表示対象が変わったら無効にする。MIME 型は拡張子で決める。この URL への遷移は、PDF のときだけ許可する（PDF を内蔵のビューアで表示するため）。ほかの種類（SVG など）はページとして開かず、応答には `nosniff` と、スクリプトを動かさない CSP（`sandbox`）のヘッダーを付ける。ローカルファイルと同じく、どの経路でも必ず応答を設定する |
| 独自 CSS | ホストがファイルを読み、`<style>` としてテンプレートに差し込む（ローカルファイル配信の対象にはしない） |
| CSP | スクリプトはアプリの資産のみ許可し、インライン・外部のスクリプトは禁止する。画像はアプリの資産・ローカル仮想 URL・表示中のファイルの URL・`data:`、設定に応じて `https:` を許可する。スタイルはアプリの資産とインラインを許可する（KaTeX・Mermaid の出力と、差し込む独自 CSS のため）。フォントはアプリの資産だけを許可する |
| 遷移 | リンクのクリックは JavaScript で横取りし、ホストへ `postMessage` する。遷移・外部起動はホストが判断する。想定外の遷移は `NavigationStarting` で取り消す。ページからのメッセージ（`WebMessageReceived`）は、送り元（`e.Source`）がアプリの資産（`https://app.mdexplorer.example/`）のときだけ受け付ける（技術検証 T1） |
| 再描画 | 本文の HTML だけを差し替え、ページ全体は再読み込みしない（速度とスクロール位置の維持のため） |
| 無効化 | 既定のコンテキストメニューの不要な項目、Release ビルドでの開発者ツール、パスワード・フォームの自動入力、SmartScreen（`IsReputationCheckingRequired = False`。外部への通信を避けるため） |
| キー操作 | `AreBrowserAcceleratorKeysEnabled = False` にして、ブラウザ既定のキー（Ctrl+F、Ctrl+P の印刷、F5・Ctrl+R の再読み込み、Ctrl+± のズーム、開発者ツールなど）を止める。アプリのショートカットは、WinForms の WebView2 コントロールが `AcceleratorKeyPressed` を `KeyDown` として回してくるので、そこで受け取ってホスト側の処理に回し、WebView2 にフォーカスがあってもアプリのキー操作が効くようにする（フォームの `ProcessCmdKey` には来ない。ショートカットの処理は 1 か所にまとめ、`ProcessCmdKey` と `WebView.KeyDown` の両方から呼ぶ。技術検証 T1）。回すのは 03 §5 の規則で「ウィンドウのどこでも効く」キーだけで、文字の選択・コピー・スクロールなどは WebView2 の中の動作のままにする。マウスのサイドボタンもホストの戻る／進むに回す。ズームはホストが `ZoomFactor` を設定して行う（Ctrl + ホイールは `IsZoomControlEnabled` を無効にし、JavaScript で受けてホストへ送る） |

- テーマ: CSS 変数でライト／ダークを定義する。「OS の設定に従う」は `prefers-color-scheme` で実現し、Mermaid のテーマも連動させる。

### 7.1 リンク・資源の許可規則

メールの添付など、他人が書いた Markdown を開くことを前提にする。リンクのクリックや画像の読み込みをきっかけに、意図しないプログラムの実行や外部への接続が起きないようにする。プレビューペインとビューワで同じ規則を使う。

リンクをクリックしたとき:

| リンク先 | 動作 |
|---|---|
| Markdown ファイル | ビューワで開く（ビューワ内なら遷移して履歴に積む） |
| `#見出し` | 本文内をスクロールする |
| フォルダ | エクスプローラウィンドウで開く |
| その他のローカルファイル | 実行も関連付けアプリでの起動もしない。エクスプローラウィンドウで、そのファイルを選択した状態で開く |
| UNC パスで、表示中の文書と異なる共有を指すもの | 上の規則に加え、開く前に確認する |
| `http:`／`https:`／`mailto:` | 既定のアプリ（ブラウザ・メール）で開く |
| 上記以外のスキーム（`javascript:`、ホスト付きの `file:`、`ms-` で始まるものなど） | 何もしない（無視したことをステータスバーに表示する） |

資源を読み込むとき:

| 資源 | 動作 |
|---|---|
| 相対パス・ローカルの絶対パスの画像 | 読み込む |
| UNC パスの画像 | 表示中の文書と同じ共有（`\\server\share`）の中だけ読み込む。それ以外は読み込まない（外部へ SMB で接続し、認証情報を送る経路になるため） |
| ホスト付きの `file:` URL | 読み込まない |
| `data:` の画像 | 読み込む |
| `https:` の画像 | 設定に従う（未決事項 Q8） |
| `http:` の画像 | 設定にかかわらず読み込まない（ページが https の仮想ホストなので、混在コンテンツになるため） |
| ローカルファイル配信（`file.mdexplorer.example`） | 画像の MIME 型（PNG、JPEG、GIF、BMP、WebP、SVG、ICO）のファイルだけを返し、それ以外は拒否する（Markdown が参照する資源のための経路。表示中のファイル自体は `view.mdexplorer.example` で返す。§7） |

埋め込み HTML（Markdig の出力全体をサニタイズにかけるため、Markdig が生成する要素も含めて許可する）:

| 区分 | 許可するもの |
|---|---|
| タグ | `a` `abbr` `b` `blockquote` `br` `code` `dd` `del` `details` `div` `dl` `dt` `em` `h1`〜`h6` `hr` `i` `img` `input` `ins` `kbd` `li` `mark` `ol` `p` `pre` `s` `section` `span` `strong` `sub` `summary` `sup` `table` `tbody` `td` `tfoot` `th` `thead` `tr` `ul` |
| 属性（全タグ） | `id` `class` `title` `data-line` |
| 属性（個別） | `a`: `href`／`img`: `src` `alt` `width` `height`／`td`・`th`: `colspan` `rowspan`／`details`: `open`／`ol`: `start`／`input`: `type`（`checkbox` のみ）`checked` `disabled` |
| `style` 属性 | `text-align` だけ許可する（表の列揃えのため） |
| URL（URL の書き換えの後に判定する） | `href`: `#`、`https://file.mdexplorer.example/`、`http:`、`https:`、`mailto:`／`src`: `https://file.mdexplorer.example/`、`https://app.mdexplorer.example/`、`data:image/…`、それ以外の `https:`（外部画像の設定で許可したとき） |

- 上記以外のタグ・属性（`script`、`style` 要素、`iframe`、`object`、`embed`、`form`、`on` で始まるイベント属性など）は除去する。
- SVG ファイルのプレビューは `<img>` で表示し、文書として直接開かない（SVG 内のスクリプトを動かさないため）。
- Mermaid は `securityLevel: 'strict'`（既定）で使う。

## 8. プレビュー

- プレビューの提供者を拡張子で選ぶ（`IPreviewProvider`: `CanPreview`、`ShowAsync(path, CancellationToken)`）。
- 優先順位: Markdown > テキスト・コード > 画像 > PDF > OS プレビューハンドラ > ファイル情報。
- Markdown・テキスト・画像・PDF は 1 つの WebView2 を使い回す（PDF は `view.mdexplorer.example` の URL へ遷移させて、WebView2 内蔵のビューアで表示する。画像は同じ URL を `<img>` で表示する。§7）。
- OS プレビューハンドラ（v1.1）:
  1. `HKCR\<拡張子>\ShellEx\{8895b1c6-b41f-4c1c-a562-0d564250836f}` からハンドラの CLSID を取得する
  2. ハンドラを生成する（多くはプロセス外の `prevhost.exe` で動く）
  3. `IInitializeWithStream`（なければ `IInitializeWithFile`）で初期化する
  4. `SetWindow` でホスト用パネルを指定し、`DoPreview` で描画する
  5. 選択が変わったら `Unload` して解放する
  - 時間がかかる・失敗する場合に備えてタイムアウトを設け、ファイル情報の表示にフォールバックする。
  - WebView2 とハンドラ用パネルは重ねて配置し、表示を切り替える。
  - 技術検証 T6 で分かったこと（v1.1 で着手するときに設計し直す）: Office のハンドラは `prevhost.exe` ではなく Office のアプリ自身（`EXCEL.EXE -Embedding` など）で動き、`CLSCTX_LOCAL_SERVER` で作る。Office のハンドラは `IInitializeWithFile` にだけ対応する。ホストは PerMonitorV2 でないと表示がずれる。作成・初期化・`DoPreview` は呼び出したスレッドを止める（xlsx で約 2 秒）ので、UI スレッドでのタイムアウトは作れず、ハンドラを UI スレッドとは別の STA スレッド（メッセージのループを持つ）で作る仕組みが要る（未検証）。Word のプロセスは解放の後もアプリの終了後も残る（`spikes/T6-PreviewHandler/RESULTS.md`）。

## 9. シェル連携

| 機能 | 実装 |
|---|---|
| アイコン | `SHGetFileInfo`。拡張子単位でキャッシュする。`.exe`・`.lnk`・`.ico` などは個別に非同期で取得する |
| 開く | `ShellExecuteEx`（既定の動詞） |
| 右クリックメニュー | `IShellFolder.GetUIObjectOf` → `IContextMenu` → `QueryContextMenu` → `TrackPopupMenuEx` → `InvokeCommand`。サブメニューの描画のため `IContextMenu2/3` へウィンドウメッセージを転送する |
| コピー・移動・削除 | `IFileOperation`（複数ファイルを 1 つの進捗ダイアログで処理。ごみ箱・競合確認は OS 標準） |
| クリップボード | `CF_HDROP` + `Preferred DropEffect`（コピー／切り取りの区別）。標準エクスプローラと相互に使える |
| ドラッグ | `DoDragDrop`（ファイルドロップ形式） |
| ショートカットの解決 | `IShellLink`。`IPersistFile.Load` は `STGM_READ` で読み、リンク先のパスは `GetIDList` → `SHGetPathFromIDListEx` で得る（`GetPath` は MAX_PATH までしか返さないので、ID リストがないときだけ使う。M1-15）。`Resolve` は `SLR_NO_UI` `SLR_NOUPDATE` `SLR_NOSEARCH` `SLR_NOTRACK` `SLR_NOLINKINFO` を付けて呼ぶ（UI を出さず、`.lnk` を書き換えず、移動したリンク先を探さない。切断した NAS で待たされないため。技術検証 T5 の `CloudProbe`）。`.lnk` 自身がクラウドのみなら読み込まない（読み込むとダウンロードされる）。リンク先がクラウドのみかは、`GetPath` で得たパスの属性で見る |
| 標準エクスプローラで開く | `SHOpenFolderAndSelectItems`（PIDL は `SHParseDisplayName` で作る。成否を HRESULT で受け取れる。`explorer.exe /select` は成否が分からないので使わない） |
| プロパティ | `SHObjectProperties` |
| クラウドのみの判定 | 属性 `FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS`／`FILE_ATTRIBUTE_RECALL_ON_OPEN`／`FILE_ATTRIBUTE_OFFLINE` |

- 長いパス（01 §7.3）: シェル API（`SHGetFileInfo`、`SHParseDisplayName`、`SHCreateItemFromParsingName`、`ShellExecuteEx`、`explorer.exe` の引数など）には、`\\?\` を付けずにそのままのパスを渡す。技術検証 T5（M0-24。Windows 11、`LongPathsEnabled` = 0）では、430 文字のパスで、アイコン（`SHGetFileInfo`）・PIDL（`SHParseDisplayName`）・右クリックメニュー・`IFileOperation` のコピーがそのまま動き、`\\?\` を付けると `E_INVALIDARG` などで失敗した。`ShellExecuteEx`（`properties`）は、どちらのパスでも要求は通ったが、ダイアログが開いたかは確かめていない。関連付けアプリで開く（`open`）、`IFileOperation` の削除・移動・名前の変更、`explorer /select`、Windows 10 22H2 は確かめていない（`open` と `explorer /select` は 07 §3 #4）。失敗したときは通知して中止する（M3-29a）。

ファイルの中身を読む処理は、読む前に属性でクラウドのみかを判定し、次のように扱う。

| 処理 | クラウドのみのとき |
|---|---|
| 名前索引のスキャン | 列挙だけなので影響しない（中身は読まない） |
| 本文索引 | 取り込まない（02 §3.9） |
| プレビュー（ファイル自体） | 読み込まず、「表示するとダウンロードされます」ボタンを出す（02 §6.1） |
| プレビュー中の Markdown が参照する画像 | 読み込まず、代わりの表示を出す |
| ビューワで開いた Markdown が参照する画像 | 読み込む（ユーザーが文書を開く操作をしたため） |
| フォルダの README プレビュー | README.md がクラウドのみなら、中身の一覧を表示する |
| アイコン | 拡張子の既定のアイコンを使う（`SHGFI_USEFILEATTRIBUTES` を付け、ファイルに触れない） |
| ショートカット（`.lnk`）のリンク先の表示 | 解決せず、ファイル情報だけを表示する |

- `SHGetFileInfo` や `IShellLink` がクラウドのみのファイルのダウンロードを起こすかどうかは、技術検証 T5 で確かめる作り（`CloudProbe`）を用意したが、OneDrive のファイルの状態を変えるため、ユーザーの実機確認（07 §3 #5）を待っている。それまでは上の表の安全側の扱いで実装する（M1-12・M1-15・M2-30a）。

## 10. 起動とプロセス

```mermaid
sequenceDiagram
  participant U as ユーザー
  participant A as アプリ
  participant BG as バックグラウンド
  U->>A: 起動（引数あり／なし）
  A->>A: 単一インスタンス判定（起動中なら引数を渡して終了）
  A->>A: 設定の読み込み
  A->>U: ウィンドウ表示（.md ならビューワ）
  A->>BG: 索引の準備を開始
  BG->>BG: スナップショット読み込み → 検索可能に
  BG->>BG: 変更監視を開始
  BG->>BG: 再スキャン（方針に従う）→ 差分適用
  BG->>BG: 本文索引の更新
```

- エクスプローラウィンドウを開いたら、アイドルのときにプレビューの空打ち（小さな文書の Markdig の変換と WebView2 での表示）を行う。起動直後の初回のプレビューが、Markdig の JIT とページの最初のレイアウトで約 400ms かかるため（技術検証 T1。空打ちすると約 200ms 以内。M2-19a）。
- 起動直後に UI を表示し、索引の準備はバックグラウンドで行う（準備中も候補表示とフォルダ閲覧はできる。準備中に入力された検索は、読み込みが終わってから実行する。02 §3.1）。
- `.md` からビューワだけを開いた場合は、名前索引の読み込みをクイックオープン（Ctrl+P）を使うときまで遅らせ、ビューワの表示を最速にする。エクスプローラウィンドウを開いた時点で通常どおり準備する。
- 最後のウィンドウを閉じたら、（索引を読み込んでいれば）スナップショットを保存してから終了する。保存中に次の起動要求（.md を開くなど）が届いたら、終了を取りやめてウィンドウを開く（2 つ目のプロセスは引数を渡してすぐ終了するため、受け取った側がそのまま終了すると何も開かない）。
- 単一インスタンスは VB のアプリケーションフレームワーク（`IsSingleInstance`、`StartupNextInstance` イベント）で実現する。メインフォームは常に非表示のホスト（`HostForm`。`SetVisibleCore` を上書きして、ハンドルは作るが表示しない）にし、終了の条件は「メインフォームを閉じたとき」のままにする。見えるウィンドウ（エクスプローラ・ビューワ）は、ホストが起動の引数と `StartupNextInstance` の引数に従って開く。最後の見えるウィンドウが閉じたら、ホストがスナップショットを保存し（UI スレッドを止めずに待つ）、終わったら自分を閉じる（技術検証 T8 の M0-33・M0-34。自動生成のファイルを引数のために変えずに済み、終了の判断をアプリ側で持てる）。
  - `StartupNextInstance` では `e.BringToForeground = False` にし（隠しのホストを前面に出そうとしないため）、開いたウィンドウをホストが前面に出す。
  - ホストは `Application.OpenForms` に入るので、`OpenForms` を順に見る処理や、`OpenForms(0)` を持ち主にする処理では除く。
  - ログオフ・シャットダウン（`FormClosing` の `CloseReason.WindowsShutDown`）のときは、保存を同期で行う（待っている間にプロセスが終わるため）。
  - 保存が終わってからホストを閉じるまでの処理は最小にする（その間に届いた起動要求は、受け取れずに失われる可能性がある）。
  - 2 つ目の起動の相対パスは、2 つ目のカレントフォルダが渡らないので正しく解釈できない（M2-56）。

## 11. 保存データ

保存場所: `%LOCALAPPDATA%\MarkdownExplorer\`

| ファイル | 内容 | 形式 |
|---|---|---|
| `settings.json` | 設定、索引ルート、除外ルール、ウィンドウの状態 | JSON |
| `index\index.bin` | 名前索引のスナップショット | 独自バイナリ |
| `app.db` | ピン・グループ、利用履歴 | SQLite |
| `fulltext.db` | 本文索引 | SQLite（FTS5） |
| `WebView2\` | WebView2 のユーザーデータ | — |
| `logs\` | ログ（日ごと、7 日間保持） | テキスト |
| `backups\` | ピン・グループの自動バックアップ（直近 10 世代） | JSON |

再構築できないデータ（設定、ルート、除外ルール、ピン、履歴）の保護:

- `settings.json` は、最後の見えるウィンドウを閉じたときに、ホストが UI スレッドの外で保存する（M1-25。ウィンドウの状態は最後に閉じたウィンドウのもの）。一時ファイルに書いてから置き換える。読み込めない（壊れている）ときは、壊れたファイルを `settings.json.broken-<日時>` として残す。正常に読めた最後のものを `settings.json.bak` として 1 世代残しておき、壊れていたときはそれで起動するかを確認する。`.bak` もなければ既定値で起動し、初回セットアップは出さずに通知する（既定値で上書きして、ルートや除外ルールを失わないため）。使用中・権限がないなどでファイルを読めないときは、既定値で起動し、その起動の間は設定を保存しない（読めなかった元のファイルを既定値で上書きしないため）。書き込みは `settings.json.tmp` に書いてから置き換える。起動時の読み込みは、ウィンドウを出す前に 1 回だけ行う（ローカルの小さなファイルのため。`SettingsStore`、`AppServices.LoadSettings`）。
- `app.db` は WAL モードで使い、起動時に `PRAGMA quick_check` で整合性を確かめる。異常があれば別名で退避し、バックアップから復元するか空で作り直すかを利用者に確認する。
- ピン・グループに変更があったら、エクスポートと同じ形式の JSON を `backups\` に保存する。
- `index.bin` と `fulltext.db` はキャッシュなので、壊れていたら作り直す（§4.5）。

`app.db` の主なテーブル:

```sql
CREATE TABLE pin_group (
  id          INTEGER PRIMARY KEY,
  name        TEXT    NOT NULL,
  sort_order  INTEGER NOT NULL,
  collapsed   INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE pin (
  id          INTEGER PRIMARY KEY,
  group_id    INTEGER NOT NULL REFERENCES pin_group(id),
  path        TEXT    NOT NULL,
  alias       TEXT,
  is_folder   INTEGER NOT NULL,
  sort_order  INTEGER NOT NULL,
  created_at  INTEGER NOT NULL
);

-- よく使う（frecency）
CREATE TABLE usage (
  path          TEXT    PRIMARY KEY,
  is_folder     INTEGER NOT NULL,
  score         REAL    NOT NULL,            -- last_used_at 時点のスコア
  use_count     INTEGER NOT NULL,
  last_used_at  INTEGER NOT NULL,
  hidden        INTEGER NOT NULL DEFAULT 0   -- 「よく使うから外す」
);

-- 最近使った
CREATE TABLE recent (
  id         INTEGER PRIMARY KEY,
  path       TEXT    NOT NULL,
  is_folder  INTEGER NOT NULL,
  used_at    INTEGER NOT NULL
);
```

frecency の計算:

```text
現在のスコア = score × 0.5 ^ ((現在時刻 − last_used_at) ÷ 半減期)
利用したとき: score ← 現在のスコア + 1、last_used_at ← 現在時刻
```

- 半減期は既定 14 日。1 回だけ使った項目は約 2 か月で削除対象（現在のスコア 0.05 未満）になり、自然に消える。
- 「よく使うから外す」とした行（`hidden = 1`）は削除の対象外にする（印が消えて、1 回使っただけでまた表示されるのを防ぐため）。

## 12. ログとエラー処理

- ログは `logs\` に日ごとに出力する（既定は Info 以上。設定で Debug）。ファイルは `logs\yyyy-MM-dd.log`。書き込みは専用のスレッドで行い、呼び出し側（UI スレッド）でファイル I/O をしない。今日を含めて 7 日分を残し、古いものは起動時に UI スレッドの外で消す（`FileLog`）。
- 例外は握りつぶさずにログに残し、利用者にはステータスバーや通知で簡潔に伝える。
- 未処理の例外（M1-06）: UI スレッドのもの（アプリケーションフレームワークの `UnhandledException`）はログに残してダイアログで知らせ、アプリは続ける（作業中のウィンドウを失わないため）。バックグラウンドのスレッドのもの（`AppDomain.UnhandledException`）は、.NET がプロセスを終えるので、ログを書き終えてから知らせる。待たれなかった Task の例外（`TaskScheduler.UnobservedTaskException`）は、ログに残すだけにする。画面の文面は `ErrorReport`（例外の種類と内容、続けるか終えるか、ログの場所）。
- 想定内のエラー（アクセス拒否、ファイルなし、ネットワーク切断、タイムアウト）は処理を止めずに記録してスキップする。

## 13. テスト方針

- Core の単体テスト: クエリ解析、各マッチャ、スコアリング、除外ルールの評価、正規化、frecency、文字コード判定、Markdown 変換（期待 HTML との比較）。
- 本体の Platform（Windows 連携）の一部（列挙など）は、テストから本体を参照し（`InternalsVisibleTo`）、一時フォルダの小さな木で動作を確かめる（100 万件の初回フルスキャンの時間は、下のとおり診断用のコマンドで測る）。Core の処理のテストでは、列挙を偽の実装（`FakeDirectoryEnumerator`。メモリの中の木。途中での失敗も再現できる）に差し替える。
- スキャン・差分適用: 一時フォルダにツリーを作って検証する。再スキャン中に変更監視のイベントが届く場合（フォルダの列挙の前後で作成・削除が起きる場合）も検証する。
- 性能テスト: 合成データ 100 万件・300 万件で、検索時間・メモリ・スナップショットの読み書き時間を計測し、01 の性能目標と比べる。
- 初回フルスキャンの時間は、単体テストではなく、診断用のコマンド（隠しのコマンドラインオプション）で、実在するルートを列挙して測る（読むだけで変更しない）。列挙の実装は本体の exe の `Platform` にあって Core のテストから呼べず、一時フォルダに 100 万件を作るのは時間がかかり、ディスクの状態も変えるため。基準は技術検証 T2 の C:\（258 万件を 4 スレッドで 8.6 秒）。
- 手動テストの観点: NAS の切断、OneDrive のクラウドのみのファイル、長いパス、アクセス拒否のフォルダ、巨大なフォルダ、IME での入力。

## 14. UI スレッドで扱う処理

「UI スレッドで I/O をしない」（01 §7.2）を原則とする。ただし次の処理は、UI スレッドで発生するか UI スレッドから呼ぶ必要があるため、それぞれ次のように扱う。

| 処理 | 扱い |
|---|---|
| WebView2 の `WebResourceRequested`（ローカルファイル配信） | イベントは UI スレッドで発生する。`GetDeferral()` で応答を保留し、ファイルはバックグラウンドで読んでから応答する |
| WebView2 のその他のイベント・メソッド | UI スレッドで扱う。重い処理はバックグラウンドへ回す |
| `ShellExecuteEx`、`SHGetFileInfo`、`IFileOperation`、`IShellLink` | バックグラウンドの STA スレッドで呼ぶ（`IFileOperation` は `SetOwnerWindow` で進捗ダイアログの親を指定する） |
| 右クリックメニュー（`IContextMenu`） | メニューの表示とコマンドの実行は UI スレッドで行うしかない。対象の親フォルダの属性を、直近 30 秒以内にバックグラウンドで取得できていれば OS のメニューを出す。そうでなければバックグラウンドで確かめ、確認中と失敗したときはアプリ独自の項目だけを出す（ルートの外のパスにも同じ規則を使う） |
| OS プレビューハンドラ（`IPreviewHandler`） | `SetWindow`・`DoPreview` は UI スレッドで呼ぶ。呼ぶ前に、右クリックメニューと同じ規則で接続を確かめ、タイムアウトを設ける（§8） |
| `FileSystemWatcher` のイベント | スレッドプールで発生する。画面に反映するときは UI スレッドへ渡す |
