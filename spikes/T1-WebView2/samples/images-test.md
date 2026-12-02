# 画像の配信の確認（M0-05）

このファイルを、ローカルのパスと UNC のパス（`\\localhost\C$\…`）の両方で開いて確かめる（RESULTS.md）。

相対パス: ![rel](images/rel.png)

遅い画像（名前に slow を含むと 3 秒遅らせて返す）: ![slow](images/slow-photo.png)

SVG: ![svg](images/pic.svg)

画像以外（拒否される）: ![txt](images/notimage.txt)

別の共有の UNC（拒否される）: ![other](//localhost/mdexplorer-other-share/x.png)

ホスト付きの file:（書き換えない。読み込まれない）: ![hostfile](file://localhost/C$/Windows/web/screen/img100.jpg)

不正な文字を含むパス（500 を返す）: <img src="https://file.mdexplorer.example/C%3A%5Ca%22.png" alt="invalid">

デバイス形式のパス（拒否される）: <img src="https://file.mdexplorer.example/%5C%5C%3F%5CGLOBALROOT%5CDevice%5CMup%5Clocalhost%5CD%24%5Cx.png" alt="globalroot">
