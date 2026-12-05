// アプリのアイコン（青いフォルダに白い M↓。03 §4、07 §1 #261）と、文書のアイコン（白い紙に青い M↓。.md の関連付けに使う）を描いて ICO にする。
// make-icon.ps1 が Add-Type で読み込む（Windows PowerShell 5.1 の C# 5 で動くように書く）。画像のライブラリは使わず、Windows に入っている System.Drawing で描く。
// M↓ の形は Dustin Curtis の Markdown Mark（CC0。パブリックドメイン）。
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

public static class IconGen
{
    // ICO に入れる大きさ（px）。256 は PNG、ほかは 32bit の DIB で入れる
    static readonly int[] IconSizes = { 16, 20, 24, 32, 40, 48, 64, 256 };

    // Markdown Mark の形（viewBox 0 0 208 128）
    static readonly PointF[] MarkM = {
        P(30, 98), P(30, 30), P(50, 30), P(70, 55), P(90, 30), P(110, 30), P(110, 98), P(90, 98), P(90, 59), P(70, 84), P(50, 59), P(50, 98) };
    static readonly PointF[] MarkArrow = {
        P(155, 98), P(125, 65), P(145, 65), P(145, 30), P(165, 30), P(165, 65), P(185, 65) };

    static PointF P(float x, float y) { return new PointF(x, y); }

    static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    // M↓ を、幅 width の大きさで (x, y) に描く（208x128 の比）
    static void DrawMark(Graphics g, float x, float y, float width, Brush brush)
    {
        float k = width / 208f;
        GraphicsState state = g.Save();
        g.TranslateTransform(x, y);
        g.ScaleTransform(k, k);
        g.FillPolygon(brush, MarkM);
        g.FillPolygon(brush, MarkArrow);
        g.Restore(state);
    }

