# T11: zip の圧縮と、zip の中を見る・変える（M4。06 §7.26）

2026-12-10。Windows 11 Pro（10.0.26300）、日本語（OEM・ANSI のコードページは 932）、64bit。`%TEMP%\mdexplorer-t11` の中だけで作って消した。

```powershell
.\spikes\build-spike.ps1 T11-Zip
.\spikes\T11-Zip\bin\Debug\net48\T11-Zip.exe        # 操作の印は FOF_NO_UI（既定）
.\spikes\T11-Zip\bin\Debug\net48\T11-Zip.exe 40     # 印を 16 進で渡す（40 = FOF_ALLOWUNDO。画面を出す）
```

## 確かめたこと

| 項目 | 結果 |
|---|---|
| シェルの zip フォルダーへの圧縮（空の zip〔終わりの印だけの 22 バイト〕を作り、`IFileOperation.CopyItem` で中へコピー。`FOF_NO_UI`） | `PerformOperations` は `S_OK` を返すが、`GetAnyOperationsAborted` が True で、何も書かれない（zip は 22 バイトのまま）。フォルダ 1 つ・ファイル 2 つ・2,000 ファイルのどれも同じ |
| 同じ操作を、画面を出す印（`FOF_ALLOWUNDO`）で | 2 分たっても終わらない（メッセージを回さない STA スレッドで、zip フォルダーの処理が止まる）。プロセスを止めて片付けた |
| zip の中の項目のシェルの項目（`SHCreateItemFromParsingName("…\a.zip\docs\README.md")`） | 上の圧縮が書けなかったので、空の zip では 0x80070002（見つからない）。`System.IO.Compression` で作った zip では作れる（下の Shift_JIS の zip） |
| zip の中の名前の変更（シェル。`IFileOperation.RenameItem`、`FOF_NO_UI`） | 圧縮と同じく aborted=True で、何も変わらない |
| Shift_JIS の名前の zip（UTF-8 の印〔一般目的フラグのビット 11〕なし）を `ZipArchive` で読む | エンコーディングを渡さなくても（システムの既定のコードページ 932 で）正しく読める。932 を渡しても同じ |
| UTF-8 の印のある名前 | `ZipArchive` は印を見て UTF-8 で読む（932 を渡しても印のある項目は UTF-8） |
| 長いパス（320 文字）の zip | `System.IO.Compression` は `\\?\` を付けた `FileStream` で読める。シェルの項目は `\\?\` なしの 320 文字で作れ、`\\?\` 付きでは 0x80070057 |
| `System.IO.Compression` で 2,000 ファイル（各 10KB の文章、合計 20MB）を圧縮（`ZipFile.CreateFromDirectory`、Optimal、Debug） | 6.4 秒（269,644 バイト）。ファイルごとに開く時間が大きい（ウイルス対策の検査を含む）。本体では進み具合を出し、取り消せるようにする |

## 結論

- **シェル（zip フォルダー）には任せない。** `IFileOperation` では、画面を出さないと中止扱いになり、出すと止まる。標準エクスプローラは zip フォルダーのドロップ先（`IDropTarget`）で行い、非同期で別のスレッドが書くので、アプリから結果・取り消し・エラーを受け取りにくい。
- **zip は自前で読み書きする。** 読むのと新しく作るのは `System.IO.Compression`（`ZipArchive`。zip64 にも対応）。名前は、書くときは UTF-8（印を立てる。.NET は ASCII でない名前に印を立てる）、読むときは印がなければシステムの既定のコードページ（日本語の Windows では 932。標準エクスプローラと同じ）。
- **zip の中の変更（削除・名前の変更・中へのコピー・新しいフォルダ）は、Core に書き直しの処理を作る。** 変えない項目は、圧縮したデータをそのまま写す（`ZipArchive` の更新モードは、項目の圧縮したデータをメモリに読み込み、名前の変更には中身の圧縮し直しが要るため使わない）。同じフォルダの一時ファイルに書いてから置き換え、途中で失敗しても元の zip を壊さない。
- ファイルは `\\?\` を付けて読み書きする（長いパス。04 §4.3）。シェル API には渡さない。
