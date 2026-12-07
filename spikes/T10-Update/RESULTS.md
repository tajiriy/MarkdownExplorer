# T10: 自動更新の作りの技術検証（M4-61a）

2026-12-07。Windows 11、.NET Framework 4.8（64bit）。`.\spikes\build-spike.ps1 T10-Update` でビルドし、`T10-Update.exe <コマンド>` で動かした。

## replace（`File.Replace`）

作業フォルダ（一時フォルダ）で、`a.dll` を `a.dll.new-update` で置き換え、元を `a.dll.old-update` に退避する。

| 場合 | 結果 |
|---|---|
| 退避先（`.old-update`）が前から残っている | 成功。退避先は上書きされる（中身は今回の元のファイル） |
| 置き換える先を、ほかが読み取りで開いている（削除を許さない） | `IOException`（使用中）。やり直しで待つ作り（04 §10.1 の (3)）でよい |
| 置き換える先を、ほかが削除を許して開いている | 成功 |
| 戻し: `File.Replace(<名前>.old-update, <名前>, Nothing)` | 成功（退避先はなくなる） |

→ 04 §10.1 の (3) の「退避先が前から残っていれば先に消す」は、なくても動くが、前の残りを今回の退避と取り違えないように、仕様どおり先に消す。

## redirect（net48 の `HttpClient`。`AllowAutoRedirect = False`）

公開のリポジトリ（`cli/cli`）のアセットの `browser_download_url` で確かめた。

| 段 | 答え |
|---|---|
| 0 | 302、`Location` は `https://release-assets.githubusercontent.com/...`（本文の大きさ 0） |
| 1 | 転送先を自分で GET して 200（大きさ 1,971 バイト） |

- TLS は `ServicePointManager.SecurityProtocol = SystemDefault`（OS の既定。TLS 1.2 以上）。
- `HttpClientHandler.DefaultProxyCredentials` は net48 で使える（コンパイルと実行で確かめた）。
- → 04 §10.1 のとおり、自動の転送を切り、転送先が HTTPS であることを確かめてから自分で追う作りでよい。

## window（持ち主のない、アクティブにしないウィンドウ）

入力欄にフォーカスのあるフォームの上に、`ShowWithoutActivation = True`・持ち主なし・タスクバーに出すフォームを `Show` した。

- 前面（アクティブ）は元のフォームのまま、入力欄のフォーカスも残る（打っている文字は元のフォームに入り続ける）。
- 新しいフォームは、元のフォームより Z 順で上に出る（見える）。
- → 02 §11.2 の「起動時の確認の知らせは、アクティブにせず既定のボタンを置かない」は、この作りで実現できる。

## アプリで確かめたこと（M4-66・M4-67。2026-12-07）

- VB のアプリケーションフレームワークの `OnInitialize` の時点で読んでいるアセンブリは 10 個で、`MarkdownExplorer.Core`・`Newtonsoft.Json` を含まない（Debug だけの環境変数 `MDEXPLORER_DEBUG_INIT_ASSEMBLIES` で書き出して見た）。更新中の印を持った状態で起動すると、窓を出さずに終了コード 0 で終わり、引数が `%TEMP%` のファイルに残る。
- 0.9.0 を起動しておき、別のフォルダの 0.9.1（版を上げた写し）を `.md` で起動すると、0.9.1 はすぐ終わり、0.9.0 が引数を受けてビューワを開いた（版の先頭 2 つが同じ exe は、単一インスタンスで同じアプリ）。
