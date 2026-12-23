// 簡易編集のソースの編集の入力欄（M4-53・M4-127）と、図の編集の入力欄（M4-128）。
(function (page) {
  'use strict';
  const state = page.state;
  const { content, darkScheme } = page;

  // ソースの編集の入力欄を、ブロックの表示の代わりに出す（等幅の字。中身の行の数に合わせて高さを広げる）。insert（{ below }）なら Markdown を追加の
  // 空の入力欄で、ブロックは隠さずに、段落を足す所（index のブロックの前・後ろ。-1 は文書の最後）に出す（M4-127）
  function openSourceEditor(token, index, text, insert) {
    if (!state.editToken || token !== state.editToken || !Number.isInteger(index) || index < (insert ? -1 : 0)) return;
    // ブロック（足す所）が見つからなければ、今の入力欄（あれば）も状態もそのままにする
    let block = null, place = null;
    if (insert) {
      place = page.blockInsertPlace(index, insert.below);
      if (!place) return;
    } else {
      block = content.querySelector('[data-block="' + state.editToken + ':' + index + '"]');
      if (!block) return;
    }
    // 入力欄を出している間は出さず、その入力欄へ戻る（ホストは頼む前に同期して確定させるので、操作が重なったときのほかは起きない。打った文字を黙って
    // 捨てない。足す入力欄と同じ）
    if (state.insertEditor || state.sourceEditor) {
      page.focusEditor();
      return;
    }
    const box = document.createElement('div');
    box.className = 'edit-source';
    const area = document.createElement('textarea');
    area.value = text;
    area.spellcheck = false;
    area.setAttribute('aria-label', insert ? '足す Markdown' : 'ソースを編集');
    if (insert) area.placeholder = '足す Markdown を書きます';
    const bar = document.createElement('div');
    bar.className = 'edit-source-bar';
    const commit = document.createElement('button');
    commit.type = 'button';
    commit.textContent = '確定（Ctrl+Enter）';
    const cancel = document.createElement('button');
    cancel.type = 'button';
    cancel.textContent = '取り消し（Esc）';
    bar.appendChild(commit);
    bar.appendChild(cancel);
    box.appendChild(area);
    box.appendChild(bar);
    if (insert) {
      place.parent.insertBefore(box, place.before);
    } else {
      block.parentNode.insertBefore(box, block);
      block.classList.add('edit-source-hidden');
    }
    state.sourceEditor = { box: box, area: area, block: block, index: index, insert: insert ? { below: insert.below === true } : null };
    const fit = function () {
      area.style.height = 'auto';
      area.style.height = (area.scrollHeight + 2) + 'px';
    };
    area.addEventListener('input', fit);
    area.addEventListener('keydown', function (event) {
      if (event.isComposing || event.keyCode === 229) return;
      if (event.key === 'Enter' && event.ctrlKey) {
        event.preventDefault();
        commitSourceEditor();
      } else if (event.key === 'Escape') {
        event.preventDefault();
        closeSourceEditor(true);
      }
    });
    commit.addEventListener('click', commitSourceEditor);
    cancel.addEventListener('click', function () { closeSourceEditor(true); });
    fit();
    area.focus();
    if (insert) box.scrollIntoView({ block: 'nearest' });
    page.setRunsEditable(false);
    page.postEditState('source', null);
  }

  // 入力欄の文字を確定してホストへ送る（ホストが置き換えて描き直す。変わらなければ描き直さないので、すぐ閉じる）
  function commitSourceEditor() {
    if (!state.sourceEditor) return;
    const editor = state.sourceEditor;
    if (editor.diagram) {
      commitDiagramEditor(editor);
      return;
    }
    const message = { type: 'editsourcecommit', token: state.editToken, block: editor.index, text: editor.area.value };
    if (editor.insert) message.insert = editor.insert;
    window.chrome.webview.postMessage(message);
    closeSourceEditor(true);
  }

  // 入力欄を閉じて、ブロックの表示を戻す（notify なら、直していないことをホストへ知らせる）
  function closeSourceEditor(notify) {
    if (!state.sourceEditor) return;
    const editor = state.sourceEditor;
    state.sourceEditor = null;
    if (editor.diagram) clearTimeout(editor.diagram.timer);
    if (editor.box.parentNode) editor.box.parentNode.removeChild(editor.box);
    if (editor.block) editor.block.classList.remove('edit-source-hidden');
    page.setRunsEditable(true);
    if (notify) page.postEditState('none', null);
  }

  // ---- 簡易編集: 図の編集（02 §7.7 の「図を編集する」、04 §7.4。M4-128） ----
  // ホストの editdiagram で、図の表示の代わりに、図のソースの入力欄と、そのソースから描いた図を並べて出す（幅が足りなければ CSS で縦に並べる）。
  // ソースの編集の入力欄の一種（sourceEditor の diagram）として扱う（editstate の source・同期で確定・外の右クリック・Esc は同じ）
  const DiagramEditDelay = 300;

  function openDiagramEditor(token, index, text) {
    if (!state.editToken || token !== state.editToken || !Number.isInteger(index) || index < 0) return;
    const block = content.querySelector('[data-block="' + state.editToken + ':' + index + '"]');
    if (!block || !block.classList.contains('mermaid')) return;
    // 入力欄を出している間は出さず、その入力欄へ戻る（ソースの編集と同じ）
    if (state.insertEditor || state.sourceEditor) {
      page.focusEditor();
      return;
    }
    const box = document.createElement('div');
    box.className = 'edit-source edit-diagram';
    const panes = document.createElement('div');
    panes.className = 'edit-diagram-panes';
    const area = document.createElement('textarea');
    area.value = text;
    area.spellcheck = false;
    area.setAttribute('aria-label', '図のソース');
    const side = document.createElement('div');
    side.className = 'edit-diagram-side';
    const view = document.createElement('div');
    view.className = 'edit-diagram-view';
    const error = document.createElement('div');
    error.className = 'edit-diagram-error';
    error.hidden = true;
    side.appendChild(view);
    side.appendChild(error);
    panes.appendChild(area);
    panes.appendChild(side);
    const bar = document.createElement('div');
    bar.className = 'edit-source-bar';
    const commit = document.createElement('button');
    commit.type = 'button';
    commit.textContent = '確定（Ctrl+Enter）';
    const cancel = document.createElement('button');
    cancel.type = 'button';
    cancel.textContent = '取り消し（Esc）';
    bar.appendChild(commit);
    bar.appendChild(cancel);
    box.appendChild(panes);
    box.appendChild(bar);
    block.parentNode.insertBefore(box, block);
    block.classList.add('edit-source-hidden');
    // drawn*: 最後に描けた図（確定した中身のものなら、本文の描き直しで使い回す）
    const diagram = { view: view, error: error, timer: 0, drawing: false, pending: false, drawnSource: null, drawnSvg: null, drawnDark: false };
    const editor = { box: box, area: area, block: block, index: index, insert: null, diagram: diagram };
    state.sourceEditor = editor;
    const fit = function () {
      area.style.height = 'auto';
      area.style.height = (area.scrollHeight + 2) + 'px';
    };
    area.addEventListener('input', function () {
      fit();
      // 最後の打鍵から 0.3 秒後に描き直す
      clearTimeout(diagram.timer);
      diagram.timer = setTimeout(function () {
        if (state.sourceEditor === editor) drawDiagramEditor(editor);
      }, DiagramEditDelay);
    });
    area.addEventListener('keydown', function (event) {
      if (event.isComposing || event.keyCode === 229) return;
      if (event.key === 'Enter' && event.ctrlKey) {
        event.preventDefault();
        commitSourceEditor();
      } else if (event.key === 'Escape') {
        event.preventDefault();
        closeSourceEditor(true);
      }
    });
    commit.addEventListener('click', commitSourceEditor);
    cancel.addEventListener('click', function () { closeSourceEditor(true); });
    // 初めは本文に出していた図（Mermaid が描いた SVG）。本文で描けていなかった図は、枠を空にしてすぐ描く
    const svg = block.classList.contains('mermaid-diagram') ? block.querySelector('svg') : null;
    if (svg) {
      // 隠した本文の図と同じ id の SVG が 2 つになるが、入力欄を本文の図の前に入れるので、SVG の中の url(#…) は先にあるこちらを指す（並びを変える
      // ときは注意）
      view.innerHTML = block.innerHTML;
      diagram.drawnSource = text;
      diagram.drawnSvg = block.innerHTML;
      diagram.drawnDark = darkScheme.matches;
    } else {
      drawDiagramEditor(editor);
    }
    fit();
    area.focus();
    page.setRunsEditable(false);
    page.postEditState('source', null);
  }

  // 図の編集の入力欄の文字で図を描く（描いている間に頼まれたら、描き終えてから最新の文字で 1 回だけ描き直す）。描けなければ、最後に描けた図を薄くし、
  // わけ（Mermaid のわけの 1 行目）を文字として出す（わけには図の文字が入ることがあるので、HTML として扱わない）
  async function drawDiagramEditor(editor) {
    const diagram = editor.diagram;
    if (diagram.drawing) {
      diagram.pending = true;
      return;
    }
    diagram.drawing = true;
    try {
      do {
        diagram.pending = false;
        const source = editor.area.value;
        let api;
        try {
          api = await page.loadMermaid();
        } catch (e) {
          if (state.sourceEditor === editor) showDiagramError(diagram, '図を描く部品を読み込めません');
          return;
        }
        if (state.sourceEditor !== editor) return;
        page.initializeMermaid(api);
        const dark = darkScheme.matches;
        const id = 'mermaid-diagram-' + (++state.diagramCount);
        try {
          await api.parse(source);
          const result = await page.renderDiagram(api, id, source);
          if (state.sourceEditor !== editor) return;
          diagram.view.innerHTML = result.svg;
          diagram.view.classList.remove('edit-diagram-stale');
          diagram.error.textContent = '';
          diagram.error.hidden = true;
          diagram.drawnSource = source;
          diagram.drawnSvg = result.svg;
          diagram.drawnDark = dark;
        } catch (e) {
          if (state.sourceEditor !== editor) return;
          showDiagramError(diagram, '図を描けません: ' + firstLine(e && e.message ? e.message : String(e)));
        } finally {
          // 描くときに Mermaid が body に作る一時の要素が残っていたら消す
          const leftover = document.getElementById('d' + id);
          if (leftover) leftover.remove();
        }
      } while (diagram.pending && state.sourceEditor === editor);
    } finally {
      diagram.drawing = false;
    }
  }

  function showDiagramError(diagram, message) {
    diagram.view.classList.add('edit-diagram-stale');
    diagram.error.textContent = message;
    diagram.error.hidden = false;
  }

  // 文字の最初の空でない行（長すぎれば切る）
  function firstLine(value) {
    const lines = String(value || '').split(/\r\n|\r|\n/);
    for (let i = 0; i < lines.length; i++) {
      const line = lines[i].trim();
      if (line.length > 0) return line.length > 300 ? line.substring(0, 300) + '…' : line;
    }
    return '';
  }

  // 図の編集を確定してホストへ送る（ホストが中身の行を置き換えて描き直す）。最後に描けた図が確定する中身のもの（配色も同じ）なら、本文の描き直しで
  // 使い回すように覚える（キーは、描き直した図の要素の textContent と同じ形。Markdig は図の各行の後ろに改行を書く）
  function commitDiagramEditor(editor) {
    const diagram = editor.diagram;
    const value = editor.area.value;
    if (diagram.drawnSvg !== null && diagram.drawnSource === value && diagram.drawnDark === darkScheme.matches) {
      const lines = value.replace(/\r\n|\r/g, '\n').replace(/\n+$/, '').split('\n');
      page.rememberDiagram(page.diagramKey(lines.map(function (line) { return line + '\n'; }).join('')), diagram.drawnSvg);
    }
    window.chrome.webview.postMessage({ type: 'editdiagramcommit', token: state.editToken, block: editor.index, text: value });
    closeSourceEditor(true);
  }

  // ほかのファイルへ渡すもの
  page.closeSourceEditor = closeSourceEditor;
  page.commitSourceEditor = commitSourceEditor;
  page.drawDiagramEditor = drawDiagramEditor;
  page.openDiagramEditor = openDiagramEditor;
  page.openSourceEditor = openSourceEditor;
})(window.mdxPage);
