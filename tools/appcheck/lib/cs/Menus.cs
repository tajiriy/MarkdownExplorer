using System;
using System.Runtime.InteropServices;
using System.Text;
namespace MdxAppCheck
{
    public class MenuEntry
    {
        public int Index; public string Text; public bool Grayed; public bool Checked; public bool Hilited; public IntPtr SubMenu;
        public int Left; public int Top; public int Right; public int Bottom;
        public override string ToString() { return Index + ":" + Text; }
    }

    public static class Menus
    {
        [DllImport("user32.dll")] private static extern int GetMenuItemCount(IntPtr menu);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetMenuStringW(IntPtr menu, uint item, StringBuilder text, int max, uint flags);
        [DllImport("user32.dll")] private static extern uint GetMenuState(IntPtr menu, uint item, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr GetSubMenu(IntPtr menu, int pos);
        [DllImport("user32.dll")] private static extern bool GetMenuItemRect(IntPtr hwnd, IntPtr menu, uint item, out RECT rect);
        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")] private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

        // Win32 のポップアップのメニュー（クラス #32768 の窓）の項目。MN_GETHMENU で HMENU を取り、ほかのプロセスからも読める関数で読む（08 §3）
        public static MenuEntry[] Items(IntPtr menuWindow)
        {
            IntPtr result;
            if (SendMessageTimeout(menuWindow, 0x01E1, IntPtr.Zero, IntPtr.Zero, 0x0002, 5000, out result) == IntPtr.Zero)
                throw new TimeoutException("MN_GETHMENU が返らなかった（アプリの UI が固まっている）");
            IntPtr menu = result;
            if (menu == IntPtr.Zero) return new MenuEntry[0];
            int count = GetMenuItemCount(menu);
            if (count < 0) count = 0;
            MenuEntry[] items = new MenuEntry[count];
            for (int i = 0; i < count; i++)
            {
                MenuEntry e = new MenuEntry();
                e.Index = i;
                StringBuilder text = new StringBuilder(512);
                GetMenuStringW(menu, (uint)i, text, text.Capacity, 0x400);
                e.Text = text.ToString();
                uint state = GetMenuState(menu, (uint)i, 0x400);
                e.Grayed = (state & 0x3) != 0;
                e.Checked = (state & 0x8) != 0;
                // 反転している（キーやマウスで今選ばれている）項目（MF_HILITE）
                e.Hilited = (state & 0x80) != 0;
                e.SubMenu = GetSubMenu(menu, i);
                RECT r;
                if (GetMenuItemRect(IntPtr.Zero, menu, (uint)i, out r)) { e.Left = r.Left; e.Top = r.Top; e.Right = r.Right; e.Bottom = r.Bottom; }
                items[i] = e;
            }
            return items;
        }
    }
}
