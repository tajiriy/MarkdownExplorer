// T9 のスパイク（M4-47a）: ランごとの contenteditable の動きを、ホストの記録へ送る
(function () {
  'use strict';
  const token = 'T';
  const content = document.getElementById('content');
  function post(message) { window.chrome.webview.postMessage(message); }
  function log(text) { post({ type: 'log', text: text }); }

  const runs = Array.prototype.slice.call(content.querySelectorAll('[data-run^="' + token + ':"]'));
  runs.forEach(function (run) {
    run.contentEditable = 'true';
    run.spellcheck = false;
    run.tabIndex = -1;
  });

  function runOf(node) {
    const element = node && (node.nodeType === 1 ? node : node.parentElement);
    return element && typeof element.closest === 'function' ? element.closest('[contenteditable="true"]') : null;
  }
  function idOf(run) { return run ? run.getAttribute('data-run') : null; }

  function caret() {
    const selection = window.getSelection();
    if (!selection || selection.rangeCount === 0) return 'none';
    return idOf(runOf(selection.anchorNode)) + '@' + selection.anchorOffset + (selection.isCollapsed ? '' : '+sel');
  }

  content.addEventListener('beforeinput', function (event) {
    const blocked = /^(insertParagraph|insertLineBreak|format|history|insertFromDrop|deleteByDrag)/.test(event.inputType);
    log('beforeinput ' + event.inputType + ' cancelable=' + event.cancelable + ' blocked=' + blocked + ' data=' + JSON.stringify(event.data));
    if (blocked) event.preventDefault();
  });
  content.addEventListener('input', function (event) {
    const run = runOf(event.target);
    log('input ' + idOf(run) + ' type=' + event.inputType + ' composing=' + event.isComposing + ' text=' + JSON.stringify(run ? run.textContent : null) +
        ' children=' + (run ? run.childNodes.length : -1));
  });
  content.addEventListener('compositionstart', function (event) { log('compositionstart in=' + idOf(runOf(event.target))); });
  content.addEventListener('compositionend', function (event) { log('compositionend data=' + JSON.stringify(event.data) + ' in=' + idOf(runOf(event.target))); });
  content.addEventListener('keydown', function (event) {
    const run = runOf(event.target);
    log('keydown key=' + event.key + ' keyCode=' + event.keyCode + ' composing=' + event.isComposing + ' ctrl=' + event.ctrlKey + ' in=' + idOf(run));
    if (event.key === 'Enter' && !event.isComposing && event.keyCode !== 229) {
      event.preventDefault();
      if (run) run.blur();
    } else if (event.key === 'Escape' && run) {
      run.blur();
    }
  });
  document.addEventListener('keyup', function (event) { log('keyup key=' + event.key + ' caret=' + caret()); });
  document.addEventListener('mouseup', function () { setTimeout(function () { log('mouseup caret=' + caret() + ' active=' + idOf(runOf(document.activeElement))); }, 0); });
  document.addEventListener('focusin', function (event) {
    const run = runOf(event.target);
    log('focusin ' + event.target.tagName + ' run=' + idOf(run));
    post({ type: 'state', editing: !!run });
  });
  document.addEventListener('focusout', function (event) {
    log('focusout ' + event.target.tagName + ' run=' + idOf(runOf(event.target)) + ' related=' + (event.relatedTarget ? event.relatedTarget.tagName : null));
    post({ type: 'state', editing: false });
  });
  window.addEventListener('blur', function () { log('window blur active=' + (document.activeElement ? document.activeElement.tagName : null)); });
  window.addEventListener('focus', function () { log('window focus'); });
  content.addEventListener('paste', function (event) {
    event.preventDefault();
    const text = (event.clipboardData.getData('text/plain') || '').replace(/\r\n|\r|\n/g, ' ');
    const done = document.execCommand('insertText', false, text);
    log('paste ' + JSON.stringify(text) + ' inserted=' + done);
  });
  content.addEventListener('dragover', function (event) { event.preventDefault(); });
  content.addEventListener('drop', function (event) { event.preventDefault(); log('drop prevented'); });
  document.addEventListener('contextmenu', function (event) {
    event.preventDefault();
    log('contextmenu button=' + event.button + ' buttons=' + event.buttons + ' pointerType=' + JSON.stringify(event.pointerType) + ' x=' + event.clientX +
        ' y=' + event.clientY + ' detail=' + event.detail + ' target=' + event.target.tagName + ' run=' + idOf(runOf(event.target)) +
        ' active=' + idOf(runOf(document.activeElement)) + ' caret=' + caret());
  });
  document.addEventListener('click', function (event) {
    const anchor = event.target && typeof event.target.closest === 'function' ? event.target.closest('a[href]') : null;
    if (anchor) {
      event.preventDefault();
      setTimeout(function () { log('link click prevented; caret=' + caret()); }, 0);
    }
  }, true);
  document.addEventListener('dblclick', function (event) { log('dblclick target=' + event.target.tagName + ' run=' + idOf(runOf(event.target))); });

  // 位置（CSS の px）をホストへ送る。ホストがウィンドウの左上からの物理ピクセルにする
  function center(id, element, dx) {
    const rect = element.getClientRects()[0];
    return { id: id, x: (dx === undefined ? rect.left + rect.width / 2 : (dx >= 0 ? rect.left + dx : rect.right + dx)), y: rect.top + rect.height / 2 };
  }
  function sendRects() {
    const items = [];
    runs.forEach(function (run) {
      items.push(center(idOf(run), run));
      items.push(center(idOf(run) + '/end', run, -2));
    });
    items.push(center('boundary', runs[2], -0.5));
    items.push(center('mark', content.querySelector('mark')));
    items.push(center('th', content.querySelector('th')));
    items.push(center('fake', content.querySelector('[data-run^="00000000"]')));
    post({ type: 'rects', ratio: window.devicePixelRatio, items: items });
  }
  setTimeout(sendRects, 500);
  log('ready runs=' + runs.length + ' fakeEditable=' + content.querySelector('[data-run^="00000000"]').isContentEditable);
})();
