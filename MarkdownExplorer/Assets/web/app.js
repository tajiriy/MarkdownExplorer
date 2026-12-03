// プレビュー・ビューワのページのスクリプト（04 §7、M2-19）。ホスト（アプリ）から届いたメッセージで、本文（サニタイズ済みの HTML）を差し込む。
// 名前付きのグローバル（window.名前）には頼らない（本文の要素の id で差し替えられないように。04 §7.1）。同梱のライブラリは、読み込んだ直後に受け取っておく。
'use strict';
(function () {
  const content = document.getElementById('content');
  const highlighter = (typeof hljs === 'object' && hljs) ? hljs : null;
  const mathRenderer = (typeof katex === 'object' && katex) ? katex : null;

  // CSP で止めたものを、ホストの記録に残す（04 §7。同梱のライブラリが CSP に触れていないかを確かめるため。M2-21）。本文 1 つにつき 10 件まで
  const MaxViolationReports = 10;
  let violationReports = 0;
  document.addEventListener('securitypolicyviolation', function (event) {
    if (violationReports >= MaxViolationReports) return;
    violationReports++;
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

  // 数式（KaTeX。M2-22）。class="math" の span（文中）・div（別行）の文字を読み、区切り（\(…\)・\[…\]）を外して描く。要素には katex.render の
  // 結果だけを入れる（innerHTML で読み書きしない。生の HTML で書いた class="math" の要素もサニタイズを通るため。M2-11）。\href などの外へつながる
  // コマンドは使わせない（trust: false）。書き間違いは、例外にせずに赤い文字で出す（throwOnError: false）。極端な大きさ・展開は区切る
  const MathOptions = { throwOnError: false, trust: false, strict: 'ignore', maxSize: 50, maxExpand: 1000 };
  function renderMath(root) {
    if (!mathRenderer) return;
    const elements = root.querySelectorAll('span.math, div.math');
    for (let i = 0; i < elements.length; i++) {
      const element = elements[i];
      const display = element.tagName === 'DIV';
      const source = stripMathDelimiters(element.textContent);
      try {
        mathRenderer.render(source, element, Object.assign({ displayMode: display }, MathOptions));
      } catch (e) {
        // 描けない数式は、そのまま出す
      }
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

  // 図（Mermaid。M2-23）。約 3.6MB あるので、図のある本文を出すときに初めて読み込む（script 要素を足す。アプリの資産なので CSP の script-src で
  // 許している）。描くのは class="mermaid" の pre・div で、文字は textContent で読む（生の HTML で書いた要素もサニタイズを通るので）。
  // securityLevel: 'strict'（図の中の HTML のタグ・クリックの動作・リンクのスクリプトを使わせない）のまま描き、結果の SVG（Mermaid が DOMPurify で
  // 整えたもの）を入れる。書き間違いの図は、元の文字のまま出す。配色は prefers-color-scheme に合わせる
  const MermaidScript = 'lib/mermaid/mermaid.min.js';
  const darkScheme = window.matchMedia('(prefers-color-scheme: dark)');
  let mermaidApi = null;
  let mermaidLoading = null;
  let renderGeneration = 0;
  let diagramCount = 0;

  function loadMermaid() {
    if (mermaidApi) return Promise.resolve(mermaidApi);
    if (!mermaidLoading) {
      mermaidLoading = new Promise(function (resolve, reject) {
        const script = document.createElement('script');
        script.src = MermaidScript;
        script.onload = function () {
          // 読み込んだ直後に受け取っておく（名前付きのグローバルには、後から頼らない。本文の要素の id には user-content- が付き、name 属性は
          // サニタイズで落ちるので、この時点の mermaid が本文の要素に差し替えられることはない。04 §7.1）
          mermaidApi = (typeof mermaid === 'object' && mermaid) ? mermaid : null;
          if (mermaidApi) resolve(mermaidApi); else reject(new Error('Mermaid がない'));
        };
        script.onerror = function () { reject(new Error('Mermaid を読み込めない')); };
        document.head.appendChild(script);
      });
      // 読み込めなかったときは、次の図のある本文で読み直す
      mermaidLoading.catch(function () { mermaidLoading = null; });
    }
    return mermaidLoading;
  }

  function renderDiagrams(root) {
    const elements = root.querySelectorAll('pre.mermaid, div.mermaid');
    if (elements.length === 0) return;
    // 描き直し（配色の変更）でも元の文字を使えるように、描く前に覚えておく
    for (let i = 0; i < elements.length; i++) elements[i].dataset.mermaidSource = elements[i].textContent;
    const generation = renderGeneration;
    loadMermaid().then(function (api) {
      if (generation === renderGeneration) return drawDiagrams(api, elements, generation);
    }).catch(function () {
      // 図は元の文字のまま出す
    });
  }

  async function drawDiagrams(api, elements, generation) {
    api.initialize({
      startOnLoad: false,
      securityLevel: 'strict',
      suppressErrorRendering: true,
      theme: darkScheme.matches ? 'dark' : 'default',
      fontFamily: '"Segoe UI", "Yu Gothic UI", Meiryo, sans-serif'
    });
    for (let i = 0; i < elements.length; i++) {
      const element = elements[i];
      const source = element.dataset.mermaidSource;
      if (typeof source !== 'string') continue;
      const id = 'mermaid-diagram-' + (++diagramCount);
      try {
        // 書き間違いの図は描かない（元の文字のまま）
        if (!(await api.parse(source, { suppressErrors: true }))) continue;
        const result = await api.render(id, source);
        if (generation !== renderGeneration) return;
        element.innerHTML = result.svg;
        element.classList.add('mermaid-diagram');
      } catch (e) {
        // 描けない図は、そのまま出す
      } finally {
        // 描くときに Mermaid が body に作る一時の要素が残っていたら消す
        const leftover = document.getElementById('d' + id);
        if (leftover) leftover.remove();
      }
      if (generation !== renderGeneration) return;
    }
  }

  function languageOf(element) {
    const prefix = 'language-';
    for (let i = 0; i < element.classList.length; i++) {
      const name = element.classList[i];
      if (name.indexOf(prefix) === 0 && name.length > prefix.length) return name.substring(prefix.length);
    }
    return null;
  }

  // ホストからのメッセージ（PostWebMessageAsJson。ホストからしか届かない）
  window.chrome.webview.addEventListener('message', function (event) {
    const message = event.data;
    if (!message || typeof message !== 'object') return;
    // 前の本文の図の描画（非同期）は、ここで打ち切る
    renderGeneration++;
    switch (message.type) {
      case 'render':
        // 本文はホストでサニタイズ済み（04 §7.1）
        violationReports = 0;
        content.className = 'markdown-body';
        content.innerHTML = String(message.html || '');
        highlightCode(content);
        renderMath(content);
        renderDiagrams(content);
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
    if (!mermaidApi) return;
    const elements = content.querySelectorAll('pre.mermaid, div.mermaid');
    if (elements.length === 0) return;
    // 描いている途中の図は打ち切って、新しい配色で描き直す
    renderGeneration++;
    drawDiagrams(mermaidApi, elements, renderGeneration).catch(function () { });
  });

  // 準備ができたことを知らせる（ホストは、これを受けてから本文を送る。描画のプロセスを読み直した後も届く）
  window.chrome.webview.postMessage({ type: 'ready' });
})();
