// 図（Mermaid。M2-23・M4-57・M4-116）: 図のある本文を出すときに Mermaid を読み込んで描く。前に描いた同じ図は使い回す。
(function (page) {
  'use strict';
  const state = page.state;

  // 図（Mermaid。M2-23）。約 5.8MB あるので、図のある本文を出すときに初めて読み込む（script 要素を足す。アプリの資産なので CSP の script-src で
  // 許している）。描くのは class="mermaid" の pre・div で、文字は textContent で読む（生の HTML で書いた要素もサニタイズを通るので）。
  // securityLevel: 'strict'（図の中の HTML のタグ・リンクのスクリプトを使わせない。図のリンク自体は残るので、クリックはページが横取りして本文のリンクの規則に回す）のまま描き、結果の SVG（Mermaid が DOMPurify で
  // 整えたもの）を入れる。書き間違いの図は、元の文字のまま出す。配色は prefers-color-scheme に合わせる
  const MermaidScript = 'lib/mermaid/mermaid.min.js';
  const darkScheme = window.matchMedia('(prefers-color-scheme: dark)');
  let mermaidLoading = null;
  // 箱のラベルの折り返す幅（px。02 §7.5。M4-116。07 §1 の 446）。Mermaid 12 の既定の 120（11 は 200）では、日本語は細かく折り返したり、1 文字だけ
  // 次の行に送られたりしやすい。12 は図の種類ごとに持つので、持っている 4 つすべてに渡す。図のフロントマター（config）・%%{init}%% で指定した幅が勝つ
  const DiagramWrappingWidth = 300;
  // 図のラベルの幅の誤差を吸収する（04 §7。M4-116。07 §1 の 361）。Mermaid（11・12）は、ラベルに折り返す幅を max-width として付けて幅を測り、測った幅が
  // 折り返す幅と厳密に等しいときだけ折り返しに切り替える。表示の倍率（表示スケール × ズーム）が 1 でないと、測った幅が 200.00003 などになって
  // 折り返さず、1 行のまま箱で切れる。図を描いている間だけ、foreignObject の直下の要素の幅が max-width との差 LabelWidthTolerance 未満なら、
  // max-width ちょうどにして返す（max-width で抑えた幅は max-width を超えないので、1 行で収まる文字の幅を直しても、折り返しの箱に 1 行で入るだけ）
  const LabelWidthTolerance = 0.5;
  let drawingDiagrams = 0;
  let labelMeasureInstalled = false;

  function installLabelMeasure() {
    if (labelMeasureInstalled) return;
    labelMeasureInstalled = true;
    const measure = HTMLElement.prototype.getBoundingClientRect;
    HTMLElement.prototype.getBoundingClientRect = function () {
      const rect = measure.call(this);
      if (drawingDiagrams === 0) return rect;
      const parent = this.parentNode;
      if (!parent || parent.localName !== 'foreignObject' || parent.namespaceURI !== 'http://www.w3.org/2000/svg') return rect;
      const maxWidth = this.style.maxWidth;
      if (!/^\d+(\.\d+)?px$/.test(maxWidth)) return rect;
      const limit = parseFloat(maxWidth);
      if (Math.abs(rect.width - limit) >= LabelWidthTolerance) return rect;
      return new DOMRect(rect.x, rect.y, limit, rect.height);
    };
  }

  // 図を 1 つ描く（描いている間だけ、ラベルの幅の誤差を吸収する）
  async function renderDiagram(api, id, source) {
    installLabelMeasure();
    drawingDiagrams++;
    try {
      return await api.render(id, source);
    } finally {
      drawingDiagrams--;
    }
  }

  function diagramKey(source) {
    return (darkScheme.matches ? 'dark' : 'default') + '\n' + source;
  }

  function rememberDiagram(key, svg) {
    const list = state.shownDiagrams.get(key);
    if (list) list.push(svg); else state.shownDiagrams.set(key, [svg]);
  }

  // 前の本文で描いた同じ図があれば、その SVG を入れる（本文を出した直後に呼ぶ。入れた図は、後の描画で描かない）
  function reuseDiagrams(root) {
    if (state.reusableDiagrams.size === 0) return;
    const elements = root.querySelectorAll('pre.mermaid, div.mermaid');
    for (let i = 0; i < elements.length; i++) {
      const element = elements[i];
      const source = element.textContent;
      const key = diagramKey(source);
      const list = state.reusableDiagrams.get(key);
      if (!list || list.length === 0) continue;
      const svg = list.shift();
      element.dataset.mermaidSource = source;
      element.dataset.mermaidReused = '1';
      element.innerHTML = svg;
      element.classList.add('mermaid-diagram');
      rememberDiagram(key, svg);
    }
  }

  function loadMermaid() {
    if (state.mermaidApi) return Promise.resolve(state.mermaidApi);
    if (!mermaidLoading) {
      mermaidLoading = new Promise(function (resolve, reject) {
        const script = document.createElement('script');
        script.src = MermaidScript;
        script.onload = function () {
          // 読み込んだ直後に受け取っておく（名前付きのグローバルには、後から頼らない。本文の要素の id には user-content- が付き、name 属性は
          // サニタイズで落ちるので、この時点の mermaid が本文の要素に差し替えられることはない。04 §7.1）
          state.mermaidApi = (typeof mermaid === 'object' && mermaid) ? mermaid : null;
          if (state.mermaidApi) resolve(state.mermaidApi); else reject(new Error('Mermaid がない'));
        };
        script.onerror = function () { reject(new Error('Mermaid を読み込めない')); };
        document.head.appendChild(script);
      });
      // 読み込めなかったときは、次の図のある本文で読み直す
      mermaidLoading.catch(function () { mermaidLoading = null; });
    }
    return mermaidLoading;
  }

  // onDrawn は、図を描き終えたときに描いた数で呼ぶ（打ち切った・図がない・読み込めなかったときは呼ばない）。finished は、図の描画が終わったとき
  // （描き終えた・打ち切った・図がない・読み込めなかった）に必ず呼ぶ（PDF 出力の準備が待つ。M4-42）
  function renderDiagrams(root, onDrawn, finished) {
    const done = typeof finished === 'function' ? finished : function () { };
    // 前の本文の SVG を使った図（reuseDiagrams）は描かない
    const elements = Array.prototype.filter.call(root.querySelectorAll('pre.mermaid, div.mermaid'), function (element) {
      return element.dataset.mermaidReused !== '1';
    });
    if (elements.length === 0) {
      done();
      return;
    }
    // 描き直し（配色の変更）でも元の文字を使えるように、描く前に覚えておく
    for (let i = 0; i < elements.length; i++) elements[i].dataset.mermaidSource = elements[i].textContent;
    const generation = state.renderGeneration;
    loadMermaid().then(function (api) {
      if (generation === state.renderGeneration) return drawDiagrams(api, elements, generation);
      return -1;
    }).then(function (drawn) {
      if (drawn >= 0 && onDrawn) onDrawn(drawn);
    }).catch(function () {
      // 図は元の文字のまま出す
    }).then(done, done);
  }

  // 図の描き方（本文の図と、図の編集の図で同じもの。配色は今の配色）。見た目（look）と並べ方（layout）は渡さず、Mermaid 12 の既定（図の種類ごとの
  // neo・classic と ELK）に任せる（02 §7.5。07 §1 の 445）
  function initializeMermaid(api) {
    // 図の種類ごとに別のオブジェクトにする（Mermaid が設定に書き足しても、ほかの種類に移らないように）
    api.initialize({
      startOnLoad: false,
      securityLevel: 'strict',
      suppressErrorRendering: true,
      theme: darkScheme.matches ? 'dark' : 'default',
      fontFamily: '"Segoe UI", "Yu Gothic UI", Meiryo, sans-serif',
      flowchart: { wrappingWidth: DiagramWrappingWidth },
      state: { wrappingWidth: DiagramWrappingWidth },
      usecase: { wrappingWidth: DiagramWrappingWidth },
      agentflow: { wrappingWidth: DiagramWrappingWidth }
    });
  }

  // 描いた図の数を返す（打ち切ったときは -1）
  async function drawDiagrams(api, elements, generation) {
    let drawn = 0;
    initializeMermaid(api);
    for (let i = 0; i < elements.length; i++) {
      const element = elements[i];
      const source = element.dataset.mermaidSource;
      if (typeof source !== 'string') continue;
      const id = 'mermaid-diagram-' + (++state.diagramCount);
      try {
        // 書き間違いの図は描かない（元の文字のまま）
        if (!(await api.parse(source, { suppressErrors: true }))) continue;
        const key = diagramKey(source);
        const result = await renderDiagram(api, id, source);
        if (generation !== state.renderGeneration) return -1;
        element.innerHTML = result.svg;
        element.classList.add('mermaid-diagram');
        rememberDiagram(key, result.svg);
        drawn++;
      } catch (e) {
        // 描けない図は、そのまま出す
      } finally {
        // 描くときに Mermaid が body に作る一時の要素が残っていたら消す
        const leftover = document.getElementById('d' + id);
        if (leftover) leftover.remove();
      }
      if (generation !== state.renderGeneration) return -1;
    }
    return drawn;
  }

  // ほかのファイルへ渡すもの
  page.darkScheme = darkScheme;
  page.diagramKey = diagramKey;
  page.drawDiagrams = drawDiagrams;
  page.initializeMermaid = initializeMermaid;
  page.loadMermaid = loadMermaid;
  page.rememberDiagram = rememberDiagram;
  page.renderDiagram = renderDiagram;
  page.renderDiagrams = renderDiagrams;
  page.reuseDiagrams = reuseDiagrams;
})(window.mdxPage);
