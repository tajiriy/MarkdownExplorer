# T1 の結果（WebView2 + Markdig）

## 環境

| 項目 | 内容 |
|---|---|
| OS | Windows 11 Pro 10.0.26300 |
| ビルド | Visual Studio 2026（18.10.1）の MSBuild、旧形式の vbproj（net48、AnyCPU、`Prefer32Bit=false`。本体と同じ） |
| WebView2 ランタイム | 158.0.4370.45（Evergreen） |
| WebView2 SDK | `Microsoft.Web.WebView2` 1.0.4370.26 |
| Markdig | `Markdig` 1.6.0 |
| JS ライブラリ | highlight.js 11.12.0（`@highlightjs/cdn-assets`）、KaTeX 0.19.1、Mermaid 12.3.0（`get-libs.ps1` で取得） |

## M0-02: 固定の HTML の表示

- net48・64bit（`Environment.Is64BitProcess` が True）で、固定の HTML（日本語を含む）を表示できた。
- `CoreWebView2Environment.CreateAsync` にユーザーデータフォルダを渡し、`%LOCALAPPDATA%\MarkdownExplorer.Spikes\T1-WebView2\WebView2` に作れた（`EBWebView` ができる）。exe の隣に `T1-WebView2.exe.WebView2` は作られない。
- 出力フォルダ（本体の M2-01 に関係する）:
  - `WebView2Loader.dll` は `runtimes\win-arm64\native\`・`runtimes\win-x64\native\`・`runtimes\win-x86\native\` の 3 つに出力され、実行時には `runtimes\win-x64\native\` のものが読み込まれた。配布 zip には `runtimes\` をそのまま入れればよい（x86・arm64 の分は 64bit の Windows では使わないが、小さい〔約 190KB ずつ〕ので外さなくてよい）。
  - WPF 用の `Microsoft.Web.WebView2.Wpf.dll` も出力される。WinForms では使わないので、配布 zip から外す方法を M2-01 で決める（CLAUDE.md の「不要なものは出力しない」）。
  - 参考: 最初に SDK 形式・x64 で作ったときは、x64 の `WebView2Loader.dll` が出力フォルダの直下と `runtimes\win-x64\native\` の両方に出た。形式と `PlatformTarget` で配置が変わるため、スパイクは本体と同じ旧形式・AnyCPU にした（spikes/README.md）。
- スパイクは DPI 非対応（manifest なし）なので、高 DPI では OS が拡大して表示する。本体は M1-01 でモニターごとの DPI に対応する。

## M0-03: Markdig での変換と表示

- `MarkdownPipelineBuilder` に `UsePipeTables`・`UseTaskLists`・`UseEmphasisExtras(Strikethrough)`・`UseAutoLinks`・`UseFootnotes` を指定し、`samples\sample.md` を変換して `NavigateToString` で表示した。GFM の表（列の寄せを含む）、タスクリスト、取り消し線が表示された。
- Markdig は net48 では `System.Memory` 4.6.3 に依存し、出力フォルダに `System.Memory.dll`・`System.Buffers.dll`・`System.Numerics.Vectors.dll`・`System.Runtime.CompilerServices.Unsafe.dll` が加わる（いずれも Microsoft、MIT）。本体に入れるとき（M2-09）は、これらも `THIRDPARTY-NOTICES.txt` に書く。
- `NavigateToString` は 2MB までの制限がある。本体はテンプレートを仮想ホスト経由で読み込み、本文だけを差し替える（04 §7）ので、M0-04 で切り替える。

## M0-04: highlight.js・KaTeX・Mermaid と CSP

- 読み込み方を本体の設計（04 §7）に合わせた。`SetVirtualHostNameToFolderMapping`（`app.mdexplorer.example` → `web`、`DenyCors`）で `template.html` を読み込み、ページの準備ができたら（`ready` のメッセージ）、ホストが本文の HTML を `PostWebMessageAsString` で送って `#content` に差し込む。ページから届いたメッセージは、送り元（`e.Source`）がアプリの資産のときだけ受け付ける。
- CSP は `<meta http-equiv="Content-Security-Policy">` で次のように設定した（04 §7）。`default-src 'none'; script-src https://app.mdexplorer.example; style-src https://app.mdexplorer.example 'unsafe-inline'; img-src https://app.mdexplorer.example https://file.mdexplorer.example https://view.mdexplorer.example data:; font-src https://app.mdexplorer.example; base-uri 'none'; form-action 'none'`
- この CSP の下で、コードの強調表示（VB）、KaTeX の数式（インライン・ブロック）、Mermaid の図（flowchart）がすべて描画された。`securitypolicyviolation` で数えた CSP の違反は 0 件。Mermaid に `'unsafe-eval'` は要らなかった。
- 描画の時間（コード・数式・図を 1 つずつ含む小さな文書。ページの中で測った参考値。正式な測定は M0-08）: 本文（差し込み + 強調表示）2.7 ms、KaTeX 2.0 ms、Mermaid は初回の読み込み（約 5.5MB の解析）を含めて 291.8 ms。01 §7.1 に合わせて、本文・数式・図を分けて記録する。
- 本体への申し送り（06 の M2-22・M2-23 に追記した）:
  - Mermaid（`mermaid.min.js` 約 5.5MB）は、図があるときだけ読み込む（`script` 要素を動的に足す。CSP の `script-src` で許可したホストからなので問題ない）。
  - KaTeX のフォントは woff2（20 ファイル、約 300KB）だけでよい。CSS は woff・ttf も候補に挙げるが、woff2 が読めればそれ以外は要求されない。
  - 取得したファイルの合計は約 6.2MB（Mermaid 5.5MB、KaTeX のフォント 0.3MB、highlight.js 0.13MB など）。

