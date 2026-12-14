# T12: アプリへのドロップで受ける「実体のないもの」と画像（M4-153）

2026-12-12。06 §7.34 の 29 回目の要望（外からのドロップ。メールはメールのファイル、画像は PNG）の前に、受け取り方を確かめた。

## 作ったもの

- `source`: 実体のないもの（`FileGroupDescriptorW` + `FileContents`）と画像（`PNG`・`CF_DIB`）を渡すドラッグの元の窓。OLE の `IDataObject` を自前で実装した（WinForms の `DataObject` は `FileContents` の `lindex` と IStream・IStorage を渡せない）。見本（`SampleKind`）:
  - `Hglobal`: HGLOBAL の中身 2 つ（`メモ.txt`・`フォルダ\中.txt`）とフォルダ 1 つ（`FD_ATTRIBUTES` の `FILE_ATTRIBUTE_DIRECTORY`）
  - `Stream`: IStream の中身 100KB（添付ファイルと同じ形。終わりに置いたまま渡す）
  - `Storage`: IStorage の中身（Outlook〔クラシック〕のメールと同じ形。件名のストリーム `__substg1.0_0037001F` だけ。名前は `Re: 会議の件?.msg`〔使えない文字を含む〕）
  - `Big`: IStream の中身 50MB
  - `Png`・`Bitmap`: 名前のない画像（PNG のデータ・`CF_DIB`）
  - `Escape`: 入る先の外を指す名前（`..\外.txt`）
  - 項目をドラッグすると渡す（本体のアプリでの確かめにも使う）。「落とした後は渡さない」にすると、`DoDragDrop` が返った後の `GetData` を断る（Outlook の真似）。`--clip <見本>` で起動するとクリップボードに入れ、`--clip <見本> --marshal <ファイル>` ではデータオブジェクトをマーシャリングしてファイルに書く（ドラッグの受け手と同じく、別のプロセスから元のオブジェクトを直接呼ぶ形。マウスなしで確かめるため）
- `read <フォルダ>`: クリップボードを読んで書き出す。`readm <ファイル> <フォルダ>`: マーシャリングしたデータオブジェクトを直接呼んで書き出す（`Reader.Extract`。本体の `Platform.DropPayload` の下書き）

## 結果

別のプロセスから元のデータオブジェクトを直接呼ぶ形（ドラッグの受け手と同じ。`readm`）:

| 見本 | 結果 |
|---|---|
| Hglobal | 2 つとも書けた（`TYMED_HGLOBAL` を含む組で求めて HGLOBAL が返る）。フォルダの項目は `FileContents` を求めずに作る |
| Stream | 102,400 バイト。7 ms。**元は終わりに置いたまま渡すことがあるので、読む前に `Seek(0)` する**（失敗したら今の位置から読む） |
| Storage | `StgCreateStorageEx`（`STGFMT_STORAGE`）で複合ファイルを作り、`IStorage.CopyTo` → `Commit` で 2,560 バイトの `.msg` になった（先頭 `D0 CF 11 E0`。件名のストリームが入っている）。12 ms |
| Big | 52,428,800 バイト。172 ms（IStream を 80KB ずつ読んでローカルに書く）。UI スレッドで読むと、50MB の添付ファイルでもこの程度の止まり |
| Escape | 名前に `..` がある。本体では落とさない（02 §5.4） |

- 求める `FORMATETC` は `lindex` = 項目の番号、`tymed` = `TYMED_HGLOBAL Or TYMED_ISTREAM Or TYMED_ISTORAGE`（元が渡せる媒体を選ぶ）。返った `STGMEDIUM.tymed` で読み分け、読んだら `ReleaseStgMedium`。
- 名前（`FILEDESCRIPTORW` は 592 バイト。名前は先頭から 72 バイト目、`WCHAR[260]`）は `FD_ATTRIBUTES` があれば `dwFileAttributes` の `FILE_ATTRIBUTE_DIRECTORY` でフォルダを見分ける。

クリップボード（`OleGetClipboard`。`read`）:

