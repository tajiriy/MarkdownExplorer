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

    // 本文の描画の完了（01 §7.1 の終点）: 次のフレームの描画が終わるまで待ってからホストへ知らせる
    await new Promise(function (resolve) { requestAnimationFrame(function () { setTimeout(resolve, 0); }); });
    const painted = performance.now();
    post({ type: 'bodyPainted', bodyMs: bodyDone - start, paintMs: painted - bodyDone });

    // 01 §7.1 の測り方に合わせ、KaTeX と Mermaid の時間は本文と分けて記録する
    const mathStart = performance.now();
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
    post({ type: 'rendered', mathMs: mathDone - mathStart, diagramMs: allDone - mathDone, diagrams: diagrams.length });
  }

  // マウスのサイドボタン（button 3: 戻る、4: 進む）。ページの既定の動作（履歴の移動）を止め、ホストへ回す（04 §7）
  document.addEventListener('mousedown', function (e) {
    if (e.button === 3 || e.button === 4) { e.preventDefault(); }
  });
  document.addEventListener('mouseup', function (e) {
    if (e.button === 3 || e.button === 4) {
      e.preventDefault();
      post({ type: 'mouse', button: e.button === 3 ? 'back' : 'forward' });
    }
  });

  // Ctrl + ホイールのズームは IsZoomControlEnabled を無効にしてあるので、ここで受けてホストへ回す（04 §7）
  document.addEventListener('wheel', function (e) {
    if (e.ctrlKey) {
      e.preventDefault();
      post({ type: 'zoom', direction: e.deltaY < 0 ? 1 : -1 });
    }
  }, { passive: false });

  webview.addEventListener('message', function (e) {
    if (typeof e.data !== 'string') { return; }
    render(e.data).catch(function (err) { post({ type: 'error', message: String((err && err.stack) || err) }); });
  });

  document.addEventListener('DOMContentLoaded', function () {
    content = document.getElementById('content');
    post({ type: 'ready' });
  });
})();
