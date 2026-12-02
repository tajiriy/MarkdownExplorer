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

- 右クリックしてからメニューが出るまで、2 回目以降でも 0.15〜0.3 秒かかる。1 回目は 0.7〜1 秒。04 §14 のとおり UI スレッドで行うので、その間は画面が止まる。本体では、起動後のアイドルのときに 1 回空打ちしてシェル拡張を読み込んでおくと、最初の右クリックが速くなる見込み（M3 の右クリックメニューのタスクに申し送った。効果は M3-24 で測る）。

## M0-22: サブメニューと「送る」（IContextMenu2/3 へのメッセージの転送）

### 作り

- メニューの表示中に持ち主のウィンドウ（フォーム）に届く `WM_INITMENUPOPUP`・`WM_MEASUREITEM`・`WM_DRAWITEM`・`WM_MENUCHAR` を、フォームの `WndProc` で受けて `IContextMenu3.HandleMenuMsg2`（なければ `IContextMenu2.HandleMenuMsg`）へ転送する。転送して処理されたら、結果を `m.Result` に入れて、既定の処理には回さない。
- 確認用に、メニューを表示せずに、サブメニューごとに `WM_INITMENUPOPUP` を転送してから中身を一覧にする動作（`verbs-sub`）と、表示の文字列で項目を探して実行する動作（`invoke-text`）を足した。

### 確かめた結果

- **サブメニューの中身**（`T5-Shell.exe verbs-sub <a.txt>`）: 転送しないと空だったサブメニューに中身が入った。
  - 「アクセスを許可する」: アクセスを削除する、特定のユーザー...
  - 「プログラムから開く」（転送しないとメニューに出なかった）: Visual Studio Code、メモ帳、Microsoft Store を検索する、別のプログラムを選択
  - 「送る」: Bluetooth デバイス、デスクトップ（ショートカットを作成）に加えて、ドキュメント、メール受信者、圧縮（zip 形式）フォルダー
- **「送る」の中身は後から入る**: `WM_INITMENUPOPUP` の直後は「Bluetooth デバイス」「デスクトップ」の 2 つだけのことがあり、メッセージを処理しながら 1.5 秒待つと残りが入った。実際の表示では `TrackPopupMenuEx` のメッセージのループの中で入るので、問題にならない見込み（目で確かめるのは 07 §3）。
- **サブメニューの項目の実行**（`T5-Shell.exe invoke-text zip <一時フォルダの a.txt>`）: 「送る」→「圧縮（zip 形式）フォルダー」を実行すると、一時フォルダに `a.zip` ができた（2 回目は `a (2).zip`）。
- **描画**（アイコン付きの項目の `WM_MEASUREITEM`・`WM_DRAWITEM`）: 画面のロック中で確かめられなかった（07 §3 に積んだ）。この 2 つは、処理したら TRUE を返す決まりなので、ハンドラーが結果を書かなかったときは 1 を返すようにした（code-reviewer の指摘）。
- `invoke-text` は、確認のために同じサブメニューへ `WM_INITMENUPOPUP` を 2 回送っているが、問題なく動いた。実際の表示では、`TrackPopupMenuEx` がサブメニューを開くたびに 1 回送る。

## M0-23: 親フォルダの異なる複数の項目の、IFileOperation でのコピーと削除

### 作り

- `FileOperation.vb`: `IFileOperation`（`CLSID_FileOperation`）を作り、`SetOwnerWindow`・`SetOperationFlags` の後、項目ごとに `SHCreateItemFromParsingName` で `IShellItem` を作って `CopyItem`・`DeleteItem` で積み、最後に 1 回だけ `PerformOperations` を呼ぶ。取り消されたかは `GetAnyOperationsAborted` で見る。
- OS の「ごみ箱へ移動するときに確認しない」の設定は `SHGetSettings(SSF_NOCONFIRMRECYCLE)` の `fNoConfirmRecycle`（3 番目のビット）で読める。
- 確かめたファイルはすべて一時フォルダ（`scratchpad\t5op`）の中のもの。ネットワーク上の項目の代わりに、同じ一時フォルダを UNC のパス（`\\localhost\C$\…`）で指定した。

### 確かめた結果

| 操作 | フラグ | 結果 |
|---|---|---|
| コピー: `dirA\x1.txt` と `dirB\y1.txt`（親が異なる）を `dest` へ | `FOF_ALLOWUNDO \| FOF_NOCONFIRMMKDIR` | 1 回の `PerformOperations` で 2 件ともコピーされた（153 ms。短いので進捗ダイアログは出ない） |
| ごみ箱へ: `dest\x1.txt` と `dirB\y1.txt`（親が異なる。ローカル） | `FOF_ALLOWUNDO` | 確認は出ず、2 件ともごみ箱へ移った（352 ms）。この PC の OS の設定は「確認しない」（`fNoConfirmRecycle` = True。Windows の既定） |
| ごみ箱へ: `\\localhost\C$\…\dirA\z1.txt`（UNC） | `FOF_ALLOWUNDO` | 「ファイルの削除」の確認のダイアログが出た（UNC はごみ箱に入らないので、完全に削除する前の確認）。答えずにプロセスを止めたので、ファイルは残った |

