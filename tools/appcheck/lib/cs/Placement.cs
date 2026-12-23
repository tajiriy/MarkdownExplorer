using System;
using System.Runtime.InteropServices;
namespace MdxAppCheck
{
    public static class Placement
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }

        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr64(IntPtr hwnd, int index);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong32(IntPtr hwnd, int index);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] private static extern bool AdjustWindowRectExForDpi(ref RECT rect, uint style, bool menu, uint exStyle, uint dpi);
        [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

        private const uint MonitorDefaultToNearest = 2;

        private static IntPtr MonitorAt(int x, int y)
        {
            POINT pt; pt.X = x; pt.Y = y;
            return MonitorFromPoint(pt, MonitorDefaultToNearest);
        }

        // (x, y) を含むモニターの DPI（読めなければ 96）
        public static uint DpiAt(int x, int y)
        {
            uint dpiX, dpiY;
            return GetDpiForMonitor(MonitorAt(x, y), 0, out dpiX, out dpiY) == 0 ? dpiX : 96;
        }

        // クライアントの大きさ（その DPI の画素）から、ふつうの窓（WS_OVERLAPPEDWINDOW）の外形の大きさを出す
        public static int[] OuterSize(int clientWidth, int clientHeight, uint dpi)
        {
            RECT rect; rect.Left = 0; rect.Top = 0; rect.Right = clientWidth; rect.Bottom = clientHeight;
            if (!AdjustWindowRectExForDpi(ref rect, 0x00CF0000, false, 0, dpi)) return new int[] { clientWidth, clientHeight };
            return new int[] { rect.Right - rect.Left, rect.Bottom - rect.Top };
        }

        // 題のある窓（WS_CAPTION）が、作業領域（left, top, width, height）のモニターの外にあれば、その作業領域の中央へ動かす
        // （大きさは変えず、アクティブにしない。最小化・最大化している窓は動かさない）。動かしたら true
        public static bool MoveOnto(IntPtr hwnd, int left, int top, int width, int height)
        {
            // GWL_STYLE（32bit の user32 には GetWindowLongPtrW がない）
            long style = IntPtr.Size == 8 ? GetWindowLongPtr64(hwnd, -16).ToInt64() : GetWindowLong32(hwnd, -16);
            if ((style & 0x00C00000L) != 0x00C00000L) return false;
            if (IsIconic(hwnd) || IsZoomed(hwnd)) return false;
            if (MonitorFromWindow(hwnd, MonitorDefaultToNearest) == MonitorAt(left + width / 2, top + height / 2)) return false;
            RECT rect;
            if (!GetWindowRect(hwnd, out rect)) return false;
            int x = left + Math.Max(0, (width - (rect.Right - rect.Left)) / 2);
            int y = top + Math.Max(0, (height - (rect.Bottom - rect.Top)) / 2);
            // SWP_NOSIZE・SWP_NOZORDER・SWP_NOACTIVATE
            return SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010);
        }
    }
}
