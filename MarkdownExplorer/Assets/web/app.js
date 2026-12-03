// プレビュー・ビューワのページのスクリプト（04 §7、M2-19）。ホスト（アプリ）から届いたメッセージで、本文（サニタイズ済みの HTML）を差し込む。
// 名前付きのグローバル（window.名前）には頼らない（本文の要素の id で差し替えられないように。04 §7.1）。同梱のライブラリは、読み込んだ直後に受け取っておく。
'use strict';
(function () {
  const content = document.getElementById('content');
  const highlighter = (typeof hljs === 'object' && hljs) ? hljs : null;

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
    switch (message.type) {
      case 'render':
        // 本文はホストでサニタイズ済み（04 §7.1）
        violationReports = 0;
        content.className = 'markdown-body';
        content.innerHTML = String(message.html || '');
        highlightCode(content);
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

  // 準備ができたことを知らせる（ホストは、これを受けてから本文を送る。描画のプロセスを読み直した後も届く）
  window.chrome.webview.postMessage({ type: 'ready' });
})();
