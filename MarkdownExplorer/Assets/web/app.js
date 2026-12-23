// プレビュー・ビューワのページのスクリプト（04 §7、M2-19）。ホスト（アプリ）から届いたメッセージで、本文（サニタイズ済みの HTML）を差し込む。
// 名前付きのグローバル（window.名前）には頼らない（本文の要素の id で差し替えられないように。04 §7.1）。同梱のライブラリは、読み込んだ直後に受け取っておく。
'use strict';
(function () {
  const state = {
    // CSP で止めたものを、ホストの記録に残した数（本文 1 つにつき MaxViolationReports まで）
    violationReports: 0,
    // 読み込んだ Mermaid（読み込む前は null）
    mermaidApi: null,
    // 本文の描画の世代（本文を替えるたびに進める。前の本文の図の描画・位置の保ち直しは、世代が違えば打ち切る）
    renderGeneration: 0,
    // 描いた図の数（図の要素の id に使う）
    diagramCount: 0,
    // 今の本文の図の描画が終わる（描き終えた・打ち切った・図がない）と解ける Promise（PDF 出力の準備が待つ。M4-42）
    diagramsDone: Promise.resolve(),
    // 同じ文書の描き直し（位置を保つ描き直し。簡易編集・自動リロード・F5）では、前に描いた同じ図の SVG を、本文を出すときにそのまま使う（直すたびに図が
    // 描き直されてちらつかないように。04 §7.4。M4-57）。キーは配色と図の文字。同じ図がいくつあっても、それぞれの SVG を順に使う。SVG は Mermaid が
    // 描いたもの（securityLevel: 'strict'）だけで、ホストからは受け取らない
    shownDiagrams: new Map(),
    // 前の本文で描いた図（描き直しのとき、本文を出す所で使い回す）
    reusableDiagrams: new Map(),
    // ページ内検索の状態: 今の本文の番号（Markdown の本文でなければ null）・文字のノードの対応・一致を囲んだ mark の並び・今の一致の番号
    findSequence: null,
    findSegments: [],
    findHits: [],
    findCurrent: -1,
    // 編集モードの目印（本文のメッセージの edit。null なら閲覧モード）。目印の合う data-run の span だけを、それぞれ編集の入れ物（contenteditable）にする
    // （カーソルと選択はランの外へ出ない。生の HTML に書いた data-run は目印が合わないので直せない）
    editToken: null,
    // メニューごとの番号。同じ番号の editmenuclose が届くまで、メニューを出している間とする（M4-239）
    editMenuId: 0,
    // 右クリックメニューを出している間か
    editMenuOpen: false,
    // ソースの編集の入力欄（出していなければ null。box・area・block・index）
    sourceEditor: null,
    // 足す入力欄の状態
    // （出していなければ null。id・kind・block・parts〔本文に入れた要素。表は行〕・rows〔parts ごとの入力欄の並び。表はセル、ほかは 1 つ〕・
    // inputs〔入力欄をすべて順に並べたもの〕・make〔次の入力欄を作る〕・hint〔空の間の案内〕）
    insertEditor: null
  };

  // ==== 描画の土台（本文の入れ物・コードの強調・コピーボタン・共通の道具） ====
  const content = document.getElementById('content');

  // コンパクト表示（プレビュー。02 §6.2。M2-31）。テンプレートの URL の ?compact で決める（ビューワは付けない）。最初の表示から効く
  if (/(^\?|&)compact(=|&|$)/.test(window.location.search)) document.documentElement.classList.add('compact');
  const highlighter = (typeof hljs === 'object' && hljs) ? hljs : null;
  const mathRenderer = (typeof katex === 'object' && katex) ? katex : null;

  // CSP で止めたものを、ホストの記録に残す（04 §7。同梱のライブラリが CSP に触れていないかを確かめるため。M2-21）。本文 1 つにつき 10 件まで
  const MaxViolationReports = 10;
  document.addEventListener('securitypolicyviolation', function (event) {
    if (state.violationReports >= MaxViolationReports) return;
    state.violationReports++;
    window.chrome.webview.postMessage({
      type: 'csp',
      directive: String(event.effectiveDirective || event.violatedDirective || ''),
      blocked: String(event.blockedURI || ''),
      source: String(event.sourceFile || ''),
      line: Number(event.lineNumber) || 0
    });
  });

  // コードの強調表示（highlight.js。M2-21）。言語を指定したコードブロックのうち、highlight.js が知っている言語だけを強調する（指定のないもの・
  // 知らない言語は、推測せずにそのまま出す）。大きすぎるブロックは強調しない（表示を待たせないため）
  const MaxHighlightLength = 256 * 1024;
  function highlightCode(root) {
    if (!highlighter) return;
    const blocks = root.querySelectorAll('pre > code[class*="language-"]');
    for (let i = 0; i < blocks.length; i++) {
      const block = blocks[i];
      const language = languageOf(block);
      if (!language || !highlighter.getLanguage(language)) continue;
      const text = block.textContent;
      if (text.length > MaxHighlightLength) continue;
      try {
        // highlight.js は文字をエスケープし、色の span（class だけ）を付けた HTML を返す
        block.innerHTML = highlighter.highlight(text, { language: language, ignoreIllegals: true }).value;
        block.classList.add('hljs');
      } catch (e) {
        // 強調できないコードは、そのまま出す
      }
    }
  }

  function escapeHtml(text) {
    return text.replace(/[&<>]/g, function (c) { return c === '&' ? '&amp;' : (c === '<' ? '&lt;' : '&gt;'); });
  }

  // 描いた後の次のフレーム（requestAnimationFrame の後の setTimeout）で callback を 1 回だけ呼ぶ。ページが見えないとき（最小化など）はフレームが
  // 来ないので、100 ms で呼ぶ（図を描き始められるように）
  function afterNextPaint(callback) {
    let done = false;
    function run() {
      if (done) return;
      done = true;
      callback();
    }
    window.requestAnimationFrame(function () { setTimeout(run, 0); });
    setTimeout(run, 100);
  }

  // コードのコピーボタン（02 §7.4。M2-27）。本文のコードブロック（pre > code）ごとに右上に置く（図・フロントマターには付けない）。押すとコードの文字を
  // クリップボードへ書く（ページの中の操作。ホストは通さない）。ボタンは DOM で作り、本文の HTML には混ぜない
  const CopyLabel = 'コピー';
  function addCopyButtons(root) {
    const blocks = root.querySelectorAll('pre > code');
    for (let i = 0; i < blocks.length; i++) {
      const pre = blocks[i].parentElement;
      if (pre.classList.contains('mermaid') || pre.closest('details.front-matter')) continue;
      // コードブロックは横にスクロールするので、ボタンは pre の外（包む入れ物の右上）に置く
      const wrapper = document.createElement('div');
      wrapper.className = 'code-block';
      pre.parentNode.insertBefore(wrapper, pre);
      wrapper.appendChild(pre);
      const button = document.createElement('button');
      button.type = 'button';
      button.className = 'code-copy';
      button.textContent = CopyLabel;
      button.setAttribute('aria-label', 'コードをコピー');
      button.addEventListener('click', onCopyClick);
      wrapper.appendChild(button);
    }
  }

  function onCopyClick(event) {
    const button = event.currentTarget;
    const code = button.parentElement ? button.parentElement.querySelector('pre > code') : null;
    if (!code) return;
    const done = function (text) {
      button.textContent = text;
      // 続けて押したときは、最後に押してから 1.5 秒で戻す
      clearTimeout(button.resetTimer);
      button.resetTimer = setTimeout(function () { button.textContent = CopyLabel; }, 1500);
    };
    if (!navigator.clipboard || typeof navigator.clipboard.writeText !== 'function') {
      done('コピーできません');
      return;
    }
    navigator.clipboard.writeText(code.textContent).then(function () { done('コピーしました'); }, function () { done('コピーできません'); });
  }

  function languageOf(element) {
    const prefix = 'language-';
    for (let i = 0; i < element.classList.length; i++) {
      const name = element.classList[i];
      if (name.indexOf(prefix) === 0 && name.length > prefix.length) return name.substring(prefix.length);
    }
    return null;
  }

  function delay(milliseconds) {
    return new Promise(function (resolve) { setTimeout(resolve, milliseconds); });
  }

  // ==== 位置の保持・リンク・マウスとホイール ====
  // 再描画（M2-25。04 §7 の「再描画」）。同じ文書を描き直すときは、見えている位置を保つ。画面の上端にかかる、行番号（data-line）の付いた要素を
  // 目印にして、描き直した後に同じ行の要素を同じ高さに戻す（同じ行がなければ、その前で最も近い行。目印がなければ、スクロールの位置をそのまま戻す）。
  // 描き直した後に画像の読み込み・図・数式で高さが変わっても、利用者が操作する（ホイール・キー・クリック・タッチ）までの間（2 秒まで）は、目印の位置に戻し続ける
  const ScrollSettleMilliseconds = 2000;
  let scrollKeeper = null;

  function captureScroll() {
    const elements = content.querySelectorAll('[data-line]');
    for (let i = 0; i < elements.length; i++) {
      const rect = elements[i].getBoundingClientRect();
      if (rect.bottom > 0 && rect.height > 0) {
        const line = parseInt(elements[i].getAttribute('data-line'), 10);
        if (line > 0) return { x: window.scrollX, y: window.scrollY, line: line, offset: rect.top };
      }
    }
    return { x: window.scrollX, y: window.scrollY, line: 0, offset: 0 };
  }

  function restoreScroll(saved) {
    const target = saved.line > 0 ? findLineElement(saved.line) : null;
    if (target) {
      window.scrollTo(saved.x, window.scrollY + target.getBoundingClientRect().top - saved.offset);
    } else {
      window.scrollTo(saved.x, saved.y);
    }
  }

  function findLineElement(line) {
    const elements = content.querySelectorAll('[data-line]');
    let best = null;
    let bestLine = 0;
    for (let i = 0; i < elements.length; i++) {
      const current = parseInt(elements[i].getAttribute('data-line'), 10);
      if (current === line) return elements[i];
      if (current < line && current > bestLine) {
        best = elements[i];
        bestLine = current;
      }
    }
    return best;
  }

  // 利用者の操作（これがあったら、位置の保ち直しをやめる。ブラウザが位置を補正しただけのときは続ける）
  const UserScrollEvents = ['wheel', 'keydown', 'pointerdown', 'touchstart'];

  function keepScrollWhileSettling(saved) {
    stopScrollKeeper();
    restoreScroll(saved);
    if (typeof ResizeObserver !== 'function') return;
    const keeper = { saved: saved, observer: null, timer: 0 };
    keeper.observer = new ResizeObserver(function () {
      if (scrollKeeper === keeper) restoreScroll(keeper.saved);
    });
    keeper.timer = setTimeout(function () {
      if (scrollKeeper === keeper) stopScrollKeeper();
    }, ScrollSettleMilliseconds);
    scrollKeeper = keeper;
    for (let i = 0; i < UserScrollEvents.length; i++) window.addEventListener(UserScrollEvents[i], stopScrollKeeper, { capture: true, passive: true });
    keeper.observer.observe(content);
  }

  function stopScrollKeeper() {
    if (!scrollKeeper) return;
    for (let i = 0; i < UserScrollEvents.length; i++) window.removeEventListener(UserScrollEvents[i], stopScrollKeeper, { capture: true });
    scrollKeeper.observer.disconnect();
    clearTimeout(scrollKeeper.timer);
    scrollKeeper = null;
  }

  // リンク（04 §7・§7.1。M2-26）。本文のリンクのクリック・中クリックを横取りして、ページは遷移しない。本文の中の見出し・脚注（#…）はここでスクロールし、
  // それ以外はホストへ送る（ホストが規則で開く）。中クリック・Ctrl+クリック・Shift+クリックは「新しいウィンドウで」の印を付ける
  function onLinkClick(event) {
    if (event.type === 'auxclick' && event.button !== 1) return;
    const target = event.target;
    if (!target || typeof target.closest !== 'function') return;
    // 図（SVG）のリンクも横取りする（SVG の a は xlink:href のこともあり、a[href] では当たらない。ページが遷移すると本文が失われる。M4-284）。
    // 値は生のまま送り、ホストが文書を基準に解いて、本文のリンクと同じ規則にかける
    const anchor = target.closest('a');
    if (!anchor || !content.contains(anchor)) return;
    let href = anchor.getAttribute('href');
    if (href === null) href = anchor.getAttributeNS('http://www.w3.org/1999/xlink', 'href');
    if (href === null) return;
    event.preventDefault();
    // 編集モードでは、リンクは開かない（リンクの中の文字にカーソルを置けるように。閲覧モードに戻すと開ける。02 §7.7）
    if (state.editToken) return;
    if (href.charAt(0) === '#') {
      scrollToFragment(href.substring(1));
      return;
    }
    window.chrome.webview.postMessage({ type: 'link', href: href, newWindow: event.type === 'auxclick' || event.ctrlKey || event.shiftKey });
  }
  document.addEventListener('click', onLinkClick, true);
  document.addEventListener('auxclick', onLinkClick, true);

  // 本文の中の見出し・脚注へスクロールする。本文の id には接頭辞（user-content-）が付いているので、読み替える（M2-14。本文の外の要素には飛ばない）。
  // 見つけてスクロールしたら true
  function scrollToFragment(fragment) {
    if (!fragment) {
      window.scrollTo(0, 0);
      return false;
    }
    const element = fragmentTarget(fragment);
    if (element) {
      element.scrollIntoView();
      return true;
    }
    return false;
  }

  // リンクの # の後（符号化されたまま）が指す本文の要素（本文の id には user-content- が付く。04 §7.1）。なければ null
  function fragmentTarget(fragment) {
    let name = fragment;
    try {
      name = decodeURIComponent(fragment);
    } catch (e) {
      // 符号化の崩れたものは、そのまま探す
    }
    if (!name) return null;
    const prefix = 'user-content-';
    const element = document.getElementById(name.indexOf(prefix) === 0 ? name : prefix + name);
    return element && content.contains(element) ? element : null;
  }

  // マウスのサイドボタン（戻る 3・進む 4）。ページの履歴の移動を止め、ホストの戻る・進むに回す（WebView2 の上では、ホストの WM_APPCOMMAND に来ない。M2-04）
  document.addEventListener('mousedown', function (event) {
    if (event.button === 3 || event.button === 4) event.preventDefault();
  }, true);
  document.addEventListener('mouseup', function (event) {
    if (event.button !== 3 && event.button !== 4) return;
    event.preventDefault();
    window.chrome.webview.postMessage({ type: 'navigate', direction: event.button === 3 ? 'back' : 'forward' });
  }, true);

  // Ctrl + ホイール（タッチパッドのピンチも Ctrl 付きのホイールで来る）。WebView2 自身の拡大は止めてあるので、向きをホストへ送り、倍率はホストが
  // 決める（M2-45）。ホイールの 1 目盛り（100 px）で 1 段階。ピンチの小さな動きは足し合わせ、半目盛りを超えたら 1 段階にする（続けて来ても段階を飛ばさない）
  let zoomDelta = 0;
  let zoomIdle = 0;
  document.addEventListener('wheel', function (event) {
    if (!event.ctrlKey) return;
    event.preventDefault();
    const scale = event.deltaMode === 1 ? 40 : event.deltaMode === 2 ? 800 : 1;
    zoomDelta += event.deltaY * scale;
    clearTimeout(zoomIdle);
    zoomIdle = setTimeout(function () { zoomDelta = 0; }, 300);
    if (Math.abs(zoomDelta) < 50) return;
    window.chrome.webview.postMessage({ type: 'zoom', direction: zoomDelta < 0 ? 'in' : 'out' });
    zoomDelta = 0;
  }, { capture: true, passive: false });

  // ==== 数式（KaTeX） ====
  // 数式（KaTeX。M2-22）。class="math" の span（文中）・div（別行）の文字を読み、区切り（\(…\)・\[…\]）を外して描く。要素には katex.render の
  // 結果だけを入れる（innerHTML で読み書きしない。生の HTML で書いた class="math" の要素もサニタイズを通るため。M2-11）。\href などの外へつながる
  // コマンドは使わせない（trust: false）。書き間違いは、例外にせずに赤い文字で出す（throwOnError: false）。極端な大きさ・展開は区切る
  const MathOptions = { throwOnError: false, trust: false, strict: 'ignore', maxSize: 50, maxExpand: 1000 };
  // 数式の多い本文は、見えている所とその上下の数式だけを描き、残りは近づいたときに描く（M3-00o。数式 2,000 個ほどの文書で、すべてを先に描くと、
  // KaTeX の変換と出力の配置で 2〜3 秒かかり、本文が出るのを待たせるため）。描く前の数式は文字を透明にしておく（TeX の文字を見せない）。
  // 見出しの中の数式は、目次の文字に使うので先に描く。数が少ない本文は、今までどおりすべて先に描く
  const EagerMathLimit = 50;
  const LazyMathMargin = '150% 0px';
  let mathObserver = null;
  function renderMath(root, lazy) {
    if (!mathRenderer) return;
    const elements = root.querySelectorAll('span.math, div.math');
    if (!lazy || elements.length <= EagerMathLimit || typeof IntersectionObserver !== 'function') {
      for (let i = 0; i < elements.length; i++) renderMathElement(elements[i]);
      return;
    }
    const observer = new IntersectionObserver(function (entries) {
      // 本文を替えた後に届いた、前の本文の知らせは使わない
      if (observer !== mathObserver) return;
      for (let i = 0; i < entries.length; i++) {
        const target = entries[i].target;
        // 同じ数式の知らせが続けて届いても、2 回は描かない（描いた後の文字を TeX として描き直さない）
        if (!entries[i].isIntersecting || !target.classList.contains('math-pending')) continue;
        observer.unobserve(target);
        renderMathElement(target);
      }
    }, { rootMargin: LazyMathMargin });
    mathObserver = observer;
    for (let i = 0; i < elements.length; i++) {
      const element = elements[i];
      if (element.closest('h1, h2, h3, h4, h5, h6')) {
        renderMathElement(element);
        continue;
      }
      element.classList.add('math-pending');
      observer.observe(element);
    }
  }

  // 近づいたときに描く数式の見張りをやめる（本文を替えるとき）
  function stopLazyMath() {
    if (mathObserver) {
      mathObserver.disconnect();
      mathObserver = null;
    }
  }

  function renderMathElement(element) {
    element.classList.remove('math-pending');
    const display = element.tagName === 'DIV';
    const source = stripMathDelimiters(element.textContent);
    try {
      mathRenderer.render(source, element, Object.assign({ displayMode: display }, MathOptions));
    } catch (e) {
      // 描けない数式は、そのまま出す
    }
  }

  function stripMathDelimiters(text) {
    const source = text.trim();
    if (source.length >= 4) {
      const open = source.substring(0, 2);
      const close = source.substring(source.length - 2);
      if ((open === '\\(' && close === '\\)') || (open === '\\[' && close === '\\]')) return source.substring(2, source.length - 2);
    }
    return source;
  }

  // ==== 図（Mermaid） ====
  // 図（Mermaid。M2-23）。約 5.8MB あるので、図のある本文を出すときに初めて読み込む（script 要素を足す。アプリの資産なので CSP の script-src で
  // 許している）。描くのは class="mermaid" の pre・div で、文字は textContent で読む（生の HTML で書いた要素もサニタイズを通るので）。
  // securityLevel: 'strict'（図の中の HTML のタグ・リンクのスクリプトを使わせない。図のリンク自体は残るので、クリックはページが横取りして本文のリンクの規則に回す）のまま描き、結果の SVG（Mermaid が DOMPurify で
  // 整えたもの）を入れる。書き間違いの図は、元の文字のまま出す。配色は prefers-color-scheme に合わせる
  const MermaidScript = 'lib/mermaid/mermaid.min.js';
  const darkScheme = window.matchMedia('(prefers-color-scheme: dark)');
  let mermaidLoading = null;
  // 箱のラベルの折り返す幅（px。02 §7.5。M4-116。07 §1 の 446）。Mermaid 12 の既定の 120（11 は 200）では、日本語は細かく折り返したり、1 文字だけ
  // 次の行に送られたりしやすい。12 は図の種類ごとに持つので、持っている 4 つすべてに渡す。図のフロントマター（config）・%%{init}%% で指定した幅が勝つ
  const DiagramWrappingWidth = 300;
  // 図のラベルの幅の誤差を吸収する（04 §7。M4-116。07 §1 の 361）。Mermaid（11・12）は、ラベルに折り返す幅を max-width として付けて幅を測り、測った幅が
  // 折り返す幅と厳密に等しいときだけ折り返しに切り替える。表示の倍率（表示スケール × ズーム）が 1 でないと、測った幅が 200.00003 などになって
  // 折り返さず、1 行のまま箱で切れる。図を描いている間だけ、foreignObject の直下の要素の幅が max-width との差 LabelWidthTolerance 未満なら、
  // max-width ちょうどにして返す（max-width で抑えた幅は max-width を超えないので、1 行で収まる文字の幅を直しても、折り返しの箱に 1 行で入るだけ）
  const LabelWidthTolerance = 0.5;
  let drawingDiagrams = 0;
  let labelMeasureInstalled = false;

  function installLabelMeasure() {
    if (labelMeasureInstalled) return;
    labelMeasureInstalled = true;
    const measure = HTMLElement.prototype.getBoundingClientRect;
    HTMLElement.prototype.getBoundingClientRect = function () {
      const rect = measure.call(this);
      if (drawingDiagrams === 0) return rect;
      const parent = this.parentNode;
      if (!parent || parent.localName !== 'foreignObject' || parent.namespaceURI !== 'http://www.w3.org/2000/svg') return rect;
      const maxWidth = this.style.maxWidth;
      if (!/^\d+(\.\d+)?px$/.test(maxWidth)) return rect;
      const limit = parseFloat(maxWidth);
      if (Math.abs(rect.width - limit) >= LabelWidthTolerance) return rect;
      return new DOMRect(rect.x, rect.y, limit, rect.height);
    };
  }

  // 図を 1 つ描く（描いている間だけ、ラベルの幅の誤差を吸収する）
  async function renderDiagram(api, id, source) {
    installLabelMeasure();
    drawingDiagrams++;
    try {
      return await api.render(id, source);
    } finally {
      drawingDiagrams--;
    }
  }

  function diagramKey(source) {
    return (darkScheme.matches ? 'dark' : 'default') + '\n' + source;
  }

  function rememberDiagram(key, svg) {
    const list = state.shownDiagrams.get(key);
    if (list) list.push(svg); else state.shownDiagrams.set(key, [svg]);
  }

  // 前の本文で描いた同じ図があれば、その SVG を入れる（本文を出した直後に呼ぶ。入れた図は、後の描画で描かない）
  function reuseDiagrams(root) {
    if (state.reusableDiagrams.size === 0) return;
    const elements = root.querySelectorAll('pre.mermaid, div.mermaid');
    for (let i = 0; i < elements.length; i++) {
      const element = elements[i];
      const source = element.textContent;
      const key = diagramKey(source);
      const list = state.reusableDiagrams.get(key);
      if (!list || list.length === 0) continue;
      const svg = list.shift();
      element.dataset.mermaidSource = source;
      element.dataset.mermaidReused = '1';
      element.innerHTML = svg;
      element.classList.add('mermaid-diagram');
      rememberDiagram(key, svg);
    }
  }

  function loadMermaid() {
    if (state.mermaidApi) return Promise.resolve(state.mermaidApi);
    if (!mermaidLoading) {
      mermaidLoading = new Promise(function (resolve, reject) {
        const script = document.createElement('script');
        script.src = MermaidScript;
        script.onload = function () {
          // 読み込んだ直後に受け取っておく（名前付きのグローバルには、後から頼らない。本文の要素の id には user-content- が付き、name 属性は
          // サニタイズで落ちるので、この時点の mermaid が本文の要素に差し替えられることはない。04 §7.1）
          state.mermaidApi = (typeof mermaid === 'object' && mermaid) ? mermaid : null;
          if (state.mermaidApi) resolve(state.mermaidApi); else reject(new Error('Mermaid がない'));
        };
        script.onerror = function () { reject(new Error('Mermaid を読み込めない')); };
        document.head.appendChild(script);
      });
      // 読み込めなかったときは、次の図のある本文で読み直す
      mermaidLoading.catch(function () { mermaidLoading = null; });
    }
    return mermaidLoading;
  }

  // onDrawn は、図を描き終えたときに描いた数で呼ぶ（打ち切った・図がない・読み込めなかったときは呼ばない）。finished は、図の描画が終わったとき
  // （描き終えた・打ち切った・図がない・読み込めなかった）に必ず呼ぶ（PDF 出力の準備が待つ。M4-42）
  function renderDiagrams(root, onDrawn, finished) {
    const done = typeof finished === 'function' ? finished : function () { };
    // 前の本文の SVG を使った図（reuseDiagrams）は描かない
    const elements = Array.prototype.filter.call(root.querySelectorAll('pre.mermaid, div.mermaid'), function (element) {
      return element.dataset.mermaidReused !== '1';
    });
    if (elements.length === 0) {
      done();
      return;
    }
    // 描き直し（配色の変更）でも元の文字を使えるように、描く前に覚えておく
    for (let i = 0; i < elements.length; i++) elements[i].dataset.mermaidSource = elements[i].textContent;
    const generation = state.renderGeneration;
    loadMermaid().then(function (api) {
      if (generation === state.renderGeneration) return drawDiagrams(api, elements, generation);
      return -1;
    }).then(function (drawn) {
      if (drawn >= 0 && onDrawn) onDrawn(drawn);
    }).catch(function () {
      // 図は元の文字のまま出す
    }).then(done, done);
  }

  // 図の描き方（本文の図と、図の編集の図で同じもの。配色は今の配色）。見た目（look）と並べ方（layout）は渡さず、Mermaid 12 の既定（図の種類ごとの
  // neo・classic と ELK）に任せる（02 §7.5。07 §1 の 445）
  function initializeMermaid(api) {
    // 図の種類ごとに別のオブジェクトにする（Mermaid が設定に書き足しても、ほかの種類に移らないように）
    api.initialize({
      startOnLoad: false,
      securityLevel: 'strict',
      suppressErrorRendering: true,
      theme: darkScheme.matches ? 'dark' : 'default',
      fontFamily: '"Segoe UI", "Yu Gothic UI", Meiryo, sans-serif',
      flowchart: { wrappingWidth: DiagramWrappingWidth },
      state: { wrappingWidth: DiagramWrappingWidth },
      usecase: { wrappingWidth: DiagramWrappingWidth },
      agentflow: { wrappingWidth: DiagramWrappingWidth }
    });
  }

  // 描いた図の数を返す（打ち切ったときは -1）
  async function drawDiagrams(api, elements, generation) {
    let drawn = 0;
    initializeMermaid(api);
    for (let i = 0; i < elements.length; i++) {
      const element = elements[i];
      const source = element.dataset.mermaidSource;
      if (typeof source !== 'string') continue;
      const id = 'mermaid-diagram-' + (++state.diagramCount);
      try {
        // 書き間違いの図は描かない（元の文字のまま）
        if (!(await api.parse(source, { suppressErrors: true }))) continue;
        const key = diagramKey(source);
        const result = await renderDiagram(api, id, source);
        if (generation !== state.renderGeneration) return -1;
        element.innerHTML = result.svg;
        element.classList.add('mermaid-diagram');
        rememberDiagram(key, result.svg);
        drawn++;
      } catch (e) {
        // 描けない図は、そのまま出す
      } finally {
        // 描くときに Mermaid が body に作る一時の要素が残っていたら消す
        const leftover = document.getElementById('d' + id);
        if (leftover) leftover.remove();
      }
      if (generation !== state.renderGeneration) return -1;
    }
    return drawn;
  }

  // ==== Markdown 以外の表示（ファイル情報・テキスト・画像・フォルダ） ====
  // ファイル情報（02 §6.1。M2-30）。大きいアイコン・名前・種類・大きさ・更新日時・場所と、添える文、「開く」ボタン。すべて DOM で作り、文字は textContent で
  // 入れる。アイコンは PNG の data: URL の形のときだけ出す。「開く」はホストへ送り、何を開くかはホストが決める
  const IconPattern = /^data:image\/png;base64,[A-Za-z0-9+/=]+$/;
  function renderFileInfo(message) {
    const text = function (value) { return typeof value === 'string' ? value : ''; };
    const icon = text(message.icon);
    if (IconPattern.test(icon)) {
      const image = document.createElement('img');
      image.className = 'file-info-icon';
      image.alt = '';
      image.src = icon;
      content.appendChild(image);
    }
    const name = document.createElement('div');
    name.className = 'file-info-name';
    name.textContent = text(message.name);
    content.appendChild(name);
    const list = document.createElement('dl');
    const rows = [['種類', text(message.typeName)], ['大きさ', text(message.size)], ['更新日時', text(message.modified)], ['場所', text(message.location)],
      ['リンク先', text(message.linkTarget)]];
    for (let i = 0; i < rows.length; i++) {
      if (!rows[i][1]) continue;
      const term = document.createElement('dt');
      term.textContent = rows[i][0];
      const value = document.createElement('dd');
      value.textContent = rows[i][1];
      list.appendChild(term);
      list.appendChild(value);
    }
    content.appendChild(list);
    if (text(message.note)) {
      const note = document.createElement('p');
      note.className = 'file-info-note';
      note.textContent = text(message.note);
      content.appendChild(note);
    }
    if (message.canView === true) {
      // プレビューしない大きい Markdown を、ビューワで開く（M2-39。何を開くかはホストが決める）
      const view = document.createElement('button');
      view.type = 'button';
      view.className = 'file-info-viewer';
      view.textContent = 'ビューワで開く';
      view.addEventListener('click', function () { window.chrome.webview.postMessage({ type: 'viewer' }); });
      content.appendChild(view);
    }
    if (message.canDownload === true) {
      // クラウドのみのファイルを、ダウンロードして表示する（M2-37。何を出すかはホストが決める）
      const download = document.createElement('button');
      download.type = 'button';
      download.className = 'file-info-download';
      download.textContent = '表示する（ダウンロードされます）';
      download.addEventListener('click', function () { window.chrome.webview.postMessage({ type: 'download' }); });
      content.appendChild(download);
    }
    if (message.canOpen === true) {
      const button = document.createElement('button');
      button.type = 'button';
      button.className = 'file-info-open';
      button.textContent = '開く';
      button.addEventListener('click', function () { window.chrome.webview.postMessage({ type: 'open' }); });
      content.appendChild(button);
    }
  }

  // テキスト・コード（02 §6.1・§6.2。M2-32）。見出し（文字コードと行の数）・添える文と、行番号の列と本文の列。本文は折り返さず、横にスクロールしても
  // 行番号は左に残す。言語（拡張子でホストが決める）があり、highlight.js が知っていて、256KB までのときだけ色を付ける（推測はしない）。行番号は本文を
  // 選んでコピーしたときに混ざらないようにする。本文は 1 行ずつ高さをそろえた要素にする（日本語など、ほかの字体で描く文字のある行は高くなり、行番号の
  // 列とずれるため）。500 行ずつのまとまりにし、見えていないまとまりは描かない（content-visibility。1MB のログでも表示を待たせないため）。
  // 本文の HTML は、文字をエスケープしたものと、highlight.js がエスケープして色の span（class だけ）を付けたものだけから作る
  const LinesPerChunk = 500;
  function renderText(message) {
    const text = typeof message.text === 'string' ? message.text : '';
    const info = document.createElement('div');
    info.className = 'text-info';
    info.textContent = typeof message.info === 'string' ? message.info : '';
    content.appendChild(info);
    if (typeof message.note === 'string' && message.note) {
      const note = document.createElement('div');
      note.className = 'text-note';
      note.textContent = message.note;
      content.appendChild(note);
    }
    if (!text) return;
    const language = typeof message.language === 'string' ? message.language : '';
    let lines = null;
    if (language && highlighter && highlighter.getLanguage(language) && text.length <= MaxHighlightLength) {
      try {
        lines = splitHighlighted(highlighter.highlight(text, { language: language, ignoreIllegals: true }).value);
      } catch (e) {
        // 強調できないものは、そのまま出す
        lines = null;
      }
    }
    const codeTag = lines ? '<code class="hljs">' : '<code>';
    if (!lines) lines = escapeHtml(text).split('\n');
    // 最後の改行の後は行にしない（ホストの TextPreview.CountLines と同じ数え方）
    if (text.charAt(text.length - 1) === '\n') lines.pop();
    const body = document.createElement('div');
    body.className = 'text-body';
    // 行番号の列の幅（桁の数。まとまりごとに描くので、幅をそろえて本文の列の位置を合わせる）
    body.style.setProperty('--text-digits', String(Math.max(2, String(lines.length).length)));
    const parts = [];
    for (let start = 0; start < lines.length; start += LinesPerChunk) {
      const end = Math.min(start + LinesPerChunk, lines.length);
      let numbers = String(start + 1);
      for (let i = start + 2; i <= end; i++) numbers += '\n' + i;
      parts.push('<div class="text-chunk" style="--text-lines:' + (end - start) + '"><pre class="text-gutter" aria-hidden="true">' + numbers +
        '</pre><pre class="text-code">' + codeTag + '<span class="line">' + lines.slice(start, end).join('</span><span class="line">') + '</span></code></pre></div>');
    }
    body.innerHTML = parts.join('');
    content.appendChild(body);
  }

  // 画像（02 §6.2。M2-33）。見出し（種類と大きさ。読み込んだら幅と高さを足す。SVG は足さない〔ホストが pixelSize で決める〕）と、ペインに合わせて
  // 縮小した画像（大きくはしない）。URL は表示中のファイル自体の URL（view.）だけを受ける。SVG も <img> で読むので、中のスクリプトは動かない。
  // 読み込めなかったら、その旨を出してホストへ知らせる
  const ViewOrigin = 'https://view.mdexplorer.example/';
  function renderImage(message, started) {
    const sequence = message.sequence;
    const numbered = typeof sequence === 'number';
    const generation = state.renderGeneration;
    const baseInfo = typeof message.info === 'string' ? message.info : '';
    const info = document.createElement('div');
    info.className = 'image-info';
    info.textContent = baseInfo;
    content.appendChild(info);
    const frame = document.createElement('div');
    frame.className = 'image-frame';
    content.appendChild(frame);
    const failed = function () {
      if (generation !== state.renderGeneration) return;
      frame.textContent = '';
      const note = document.createElement('p');
      note.className = 'image-error';
      note.textContent = '画像を表示できませんでした（壊れている、読めない、場所が応答しない、など）。F5 で読み直します。';
      frame.appendChild(note);
      if (numbered) window.chrome.webview.postMessage({ type: 'imagefailed', sequence: sequence });
    };
    const url = typeof message.url === 'string' ? message.url : '';
    if (url.indexOf(ViewOrigin) !== 0) {
      failed();
      return;
    }
    const image = document.createElement('img');
    image.alt = '';
    image.addEventListener('load', function () {
      if (generation !== state.renderGeneration) return;
      if (image.naturalWidth > 0 && image.naturalHeight > 0) {
        if (message.pixelSize === true) {
          info.textContent = (baseInfo ? baseInfo + '・' : '') + image.naturalWidth.toLocaleString('en-US') + ' × ' + image.naturalHeight.toLocaleString('en-US') + ' ピクセル';
        }
      } else {
        // 大きさを決められない画像は、ペインに合わせて広げる
        image.classList.add('image-fill');
      }
      if (numbered) {
        afterNextPaint(function () {
          window.chrome.webview.postMessage({ type: 'painted', sequence: sequence, pageMs: performance.now() - started, bodyMs: 0, mathMs: 0 });
        });
      }
    });
    image.addEventListener('error', failed);
    image.src = url;
    frame.appendChild(image);
  }

  // フォルダの中身の一覧（02 §6.1。M2-36）。名前・見出し（数）と、項目の表（名前・更新日時・大きさ）と、出さなかった数。文字はすべて textContent で入れる
  const MaxFolderItems = 100;
  function renderFolder(message) {
    const text = function (value) { return typeof value === 'string' ? value : ''; };
    const name = document.createElement('div');
    name.className = 'folder-name';
    name.textContent = text(message.name);
    content.appendChild(name);
    const info = document.createElement('div');
    info.className = 'folder-info';
    info.textContent = text(message.info);
    content.appendChild(info);
    const items = Array.isArray(message.items) ? message.items : [];
    if (items.length > 0) {
      const table = document.createElement('table');
      table.className = 'folder-items';
      const body = document.createElement('tbody');
      for (let i = 0; i < items.length && i < MaxFolderItems; i++) {
        const item = items[i] || {};
        const row = document.createElement('tr');
        const nameCell = document.createElement('td');
        nameCell.className = 'folder-item-name';
        const mark = document.createElement('span');
        mark.className = item.folder === true ? 'folder-mark folder-mark-folder' : 'folder-mark folder-mark-file';
        mark.setAttribute('aria-hidden', 'true');
        nameCell.appendChild(mark);
        nameCell.appendChild(document.createTextNode(text(item.name)));
        nameCell.title = text(item.name);
        const modified = document.createElement('td');
        modified.className = 'folder-item-modified';
        modified.textContent = text(item.modified);
        const size = document.createElement('td');
        size.className = 'folder-item-size';
        size.textContent = text(item.size);
        row.appendChild(nameCell);
        row.appendChild(modified);
        row.appendChild(size);
        body.appendChild(row);
      }
      table.appendChild(body);
      content.appendChild(table);
    }
    if (text(message.more)) {
      const more = document.createElement('div');
      more.className = 'folder-more';
      more.textContent = text(message.more);
      content.appendChild(more);
    }
  }

  // highlight.js の結果（エスケープした文字と、色の span〔<span class="…">・</span>〕だけ）を行に分ける。行をまたぐ span（複数行のコメント・文字列）は、
  // 行の終わりで閉じ、次の行の始めで開き直す
  const HighlightToken = /<span[^>]*>|<\/span>|\n/g;
  function splitHighlighted(html) {
    const lines = [];
    const open = [];
    let current = '';
    let last = 0;
    HighlightToken.lastIndex = 0;
    let match;
    while ((match = HighlightToken.exec(html)) !== null) {
      current += html.substring(last, match.index);
      last = HighlightToken.lastIndex;
      const token = match[0];
      if (token === '\n') {
        lines.push(current + '</span>'.repeat(open.length));
        current = open.join('');
      } else if (token === '</span>') {
        open.pop();
        current += token;
      } else {
        open.push(token);
        current += token;
      }
    }
    lines.push(current + html.substring(last));
    return lines;
  }

  // ==== 目次の今の位置・ページ内検索 ====
  // 目次の今の位置（02 §7.2。M2-42）。ビューワ（コンパクト表示でないページ）で、本文の見出し（h1〜h4。目次と同じ）のうち、上端が画面の上の方より上にある
  // 最後のものを今の見出しとし、変わったときだけホストへ送る（本文の番号を添える）。スクロールのたびに 1 フレームに 1 回だけ、二分探索で決める
  // （見出しの多い文書でも重くしない）。いちばん下までスクロールしたときは、画面に入っている最後の見出しにする（スクロールできない短い文書は除く）。
  // 描かれていない見出し（閉じた details の中など）は、上端が 0 になって二分探索の前提（文書の順に上端が増える）を崩すので、集めるときに除き、
  // 開閉したら集め直す
  const tracksHeadings = !document.documentElement.classList.contains('compact');
  let headingElements = [];
  let headingSequence = null;
  let currentHeading = null;
  let headingPending = false;
  function collectHeadings(sequence) {
    headingElements = (tracksHeadings && typeof sequence === 'number')
      ? Array.prototype.filter.call(content.querySelectorAll('h1[id], h2[id], h3[id], h4[id]'), function (element) { return element.getClientRects().length > 0; })
      : [];
    headingSequence = typeof sequence === 'number' ? sequence : null;
    currentHeading = null;
  }
  function scheduleHeadingReport() {
    if (headingPending || headingElements.length === 0) return;
    headingPending = true;
    window.requestAnimationFrame(reportHeading);
  }
  function reportHeading() {
    headingPending = false;
    if (headingElements.length === 0) return;
    const scrollHeight = document.documentElement.scrollHeight;
    const atBottom = scrollHeight > window.innerHeight + 2 && window.innerHeight + window.scrollY >= scrollHeight - 2;
    const threshold = atBottom ? window.innerHeight : Math.min(80, window.innerHeight / 4);
    let low = 0;
    let high = headingElements.length - 1;
    let found = -1;
    while (low <= high) {
      const middle = (low + high) >> 1;
      if (headingElements[middle].getBoundingClientRect().top <= threshold) {
        found = middle;
        low = middle + 1;
      } else {
        high = middle - 1;
      }
    }
    const id = found >= 0 ? headingElements[found].id : '';
    if (id === currentHeading) return;
    currentHeading = id;
    window.chrome.webview.postMessage({ type: 'heading', sequence: headingSequence, id: id });
  }
  if (tracksHeadings) {
    window.addEventListener('scroll', scheduleHeadingReport, { passive: true });
    window.addEventListener('resize', scheduleHeadingReport);
    // details の開閉（toggle は泡立たないので、捕捉で受ける）。本文の見出しを集め直す
    content.addEventListener('toggle', function () {
      if (headingSequence === null) return;
      collectHeadings(headingSequence);
      scheduleHeadingReport();
    }, true);
  }

  // ページ内検索（M2-47）。照合はホストが行う（名前検索と同じ正規化。02 §7.4）。ページは本文の文字（数式・図・ボタンを除き、ブロックの境目に改行を
  // 入れたもの）を返し、ホストが返した範囲を mark で囲んで強調する。WebView2 の検索の機能は使わない
  // 数式（描く前の TeX の文字も。M3-00o）・図・ボタンなどの中は探さない
  const FindSkip = '.math, .katex, .mermaid, svg, button, script, style';
  const FindBlocks = 'p, li, h1, h2, h3, h4, h5, h6, pre, td, th, blockquote, dt, dd, summary, div, table, tr, details';

  // 本文の文字と、文字の位置から文字のノードへの対応を作る
  function collectFindText() {
    const segments = [];
    const parts = [];
    let length = 0;
    let lastBlock = null;
    const walker = document.createTreeWalker(content, NodeFilter.SHOW_TEXT | NodeFilter.SHOW_ELEMENT, {
      acceptNode: function (node) {
        if (node.nodeType === Node.ELEMENT_NODE) {
          if (node.matches(FindSkip)) return NodeFilter.FILTER_REJECT;
          return node.tagName === 'BR' ? NodeFilter.FILTER_ACCEPT : NodeFilter.FILTER_SKIP;
        }
        return NodeFilter.FILTER_ACCEPT;
      }
    });
    for (let node = walker.nextNode(); node; node = walker.nextNode()) {
      if (node.nodeType === Node.ELEMENT_NODE) {
        parts.push('\n');
        length++;
        continue;
      }
      // ブロックの境目には改行を入れる（段落をまたいで一致させない）
      const block = node.parentElement ? node.parentElement.closest(FindBlocks) : null;
      if (block !== lastBlock) {
        if (length > 0) {
          parts.push('\n');
          length++;
        }
        lastBlock = block;
      }
      segments.push({ node: node, start: length, length: node.data.length });
      parts.push(node.data);
      length += node.data.length;
    }
    state.findSegments = segments;
    return parts.join('');
  }

  function clearFindMarks() {
    if (state.findHits.length === 0) return;
    const parents = new Set();
    for (let i = 0; i < state.findHits.length; i++) {
      const marks = state.findHits[i];
      for (let j = 0; j < marks.length; j++) {
        const mark = marks[j];
        const parent = mark.parentNode;
        if (!parent) continue;
        while (mark.firstChild) parent.insertBefore(mark.firstChild, mark);
        parent.removeChild(mark);
        parents.add(parent);
      }
    }
    // 分けた文字のノードを元どおりにつなぐ（文字は変わらないので、次に集める文字の位置も変わらない）
    parents.forEach(function (parent) { parent.normalize(); });
    state.findHits = [];
    state.findCurrent = -1;
  }

  // offset より前で始まる最後の文字のノードの番号
  function lastSegmentBefore(offset) {
    let low = 0;
    let high = state.findSegments.length - 1;
    let found = -1;
    while (low <= high) {
      const middle = (low + high) >> 1;
      if (state.findSegments[middle].start < offset) {
        found = middle;
        low = middle + 1;
      } else {
        high = middle - 1;
      }
    }
    return found;
  }

  // 一致の範囲（[開始, 長さ] の並び。前から順で重ならない）を mark で囲む。後ろの一致から囲む（前の一致の位置が、分けたノードでずれないように）
  function showFindHits(ranges, length, index, scroll) {
    clearFindMarks();
    // ホストが照合した文字と、今の本文の文字が違えば（本文が変わった）、当てない
    if (collectFindText().length !== length) return;
    const hits = new Array(ranges.length);
    for (let i = ranges.length - 1; i >= 0; i--) {
      const range = ranges[i];
      const marks = [];
      hits[i] = marks;
      if (!Array.isArray(range) || typeof range[0] !== 'number' || typeof range[1] !== 'number') continue;
      const start = range[0];
      const end = start + range[1];
      for (let j = lastSegmentBefore(end); j >= 0; j--) {
        const segment = state.findSegments[j];
        const segmentEnd = segment.start + segment.length;
        if (segmentEnd <= start) break;
        const localStart = Math.max(start, segment.start) - segment.start;
        const localEnd = Math.min(end, segmentEnd) - segment.start;
        if (localEnd <= localStart) continue;
        const node = segment.node;
        if (localEnd < node.data.length) node.splitText(localEnd);
        const target = localStart > 0 ? node.splitText(localStart) : node;
        const mark = document.createElement('mark');
        mark.className = 'find-hit';
        target.parentNode.insertBefore(mark, target);
        mark.appendChild(target);
        marks.unshift(mark);
      }
    }
    state.findHits = hits;
    setFindCurrent(index, scroll);
  }

  // 今の一致を替える。閉じた details の中なら開く。scroll なら、そこへスクロールする
  function setFindCurrent(index, scroll) {
    if (state.findCurrent >= 0 && state.findHits[state.findCurrent]) {
      state.findHits[state.findCurrent].forEach(function (mark) { mark.classList.remove('find-current'); });
    }
    state.findCurrent = (typeof index === 'number' && index >= 0 && index < state.findHits.length) ? index : -1;
    if (state.findCurrent < 0) return;
    const marks = state.findHits[state.findCurrent];
    if (marks.length === 0) return;
    marks.forEach(function (mark) { mark.classList.add('find-current'); });
    for (let element = marks[0].parentElement; element && element !== content; element = element.parentElement) {
      if (element.tagName === 'DETAILS' && !element.open) element.open = true;
    }
    if (scroll) {
      stopScrollKeeper();
      marks[0].scrollIntoView({ block: 'center', inline: 'nearest' });
    }
  }

  // ==== PDF 出力の準備 ====
  // PDF 出力の準備（PDF 出力の印刷元だけ。02 §7.6・04 §7.3。M4-42）。図を描き終え、画像を読み込み終えるのを待ってから、描いていない数式をすべて描き、
  // 折りたたみを開く／戻す、画像・図を包む／戻す（画像のページ送りをしないとき）、アプリの中だけで意味を持つリンクを外し、題を替えて、次のフレームで
  // printready（ホストが付けた番号）を返す。新しい準備・新しい本文が来たら、前の準備は返さない（ホストは最後の番号だけを待ち、本文を送り直したときは
  // 準備も送り直す）。途中の段階が例外で失敗しても、残りの段階を行って printready は返す（ホストを待たせ続けない。失敗はコンソールに残す）
  const PrintImageTimeout = 10000;
  const PrintDiagramTimeout = 30000;
  let printGeneration = 0;
  async function preparePrint(message) {
    const generation = ++printGeneration;
    const contentGeneration = state.renderGeneration;
    // 図は全体で 30 秒まで待つ（過ぎたら、描けた分で作る）。画像はすべて並べて待ち、全体で 10 秒まで
    await Promise.race([state.diagramsDone.catch(function () { }), delay(PrintDiagramTimeout)]);
    await waitForImages(content, PrintImageTimeout).catch(function () { });
    if (generation !== printGeneration || contentGeneration !== state.renderGeneration) return;
    printStep(renderPendingMath);
    printStep(function () { setDetailsOpen(message.expandDetails === true); });
    printStep(function () { setImageSplit(message.splitImages === true); });
    printStep(removeAppLinks);
    if (typeof message.title === 'string' && message.title) document.title = message.title;
    afterNextPaint(function () {
      if (generation !== printGeneration || contentGeneration !== state.renderGeneration) return;
      window.chrome.webview.postMessage({ type: 'printready', id: message.id });
    });
  }

  function printStep(step) {
    try {
      step();
    } catch (e) {
      console.error('PDF 出力の準備の途中で失敗した', e);
    }
  }

  // 本文の画像の読み込みを待つ（すべてを並べて待ち、全体で timeout ミリ秒まで。読めなかった画像は待たない）
  function waitForImages(root, timeout) {
    const images = root.querySelectorAll('img');
    const waits = [];
    for (let i = 0; i < images.length; i++) {
      const image = images[i];
      if (image.complete) continue;
      waits.push(new Promise(function (resolve) {
        image.addEventListener('load', resolve, { once: true });
        image.addEventListener('error', resolve, { once: true });
      }));
    }
    if (waits.length === 0) return Promise.resolve();
    return Promise.race([Promise.all(waits), delay(timeout)]);
  }

  // 近づいたときに描く数式（M3-00o）の残りを、すべて描く
  function renderPendingMath() {
    stopLazyMath();
    const pending = content.querySelectorAll('.math-pending');
    for (let i = 0; i < pending.length; i++) renderMathElement(pending[i]);
  }

  // 閉じた折りたたみを開く（開いたものに印を付ける）。open が false なら、印を付けたものだけを閉じ直す。フロントマターは開かない
  function setDetailsOpen(open) {
    const all = content.querySelectorAll('details');
    for (let i = 0; i < all.length; i++) {
      const details = all[i];
      if (details.classList.contains('front-matter')) continue;
      if (open) {
        if (!details.open) {
          details.open = true;
          details.dataset.printOpened = '1';
        }
      } else if (details.dataset.printOpened) {
        details.open = false;
        delete details.dataset.printOpened;
      }
    }
  }

  // 画像のページ送りをしない（07 §1 の 274）: 段落の中に画像だけがあるもの（リンクで包んだものを含む）と、描いた図を、本来の縦横比（aspect-ratio）を
  // 持つ箱（.print-split。PDF 用の CSS で、中身を絶対配置にする）で包む。split が false なら、包んだものを戻す
  function setImageSplit(split) {
    if (!split) {
      const boxes = content.querySelectorAll('.print-split');
      for (let i = 0; i < boxes.length; i++) {
        const box = boxes[i];
        while (box.firstChild) box.parentNode.insertBefore(box.firstChild, box);
        box.remove();
      }
      return;
    }
    const images = content.querySelectorAll('img');
    for (let i = 0; i < images.length; i++) {
      const image = images[i];
      if (image.closest('.print-split') || !isLoneImage(image) || !(image.naturalWidth > 0 && image.naturalHeight > 0)) continue;
      const width = positiveNumber(image.getAttribute('width'));
      const height = positiveNumber(image.getAttribute('height'));
      const ratioWidth = width && height ? width : image.naturalWidth;
      const ratioHeight = width && height ? height : image.naturalHeight;
      wrapForSplit(image, (width || image.naturalWidth) + 'px', ratioWidth, ratioHeight);
    }
    const diagrams = content.querySelectorAll('.mermaid-diagram > svg');
    for (let i = 0; i < diagrams.length; i++) {
      const svg = diagrams[i];
      const box = svg.viewBox && svg.viewBox.baseVal;
      if (svg.closest('.print-split') || !box || !(box.width > 0 && box.height > 0)) continue;
      const maxWidth = positiveNumber(svg.style.maxWidth);
      wrapForSplit(svg, (maxWidth || box.width) + 'px', box.width, box.height);
    }
  }

  function wrapForSplit(element, width, ratioWidth, ratioHeight) {
    const box = document.createElement('span');
    box.className = 'print-split';
    box.style.width = width;
    box.style.maxWidth = '100%';
    box.style.aspectRatio = ratioWidth + ' / ' + ratioHeight;
    // 中央に寄せた段落・図の中なら、箱も中央に置く
    const parent = element.parentElement;
    if (parent && window.getComputedStyle(parent).textAlign === 'center') {
      box.style.marginLeft = 'auto';
      box.style.marginRight = 'auto';
    }
    element.parentNode.insertBefore(box, element);
    box.appendChild(element);
  }

  // 段落の中に画像だけがある（前後は空白だけ。リンクで包んでいてもよい）
  function isLoneImage(image) {
    let node = image;
    const link = node.parentElement;
    if (link && link.tagName === 'A' && isOnlyChild(link, node)) node = link;
    const paragraph = node.parentElement;
    return !!paragraph && paragraph.tagName === 'P' && isOnlyChild(paragraph, node);
  }

  function isOnlyChild(parent, child) {
    for (let node = parent.firstChild; node; node = node.nextSibling) {
      if (node === child) continue;
      if (node.nodeType === Node.TEXT_NODE && !node.textContent.trim()) continue;
      return false;
    }
    return true;
  }

  // 数か px の大きさ（"640"・"640px"）だけを数にする。% や em などの単位が付いたもの・0 以下は 0（本来の大きさを使う）
  function positiveNumber(text) {
    const match = /^\s*(\d+(?:\.\d+)?)\s*(?:px)?\s*$/i.exec(String(text || ''));
    if (!match) return 0;
    const value = parseFloat(match[1]);
    return value > 0 && isFinite(value) ? value : 0;
  }

  // PDF に残すリンクを 3 つに限る: http(s) のうち仮想ホスト（*.mdexplorer.example）でないもの、mailto、本文の中の見出し・脚注（#…）。それ以外
  // （ローカルのファイル・Markdown の仮想 URL など。ローカルのパスを PDF に残さないため）は href を外す（文字は残す）。#… は、クリックではページの
  // スクリプトが接頭辞（user-content-）付きの id に読み替えているが、印刷ではスクリプトが動かないので、行き先の id に書き換える（行き先がなければ外す）
  function removeAppLinks() {
    const links = content.querySelectorAll('a[href]');
    for (let i = 0; i < links.length; i++) {
      const link = links[i];
      const href = link.getAttribute('href') || '';
      if (href.charAt(0) === '#') {
        const target = fragmentTarget(href.substring(1));
        if (target) link.setAttribute('href', '#' + target.id); else link.removeAttribute('href');
        continue;
      }
      let keep = false;
      try {
        const url = new URL(href, document.baseURI);
        const host = url.hostname.toLowerCase().replace(/\.$/, '');
        keep = (url.protocol === 'mailto:') ||
          ((url.protocol === 'https:' || url.protocol === 'http:') && host !== 'mdexplorer.example' && !host.endsWith('.mdexplorer.example'));
      } catch (e) {
        keep = false;
      }
      if (!keep) link.removeAttribute('href');
    }
  }

  // ==== 簡易編集: ラン（文字の直し） ====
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
    clearEditLine();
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
    clearFindMarks();
    state.findHits = [];
    state.findCurrent = -1;
    placeCaret(run, offset);
  }

  // ==== 簡易編集: 右クリックメニュー ====
  // ---- 簡易編集: 右クリック・ソースの編集・同期・検索の後のカーソル（02 §7.7、04 §7.4。M4-53） ----
  // element を含む、目印の合ういちばん内側のブロック（なければ null）
  function editBlockOf(element) {
    let node = element && element.nodeType === 1 ? element : (element ? element.parentElement : null);
    while (node && node !== content && content.contains(node)) {
      if (editIndex(node, 'data-block') >= 0) return node;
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
      if (editIndex(blocks[i], 'data-block') < 0) continue;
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
    if (!state.editToken || inEditor(event.target)) return;
    event.preventDefault();
    if (state.sourceEditor || state.insertEditor) {
      focusEditor();
      return;
    }
    const keyboard = event.button === -1;
    const activeRun = editRunOf(document.activeElement);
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
    if (block) message.block = editIndex(block, 'data-block');
    const cell = target && typeof target.closest === 'function' ? target.closest('td, th') : (target && target.parentElement ? target.parentElement.closest('td, th') : null);
    const table = cell ? cell.closest('table') : null;
    if (table && content.contains(table) && editIndex(table, 'data-block') >= 0) {
      message.table = editIndex(table, 'data-block');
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
    addLinkTarget(message, (keyboard ? activeRun : editRunOf(event.target)) || null);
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
    if (inEditor(event.target)) return;
    event.preventDefault();
    if (state.sourceEditor) closeSourceEditor(true); else escapeInsertEditor();
  });

  // 直せない所のダブルクリック（ホストがステータスバーに「ソースを編集」で直せることを出す）
  content.addEventListener('dblclick', function (event) {
    if (!state.editToken || editRunOf(event.target) || inEditor(event.target)) return;
    // 図のダブルクリックは図の編集を頼む（入力欄を出している間は頼まずに入力欄へ戻る。M4-128）
    const diagram = event.target && typeof event.target.closest === 'function' ? event.target.closest('pre.mermaid, div.mermaid') : null;
    const index = diagram && content.contains(diagram) ? editIndex(diagram, 'data-block') : -1;
    if (index >= 0) {
      if (state.sourceEditor || state.insertEditor) {
        focusEditor();
      } else {
        window.chrome.webview.postMessage({ type: 'editdiagramopen', token: state.editToken, block: index });
      }
      return;
    }
    window.chrome.webview.postMessage({ type: 'editdenied' });
  });

  // ==== 簡易編集: ソース・図の入力欄 ====
  // ソースの編集の入力欄を、ブロックの表示の代わりに出す（等幅の字。中身の行の数に合わせて高さを広げる）。insert（{ below }）なら Markdown を追加の
  // 空の入力欄で、ブロックは隠さずに、段落を足す所（index のブロックの前・後ろ。-1 は文書の最後）に出す（M4-127）
  function openSourceEditor(token, index, text, insert) {
    if (!state.editToken || token !== state.editToken || !Number.isInteger(index) || index < (insert ? -1 : 0)) return;
    // ブロック（足す所）が見つからなければ、今の入力欄（あれば）も状態もそのままにする
    let block = null, place = null;
    if (insert) {
      place = blockInsertPlace(index, insert.below);
      if (!place) return;
    } else {
      block = content.querySelector('[data-block="' + state.editToken + ':' + index + '"]');
      if (!block) return;
    }
    // 入力欄を出している間は出さず、その入力欄へ戻る（ホストは頼む前に同期して確定させるので、操作が重なったときのほかは起きない。打った文字を黙って
    // 捨てない。足す入力欄と同じ）
    if (state.insertEditor || state.sourceEditor) {
      focusEditor();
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
    setRunsEditable(false);
    postEditState('source', null);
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
    setRunsEditable(true);
    if (notify) postEditState('none', null);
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
      focusEditor();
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
    setRunsEditable(false);
    postEditState('source', null);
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
          api = await loadMermaid();
        } catch (e) {
          if (state.sourceEditor === editor) showDiagramError(diagram, '図を描く部品を読み込めません');
          return;
        }
        if (state.sourceEditor !== editor) return;
        initializeMermaid(api);
        const dark = darkScheme.matches;
        const id = 'mermaid-diagram-' + (++state.diagramCount);
        try {
          await api.parse(source);
          const result = await renderDiagram(api, id, source);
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
      rememberDiagram(diagramKey(lines.map(function (line) { return line + '\n'; }).join('')), diagram.drawnSvg);
    }
    window.chrome.webview.postMessage({ type: 'editdiagramcommit', token: state.editToken, block: editor.index, text: value });
    closeSourceEditor(true);
  }

  // ==== 簡易編集: 足す入力欄 ====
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
    return state.insertEditor && state.insertEditor.kind === 'row' ? textWithBreaks(input) : input.textContent;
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
      insertCellBreak(input);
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
    setRunsEditable(false);
    placeCaretIn(made.cells[0], false);
    postEditState('source', null);
  }

  // 打った分をまとめて確定してホストへ送る（ホストが足して描き直す。空の入力欄は足さない）。indexes を渡したら、その番号の入力欄（表は行）だけを送る
  function commitInsertEditor(indexes) {
    if (!state.insertEditor) return;
    const editor = state.insertEditor;
    const rows = indexes ? indexes.map(function (i) { return editor.rows[i]; }) : editor.rows;
    const message = { type: 'editinsertcommit', token: state.editToken, id: editor.id, kind: editor.kind, block: editor.block };
    if (editor.kind === 'row') {
      message.rows = rows.map(function (cells) { return cells.map(textWithBreaks); });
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
    setRunsEditable(true);
    if (notify) postEditState('none', null);
  }

  // ==== ホストからのメッセージの振り分け・空打ち・準備ができた知らせ ====
  // ホストからのメッセージ（PostWebMessageAsJson。ホストからしか届かない）
  window.chrome.webview.addEventListener('message', function (event) {
    const message = event.data;
    if (!message || typeof message !== 'object') return;
    // 簡易編集のメッセージは、本文を替えない（描画の世代を進めない・ページ内検索の状態を捨てない。04 §7.4）
    if (message.type === 'editrevert') {
      const run = findEditRun(message.token, message.run);
      if (run) revertEditRun(run, String(message.text || ''));
      return;
    }
    if (message.type === 'editsource') {
      // Markdown を追加（insert）は、空の入力欄を足す所に出す（M4-127）
      const insert = message.insert && typeof message.insert === 'object' ? { below: message.insert.below === true } : null;
      openSourceEditor(message.token, message.block, insert ? '' : String(message.text || ''), insert);
      return;
    }
    if (message.type === 'editdiagram') {
      openDiagramEditor(message.token, message.block, String(message.text || ''));
      return;
    }
    if (message.type === 'editinsert') {
      openInsertEditor(message);
      return;
    }
    if (message.type === 'editsync') {
      // 入力欄を出していれば確定してから返す（ページからのメッセージは順に届くので、ホストはそれまでの editrun をすべて受け取っている）
      if (state.sourceEditor) commitSourceEditor();
      if (state.insertEditor) commitInsertEditor();
      window.chrome.webview.postMessage({ type: 'editsynced', id: message.id });
      return;
    }
    if (message.type === 'editcaret') {
      if (state.editToken) caretToFindHit();
      return;
    }
    if (message.type === 'editmenuclose') {
      // 右クリックメニューを閉じた（今のメニューのものなら、行の強調を消し、メニューを出している間を終える。閉じた後にすぐ出し直したメニューの強調は、
      // 前のメニューの知らせでは消さない。M4-124・M4-239）
      if (message.id === state.editMenuId) {
        state.editMenuOpen = false;
        clearEditLine();
      }
      return;
    }
    if (message.type === 'scrollto') {
      // 目次パネルのクリック（M2-41）。本文は変えないので、図の描画などは止めない。飛んだ後に図・画像の描画で高さが変わっても、見出しが同じ位置に
      // 残るように保ち直す（リンクの見出しと同じ）
      stopScrollKeeper();
      if (typeof message.id === 'string' && scrollToFragment(message.id)) keepScrollWhileSettling(captureScroll());
      return;
    }
    // 今見えている先頭の行（外部エディタで、表示中の位置の行で開く。M2-54）。Markdown の本文を出していなければ、番号なしで返す
    if (message.type === 'topline') {
      const top = state.findSequence === null ? null : captureScroll();
      window.chrome.webview.postMessage({ type: 'topline', sequence: state.findSequence, line: top ? top.line : 0 });
      return;
    }
    // ページ内検索（M2-47）。本文は変えないので、描画は止めない。Markdown の本文を出していないとき（番号がない）は、文字を返さない
    if (message.type === 'findtext') {
      window.chrome.webview.postMessage({ type: 'findtext', sequence: state.findSequence, text: state.findSequence === null ? '' : collectFindText() });
      return;
    }
    if (message.type === 'find') {
      if (state.findSequence === null || message.sequence !== state.findSequence || !Array.isArray(message.ranges)) return;
      showFindHits(message.ranges, message.length, message.index, message.scroll === true);
      return;
    }
    if (message.type === 'findmove') {
      if (state.findSequence === null || message.sequence !== state.findSequence) return;
      setFindCurrent(message.index, true);
      return;
    }
    if (message.type === 'findclear') {
      clearFindMarks();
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
      preparePrint(message);
      return;
    }
    // 前の本文の図の描画（非同期）と、位置の保ち直しは、ここで打ち切る。目次の今の位置も、前の本文のものは送らない
    state.renderGeneration++;
    state.diagramsDone = Promise.resolve();
    stopScrollKeeper();
    stopLazyMath();
    collectHeadings(null);
    // 本文を替えるので、ページ内検索の強調は捨てる（Markdown の本文なら、描いた後に番号を覚え直す）
    state.findSequence = null;
    state.findSegments = [];
    state.findHits = [];
    state.findCurrent = -1;
    // 本文を替えるので、編集モードの描画をやめる（本文のメッセージに目印があれば、描いた後に編集モードにし直す）。直していたランがあれば、
    // 編集を終えたことを先に知らせる（差し替えでフォーカスが外れても、目印を外した後なので知らせが出ないため）。ソースの編集の入力欄も
    // 同じ（打ちかけの文字は捨てる。ホストは、自分の操作で描き直す前に editsync で確定させる）
    const activeRun = editRunOf(document.activeElement);
    if (activeRun) postEditState('none', activeRun);
    else if (state.sourceEditor || state.insertEditor) postEditState('none', null);
    setupEditing(null);
    // Markdown の本文でないものを出すなら、覚えた図は捨てる（次の本文は別の文書の描き直しではない）
    if (message.type !== 'render') state.shownDiagrams = new Map();
    switch (message.type) {
      case 'render': {
        // 本文はホストでサニタイズ済み（04 §7.1）
        const started = performance.now();
        // 同じ文書の描き直しなら、見えている位置を覚えておく（知らせを出していたときは先頭から）
        const saved = (message.keepScroll === true && content.className === 'markdown-body') ? captureScroll() : null;
        // 簡易編集で行がずれたときは、目印の行をずらしてから戻す（M4-52）
        if (saved && saved.line > 0) saved.line = shiftedLine(saved.line, message.lineShift);
        state.violationReports = 0;
        // 同じ文書の描き直しなら、前に描いた図を使えるようにする（M4-57）
        state.reusableDiagrams = saved ? state.shownDiagrams : new Map();
        state.shownDiagrams = new Map();
        content.className = 'markdown-body';
        content.innerHTML = String(message.html || '');
        reuseDiagrams(content);
        state.reusableDiagrams = new Map();
        setupEditing(message.edit);
        highlightCode(content);
        addCopyButtons(content);
        const bodyDone = performance.now();
        // 数式の多い本文は、見えている所の数式だけを描く（M3-00o。時間には、先に描いた分だけが入る）
        renderMath(content, true);
        const mathDone = performance.now();
        const sequence = message.sequence;
        const numbered = typeof sequence === 'number';
        const generation = state.renderGeneration;
        rendered = true;
        collectHeadings(sequence);
        state.findSequence = numbered ? sequence : null;
        if (saved) {
          keepScrollWhileSettling(saved);
        } else if (typeof message.fragment === 'string' && message.fragment) {
          // 他の文書の見出しへのリンクで開いた（M2-40）。その見出しへスクロールし（見つからなければ先頭）、画像・図・数式の描画で高さが変わっても、
          // 見出しが同じ位置に残るように保ち直す（F5 の位置の保持と同じ仕組み）
          window.scrollTo(0, 0);
          if (scrollToFragment(message.fragment)) keepScrollWhileSettling(captureScroll());
        } else {
          window.scrollTo(0, 0);
        }
        // 図の描画が終わったら解く（PDF 出力の準備が待つ。M4-42）
        let diagramsFinished = null;
        state.diagramsDone = new Promise(function (resolve) { diagramsFinished = resolve; });
        // 本文を描いた後の次のフレームで、表示の時間をホストへ知らせ（01 §7.1。M2-19a）、それから図を描く（図は本文の表示を待たせない）
        afterNextPaint(function () {
          if (numbered) {
            window.chrome.webview.postMessage({
              type: 'painted', sequence: sequence, pageMs: performance.now() - started, bodyMs: bodyDone - started, mathMs: mathDone - bodyDone
            });
          }
          if (generation === state.renderGeneration) scheduleHeadingReport();
          if (generation !== state.renderGeneration) {
            diagramsFinished();
            return;
          }
          renderDiagrams(content, numbered ? function (count) {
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
        renderText(message);
        const bodyDone = performance.now();
        rendered = true;
        window.scrollTo(savedX, savedY === null ? 0 : savedY);
        const sequence = message.sequence;
        if (typeof sequence === 'number') {
          afterNextPaint(function () {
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
        renderImage(message, performance.now());
        rendered = true;
        window.scrollTo(0, 0);
        break;
      case 'folder': {
        // フォルダの中身の一覧（M2-36）。同じフォルダの描き直し（F5）なら、見えている位置を保つ
        const started = performance.now();
        const savedY = (message.keepScroll === true && content.className === 'folder-view') ? window.scrollY : 0;
        content.className = 'folder-view';
        content.textContent = '';
        renderFolder(message);
        const bodyDone = performance.now();
        rendered = true;
        window.scrollTo(0, savedY);
        const sequence = message.sequence;
        if (typeof sequence === 'number') {
          afterNextPaint(function () {
            window.chrome.webview.postMessage({ type: 'painted', sequence: sequence, pageMs: performance.now() - started, bodyMs: bodyDone - started, mathMs: 0 });
          });
        }
        break;
      }
      case 'fileinfo':
        // ファイル情報（02 §6.1。M2-30）。項目は文字として出す（HTML として解釈しない）
        content.className = 'file-info';
        content.textContent = '';
        renderFileInfo(message);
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
    if (state.sourceEditor && state.sourceEditor.diagram) drawDiagramEditor(state.sourceEditor);
    if (!state.mermaidApi) return;
    const elements = content.querySelectorAll('pre.mermaid, div.mermaid');
    if (elements.length === 0) return;
    // 描いている途中の図は打ち切って、新しい配色で描き直す
    state.renderGeneration++;
    drawDiagrams(state.mermaidApi, elements, state.renderGeneration).catch(function () { });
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
      highlightCode(box);
      renderMath(box);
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
})();
