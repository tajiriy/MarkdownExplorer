# T1 の結果（WebView2 + Markdig）

## 環境

| 項目 | 内容 |
|---|---|
| OS | Windows 11 Pro 10.0.26300 |
| ビルド | Visual Studio 2026（18.10.1）の MSBuild、旧形式の vbproj（net48、AnyCPU、`Prefer32Bit=false`。本体と同じ） |
| WebView2 ランタイム | 158.0.4370.45（Evergreen） |
| WebView2 SDK | `Microsoft.Web.WebView2` 1.0.4370.26 |
| Markdig | `Markdig` 1.6.0 |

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

## 後片付け

- `%LOCALAPPDATA%\MarkdownExplorer.Spikes\` は、M0 が終わったら削除してよい（スパイクのユーザーデータだけが入っている）。
