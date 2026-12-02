# T6 の結果（OS のプレビューハンドラ）

## 環境

| 項目 | 内容 |
|---|---|
| OS | Windows 11 Pro 10.0.26300（画面の DPI 144〔150%〕） |
| Office | Microsoft 365（クイック実行、x64、16.0.20625.20142）。プレビューハンドラは Excel・Word・PowerPoint の各 previewer |
| ビルド | Visual Studio 2026 の MSBuild、旧形式の vbproj（net48、AnyCPU、`Prefer32Bit=false`）、Debug。本体と同じく、`App.config` の `DpiAwareness` で PerMonitorV2、`app.manifest` で `supportedOS`（Windows 10） |
| 見本 | `make-samples.ps1` で、Office に同梱のテンプレート（`BillingStatement.xltx`・`AdjacencyLetter.dotx`・`QuizShow.potx`）の本体の種類を書き換えて作った `sample.xlsx`・`sample.docx`・`sample.pptx`（一時フォルダの中） |

- 画面がロックされた状態で確かめた（T5 の `RESULTS.md` の注意と同じ）。自分のウィンドウを `PrintWindow`（`spikes/tools/capture-window.ps1`）で画像にして、表示を確かめた。
- 確かめる前に、ユーザーの Office（EXCEL・WINWORD・POWERPNT）が動いていないことを確かめた。スパイクも、動いていれば何もせずに中止する（code-reviewer の指摘で足した）。ハンドラは `-Embedding` 付きの別のプロセスとして起動する。

## M0-27: OS のプレビューハンドラで xlsx を表示する

### 作り

- `PreviewHost.vb`: 拡張子からハンドラの CLSID を `AssocQueryString(ASSOCSTR_SHELLEXTENSION, "{8895b1c6-…}")` で引き、標準エクスプローラと同じく `CoCreateInstance(CLSCTX_LOCAL_SERVER)` で別のプロセスに作る。初期化は `IInitializeWithStream` → `IInitializeWithItem` → `IInitializeWithFile` の順に、ハンドラが対応しているものを使う（`--init=` で指定もできる）。`SetWindow`（パネルのハンドルと大きさ）→ `DoPreview` で表示し、パネルの大きさが変わったら `SetRect`、切り替え・終了のときは `Unload` → `FinalReleaseComObject`。
- すべての呼び出しは UI スレッド（STA）で行う。
- `T6-PreviewHandler.exe show <ファイル>`: 表示して、時間・パネルの子ウィンドウ・関係するプロセスを記録する。

### 結果

| ファイル | ハンドラ（プロセス） | 対応する初期化 | 作成 | 初期化まで | `DoPreview` まで | 表示 |
|---|---|---|---|---|---|---|
| sample.xlsx | Excel previewer（`EXCEL.EXE -Embedding`） | file だけ | 626〜1669 ms | 1.9〜3.2 秒 | 2.1〜3.5 秒 | パネルいっぱいにシートが表示された（画像で確認） |
| sample.docx | Word previewer（`WINWORD.EXE -Embedding`） | file だけ | 1038 ms | 1.9 秒 | 2.4 秒 | 文書が表示された（画像で確認） |
| sample.pptx | PowerPoint previewer（`POWERPNT.EXE -Embedding`） | file だけ | 447〜912 ms | 0.6〜1.1 秒 | 0.9〜1.2 秒 | 子ウィンドウ（`childClass`、表示中、パネルと同じ大きさ）とスクロールバーはできたが、画像では白いまま（下の注意） |

- **xlsx はパネルに表示できた（完了の条件を満たす）。** 時間は、Office のプロセスがまだ動いていない状態からのもの（1 回目は Excel の起動を含む）。
- **Office のハンドラは `IInitializeWithFile` にだけ対応していた**（stream・item は非対応）。ハンドラがファイルを自分で開くので:
  - クラウドのみのファイルは、表示するとダウンロードされる（02 §6.1 のとおり、ボタンを押したときだけ表示する）。
  - 長いパス（260 文字超）を渡せるかは、ハンドラ次第（未確認）。
- **DPI を本体と同じ PerMonitorV2 にしないと、表示がずれる。** 最初は DPI に対応しない状態で作り、Excel の表示がパネルの一部（約 6 割）にしか広がらなかった。PerMonitorV2 にすると、ハンドラの子ウィンドウがパネルと同じ大きさ（843×408）になった。本体は 04 §1 のとおり PerMonitorV2 なので問題ない。
- 表示中のメモリ: Office のプロセスが 1 つあたり約 150〜200 MB（プライベート）。ホスト側（このプロセス）の増加は数 MB。
- **注意（pptx）**: PowerPoint は画像（`PrintWindow`）では白いままだった。描画に DirectX を使うため、画面のロック中の `PrintWindow` では写らない可能性がある。表示されるかは目で確かめる（07 §3）。
- **注意（Word のプロセスが残る）**: スパイクを閉じた後（`Unload` と解放の後）、`POWERPNT.EXE` と `EXCEL.EXE` は 1 分以内に終わったが、`WINWORD.EXE -Embedding` は 8 分以上残った（確かめた後、自分が起動したものなので終了させた）。M0-28 で、解放の後のプロセスの残り方を確かめる。