    // フォルダの後ろの板（左上につまみ）
    static GraphicsPath FolderBack(RectangleF body, float tabWidth, float tabHeight, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2;
        float top = body.Y;
        float tabTop = body.Y - tabHeight;
        path.AddArc(body.X, tabTop, d, d, 180, 90);
        path.AddLine(body.X + radius, tabTop, body.X + tabWidth - tabHeight * 0.6f, tabTop);
        path.AddLine(body.X + tabWidth - tabHeight * 0.6f, tabTop, body.X + tabWidth + tabHeight * 0.4f, top);
        path.AddArc(body.Right - d, top, d, d, 270, 90);
        path.AddArc(body.Right - d, body.Bottom - d, d, d, 0, 90);
        path.AddArc(body.X, body.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>kind（"app" か "document"）のアイコンを size px で描く（256 の座標で描いて縮める）。</summary>
    public static Bitmap Render(string kind, int size)
    {
        var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.Clear(Color.Transparent);
            g.ScaleTransform(size / 256f, size / 256f);
            if (kind == "app") DrawApp(g);
            else if (kind == "document") DrawDocument(g);
            else throw new ArgumentException("kind は app か document: " + kind);
        }
        return bitmap;
    }

    // アプリ: 青いフォルダ + 白い M↓（ユーザーが選んだ案 C）
    static void DrawApp(Graphics g)
    {
        using (GraphicsPath back = FolderBack(new RectangleF(10, 48, 236, 184), 96, 28, 16))
        using (var backBrush = new SolidBrush(Color.FromArgb(0x1E, 0x40, 0xAF)))
            g.FillPath(backBrush, back);
        using (GraphicsPath front = RoundRect(new RectangleF(10, 80, 236, 156), 18))
        using (var frontBrush = new LinearGradientBrush(new PointF(0, 80), new PointF(0, 236), Color.FromArgb(0x4C, 0x8D, 0xF6), Color.FromArgb(0x25, 0x63, 0xEB)))
            g.FillPath(frontBrush, front);
        using (var mark = new SolidBrush(Color.White))
            DrawMark(g, 30, 102, 196, mark);
    }

    // 文書: 白い紙（右上を折る）+ 青い M↓
    static void DrawDocument(Graphics g)
    {
        var outline = Color.FromArgb(0x5B, 0x63, 0x70);
        using (var page = new GraphicsPath())
        {
            page.AddLine(36, 12, 168, 12);
            page.AddLine(168, 12, 220, 64);
            page.AddLine(220, 64, 220, 244);
            page.AddLine(220, 244, 36, 244);
            page.CloseFigure();
            using (var fill = new SolidBrush(Color.White))
                g.FillPath(fill, page);
            using (var pen = new Pen(outline, 8f) { LineJoin = LineJoin.Round })
                g.DrawPath(pen, page);
        }
        using (var foldBrush = new SolidBrush(Color.FromArgb(0xD8, 0xDE, 0xE6)))
            g.FillPolygon(foldBrush, new[] { P(168, 12), P(168, 64), P(220, 64) });
        using (var fold = new GraphicsPath())
        {
            fold.AddLine(168, 12, 168, 64);
            fold.AddLine(168, 64, 220, 64);
            using (var pen = new Pen(outline, 8f) { LineJoin = LineJoin.Round })
                g.DrawPath(pen, fold);
        }
        using (var mark = new SolidBrush(Color.FromArgb(0x25, 0x63, 0xEB)))
            DrawMark(g, 44, 104, 168, mark);
    }

    /// <summary>kind のアイコンを ICO（IconSizes の大きさ）にして path に書く。</summary>
    public static void WriteIco(string path, string kind)
    {
        var images = new List<byte[]>();
        foreach (int size in IconSizes)
        {
            using (Bitmap bitmap = Render(kind, size))
                images.Add(size >= 256 ? Png(bitmap) : Dib(bitmap));
        }
        using (var stream = new FileStream(path, FileMode.Create))
        using (var writer = new BinaryWriter(stream))
        {
            writer.Write((ushort)0); writer.Write((ushort)1); writer.Write((ushort)IconSizes.Length);
            int offset = 6 + 16 * IconSizes.Length;
            for (int i = 0; i < IconSizes.Length; i++)
            {
                byte edge = (byte)(IconSizes[i] >= 256 ? 0 : IconSizes[i]);
                writer.Write(edge); writer.Write(edge);
                writer.Write((byte)0); writer.Write((byte)0);
                writer.Write((ushort)1); writer.Write((ushort)32);
                writer.Write(images[i].Length); writer.Write(offset);
                offset += images[i].Length;
            }
            foreach (byte[] image in images) writer.Write(image);
        }
    }

    /// <summary>見比べる一覧（明るい背景と暗い背景で、各大きさ）を PNG にして path に書く。</summary>
    public static void Sheet(string path)
    {
        string[] kinds = { "app", "document" };
        int[] sizes = { 256, 64, 48, 32, 24, 16 };
        int rowHeight = 280, pad = 24;
        int blockWidth = pad;
        foreach (int size in sizes) blockWidth += size + pad;
        using (var sheet = new Bitmap(blockWidth * 2, rowHeight * kinds.Length, PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(sheet))
        {
            g.Clear(Color.White);
            for (int row = 0; row < kinds.Length; row++)
            {
                for (int block = 0; block < 2; block++)
                {
                    int x = block * blockWidth;
                    using (var background = new SolidBrush(block == 1 ? Color.FromArgb(0x20, 0x20, 0x20) : Color.FromArgb(0xF3, 0xF3, 0xF3)))
                        g.FillRectangle(background, x, row * rowHeight + 4, blockWidth, rowHeight - 8);
                    int cx = x + pad;
                    foreach (int size in sizes)
                    {
                        using (Bitmap icon = Render(kinds[row], size))
                            g.DrawImageUnscaled(icon, cx, row * rowHeight + (rowHeight - size) / 2);
                        cx += size + pad;
                    }
                }
            }
            sheet.Save(path, ImageFormat.Png);
        }
    }

    static byte[] Png(Bitmap bitmap)
    {
        using (var stream = new MemoryStream())
        {
            bitmap.Save(stream, ImageFormat.Png);
            return stream.ToArray();
        }
    }

    // 32bit の DIB（BITMAPINFOHEADER + 下から上の画素 + AND のマスク）
    static byte[] Dib(Bitmap bitmap)
    {
        int w = bitmap.Width, h = bitmap.Height;
        int maskStride = ((w + 31) / 32) * 4;
        BitmapData data = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var pixels = new byte[w * h * 4];
        for (int row = 0; row < h; row++)
            System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(data.Scan0, row * data.Stride), pixels, row * w * 4, w * 4);
        bitmap.UnlockBits(data);
        using (var stream = new MemoryStream())
        using (var writer = new BinaryWriter(stream))
        {
            writer.Write(40); writer.Write(w); writer.Write(h * 2); writer.Write((ushort)1); writer.Write((ushort)32);
            writer.Write(0); writer.Write(w * h * 4 + maskStride * h); writer.Write(0); writer.Write(0); writer.Write(0); writer.Write(0);
            for (int row = h - 1; row >= 0; row--) writer.Write(pixels, row * w * 4, w * 4);
            for (int row = h - 1; row >= 0; row--)
            {
                var mask = new byte[maskStride];
                for (int x = 0; x < w; x++)
                    if (pixels[(row * w + x) * 4 + 3] == 0) mask[x / 8] |= (byte)(0x80 >> (x % 8));
                writer.Write(mask);
            }
            return stream.ToArray();
        }
    }
}
