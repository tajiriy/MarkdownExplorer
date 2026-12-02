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
