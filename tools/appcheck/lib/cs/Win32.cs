using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace MdxAppCheck
{
    public static class Win32
    {
        public delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct GUITHREADINFO
        {
            public int cbSize; public int flags;
            public IntPtr hwndActive; public IntPtr hwndFocus; public IntPtr hwndCapture;
            public IntPtr hwndMenuOwner; public IntPtr hwndMoveSize; public IntPtr hwndCaret;
            public RECT rcCaret;
        }

        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumProc proc, IntPtr lParam);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassNameW(IntPtr hwnd, StringBuilder text, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowTextW(IntPtr hwnd, StringBuilder text, int max);
        [DllImport("user32.dll")] public static extern int GetWindowTextLengthW(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
        [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hwnd, out RECT rect);
        [DllImport("user32.dll")] public static extern bool ScreenToClient(IntPtr hwnd, ref POINT pt);
        [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hwnd, ref POINT pt);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] public static extern int GetDlgCtrlID(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern IntPtr GetDlgItem(IntPtr dialog, int id);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageW")] public static extern IntPtr SendMessageText(IntPtr hwnd, uint msg, IntPtr wParam, string lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageW")] public static extern IntPtr SendMessageBuffer(IntPtr hwnd, uint msg, IntPtr wParam, StringBuilder lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")] private static extern IntPtr SendMessageTimeoutPtr(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")] private static extern IntPtr SendMessageTimeoutText(IntPtr hwnd, uint msg, IntPtr wParam, string lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")] private static extern IntPtr SendMessageTimeoutBuffer(IntPtr hwnd, uint msg, IntPtr wParam, StringBuilder lParam, uint flags, uint timeout, out IntPtr result);

        // アプリの UI スレッドが固まっていても確認が止まらないように、時間切れ付きで送る（SMTO_ABORTIFHUNG）
        public static uint TimeoutMs = 5000;

        public static long Send(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            IntPtr result;
            if (SendMessageTimeoutPtr(hwnd, msg, wParam, lParam, 0x0002, TimeoutMs, out result) == IntPtr.Zero)
                throw new TimeoutException("SendMessage 0x" + msg.ToString("X") + " が " + TimeoutMs + " ms で返らなかった（アプリの UI が固まっている）");
            return result.ToInt64();
        }

        private static long SendText(IntPtr hwnd, uint msg, IntPtr wParam, string text)
        {
            IntPtr result;
            if (SendMessageTimeoutText(hwnd, msg, wParam, text, 0x0002, TimeoutMs, out result) == IntPtr.Zero)
                throw new TimeoutException("SendMessage 0x" + msg.ToString("X") + " が " + TimeoutMs + " ms で返らなかった（アプリの UI が固まっている）");
            return result.ToInt64();
        }

        private static long SendBuffer(IntPtr hwnd, uint msg, IntPtr wParam, StringBuilder buffer)
        {
            IntPtr result;
            if (SendMessageTimeoutBuffer(hwnd, msg, wParam, buffer, 0x0002, TimeoutMs, out result) == IntPtr.Zero)
                throw new TimeoutException("SendMessage 0x" + msg.ToString("X") + " が " + TimeoutMs + " ms で返らなかった（アプリの UI が固まっている）");
            return result.ToInt64();
        }
        [DllImport("user32.dll")] public static extern bool PostMessageW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT pt);
        [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("user32.dll")] public static extern bool GetGUIThreadInfo(uint threadId, ref GUITHREADINFO info);
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT pt);
        [DllImport("user32.dll")] public static extern IntPtr ChildWindowFromPointEx(IntPtr parent, POINT pt, uint flags);
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

        // 確かめる側の DPI の対応の段階を、アプリ（App.config の DpiAwareness）と同じにする。段階が違うと、OS が座標と画像を
        // 段階ごとに読み替えるので、拡大率の違うモニターで座標が拡大率の分だけずれ、画像も右下が切れる（08 §6）。
        // level は "System"（システム。-2）か "PerMonitorV2"（-4）。プロセスに設定できなければ（もう決まっている）、スレッドに設定する
        public static bool UseDpiAwareness(string level)
        {
            IntPtr context = new IntPtr(string.Equals(level, "PerMonitorV2", StringComparison.OrdinalIgnoreCase) ? -4 : -2);
            if (SetProcessDpiAwarenessContext(context)) return true;
            return SetThreadDpiAwarenessContext(context) != IntPtr.Zero;
        }

        public static string ClassOf(IntPtr hwnd)
        {
            StringBuilder text = new StringBuilder(256);
            GetClassNameW(hwnd, text, text.Capacity);
            return text.ToString();
        }

        public static string TitleOf(IntPtr hwnd)
        {
            StringBuilder text = new StringBuilder(GetWindowTextLengthW(hwnd) + 2);
            GetWindowTextW(hwnd, text, text.Capacity);
            return text.ToString();
        }

        public static uint ProcessOf(IntPtr hwnd)
        {
            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            return pid;
        }

        public static uint ThreadOf(IntPtr hwnd)
        {
            uint pid;
            return GetWindowThreadProcessId(hwnd, out pid);
        }

        public static IntPtr[] TopLevelWindows(uint pid)
        {
            List<IntPtr> found = new List<IntPtr>();
            EnumWindows(delegate (IntPtr hwnd, IntPtr lParam) { if (ProcessOf(hwnd) == pid) found.Add(hwnd); return true; }, IntPtr.Zero);
            return found.ToArray();
        }

        public static IntPtr[] Descendants(IntPtr parent)
        {
            List<IntPtr> found = new List<IntPtr>();
            EnumChildWindows(parent, delegate (IntPtr hwnd, IntPtr lParam) { found.Add(hwnd); return true; }, IntPtr.Zero);
            return found.ToArray();
        }

        // WM_GETTEXT・WM_SETTEXT は WM_USER より小さいので、ほかのプロセスへもポインタが渡る（WM_USER 以上の TCM_・LVM_ などは渡らず、アプリが落ちる）
        public static string GetText(IntPtr hwnd)
        {
            int length = (int)Send(hwnd, 0x000E, IntPtr.Zero, IntPtr.Zero);
            StringBuilder text = new StringBuilder(length + 2);
            SendBuffer(hwnd, 0x000D, new IntPtr(text.Capacity), text);
            return text.ToString();
        }

        public static void SetText(IntPtr hwnd, string text)
        {
            SendText(hwnd, 0x000C, IntPtr.Zero, text);
        }

        // CB_GETLBTEXT（0x148）も WM_USER より小さい
        public static string[] ComboItems(IntPtr hwnd)
        {
            int count = (int)Send(hwnd, 0x0146, IntPtr.Zero, IntPtr.Zero);
            List<string> items = new List<string>();
            for (int i = 0; i < count; i++)
            {
                int length = (int)Send(hwnd, 0x0149, new IntPtr(i), IntPtr.Zero);
                StringBuilder text = new StringBuilder(Math.Max(length, 0) + 2);
                SendBuffer(hwnd, 0x0148, new IntPtr(i), text);
                items.Add(text.ToString());
            }
            return items.ToArray();
        }

        // Debug ビルドだけが持つ文字（ApplicationEvents.vb の #If DEBUG の中の環境変数の名前）が exe にあるか
        public static bool ContainsUtf16(string path, string marker)
        {
            byte[] data = System.IO.File.ReadAllBytes(path);
            byte[] needle = Encoding.Unicode.GetBytes(marker);
            for (int i = 0; i + needle.Length <= data.Length; i++)
            {
                int j = 0;
                while (j < needle.Length && data[i + j] == needle[j]) j++;
                if (j == needle.Length) return true;
            }
            return false;
        }

        public static IntPtr DeepestChildAt(int x, int y)
        {
            POINT screen; screen.X = x; screen.Y = y;
            IntPtr hwnd = WindowFromPoint(screen);
            while (hwnd != IntPtr.Zero)
            {
                POINT client = screen;
                ScreenToClient(hwnd, ref client);
                IntPtr child = ChildWindowFromPointEx(hwnd, client, 0x0001 | 0x0004);
                if (child == IntPtr.Zero || child == hwnd) break;
                hwnd = child;
            }
            return hwnd;
        }
    }
}
