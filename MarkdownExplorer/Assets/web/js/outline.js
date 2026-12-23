// 目次の今の位置の知らせ（M2-42）と、ページ内検索の強調（M2-47）。
(function (page) {
  'use strict';
  const state = page.state;
  const { content } = page;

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
      page.stopScrollKeeper();
      marks[0].scrollIntoView({ block: 'center', inline: 'nearest' });
    }
  }

  // ほかのファイルへ渡すもの
  page.clearFindMarks = clearFindMarks;
  page.collectFindText = collectFindText;
  page.collectHeadings = collectHeadings;
  page.scheduleHeadingReport = scheduleHeadingReport;
  page.setFindCurrent = setFindCurrent;
  page.showFindHits = showFindHits;
})(window.mdxPage);
