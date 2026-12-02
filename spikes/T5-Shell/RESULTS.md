# T5 の結果（シェル連携）

## 環境

| 項目 | 内容 |
|---|---|
| OS | Windows 11 Pro 10.0.26300 |
| ビルド | Visual Studio 2026（18.10.1）の MSBuild、旧形式の vbproj（net48、AnyCPU、`Prefer32Bit=false`）、Debug |
| ネットワーク | NAS の共有をドライブ `Z:` に割り当て済み（読み取りだけに使った） |

## 注意: 画面がロックされた状態での検証

M0-21 の途中から、PC の画面がロックされていた（ユーザーの離席中。`LogonUI.exe` が動いている）。このため、ウィンドウを前面に出す・ポップアップのメニューを画面に出す・キーを送る、という確認ができなかった。自分のウィンドウを `PrintWindow` で画像にすることはできる。画面に出すことが必要な確認は、[07-decision-log.md](../../docs/07-decision-log.md) §3 に積んで、ユーザーに頼む。

## M0-21: OS 標準の右クリックメニュー（1 つのフォルダの中の項目）

### 作り

- `ShellInterop.vb`: `IShellFolder`・`IContextMenu`・`IContextMenu2`・`IContextMenu3` の COM のインターフェイス（vtable の順に並べる。派生のインターフェイスも基底のメソッドから並べ直す）と、`SHParseDisplayName`・`SHBindToParent`・`CreatePopupMenu`・`TrackPopupMenuEx`・`GetMenuItemInfoW` などの宣言。
- `ShellContextMenu.vb`: パスごとに `SHParseDisplayName` で PIDL を作り、`SHBindToParent` で親フォルダの `IShellFolder` と子の PIDL を得て、`GetUIObjectOf` で `IContextMenu` を作る。`QueryContextMenu`（`CMF_NORMAL | CMF_EXPLORE | CMF_CANRENAME`）でメニューに項目を入れ、`TrackPopupMenuEx`（`TPM_RETURNCMD`）で表示し、選ばれた番号を `InvokeCommand` で実行する。動詞（`copy` など）を、メニューを出さずに実行することもできる。使い終わったら、メニューを壊し、COM を解放し、PIDL を `ILFree` する。
- `TrackPopupMenuEx` の前に、持ち主のウィンドウを `SetForegroundWindow` で前面に出す（前面にないと、メニューが出ない・閉じられないことがある）。

### 確かめた結果

- **メニューの項目**（`T5-Shell.exe verbs <一時フォルダの a.txt と b.md>`）: 標準の項目（開く、編集、印刷、切り取り、コピー、ショートカットの作成、削除、名前の変更、プロパティ）に加えて、シェル拡張の項目（OneDrive に移動、Microsoft Defender でスキャン、メモ帳で編集、Code で開く、パスのコピー、共有など）が入った。動詞（`open`・`copy`・`delete`・`rename`・`properties`・`copyaspath` など）も取れた。
  - 「アクセスを許可する」のサブメニューは、開くまで中身が空のまま（サブメニューを開いたときにメッセージを転送する必要がある。M0-22）。「送る」は最初から中身が入っていた。
- **コマンドの実行**: `properties` の動詞を実行すると、「a.txtのプロパティ」のダイアログが開いた（ウィンドウの一覧で確認）。`copy` の動詞もエラーなく実行できたが、この環境ではクリップボードを読めなかったので、中身は確かめていない。
- **メニューの表示**（`TrackPopupMenuEx`）: メニューのウィンドウ（`#32768`）は作られたが、画面がロックされていたため、画面に出ることと、選んだ項目が実行されることは目で確かめていない（07 §3 に積んだ）。
- **`QueryContextMenu` の時間**（同じプロセスで 3 回作った。1 回目はシェル拡張の読み込みを含む）:

| 対象 | 1 回目 | 2 回目 | 3 回目 |
|---|---|---|---|
| ローカルのファイル（一時フォルダ） | 680.7 ms | 183.8 ms | 178.4 ms |
| NAS のファイル（`Z:\…\*.m4a`） | 946.9 ms | 149.4 ms | 280.4 ms |
| NAS のフォルダ（`Z:\00_ドキュメント`） | 318.3 ms（IContextMenu を作るところから 795.3 ms） | 260.2 ms | 299.8 ms |

- 右クリックしてからメニューが出るまで、2 回目以降でも 0.15〜0.3 秒かかる。1 回目は 0.7〜1 秒。04 §14 のとおり UI スレッドで行うので、その間は画面が止まる。本体では、起動後のアイドルのときに 1 回空打ちしてシェル拡張を読み込んでおくと、最初の右クリックが速くなる見込み（M3 の右クリックメニューのタスクに申し送った）。