## M0-05: ローカルの画像の配信

### 作り

- 画像の URL は、変換の前に Markdig の構文木（`LinkInline` の `IsImage`）で書き換える。相対パスは Markdown ファイルの場所を基準に絶対パスにし、絶対パス全体を 1 つの区間として `Uri.EscapeDataString` で符号化して `https://file.mdexplorer.example/<符号化したパス>` にした（04 §7）。ホスト付きの `file:` と、スキームのある URL（`https:`・`data:` など）は書き換えない。
  - VB では `document.Descendants(Of LinkInline)()` が `ContainerBlock.Descendants`（型引数がブロックに限られる）に解決されてビルドできない。`MarkdownObjectExtensions.Descendants(Of LinkInline)(document)` と明示して呼ぶ。
- `AddWebResourceRequestedFilter("https://file.mdexplorer.example/*", All)` と `WebResourceRequested` で受け、`GetDeferral` で応答を遅らせ、ファイルは `Task.Run` で読む（`\\?\` を付けて `File.ReadAllBytes`）。`Await` の後は UI スレッドに戻るので、そこで `CreateWebResourceResponse` を作って `Complete` する。
- 要求の URL は `System.Uri` を通さず、文字列のまま取り出して `UnescapeDataString` で戻した（区間の中の `%5C` などを正規化されないように）。そのままのパスで受け取れた。
- 守りの作り（code-reviewer の指摘で加えた）:
  - どの経路でも必ず応答を設定する。`WebResourceRequested` で応答を設定しないと、要求がそのままネットワークへ流れる（`file.mdexplorer.example` の名前解決が外へ出る）ため。想定外の例外（不正な文字を含むパスで `Path.GetExtension` が投げる `ArgumentException` など）は記録して 500 を返す。
  - 画像として読み込む要求（`ResourceContext` が `Image`）にだけ応え、それ以外（文書としての遷移など）は 403 を返す。SVG を文書として開くと、中のスクリプトが CSP なしで動くため（04 §7.1）。フィルタは `All` のままにする（`Image` に絞ると、対象外の要求がネットワークへ流れる）。
  - 返す画像には `X-Content-Type-Options: nosniff` と `Content-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; sandbox` を付ける。
  - 受け付けるパスは、ドライブの絶対パス（`X:\…`）と UNC（`\\server\share\…`）だけにする。`\\?\GLOBALROOT\Device\Mup\server\share\…` のようなデバイス形式は、共有の判定をすり抜けて外部へ SMB で接続できるので拒否する。

### 確かめた結果

検証用の文書は `samples/images-test.md`（相対パスの PNG・遅い PNG・SVG・画像以外・別の共有の UNC・ホスト付きの `file:`・不正な文字を含むパス・デバイス形式のパスを 1 つずつ含む）。

| 文書の開き方 | 配信 | 拒否 | 失敗 |
|---|---|---|---|
| ローカルのパス（`D:\…\samples\images-test.md`） | 3（相対・遅い・SVG） | 3（画像以外・別の共有・デバイス形式） | 1（不正な文字。500） |
| UNC のパス（`\\localhost\D$\…\samples\images-test.md`） | 3（相対パスは同じ共有の UNC になる） | 3（同上。別の共有は読みに行く前に拒否する） | 1（同上） |

- 絶対パスの画像（別のフォルダの PNG を `<C:\…\abs.png>` で参照）も、ローカルと UNC のどちらの文書からも表示された（`scratchpad` の文書で確認。マシンに依存するパスなので `samples` には入れていない）。
- 読み込み中も UI は固まらない: 名前に `slow` を含む画像は 3 秒遅らせて返す（スパイク専用の仕掛け。遅い NAS を模す）。待っている間もほかの画像と本文が表示され、プロセスの `Responding` は True のまま。3 秒後に遅い画像が表示された。
- SVG を指すリンク（生の HTML の `<a href="https://file.mdexplorer.example/…pic.svg">`）をクリックすると、403 のエラーページになり、SVG は文書として開かれなかった。
- ホスト付きの `file:` URL（`file://localhost/C$/…`）は書き換えず、読み込まれなかった。CSP の違反としては報告されなかった（https のページから `file:` を読めない、という WebView2 の制限で先に止まると考えられる）。

