// ページのスクリプトの土台（04 §7、M2-19）: 本文の入れ物（#content）・共有する状態（page.state）・同梱のライブラリ（highlight.js・KaTeX）の受け取り・
// CSP の違反の記録・コードの強調・コピーボタン・描画の後の待ち。同梱のライブラリは、読み込んだ直後に受け取っておく（名前付きのグローバルには、後から頼らない）。
(function (page) {
  'use strict';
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
  page.state = state;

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

  // ほかのファイルへ渡すもの
  page.MaxHighlightLength = MaxHighlightLength;
  page.addCopyButtons = addCopyButtons;
  page.afterNextPaint = afterNextPaint;
  page.content = content;
  page.delay = delay;
  page.escapeHtml = escapeHtml;
  page.highlightCode = highlightCode;
  page.highlighter = highlighter;
  page.mathRenderer = mathRenderer;
})(window.mdxPage);
