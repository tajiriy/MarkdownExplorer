// Markdown 以外の表示（M2-30〜M2-36）: ファイル情報・テキスト・コード・画像・フォルダの中身の一覧。
(function (page) {
  'use strict';
  const state = page.state;
  const { MaxHighlightLength, content, highlighter } = page;

  // ファイル情報（02 §6.1。M2-30）。大きいアイコン・名前・種類・大きさ・更新日時・場所と、添える文、「開く」ボタン。すべて DOM で作り、文字は textContent で
  // 入れる。アイコンは PNG の data: URL の形のときだけ出す。「開く」はホストへ送り、何を開くかはホストが決める
  const IconPattern = /^data:image\/png;base64,[A-Za-z0-9+/=]+$/;
  function renderFileInfo(message) {
    const text = function (value) { return typeof value === 'string' ? value : ''; };
    const icon = text(message.icon);
    if (IconPattern.test(icon)) {
      const image = document.createElement('img');
      image.className = 'file-info-icon';
      image.alt = '';
      image.src = icon;
      content.appendChild(image);
    }
    const name = document.createElement('div');
    name.className = 'file-info-name';
    name.textContent = text(message.name);
    content.appendChild(name);
    const list = document.createElement('dl');
    const rows = [['種類', text(message.typeName)], ['大きさ', text(message.size)], ['更新日時', text(message.modified)], ['場所', text(message.location)],
      ['リンク先', text(message.linkTarget)]];
    for (let i = 0; i < rows.length; i++) {
      if (!rows[i][1]) continue;
      const term = document.createElement('dt');
      term.textContent = rows[i][0];
      const value = document.createElement('dd');
      value.textContent = rows[i][1];
      list.appendChild(term);
      list.appendChild(value);
    }
    content.appendChild(list);
    if (text(message.note)) {
      const note = document.createElement('p');
      note.className = 'file-info-note';
      note.textContent = text(message.note);
      content.appendChild(note);
    }
    if (message.canView === true) {
      // プレビューしない大きい Markdown を、ビューワで開く（M2-39。何を開くかはホストが決める）
      const view = document.createElement('button');
      view.type = 'button';
      view.className = 'file-info-viewer';
      view.textContent = 'ビューワで開く';
      view.addEventListener('click', function () { window.chrome.webview.postMessage({ type: 'viewer' }); });
      content.appendChild(view);
    }
    if (message.canDownload === true) {
      // クラウドのみのファイルを、ダウンロードして表示する（M2-37。何を出すかはホストが決める）
      const download = document.createElement('button');
      download.type = 'button';
      download.className = 'file-info-download';
      download.textContent = '表示する（ダウンロードされます）';
      download.addEventListener('click', function () { window.chrome.webview.postMessage({ type: 'download' }); });
      content.appendChild(download);
    }
    if (message.canOpen === true) {
      const button = document.createElement('button');
      button.type = 'button';
      button.className = 'file-info-open';
      button.textContent = '開く';
      button.addEventListener('click', function () { window.chrome.webview.postMessage({ type: 'open' }); });
      content.appendChild(button);
    }
  }

  // テキスト・コード（02 §6.1・§6.2。M2-32）。見出し（文字コードと行の数）・添える文と、行番号の列と本文の列。本文は折り返さず、横にスクロールしても
  // 行番号は左に残す。言語（拡張子でホストが決める）があり、highlight.js が知っていて、256KB までのときだけ色を付ける（推測はしない）。行番号は本文を
  // 選んでコピーしたときに混ざらないようにする。本文は 1 行ずつ高さをそろえた要素にする（日本語など、ほかの字体で描く文字のある行は高くなり、行番号の
  // 列とずれるため）。500 行ずつのまとまりにし、見えていないまとまりは描かない（content-visibility。1MB のログでも表示を待たせないため）。
  // 本文の HTML は、文字をエスケープしたものと、highlight.js がエスケープして色の span（class だけ）を付けたものだけから作る
  const LinesPerChunk = 500;
  function renderText(message) {
    const text = typeof message.text === 'string' ? message.text : '';
    const info = document.createElement('div');
    info.className = 'text-info';
    info.textContent = typeof message.info === 'string' ? message.info : '';
    content.appendChild(info);
    if (typeof message.note === 'string' && message.note) {
      const note = document.createElement('div');
      note.className = 'text-note';
      note.textContent = message.note;
      content.appendChild(note);
    }
    if (!text) return;
    const language = typeof message.language === 'string' ? message.language : '';
    let lines = null;
    if (language && highlighter && highlighter.getLanguage(language) && text.length <= MaxHighlightLength) {
      try {
        lines = splitHighlighted(highlighter.highlight(text, { language: language, ignoreIllegals: true }).value);
      } catch (e) {
        // 強調できないものは、そのまま出す
        lines = null;
      }
    }
    const codeTag = lines ? '<code class="hljs">' : '<code>';
    if (!lines) lines = page.escapeHtml(text).split('\n');
    // 最後の改行の後は行にしない（ホストの TextPreview.CountLines と同じ数え方）
    if (text.charAt(text.length - 1) === '\n') lines.pop();
    const body = document.createElement('div');
    body.className = 'text-body';
    // 行番号の列の幅（桁の数。まとまりごとに描くので、幅をそろえて本文の列の位置を合わせる）
    body.style.setProperty('--text-digits', String(Math.max(2, String(lines.length).length)));
    const parts = [];
    for (let start = 0; start < lines.length; start += LinesPerChunk) {
      const end = Math.min(start + LinesPerChunk, lines.length);
      let numbers = String(start + 1);
      for (let i = start + 2; i <= end; i++) numbers += '\n' + i;
      parts.push('<div class="text-chunk" style="--text-lines:' + (end - start) + '"><pre class="text-gutter" aria-hidden="true">' + numbers +
        '</pre><pre class="text-code">' + codeTag + '<span class="line">' + lines.slice(start, end).join('</span><span class="line">') + '</span></code></pre></div>');
    }
    body.innerHTML = parts.join('');
    content.appendChild(body);
  }

  // 画像（02 §6.2。M2-33）。見出し（種類と大きさ。読み込んだら幅と高さを足す。SVG は足さない〔ホストが pixelSize で決める〕）と、ペインに合わせて
  // 縮小した画像（大きくはしない）。URL は表示中のファイル自体の URL（view.）だけを受ける。SVG も <img> で読むので、中のスクリプトは動かない。
  // 読み込めなかったら、その旨を出してホストへ知らせる
  const ViewOrigin = 'https://view.mdexplorer.example/';
  function renderImage(message, started) {
    const sequence = message.sequence;
    const numbered = typeof sequence === 'number';
    const generation = state.renderGeneration;
    const baseInfo = typeof message.info === 'string' ? message.info : '';
    const info = document.createElement('div');
    info.className = 'image-info';
    info.textContent = baseInfo;
    content.appendChild(info);
    const frame = document.createElement('div');
    frame.className = 'image-frame';
    content.appendChild(frame);
    const failed = function () {
      if (generation !== state.renderGeneration) return;
      frame.textContent = '';
      const note = document.createElement('p');
      note.className = 'image-error';
      note.textContent = '画像を表示できませんでした（壊れている、読めない、場所が応答しない、など）。F5 で読み直します。';
      frame.appendChild(note);
      if (numbered) window.chrome.webview.postMessage({ type: 'imagefailed', sequence: sequence });
    };
    const url = typeof message.url === 'string' ? message.url : '';
    if (url.indexOf(ViewOrigin) !== 0) {
      failed();
      return;
    }
    const image = document.createElement('img');
    image.alt = '';
    image.addEventListener('load', function () {
      if (generation !== state.renderGeneration) return;
      if (image.naturalWidth > 0 && image.naturalHeight > 0) {
        if (message.pixelSize === true) {
          info.textContent = (baseInfo ? baseInfo + '・' : '') + image.naturalWidth.toLocaleString('en-US') + ' × ' + image.naturalHeight.toLocaleString('en-US') + ' ピクセル';
        }
      } else {
        // 大きさを決められない画像は、ペインに合わせて広げる
        image.classList.add('image-fill');
      }
      if (numbered) {
        page.afterNextPaint(function () {
          window.chrome.webview.postMessage({ type: 'painted', sequence: sequence, pageMs: performance.now() - started, bodyMs: 0, mathMs: 0 });
        });
      }
    });
    image.addEventListener('error', failed);
    image.src = url;
    frame.appendChild(image);
  }

  // フォルダの中身の一覧（02 §6.1。M2-36）。名前・見出し（数）と、項目の表（名前・更新日時・大きさ）と、出さなかった数。文字はすべて textContent で入れる
  const MaxFolderItems = 100;
  function renderFolder(message) {
    const text = function (value) { return typeof value === 'string' ? value : ''; };
    const name = document.createElement('div');
    name.className = 'folder-name';
    name.textContent = text(message.name);
    content.appendChild(name);
    const info = document.createElement('div');
    info.className = 'folder-info';
    info.textContent = text(message.info);
    content.appendChild(info);
    const items = Array.isArray(message.items) ? message.items : [];
    if (items.length > 0) {
      const table = document.createElement('table');
      table.className = 'folder-items';
      const body = document.createElement('tbody');
      for (let i = 0; i < items.length && i < MaxFolderItems; i++) {
        const item = items[i] || {};
        const row = document.createElement('tr');
        const nameCell = document.createElement('td');
        nameCell.className = 'folder-item-name';
        const mark = document.createElement('span');
        mark.className = item.folder === true ? 'folder-mark folder-mark-folder' : 'folder-mark folder-mark-file';
        mark.setAttribute('aria-hidden', 'true');
        nameCell.appendChild(mark);
        nameCell.appendChild(document.createTextNode(text(item.name)));
        nameCell.title = text(item.name);
        const modified = document.createElement('td');
        modified.className = 'folder-item-modified';
        modified.textContent = text(item.modified);
        const size = document.createElement('td');
        size.className = 'folder-item-size';
        size.textContent = text(item.size);
        row.appendChild(nameCell);
        row.appendChild(modified);
        row.appendChild(size);
        body.appendChild(row);
      }
      table.appendChild(body);
      content.appendChild(table);
    }
    if (text(message.more)) {
      const more = document.createElement('div');
      more.className = 'folder-more';
      more.textContent = text(message.more);
      content.appendChild(more);
    }
  }

  // highlight.js の結果（エスケープした文字と、色の span〔<span class="…">・</span>〕だけ）を行に分ける。行をまたぐ span（複数行のコメント・文字列）は、
  // 行の終わりで閉じ、次の行の始めで開き直す
  const HighlightToken = /<span[^>]*>|<\/span>|\n/g;
  function splitHighlighted(html) {
    const lines = [];
    const open = [];
    let current = '';
    let last = 0;
    HighlightToken.lastIndex = 0;
    let match;
    while ((match = HighlightToken.exec(html)) !== null) {
      current += html.substring(last, match.index);
      last = HighlightToken.lastIndex;
      const token = match[0];
      if (token === '\n') {
        lines.push(current + '</span>'.repeat(open.length));
        current = open.join('');
      } else if (token === '</span>') {
        open.pop();
        current += token;
      } else {
        open.push(token);
        current += token;
      }
    }
    lines.push(current + html.substring(last));
    return lines;
  }

  // ほかのファイルへ渡すもの
  page.renderFileInfo = renderFileInfo;
  page.renderFolder = renderFolder;
  page.renderImage = renderImage;
  page.renderText = renderText;
})(window.mdxPage);