### 本体への申し送り（06 に追記した）

- M2-06（許可判定）: 受け付けるパスの形（デバイス形式を拒否）を判定に入れ、テストにする。
- M2-07（配信）: 必ず応答を設定する、`Image` 以外の要求を拒否する、`nosniff` と CSP のヘッダーを付ける、要求の URL は `System.Uri` を通さずに戻す。ネットワークドライブの文字（`Z:` など）で参照した画像は「UNC は同じ共有だけ」の規則にかからない（すでに接続しているドライブなので、新しく外部へ接続する経路にはならない）。この扱いでよいかを決める。
- M2-16（URL の書き換え）: スパイクの書き換えは次の書き方に弱いので、本体ではテストで押さえる。
  - 相対 URL の `?`・`#`（`![](a.svg#gh-dark-mode-only)`、`![](a.png?v=2)`）を取り除いてからパスにする
  - 不正な文字や途中の `:` を含む URL で例外にしない（リンク 1 件ごとに処理し、その画像だけを表示しない。文書全体の表示を失敗させない）
  - ルートからのパス（`/img.png`）とドライブ相対（`C:img.png`）は、Markdown ファイルのドライブ・共有を基準にする（プロセスのカレントディレクトリを基準にしない）
  - 生の HTML の `<img src="docs/logo.png">` も書き換える（サニタイズの段階で）

## M0-06: キー操作・サイドボタン・Ctrl + ホイール

### 作り

- `CoreWebView2.Settings.AreBrowserAcceleratorKeysEnabled = False` と `IsZoomControlEnabled = False` にした（04 §7）。
- キー: フォームの `ProcessCmdKey` と、WebView2 コントロールの `KeyDown` の両方で記録した。
- サイドボタン: ページの JavaScript で `mousedown`・`mouseup` の `button` 3（戻る）・4（進む）を受け、`preventDefault` で既定の動作（履歴の移動）を止めて、ホストへ `postMessage` する。
- Ctrl + ホイール: ページの JavaScript で `wheel`（`passive: false`）を受け、`ctrlKey` のときは `preventDefault` して、向きをホストへ送る。ホストが `ZoomFactor` を 1.1 倍ずつ変える（0.25〜5.0）。

### 確かめた結果

WebView2 の本文をクリックしてフォーカスを置いた状態で、`SendInput` で次の順に送った（記録は閉じたときに `%LOCALAPPDATA%\MarkdownExplorer.Spikes\T1-WebView2\events.log` に書き出す）。