- **ローカルの項目は、OS の設定が「確認しない」のとき、確認なしでごみ箱へ移った。** ただしこれだけでは、OS の設定に従っているのか、常に確認しないのかを区別できない。設定を「確認する」に変えたときに確認が出るかは、OS の設定を変える必要があるので確かめていない（07 §3 の #3）。確認が出なければ、本体（M3-13）では `SHGetSettings` の値を読んで、自前で確認を出す（Q16）。
- **ごみ箱に入らない項目（UNC）は、`FOF_NOCONFIRMATION` を付けていなければ、完全に削除する前の確認が出た。** 02 §5.4・05 §3 の Q16 の決定のうち「ごみ箱に入らない項目は確認する」は、`FOF_ALLOWUNDO` だけを付ければ満たせる。`FOF_WANTNUKEWARNING` は、`FOF_NOCONFIRMATION` を付けるときだけ要る。
- `PerformOperations` の結果（M0-23 の続き）: スパイクは、失敗の HRESULT でも `GetAnyOperationsAborted` が True なら「取り消し」として扱っている。本体（M3-12）では、ユーザーの取り消し（`COPYENGINE_E_USER_CANCELLED` など）とエラーによる中断を分けてログに残す。
- 進捗ダイアログ（大きなファイルや多数のファイルのとき）は、画面のロック中で目で確かめていない（07 §3 の #3 に含めた）。
- 注意: 確かめるために、一時フォルダの 2 つの小さなファイル（`mdexplorer-t5-x1.txt`、`mdexplorer-t5-y1.txt`）がごみ箱に入っている。消してかまわない。

## M0-24: シェル API が 260 文字を超えるパスを扱えるか

### 作り

