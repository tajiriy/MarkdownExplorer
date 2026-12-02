# T1 のサンプル

Markdig で変換して WebView2 で表示する。日本語の段落と **強調**、*斜体*、~~取り消し線~~、`インラインコード`。

## 表（GFM）

| 項目 | 目標 | 備考 |
|---|---:|:---:|
| 名前検索 | 100ms | 100 万件 |
| プレビュー | 300ms | 100KB |
| 起動 | 2 秒 | スナップショット |

## タスクリスト（GFM）

- [x] WebView2 で表示する
- [x] Markdig で変換する
- [x] highlight.js・Mermaid・KaTeX を同梱する

## 自動リンクと脚注

自動リンク: https://example.com/ （クリックしても外へは出さない予定。04 §7.1）

脚注の例です[^1]。

[^1]: これが脚注。

## コードブロック

```vb
Dim names As New List(Of String)()
names.Add("MarkdownExplorer")
```

> 引用のブロック。

## 数式（KaTeX）

インラインの数式 $E = mc^2$ と、ブロックの数式:

$$
\int_0^1 x^2 \, dx = \frac{1}{3}
$$

## 図（Mermaid）

```mermaid
flowchart LR
  A[入力] --> B[検索] --> C[一覧]
```