| 入力 | ホストで受けた経路 | ブラウザ既定の動作 |
|---|---|---|
| Ctrl+P | `WebView.KeyDown`（`P, Control`） | 印刷のダイアログは出ない |
| F5 | `WebView.KeyDown`（`F5`） | 再読み込みされない（遷移が起きない） |
| Alt+← | `WebView.KeyDown`（`Left, Alt`） | 戻らない |
| Ctrl+F | `WebView.KeyDown`（`F, Control`） | ブラウザの検索バーは出ない |
| Ctrl+プラス／Ctrl+マイナス | `WebView.KeyDown`（`Oemplus, Control`／`OemMinus, Control`） | ズームしない |
| サイドボタン（戻る・進む） | ページからのメッセージ（`back`・`forward`） | 履歴を移動しない（遷移が起きない） |
| Ctrl + ホイール（上・下） | ページからのメッセージ → ホストが `ZoomFactor` を 1.10 → 1.00 に変えた | ブラウザのズームはしない |

- **アクセラレータキーは `ProcessCmdKey` には来ず、WebView2 コントロールの `KeyDown` に来る。** WinForms の WebView2 コントロールは、`AcceleratorKeyPressed` を受けると `KeyDown` を発生させる（`CoreWebView2Controller` は公開されていない）。本体では、ショートカットの処理を 1 か所にまとめ、フォームの `ProcessCmdKey`（WinForms のコントロールにフォーカスがあるとき）と `WebView.KeyDown`（WebView2 にフォーカスがあるとき）の両方から呼ぶ。
- Ctrl や Alt を単独で押したとき（`ControlKey`・`Menu`）も `KeyDown` に来る。ショートカットの判定では修飾キーだけの押下を無視する。
- 文字の入力・矢印キー・PageDown など、アクセラレータでないキーは WebView2 の中で処理される（スクロールなど。ホストには来ない）。04 §7 の「WebView2 の中の動作のままにする」と合う。
- テスト用の入力の注意（`spikes/tools/sendinput.ps1`）: 対象のウィンドウがすでに前面にあるときに Alt を押すと、フォームがメニューの操作に入り、次の入力が失われる。前面に出すための Alt は、前面にないときだけ押す。

## M0-07: SmartScreen の無効化と外部への通信

### 作り

- `CoreWebView2.Settings.IsReputationCheckingRequired = False` で SmartScreen を止めた（比べるため、環境変数 `T1_KEEP_SMARTSCREEN=1` のときは止めない）。
- ページからの要求は、DevTools プロトコルの `Network.enable` と `Network.requestWillBeSent` ですべて記録し、アプリの仮想ホスト・`data:`・`blob:`・`about:` 以外を「外部」として数えた。
- ランタイムが自分で行う通信は、スパイクのプロセスとその子孫（`msedgewebview2.exe`）の TCP 接続を、起動から 25 秒間 0.3 秒ごとに `Get-NetTCPConnection` で調べた（`spikes/tools/net-watch.ps1`）。ループバックは除く。
- ブラウザの追加の引数は、環境変数 `T1_BROWSER_ARGS` で `CoreWebView2EnvironmentOptions` に渡せるようにした（比べるための仕掛け）。

### 確かめた結果（`samples/sample.md` の表示。外部画像なし）

| 条件 | ページからの外部への要求 | ランタイムの外部への TCP 接続 |
|---|---|---|
| A: SmartScreen 有効、引数なし | 0 件 | 1 本（`40.99.x.x:443`） |
| B: SmartScreen 無効、引数なし | 0 件 | 1 本（`40.99.x.x:443`） |
| C: B + `--disable-background-networking` | 0 件 | 1 本（`40.104.x.x:443`） |
| D: C + `--disable-component-update --disable-domain-reliability --no-pings --disable-features=msSmartScreenProtection` | 0 件 | 1 本（`40.99.x.x:443`） |

- **ページからの外部への要求は起きない**（完了条件）。テンプレート・JS ライブラリ・画像は、すべてアプリの仮想ホストから読み込まれた。
- **ランタイムの接続を 1 本、止められなかった。** どの条件でも、起動から約 6 秒後に、WebView2 のブラウザのプロセス（`--type` なし。ネットワークサービスではない）が Microsoft のアドレス（40.96.0.0/12 の範囲）へ 443 番で 1 本つないだ。
  - Chromium の NetLog（`--log-net-log`）にはこの接続が出ない。Chromium のネットワークの仕組みの外（Edge 独自の設定の配信や診断データなど）からの通信と考えられる。
  - 接続先のホスト名は、OS の DNS のキャッシュからも逆引きからも分からなかった。
  - これを止めるには、OS のポリシー（レジストリ）で WebView2 の診断データなどを止める必要があると考えられる。ユーザーの環境を変えることになり、アプリから設定できる範囲の外なので、試していない。
