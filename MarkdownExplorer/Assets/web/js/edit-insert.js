// 簡易編集の、段落・項目・段落の行・表の行を足す入力欄（M4-125・M4-126）。
(function (page) {
  'use strict';
  const state = page.state;
  const { BlockedEditInputs, CellBreakClass, content } = page;

  // ---- 簡易編集: 段落・項目・段落の行・表の行を足す入力欄（02 §7.7 の「段落・行・項目を足す」、04 §7.4。M4-125・M4-126） ----
  // ホストの editinsert で、足す所に仮の要素（足すものと同じ見た目に点線の枠）を入れて打ってもらい、確定したら打った文字をまとめて editinsertcommit で
  // 送る（ホストが Markdown の記号に \ を付けて足し、描き直す）。打った文字はソースに書かないので、取り消すと何も残らない
  // 1 つの入力欄の文字・入力欄の数・合計の上限（ホストが受ける上限と同じ。PageEditMessages.MaxInsertText・MaxInsertInputs・MaxInsertTotal）
  const MaxInsertText = 1024 * 1024;
  const MaxInsertInputs = 1000;
  const MaxInsertTotal = 10 * 1024 * 1024;
  const InsertHint = '打って Enter で次へ・空のまま Enter で確定・Esc で打ちかけを取り消し';
  const InsertRowHint = '打って Tab で次のセル・Enter で次の行へ・空の行で Enter で確定・Esc で打ちかけを取り消し';

  // node が、出している入力欄（ソースの編集・足す入力欄）の中か
  function inEditor(node) {
    if (!node) return false;
    if (state.sourceEditor && state.sourceEditor.box.contains(node)) return true;
    return state.insertEditor !== null && state.insertEditor.parts.some(function (part) { return part.contains(node); });
  }

  // 出している入力欄へフォーカスを戻す（入力欄の外の右クリック・Shift+F10）
  function focusEditor() {
    if (state.sourceEditor) {
      state.sourceEditor.area.focus();
    } else if (state.insertEditor) {
      const inputs = state.insertEditor.inputs;
      const current = inputs.indexOf(document.activeElement);
      placeCaretIn(inputs[current >= 0 ? current : inputs.length - 1], true);
    }
  }

  // 入力欄の始め（atEnd なら終わり）に文字のカーソルを置き、見える所へスクロールする
  function placeCaretIn(input, atEnd) {
    input.focus();
    const range = document.createRange();
    range.selectNodeContents(input);
    range.collapse(!atEnd);
    const selection = window.getSelection();
    selection.removeAllRanges();
    selection.addRange(range);
    input.scrollIntoView({ block: 'nearest' });
  }

  function postInsertLimit() {
    window.chrome.webview.postMessage({ type: 'editinsertlimit' });
  }

  // 入力欄の文字（表の行のセルは、<br> を改行にして読む。M4-229）
  function insertText(input) {
    return state.insertEditor && state.insertEditor.kind === 'row' ? page.textWithBreaks(input) : input.textContent;
  }

  // 入力欄に文字も改行（表の行のセルの <br>）もないか
  function isEmptyInput(input) {
    return input.textContent.length === 0 && !input.querySelector('br.' + CellBreakClass);
  }

  // 打った文字の合計
  function insertTotal() {
    let total = 0;
    for (let i = 0; i < state.insertEditor.inputs.length; i++) total += insertText(state.insertEditor.inputs[i]).length;
    return total;
  }

  // 空白だけ（空を含む）か（NBSP も空白とみなす）
  function isBlankText(text) {
    return text.replace(/[\s\u00a0]/g, '').length === 0;
  }

  // 入力欄の index 番目の文字の矩形（なければ null）
  function charRect(input, index) {
    if (index < 0) return null;
    const walker = document.createTreeWalker(input, NodeFilter.SHOW_TEXT);
    let seen = 0;
    let node = walker.nextNode();
    while (node) {
      const length = node.nodeValue.length;
      if (index < seen + length) {
        const range = document.createRange();
        range.setStart(node, index - seen);
        range.setEnd(node, index - seen + 1);
        const rects = range.getClientRects();
        return rects.length > 0 ? rects[0] : null;
      }
      seen += length;
      node = walker.nextNode();
    }
    return null;
  }

  // 文字のカーソルが、入力欄の最初の行（first）・最後の行にあるか（↑↓ で隣の入力欄へ移るか。折り返した入力欄の中では、ふつうにカーソルを動かす）。
  // カーソルの行は、隣の文字の矩形で求める（たたんだ範囲の矩形は取れないことがある）。折り返しの所（前の行の終わりにも次の行の始めにも見える）では、
  // ↑ は後ろの文字、↓ は前の文字で見て、隣の入力欄へ飛ばずに入力欄の中で動かす
  function caretOnEdgeLine(input, first) {
    const selection = window.getSelection();
    const length = input.textContent.length;
    if (!selection || selection.rangeCount === 0 || length === 0) return true;
    const caret = selection.getRangeAt(0);
    const before = document.createRange();
    before.selectNodeContents(input);
    try {
      if (first) before.setEnd(caret.startContainer, caret.startOffset); else before.setEnd(caret.endContainer, caret.endOffset);
    } catch (e) {
      return true;
    }
    const offset = before.toString().length;
    const rect = first ? (charRect(input, offset) || charRect(input, offset - 1)) : (charRect(input, offset - 1) || charRect(input, offset));
    const all = document.createRange();
    all.selectNodeContents(input);
    const lines = all.getClientRects();
    if (!rect || lines.length === 0) return first ? offset === 0 : offset === length;
    const middle = (rect.top + rect.bottom) / 2;
    return first ? middle < lines[0].bottom : middle > lines[lines.length - 1].top;
  }

  // 足す入力欄にする（打つ規則はランと同じ。キーは足す入力欄の規則）
  function setupInsertInput(input) {
    input.classList.add('edit-insert');
    input.contentEditable = 'true';
    input.spellcheck = false;
    input.setAttribute('role', 'textbox');
    input.setAttribute('aria-label', '足す文字');
    input.setAttribute('data-hint', state.insertEditor.hint);
    input.addEventListener('keydown', onInsertKeyDown);
    input.addEventListener('beforeinput', function (event) {
      if (BlockedEditInputs.test(event.inputType)) {
        event.preventDefault();
        return;
      }
      if (typeof event.data === 'string' && event.data.length > 0 &&
          (insertText(input).length + event.data.length > MaxInsertText || insertTotal() + event.data.length > MaxInsertTotal)) {
        event.preventDefault();
        postInsertLimit();
      }
    });
    input.addEventListener('input', function () {
      // 文字を消し切ると Chromium が残す <br> を除き、空の間の案内（:empty）を出す（表の行のセルに Shift+Enter で入れた改行があれば残す）
      if (isEmptyInput(input) && input.firstChild) {
        while (input.firstChild) input.removeChild(input.firstChild);
        placeCaretIn(input, false);
      }
    });
    // 貼り付けは文字だけにし、改行は空白にする（複数の行を貼っても 1 つの入力欄に入る。07 §1 の 372）
    input.addEventListener('paste', function (event) {
      event.preventDefault();
      event.stopPropagation();
      const data = event.clipboardData ? event.clipboardData.getData('text/plain') : '';
      const text = (data || '').replace(/\r\n|\r|\n/g, ' ');
      if (!text) return;
      if (insertText(input).length + text.length > MaxInsertText || insertTotal() + text.length > MaxInsertTotal) {
        postInsertLimit();
        return;
      }
      document.execCommand('insertText', false, text);
    });
  }

  // 足す入力欄のキー（02 §7.7。IME の変換中のキー〔isComposing・keyCode 229〕は扱わない）
  function onInsertKeyDown(event) {
    const editor = state.insertEditor;
    if (!editor || event.isComposing || event.keyCode === 229) return;
    const input = event.currentTarget;
    // 入力欄（表は行）の番号と、その中のセルの番号
    let index = -1;
    for (let i = 0; i < editor.rows.length && index < 0; i++) {
      if (editor.rows[i].indexOf(input) >= 0) index = i;
    }
    if (index < 0) return;
    const cells = editor.rows[index];
    const column = cells.indexOf(input);
    const key = event.key;
    if (key === 'Enter' && event.shiftKey && !event.ctrlKey && !event.altKey && !event.metaKey && editor.kind === 'row') {
      // 表の行のセルの Shift+Enter は、セルの中で改行する（<br>。M4-229）
      event.preventDefault();
      if (insertText(input).length + 1 > MaxInsertText || insertTotal() + 1 > MaxInsertTotal) {
        postInsertLimit();
        return;
      }
      page.insertCellBreak(input);
    } else if (key === 'Enter') {
      event.preventDefault();
      // 文字があれば（表は、文字のあるセルがあれば）下に次の入力欄を出す。空なら（Ctrl+Enter はどこでも）打った分をまとめて確定する
      if (event.ctrlKey || cells.every(function (cell) { return isBlankText(cell.textContent); })) {
        commitInsertEditor();
      } else {
        addInsertInput(index);
      }
    } else if (key === 'Escape') {
      event.preventDefault();
      escapeInsertEditor();
    } else if (key === 'Backspace') {
      // 文字のない入力欄（表は、行のすべてのセルが空のとき）は消して、前の入力欄（表は前の行の最後のセル）の終わりへ戻る（入力欄が 1 つの
      // とき・最初の入力欄では何もしない）。表の行のセルに改行があれば、ふつうに消す
      if (!isEmptyInput(input)) return;
      event.preventDefault();
      if (index > 0 && cells.every(isEmptyInput)) removeInsertInput(index);
    } else if (key === 'ArrowUp' || key === 'ArrowDown') {
      // 上・下の入力欄（表は、上・下の行の同じ列のセル）へ
      const up = key === 'ArrowUp';
      const next = index + (up ? -1 : 1);
      if (next < 0 || next >= editor.rows.length || event.shiftKey || !caretOnEdgeLine(input, up)) return;
      event.preventDefault();
      const row = editor.rows[next];
      placeCaretIn(row[Math.min(column, row.length - 1)], up);
    } else if (key === 'Tab') {
      // 表の行は隣のセルへ（行の端では次・前の行へ。端の行では移らない）。ほかは何もしない（本文の外へフォーカスを移さない）
      event.preventDefault();
      if (editor.kind !== 'row') return;
      const flat = editor.inputs.indexOf(input) + (event.shiftKey ? -1 : 1);
      if (flat >= 0 && flat < editor.inputs.length) placeCaretIn(editor.inputs[flat], true);
    } else if ((event.ctrlKey || event.metaKey) && !event.altKey && /^[zy]$/i.test(key)) {
      // 足す入力欄の中の元に戻す・やり直すは何もしない（打ち直しは Backspace、やめるときは Esc）
      event.preventDefault();
    }
  }

  // index の入力欄（表は行）の下に、次の入力欄を出す（上限を超えるなら出さずに知らせる）。出したら、index の入力欄に「Enter で次へ進んだ」印を
  // 付ける（Esc でも残す。07 §1 の 442）
  function addInsertInput(index) {
    const editor = state.insertEditor;
    if (editor.parts.length >= MaxInsertInputs) {
      postInsertLimit();
      return;
    }
    const made = editor.make(false);
    const after = editor.parts[index];
    after.parentNode.insertBefore(made.part, after.nextSibling);
    editor.advanced.add(after);
    editor.parts.splice(index + 1, 0, made.part);
    editor.rows.splice(index + 1, 0, made.cells);
    editor.inputs = flattenInsertRows(editor.rows);
    made.cells.forEach(setupInsertInput);
    placeCaretIn(made.cells[0], false);
  }

  // index の入力欄（表は行）を消して、前の入力欄（表は前の行の最後のセル）の終わりへ戻る。最後の入力欄を消したときは、戻った入力欄の
  // 「Enter で次へ進んだ」印を外す（Enter で出した入力欄を Backspace で消すと、Enter を押す前と同じく打ちかけに戻る）
  function removeInsertInput(index) {
    const editor = state.insertEditor;
    const part = editor.parts[index];
    if (part.parentNode) part.parentNode.removeChild(part);
    editor.advanced.delete(part);
    if (index === editor.parts.length - 1) editor.advanced.delete(editor.parts[index - 1]);
    editor.parts.splice(index, 1);
    editor.rows.splice(index, 1);
    editor.inputs = flattenInsertRows(editor.rows);
    const previous = editor.rows[index - 1];
    placeCaretIn(previous[previous.length - 1], true);
  }

  // 足す入力欄の Esc（02 §7.7。07 §1 の 442）: Enter で次へ進んだ入力欄（表は行）だけを確定して残し、ほかの入力欄（打ちかけ）は取り消す。進んだ
  // 入力欄がない・進んだ入力欄がどれも空なら、すべて取り消す
  function escapeInsertEditor() {
    const editor = state.insertEditor;
    if (!editor) return;
    const kept = [];
    for (let i = 0; i < editor.parts.length; i++) {
      if (editor.advanced.has(editor.parts[i])) kept.push(i);
    }
    const blank = kept.every(function (i) {
      return editor.rows[i].every(function (cell) { return isBlankText(cell.textContent); });
    });
    if (blank) closeInsertEditor(true); else commitInsertEditor(kept);
  }

  // 入力欄の並び（行ごとのセル）を、順に 1 つに並べる
  function flattenInsertRows(rows) {
    const result = [];
    for (let i = 0; i < rows.length; i++) {
      for (let j = 0; j < rows[i].length; j++) result.push(rows[i][j]);
    }
    return result;
  }

  // 段落・Markdown を足す所（{ parent, before }。見つからなければ null）。文書の直下のブロック（block）の目印の要素（<pre><code data-block> なら <pre>）の
  // 前・後ろ。文書の最後（-1）は、本文の最後（脚注の前）
  function blockInsertPlace(block, below) {
    if (block === -1) {
      for (let child = content.firstElementChild; child; child = child.nextElementSibling) {
        if (child.classList.contains('footnotes')) return { parent: content, before: child };
      }
      return { parent: content, before: null };
    }
    let element = content.querySelector('[data-block="' + state.editToken + ':' + block + '"]');
    if (!element) return null;
    if (element.tagName === 'CODE' && element.parentElement && element.parentElement.tagName === 'PRE') element = element.parentElement;
    return { parent: element.parentNode, before: below ? element.nextSibling : element };
  }

  // ホストの editinsert: 足す所に入力欄を出す。足す所が見つからない・ほかの入力欄を出しているときは何もしない（ホストは、入力欄を頼む前に同期して
  // 出している入力欄を確定しているので、ふつうは起きない）
  function openInsertEditor(message) {
    if (!state.editToken || message.token !== state.editToken || state.sourceEditor || state.insertEditor) return;
    const id = message.id, kind = message.kind, block = message.block, below = message.below === true;
    if (!Number.isInteger(id) || id < 1 || !Number.isInteger(block) || block < -1) return;
    let parent = null, before = null, make = null;
    if (kind === 'paragraph') {
      const place = blockInsertPlace(block, below);
      if (!place) return;
      parent = place.parent;
      before = place.before;
      make = function () {
        const p = document.createElement('p');
        return { part: p, cells: [p] };
      };
    } else if (kind === 'item') {
      // 項目の <li> の前・後ろに、同じ形の <li>（空けたリストは <p> で包む。チェックボックスは押せないもの）
      if (block < 0) return;
      const item = content.querySelector('li[data-block="' + state.editToken + ':' + block + '"]');
      if (!item) return;
      const loose = item.firstElementChild !== null && item.firstElementChild.tagName === 'P';
      const task = message.task === true;
      parent = item.parentNode;
      before = below ? item.nextSibling : item;
      make = function () {
        const li = document.createElement('li');
        li.className = 'edit-insert-item';
        if (task) li.classList.add('task-list-item');
        const holder = loose ? li.appendChild(document.createElement('p')) : li;
        if (task) {
          const box = document.createElement('input');
          box.type = 'checkbox';
          box.disabled = true;
          box.tabIndex = -1;
          holder.appendChild(box);
          holder.appendChild(document.createTextNode(' '));
        }
        const input = holder.appendChild(document.createElement('span'));
        return { part: li, cells: [input] };
      };
    } else if (kind === 'line') {
      // 段落の行の目印（data-break）の後ろ（上に）・次の行の目印の前（下に）。1 行目の上は、リストの印・チェックボックスの後ろに続けて出して改行する
      const line = message.line;
      if (block < 0 || !Number.isInteger(line) || line < 0) return;
      const mark = content.querySelector('span.edit-break[data-break="' + state.editToken + ':' + block + ':' + (below ? line + 1 : line) + '"]');
      if (!mark) return;
      parent = mark.parentNode;
      before = below ? mark : mark.nextSibling;
      const first = !below && line === 0;
      make = function (opening) {
        const input = document.createElement('span');
        if (opening && first) {
          const wrap = document.createElement('span');
          wrap.appendChild(input);
          wrap.appendChild(document.createElement('br'));
          return { part: wrap, cells: [input] };
        }
        input.className = 'edit-insert-line';
        return { part: input, cells: [input] };
      };
    } else if (kind === 'row') {
      // 表の行（DOM の行。見出しが 0）の前・後ろに、列の数のセルの <tr>（列の数と寄せは区切りの行のもの。M4-126）。見出しの下は本文の最初
      // （本文の行がない表は、表の最後）。見出しの上には足さない
      const row = message.row, columns = message.columns, aligns = message.aligns;
      if (block < 0 || !Number.isInteger(row) || row < 0 || !Number.isInteger(columns) || columns < 1 || columns > MaxInsertInputs ||
          !Array.isArray(aligns) || aligns.length !== columns || (row === 0 && !below)) return;
      const table = content.querySelector('table[data-block="' + state.editToken + ':' + block + '"]');
      if (!table || row >= table.rows.length) return;
      const target = table.rows[row];
      if (below && row === 0) {
        const body = table.tBodies.length > 0 ? table.tBodies[0] : null;
        parent = body || table;
        before = body ? body.firstChild : null;
      } else {
        parent = target.parentNode;
        before = below ? target.nextSibling : target;
      }
      // 折り返さない列（見出しのセルに cell-nowrap。M4-226）は、足すセルも折り返さない
      const heads = table.rows[0].cells;
      make = function () {
        const tr = document.createElement('tr');
        tr.className = 'edit-insert-row';
        const cells = [];
        for (let c = 0; c < columns; c++) {
          const td = tr.appendChild(document.createElement('td'));
          if (aligns[c] === 'left' || aligns[c] === 'center' || aligns[c] === 'right') td.style.textAlign = aligns[c];
          if (c < heads.length && heads[c].classList.contains('cell-nowrap')) td.classList.add('cell-nowrap');
          cells.push(td);
        }
        return { part: tr, cells: cells };
      };
    } else {
      return;
    }
    const made = make(true);
    parent.insertBefore(made.part, before);
    state.insertEditor = {
      id: id, kind: kind, block: block, parts: [made.part], rows: [made.cells], inputs: made.cells.slice(), make: make,
      hint: kind === 'row' ? InsertRowHint : InsertHint, advanced: new Set()
    };
    made.cells.forEach(setupInsertInput);
    page.setRunsEditable(false);
    placeCaretIn(made.cells[0], false);
    page.postEditState('source', null);
  }

  // 打った分をまとめて確定してホストへ送る（ホストが足して描き直す。空の入力欄は足さない）。indexes を渡したら、その番号の入力欄（表は行）だけを送る
  function commitInsertEditor(indexes) {
    if (!state.insertEditor) return;
    const editor = state.insertEditor;
    const rows = indexes ? indexes.map(function (i) { return editor.rows[i]; }) : editor.rows;
    const message = { type: 'editinsertcommit', token: state.editToken, id: editor.id, kind: editor.kind, block: editor.block };
    if (editor.kind === 'row') {
      message.rows = rows.map(function (cells) { return cells.map(page.textWithBreaks); });
    } else {
      message.texts = flattenInsertRows(rows).map(function (input) { return input.textContent; });
    }
    window.chrome.webview.postMessage(message);
    closeInsertEditor(true);
  }

  // 足す入力欄を閉じて、入れた要素を除く（notify なら、直していないことをホストへ知らせる）
  function closeInsertEditor(notify) {
    if (!state.insertEditor) return;
    const editor = state.insertEditor;
    state.insertEditor = null;
    for (let i = 0; i < editor.parts.length; i++) {
      if (editor.parts[i].parentNode) editor.parts[i].parentNode.removeChild(editor.parts[i]);
    }
    page.setRunsEditable(true);
    if (notify) page.postEditState('none', null);
  }

  // ほかのファイルへ渡すもの
  page.blockInsertPlace = blockInsertPlace;
  page.commitInsertEditor = commitInsertEditor;
  page.escapeInsertEditor = escapeInsertEditor;
  page.focusEditor = focusEditor;
  page.inEditor = inEditor;
  page.openInsertEditor = openInsertEditor;
})(window.mdxPage);
