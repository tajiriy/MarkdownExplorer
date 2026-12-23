// 数式（KaTeX。M2-22・M3-00o）: 本文の数式を描く。数の多い本文は、見えている所とその上下だけを先に描く。
(function (page) {
  'use strict';
  const { mathRenderer } = page;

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

  // ほかのファイルへ渡すもの
  page.renderMath = renderMath;
  page.renderMathElement = renderMathElement;
  page.stopLazyMath = stopLazyMath;
})(window.mdxPage);
