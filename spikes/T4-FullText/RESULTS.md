# T4 の結果（本文索引。SQLite FTS5 trigram）

## 環境

| 項目 | 内容 |
|---|---|
| OS | Windows 11 Pro 10.0.26300 |
| ディスク | NVMe SSD |
| ビルド | Visual Studio 2026（18.10.1）の MSBuild、旧形式の vbproj（net48、AnyCPU、`Prefer32Bit=false`） |

## M0-16: パッケージの比較と選定

`T4-FullText.exe probe` で、メモリの上のデータベースを開き、SQLite の版・FTS5 が有効か・trigram の索引での検索を確かめた（最初は 2 つのパッケージを両方参照して比べ、採用しなかった方は参照から外した）。

| 項目 | Microsoft.Data.Sqlite 10.0.15 | System.Data.SQLite 2.0.4（`System.Data.SQLite.Core` 1.0.x 系は未評価） |
|---|---|---|
| 対応フレームワーク | netstandard2.0（net48 で動く）。最新の 11.0.0 は net10.0 だけで、netstandard2.0 をやめた | net471・netstandard2.0・netstandard2.1 |
| ネイティブの SQLite | 依存の `SQLitePCLRaw.bundle_e_sqlite3` 2.1.13 が `e_sqlite3.dll` を持つ（出力フォルダの `runtimes\win-x64\native\` と `runtimes\win-x86\native\` に置かれる。64bit では x64 のものを読み込む） | 2.0.4 のパッケージはマネージドの DLL だけで、ネイティブの SQLite を含まない（別に用意する必要がある）。比較のとき、もう一方のパッケージの `e_sqlite3.dll` を使って動いていた |
| SQLite の版 | 3.53.3 | 3.53.3（上のとおり、借りたネイティブのもの） |
| FTS5 | 有効（`sqlite_compileoption_used('ENABLE_FTS5')` = 1） | 同じ（ただし借りたネイティブでの結果） |
| trigram の索引 | `CREATE VIRTUAL TABLE … USING fts5(body, tokenize='trigram')` が作れ、`MATCH '"仕様書"'` が日本語で一致し、英字は大文字小文字を区別しない | 同じ（同上） |
| 2 文字の語 | trigram の索引は 3 文字以上で働くので、`LIKE '%仕様%'` で探す（02 §3.9 のとおり） | 同じ |
| ライセンス | MIT（Microsoft.Data.Sqlite）、Apache-2.0（SQLitePCLRaw）、パブリックドメイン（SQLite 本体） | パブリックドメイン |
| 出力に加わる DLL | `Microsoft.Data.Sqlite.dll`、`SQLitePCLRaw.core.dll`・`batteries_v2.dll`・`provider.dynamic_cdecl.dll`、`runtimes\win-x64|x86\native\e_sqlite3.dll`（約 2.0MB／1.5MB） | `System.Data.SQLite.dll` とネイティブの SQLite（別途） |

- **Microsoft.Data.Sqlite 10.0.15 を採用する。** ネイティブの SQLite（FTS5 有効、trigram が使える 3.53.3）をパッケージだけで揃えられ、旧形式・AnyCPU の本体でも `runtimes\` から 64bit のものが読み込まれる。
- 注意: Microsoft.Data.Sqlite は 11.0.0 で netstandard2.0 をやめたので、本体は 10.x に留まる（10.x の更新が止まったときの扱いは、05 のリスクの表に足した）。
- System.Data.SQLite 2.0.4 は、ネイティブの SQLite を別のパッケージから用意する必要があり、組み合わせの手間と検証が増えるので採用しない。
- 従来の `System.Data.SQLite.Core` 1.0.x 系（最新 1.0.119、2024-09）は `SQLite.Interop.dll` を同梱するが、今回は評価していない（Microsoft.Data.Sqlite で要件を満たしたため）。Microsoft.Data.Sqlite 10.x の更新が止まったときの移り先の候補として、05 §2 のリスクの表に書いた。

## M0-17: 合成 Markdown 1 万件の取り込みと、3 文字以上の語の検索時間

### 測り方

- `T4-FullText.exe ingest 10000 8192`: 合成の Markdown（`SyntheticMarkdown.vb`。平均 8KB〔±50%〕、日本語の段落・英語の段落・見出し・箇条書き・コードブロックを混ぜる。語は固定の語に、無作為なかな・カタカナ・英字の語を混ぜて trigram の種類を増やす）を 1 万件作り、一時フォルダの `fulltext.db` に 04 §6 のスキーマで取り込む。本文は NFKC 正規化だけ。500 件ずつ 1 トランザクション、WAL。最後に WAL を書き戻してからファイルの大きさを測る。
- `T4-FullText.exe search`: 読み取り専用で開き、`MATCH` の件数（`count(*)`）と、上位 100 件を `bm25()` の順に、パスと抜粋（`snippet()`）を読み終えるまでの時間を測る。各クエリを 1 回空打ちしてから 5 回測り、最小と中央値を出す。一覧の描画は含まない。Release ビルド。
- 合成の文書は固定の語の数が少ないので、よくある語（`仕様書` など）はほぼすべての文書に現れる。一致が多いほど `bm25()` で並べる件数が増えるので、検索の時間としては厳しい側の条件になる。
- 測った時間には、一致の総数を数える `count(*)` と、上位 100 件を読むクエリの 2 本が入る（本体で総数を出さないなら、その分だけ厳しい側）。`MATCH` の対象の列は `{title body}` に絞った（M0-19 のかなの列があっても条件をそろえるため）。
- 5 回の値は、空打ちの後の暖まった状態。接続を開いて最初の検索（空打ち。OS のファイルキャッシュは残っている）の時間も別に出した。再起動直後の冷えた状態は測っていない。
- 取り込みの時間には、合成の文書を作る時間と NFKC 正規化の時間も入る（データベースへの書き込みだけの時間ではない）。

### 結果

| 項目 | 値 |
|---|---|
| 文書 | 10,000 件、本文の合計 78.9 MB（UTF-8） |
| 取り込みの時間 | 16,531〜16,651 ms（1 件あたり 1.7 ms。文書を作る時間を含む） |
| データベースの大きさ | 266.9 MB（本文の 3.4 倍） |
| 接続を開いて最初の検索（`"仕様書"`） | 78.9 ms |

| クエリ（`MATCH`、対象は `{title body}`） | 一致 | 最小 | 中央値 |
|---|---|---|---|
| `"仕様書"` | 9,927 | 53.8 ms | 56.1 ms |
| `"スケジュール"` | 9,933 | 57.6 ms | 60.7 ms |
| `"markdown"` | 9,932 | 71.9 ms | 73.8 ms |
| `"performance"` | 9,935 | 79.5 ms | 89.6 ms |
| `"仕様書" "議事録"`（AND） | 9,857 | 55.0 ms | 57.4 ms |
| `"かきくけ"`（一致なし） | 0 | 0.1 ms | 0.1 ms |
| `"xyzzyq"`（一致なし） | 0 | 0.1 ms | 0.1 ms |

- **3 文字以上の語の検索は、ほぼ全件が一致する語でも 54〜90 ms（接続を開いて最初でも 79 ms）で、目標（200ms）を満たす。** 一致が少なければ 1 ms 未満。列を絞らない場合（最初の測定）は 52〜77 ms だった。
- 索引の大きさは本文の 3.4 倍（04 §6 の「本文の数倍」のとおり）。1 万件・80MB の本文で約 270MB になる。設定画面の統計で見せる（02 §2.6）。
