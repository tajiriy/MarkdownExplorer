// T1 のスパイク: ホストから受け取った本文の HTML を差し込み、highlight.js・KaTeX・Mermaid で描画する。
// ページ全体は読み込み直さず、本文だけを差し替える（04 §7 の「再描画」）。
'use strict';
(function () {
  const webview = window.chrome.webview;
  let content = null;
  let mermaidLoading = null;

  function post(message) {
    webview.postMessage(message);
  }

  // CSP の違反をホストに知らせる（CSP の下で表示が崩れないかを確かめるため）
  document.addEventListener('securitypolicyviolation', function (e) {
    post({ type: 'csp', directive: e.violatedDirective, blocked: e.blockedURI, sample: e.sample });
  });

  function loadScript(src) {
    return new Promise(function (resolve, reject) {
      const script = document.createElement('script');
      script.src = src;
      script.onload = resolve;
      script.onerror = function () { reject(new Error('スクリプトを読み込めません: ' + src)); };
      document.head.appendChild(script);
    });
  }

  // Markdig の数式は \( \) と \[ \] で囲まれて出力される
  function stripMathDelimiters(text) {
    const t = text.trim();
    if ((t.startsWith('\\(') && t.endsWith('\\)')) || (t.startsWith('\\[') && t.endsWith('\\]'))) {
      return t.substring(2, t.length - 2);
    }
    return t;
  }

  async function render(html) {
    const start = performance.now();
    content.innerHTML = html;
    content.querySelectorAll('pre code').forEach(function (el) { hljs.highlightElement(el); });
    const bodyDone = performance.now();

    // 01 §7.1 の測り方に合わせ、KaTeX と Mermaid の時間は本文と分けて記録する
    content.querySelectorAll('.math').forEach(function (el) {
      katex.render(stripMathDelimiters(el.textContent), el, { displayMode: el.tagName === 'DIV', throwOnError: false });
    });
    const mathDone = performance.now();

    // Mermaid は大きい（約 5.5MB）ので、図があるときだけ読み込む
    const diagrams = content.querySelectorAll('.mermaid');
    if (diagrams.length > 0) {
      if (mermaidLoading === null) {
        mermaidLoading = loadScript('lib/mermaid/mermaid.min.js').then(function () {
          mermaid.initialize({ startOnLoad: false, securityLevel: 'strict' });
        });
      }
      await mermaidLoading;
      await mermaid.run({ nodes: diagrams });
    }
    const allDone = performance.now();
    post({ type: 'rendered', bodyMs: bodyDone - start, mathMs: mathDone - bodyDone, diagramMs: allDone - mathDone, diagrams: diagrams.length });
  }

  webview.addEventListener('message', function (e) {
    if (typeof e.data !== 'string') { return; }
    render(e.data).catch(function (err) { post({ type: 'error', message: String((err && err.stack) || err) }); });
  });

  document.addEventListener('DOMContentLoaded', function () {
    content = document.getElementById('content');
    post({ type: 'ready' });
  });
})();
