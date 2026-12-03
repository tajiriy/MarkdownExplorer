// プレビュー・ビューワのページのスクリプト（04 §7、M2-19）。ホスト（アプリ）から届いたメッセージで、本文（サニタイズ済みの HTML）を差し込む。
// 名前付きのグローバル（window.名前）には頼らない（本文の要素の id で差し替えられないように。04 §7.1）。
'use strict';
(function () {
  const content = document.getElementById('content');

  // ホストからのメッセージ（PostWebMessageAsJson。ホストからしか届かない）
  window.chrome.webview.addEventListener('message', function (event) {
    const message = event.data;
    if (!message || typeof message !== 'object') return;
    switch (message.type) {
      case 'render':
        // 本文はホストでサニタイズ済み（04 §7.1）
        content.className = 'markdown-body';
        content.innerHTML = String(message.html || '');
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