- 01 §7.2 の「WebView2 についても、アプリから設定できる範囲で通信を止める（SmartScreen の無効化など）」に対しては、SmartScreen を止める（`IsReputationCheckingRequired = False`）だけにする。ブラウザの追加の引数は、この接続に効果がなく、副作用（必要な部品の更新が止まるなど）のおそれがあるので、本体では付けない（07 §1 に記録した）。

## M0-08: 100KB の Markdown の表示時間

### 測り方

- 01 §7.1 の「Markdown プレビュー」の測り方に合わせた。テンプレートは読み込み済みの状態（プレビューペインと同じ）で、始点はホストの読み込みの前（「選択後の待ちが終わった時点」にあたる）、終点はページが本文を差し込んで強調表示し、次のフレームの描画が終わった時点（`requestAnimationFrame` の後の `setTimeout`）でホストへ送る `bodyPainted` の受信。KaTeX と Mermaid はその後に処理し、別に記録する。
- 読み込みと Markdig の変換は `Task.Run` で UI スレッドの外で行う（本体と同じ）。
- 文書: リポジトリの仕様書（02・04・03・01 の順に連結）の先頭から、100KB（102,400 バイト）を超えない最後の見出しの手前まで（102,234 バイト、1,226 行。表の行 422、コードブロック 14、Mermaid の図 4〔1 つはコードブロックの中〕、数式なし）。作り方:

```powershell
$text = (Get-Content docs\02-functional-spec.md, docs\04-architecture.md, docs\03-ui-spec.md, docs\01-requirements.md -Raw -Encoding UTF8) -join "`n"
$cut = $text.Length
while ([Text.Encoding]::UTF8.GetByteCount($text.Substring(0, $cut)) -gt 102400) { $cut = $text.LastIndexOf("`n## ", $cut - 1) }
[IO.File]::WriteAllText("large.md", $text.Substring(0, $cut), (New-Object Text.UTF8Encoding($false)))
```

- 環境変数 `T1_RENDER_REPEAT=9` で、1 回目の後に同じ文書を 9 回表示し直した。`T1_WARMUP=1` では、最初に `samples\sample.md` を表示（空打ち）してから測った。

### 結果（Debug ビルド。Release でも大きくは変わらないと考えられるが、本体の M2 で確かめる）

| 場面 | 本文の表示（合計） | 内訳 | Mermaid（4 図） |
|---|---|---|---|
| 起動直後の 1 回目（空打ちなし。2 回起動） | 460.3 ms／398.4 ms | 変換 228.3／182.6 ms、ページの描画待ち 213.1／205.7 ms | 317.5／316.7 ms（スクリプトの読み込みを含む） |
| 2〜10 回目（同じ起動の中） | 33.3〜71.9 ms | 読み込み 1 ms 未満、変換 1.5〜4.8 ms、ページの本文 3〜5 ms、描画待ち 24〜60 ms | 134〜165 ms |
| 空打ちの後の 1 回目（3 回起動） | 155.7／196.5／165.7 ms | 変換 7.6〜9.3 ms、ページの描画待ち 141〜179 ms | 224〜246 ms |
| 空打ち自体（`sample.md`） | 255〜338 ms | 変換 169〜244 ms | — |

- **目標（300ms）は、2 回目以降と、空打ちの後の初回で満たす。** 起動直後の初回だけは 400〜460 ms かかる。
  - 原因の半分は Markdig の初回の変換（約 200 ms。JIT のため。2 回目以降は 2 ms 前後）。もう半分は、大きな文書の最初のレイアウト（約 200 ms）。
  - 起動後のアイドルのときに、小さな文書で変換と表示を空打ちしておけば、Markdig の分は消え、ページの分も 140〜180 ms に下がる。本体では M2-19a で行う（06 に追加した）。
- KaTeX は数式がないので 0 ms。Mermaid は初回にスクリプト（約 5.5MB）の読み込みが加わる。図は本文の表示の後に描くので、本文の表示は待たせない。
- この文書の表示でも、ページからの外部への要求は 0 件だった。

## 後片付け

- `%LOCALAPPDATA%\MarkdownExplorer.Spikes\` は、M0 が終わったら削除してよい（スパイクのユーザーデータだけが入っている）。
