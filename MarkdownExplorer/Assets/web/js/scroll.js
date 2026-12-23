// 位置の保持（再描画のあと、見ている位置を保つ。M2-25）・リンクの横取りと本文の中の見出しへの移動（M2-26）・マウスのサイドボタン・Ctrl + ホイール。
(function (page) {
  'use strict';
  const state = page.state;
  const { content } = page;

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

  // ほかのファイルへ渡すもの
  page.captureScroll = captureScroll;
  page.fragmentTarget = fragmentTarget;
  page.keepScrollWhileSettling = keepScrollWhileSettling;
  page.scrollToFragment = scrollToFragment;
  page.stopScrollKeeper = stopScrollKeeper;
})(window.mdxPage);
