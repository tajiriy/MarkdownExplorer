using System;
using System.Runtime.InteropServices;
namespace MdxAppCheck
{
    // 本物のマウスで押す位置。SendInput の正規化した絶対座標（NX・NY）と、そこで実際にカーソルが乗る画面の座標（X・Y）
    public class InputPoint
    {
        public int NX; public int NY; public int X; public int Y;
        public override string ToString() { return "(" + X + ", " + Y + ")"; }
    }

    public static class RealInput
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Explicit)]
        private struct INPUTDATA { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT { public uint type; public INPUTDATA data; }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }

        [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, INPUT[] inputs, int size);
        [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT pt);

        public const uint LeftDown = 0x0002, LeftUp = 0x0004, RightDown = 0x0008, RightUp = 0x0010;
        private const uint MouseMove = 0x0001, MouseVirtualDesk = 0x4000, MouseAbsolute = 0x8000;
        private const uint KeyExtended = 0x0001, KeyUp = 0x0002;

        // 乗った位置と求めた位置の差として許す画素（この PC では、PerMonitorV2 でどの画素にもちょうど置けた。置けない構成への備え）
        public static int Tolerance = 2;

        private static INPUT MouseAt(int nx, int ny, uint buttons)
        {
            INPUT input = new INPUT();
            input.type = 0;
            input.data.mi.dx = nx;
            input.data.mi.dy = ny;
            input.data.mi.dwFlags = MouseMove | MouseVirtualDesk | MouseAbsolute | buttons;
            return input;
        }

        private static INPUT KeyInput(ushort vk, uint flags)
        {
            INPUT input = new INPUT();
            input.type = 1;
            input.data.ki.wVk = vk;
            input.data.ki.dwFlags = flags;
            return input;
        }

        // 受け付けた数を返す（ふつうは全部か 0。0 は画面のロック中か、権限の高い窓が前にあるとき）
        private static uint SendCount(INPUT[] inputs)
        {
            return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        private static InvalidOperationException Refused(uint sent, int count)
        {
            return new InvalidOperationException("SendInput が入力を " + sent + "/" + count + " しか受け付けなかった（エラー " +
                                                 Marshal.GetLastWin32Error() + "。画面のロック中か、権限の高い窓が前にある）");
        }

        private static void Send(INPUT[] inputs)
        {
            uint sent = SendCount(inputs);
            if (sent != inputs.Length) throw Refused(sent, inputs.Length);
        }

        private static POINT Probe(int nx, int ny)
        {
            Send(new INPUT[] { MouseAt(nx, ny, 0) });
            POINT pt;
            GetCursorPos(out pt);
            return pt;
        }

        private static int Clamp(long n) { return (int)Math.Max(0, Math.Min(65535, n)); }

        // 画面の (x, y) に乗る正規化した絶対座標を探す（カーソルを動かして、乗った位置を測る）。線形に換算すると丸めで 1 px ずれることがある
        // （2026-12-18 に測った）ので、遠ければ寄せてから、近くを二分探索する。乗る位置を 2 度測って違えば（利用者がマウスを動かしている）、
        // または Tolerance を超えてずれれば、例外
        public static InputPoint Locate(int x, int y)
        {
            int left = GetSystemMetrics(76), top = GetSystemMetrics(77), width = GetSystemMetrics(78), height = GetSystemMetrics(79);
            if (width <= 0 || height <= 0) throw new InvalidOperationException("仮想画面の大きさを読めない");
            int nx = Clamp(((long)(x - left) * 65536 + width / 2) / width);
            int ny = Clamp(((long)(y - top) * 65536 + height / 2) / height);
            POINT pt = Probe(nx, ny);
            for (int i = 0; i < 4 && (Math.Abs(pt.X - x) > 8 || Math.Abs(pt.Y - y) > 8); i++)
            {
                nx = Clamp(nx + (long)Math.Round((x - pt.X) * 65536.0 / width));
                ny = Clamp(ny + (long)Math.Round((y - pt.Y) * 65536.0 / height));
                pt = Probe(nx, ny);
            }
            // 乗る位置が x（y）以上になる、最小の nx（ny）。寄せた後の差（8 px まで）を含むよう、幅は画素で決める（正規化した値の 1 は、
            // 仮想画面の幅・高さによって 0.03〜0.1 px ほど）
            int marginX = (int)Math.Ceiling(12.0 * 65536 / width) + 8, marginY = (int)Math.Ceiling(12.0 * 65536 / height) + 8;
            int loX = Clamp((long)nx - marginX), hiX = Clamp((long)nx + marginX), loY = Clamp((long)ny - marginY), hiY = Clamp((long)ny + marginY);
            while (loX < hiX || loY < hiY)
            {
                int mx = loX + (hiX - loX) / 2, my = loY + (hiY - loY) / 2;
                pt = Probe(mx, my);
                if (loX < hiX) { if (pt.X >= x) hiX = mx; else loX = mx + 1; }
                if (loY < hiY) { if (pt.Y >= y) hiY = my; else loY = my + 1; }
            }
            POINT first = Probe(loX, loY);
            POINT second = Probe(loX, loY);
            if (first.X != second.X || first.Y != second.Y)
                throw new InvalidOperationException("カーソルを (" + x + ", " + y + ") に置く間にマウスが動いた（利用者が使っている）");
            if (Math.Abs(first.X - x) > Tolerance || Math.Abs(first.Y - y) > Tolerance)
                throw new InvalidOperationException("カーソルを (" + x + ", " + y + ") に置けなかった（乗ったのは (" + first.X + ", " + first.Y +
                                                    ")。利用者がマウスを動かしたか、モニターの境）");
            InputPoint at = new InputPoint();
            at.NX = loX; at.NY = loY; at.X = first.X; at.Y = first.Y;
            return at;
        }

        // 押して離す（位置を含めた 1 回の SendInput。利用者のマウスの動きが間に入らない）
        public static void Click(InputPoint at, uint down, uint up)
        {
            uint sent = SendCount(new INPUT[] { MouseAt(at.NX, at.NY, down), MouseAt(at.NX, at.NY, up) });
            if (sent == 2) return;
            // エラー番号は、後始末の SendInput より前に読む
            InvalidOperationException refused = Refused(sent, 2);
            // 押すだけが入ったら、押したまま残さない
            if (sent == 1) SendCount(new INPUT[] { MouseAt(at.NX, at.NY, up) });
            throw refused;
        }

        // 位置を含めて、ボタンを押すか離す（ドラッグの始めと終わり）
        public static void Button(InputPoint at, uint buttons)
        {
            Send(new INPUT[] { MouseAt(at.NX, at.NY, buttons) });
        }

        // 位置を含めずにボタンを離す（後始末）
        public static void Release(uint buttons)
        {
            INPUT input = new INPUT();
            input.type = 0;
            input.data.mi.dwFlags = buttons;
            Send(new INPUT[] { input });
        }

        // 1 つのキーの組み合わせ（修飾キーを押す → キーを押して離す → 修飾キーを逆の順に離す）を 1 回の SendInput で送る
        public static void KeyCombo(ushort[] modifiers, ushort key, bool extended)
        {
            INPUT[] inputs = new INPUT[modifiers.Length * 2 + 2];
            int n = 0;
            foreach (ushort modifier in modifiers) inputs[n++] = KeyInput(modifier, 0);
            uint flags = extended ? KeyExtended : 0;
            inputs[n++] = KeyInput(key, flags);
            inputs[n++] = KeyInput(key, flags | KeyUp);
            for (int i = modifiers.Length - 1; i >= 0; i--) inputs[n++] = KeyInput(modifiers[i], KeyUp);
            uint sent = SendCount(inputs);
            if (sent == inputs.Length) return;
            // エラー番号は、後始末の SendInput より前に読む
            InvalidOperationException refused = Refused(sent, inputs.Length);
            if (sent > 0)
            {
                // 途中まで入ったら、押したまま残さない（キーと修飾キーを離す）
                INPUT[] ups = new INPUT[modifiers.Length + 1];
                int m = 0;
                ups[m++] = KeyInput(key, flags | KeyUp);
                for (int i = modifiers.Length - 1; i >= 0; i--) ups[m++] = KeyInput(modifiers[i], KeyUp);
                SendCount(ups);
            }
            throw refused;
        }
    }
}
