// 簡易編集（02 §7.7、04 §7.4。M4-52）のうち、ラン（文字として直せる範囲）の入力・目印・表のセルの改行・リンクの対象・元に戻す。
// 打てる文字数の上限もここで止める（M4-367）。
(function (page) {
  'use strict';
  const state = page.state;
  const { content } = page;

  // ---- 簡易編集（02 §7.7、04 §7.4。M4-52） ----
  // ランのフォーカスごとの番号（同じ番号の続けての打鍵を、ホストが元に戻すの 1 組にまとめる）
  let editGroup = 0;
  // ランの文字の長さの上限（ホストが受ける上限と同じ。EditSession.MaxRunText）。超える打鍵・貼り付けは止める
  const MaxEditRunText = 1024 * 1024;
  // 上限に達したことをホストへ知らせる（ホストがステータスバーに出す。M4-367）。ランにフォーカスしている間は 1 回だけ（キーの繰り返しで送り続けない）
  let runLimitReported = false;
  function postRunLimit() {
    if (runLimitReported) return;
    runLimitReported = true;
    window.chrome.webview.postMessage({ type: 'editrunlimit' });
  }
  // 改行・書式・ブラウザの元に戻す・ドロップ・候補の差し替えは止める（ランは 1 行の文字だけ。表のセルの中の改行は、Shift+Enter でページが <br> を
  // 入れる〔M4-229〕。元に戻すはホストが扱う）
  const BlockedEditInputs = /^(insertParagraph|insertLineBreak|format|history|insertFromDrop|deleteByDrag|insertFromYank|insertReplacementText)/;

  // 目印の付いた属性（data-run・data-block）の番号。目印が今のものでなければ -1
  function editIndex(element, attribute) {
    if (!state.editToken || !element || typeof element.getAttribute !== 'function') return -1;
    const value = element.getAttribute(attribute) || '';
    const prefix = state.editToken + ':';
    if (value.indexOf(prefix) !== 0) return -1;
    const number = Number(value.substring(prefix.length));
    return Number.isInteger(number) && number >= 0 ? number : -1;
  }

  // node を含む、直せるラン（ページが contenteditable にしたもの）。なければ null
  function editRunOf(node) {
    if (!state.editToken || !node) return null;
    const element = node.nodeType === 1 ? node : node.parentElement;
    if (!element || typeof element.closest !== 'function') return null;
    const run = element.closest('[data-run]');
    return run && run.isContentEditable && content.contains(run) && editIndex(run, 'data-run') >= 0 ? run : null;
  }

  // 目印の番号のラン（目印が今のものでなければ null）
  function findEditRun(token, index) {
    if (!state.editToken || token !== state.editToken || !Number.isInteger(index) || index < 0) return null;
    return content.querySelector('[data-run="' + state.editToken + ':' + index + '"]');
  }

  // 編集モードの描画にする（token が 8 桁の 16 進でなければ閲覧モード）
  function setupEditing(token) {
    state.editToken = (typeof token === 'string' && /^[0-9a-f]{8}$/.test(token)) ? token : null;
    // 本文を差し替えたので、入力欄（ソースの編集・足す入力欄）と行の強調はもうない（M4-53・M4-124・M4-125）
    state.sourceEditor = null;
    state.insertEditor = null;
    page.clearEditLine();
    document.documentElement.classList.toggle('editing', state.editToken !== null);
    if (!state.editToken) return;
    const prefix = state.editToken + ':';
    const runs = content.querySelectorAll('[data-run]');
    for (let i = 0; i < runs.length; i++) {
      const run = runs[i];
      if ((run.getAttribute('data-run') || '').indexOf(prefix) !== 0) continue;
      run.contentEditable = 'true';
      run.spellcheck = false;
      // Tab で止まらない（本文からツールバーへ Tab 1 回で出られる）
      run.tabIndex = -1;
    }
  }

  // ランを直せるか（ソースの編集の入力欄を出している間は、ほかのランを直せないようにする。入力欄と、ランの文字の編集が同時に起きないように）
  function setRunsEditable(editable) {
    if (!state.editToken) return;
    const prefix = state.editToken + ':';
    const runs = content.querySelectorAll('[data-run]');
    for (let i = 0; i < runs.length; i++) {
      if ((runs[i].getAttribute('data-run') || '').indexOf(prefix) !== 0) continue;
      runs[i].contentEditable = editable ? 'true' : 'false';
      // 直せない間はフォーカスも入らないようにする（クリックで枠が出ないように）
      if (editable) runs[i].tabIndex = -1; else runs[i].removeAttribute('tabindex');
    }
  }

  function postEditRun(run) {
    window.chrome.webview.postMessage({ type: 'editrun', token: state.editToken, run: editIndex(run, 'data-run'), text: runText(run), group: editGroup });
  }

  // ---- 表のセルの中の改行（02 §7.7、04 §7.4。M4-229） ----
  // 表のセルの文字のラン（ホストが class edit-run-cell を付けた span）と、表の行を足す入力欄のセルでは、Shift+Enter でカーソルの所に <br> を入れ、文字は
  // 文字のノードと <br>（改行）を順につないで読む。ブラウザの改行（insertLineBreak）は、直している間の pre-wrap では <br> でなく改行の文字を入れ、
  // フォーカスが外れると空白に見えるので、ページが <br> を入れる
  const CellBreakClass = 'edit-cell-break';

  function isCellRun(run) {
    return run.classList.contains('edit-run-cell');
  }

  // element の文字（文字のノードと、<br> を改行にしたものを順につなぐ）
  function textWithBreaks(element) {
    let text = '';
    const walker = document.createTreeWalker(element, NodeFilter.SHOW_TEXT | NodeFilter.SHOW_ELEMENT);
    for (let node = walker.nextNode(); node; node = walker.nextNode()) {
      if (node.nodeType === Node.TEXT_NODE) text += node.nodeValue;
      else if (node.nodeName === 'BR') text += '\n';
    }
    return text;
  }

  // ランの文字（表のセルの文字のランは <br> を改行にして読む）
  function runText(run) {
    return isCellRun(run) ? textWithBreaks(run) : run.textContent;
  }

  // node の後ろ、セル（td・th）の終わりまでに、文字か要素があるか（空の文字のノードは数えない）
  function hasContentAfter(node) {
    for (let current = node; current && current !== content; current = current.parentNode) {
      if (current.nodeName === 'TD' || current.nodeName === 'TH') return false;
      for (let next = current.nextSibling; next; next = next.nextSibling) {
        if (next.nodeType === Node.ELEMENT_NODE || (next.nodeType === Node.TEXT_NODE && next.nodeValue.length > 0)) return true;
      }
    }
    return false;
  }

  // editable の中のカーソルの所（選んでいれば、選んだ文字の代わり）に <br> を入れ、カーソルをその後ろへ置く。後ろに文字も要素もなければ（セルの
  // 終わり）、カーソルを置く行のための <br> も入れる（読むと改行が 1 つ多いが、ホストはセルの終わりの改行を書かない）。入れたら true
  function insertCellBreak(editable) {
    const selection = window.getSelection();
    if (!selection || selection.rangeCount === 0) return false;
    const range = selection.getRangeAt(0);
    if (!editable.contains(range.startContainer) || !editable.contains(range.endContainer)) return false;
    range.deleteContents();
    const lineBreak = document.createElement('br');
    lineBreak.className = CellBreakClass;
    range.insertNode(lineBreak);
    if (!hasContentAfter(lineBreak)) {
      const caretLine = document.createElement('br');
      caretLine.className = CellBreakClass;
      lineBreak.parentNode.insertBefore(caretLine, lineBreak.nextSibling);
    }
    const caret = document.createRange();
    caret.setStartAfter(lineBreak);
    caret.collapse(true);
    selection.removeAllRanges();
    selection.addRange(caret);
    return true;
  }

  // セルの終わりにあるランの、終わりの <br> と空白だけの文字のノードを除く（フォーカスが外れたとき。ホストはセルの終わりの改行と空白を書かない
  // ので、表示をソースに合わせる）
  function trimCellBreaks(run) {
    if (hasContentAfter(run)) return;
    for (let last = run.lastChild; last && (last.nodeName === 'BR' || (last.nodeType === Node.TEXT_NODE && /^[\s ]*$/.test(last.nodeValue))); last = run.lastChild) {
      run.removeChild(last);
    }
  }

  // 直しているものをホストへ知らせる（kind: run・source・none。run があれば、そのランの番号とフォーカスの番号）
  function postEditState(kind, run) {
    if (!state.editToken) return;
    const message = { type: 'editstate', kind: kind, token: state.editToken };
    if (run) {
      message.run = editIndex(run, 'data-run');
      message.group = editGroup;
    }
    window.chrome.webview.postMessage(message);
  }

  // 置き換えで行がずれる分（ホストの lineShift）を、位置を保つ目印の行に当てる
  function shiftedLine(line, shift) {
    if (!shift || typeof shift !== 'object') return line;
    const first = shift.first, last = shift.last, target = shift.target, delta = shift.delta;
    if (![first, last, target, delta].every(Number.isInteger)) return line;
    if (line > last) return line + delta;
    if (line >= first) return target;
    return line;
  }

  // 打った文字は、IME の変換中を除いて、打つたびに送る。確定の後は isComposing が false の input が来ないので、compositionend でも送る（M4-47a）
  content.addEventListener('input', function (event) {
    const run = editRunOf(event.target);
    if (!run || event.isComposing) return;
    clampEditRun(run);
    postEditRun(run);
  });
  content.addEventListener('compositionend', function (event) {
    const run = editRunOf(event.target);
    if (!run) return;
    // IME の変換中の文字は止められないので、確定したときに上限までに切り詰める（M4-367）
    clampEditRun(run);
    postEditRun(run);
  });
  content.addEventListener('beforeinput', function (event) {
    const run = editRunOf(event.target);
    if (!run) return;
    if (BlockedEditInputs.test(event.inputType)) {
      event.preventDefault();
      return;
    }
    if (typeof event.data === 'string' && runText(run).length + event.data.length > MaxEditRunText) {
      event.preventDefault();
      postRunLimit();
    }
  });
  content.addEventListener('focusin', function (event) {
    const run = editRunOf(event.target);
    if (!run) return;
    runLimitReported = false;
    editGroup++;
    postEditState('run', run);
  });
  content.addEventListener('focusout', function (event) {
    const run = editRunOf(event.target);
    if (!run) return;
    if (isCellRun(run)) trimCellBreaks(run);
    postEditState('none', run);
  });
  // Enter・Esc は、文字の編集を終える（改行しない）。表のセルの文字のランの Shift+Enter は、セルの中で改行する（M4-229）。IME の変換の確定・取り消し
  // のキー（isComposing・keyCode 229）は除く（M4-47a）
  content.addEventListener('keydown', function (event) {
    const run = editRunOf(event.target);
    if (!run || event.isComposing || event.keyCode === 229) return;
    if (event.key === 'Enter' && event.shiftKey && !event.ctrlKey && !event.altKey && !event.metaKey && isCellRun(run)) {
      event.preventDefault();
      if (runText(run).length >= MaxEditRunText) postRunLimit();
      else if (insertCellBreak(run)) postEditRun(run);
      return;
    }
    if (event.key === 'Enter' || event.key === 'Escape') {
      event.preventDefault();
      run.blur();
    }
  });
  // ---- リンク（02 §7.7 の「リンクを設定する」、04 §7.4。M4-231） ----
  // ランの文字（runText）の中の、境界（node・offset）の位置（表のセルのランの <br> は、改行の 1 文字に数える）
  function runOffset(run, node, offset) {
    const range = document.createRange();
    range.selectNodeContents(run);
    range.setEnd(node, offset);
    const fragment = range.cloneContents();
    return isCellRun(run) ? textWithBreaks(fragment).length : fragment.textContent.length;
  }

  // リンクの対象を message に足す。選んだ範囲（なければカーソル）が 1 つのランの中にあれば、そのランの番号と、ランの文字の中の始めと終わり
  // （run・start・end）。own（右クリックしたラン・Shift+F10 のカーソルのラン）を渡したら、選んだ範囲がそのランの中にあるときだけ使い、ほかは
  // そのラン（始めと終わりは 0）にする。own を渡さず（Ctrl+K）、ランの外で文字を選んでいれば selecting
  function addLinkTarget(message, own) {
    const selection = window.getSelection();
    const range = selection && selection.rangeCount > 0 ? selection.getRangeAt(0) : null;
    const run = range ? editRunOf(range.startContainer) : null;
    if (run && editRunOf(range.endContainer) === run && (own === undefined || own === run)) {
      message.run = editIndex(run, 'data-run');
      message.start = runOffset(run, range.startContainer, range.startOffset);
      message.end = runOffset(run, range.endContainer, range.endOffset);
    } else if (own) {
      message.run = editIndex(own, 'data-run');
      message.start = 0;
      message.end = 0;
    } else if (own === undefined && range && !range.collapsed) {
      message.selecting = true;
    }
  }

  // Ctrl+K は、選んだ文字をリンクにする（リンクの中なら、リンク先を直す）。ホストがダイアログを出す。入力欄を出している間と、IME の変換中は扱わない
  document.addEventListener('keydown', function (event) {
    if (!state.editToken || state.sourceEditor || state.insertEditor || event.isComposing || event.keyCode === 229) return;
    if (!event.ctrlKey || event.shiftKey || event.altKey || event.metaKey || (event.key !== 'k' && event.key !== 'K')) return;
    event.preventDefault();
    const message = { type: 'editlink', token: state.editToken };
    addLinkTarget(message);
    window.chrome.webview.postMessage(message);
  });

  // 貼り付けは文字だけにし、改行は空白にする
  content.addEventListener('paste', function (event) {
    if (!editRunOf(event.target)) return;
    event.preventDefault();
    const data = event.clipboardData ? event.clipboardData.getData('text/plain') : '';
    const text = (data || '').replace(/\r\n|\r|\n/g, ' ');
    const run = editRunOf(event.target);
    if (!text) return;
    if (runText(run).length + text.length <= MaxEditRunText) document.execCommand('insertText', false, text);
    else postRunLimit();
  });
  // ドラッグ・ドロップでは直さない
  content.addEventListener('dragover', function (event) {
    if (!state.editToken) return;
    event.preventDefault();
    if (event.dataTransfer) event.dataTransfer.dropEffect = 'none';
  });
  content.addEventListener('drop', function (event) {
    if (state.editToken) event.preventDefault();
  });

  // ランの文字が上限（MaxEditRunText）を超えていたら、上限までに切り詰めて、ホストへ知らせる（M4-367。打つ前に止められなかった分。切り詰めたら true）
  function clampEditRun(run) {
    const text = runText(run);
    if (text.length <= MaxEditRunText) return false;
    let end = MaxEditRunText;
    // 文字の対（サロゲートペア）の途中で切らない
    const last = text.charCodeAt(end - 1);
    if (last >= 0xd800 && last <= 0xdbff) end--;
    revertEditRun(run, text.substring(0, end));
    postRunLimit();
    return true;
  }

  // ランを text に戻し、直していればカーソルを終わりへ置く（書けない文字を打ったとき。ホストの editrevert）。表のセルの文字のランは、改行を <br> にする
  function revertEditRun(run, text) {
    if (isCellRun(run)) {
      run.textContent = '';
      const lines = text.split('\n');
      for (let i = 0; i < lines.length; i++) {
        if (i > 0) run.appendChild(document.createElement('br'));
        if (lines[i]) run.appendChild(document.createTextNode(lines[i]));
      }
    } else {
      run.textContent = text;
    }
    if (document.activeElement !== run) return;
    const range = document.createRange();
    range.selectNodeContents(run);
    range.collapse(false);
    const selection = window.getSelection();
    selection.removeAllRanges();
    selection.addRange(range);
  }

  // ラン（run）の見えている文字の offset の位置に、文字のカーソルを置く
  function placeCaret(run, offset) {
    run.focus();
    const walker = document.createTreeWalker(run, NodeFilter.SHOW_TEXT);
    let remaining = offset;
    let node = walker.nextNode();
    const range = document.createRange();
    range.selectNodeContents(run);
    range.collapse(false);
    while (node) {
      if (remaining <= node.nodeValue.length) {
        range.setStart(node, remaining);
        range.collapse(true);
        break;
      }
      remaining -= node.nodeValue.length;
      node = walker.nextNode();
    }
    const selection = window.getSelection();
    selection.removeAllRanges();
    selection.addRange(range);
  }

  // ページ内検索の今の一致がランの中なら、強調を消してから、その一致の始めに文字のカーソルを置く（検索のバーを閉じたとき。02 §7.7）
  function caretToFindHit() {
    const marks = state.findCurrent >= 0 && state.findHits[state.findCurrent] ? state.findHits[state.findCurrent] : null;
    const mark = marks && marks.length ? marks[0] : null;
    const run = mark ? editRunOf(mark) : null;
    if (!run) return;
    const before = document.createRange();
    before.selectNodeContents(run);
    before.setEndBefore(mark);
    const offset = before.toString().length;
    page.clearFindMarks();
    state.findHits = [];
    state.findCurrent = -1;
    placeCaret(run, offset);
  }

  // ほかのファイルへ渡すもの
  page.BlockedEditInputs = BlockedEditInputs;
  page.CellBreakClass = CellBreakClass;
  page.addLinkTarget = addLinkTarget;
  page.caretToFindHit = caretToFindHit;
  page.editIndex = editIndex;
  page.editRunOf = editRunOf;
  page.findEditRun = findEditRun;
  page.insertCellBreak = insertCellBreak;
  page.postEditState = postEditState;
  page.revertEditRun = revertEditRun;
  page.setRunsEditable = setRunsEditable;
  page.setupEditing = setupEditing;
  page.shiftedLine = shiftedLine;
  page.textWithBreaks = textWithBreaks;
})(window.mdxPage);