| 見本 | 結果 |
|---|---|
| Png | PNG のデータを読めた |
| Bitmap | WinForms の `DataObject` で包んで `DataFormats.Bitmap` を取ると、`CF_DIB` が Bitmap になり、PNG で保存できた（64×48） |
| Hglobal・Stream・Storage・Big | 名前（`FileGroupDescriptorW`）は読めたが、**`FileContents`（`lindex` ≥ 0）は OLE のクリップボードの仲立ちが `DV_E_FORMATETC` で断り、元のプロセスに求めが届かなかった**（媒体の組を変えても同じ）。元が .NET の自前のデータオブジェクトのときの動き。Outlook など本物の元でクリップボードから読めるかは確かめていない |

## 本体への当てはめ

- ドロップ（DragDrop の中）では、`DragEventArgs.Data` を `System.Runtime.InteropServices.ComTypes.IDataObject` として、元のオブジェクトを直接呼ぶ（上の `readm` と同じ形）。中身は落とした間に UI スレッドで、ローカルの一時フォルダへ書き出す（50MB で 0.2 秒ほど。02 §5.4・04 §14）。
- 貼り付け（Ctrl+V）では、画像（PNG・ビットマップ）は読める。実体のないものは、元のアプリによって `FileContents` を読めないことがある（上）。読めなければ何も作らずに「クリップボードの中身を読めませんでした」と知らせる（02 §5.4）。
- 名前は、一覧の名前の変更と同じ規則で整え（使えない文字を「_」に替える・Windows が使う名前・長すぎる名前）、`..`・絶対パス・ドライブを含む名前の項目は落とさない（Core の `DroppedNames`）。
- Outlook（クラシック）の本物のメール・添付ファイル、ブラウザの画像、新しい Outlook は、07 §3 で利用者に確かめてもらう。


## 付け足し: フォルダの見張りと祖先の名前の変更（M4-161 のため。spec-reviewer の指摘で試した）

`%TEMP%` の下に `w\a\b\c` を作り、PowerShell 7 で `FileSystemWatcher` を `w\a\b` に張って試した（.NET Framework の見張りも同じ共有の指定〔読み・書き・削除〕でディレクトリを開く）。

| 操作 | 結果 |
|---|---|
| 見張っているフォルダ（`b`）の祖先（`a`）の名前の変更 | 失敗（アクセス拒否） |
| 見張っているフォルダ（`b`）自身の名前の変更 | できる |
| 見張りを外した後の祖先の名前の変更 | できる |
| 見張っているフォルダの祖先をごみ箱へ（シェルの操作） | できた |

- ツリーで開いたフォルダをそれぞれ見張ると、その祖先の名前を（ほかのアプリからも）変えられなくなる。ツリーの見張りは、ローカルの固定ドライブごとにルートから 1 つにする（02 §4.1。07 §1 の 410）。
- 一覧の表示中のフォルダの見張り（今まで）も同じなので、アプリの中で表示中のフォルダの祖先の名前を変える・移す・消すときは、先に外す（02 §4.1・04 §14）。

## 付け足し: アプリでの確かめ用の元と先（M4-199a。2026-12-14）

07 §3 の #85〜#92 をアプリで確かめるときに、標準エクスプローラの代わりに使うものを足した（ほかのアプリの窓を操作しないため。08 §1）。

- `source --files <フォルダ>`: 見本「Files」で、そのフォルダの直下の項目を、標準エクスプローラと同じ形で渡す（`ShellDrag`。`SHParseDisplayName` → `SHCreateDataObject` → `IDragSourceHelper.InitializeFromWindow` → `SHDoDragDrop`。ドラッグの絵つき）。ほかの見本は絵を渡さない。
- `target <フォルダ> --only <フォルダ> [--delay <ミリ秒>]`: 落とす先の窓。ファイルの一覧を受けて、`<フォルダ>` へ移す（Ctrl ならコピー。リンクは記録だけ）。`--only` のフォルダの下の項目だけを扱い、`--only` がなければ何も動かさない。`--delay` なら、ドロップを返してからその時間をおいて移す（受けた後に別のスレッドで移す先の真似）。
- 確かめで分かったこと: 表示中のフォルダの祖先をアプリのツリーからドラッグすると、ドロップの中ですぐ移す先には移せたが、ドロップを返してから 400 ms おいて移す先は「アクセスが拒否されました」で断られた（アプリは `DoDragDrop` が返るとすぐ一覧の見張りを張り直すため）。標準エクスプローラがどちらの形で移すかは、07 §3 の #88 の 5 で利用者に確かめてもらう。
