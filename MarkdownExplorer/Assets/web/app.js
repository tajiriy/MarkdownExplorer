// ホストからのメッセージの振り分け（本文の描画を含む）・配色が変わったときの図の描き直し・空打ち（M2-19a）・準備ができた知らせ。
// 読み込む順は template.html の <script> の並びのとおり（js/ の各ファイルが先。page.js の入れ物へ渡し合う。04 §7.6）。
(function (page) {
  'use strict';
  const state = page.state;
  const { content, darkScheme } = page;

  // ホストからのメッセージ（PostWebMessageAsJson。ホストからしか届かない）
  window.chrome.webview.addEventListener('message', function (event) {
    const message = event.data;
    if (!message || typeof message !== 'object') return;
    // 簡易編集のメッセージは、本文を替えない（描画の世代を進めない・ページ内検索の状態を捨てない。04 §7.4）
    if (message.type === 'editrevert') {
      const run = page.findEditRun(message.token, message.run);
      if (run) page.revertEditRun(run, String(message.text || ''));
      return;
    }
    if (message.type === 'editsource') {
      // Markdown を追加（insert）は、空の入力欄を足す所に出す（M4-127）
      const insert = message.insert && typeof message.insert === 'object' ? { below: message.insert.below === true } : null;
      page.openSourceEditor(message.token, message.block, insert ? '' : String(message.text || ''), insert);
      return;
    }
    if (message.type === 'editdiagram') {
      page.openDiagramEditor(message.token, message.block, String(message.text || ''));
      return;
    }
    if (message.type === 'editinsert') {
      page.openInsertEditor(message);
      return;
    }
    if (message.type === 'editsync') {
      // 入力欄を出していれば確定してから返す（ページからのメッセージは順に届くので、ホストはそれまでの editrun をすべて受け取っている）
      if (state.sourceEditor) page.commitSourceEditor();
      if (state.insertEditor) page.commitInsertEditor();
      window.chrome.webview.postMessage({ type: 'editsynced', id: message.id });
      return;
    }
    if (message.type === 'editcaret') {
      if (state.editToken) page.caretToFindHit();
      return;
    }
    if (message.type === 'editmenuclose') {
      // 右クリックメニューを閉じた（今のメニューのものなら、行の強調を消し、メニューを出している間を終える。閉じた後にすぐ出し直したメニューの強調は、
      // 前のメニューの知らせでは消さない。M4-124・M4-239）
      if (message.id === state.editMenuId) {
        state.editMenuOpen = false;
        page.clearEditLine();
      }
      return;
    }
    if (message.type === 'scrollto') {
      // 目次パネルのクリック（M2-41）。本文は変えないので、図の描画などは止めない。飛んだ後に図・画像の描画で高さが変わっても、見出しが同じ位置に
      // 残るように保ち直す（リンクの見出しと同じ）
      page.stopScrollKeeper();
      if (typeof message.id === 'string' && page.scrollToFragment(message.id)) page.keepScrollWhileSettling(page.captureScroll());
      return;
    }
    // 今見えている先頭の行（外部エディタで、表示中の位置の行で開く。M2-54）。Markdown の本文を出していなければ、番号なしで返す
    if (message.type === 'topline') {
      const top = state.findSequence === null ? null : page.captureScroll();
      window.chrome.webview.postMessage({ type: 'topline', sequence: state.findSequence, line: top ? top.line : 0 });
      return;
    }
    // ページ内検索（M2-47）。本文は変えないので、描画は止めない。Markdown の本文を出していないとき（番号がない）は、文字を返さない
    if (message.type === 'findtext') {
      window.chrome.webview.postMessage({ type: 'findtext', sequence: state.findSequence, text: state.findSequence === null ? '' : page.collectFindText() });
      return;
    }
    if (message.type === 'find') {
      if (state.findSequence === null || message.sequence !== state.findSequence || !Array.isArray(message.ranges)) return;
      page.showFindHits(message.ranges, message.length, message.index, message.scroll === true);
      return;
    }
    if (message.type === 'findmove') {
      if (state.findSequence === null || message.sequence !== state.findSequence) return;
      page.setFindCurrent(message.index, true);
      return;
    }
    if (message.type === 'findclear') {
      page.clearFindMarks();
      return;
    }
    if (message.type === 'look') {
      // 本文のスタイル（02 §7.4。M4-14）。読みやすさ重視なら <html> に look-readable を付ける（css/readable.css が効く）。GitHub なら外す。
      // 本文は変えないので、描画は止めない
      document.documentElement.classList.toggle('look-readable', message.look !== 'github');
      return;
    }
    if (message.type === 'style') {
      // 独自 CSS（M2-46。ホストが設定のファイルを読んで送る）。文字として入れる（HTML としては解釈しない）。CSP（style-src）の下で効き、外部の読み込み
      // （@import・url() の https など）は CSP が止める。本文は変えないので、描画は止めない
      let element = document.getElementById('user-style');
      if (!element) {
        element = document.createElement('style');
        element.id = 'user-style';
        document.head.appendChild(element);
      }
      element.textContent = typeof message.css === 'string' ? message.css : '';
      // PDF 用の CSS（M4-42）があれば、それを最後に保つ（独自 CSS より強くする）
      const printStyle = document.getElementById('print-style');
      if (printStyle) document.head.appendChild(printStyle);
      return;
    }
    if (message.type === 'printstyle') {
      // PDF 用の CSS（PDF 出力の印刷元だけ。02 §7.6・04 §7.3。M4-42）。文字として入れ、いつも head の最後（独自 CSS より後ろ）に置く。本文は変えない
      let element = document.getElementById('print-style');
      if (!element) {
        element = document.createElement('style');
        element.id = 'print-style';
      }
      element.textContent = typeof message.css === 'string' ? message.css : '';
      document.head.appendChild(element);
      return;
    }
    if (message.type === 'printprep') {
      // PDF を作る前の準備（M4-42）。本文は描き直さない
      page.preparePrint(message);
      return;
    }
    // 前の本文の図の描画（非同期）と、位置の保ち直しは、ここで打ち切る。目次の今の位置も、前の本文のものは送らない
    state.renderGeneration++;
    state.diagramsDone = Promise.resolve();
    page.stopScrollKeeper();
    page.stopLazyMath();
    page.collectHeadings(null);
    // 本文を替えるので、ページ内検索の強調は捨てる（Markdown の本文なら、描いた後に番号を覚え直す）
    state.findSequence = null;
    state.findSegments = [];
    state.findHits = [];
    state.findCurrent = -1;
    // 本文を替えるので、編集モードの描画をやめる（本文のメッセージに目印があれば、描いた後に編集モードにし直す）。直していたランがあれば、
    // 編集を終えたことを先に知らせる（差し替えでフォーカスが外れても、目印を外した後なので知らせが出ないため）。ソースの編集の入力欄も
    // 同じ（打ちかけの文字は捨てる。ホストは、自分の操作で描き直す前に editsync で確定させる）
    const activeRun = page.editRunOf(document.activeElement);
    if (activeRun) page.postEditState('none', activeRun);
    else if (state.sourceEditor || state.insertEditor) page.postEditState('none', null);
    page.setupEditing(null);
    // Markdown の本文でないものを出すなら、覚えた図は捨てる（次の本文は別の文書の描き直しではない）
    if (message.type !== 'render') state.shownDiagrams = new Map();
    switch (message.type) {
      case 'render': {
        // 本文はホストでサニタイズ済み（04 §7.1）
        const started = performance.now();
        // 同じ文書の描き直しなら、見えている位置を覚えておく（知らせを出していたときは先頭から）
        const saved = (message.keepScroll === true && content.className === 'markdown-body') ? page.captureScroll() : null;
        // 簡易編集で行がずれたときは、目印の行をずらしてから戻す（M4-52）
        if (saved && saved.line > 0) saved.line = page.shiftedLine(saved.line, message.lineShift);
        state.violationReports = 0;
        // 同じ文書の描き直しなら、前に描いた図を使えるようにする（M4-57）
        state.reusableDiagrams = saved ? state.shownDiagrams : new Map();
        state.shownDiagrams = new Map();
        content.className = 'markdown-body';
        content.innerHTML = String(message.html || '');
        page.reuseDiagrams(content);
        state.reusableDiagrams = new Map();
        page.setupEditing(message.edit);
        page.highlightCode(content);
        page.addCopyButtons(content);
        const bodyDone = performance.now();
        // 数式の多い本文は、見えている所の数式だけを描く（M3-00o。時間には、先に描いた分だけが入る）
        page.renderMath(content, true);
        const mathDone = performance.now();
        const sequence = message.sequence;
        const numbered = typeof sequence === 'number';
        const generation = state.renderGeneration;
        rendered = true;
        page.collectHeadings(sequence);
        state.findSequence = numbered ? sequence : null;
        if (saved) {
          page.keepScrollWhileSettling(saved);
        } else if (typeof message.fragment === 'string' && message.fragment) {
          // 他の文書の見出しへのリンクで開いた（M2-40）。その見出しへスクロールし（見つからなければ先頭）、画像・図・数式の描画で高さが変わっても、
          // 見出しが同じ位置に残るように保ち直す（F5 の位置の保持と同じ仕組み）
          window.scrollTo(0, 0);
          if (page.scrollToFragment(message.fragment)) page.keepScrollWhileSettling(page.captureScroll());
        } else {
          window.scrollTo(0, 0);
        }
        // 図の描画が終わったら解く（PDF 出力の準備が待つ。M4-42）
        let diagramsFinished = null;
        state.diagramsDone = new Promise(function (resolve) { diagramsFinished = resolve; });
        // 本文を描いた後の次のフレームで、表示の時間をホストへ知らせ（01 §7.1。M2-19a）、それから図を描く（図は本文の表示を待たせない）
        page.afterNextPaint(function () {
          if (numbered) {
            window.chrome.webview.postMessage({
              type: 'painted', sequence: sequence, pageMs: performance.now() - started, bodyMs: bodyDone - started, mathMs: mathDone - bodyDone
            });
          }
          if (generation === state.renderGeneration) page.scheduleHeadingReport();
          if (generation !== state.renderGeneration) {
            diagramsFinished();
            return;
          }
          page.renderDiagrams(content, numbered ? function (count) {
            window.chrome.webview.postMessage({ type: 'diagrams', sequence: sequence, count: count, pageMs: performance.now() - started });
          } : null, diagramsFinished);
        });
        break;
      }
      case 'text': {
        // テキスト・コード（M2-32）。同じファイルの描き直し（F5）なら、見えている位置を保つ
        const started = performance.now();
        const savedY = (message.keepScroll === true && content.className === 'text-view') ? window.scrollY : null;
        const savedX = savedY === null ? 0 : window.scrollX;
        state.violationReports = 0;
        content.className = 'text-view';
        content.textContent = '';
        page.renderText(message);
        const bodyDone = performance.now();
        rendered = true;
        window.scrollTo(savedX, savedY === null ? 0 : savedY);
        const sequence = message.sequence;
        if (typeof sequence === 'number') {
          page.afterNextPaint(function () {
            window.chrome.webview.postMessage({ type: 'painted', sequence: sequence, pageMs: performance.now() - started, bodyMs: bodyDone - started, mathMs: 0 });
          });
        }
        break;
      }
      case 'image':
        // 画像（M2-33）。表示の時間は、画像を読み込んで描いた後に知らせる
        state.violationReports = 0;
        content.className = 'image-view';
        content.textContent = '';
        page.renderImage(message, performance.now());
        rendered = true;
        window.scrollTo(0, 0);
        break;
      case 'folder': {
        // フォルダの中身の一覧（M2-36）。同じフォルダの描き直し（F5）なら、見えている位置を保つ
        const started = performance.now();
        const savedY = (message.keepScroll === true && content.className === 'folder-view') ? window.scrollY : 0;
        content.className = 'folder-view';
        content.textContent = '';
        page.renderFolder(message);
        const bodyDone = performance.now();
        rendered = true;
        window.scrollTo(0, savedY);
        const sequence = message.sequence;
        if (typeof sequence === 'number') {
          page.afterNextPaint(function () {
            window.chrome.webview.postMessage({ type: 'painted', sequence: sequence, pageMs: performance.now() - started, bodyMs: bodyDone - started, mathMs: 0 });
          });
        }
        break;
      }
      case 'fileinfo':
        // ファイル情報（02 §6.1。M2-30）。項目は文字として出す（HTML として解釈しない）
        content.className = 'file-info';
        content.textContent = '';
        page.renderFileInfo(message);
        window.scrollTo(0, 0);
        break;
      case 'notice':
        // 表示できないときの知らせ（文字だけ。HTML として解釈しない）
        content.className = 'notice';
        content.textContent = String(message.text || '');
        window.scrollTo(0, 0);
        break;
      case 'clear':
        content.className = 'markdown-body';
        content.textContent = '';
        break;
    }
  });

  // 配色（prefers-color-scheme。ホストが設定に合わせて決める。M2-20）が変わったら、図を描き直す（図の色は描くときに決まるため）
  darkScheme.addEventListener('change', function () {
    // 前の配色で描いた図は、もう使わない（描き直した図を覚え直す）
    state.shownDiagrams = new Map();
    // 図の編集を出していれば、入力欄の最新の文字で描き直す（M4-128）
    if (state.sourceEditor && state.sourceEditor.diagram) page.drawDiagramEditor(state.sourceEditor);
    if (!state.mermaidApi) return;
    const elements = content.querySelectorAll('pre.mermaid, div.mermaid');
    if (elements.length === 0) return;
    // 描いている途中の図は打ち切って、新しい配色で描き直す
    state.renderGeneration++;
    page.drawDiagrams(state.mermaidApi, elements, state.renderGeneration).catch(function () { });
  });

  // 空打ち（M2-19a）。読み込んだ後のアイドルのときに、見本を見えない入れ物に描いて捨てる（最初の本文の表示で、レイアウト・字体の読み込み・
  // 強調表示・数式の初回の分を待たせないため。技術検証 T1 の M0-08）。本文（#content）には触れない。図（Mermaid）は大きいので読み込まない
  const WarmUpHtml =
    '<h1>見出し</h1><h2>小見出し</h2>' +
    '<p>本文の <strong>強調</strong> と <em>斜体</em> と <code>code</code> と <a href="#a">リンク</a>。English text 123.</p>' +
    '<table><thead><tr><th style="text-align: left">名前</th><th style="text-align: right">数</th></tr></thead>' +
    '<tbody><tr><td style="text-align: left">りんご</td><td style="text-align: right">3</td></tr></tbody></table>' +
    '<ul class="contains-task-list"><li class="task-list-item"><input type="checkbox" disabled checked> 済み</li><li>項目</li></ul>' +
    '<ol><li>番号</li></ol>' +
    '<blockquote><p>引用</p></blockquote>' +
    '<div class="markdown-alert markdown-alert-note"><p class="markdown-alert-title">Note</p><p>メモ</p></div>' +
    '<pre><code class="language-vb">Dim a As Integer = 1 \' コメント</code></pre>' +
    '<p>式 <span class="math">\\(a^2 + b^2 = c^2\\)</span></p><div class="math">\\[x = \\frac{1}{2}\\]</div>' +
    '<details class="front-matter"><summary>メタ情報</summary><pre><code>title: 見本</code></pre></details>' +
    '<hr>';
  // 本文をもう出したか（出した後の空打ちは、効き目がなく操作を止めるだけなので行わない）
  let rendered = false;
  function warmUp() {
    if (rendered) return;
    try {
      const box = document.createElement('div');
      box.className = 'markdown-body warmup';
      box.setAttribute('aria-hidden', 'true');
      box.innerHTML = WarmUpHtml;   // アプリの中の固定の見本
      document.body.appendChild(box);
      page.highlightCode(box);
      page.renderMath(box);
      void box.offsetHeight;   // レイアウトさせる
      window.requestAnimationFrame(function () { setTimeout(function () { box.remove(); }, 0); });
    } catch (e) {
      // 空打ちの失敗は表示に響かない
    }
  }
  if (typeof window.requestIdleCallback === 'function') {
    window.requestIdleCallback(warmUp, { timeout: 3000 });
  } else {
    setTimeout(warmUp, 500);
  }

  // 準備ができたことを知らせる（ホストは、これを受けてから本文を送る。描画のプロセスを読み直した後も届く）
  window.chrome.webview.postMessage({ type: 'ready' });
})(window.mdxPage);