- `LongPathProbe.vb`（`T5-Shell.exe longpath <長いパスのファイル> <コピー先の一時フォルダ>`）: 一時フォルダの中に作った 430 文字のパスのファイル（M0-09 の `t2long`）で、各シェル API を「そのままのパス」と「`\\?\` を付けたパス」の両方で呼んだ。
- `ShellExecuteEx` は `open` の動詞ではなく `properties` の動詞（`SEE_MASK_INVOKEIDLIST`）で試した。`open` だと、関連付けのアプリ（メモ帳など）が、ユーザーの開いている既存のウィンドウにファイルを開くことがあり、確かめた後に閉じるとユーザーの作業を壊すおそれがあるため。
- 条件: OS の `LongPathsEnabled` は 0（既定。無効）。スパイクには `longPathAware` の manifest もない（本体は M1-01a で付ける）。

### 結果（430 文字のパス）

| シェル API | そのままのパス | `\\?\` を付けたパス |
|---|---|---|
| `SHGetFileInfo`（アイコン・種類） | 成功（アイコンあり、種類「テキスト ドキュメント」） | 失敗（戻り値 0） |
| `SHParseDisplayName`（PIDL） | 成功 | 失敗（`E_INVALIDARG`） |
| 右クリックメニュー（`GetUIObjectOf`・`QueryContextMenu`） | 成功（項目 31 行） | 失敗（PIDL が作れない） |
| `IFileOperation` でコピー（`SHCreateItemFromParsingName`） | 成功（コピー先にファイルができた） | 失敗（`E_INVALIDARG`） |
| `ShellExecuteEx`（`properties`） | 成功（要求が通った） | 成功（要求が通った） |
| `explorer /select` | 確かめていない（標準エクスプローラのウィンドウが開くので、画面のロック中では選択の状態を確かめられない。07 §3） | 同左 |

- **この PC（Windows 11、10.0.26300、`LongPathsEnabled` = 0）では、シェル API は 260 文字を超えるパスをそのまま渡せば扱えた。`\\?\` を付けると失敗する。** 01 §7.3・04 §4.3 の「シェル API への渡し方は T5 の結果に従う」に対しては、**シェル API には `\\?\` を付けずに渡す**（ファイル I/O だけに付ける）。
- `ShellExecuteEx` の `properties` は、どちらのパスでも `TRUE` を返したが、ダイアログが実際に開いたかは非同期で、確かめていない。
- 注意: 動作環境の Windows 10 22H2（01 §6）では確かめていない。シェルの長いパスの扱いは OS の版で違う可能性がある。M3-29a（長いパスを扱えない操作は通知して中止する）では、失敗したときに通知する作りにしておく。

## M0-25: SHGetFileInfo・IShellLink がクラウドのみのファイルのダウンロードを起こすか

### 作り

- `CloudProbe.vb`（`T5-Shell.exe cloudprobe <API> <ファイル> [<API> <ファイル> ...]`）: API を 1 つ呼び、呼ぶ前・直後・5 秒後のファイルの属性を記録する。クラウドのみの印（`FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS`・`RECALL_ON_OPEN`・`OFFLINE`。04 §9）が消えれば、ダウンロードが起きたと分かる。
- API: `attr`（属性を読むだけ。基準）、`icon`（`SHGetFileInfo` の `SHGFI_ICON`・`SHGFI_TYPENAME`）、`icon-attr`（`SHGFI_USEFILEATTRIBUTES` を付ける）、`lnk`（`IShellLink` で .lnk を読み込み `GetPath`）、`lnk-resolve`（さらに `Resolve`。`SLR_NO_UI`・`SLR_NOUPDATE`・`SLR_NOSEARCH`・`SLR_NOTRACK`・`SLR_NOLINKINFO`）。`.lnk` では、リンク先の属性も記録する。
- ファイルの中身もリンクも変更しない（`Load` は `STGM_READ`、`Resolve` は `SLR_NOUPDATE`）。

### 結果

- 一時フォルダの普通のファイル（`.md` と、それへの `.lnk`）で、すべての API が動き、属性が変わらないことを確かめた（`SHGetFileInfo` は .md で 22〜45 ms、.lnk で 108〜142 ms。`IShellLink` の読み込みと解決は 12〜53 ms）。
- **クラウドのみのファイルでは確かめていない。** ダウンロードが起きると OneDrive のファイルの状態が変わる（ユーザーの環境を変える）ため、06 §1.3 に従って、07 §3 #5 に手順を積んだ。
  - 手順の組み立て（code-reviewer の指摘を反映）: `.md` のアイコンはレジストリから決まり、ファイルを読まない見込みなので、アイコンをファイルから読む `.exe` と `.lnk`（自身がクラウドのみ）も試す。リンク先のダウンロードを見る `lnk`・`lnk-resolve` では、`.lnk` 自身は OneDrive の外に置く（`Load` は `.lnk` の中身を読むので、`.lnk` がクラウドのみだとそれ自体がダウンロードされ、結果が紛らわしくなる）。
- 結果が出るまでは、本体は 04 §9 の安全側の扱いのまま実装する（クラウドのみのファイルのアイコンは `SHGFI_USEFILEATTRIBUTES` で拡張子から取り、`.lnk` は解決しない）。確認の結果、ダウンロードを起こさない API が分かれば、その扱いを緩める（アイコンの M1-12、ショートカットの M1-15・M2-30a で反映する）。

## T5 のまとめ（M0-26）

### 判定

- **採用。** 右クリックメニュー（サブメニュー・「送る」を含む）、親フォルダの異なる項目のコピー・削除、長いパスは、VB.NET／.NET Framework 4.8 から動いた。05 §1 の T5 の結果欄に記録した。
- 残り（07 §3）: メニューの表示とサブメニューの描画（#1・#2）、ごみ箱の確認の OS の設定への追従と進捗ダイアログ（#3）、`explorer /select` の長いパス（#4）、クラウドのみのファイルでのダウンロードの有無（#5）。どれも、結果によって変わるのは本体の実装の細部（自前の確認を出すか、など）で、採否は変わらない。

### Q7（COM interop を C# のライブラリに分けるか）の材料

| 観点 | T5 で分かったこと |
|---|---|
| 書けるか | `IShellFolder`・`IContextMenu`・`IContextMenu2/3`・`IFileOperation`・`IShellItem`・`IShellLinkW` を、`ComImport`・`InterfaceType(InterfaceIsIUnknown)`・`PreserveSig` で宣言して呼べた。構造体（`CMINVOKECOMMANDINFOEX`・`MENUITEMINFO`・`SHFILEINFO`・`SHELLEXECUTEINFO`）の `MarshalAs` も問題ない。C# の `unsafe`（ポインタ）が要る場面はなかった（`IntPtr` と `Marshal` で足りた） |
| 量 | 宣言（`ShellInterop.vb`）約 170 行、右クリックメニュー（`ShellContextMenu.vb`）約 280 行、`IFileOperation`（`FileOperation.vb`）約 120 行。本体の `Platform/` も同程度の見込み |
| VB 固有の手間 | 引数の属性の書き方（`<MarshalAs(...)> name As Type`）、16 進数の型（`&H...UI`）、`Option Strict` での明示の変換（`DirectCast`・`CUInt`）、整数のあふれの検査（T2 のハッシュでは `Long` で計算して切り詰めた）。どれも書き方を覚えれば済み、設計に影響しない |
| 注意点 | 派生のインターフェイス（`IContextMenu3` など）は、基底のメソッドから vtable の順に並べ直す（C# でも同じ）。メニューの表示中のメッセージの転送は、フォームの `WndProc` で行う（VB でそのまま書けた） |
| C# に分ける場合の得失 | 得: Web の資料・サンプルの多くが C# で、宣言をそのまま写せる。失: プロジェクトと言語が 1 つ増え、ビルド（旧形式の vbproj と SDK 形式の csproj の混在）とレビューの手間が増える |

- T5 だけで見ると、**VB のままで書け、C# に分ける必要はない**見込み。T6（プレビューハンドラのホスト。`IPreviewHandler`・`IInitializeWithFile` など）の結果と合わせて、M0-37 で決める（06 §1.3。M1-10 の前に決める）。
