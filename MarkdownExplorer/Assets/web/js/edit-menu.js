// 簡易編集の右クリックメニュー（M4-53・M4-124・M4-239）: ホストのメニューへの知らせと、メニューを出している間のキー・行の強調・ダブルクリック。
(function (page) {
  'use strict';
  const state = page.state;
  const { content } = page;

  // ---- 簡易編集: 右クリック・ソースの編集・同期・検索の後のカーソル（02 §7.7、04 §7.4。M4-53） ----
  // element を含む、目印の合ういちばん内側のブロック（なければ null）
  function editBlockOf(element) {
    let node = element && element.nodeType === 1 ? element : (element ? element.parentElement : null);
    while (node && node !== content && content.contains(node)) {
      if (page.editIndex(node, 'data-block') >= 0) return node;
      node = node.parentElement;
    }
    return null;
  }

  // 画面の上端にかかるブロック（キーで出したメニューで、文字のカーソルがないとき）
  function topEditBlock() {
    const rect = content.getBoundingClientRect();
    const element = document.elementFromPoint(Math.max(rect.left + 8, 1), 8);
    const block = element ? editBlockOf(element) : null;
    if (block) return block;
    const blocks = content.querySelectorAll('[data-block]');
    for (let i = 0; i < blocks.length; i++) {
      if (page.editIndex(blocks[i], 'data-block') < 0) continue;
      const r = blocks[i].getBoundingClientRect();
      if (r.bottom > 0 && r.height > 0) return blocks[i];
    }
    return null;
  }

  // ---- 段落の中の行（02 §7.7、04 §7.4。M4-124） ----
  // 描くときに Core が段落の各行の始めと段落の終わりに置いた空の目印（<span class="edit-break" data-break="目印:段落:行">）から、右クリックした所の
  // 段落と行を求める。段落は入れ子にならないので、1 つの段落の目印は文書の順に続いて並ぶ

  // 目印の段落と行（目印が今のものでなければ null）
  function editBreakOf(mark) {
    const value = mark.getAttribute('data-break') || '';
    const prefix = state.editToken + ':';
    if (value.indexOf(prefix) !== 0) return null;
    const parts = value.substring(prefix.length).split(':');
    if (parts.length !== 2) return null;
    const block = Number(parts[0]);
    const line = Number(parts[1]);
    return Number.isInteger(block) && block >= 0 && Number.isInteger(line) && line >= 0 ? { block: block, line: line } : null;
  }

  // 文字の位置（node・offset）の行: 位置の前のいちばん近い目印の行。段落の終わりの目印より後ろ（次の目印が同じ段落のものでない）・目印がなければ null。
  // 返すのは段落・行と、行の範囲（目印から次の目印まで。強調に使う）
  function editLineAt(node, offset) {
    if (!state.editToken || !node || !content.contains(node)) return null;
    const marks = content.querySelectorAll('span.edit-break[data-break^="' + state.editToken + ':"]');
    if (marks.length === 0) return null;
    const point = document.createRange();
    try {
      point.setStart(node, offset);
    } catch (e) {
      return null;
    }
    point.collapse(true);
    // 位置より前（同じ所を含む）の最後の目印を、文書の順の並びから二分探索で探す
    const at = document.createRange();
    let low = 0, high = marks.length - 1, found = -1;
    while (low <= high) {
      const middle = (low + high) >> 1;
      at.setStartBefore(marks[middle]);
      at.collapse(true);
      if (at.compareBoundaryPoints(Range.START_TO_START, point) <= 0) {
        found = middle;
        low = middle + 1;
      } else {
        high = middle - 1;
      }
    }
    if (found < 0 || found + 1 >= marks.length) return null;
    const mark = editBreakOf(marks[found]);
    const next = editBreakOf(marks[found + 1]);
    if (!mark || !next || next.block !== mark.block) return null;
    const range = document.createRange();
    range.setStartAfter(marks[found]);
    range.setEndBefore(marks[found + 1]);
    return { block: mark.block, line: mark.line, range: range };
  }

  // 対象の行に薄い背景を付ける・消す（メニューを閉じたら、ホストの editmenuclose で消す）
  function showEditLine(range) {
    if (window.CSS && CSS.highlights && typeof Highlight === 'function') CSS.highlights.set('edit-line', new Highlight(range));
  }
  function clearEditLine() {
    if (window.CSS && CSS.highlights) CSS.highlights.delete('edit-line');
  }

  // 編集モードの右クリック・Shift+F10 は、WebView2 のメニューを止めて、対象をホストへ送る（ホストがアプリのメニューを出す）。キーで出したもの
  // （button が -1。技術検証 T9）は、文字のカーソルのあるラン（なければ画面の上端にかかるブロック）を対象にする（M4-47a）。入力欄の中は、
  // ふつうのメニューのまま。入力欄を出している間の、入力欄の外の右クリックは、メニューを出さずに入力欄へ戻す（先に確定か取り消しをしてもらう。
  // 入力欄のブロックの番号と、メニューの操作で変わる行がずれないように）
  document.addEventListener('contextmenu', function (event) {
    if (!state.editToken || page.inEditor(event.target)) return;
    event.preventDefault();
    if (state.sourceEditor || state.insertEditor) {
      page.focusEditor();
      return;
    }
    const keyboard = event.button === -1;
    const activeRun = page.editRunOf(document.activeElement);
    const target = keyboard ? activeRun : event.target;
    let block = target ? editBlockOf(target) : null;
    if (!block && keyboard) block = topEditBlock();
    // キーで出したメニューの位置: 文字のカーソルの右下（取れなければランの右下）、ランがなければブロックの左上の少し内側。マウスはホストがカーソルの位置に出す
    let x = event.clientX;
    let y = event.clientY;
    if (keyboard && activeRun) {
      let r = null;
      const selection = window.getSelection();
      if (selection && selection.rangeCount > 0) {
        const rects = selection.getRangeAt(0).getClientRects();
        if (rects.length > 0) r = rects[rects.length - 1];
      }
      if (!r) r = activeRun.getBoundingClientRect();
      x = r.right;
      y = r.bottom;
    } else if (keyboard && block) {
      const r = block.getBoundingClientRect();
      x = r.left + 8;
      y = Math.max(0, r.top) + 8;
    }
    // 位置は WebView2 の中の物理的な px にして送る（CSS の px に devicePixelRatio〔倍率と DPI〕を掛ける。WebView2 の描く倍率は、モニターを移った直後などに
    // フォームの DPI とずれることがあるので、ホストでは掛けない）
    const scale = window.devicePixelRatio || 1;
    const message = { type: 'editmenu', token: state.editToken, keyboard: keyboard, x: x * scale, y: y * scale };
    if (block) message.block = page.editIndex(block, 'data-block');
    const cell = target && typeof target.closest === 'function' ? target.closest('td, th') : (target && target.parentElement ? target.parentElement.closest('td, th') : null);
    const table = cell ? cell.closest('table') : null;
    if (table && content.contains(table) && page.editIndex(table, 'data-block') >= 0) {
      message.table = page.editIndex(table, 'data-block');
      message.row = cell.parentElement.rowIndex;
      message.column = cell.cellIndex;
    }
    // 段落の中なら、右クリックした所（キーでは文字のカーソル）の行も送り、メニューを出している間その行を強調する（M4-124）。キーで出してカーソルが
    // ないとき・ブロックの外の位置では送らない
    clearEditLine();
    let node = null, offset = 0;
    if (keyboard) {
      const selection = window.getSelection();
      if (activeRun && selection && selection.rangeCount > 0) {
        const r = selection.getRangeAt(0);
        node = r.startContainer;
        offset = r.startOffset;
      }
    } else if (typeof document.caretRangeFromPoint === 'function') {
      const r = document.caretRangeFromPoint(event.clientX, event.clientY);
      if (r) {
        node = r.startContainer;
        offset = r.startOffset;
      }
    }
    const line = block && node && block.contains(node) ? editLineAt(node, offset) : null;
    if (line) {
      message.paragraph = line.block;
      message.line = line.line;
      showEditLine(line.range);
    }
    // ランの上なら、そのランと選んだ範囲（リンクの項目。M4-231）。キーでは文字のカーソルのラン、マウスは右クリックしたラン
    page.addLinkTarget(message, (keyboard ? activeRun : page.editRunOf(event.target)) || null);
    // メニューごとの番号。同じ番号の editmenuclose が届くまで、メニューを出している間とする（M4-239）
    state.editMenuId++;
    state.editMenuOpen = true;
    message.id = state.editMenuId;
    window.chrome.webview.postMessage(message);
  });

  // ---- 右クリックメニューを出している間（02 §7.7、04 §7.4。M4-239） ----
  // ホストのメニューは、本文（別のプロセスの窓）のクリック・キーを受け取れないので、ページが知らせる。クリック・ホイールと、メニューのキーでないキーでは
  // 閉じる頼み（editmenudismiss）を送り、そのまま通す。メニューのキー（↑↓←→・Home・End・Enter・Esc・修飾キーなしの A〜Z）は、本文には効かせずに
  // ホストへ送る（editmenukey。ホストがメニューの窓へ送る）。Shift・Ctrl・Alt・Windows のキーだけでは何もしない。WebView2 がホストへ先に回すキー
  // （矢印・Esc など）は、ホストが同じ規則で扱い、ここへは来ない
  const EditMenuKeys = new Set(['ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight', 'Home', 'End', 'Enter', 'Escape']);
  const ModifierKeys = new Set(['Shift', 'Control', 'Alt', 'Meta', 'OS']);
  function dismissEditMenu() {
    if (!state.editMenuOpen) return;
    state.editMenuOpen = false;
    window.chrome.webview.postMessage({ type: 'editmenudismiss', id: state.editMenuId });
  }
  window.addEventListener('pointerdown', dismissEditMenu, true);
  window.addEventListener('wheel', dismissEditMenu, { capture: true, passive: true });
  window.addEventListener('keydown', function (event) {
    if (!state.editMenuOpen || ModifierKeys.has(event.key)) return;
    const menuKey = !event.isComposing && event.keyCode !== 229 && !event.ctrlKey && !event.altKey && !event.metaKey && !event.shiftKey &&
      (EditMenuKeys.has(event.key) || (event.keyCode >= 65 && event.keyCode <= 90));
    if (!menuKey) {
      dismissEditMenu();
      return;
    }
    event.preventDefault();
    event.stopImmediatePropagation();
    window.chrome.webview.postMessage({ type: 'editmenukey', id: state.editMenuId, key: event.keyCode });
  }, true);

  // 入力欄を出している間の Esc は、フォーカスが入力欄の外（本文の別の所）にあっても入力欄を取り消す（03 §5.2。入力欄の中の Esc は、入力欄で扱う）
  document.addEventListener('keydown', function (event) {
    if ((!state.sourceEditor && !state.insertEditor) || event.key !== 'Escape' || event.isComposing || event.keyCode === 229) return;
    if (page.inEditor(event.target)) return;
    event.preventDefault();
    if (state.sourceEditor) page.closeSourceEditor(true); else page.escapeInsertEditor();
  });

  // 直せない所のダブルクリック（ホストがステータスバーに「ソースを編集」で直せることを出す）
  content.addEventListener('dblclick', function (event) {
    if (!state.editToken || page.editRunOf(event.target) || page.inEditor(event.target)) return;
    // 図のダブルクリックは図の編集を頼む（入力欄を出している間は頼まずに入力欄へ戻る。M4-128）
    const diagram = event.target && typeof event.target.closest === 'function' ? event.target.closest('pre.mermaid, div.mermaid') : null;
    const index = diagram && content.contains(diagram) ? page.editIndex(diagram, 'data-block') : -1;
    if (index >= 0) {
      if (state.sourceEditor || state.insertEditor) {
        page.focusEditor();
      } else {
        window.chrome.webview.postMessage({ type: 'editdiagramopen', token: state.editToken, block: index });
      }
      return;
    }
    window.chrome.webview.postMessage({ type: 'editdenied' });
  });

  // ほかのファイルへ渡すもの
  page.clearEditLine = clearEditLine;
})(window.mdxPage);
