// PDF 出力の準備（M4-42）: 図・画像を待ち、数式を描き切り、折りたたみ・画像の包み・リンクを PDF 用に整えて、ホストへ知らせる。
(function (page) {
  'use strict';
  const state = page.state;
  const { content } = page;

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
    await Promise.race([state.diagramsDone.catch(function () { }), page.delay(PrintDiagramTimeout)]);
    await waitForImages(content, PrintImageTimeout).catch(function () { });
    if (generation !== printGeneration || contentGeneration !== state.renderGeneration) return;
    printStep(renderPendingMath);
    printStep(function () { setDetailsOpen(message.expandDetails === true); });
    printStep(function () { setImageSplit(message.splitImages === true); });
    printStep(removeAppLinks);
    if (typeof message.title === 'string' && message.title) document.title = message.title;
    page.afterNextPaint(function () {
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
    return Promise.race([Promise.all(waits), page.delay(timeout)]);
  }

  // 近づいたときに描く数式（M3-00o）の残りを、すべて描く
  function renderPendingMath() {
    page.stopLazyMath();
    const pending = content.querySelectorAll('.math-pending');
    for (let i = 0; i < pending.length; i++) page.renderMathElement(pending[i]);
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
        const target = page.fragmentTarget(href.substring(1));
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

  // ほかのファイルへ渡すもの
  page.preparePrint = preparePrint;
})(window.mdxPage);
