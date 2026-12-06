# T9: 簡易編集のランごとの contenteditable（M4-47a）

2026-12-06。WebView2 1.0.4370.26（NuGet）、WebView2 ランタイム 158、Windows 11、150% の画面。本体と同じく `AreBrowserAcceleratorKeysEnabled = False` にし、アプリのキーは WinForms の WebView2 の `KeyDown`（`AcceleratorKeyPressed`）で受けた。ページは、行の中の span（`data-run`）を 1 つずつ `contenteditable`（`spellcheck` なし、`tabindex="-1"`）にした。入力は `spikes/tools/sendinput.ps1` で送り、ページとホストの出来事を `%TEMP%\t9-quickedit.log` に書いて読んだ。

| 確かめたこと | 結果 |
|---|---|
| カーソルがランの外へ出ない | ランの先頭で ← を押しても、先頭のまま（`T:3@0`）。別のランへは移らない |
| 境目のクリック | 文字の境目（左のランの終わりと、右の強調の始めの間）をクリックすると、左のランに入った |
| 空になったラン | Ctrl+A・Delete で中身を消すと子のノードは 0 になるが、ランは編集の入れ物のまま残り、続けて打った文字はランに入った |
| `<mark>` の中 | ランの中の `<mark>` の文字の間で打っても、ランの `textContent` に入る（子のノードは 3 のまま） |
| リンクの中のラン | クリックで、遷移を止めて（`click` の `preventDefault`）カーソルを置けた |
| 目印の違う `data-run` | ページが `contenteditable` にしないので、クリックしてもカーソルは入らず、打っても何も起きない |
| Enter | `keydown` の Enter（`isComposing` が false）で `blur` でき、改行は入らない |
| IME の確定の Enter | 変換中のキーは `key=Process`・`keyCode=229`。確定の Enter も `key=Process`・`keyCode=229`・`isComposing=true` で来るので、編集を終えずに済む。確定の後は、`isComposing` が false の `input` は来ず、`compositionend` だけが来る（ランの文字は `compositionend` でも送る必要がある） |
| `beforeinput` | `formatItalic`（Ctrl+I）は止められる（`cancelable`）。`insertText` も止められる。`insertCompositionText` は止められない |
| 貼り付け | `paste` を止め、`document.execCommand('insertText')` で改行を空白にした文字を入れられた |
| Ctrl+Z | ホストの `KeyDown` に来て、`Handled` にするとページには届かない（ブラウザの元に戻すは働かない） |
| Esc | ホストの `KeyDown` に来る。`Handled` にしなければページの `keydown` に届き、ページが `blur` できる |
| Ctrl+I・End・Home・← など | ホストの `KeyDown` にも来るが、`Handled` にしなければページの動作になる |
| 右クリック | `contextmenu` は `button=2`。押した所のランにフォーカスとカーソルが入る |
| Shift+F10 | `contextmenu` は `button=-1`（マウスとは `button` で見分けられる。`pointerType` はどちらも "mouse"）。`clientX`・`clientY` は文字のカーソルの位置 |
| WinForms へフォーカスが移ったとき | ランで `focusout`（`relatedTarget` なし）と `window` の `blur` が起きた。戻すと、前のランに一度 `focusin` が来てから、クリックしたランに移った |
| Tab | `tabindex="-1"` のランでは止まらず、次のリンクへ移り、もう一度でページの外へ出た |

## 本体への当てはめ

- 04 §7.4 の作り（ランごとの `contenteditable`、ホストは Ctrl+Z を `KeyDown` で取り、Esc は直している間だけページへ渡す）は、そのまま使える。
- ランの文字は、`input`（`isComposing` が false）と `compositionend` の両方で送る。Enter で編集を終えるのは、`isComposing` でなく、`keyCode` が 229 でないときだけ。
- キーで出したメニューは `button !== 2` で見分け、位置はページの `clientX`・`clientY`（文字のカーソル）を使う。
- 送った入力では確かめられない、実際の日本語入力の候補の窓の位置・変換の取り消し（Esc）は、アプリで確かめ、実機の確認（07 §3）にも積む。
