#Requires -Version 5.1
<#
.SYNOPSIS
    MarkdownExplorer のアプリでの確認（画面を変えたときの動作確認）に使う関数。

.DESCRIPTION
    手順と注意は docs/08-app-checks.md にある。ここには、これまでの確認で効いたやり方を関数にしたものを置く。
    - 利用者の保存データ（%LOCALAPPDATA%\MarkdownExplorer）を書き換えない: Debug ビルドを、一時フォルダの保存先で起動し、
      その保存先の印をアプリが取ったかを確かめ、終わったら本物の保存先が変わっていないかを比べる。
    - 利用者の MarkdownExplorer（Release）が起動していても確かめられる: Debug は単一インスタンスの見分けが違う（M4-197）。
      同じ見分けのもの（ほかの確認の Debug など）が起動していれば止める。
    - アプリの外（ほかのアプリの窓、一時フォルダの外のファイル）に触れない: クリックの位置・キーを送る先・ファイルのダイアログのパスを確かめてから送る。
    - 後始末を必ずする: Invoke-AppCheck で囲むと、失敗してもアプリを閉じる（押したままのボタン・キーも離す）。

    Windows PowerShell 5.1 と PowerShell 7 のどちらでも動く。

.EXAMPLE
    Import-Module .\tools\appcheck\AppCheck.psm1 -Force
    $ws = New-AppCheckWorkspace -WithSampleFiles
    Invoke-AppCheck -Workspace $ws -Arguments @($ws.FilesDir) -Body {
        param($s)
        Save-WindowImage -Handle $s.MainWindow -Path (Join-Path $s.ShotsDir 'explorer.png')
    }
#>

Set-StrictMode -Version 2.0

$script:RepoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$script:DefaultExe = Join-Path $script:RepoRoot 'MarkdownExplorer\bin\Debug\MarkdownExplorer.exe'
$script:RealDataDir = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'MarkdownExplorer'
$script:WorkspaceMarker = '.appcheck-workspace'
$script:AppPids = New-Object 'System.Collections.Generic.HashSet[uint32]'

#region ネイティブの呼び出し

# クリップボードの番号（退避した後に変わったか）と、最後に書いたプロセス（08 §1）。古い Win32 の型を読み込んだままのセッションでも使えるよう、別の型にする
if (-not ('MdxAppCheck.ClipboardNative' -as [type])) {
    Add-Type -Language CSharp -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
namespace MdxAppCheck
{
    public static class ClipboardNative
    {
        [DllImport("user32.dll")]
        public static extern uint GetClipboardSequenceNumber();

        [DllImport("user32.dll")]
        private static extern IntPtr GetClipboardOwner();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        // クリップボードに最後に書いたプロセスの ID。持ち主の窓がなければ 0
        public static uint OwnerProcessId()
        {
            IntPtr owner = GetClipboardOwner();
            if (owner == IntPtr.Zero) return 0;
            uint processId;
            GetWindowThreadProcessId(owner, out processId);
            return processId;
        }
    }
}
'@
}

# ポップアップのメニューの項目・窓の DPI と大きさ（Check-Explorer.ps1 から移した。M4-218）
if (-not ('MdxAppCheck.Menus' -as [type])) {
    Add-Type -Language CSharp -TypeDefinition @'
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
'@
}

if (-not ('MdxAppCheck.Win32' -as [type])) {
    Add-Type -Language CSharp -TypeDefinition @'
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

        // アプリは PerMonitorV2。確かめる側が DPI に対応していないと、座標が拡大率の分だけずれ、画像も右下が切れる
        public static bool UsePerMonitorDpi()
        {
            IntPtr perMonitorV2 = new IntPtr(-4);
            if (SetProcessDpiAwarenessContext(perMonitorV2)) return true;
            return SetThreadDpiAwarenessContext(perMonitorV2) != IntPtr.Zero;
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
'@
}

# 確かめの窓を置くモニター（08 §1。M4-252）。古い型を読み込んだままのセッションでも使えるよう、別の型にする
if (-not ('MdxAppCheck.Placement' -as [type])) {
    Add-Type -Language CSharp -TypeDefinition @'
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
'@
}

# 本物のマウス・キー（08 §1。M4-253）。押す・離すは、位置を含めた 1 回の SendInput で送る（利用者の入力が間に入らない）。別の型にする
if (-not ('MdxAppCheck.RealInput' -as [type])) {
    Add-Type -Language CSharp -TypeDefinition @'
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
'@
}

[void][MdxAppCheck.Win32]::UsePerMonitorDpi()

function Initialize-Msaa {
    if ('MdxAppCheck.Acc' -as [type]) { return }
    # PowerShell 7 では Accessibility の参照で CS1701 の警告が出て失敗するので -IgnoreWarnings を付ける。List<> は 7 の既定の参照にないので配列で書く
    Add-Type -Language CSharp -ReferencedAssemblies 'Accessibility' -IgnoreWarnings -WarningAction SilentlyContinue -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using Accessibility;

namespace MdxAppCheck
{
    public class AccItem
    {
        public int Index; public string Name; public string Value; public int Role; public int State;
        public int Left; public int Top; public int Width; public int Height;
        public bool Unavailable { get { return (State & 0x1) != 0; } }
        public bool Selected { get { return (State & 0x2) != 0; } }
        public bool Focused { get { return (State & 0x4) != 0; } }
        public bool Pressed { get { return (State & 0x8) != 0; } }
        public bool Checked { get { return (State & 0x10) != 0; } }
        public bool Expanded { get { return (State & 0x200) != 0; } }
        public bool Collapsed { get { return (State & 0x400) != 0; } }
        public bool Invisible { get { return (State & 0x8000) != 0; } }
        public int CenterX { get { return Left + Width / 2; } }
        public int CenterY { get { return Top + Height / 2; } }
        public override string ToString() { return Index + ":" + Name; }
    }

    // MSAA（IAccessible）。WinForms の ToolStrip・StatusStrip・独自のタブの帯・一覧（仮想モードでも、OS の一覧の代理が名前と選択を返す）の子を読む。
    // 一覧の LVM_GETITEMTEXT のようにポインタを渡すメッセージを送らない（アプリが落ちる。08 §3）
    public static class Acc
    {
        [DllImport("oleacc.dll")]
        private static extern int AccessibleObjectFromWindow(IntPtr hwnd, uint id, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IAccessible acc);
        [DllImport("oleacc.dll")]
        private static extern int AccessibleChildren(IAccessible container, int start, int count, [Out] object[] children, out int obtained);

        public static IAccessible FromWindow(IntPtr hwnd)
        {
            Guid iid = new Guid("618736E0-3C3D-11CF-810C-00AA00389B71");
            IAccessible acc;
            int hr = AccessibleObjectFromWindow(hwnd, 0xFFFFFFFC, ref iid, out acc);
            if (hr != 0) throw new COMException("AccessibleObjectFromWindow", hr);
            return acc;
        }

        private static AccItem Read(IAccessible acc, object child, int index)
        {
            AccItem item = new AccItem();
            item.Index = index;
            try { object v = acc.get_accName(child); item.Name = v == null ? null : v.ToString(); } catch (Exception) { }
            try { object v = acc.get_accValue(child); item.Value = v == null ? null : v.ToString(); } catch (Exception) { }
            try { item.Role = Convert.ToInt32(acc.get_accRole(child)); } catch (Exception) { }
            try { item.State = Convert.ToInt32(acc.get_accState(child)); } catch (Exception) { }
            try { int l, t, w, h; acc.accLocation(out l, out t, out w, out h, child); item.Left = l; item.Top = t; item.Width = w; item.Height = h; } catch (Exception) { }
            return item;
        }

        private static object[] Kids(IAccessible acc, int max)
        {
            int count = acc.accChildCount;
            if (max >= 0 && count > max) count = max;
            object[] kids = new object[count];
            int got = 0;
            if (count > 0)
            {
                int hr = AccessibleChildren(acc, 0, count, kids, out got);
                if (hr < 0) throw new COMException("AccessibleChildren", hr);
            }
            object[] result = new object[got];
            Array.Copy(kids, result, got);
            return result;
        }

        public static AccItem Self(IntPtr hwnd) { return Read(FromWindow(hwnd), 0, -1); }

        public static AccItem[] Children(IntPtr hwnd, int max)
        {
            IAccessible acc = FromWindow(hwnd);
            object[] kids = Kids(acc, max);
            AccItem[] items = new AccItem[kids.Length];
            for (int i = 0; i < kids.Length; i++)
            {
                IAccessible child = kids[i] as IAccessible;
                items[i] = child != null ? Read(child, 0, i) : Read(acc, kids[i], i);
            }
            return items;
        }

        // 子の既定の動作（ToolStrip の項目は PerformClick・ドロップダウンは開く、タブは選ぶ）。モーダルのダイアログを開く項目には使わない（閉じるまで返らない）
        public static void DoDefault(IntPtr hwnd, int index)
        {
            IAccessible acc = FromWindow(hwnd);
            object[] kids = Kids(acc, index + 1);
            if (index >= kids.Length) throw new ArgumentOutOfRangeException("index");
            IAccessible child = kids[index] as IAccessible;
            if (child != null) child.accDoDefaultAction(0); else acc.accDoDefaultAction(kids[index]);
        }
    }
}
'@
}

function Initialize-Uia {
    if ('System.Windows.Automation.AutomationElement' -as [type]) { return }
    Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
}

function ConvertTo-Handle([object]$Value) {
    if ($Value -is [IntPtr]) { return $Value }
    if ($null -ne $Value -and $Value.PSObject.Properties['Handle']) { return [IntPtr]$Value.Handle }
    return [IntPtr][long]$Value
}

#endregion

#region モニター

# 確かめの窓を置くモニター（08 §1。M4-252）。2026-12-18 にユーザーが決めた: 主のモニター（ディスプレイ 2）では利用者が Kindle・動画を
# 見ているので、確かめの窓はディスプレイ 1 に出す。設定の画面の番号と DeviceName（\\.\DISPLAY1）は、この PC では一致する（並びと解像度で
# 確かめた）。ほかの PC・並びでは、環境変数 MDX_APPCHECK_SCREEN か New-AppCheckWorkspace の -Screen で替える（Get-CheckScreen）
$script:DefaultScreen = if ($env:MDX_APPCHECK_SCREEN) { $env:MDX_APPCHECK_SCREEN } else { 'DISPLAY1' }

# 窓の位置を settings.json に書くフォーム（既定の大きさは .Designer.vb の ClientSize から読む）。ビューワは少しずらす（96 DPI での量）
$script:PlacedForms = @(
    [pscustomobject]@{ Section = 'Explorer'; Designer = 'MarkdownExplorer\UI\Explorer\ExplorerForm.Designer.vb'; Offset = 0 }
    [pscustomobject]@{ Section = 'Viewer'; Designer = 'MarkdownExplorer\UI\Viewer\ViewerForm.Designer.vb'; Offset = 32 }
)

function Get-CheckScreen {
    <#
    .SYNOPSIS
        確かめの窓を置くモニター（DeviceName・Primary・Bounds・WorkingArea・Dpi。座標は実際の画素）。見つからなければ $null（OS に任せる）。
    .PARAMETER Name
        DeviceName（'DISPLAY1'・'\\.\DISPLAY1'）か 'Primary'。'None' か空なら $null。既定は環境変数 MDX_APPCHECK_SCREEN、なければ 'DISPLAY1'。
        設定の画面（システム > ディスプレイ）の番号と DeviceName の番号は、PC によっては違う。並びと解像度（Bounds）で確かめてから使う。
    #>
    param([string]$Name = $script:DefaultScreen)
    if (-not $Name -or $Name -eq 'None') { return $null }
    Add-Type -AssemblyName System.Windows.Forms
    $screens = @([System.Windows.Forms.Screen]::AllScreens)
    $device = if ($Name.StartsWith('\\.\')) { $Name } else { '\\.\' + $Name }
    $found = @(if ($Name -eq 'Primary') { $screens | Where-Object { $_.Primary } } else { $screens | Where-Object { $_.DeviceName -eq $device } })
    if ($found.Count -eq 0) {
        Write-Warning ("確かめの窓を置くモニター '$Name' がない（" + (($screens | ForEach-Object { '{0} {1}' -f $_.DeviceName, $_.Bounds }) -join '、') +
                       '）。窓の位置は OS に任せる')
        return $null
    }
    $screen = $found[0]
    $area = $screen.WorkingArea
    return [pscustomobject]@{
        DeviceName  = $screen.DeviceName
        Primary     = $screen.Primary
        Bounds      = $screen.Bounds
        WorkingArea = $area
        Dpi         = [int][MdxAppCheck.Placement]::DpiAt($area.X + [int]($area.Width / 2), $area.Y + [int]($area.Height / 2))
    }
}

function Get-DesignerClientSize([string]$RelativePath) {
    # フォームの既定の大きさ（96 DPI のクライアントの大きさ）。デザイナが書く ClientSize の行から読む。読めなければ $null
    $path = Join-Path $script:RepoRoot $RelativePath
    if (-not (Test-Path -LiteralPath $path)) { return $null }
    $match = [regex]::Match([IO.File]::ReadAllText($path), 'Me\.ClientSize = New System\.Drawing\.Size\((\d+), (\d+)\)')
    if (-not $match.Success) { return $null }
    return @([int]$match.Groups[1].Value, [int]$match.Groups[2].Value)
}

function New-CheckWindowPlacement {
    # settings.json の Window（WindowPlacement。画面の実際の画素）。大きさは、OS に任せたときと同じ（既定のクライアントの大きさをモニターの
    # DPI に合わせ、枠を足す）。作業領域の左上から Offset（96 DPI での量）ずらし、はみ出す分は縮める（ほかのモニターにかからないように）
    param([Parameter(Mandatory)]$Screen, [Parameter(Mandatory)][int[]]$ClientSize, [int]$Offset = 0)
    $scale = $Screen.Dpi / 96.0
    $outer = [MdxAppCheck.Placement]::OuterSize([int][Math]::Round($ClientSize[0] * $scale), [int][Math]::Round($ClientSize[1] * $scale), [uint32]$Screen.Dpi)
    $area = $Screen.WorkingArea
    $shift = [int][Math]::Round($Offset * $scale)
    return @{
        Left      = $area.X + $shift
        Top       = $area.Y + $shift
        Width     = [Math]::Min($outer[0], $area.Width - $shift)
        Height    = [Math]::Min($outer[1], $area.Height - $shift)
        Maximized = $false
    }
}

function Move-NewWindowOntoScreen {
    # 初めて見た題のある窓が、決めたモニターの外にあれば、その作業領域の中央へ移す（設定の窓など、持ち主がなく、マウスのあるモニターに
    # 出る窓。M4-252）。一度見た窓は動かさない（確かめが自分で動かした窓を戻さない）
    param([Parameter(Mandatory)]$Session, [IntPtr]$Handle)
    if (-not $Session.PSObject.Properties['SeenWindows'] -or $null -eq $Session.Screen) { return }
    if (-not $Session.SeenWindows.Add($Handle.ToInt64())) { return }
    $area = $Session.Screen.WorkingArea
    if ([MdxAppCheck.Placement]::MoveOnto($Handle, $area.X, $area.Y, $area.Width, $area.Height)) {
        Write-Host ('窓「{0}」を確かめのモニター（{1}）へ移した' -f [MdxAppCheck.Win32]::TitleOf($Handle), $Session.Screen.DeviceName)
    }
}

#endregion

#region 準備・起動・後始末

function New-AppCheckWorkspace {
    <#
    .SYNOPSIS
        確認用の一時フォルダ（保存先 data・確かめるファイル files・画像 shots）を作り、初回セットアップを済ませた設定を置く。
        設定には、エクスプローラ・ビューワの窓の位置（確かめのモニターの作業領域の左上）も書く（アプリは最初からそこに開く。M4-252）。
    .PARAMETER Settings
        settings.json に足す値（最上位の項目ごと。例: @{ ExternalApps = @{ EditorPath = '...' } }）。
    .PARAMETER WithSampleFiles
        files に、Markdown の見本（README.md・docs\guide.md）と空のフォルダを作る。Markdown 以外のファイルは作らない。
    .PARAMETER Screen
        確かめの窓を置くモニター（Get-CheckScreen の Name）。既定は環境変数 MDX_APPCHECK_SCREEN、なければ 'DISPLAY1'。'None' で OS に任せる。
    #>
    [CmdletBinding()]
    param(
        [string]$Path,
        [hashtable]$Settings,
        [switch]$WithSampleFiles,
        [string]$Screen = $script:DefaultScreen
    )
    if (-not $Path) {
        $Path = Join-Path ([IO.Path]::GetTempPath()) ('mdx-check-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
    }
    $root = [IO.Path]::GetFullPath($Path).TrimEnd('\')
    # 後で丸ごと消すフォルダなので、名前を決め、まだないか空のフォルダだけを使い、印を置く（Test-WorkspaceRemovable）
    if (-not (Split-Path $root -Leaf).StartsWith('mdx-check-', [StringComparison]::OrdinalIgnoreCase)) {
        throw "確認用のフォルダの名前は mdx-check- で始める: $root"
    }
    if (($root + '\').StartsWith($script:RealDataDir.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "確認用のフォルダを本物の保存先の中に作らない: $root"
    }
    if ((Test-Path -LiteralPath $root) -and @(Get-ChildItem -LiteralPath $root -Force).Count -gt 0) {
        throw "確認用のフォルダは、まだないか空のフォルダにする: $root"
    }
    $ws = [pscustomobject]@{
        WorkDir      = $root
        DataDir      = Join-Path $root 'data'
        FilesDir     = Join-Path $root 'files'
        ShotsDir     = Join-Path $root 'shots'
        SettingsPath = Join-Path $root 'data\settings.json'
        Settings     = @{ Version = 1; Indexing = @{ SetupCompleted = $true } }
        Screen       = Get-CheckScreen -Name $Screen
    }
    foreach ($dir in @($ws.WorkDir, $ws.DataDir, $ws.FilesDir, $ws.ShotsDir)) {
        [void][IO.Directory]::CreateDirectory($dir)
    }
    [IO.File]::WriteAllText((Join-Path $root $script:WorkspaceMarker), 'AppCheck.psm1 が作った確認用のフォルダ（Stop-AppCheck -RemoveWorkDir で消してよい）')
    if ($null -ne $ws.Screen) {
        # アプリは、設定の窓の位置がどれかの画面に見えていれば、そこに開く（WindowPlacement.IsUsable）。読めないフォームは OS に任せ、
        # 出た後で Move-NewWindowOntoScreen が移す
        foreach ($form in $script:PlacedForms) {
            $size = Get-DesignerClientSize $form.Designer
            if ($null -eq $size) {
                Write-Warning "$($form.Designer) の ClientSize を読めないので、$($form.Section) の窓の位置は書かない"
                continue
            }
            $ws.Settings[$form.Section] = @{ Window = New-CheckWindowPlacement -Screen $ws.Screen -ClientSize $size -Offset $form.Offset }
        }
    }
    if ($Settings) {
        foreach ($key in $Settings.Keys) { Merge-SettingValue -Target $ws.Settings -Name $key -Value $Settings[$key] }
    }
    Save-WorkspaceSettings -Workspace $ws
    if ($WithSampleFiles) {
        $utf8 = New-Object Text.UTF8Encoding($false)
        [void][IO.Directory]::CreateDirectory((Join-Path $ws.FilesDir 'docs'))
        [void][IO.Directory]::CreateDirectory((Join-Path $ws.FilesDir 'empty'))
        $readme = @'
# 確認用の見本

段落の 1 行目。
段落の 2 行目。

- 項目 1
- 項目 2

| 列 A | 列 B |
|---|--:|
| a | 1 |
| b | 2 |

```vb
Dim n As Integer = 1
```
'@
        $readme = ($readme -replace "`r?`n", "`r`n") + "`r`n"
        [IO.File]::WriteAllText((Join-Path $ws.FilesDir 'README.md'), $readme, $utf8)
        [IO.File]::WriteAllText((Join-Path $ws.FilesDir 'docs\guide.md'), "# ガイド`r`n`r`n本文。`r`n", $utf8)
    }
    return $ws
}

function Merge-SettingValue([hashtable]$Target, [string]$Name, $Value) {
    # 最上位の項目どうしがハッシュテーブルなら、中の項目を足す（Indexing を渡しても SetupCompleted が消えないように）
    if ($Target.ContainsKey($Name) -and $Target[$Name] -is [hashtable] -and $Value -is [hashtable]) {
        foreach ($key in $Value.Keys) { $Target[$Name][$key] = $Value[$key] }
    } else {
        $Target[$Name] = $Value
    }
}

function Save-WorkspaceSettings {
    param([Parameter(Mandatory)]$Workspace)
    $json = $Workspace.Settings | ConvertTo-Json -Depth 10
    [IO.File]::WriteAllText($Workspace.SettingsPath, $json, (New-Object Text.UTF8Encoding($false)))
}

function Set-WorkspaceSetting {
    <#
    .SYNOPSIS
        起動する前に、settings.json の最上位の項目を 1 つ書き換える（例: -Name ExternalApps -Value @{ EditorPath = $editor.Exe }）。
    #>
    param([Parameter(Mandatory)]$Workspace, [Parameter(Mandatory)][string]$Name, [Parameter(Mandatory)]$Value)
    Merge-SettingValue -Target $Workspace.Settings -Name $Name -Value $Value
    Save-WorkspaceSettings -Workspace $Workspace
}

function Test-InsideWorkspace([string]$Path, [string]$WorkDir) {
    $full = [IO.Path]::GetFullPath($Path)
    return $full.StartsWith($WorkDir.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)
}

function Assert-AppHandle([IntPtr]$Handle) {
    # Start-AppCheck で起動したアプリの窓にだけ送る（ほかのアプリに送らない）
    if ($Handle -eq [IntPtr]::Zero -or -not $script:AppPids.Contains([MdxAppCheck.Win32]::ProcessOf($Handle))) {
        throw "窓 $Handle は、Start-AppCheck で起動したアプリのものではない（Get-AppWindow・Find-ChildWindow で得たハンドルを渡す）"
    }
}

function Test-WorkspaceRemovable([string]$Path) {
    # 消してよいのは、一時フォルダの直下より深く、名前が mdx-check- で始まり、New-AppCheckWorkspace の印があるフォルダだけ
    $full = [IO.Path]::GetFullPath($Path).TrimEnd('\')
    $temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if (-not ($full + '\').StartsWith($temp, [StringComparison]::OrdinalIgnoreCase)) { return $false }
    if ($full.Length -le $temp.Length) { return $false }
    if (-not (Split-Path $full -Leaf).StartsWith('mdx-check-', [StringComparison]::OrdinalIgnoreCase)) { return $false }
    return (Test-Path -LiteralPath (Join-Path $full $script:WorkspaceMarker) -PathType Leaf)
}

function Get-WorkspaceAppProcess {
    <#
    .SYNOPSIS
        確認用のフォルダの中の exe から動いている MarkdownExplorer（と更新用の exe）のプロセス。-CopyBuild で写した exe が、自動更新で再起動したとき
        （更新用の exe が新しい版を起動する）、この道具が起動したのとは別のプロセスになる。パスが確認用のフォルダの中のものだけを返す。
    #>
    param([Parameter(Mandatory)][string]$WorkDir, [uint32[]]$ExceptPid = @())
    $prefix = [IO.Path]::GetFullPath($WorkDir).TrimEnd('\') + '\'
    $found = foreach ($process in @(Get-Process -Name 'MarkdownExplorer', 'MarkdownExplorer.Updater' -ErrorAction SilentlyContinue)) {
        if ($ExceptPid -contains [uint32]$process.Id) { continue }
        $path = $null
        try { $path = $process.Path } catch { $path = $null }
        if ($path -and ([IO.Path]::GetFullPath($path)).StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { $process }
    }
    return @($found)
}

function Stop-WorkspaceApp {
    <#
    .SYNOPSIS
        確認用のフォルダの中の exe から動いているアプリ（更新で再起動したもの）を閉じる。窓に WM_CLOSE を送り、終わらなければそのプロセスだけを止める。
        更新用の exe が新しい版を起動するまでに少し間があるので、見つからない状態が続くまで見張る。止めた数を返す。
    #>
    param([Parameter(Mandatory)][string]$WorkDir, [uint32[]]$ExceptPid = @(), [int]$TimeoutSec = 15)
    $stopped = 0
    $quiet = 0
    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSec * 3)
    while ($quiet -lt 3 -and [DateTime]::UtcNow -lt $deadline) {
        $found = @(Get-WorkspaceAppProcess -WorkDir $WorkDir -ExceptPid $ExceptPid)
        if ($found.Count -eq 0) { $quiet++; Start-Sleep -Milliseconds 500; continue }
        $quiet = 0
        foreach ($process in $found) {
            [void]$script:AppPids.Add([uint32]$process.Id)
            if (-not $process.HasExited) {
                foreach ($hwnd in [MdxAppCheck.Win32]::TopLevelWindows([uint32]$process.Id)) {
                    if ([MdxAppCheck.Win32]::IsWindowVisible($hwnd)) { [void][MdxAppCheck.Win32]::PostMessageW($hwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) }
                }
                if (-not $process.WaitForExit($TimeoutSec * 1000)) {
                    Write-Warning "更新で再起動したアプリ（PID $($process.Id)）が $TimeoutSec 秒で終わらなかったので止めた"
                    try { $process.Kill(); [void]$process.WaitForExit(5000) } catch { }
                }
            }
            [void]$script:AppPids.Remove([uint32]$process.Id)
            $stopped++
        }
    }
    return $stopped
}

function Remove-StaleAppCheckWorkspace {
    <#
    .SYNOPSIS
        一時フォルダに残った古い確認用のフォルダ（mdx-check-* のうち、New-AppCheckWorkspace の印があるもの）を、更新日時が -OlderThanDays より前のものだけ消す。
        確認用のフォルダの中の exe が動いているもの・今のセッションのものは消さない。-WhatIf で消すものの一覧だけを見られる。消したフォルダの数を返す。
    #>
    [CmdletBinding(SupportsShouldProcess)]
    param([int]$OlderThanDays = 1)
    $temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
    $limit = (Get-Date).AddDays(-$OlderThanDays)
    $removed = 0
    foreach ($dir in @(Get-ChildItem -LiteralPath $temp -Directory -Filter 'mdx-check-*' -Force -ErrorAction SilentlyContinue)) {
        if (-not (Test-WorkspaceRemovable $dir.FullName)) { continue }
        if ($dir.LastWriteTime -ge $limit) { continue }
        # ジャンクション・シンボリックリンクは、リンクの先を消さないために飛ばす（フォルダ自体が再解析ポイント、または中にある）
        if ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) { Write-Warning "飛ばした（再解析ポイント）: $($dir.FullName)"; continue }
        $links = @(Get-ChildItem -LiteralPath $dir.FullName -Recurse -Force -Attributes ReparsePoint -ErrorAction SilentlyContinue | Select-Object -First 1)
        if ($links.Count -gt 0) { Write-Warning "飛ばした（中に再解析ポイントがある: $($links[0].FullName)）: $($dir.FullName)"; continue }
        if (@(Get-WorkspaceAppProcess -WorkDir $dir.FullName).Count -gt 0) { Write-Warning "動いているアプリがあるので消さない: $($dir.FullName)"; continue }
        if (-not $PSCmdlet.ShouldProcess($dir.FullName, '古い確認用のフォルダを消す')) { continue }
        Remove-Item -LiteralPath $dir.FullName -Recurse -Force -ErrorAction SilentlyContinue
        if (Test-Path -LiteralPath $dir.FullName) { Write-Warning "消せなかった: $($dir.FullName)" } else { $removed++ }
    }
    return $removed
}

function Get-SingleInstanceGuids {
    # 単一インスタンスの見分け（04 §10。M4-197）。Debug ビルドだけ GUID が違うので、利用者の Release と並べて起動できる。
    # GUID は AssemblyInfo.vb（正）から読む（道具に写さない。読めなければ止める）
    $path = Join-Path $script:RepoRoot 'MarkdownExplorer\My Project\AssemblyInfo.vb'
    $text = [IO.File]::ReadAllText($path)
    $pattern = '#If DEBUG Then\s*<Assembly: Guid\("(?<debug>[0-9A-Fa-f-]{36})"\)>\s*#Else\s*<Assembly: Guid\("(?<release>[0-9A-Fa-f-]{36})"\)>\s*#End If'
    $match = [regex]::Match($text, $pattern)
    if (-not $match.Success) { throw "AssemblyInfo.vb から Debug と Release の GUID を読めない（M4-197 の書き方が変わった）: $path" }
    return [pscustomobject]@{ Debug = $match.Groups['debug'].Value; Release = $match.Groups['release'].Value }
}

function Get-ExeIdentity([string]$Path) {
    # exe のメタデータに入っている GUID の文字列で見分ける。Debug・Release（M4-197 より前の Debug も Release と同じ）・Unknown
    $guids = Get-SingleInstanceGuids
    $text = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($Path))
    if ($text.IndexOf($guids.Debug, [StringComparison]::OrdinalIgnoreCase) -ge 0) { return 'Debug' }
    if ($text.IndexOf($guids.Release, [StringComparison]::OrdinalIgnoreCase) -ge 0) { return 'Release' }
    return 'Unknown'
}

function Get-OtherAppProcesses {
    # この道具が起動したもの以外の MarkdownExplorer。exe を読めないものは Unknown（同じ見分けかもしれないとみなす）
    $found = foreach ($process in @(Get-Process -Name MarkdownExplorer -ErrorAction SilentlyContinue)) {
        if ($script:AppPids.Contains([uint32]$process.Id)) { continue }
        $path = $null
        try { $path = $process.Path } catch { $path = $null }
        $identity = 'Unknown'
        if ($path -and (Test-Path -LiteralPath $path)) {
            try { $identity = Get-ExeIdentity $path } catch { $identity = 'Unknown' }
        }
        [pscustomobject]@{ Pid = [uint32]$process.Id; Path = $path; Identity = $identity }
    }
    return @($found)
}

function Get-DataLockName([string]$Root) {
    # 本体の AppDataPaths.DataLockName と同じ作り方（保存先の根のパス〔末尾の区切りを除き大文字〕の SHA-256 の先頭 8 バイト）
    $key = [IO.Path]::GetFullPath($Root).TrimEnd('\', '/').ToUpperInvariant()
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $hash = $sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($key)) } finally { $sha.Dispose() }
    return 'Local\MarkdownExplorer.Data.' + (($hash[0..7] | ForEach-Object { $_.ToString('x2') }) -join '')
}

function Test-DataLockHeld([string]$Root) {
    # 保存先の印（名前付きミューテックス）があるか。アプリは起動の直後（窓を出す前）に、使う保存先の印を取る（04 §10）
    $mutex = $null
    if ([Threading.Mutex]::TryOpenExisting((Get-DataLockName $Root), [ref]$mutex)) {
        $mutex.Dispose()
        return $true
    }
    return $false
}

function Get-DataDirSnapshot([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return @() }
    $prefix = $Path.Length
    return @(Get-ChildItem -LiteralPath $Path -Recurse -Force -File -ErrorAction SilentlyContinue |
        Sort-Object FullName |
        ForEach-Object { '{0}|{1}|{2}' -f $_.FullName.Substring($prefix), $_.Length, $_.LastWriteTimeUtc.Ticks })
}

function ConvertTo-ArgumentString([string[]]$Items) {
    $quoted = foreach ($item in $Items) {
        if ($item -match '[\s"]' -or $item -eq '') {
            $escaped = ($item -replace '(\\*)"', '$1$1\"') -replace '(\\+)$', '$1$1'
            '"' + $escaped + '"'
        } else { $item }
    }
    return ($quoted -join ' ')
}

function Start-AppCheck {
    <#
    .SYNOPSIS
        Debug ビルドのアプリを、確認用の保存先で起動し、最初の窓が出るまで待つ。ふつうは Invoke-AppCheck を使う。
    .PARAMETER Arguments
        アプリへの引数（フォルダか .md のパス）。Markdown 以外のファイルは渡さない。
    .PARAMETER CopyBuild
        Debug の出力を確認用のフォルダに写してから起動する（自動更新で置き換えまで確かめるとき。04 §13）。
    .PARAMETER UpdateUrl
        自動更新の確かめ先（http://127.0.0.1:<port>/... の偽のサーバーだけ）。
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]$Workspace,
        [string[]]$Arguments = @(),
        [string]$ExePath = $script:DefaultExe,
        [switch]$CopyBuild,
        [string]$UpdateUrl,
        [int]$TimeoutSec = 30
    )
    if (-not (Test-Path -LiteralPath $ExePath)) { throw "exe がない（先に .\build.ps1 を実行する）: $ExePath" }
    $exe = [IO.Path]::GetFullPath($ExePath)
    # Release は MDEXPLORER_DEBUG_DATA_DIR を読まず、本物の保存先を使う。名前は #If DEBUG の中にだけあるので、exe の中身で見分ける
    if ((Split-Path $exe -Leaf) -ne 'MarkdownExplorer.exe' -or -not [MdxAppCheck.Win32]::ContainsUtf16($exe, 'MDEXPLORER_DEBUG_DATA_DIR')) {
        throw "Debug ビルドの MarkdownExplorer.exe だけを使う（Release は本物の保存先を使う）: $exe"
    }
    # 単一インスタンスの見分けが同じ MarkdownExplorer が起動していると、引数がそちらに渡る。利用者の Release（と M4-197 より前の Debug）は
    # 見分けが違うので、起動していても並べて確かめられる（M4-197・M4-198）
    if ((Get-ExeIdentity $exe) -ne 'Debug') {
        throw "Debug の単一インスタンスの見分け（M4-197）がない exe（Release と同じ見分けなので、利用者のアプリに引数が渡りうる）。.\build.ps1 でビルドし直す: $exe"
    }
    $others = @(Get-OtherAppProcesses)
    $blocking = @($others | Where-Object { $_.Identity -ne 'Release' })
    if ($blocking.Count -gt 0) {
        throw ('同じ見分けの MarkdownExplorer（Debug のビルド、または exe を見分けられないもの）が起動している（' +
               (($blocking | ForEach-Object { 'PID {0} {1} {2}' -f $_.Pid, $_.Identity, $_.Path }) -join '、') +
               '）。引数がそちらに渡るので確かめない。ほかの確認が終わるのを待つか、ユーザーに終了を頼む。')
    }
    if ($others.Count -gt 0) {
        Write-Host ('利用者の MarkdownExplorer が起動している（' + (($others | ForEach-Object { 'PID ' + $_.Pid }) -join '、') +
                    '）。見分けが違うので並べて起動する。本物の保存先はそちらが書き換えるので、終わったときの比べは参考にとどまる')
    }
    if (-not (Test-WorkspaceRemovable $Workspace.WorkDir)) {
        throw "New-AppCheckWorkspace で作った確認用のフォルダを渡す: $($Workspace.WorkDir)"
    }
    foreach ($arg in $Arguments) {
        if (-not $arg -or -not (Test-Path -LiteralPath $arg -PathType Leaf)) { continue }
        Assert-SafeToOpen -Path $arg
        if (-not (Test-InsideWorkspace -Path $arg -WorkDir $Workspace.WorkDir)) {
            throw "ファイルは確認用のフォルダの中のものだけを渡す（ビューワの編集モードで書き換えうる）: $arg"
        }
    }
    if ($UpdateUrl -and $UpdateUrl -notmatch '^http://127\.0\.0\.1:\d+/') {
        throw "更新の確かめ先は http://127.0.0.1:<port>/ の偽のサーバーだけにする: $UpdateUrl"
    }
    if ($CopyBuild) {
        # app がすでにあるとき（2 回目以降の起動）に Copy-Item -Destination app すると、中に入れ子（app\Debug）で写り、前の写しの exe を起動してしまう。
        # 毎回、まだない名前（app・app2・app3...）へ、出力の中身を写す（-RemoveWorkDir でまとめて消える）
        $appDir = Join-Path $Workspace.WorkDir 'app'
        for ($n = 2; (Test-Path -LiteralPath $appDir); $n++) { $appDir = Join-Path $Workspace.WorkDir "app$n" }
        [void][IO.Directory]::CreateDirectory($appDir)
        Copy-Item -Path (Join-Path (Split-Path $exe) '*') -Destination $appDir -Recurse -Force
        $exe = Join-Path $appDir (Split-Path $exe -Leaf)
        if (-not (Test-Path -LiteralPath $exe)) { throw "出力を写した先に exe がない: $exe" }
    }

    $snapshot = Get-DataDirSnapshot $script:RealDataDir
    $psi = New-Object Diagnostics.ProcessStartInfo($exe)
    $psi.UseShellExecute = $false
    $psi.WorkingDirectory = Split-Path $exe
    $psi.Arguments = ConvertTo-ArgumentString $Arguments
    $psi.EnvironmentVariables['MDEXPLORER_DEBUG_DATA_DIR'] = $Workspace.DataDir
    if ($UpdateUrl) { $psi.EnvironmentVariables['MDEXPLORER_DEBUG_UPDATE_URL'] = $UpdateUrl }
    # 利用者のクリップボードは、アプリが書く前に退避する（08 §1）
    $clipboard = Save-UserClipboard
    $process = [Diagnostics.Process]::Start($psi)
    [void]$script:AppPids.Add([uint32]$process.Id)

    $session = [pscustomobject]@{
        Process      = $process
        Pid          = [uint32]$process.Id
        Exe          = $exe
        WorkDir      = $Workspace.WorkDir
        DataDir      = $Workspace.DataDir
        FilesDir     = $Workspace.FilesDir
        ShotsDir     = $Workspace.ShotsDir
        LogsDir      = Join-Path $Workspace.DataDir 'logs'
        RealSnapshot = $snapshot
        OtherApps    = $others
        MainWindow   = [IntPtr]::Zero
        Clipboard    = $clipboard
        # 確かめのモニター（$null なら OS に任せる）と、Get-AppWindow が一度見た窓（Move-NewWindowOntoScreen。M4-252）
        Screen       = $(if ($Workspace.PSObject.Properties['Screen']) { $Workspace.Screen } else { $null })
        SeenWindows  = New-Object 'System.Collections.Generic.HashSet[long]'
    }
    try {
        $main = Wait-AppWindow -Session $session -Title '*MarkdownExplorer*' -TimeoutSec $TimeoutSec
        $session.MainWindow = $main.Handle
        if ($main.Title -like 'はじめの設定*') { Write-Warning '初回セットアップが出た（settings.json の Indexing.SetupCompleted を見直す）' }
        # 窓が出たときには、アプリは使う保存先の印を取っている（04 §10）。確認用の保存先の印がなければ、本物の保存先を使っているかもしれない
        if (-not (Test-DataLockHeld $Workspace.DataDir)) {
            throw "アプリが確認用の保存先（$($Workspace.DataDir)）の印を取っていない。本物の保存先を使っているかもしれないので止める"
        }
    } catch {
        $boxes = @(Get-MessageBox -Session $session)
        if ($boxes.Count -gt 0) { Write-Warning ('起動中にダイアログが出ている: ' + $boxes[0].Title + ' / ' + $boxes[0].Text) }
        [void](Stop-AppCheck -Session $session)
        throw
    }
    return $session
}

function Save-UserClipboard {
    <#
    .SYNOPSIS
        利用者のクリップボードを退避する（08 §1。Start-AppCheck が呼ぶ）。テキスト・HTML・RTF・ファイルの一覧（切り取りの印も）・画像を写す。
        それ以外の形式（Office の表・独自の形式など）があれば Restorable を $false にする（戻せないので、クリップボードを使う確かめはしない）。
        Sequence は、変わったかを見るための番号（GetClipboardSequenceNumber）。
    #>
    Add-Type -AssemblyName System.Windows.Forms
    $sequence = [MdxAppCheck.ClipboardNative]::GetClipboardSequenceNumber()
    $data = $null
    for ($i = 0; $i -lt 10 -and -not $data; $i++) {
        try { $data = [Windows.Forms.Clipboard]::GetDataObject() } catch { Start-Sleep -Milliseconds 100 }
    }
    $formats = @()
    if ($data) { $formats = @($data.GetFormats($false)) }
    $saved = [pscustomobject]@{ Sequence = $sequence; Formats = $formats; Restorable = ($null -ne $data); Text = $null; Html = $null; Rtf = $null
                                 Files = $null; DropEffect = $null; Image = $null; Extra = @{} }
    if (-not $data) { return $saved }
    if ($data.GetDataPresent([Windows.Forms.DataFormats]::UnicodeText)) { $saved.Text = [string]$data.GetData([Windows.Forms.DataFormats]::UnicodeText) }
    if ($data.GetDataPresent([Windows.Forms.DataFormats]::Html)) { $saved.Html = [string]$data.GetData([Windows.Forms.DataFormats]::Html) }
    if ($data.GetDataPresent([Windows.Forms.DataFormats]::Rtf)) { $saved.Rtf = [string]$data.GetData([Windows.Forms.DataFormats]::Rtf) }
    if ($data.GetDataPresent([Windows.Forms.DataFormats]::FileDrop)) {
        $saved.Files = [string[]]$data.GetData([Windows.Forms.DataFormats]::FileDrop)
        $effect = $data.GetData('Preferred DropEffect')
        if ($effect -is [IO.Stream]) { $buffer = New-Object byte[] 4; [void]$effect.Read($buffer, 0, 4); $saved.DropEffect = $buffer }
    }
    if ($data.GetDataPresent([Windows.Forms.DataFormats]::Bitmap)) { $saved.Image = $data.GetData([Windows.Forms.DataFormats]::Bitmap) }
    # 写したもので作り直せる形式（OS が足す別名と、ファイルの一覧に付く印を含む）のほかは、中身がバイト列か文字列なら、そのまま写す
    # （ブラウザがコピーに添える出所の印など）。それ以外（Office の表の描画・ハンドルの形式など）があれば、戻しきれない
    $covered = @('UnicodeText', 'Text', 'HTML Format', 'Rich Text Format', 'FileDrop', 'FileNameW', 'FileName', 'Preferred DropEffect',
                 'Shell IDList Array', 'Shell Object Offsets', 'DataObjectAttributes', 'DataObjectAttributesRequiringElevation', 'Bitmap',
                 'DeviceIndependentBitmap', 'Format17', 'PNG')
    $restorable = $true
    foreach ($format in @($formats | Where-Object { $covered -notcontains $_ })) {
        $value = $null
        try { $value = $data.GetData($format) } catch { $value = $null }
        if ($value -is [IO.MemoryStream]) {
            $saved.Extra[$format] = $value.ToArray()
        } elseif ($value -is [string]) {
            $saved.Extra[$format] = $value
        } else {
            $restorable = $false
        }
    }
    $saved.Restorable = $restorable
    return $saved
}

function Restore-UserClipboard {
    <#
    .SYNOPSIS
        Save-UserClipboard で退避したクリップボードに戻す（Stop-AppCheck が呼ぶ）。退避した後に変わっていなければ何もしない。
        最後に書いたのが OwnerPids（確認用のアプリと、確かめのスクリプト）でなければ、利用者がコピーしたものなので戻さない（持ち主が分からないときも戻さない）。
        戻したら $true、戻す必要がなければ $null、戻さなかった・戻しきれなかった（戻せない形式があった・書けなかった）なら $false。
    #>
    param(
        [Parameter(Mandatory)]$Saved,
        [uint32[]]$OwnerPids = @([uint32]$PID),
        # 持ち主のプロセス（Stop-AppCheck がアプリを閉じる前に見ておく。閉じると持ち主の窓がなくなるため）。省くと今の持ち主を見る
        [Nullable[uint32]]$Owner = $null
    )
    if ([MdxAppCheck.ClipboardNative]::GetClipboardSequenceNumber() -eq $Saved.Sequence) { return $null }
    if ($null -eq $Owner) { $Owner = [MdxAppCheck.ClipboardNative]::OwnerProcessId() }
    if ($OwnerPids -notcontains $Owner) {
        Write-Warning ("確かめの間にクリップボードが変わったが、最後に書いたのが確かめのプロセスではない（PID $Owner）。利用者がコピーしたかもしれないので戻さない。" +
                       '確かめでクリップボードを使っていたら、ユーザーに報告する')
        return $false
    }
    Add-Type -AssemblyName System.Windows.Forms
    $data = New-Object Windows.Forms.DataObject
    $any = $false
    if ($null -ne $Saved.Text) { $data.SetData([Windows.Forms.DataFormats]::UnicodeText, $false, $Saved.Text); $any = $true }
    if ($null -ne $Saved.Html) { $data.SetData([Windows.Forms.DataFormats]::Html, $Saved.Html); $any = $true }
    if ($null -ne $Saved.Rtf) { $data.SetData([Windows.Forms.DataFormats]::Rtf, $Saved.Rtf); $any = $true }
    if ($null -ne $Saved.Files) {
        $list = New-Object Collections.Specialized.StringCollection
        $list.AddRange($Saved.Files)
        $data.SetFileDropList($list)
        if ($null -ne $Saved.DropEffect) { $data.SetData('Preferred DropEffect', (New-Object IO.MemoryStream(, $Saved.DropEffect))) }
        $any = $true
    }
    if ($null -ne $Saved.Image) { $data.SetData([Windows.Forms.DataFormats]::Bitmap, $Saved.Image); $any = $true }
    foreach ($format in @($Saved.Extra.Keys)) {
        $value = $Saved.Extra[$format]
        if ($value -is [byte[]]) { $data.SetData($format, (New-Object IO.MemoryStream(, $value))) } else { $data.SetData($format, [string]$value) }
        $any = $true
    }
    try {
        if ($any) { [Windows.Forms.Clipboard]::SetDataObject($data, $true, 10, 100) } else { [Windows.Forms.Clipboard]::Clear() }
    } catch {
        Write-Warning "利用者のクリップボードを戻せなかった: $($_.Exception.Message)"
        return $false
    }
    if (-not $Saved.Restorable) {
        Write-Warning ('利用者のクリップボードを戻しきれなかった（戻せない形式があった: ' + ($Saved.Formats -join '、') + '）。ユーザーに報告する')
        return $false
    }
    return $true
}

function Test-UserClipboardRestorable {
    <#
    .SYNOPSIS
        クリップボードを使う確かめ（Ctrl+C・Ctrl+X・パスのコピーなど）をしてよいか。起動したときに退避した利用者のクリップボードを、すべて戻せるなら $true。
        $false なら、その確かめは Skip にする（08 §1）。
    #>
    param([Parameter(Mandatory)]$Session)
    return [bool]$Session.Clipboard.Restorable
}

function Set-CheckClipboardText {
    <#
    .SYNOPSIS
        確かめでクリップボードに文字を入れる（貼り付けや、クリップボードを読む機能の確かめ）。利用者のクリップボードを戻せるときだけ書き、持ち主を
        このプロセスにする（Stop-AppCheck が戻すのは、最後に書いたのが確認用のアプリか確かめのスクリプトのときだけ）。PowerShell 7 の Set-Clipboard は
        持ち主の窓なしで書く（持ち主の PID が 0 になる）ので、道具が利用者のものと見分けられず、戻さない（2026-12-14 に戻らなかった。08 §6）。
    #>
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)][string]$Text)
    if (-not (Test-UserClipboardRestorable -Session $Session)) { throw '利用者のクリップボードを戻せないので、クリップボードを使う確かめはしない（Skip にする）' }
    Add-Type -AssemblyName System.Windows.Forms
    $data = New-Object Windows.Forms.DataObject
    $data.SetData([Windows.Forms.DataFormats]::UnicodeText, $false, $Text)
    [Windows.Forms.Clipboard]::SetDataObject($data, $true, 10, 100)
    if ([MdxAppCheck.ClipboardNative]::OwnerProcessId() -ne [uint32]$PID) { throw 'クリップボードの持ち主が確かめのプロセスにならなかった（終わりに戻せない）' }
}

function Stop-AppCheck {
    <#
    .SYNOPSIS
        アプリの窓に WM_CLOSE を送って終わるのを待ち（終わらなければ、起動したプロセスだけを止める）、本物の保存先が変わっていないかを比べる。
        RealDataUnchanged は、変わっていなければ True、変わっていれば False（ユーザーに報告する）。利用者の MarkdownExplorer が起動していて、
        変わっていたときは $null（そちらが書き換えるので比べられない。確認用のアプリが確認用の保存先を使ったことは、起動の後に印で確かめてある）。
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]$Session,
        [int]$TimeoutSec = 15,
        [switch]$RemoveWorkDir
    )
    $process = $Session.Process
    $killed = $false
    # クリップボードの持ち主は、アプリを閉じる前に見る（閉じると持ち主の窓がなくなる）
    $clipboardOwner = [MdxAppCheck.ClipboardNative]::OwnerProcessId()
    if (-not $process.HasExited) {
        foreach ($hwnd in [MdxAppCheck.Win32]::TopLevelWindows($Session.Pid)) {
            if ([MdxAppCheck.Win32]::IsWindowVisible($hwnd)) {
                [void][MdxAppCheck.Win32]::PostMessageW($hwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
            }
        }
        if (-not $process.WaitForExit($TimeoutSec * 1000)) {
            Write-Warning "アプリが $TimeoutSec 秒で終わらなかったので止めた（PID $($Session.Pid)。保存の確かめなどのダイアログが残っていないかを見直す）"
            $process.Kill()
            [void]$process.WaitForExit(5000)
            $killed = $true
        }
    }
    # 確認用のフォルダに写した exe（-CopyBuild）が自動更新で再起動していたら、その新しいプロセスも閉じる（残ると、フォルダも消せない）
    $restartedStopped = 0
    if (Test-InsideWorkspace -Path $Session.Exe -WorkDir $Session.WorkDir) {
        $restartedStopped = Stop-WorkspaceApp -WorkDir $Session.WorkDir -ExceptPid @($Session.Pid) -TimeoutSec $TimeoutSec
    }
    $after = @(Get-DataDirSnapshot $script:RealDataDir)
    $before = @($Session.RealSnapshot)
    $beforeSet = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($line in $before) { [void]$beforeSet.Add($line) }
    $afterSet = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($line in $after) { [void]$afterSet.Add($line) }
    $changes = @($before | Where-Object { -not $afterSet.Contains($_) } | ForEach-Object { '- ' + $_ }) +
               @($after | Where-Object { -not $beforeSet.Contains($_) } | ForEach-Object { '+ ' + $_ })
    # 利用者の MarkdownExplorer が起動していれば、本物の保存先はそちらが書き換えるので、変わっていても確認用のアプリのせいとは言えない
    # （確認用のアプリが確認用の保存先を使ったことは、起動の後に印で確かめてある）。そのときは $null（比べられない）を返す
    $otherRunning = (@($Session.OtherApps).Count -gt 0) -or (@(Get-OtherAppProcesses).Count -gt 0)
    if ($changes.Count -eq 0) {
        $unchanged = $true
    } elseif ($otherRunning) {
        $unchanged = $null
        Write-Warning ("本物の保存先（$script:RealDataDir）が確認の間に変わったが、利用者の MarkdownExplorer が起動していたので、比べられない" +
                       "（確認用のアプリは確認用の保存先の印を取っていた）:`n" + (($changes | Select-Object -First 20) -join "`n"))
    } else {
        $unchanged = $false
        Write-Warning ("本物の保存先（$script:RealDataDir）が確認の間に変わった。ユーザーに報告する:`n" + (($changes | Select-Object -First 20) -join "`n"))
    }
    [void]$script:AppPids.Remove($Session.Pid)
    # 確かめの間に、確認用のアプリか確かめのスクリプトがクリップボードを変えていたら、利用者のものに戻す（08 §1）
    $clipboard = $null
    if ($Session.PSObject.Properties['Clipboard'] -and $Session.Clipboard) {
        $clipboard = Restore-UserClipboard -Saved $Session.Clipboard -OwnerPids @($Session.Pid, [uint32]$PID) -Owner $clipboardOwner
    }
    if ($RemoveWorkDir) {
        if (Test-WorkspaceRemovable $Session.WorkDir) {
            # WebView2 のプロセスがアプリより少し遅れて終わり、保存先のファイルを手放すまで消せない
            for ($i = 0; $i -lt 20 -and (Test-Path -LiteralPath $Session.WorkDir); $i++) {
                Remove-Item -LiteralPath $Session.WorkDir -Recurse -Force -ErrorAction SilentlyContinue
                if (Test-Path -LiteralPath $Session.WorkDir) { Start-Sleep -Milliseconds 500 }
            }
            if (Test-Path -LiteralPath $Session.WorkDir) { Write-Warning "確認用のフォルダを消せなかった: $($Session.WorkDir)" }
        } else {
            Write-Warning "New-AppCheckWorkspace が一時フォルダの中に作ったフォルダではないので消さない: $($Session.WorkDir)"
        }
    }
    return [pscustomobject]@{
        ExitCode          = $(if ($process.HasExited) { $process.ExitCode } else { $null })
        Killed            = $killed
        RestartedStopped  = $restartedStopped
        RealDataUnchanged = $unchanged
        RealDataChanges   = $changes
        OtherAppRunning   = $otherRunning
        ClipboardRestored = $clipboard
        WorkDir           = $Session.WorkDir
    }
}

function Invoke-AppCheck {
    <#
    .SYNOPSIS
        起動 → Body（引数にセッション）→ 後始末（押したままの修飾キーを離し、アプリを閉じ、本物の保存先を比べる。マウスのボタンは
        Send-RealClick・Send-RealDrag が自分で離す）。
        Body が失敗しても後始末をする。結果（Body の戻り値と後始末の結果）を返す。
    .NOTES
        呼び出しを Select-Object -First などにつながない（途中で止まり、後始末が走らない）。
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]$Workspace,
        [Parameter(Mandatory)][scriptblock]$Body,
        [string[]]$Arguments = @(),
        [string]$ExePath = $script:DefaultExe,
        [switch]$CopyBuild,
        [string]$UpdateUrl,
        [switch]$RemoveWorkDir
    )
    $session = Start-AppCheck -Workspace $Workspace -Arguments $Arguments -ExePath $ExePath -CopyBuild:$CopyBuild -UpdateUrl $UpdateUrl
    $output = $null
    $stop = $null
    try {
        $output = & $Body $session
    } finally {
        Reset-InputState
        $stop = Stop-AppCheck -Session $session -RemoveWorkDir:$RemoveWorkDir
        Write-Host ('後始末: 終了コード {0}、止めた {1}、本物の保存先は{2}' -f $stop.ExitCode, $stop.Killed, $(if ($stop.RealDataUnchanged -eq $true) { '変わっていない' } elseif ($null -eq $stop.RealDataUnchanged) { '比べられない（利用者のアプリが起動中。確認用の保存先を使ったことは印で確かめた）' } else { '変わった（要報告）' }))
    }
    return [pscustomobject]@{ Output = $output; Stop = $stop }
}

function Invoke-SecondLaunch {
    <#
    .SYNOPSIS
        起動中のアプリ（セッション）へ、同じ exe の 2 つ目の起動で引数を渡す（スタートメニュー・関連付けからの起動と同じ。2 つ目は単一インスタンスの
        仕組みで引数を渡して終わる）。2 つ目のプロセスが終わるのを待ち、終了コードを返す。
    .PARAMETER Arguments
        アプリへの引数（空なら引数なしの起動）。パスは確認用のフォルダの中のフォルダと .md だけ（`--` で始まるオプションは除く）。
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]$Session,
        [string[]]$Arguments = @(),
        [int]$TimeoutSec = 15
    )
    if ($Session.Process.HasExited) { throw 'アプリが終わっている（2 つ目の起動が、確認用でない 1 つ目として動いてしまう）' }
    foreach ($arg in $Arguments) {
        if (-not $arg -or $arg.StartsWith('--')) { continue }
        if (-not (Test-InsideWorkspace -Path $arg -WorkDir $Session.WorkDir)) {
            throw "パスは確認用のフォルダの中のものだけを渡す（ビューワの編集モードで書き換えうる）: $arg"
        }
        if (Test-Path -LiteralPath $arg -PathType Leaf) { Assert-SafeToOpen -Path $arg }
    }
    $psi = New-Object Diagnostics.ProcessStartInfo($Session.Exe)
    $psi.UseShellExecute = $false
    $psi.WorkingDirectory = Split-Path $Session.Exe
    $psi.Arguments = ConvertTo-ArgumentString $Arguments
    # 引数を渡して終わるので保存先は使わないが、渡しそこねて 1 つ目として動いても、本物の保存先を使わないように
    $psi.EnvironmentVariables['MDEXPLORER_DEBUG_DATA_DIR'] = $Session.DataDir
    $process = [Diagnostics.Process]::Start($psi)
    [void]$script:AppPids.Add([uint32]$process.Id)
    try {
        if (-not $process.WaitForExit($TimeoutSec * 1000)) {
            $process.Kill()
            [void]$process.WaitForExit(5000)
            throw "2 つ目の起動が $TimeoutSec 秒で終わらなかったので止めた（引数を渡せず、1 つ目として動いたかもしれない）"
        }
        return $process.ExitCode
    } finally {
        [void]$script:AppPids.Remove([uint32]$process.Id)
        $process.Dispose()
    }
}

function Assert-SafeToOpen {
    <#
    .SYNOPSIS
        開いてよいもの（フォルダか .md）でなければ止める。Markdown 以外のファイルを開くと、ユーザーの既定のアプリで開いてしまう。
    #>
    param([Parameter(Mandatory)][string]$Path)
    if (Test-Path -LiteralPath $Path -PathType Container) { return }
    if ([IO.Path]::GetExtension($Path) -ieq '.md') { return }
    throw "Markdown 以外のファイルは開かない（ユーザーの既定のアプリで開いてしまう）: $Path"
}

#endregion

#region 窓

function Get-WindowInfo([IntPtr]$Handle) {
    $rect = New-Object MdxAppCheck.Win32+RECT
    [void][MdxAppCheck.Win32]::GetWindowRect($Handle, [ref]$rect)
    return [pscustomobject]@{
        Handle  = $Handle
        Class   = [MdxAppCheck.Win32]::ClassOf($Handle)
        Title   = [MdxAppCheck.Win32]::TitleOf($Handle)
        Visible = [MdxAppCheck.Win32]::IsWindowVisible($Handle)
        Owner   = [MdxAppCheck.Win32]::GetWindow($Handle, 4)
        Id      = [MdxAppCheck.Win32]::GetDlgCtrlID($Handle)
        Left    = $rect.Left
        Top     = $rect.Top
        Width   = $rect.Right - $rect.Left
        Height  = $rect.Bottom - $rect.Top
    }
}

function Get-AppWindow {
    <#
    .SYNOPSIS
        アプリのトップレベルの窓（見えているもの）。-Title と -Class はワイルドカード（* を書かなければ完全一致）。
        ToolStripDropDown の一覧は、題が空で、クラスが WindowsForms10.Window.20808... のトップレベルの窓になる。
        見えている題のある窓を初めて見たとき、確かめのモニターの外にあれば移す（Move-NewWindowOntoScreen。M4-252）。
    #>
    param([Parameter(Mandatory)]$Session, [string]$Title = '*', [string]$Class, [switch]$IncludeHidden)
    $windows = [MdxAppCheck.Win32]::TopLevelWindows($Session.Pid)
    if ($Session.PSObject.Properties['SeenWindows']) {
        # 閉じた窓は忘れる（Windows はハンドルの値を使い回すので、開き直した設定の窓を「見た」扱いにしない）
        $alive = New-Object 'System.Collections.Generic.HashSet[long]'
        foreach ($hwnd in $windows) { [void]$alive.Add($hwnd.ToInt64()) }
        $Session.SeenWindows.IntersectWith($alive)
    }
    foreach ($hwnd in $windows) {
        $visible = [MdxAppCheck.Win32]::IsWindowVisible($hwnd)
        if (-not $IncludeHidden -and -not $visible) { continue }
        if ($visible) { Move-NewWindowOntoScreen -Session $Session -Handle $hwnd }
        $info = Get-WindowInfo $hwnd
        if ($info.Title -notlike $Title) { continue }
        if ($Class -and $info.Class -notlike $Class) { continue }
        $info
    }
}

function Wait-AppWindow {
    param([Parameter(Mandatory)]$Session, [string]$Title = '*', [string]$Class, [int]$TimeoutSec = 15)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        if ($Session.Process.HasExited) { throw "アプリが終わった（終了コード $($Session.Process.ExitCode)）" }
        $found = @(Get-AppWindow -Session $Session -Title $Title -Class $Class)
        if ($found.Count -gt 0) { return $found[0] }
        Start-Sleep -Milliseconds 200
    }
    throw "窓が $TimeoutSec 秒で出なかった（題 '$Title'、クラス '$Class'）"
}

function Find-ChildWindow {
    <#
    .SYNOPSIS
        子孫の窓を探す。-Class と -Text はワイルドカード（* を書かなければ完全一致）。WinForms の部品は WindowsForms10.<種類>.app.0... の形
        （例: '*SysTreeView32*'・'*SysListView32*'・'*EDIT*'）。WebView2 は 'Chrome_WidgetWin_1'（Chrome_RenderWidgetHostHWND に送ったキーは効かない）。
    #>
    param([Parameter(Mandatory)]$Parent, [string]$Class, [string]$Text, [int]$ControlId = -1, [switch]$VisibleOnly)
    $parentHandle = ConvertTo-Handle $Parent
    foreach ($hwnd in [MdxAppCheck.Win32]::Descendants($parentHandle)) {
        if ($VisibleOnly -and -not [MdxAppCheck.Win32]::IsWindowVisible($hwnd)) { continue }
        if ($Class -and [MdxAppCheck.Win32]::ClassOf($hwnd) -notlike $Class) { continue }
        if ($ControlId -ge 0 -and [MdxAppCheck.Win32]::GetDlgCtrlID($hwnd) -ne $ControlId) { continue }
        if ($Text -and [MdxAppCheck.Win32]::TitleOf($hwnd) -notlike $Text) { continue }
        Get-WindowInfo $hwnd
    }
}

function Get-FocusedHandle {
    <# .SYNOPSIS アプリの UI スレッドでフォーカスを持つ窓（GetGUIThreadInfo）。 #>
    param([Parameter(Mandatory)]$Session)
    $info = New-Object MdxAppCheck.Win32+GUITHREADINFO
    $info.cbSize = [Runtime.InteropServices.Marshal]::SizeOf([type][MdxAppCheck.Win32+GUITHREADINFO])
    $thread = [MdxAppCheck.Win32]::ThreadOf($Session.MainWindow)
    if (-not [MdxAppCheck.Win32]::GetGUIThreadInfo($thread, [ref]$info)) { return [IntPtr]::Zero }
    return $info.hwndFocus
}

#endregion

#region 画像

function Save-WindowImage {
    <#
    .SYNOPSIS
        PrintWindow（PW_RENDERFULLCONTENT）で窓を画像にする。ほかの窓に隠れていても撮れる。WebView2 の中身も写る。
    #>
    param([Parameter(Mandatory)]$Handle, [Parameter(Mandatory)][string]$Path)
    Add-Type -AssemblyName System.Drawing
    $hwnd = ConvertTo-Handle $Handle
    $info = Get-WindowInfo $hwnd
    if ($info.Width -le 0 -or $info.Height -le 0) { throw "窓の大きさが 0（閉じたか、最小化している）: $hwnd" }
    $bitmap = New-Object Drawing.Bitmap($info.Width, $info.Height)
    try {
        $graphics = [Drawing.Graphics]::FromImage($bitmap)
        $hdc = $graphics.GetHdc()
        try { [void][MdxAppCheck.Win32]::PrintWindow($hwnd, $hdc, 2) } finally { $graphics.ReleaseHdc($hdc); $graphics.Dispose() }
        $bitmap.Save($Path, [Drawing.Imaging.ImageFormat]::Png)
    } finally { $bitmap.Dispose() }
    return $Path
}

function Save-ScreenImage {
    <#
    .SYNOPSIS
        画面から窓の範囲を写す（CopyFromScreen）。ドラッグの途中など、押している間の見た目を撮るとき。窓が前面で隠れていないこと。
    #>
    param([Parameter(Mandatory)]$Handle, [Parameter(Mandatory)][string]$Path)
    Add-Type -AssemblyName System.Drawing
    $info = Get-WindowInfo (ConvertTo-Handle $Handle)
    $bitmap = New-Object Drawing.Bitmap($info.Width, $info.Height)
    try {
        $graphics = [Drawing.Graphics]::FromImage($bitmap)
        try { $graphics.CopyFromScreen($info.Left, $info.Top, 0, 0, $bitmap.Size) } finally { $graphics.Dispose() }
        $bitmap.Save($Path, [Drawing.Imaging.ImageFormat]::Png)
    } finally { $bitmap.Dispose() }
    return $Path
}

#endregion

#region マウス

function Get-PointLParam([int]$X, [int]$Y) {
    return [IntPtr]((($Y -band 0xFFFF) -shl 16) -bor ($X -band 0xFFFF))
}

function Send-PostedClick {
    <#
    .SYNOPSIS
        窓に、クライアント座標のクリックをメッセージで送る（本物のマウスは動かさない）。
        ツールバーのボタン・メニューの項目・リストの行・ツリーの ▸ やアイコンに効く。ツリーの行の文字には効かない（Send-RealClick を使う）。
        Middle は中ボタン（一覧のフォルダ・パンくずの階層を新しいタブで開く）。
    #>
    param([Parameter(Mandatory)]$Handle, [Parameter(Mandatory)][int]$X, [Parameter(Mandatory)][int]$Y,
          [ValidateSet('Left', 'Right', 'Double', 'Middle')][string]$Button = 'Left')
    $hwnd = ConvertTo-Handle $Handle
    Assert-AppHandle $hwnd
    $lp = Get-PointLParam $X $Y
    $post = { param($msg, $wp) [void][MdxAppCheck.Win32]::PostMessageW($hwnd, $msg, [IntPtr]$wp, $lp) }
    & $post 0x0200 0
    switch ($Button) {
        'Left' { & $post 0x0201 1; & $post 0x0202 0 }
        'Double' { & $post 0x0201 1; & $post 0x0202 0; & $post 0x0203 1; & $post 0x0202 0 }
        'Right' { & $post 0x0204 2; & $post 0x0205 0 }
        'Middle' { & $post 0x0207 0x10; & $post 0x0208 0 }
    }
}

function Test-AppWindowAt {
    # 画面の (X, Y) の窓がアプリのものか。プレビューの WebView2 の窓は msedgewebview2 のプロセスのものなので、いちばん上の祖先（GA_ROOT）の窓で見分ける
    param([Parameter(Mandatory)]$Session, [int]$X, [int]$Y)
    $hwnd = [MdxAppCheck.Win32]::DeepestChildAt($X, $Y)
    if ($hwnd -eq [IntPtr]::Zero) { return $false }
    if ([MdxAppCheck.Win32]::ProcessOf($hwnd) -eq $Session.Pid) { return $true }
    return [MdxAppCheck.Win32]::ProcessOf([MdxAppCheck.Win32]::GetAncestor($hwnd, 2)) -eq $Session.Pid
}

function Assert-AppWindowAt {
    param([Parameter(Mandatory)]$Session, [int]$X, [int]$Y)
    if (-not (Test-AppWindowAt -Session $Session -X $X -Y $Y)) {
        throw "($X, $Y) の窓はアプリのものではない（ほかのアプリをクリックしない）"
    }
    return [MdxAppCheck.Win32]::DeepestChildAt($X, $Y)
}

function Test-RealInputReady {
    <#
    .SYNOPSIS
        本物のマウス・キーの前に、アプリを前面に出し、押す位置（Points に x, y を並べる）がアプリの窓か（プレビューの WebView2 も）を確かめる。利用者の窓が
        前にあれば 3 回まで出し直す。使えるなら $null、使えなければそのわけ（確かめを Skip にして 07 §3 に積む。08 §6）。
    #>
    param([Parameter(Mandatory)]$Session, [int[]]$Points = @())
    $problem = ''
    for ($try = 1; $try -le 3; $try++) {
        try { Set-AppForeground -Session $Session } catch { $problem = $_.Exception.Message; Start-Sleep -Milliseconds 700; continue }
        $problem = ''
        for ($i = 0; $i + 1 -lt $Points.Count; $i += 2) {
            if (-not (Test-AppWindowAt -Session $Session -X $Points[$i] -Y $Points[$i + 1])) {
                $hwnd = [MdxAppCheck.Win32]::DeepestChildAt($Points[$i], $Points[$i + 1])
                $owner = if ($hwnd -eq [IntPtr]::Zero) { 0 } else { [MdxAppCheck.Win32]::ProcessOf([MdxAppCheck.Win32]::GetAncestor($hwnd, 2)) }
                $name = '?'
                try { $name = (Get-Process -Id $owner -ErrorAction Stop).ProcessName } catch { }
                $problem = "($($Points[$i]), $($Points[$i + 1])) にほかのアプリ（$name）の窓がある"
                break
            }
        }
        if (-not $problem) { return $null }
        Start-Sleep -Milliseconds 700
    }
    return $problem
}

function Send-PostedClickAtScreen {
    <#
    .SYNOPSIS
        画面の座標にある、いちばん深い子の窓へクリックを送る（その窓がアプリのものかを確かめてから）。
        モーダルのダイアログを開くメニューの項目は、UIA の Invoke では止まるので、これで押す。
    #>
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)][int]$X, [Parameter(Mandatory)][int]$Y,
          [ValidateSet('Left', 'Right', 'Double')][string]$Button = 'Left')
    $hwnd = Assert-AppWindowAt -Session $Session -X $X -Y $Y
    $pt = New-Object MdxAppCheck.Win32+POINT
    $pt.X = $X; $pt.Y = $Y
    [void][MdxAppCheck.Win32]::ScreenToClient($hwnd, [ref]$pt)
    Send-PostedClick -Handle $hwnd -X $pt.X -Y $pt.Y -Button $Button
}

function Get-RealInputPoint {
    # 本物のマウスで押す位置を決める: カーソルを (X, Y) へ動かして乗った位置を測り（ちょうどに置けなければ 2 px まで許す）、
    # そこがアプリの窓（プレビューの WebView2 も）かを確かめる（M4-253）
    param([Parameter(Mandatory)]$Session, [int]$X, [int]$Y)
    $at = [MdxAppCheck.RealInput]::Locate($X, $Y)
    [void](Assert-AppWindowAt -Session $Session -X $at.X -Y $at.Y)
    return $at
}

function Restore-CursorIfUnmoved {
    # カーソルが、確かめが置いた位置（X, Y）の近くにあれば、元の位置へ戻す。離れていれば、利用者が動かしたのでそのままにする（M4-253）
    param([Parameter(Mandatory)]$Saved, [int]$X, [int]$Y)
    $now = New-Object MdxAppCheck.Win32+POINT
    [void][MdxAppCheck.Win32]::GetCursorPos([ref]$now)
    $near = [MdxAppCheck.RealInput]::Tolerance + 1
    if ([Math]::Abs($now.X - $X) -le $near -and [Math]::Abs($now.Y - $Y) -le $near) {
        [void][MdxAppCheck.Win32]::SetCursorPos($Saved.X, $Saved.Y)
    }
}

function Send-RealClick {
    <#
    .SYNOPSIS
        本物のマウスでクリックする。ツリーの行の文字や、ハンドラで窓を開くボタンに使う。前面にはしないので、先に Test-RealInputReady で確かめる。
        カーソルを (X, Y) へ動かして乗った位置を測り（ちょうどに置けなければ 2 px まで許す）、そこがアプリの窓（プレビューの WebView2 も）で
        なければ押さない。押す・離すは、位置を含めた 1 回の SendInput で送る（間に利用者がマウスを動かしても、測った位置で押す。08 §1。M4-253）。
        終わったらカーソルを戻す（利用者が動かしていたら戻さない）。
    .PARAMETER HoldMs
        押した後、カーソルを戻すまで待つミリ秒。編集モードの右クリックのメニューは、ホストが後に回して、そのときのカーソルの位置に出すので、
        メニューの窓が出るまで（700 ほど）待つ（08 §3）。
    #>
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)][int]$X, [Parameter(Mandatory)][int]$Y,
          [ValidateSet('Left', 'Right', 'Double')][string]$Button = 'Left', [int]$HoldMs = 0)
    [void](Assert-AppWindowAt -Session $Session -X $X -Y $Y)
    $saved = New-Object MdxAppCheck.Win32+POINT
    [void][MdxAppCheck.Win32]::GetCursorPos([ref]$saved)
    $at = $null
    try {
        $at = Get-RealInputPoint -Session $Session -X $X -Y $Y
        Start-Sleep -Milliseconds 50
        $down = [MdxAppCheck.RealInput]::LeftDown
        $up = [MdxAppCheck.RealInput]::LeftUp
        if ($Button -eq 'Right') {
            $down = [MdxAppCheck.RealInput]::RightDown
            $up = [MdxAppCheck.RealInput]::RightUp
        }
        $times = 1
        if ($Button -eq 'Double') { $times = 2 }
        for ($i = 0; $i -lt $times; $i++) {
            [MdxAppCheck.RealInput]::Click($at, $down, $up)
            Start-Sleep -Milliseconds 40
        }
        if ($HoldMs -gt 0) { Start-Sleep -Milliseconds $HoldMs }
    } finally {
        if ($null -ne $at) { Restore-CursorIfUnmoved -Saved $saved -X $at.X -Y $at.Y } else { Restore-CursorIfUnmoved -Saved $saved -X $X -Y $Y }
    }
}

function Send-RealDrag {
    <#
    .SYNOPSIS
        本物のマウスでドラッグする（OLE のドラッグ・アンド・ドロップ、分割線）。押したまま小さく動かし、落とす前に OnHover を呼ぶ
        （押している間の見た目は Save-ScreenImage で撮る）。-Cancel で落とさずに Esc で取り消す。最後に必ずボタンを離し、カーソルを戻す
        （利用者が動かしていたら戻さない）。元と先がアプリの窓かを確かめる。押す位置と離す位置は、カーソルを置き直して乗った位置を測り、
        アプリの窓かを確かめてから、位置を含めた SendInput で押す・離す（途中で利用者がマウスを動かしても、ほかのアプリに落とさない。M4-253）。
        外なら、元へ戻して Esc で取り消してから離し、止める。途中の道もほかのアプリの窓の上を通らないように、元と先は同じ窓の中に取る。
    #>
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)][int[]]$From, [Parameter(Mandatory)][int[]]$To,
          [int]$Steps = 12, [int]$StepMs = 25, [int]$HoverMs = 300, [scriptblock]$OnHover, [switch]$Cancel)
    [void](Assert-AppWindowAt -Session $Session -X $From[0] -Y $From[1])
    [void](Assert-AppWindowAt -Session $Session -X $To[0] -Y $To[1])
    Assert-AppForeground -Session $Session
    $saved = New-Object MdxAppCheck.Win32+POINT
    [void][MdxAppCheck.Win32]::GetCursorPos([ref]$saved)
    $down = $false
    $last = @($From[0], $From[1])
    $sendEsc = {
        Assert-AppForeground -Session $Session
        [MdxAppCheck.RealInput]::KeyCombo([uint16[]]@(), [uint16]0x1B, $false)
        Start-Sleep -Milliseconds 100
    }
    try {
        $start = Get-RealInputPoint -Session $Session -X $From[0] -Y $From[1]
        $last = @($start.X, $start.Y)
        Start-Sleep -Milliseconds 60
        [MdxAppCheck.RealInput]::Button($start, [MdxAppCheck.RealInput]::LeftDown)
        $down = $true
        Start-Sleep -Milliseconds 60
        # 先に、ドラッグを始める距離を少し越える
        [void][MdxAppCheck.Win32]::SetCursorPos($From[0] + 8, $From[1] + 8)
        Start-Sleep -Milliseconds $StepMs
        for ($i = 1; $i -le $Steps; $i++) {
            $x = [int]($From[0] + ($To[0] - $From[0]) * $i / $Steps)
            $y = [int]($From[1] + ($To[1] - $From[1]) * $i / $Steps)
            [void][MdxAppCheck.Win32]::SetCursorPos($x, $y)
            $last = @($x, $y)
            Start-Sleep -Milliseconds $StepMs
        }
        Start-Sleep -Milliseconds $HoverMs
        if ($OnHover) { & $OnHover }
        if ($Cancel) { & $sendEsc }
        # 離す位置にカーソルを置き直して測り、アプリの窓かを確かめてから、位置を含めて離す（ほかのアプリに落とさない）
        $end = Get-RealInputPoint -Session $Session -X $To[0] -Y $To[1]
        $last = @($end.X, $end.Y)
        [MdxAppCheck.RealInput]::Button($end, [MdxAppCheck.RealInput]::LeftUp)
        $down = $false
        Start-Sleep -Milliseconds 100
    } finally {
        if ($down) {
            # 途中で失敗したら、ドラッグの元へ戻し、Esc で取り消してから、元の位置で離す。元に置けなければ（利用者がマウスを動かしている）、
            # 元へ置き直した直後に位置なしで離す（Esc が効かなかったときも、利用者の窓に落とさないように）
            [void][MdxAppCheck.Win32]::SetCursorPos($From[0], $From[1])
            $last = @($From[0], $From[1])
            Start-Sleep -Milliseconds 100
            try { & $sendEsc } catch { Write-Warning "Esc を送れなかった（取り消せていない。元の位置で離す）: $($_.Exception.Message)" }
            try {
                [MdxAppCheck.RealInput]::Button([MdxAppCheck.RealInput]::Locate($From[0], $From[1]), [MdxAppCheck.RealInput]::LeftUp)
            } catch {
                [void][MdxAppCheck.Win32]::SetCursorPos($From[0], $From[1])
                [MdxAppCheck.RealInput]::Release([MdxAppCheck.RealInput]::LeftUp)
            }
        }
        Restore-CursorIfUnmoved -Saved $saved -X $last[0] -Y $last[1]
    }
}

#endregion

#region キー・文字

$script:VirtualKeys = @{
    'Enter' = 0x0D; 'Esc' = 0x1B; 'Tab' = 0x09; 'Space' = 0x20; 'Back' = 0x08; 'Delete' = 0x2E; 'Insert' = 0x2D
    'Home' = 0x24; 'End' = 0x23; 'PageUp' = 0x21; 'PageDown' = 0x22
    'Left' = 0x25; 'Up' = 0x26; 'Right' = 0x27; 'Down' = 0x28; 'Apps' = 0x5D
    'Comma' = 0xBC  # Ctrl+Comma で設定を開く
    'Plus' = 0xBB; 'Minus' = 0xBD  # Ctrl+Plus・Ctrl+Minus でビューワ・プレビューを拡大・縮小する（OemPlus・OemMinus。M4-244）
}
$script:ExtendedKeys = @(0x2E, 0x2D, 0x24, 0x23, 0x21, 0x22, 0x25, 0x26, 0x27, 0x28, 0x5D)
$script:Modifiers = @{ 'Ctrl' = 0x11; 'Shift' = 0x10; 'Alt' = 0x12 }

function Get-VirtualKey([string]$Name) {
    if ($script:VirtualKeys.ContainsKey($Name)) { return [byte]$script:VirtualKeys[$Name] }
    if ($Name -match '^F([1-9]|1[0-9]|2[0-4])$') { return [byte](0x70 + [int]$Matches[1] - 1) }
    if ($Name -match '^[A-Za-z0-9]$') { return [byte][char]$Name.ToUpperInvariant() }
    throw "知らないキー: $Name（例: Ctrl+B、Shift+F10、Down、Enter、Esc、F2、A）"
}

function Set-AppForeground {
    <#
    .SYNOPSIS
        アプリの窓を前面に出す（起動したアプリなら効く）。キーを送る前に使う。UIA の SetFocus は WinForms では効かない。
        フォーカスを置く部品には、Send-PostedClick で空いた所をクリックし、Get-FocusedHandle で確かめる。
    #>
    param([Parameter(Mandatory)]$Session, $Handle)
    $hwnd = $Session.MainWindow
    if ($null -ne $Handle) { $hwnd = ConvertTo-Handle $Handle }
    [void][MdxAppCheck.Win32]::SetForegroundWindow($hwnd)
    Start-Sleep -Milliseconds 200
    Assert-AppForeground -Session $Session
}

function Assert-AppForeground {
    param([Parameter(Mandatory)]$Session)
    $foreground = [MdxAppCheck.Win32]::GetForegroundWindow()
    if ($foreground -eq [IntPtr]::Zero -or [MdxAppCheck.Win32]::ProcessOf($foreground) -ne $Session.Pid) {
        throw '前面の窓がアプリのものではない（画面のロック中か、ほかのアプリが前に出た）。キーは送らない'
    }
}

function Send-Keys {
    <#
    .SYNOPSIS
        本物のキーを送る。例: Send-Keys -Session $s -Keys 'Ctrl+B', 'Down', 'Enter'
        送る直前に、前面の窓がアプリのものかを確かめる（ほかのアプリに打たない）。1 つの組み合わせ（修飾キーを押す → キー → 修飾キーを離す）は
        1 回の SendInput で送るので、間に利用者のキー・クリックが入らない（M4-253）。メッセージで送る WM_KEYDOWN では Ctrl などが効かない。
    #>
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)][string[]]$Keys, [int]$DelayMs = 80)
    foreach ($combo in $Keys) {
        $parts = @($combo -split '\+')
        $mods = New-Object 'System.Collections.Generic.List[uint16]'
        if ($parts.Count -gt 1) {
            foreach ($part in $parts[0..($parts.Count - 2)]) {
                if (-not $script:Modifiers.ContainsKey($part)) { throw "知らない修飾キー: $part（Ctrl・Shift・Alt）" }
                $mods.Add([uint16]$script:Modifiers[$part])
            }
        }
        $vk = Get-VirtualKey $parts[-1]
        $extended = $script:ExtendedKeys -contains [int]$vk
        Assert-AppForeground -Session $Session
        try {
            [MdxAppCheck.RealInput]::KeyCombo($mods.ToArray(), [uint16]$vk, $extended)
        } catch {
            # 一部だけ入っていたら、修飾キーが押したまま残りうる
            Reset-InputState
            throw
        }
        Start-Sleep -Milliseconds $DelayMs
    }
}

function Send-PostedKey {
    <#
    .SYNOPSIS
        修飾キーのない 1 つのキー（Enter・Esc・F2・Down など。Send-Keys と同じ名前）を、部品へ WM_KEYDOWN・WM_KEYUP で送る（前面でなくても効く。フォームの
        ProcessCmdKey も通る。08 §3）。修飾キーが要るものは Send-Keys（本物のキー）で送る。
    #>
    param([Parameter(Mandatory)]$Handle, [Parameter(Mandatory)][string]$Key, [int]$Count = 1)
    $hwnd = ConvertTo-Handle $Handle
    Assert-AppHandle $hwnd
    $vk = Get-VirtualKey $Key
    for ($i = 0; $i -lt $Count; $i++) {
        [void][MdxAppCheck.Win32]::PostMessageW($hwnd, 0x0100, [IntPtr]$vk, [IntPtr]1)
        [void][MdxAppCheck.Win32]::PostMessageW($hwnd, 0x0101, [IntPtr]$vk, [IntPtr]([long]0xC0000001))
        Start-Sleep -Milliseconds 40
    }
}

function Send-PostedChars {
    <#
    .SYNOPSIS
        文字を WM_CHAR で 1 字ずつ送る（IME を通さない。日本語も届く）。IME の変換中の動きは確かめられないので、要るなら 07 §3 に積む。
    #>
    param([Parameter(Mandatory)]$Handle, [Parameter(Mandatory)][string]$Text, [int]$DelayMs = 10)
    $hwnd = ConvertTo-Handle $Handle
    Assert-AppHandle $hwnd
    foreach ($ch in $Text.ToCharArray()) {
        [void][MdxAppCheck.Win32]::PostMessageW($hwnd, 0x0102, [IntPtr][int]$ch, [IntPtr]1)
        if ($DelayMs -gt 0) { Start-Sleep -Milliseconds $DelayMs }
    }
}

function Send-WebViewChars {
    <#
    .SYNOPSIS
        本文（WebView2）の窓（Find-ChildWindow -Class 'Chrome_RenderWidgetHostHWND'。msedgewebview2 のプロセスのもの）に、文字を WM_CHAR で 1 字ずつ送る
        （IME を通さない。編集モードのランや足す入力欄に打つ）。いちばん上の祖先（GA_ROOT）が起動したアプリの窓のときだけ送る。Send-PostedChars は、
        アプリのプロセスの窓にしか送らない（08 §3。M4-232）。
    #>
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)]$Handle, [Parameter(Mandatory)][string]$Text, [int]$DelayMs = 15)
    $hwnd = ConvertTo-Handle $Handle
    if ($hwnd -eq [IntPtr]::Zero -or [MdxAppCheck.Win32]::ProcessOf([MdxAppCheck.Win32]::GetAncestor($hwnd, 2)) -ne $Session.Pid) {
        throw "窓 $hwnd のいちばん上の祖先は、起動したアプリの窓ではない（ほかのアプリに打たない）"
    }
    foreach ($ch in $Text.ToCharArray()) {
        [void][MdxAppCheck.Win32]::PostMessageW($hwnd, 0x0102, [IntPtr][int]$ch, [IntPtr]1)
        if ($DelayMs -gt 0) { Start-Sleep -Milliseconds $DelayMs }
    }
}

function Reset-InputState {
    <# .SYNOPSIS 押したままの修飾キーを離す（Invoke-AppCheck の後始末。マウスのボタンは Send-RealClick・Send-RealDrag が自分で離す）。 #>
    foreach ($m in @(0x11, 0x10, 0x12)) { [MdxAppCheck.Win32]::keybd_event([byte]$m, 0, 2, [UIntPtr]::Zero) }
}

#endregion

#region 部品（Win32）

function Set-ControlText {
    <#
    .SYNOPSIS
        EDIT などに WM_SETTEXT で文字を入れ（TextChanged が起きる）、読み戻して一致を確かめる。
        Leave を起こすには、別の部品（フォーカスを持てるもの）を Send-PostedClick でクリックする。
    #>
    param([Parameter(Mandatory)]$Handle, [Parameter(Mandatory)][AllowEmptyString()][string]$Text)
    $hwnd = ConvertTo-Handle $Handle
    Assert-AppHandle $hwnd
    [MdxAppCheck.Win32]::SetText($hwnd, $Text)
    $back = [MdxAppCheck.Win32]::GetText($hwnd)
    if ($back -ne $Text) { throw "文字が入らなかった（入れた '$Text'、読めた '$back'）" }
}

function Get-ControlText {
    param([Parameter(Mandatory)]$Handle)
    return [MdxAppCheck.Win32]::GetText((ConvertTo-Handle $Handle))
}

function Invoke-ButtonClick {
    <#
    .SYNOPSIS
        BUTTON に BM_CLICK を送る（Click が起きる。モーダルのダイアログの中でも効く。CheckBox・RadioButton も切り替わる）。
    #>
    param([Parameter(Mandatory)]$Handle)
    $hwnd = ConvertTo-Handle $Handle
    Assert-AppHandle $hwnd
    [void][MdxAppCheck.Win32]::PostMessageW($hwnd, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero)
}

function Send-DriveChange {
    <# .SYNOPSIS メインの窓に WM_DEVICECHANGE（DBT_DEVICEARRIVAL）を送り、サイドバーのドライブを並べ直させる（機器を挿さずに確かめる）。 #>
    param([Parameter(Mandatory)]$Session)
    Assert-AppHandle $Session.MainWindow
    [void][MdxAppCheck.Win32]::PostMessageW($Session.MainWindow, 0x0219, [IntPtr]0x8000, [IntPtr]::Zero)
}

function Get-ComboItems {
    <# .SYNOPSIS ComboBox の項目（CB_GETLBTEXT）。 #>
    param([Parameter(Mandatory)]$Handle)
    return [MdxAppCheck.Win32]::ComboItems((ConvertTo-Handle $Handle))
}

function Get-MsaaInfo {
    <#
    .SYNOPSIS
        MSAA で窓そのものの名前・値・役割・状態・位置を読む（AccItem）。WinForms の CheckBox・RadioButton の状態（BM_GETCHECK はいつも 0）や、UIA で名前のない
        Pane に使う。Checked は STATE_SYSTEM_CHECKED（0x10）、Expanded は 0x200、Collapsed は 0x400。
    #>
    param([Parameter(Mandatory)]$Handle)
    Initialize-Msaa
    return [MdxAppCheck.Acc]::Self((ConvertTo-Handle $Handle))
}

function Get-MsaaChildren {
    <#
    .SYNOPSIS
        MSAA で窓の子（ToolStrip の項目・ステータスバーの欄・タブ・一覧の行〔仮想モードでも〕・ツリーの開いている項目など）を、Max 個まで読む（AccItem の配列。
        Index は Invoke-MsaaChild に渡す番号、位置は画面の座標）。UIA では見えない、仮想モードの一覧の行も読める（08 §4）。
    #>
    param([Parameter(Mandatory)]$Handle, [int]$Max = 500)
    Initialize-Msaa
    return @([MdxAppCheck.Acc]::Children((ConvertTo-Handle $Handle), $Max))
}

function Invoke-MsaaChild {
    <#
    .SYNOPSIS
        MSAA で窓の子（Get-MsaaChildren の Index）の既定の動作をする（ToolStrip の項目は押す・ドロップダウンは開く、タブは選ぶ。前面でなくても効く）。
        モーダルのダイアログを開く項目には使わない（閉じるまで返らない。Send-PostedClickAtScreen で押す）。
    #>
    param([Parameter(Mandatory)]$Handle, [Parameter(Mandatory)][int]$Index)
    Initialize-Msaa
    $hwnd = ConvertTo-Handle $Handle
    Assert-AppHandle $hwnd
    [MdxAppCheck.Acc]::DoDefault($hwnd, $Index)
}

function Get-PopupMenuItems {
    <#
    .SYNOPSIS
        Win32 のポップアップのメニューの窓（クラス #32768。Get-AppWindow -Class '#32768'）の項目（MenuEntry: Text・Grayed・Checked・Hilited〔今選ばれている〕・SubMenu・画面の位置）。
        WinForms の ContextMenuStrip ではなく、OS 標準の右クリックメニューやタブ・ペインのメニューに使う。
    #>
    param([Parameter(Mandatory)]$Handle)
    $hwnd = ConvertTo-Handle $Handle
    Assert-AppHandle $hwnd
    return @([MdxAppCheck.Menus]::Items($hwnd))
}

function Get-WindowDpi {
    # 窓の DPI（モニターごと。96 が 100%）
    param([Parameter(Mandatory)]$Handle)
    return [int][MdxAppCheck.Menus]::GetDpiForWindow((ConvertTo-Handle $Handle))
}

function Set-WindowSize {
    # アプリの窓の大きさを替える（位置と重なりの順は替えない。SWP_NOMOVE・SWP_NOZORDER・SWP_NOACTIVATE）
    param([Parameter(Mandatory)]$Handle, [Parameter(Mandatory)][int]$Width, [Parameter(Mandatory)][int]$Height)
    $hwnd = ConvertTo-Handle $Handle
    Assert-AppHandle $hwnd
    [void][MdxAppCheck.Menus]::SetWindowPos($hwnd, [IntPtr]::Zero, 0, 0, $Width, $Height, 0x16)
}

function Get-WindowPixel {
    # 窓を画像にして（隠れていても撮れる）、窓の中の位置 (X, Y) の色を読む（System.Drawing.Color）
    param([Parameter(Mandatory)]$Handle, [int]$X, [int]$Y)
    Add-Type -AssemblyName System.Drawing
    $path = Join-Path ([IO.Path]::GetTempPath()) ('mdx-pixel-' + [guid]::NewGuid().ToString('N') + '.png')
    try {
        [void](Save-WindowImage -Handle (ConvertTo-Handle $Handle) -Path $path)
        $bitmap = New-Object Drawing.Bitmap($path)
        try { return $bitmap.GetPixel([math]::Min($X, $bitmap.Width - 1), [math]::Min($Y, $bitmap.Height - 1)) } finally { $bitmap.Dispose() }
    } finally { Remove-Item -LiteralPath $path -ErrorAction SilentlyContinue }
}

function Get-TreeViewInfo {
    <#
    .SYNOPSIS
        TreeView の行の高さ・項目の数・根・先頭に見えている行・選んでいる行（TVGN_CARET）のハンドル。どれもポインタを渡さないので、ほかのプロセスからでも安全。
        選択が動いたかは Caret を前後で比べる。TVM_GETCOUNT が返るまでの時間で、UI スレッドが塞がっている長さも測れる。
    #>
    param([Parameter(Mandatory)]$Handle)
    $hwnd = ConvertTo-Handle $Handle
    $send = { param($msg, $wp) [MdxAppCheck.Win32]::Send($hwnd, $msg, [IntPtr]$wp, [IntPtr]::Zero) }
    $root = & $send 0x110A 0
    $first = & $send 0x110A 5
    $origin = New-Object MdxAppCheck.Win32+POINT
    [void][MdxAppCheck.Win32]::ClientToScreen($hwnd, [ref]$origin)
    return [pscustomobject]@{
        ItemHeight   = [int](& $send 0x111C 0)
        Count        = [int](& $send 0x1105 0)
        Root         = $root
        FirstVisible = $first
        Caret        = (& $send 0x110A 9)
        Scrolled     = ($first -ne $root)
        ClientLeft   = $origin.X
        ClientTop    = $origin.Y
    }
}

function Get-ListViewInfo {
    <#
    .SYNOPSIS
        ListView の項目の数・選んでいる項目の番号（0 から）・先頭に見えている項目の番号。ポインタを渡さないメッセージだけを使う。
        一覧は仮想モードなので、UIA に項目が出ない。名前は画像で確かめるか、アプリのログ・保存データで確かめる。
    #>
    param([Parameter(Mandatory)]$Handle)
    $hwnd = ConvertTo-Handle $Handle
    $count = [int][MdxAppCheck.Win32]::Send($hwnd, 0x1004, [IntPtr]::Zero, [IntPtr]::Zero)
    $selected = @()
    $index = -1
    while ($true) {
        $index = [int][MdxAppCheck.Win32]::Send($hwnd, 0x100C, [IntPtr]$index, [IntPtr]2)
        if ($index -lt 0) { break }
        $selected += $index
    }
    return [pscustomobject]@{
        Count    = $count
        Selected = $selected
        TopIndex = [int][MdxAppCheck.Win32]::Send($hwnd, 0x1027, [IntPtr]::Zero, [IntPtr]::Zero)
    }
}

function Get-TreeRowPoint {
    <#
    .SYNOPSIS
        TreeView の、上から Index 番目（0 から）に見えている行の画面座標（行の高さから計算する）。スクロールしていたら止める。
        行は UIA にも MSAA の子にも出ないので、こうして本物のクリック（Send-RealClick）で選ぶか、Home・↓ のキーで選ぶ。
    #>
    param([Parameter(Mandatory)]$Handle, [Parameter(Mandatory)][int]$Index, [int]$X = 40)
    $info = Get-TreeViewInfo -Handle $Handle
    if ($info.Scrolled) { throw 'ツリーがスクロールしている（先頭に見えている行が根でない）。行の位置を計算できない' }
    return @(($info.ClientLeft + $X), ($info.ClientTop + $info.ItemHeight * $Index + [int]($info.ItemHeight / 2)))
}

#endregion

#region ダイアログ

function Test-FileDialog([IntPtr]$Handle) {
    foreach ($child in [MdxAppCheck.Win32]::Descendants($Handle)) {
        $cls = [MdxAppCheck.Win32]::ClassOf($child)
        if ($cls -eq 'ComboBoxEx32' -or $cls -eq 'DirectUIHWND') { return $true }
    }
    return $false
}

function Get-MessageBox {
    <#
    .SYNOPSIS
        アプリの、見えている #32770 のダイアログのうち、ファイルのダイアログでないもの（メッセージボックス・シェルの確かめ）。
    #>
    param([Parameter(Mandatory)]$Session, [string]$Title = '*')
    foreach ($hwnd in [MdxAppCheck.Win32]::TopLevelWindows($Session.Pid)) {
        if (-not [MdxAppCheck.Win32]::IsWindowVisible($hwnd)) { continue }
        if ([MdxAppCheck.Win32]::ClassOf($hwnd) -ne '#32770') { continue }
        if ([MdxAppCheck.Win32]::TitleOf($hwnd) -notlike $Title) { continue }
        if (Test-FileDialog $hwnd) { continue }
        $texts = @()
        $buttons = @()
        foreach ($child in [MdxAppCheck.Win32]::Descendants($hwnd)) {
            $cls = [MdxAppCheck.Win32]::ClassOf($child)
            if ($cls -eq 'Static') { $t = [MdxAppCheck.Win32]::TitleOf($child); if ($t) { $texts += $t } }
            if ($cls -eq 'Button') { $buttons += ('{0}={1}' -f [MdxAppCheck.Win32]::GetDlgCtrlID($child), [MdxAppCheck.Win32]::TitleOf($child)) }
        }
        [pscustomobject]@{ Handle = $hwnd; Title = [MdxAppCheck.Win32]::TitleOf($hwnd); Text = ($texts -join ' / '); Buttons = ($buttons -join ', ') }
    }
}

function Close-MessageBox {
    <#
    .SYNOPSIS
        メッセージボックスのボタンを BM_CLICK で押し、閉じたことを確かめる（閉じなければ止める）。
        ボタンの ID: OK=1、キャンセル=2、はい=6、いいえ=7。シェルの「ファイルの削除」の確かめは はい=6、いいえ=2（7 はない。
        WM_COMMAND で推測の ID を送ると、閉じても消えてしまうことがある）。ファイルのダイアログには使わない（Set-FileDialogPath）。
    #>
    param([Parameter(Mandatory)]$Session, [int]$ButtonId = 1, [string]$Title = '*', [int]$TimeoutSec = 5)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    $box = $null
    while ($null -eq $box -and (Get-Date) -lt $deadline) {
        $box = @(Get-MessageBox -Session $Session -Title $Title) | Select-Object -First 1
        if ($null -eq $box) { Start-Sleep -Milliseconds 200 }
    }
    if ($null -eq $box) { throw "メッセージボックス（題 '$Title'）が出ていない" }
    $button = [MdxAppCheck.Win32]::GetDlgItem($box.Handle, $ButtonId)
    if ($button -eq [IntPtr]::Zero -and $ButtonId -eq 1) { $button = [MdxAppCheck.Win32]::GetDlgItem($box.Handle, 2) }
    if ($button -eq [IntPtr]::Zero) { throw "ボタン $ButtonId がない（ボタン: $($box.Buttons)）" }
    [void][MdxAppCheck.Win32]::PostMessageW($button, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ([MdxAppCheck.Win32]::IsWindow($box.Handle) -and [MdxAppCheck.Win32]::IsWindowVisible($box.Handle) -and (Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 100
    }
    if ([MdxAppCheck.Win32]::IsWindow($box.Handle) -and [MdxAppCheck.Win32]::IsWindowVisible($box.Handle)) {
        throw "メッセージボックス（$($box.Title)）が閉じなかった"
    }
    return $box
}

function Set-FileDialogPath {
    <#
    .SYNOPSIS
        保存・開く・フォルダの選択のダイアログで、名前の欄（ID 1148 の ComboBoxEx32 の中の Edit。保存のダイアログでは ComboBox の中の ID 1001 の Edit）に
        確認用のフォルダの中のパスを入れ、読み戻して一致したら OK（ID 1）を押す。見つからない・一致しないときは、キャンセル（ID 2）を押して止める。
    .NOTES
        ダイアログはユーザーの OneDrive のドキュメントで開く。名前の欄を確かめずに OK を押すと、ユーザーのフォルダに書く（2026-12-04）。
        入れたパスがあるフォルダなら、保存せずにその中へ移るだけ。
    #>
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)][string]$Path, [int]$TimeoutSec = 10, [switch]$NoConfirm)
    $full = [IO.Path]::GetFullPath($Path)
    if (-not (Test-WorkspaceRemovable $Session.WorkDir) -or -not (Test-InsideWorkspace -Path $full -WorkDir $Session.WorkDir)) {
        throw "New-AppCheckWorkspace で作った確認用のフォルダの外のパスは入れない: $full"
    }
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    $dialog = [IntPtr]::Zero
    $edit = [IntPtr]::Zero
    while ($edit -eq [IntPtr]::Zero -and (Get-Date) -lt $deadline) {
        foreach ($hwnd in [MdxAppCheck.Win32]::TopLevelWindows($Session.Pid)) {
            if (-not [MdxAppCheck.Win32]::IsWindowVisible($hwnd) -or [MdxAppCheck.Win32]::ClassOf($hwnd) -ne '#32770') { continue }
            # ファイルのダイアログだけを見る（メッセージボックスなどほかの #32770 にキャンセルを送らない。要望のレビュー。M4-222）
            if (-not (Test-FileDialog $hwnd)) { continue }
            # 名前の欄が見つからなくても、キャンセルを押せるように覚える（M4-199a。見つからないまま止めると、モーダルのダイアログが残った）
            $dialog = $hwnd
            foreach ($child in [MdxAppCheck.Win32]::Descendants($hwnd)) {
                $class = [MdxAppCheck.Win32]::ClassOf($child)
                # 開く・フォルダの選択（と古い形の保存）: ComboBoxEx32（ID 1148）の中の Edit
                if ($class -eq 'ComboBoxEx32' -and [MdxAppCheck.Win32]::GetDlgCtrlID($child) -eq 1148) {
                    $inner = @([MdxAppCheck.Win32]::Descendants($child) | Where-Object { [MdxAppCheck.Win32]::ClassOf($_) -eq 'Edit' })
                    if ($inner.Count -gt 0) { $edit = $inner[0]; break }
                }
                # 保存（IFileSaveDialog）: DirectUIHWND の中の ComboBox の中の Edit（ID 1001。M4-199a で分かった）
                if ($class -eq 'Edit' -and [MdxAppCheck.Win32]::GetDlgCtrlID($child) -eq 1001 -and [MdxAppCheck.Win32]::IsWindowVisible($child) -and
                    [MdxAppCheck.Win32]::ClassOf([MdxAppCheck.Win32]::GetAncestor($child, 1)) -eq 'ComboBox') { $edit = $child; break }
            }
            if ($edit -ne [IntPtr]::Zero) { break }
        }
        if ($edit -eq [IntPtr]::Zero) { Start-Sleep -Milliseconds 200 }
    }
    $cancel = {
        param($why)
        if ($dialog -ne [IntPtr]::Zero) {
            $c = [MdxAppCheck.Win32]::GetDlgItem($dialog, 2)
            if ($c -ne [IntPtr]::Zero) { [void][MdxAppCheck.Win32]::PostMessageW($c, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) }
        }
        throw $why
    }
    if ($edit -eq [IntPtr]::Zero) { & $cancel 'ファイルのダイアログの名前の欄が見つからない（キャンセルして止めた。ダイアログが残っていれば Esc で閉じる）' }
    [MdxAppCheck.Win32]::SetText($edit, $full)
    $back = [MdxAppCheck.Win32]::GetText($edit)
    if ($back -ne $full) { & $cancel "名前の欄に入らなかった（読めた '$back'。キャンセルして止めた）" }
    if (-not $NoConfirm) {
        $ok = [MdxAppCheck.Win32]::GetDlgItem($dialog, 1)
        if ($ok -eq [IntPtr]::Zero) { & $cancel 'OK のボタンが見つからない（キャンセルして止めた）' }
        [void][MdxAppCheck.Win32]::PostMessageW($ok, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero)
    }
    return $dialog
}

#endregion

#region UIA

function Get-UiaElement {
    param([Parameter(Mandatory)]$Handle)
    Initialize-Uia
    return [Windows.Automation.AutomationElement]::FromHandle((ConvertTo-Handle $Handle))
}

function Find-UiaElement {
    <#
    .SYNOPSIS
        UIA で子孫を探す（名前・ControlType・AutomationId）。-Root は窓のハンドルか AutomationElement。
        Show(owner) で開いたフォームは、デスクトップの子ではなく、持ち主の窓の子として出る。
        WinForms の独自の部品は名前のない Pane になる（MSAA の Get-MsaaInfo で読む）。ContextMenuStrip の FindAll は隠れた項目も返す。
    #>
    param([Parameter(Mandatory)]$Root, [string]$Name, [string]$ControlType, [string]$AutomationId, [switch]$All)
    Initialize-Uia
    $element = $Root
    if ($Root -isnot [Windows.Automation.AutomationElement]) { $element = Get-UiaElement $Root }
    $conditions = New-Object 'System.Collections.Generic.List[System.Windows.Automation.Condition]'
    if ($Name) { $conditions.Add((New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, $Name))) }
    if ($AutomationId) { $conditions.Add((New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty, $AutomationId))) }
    if ($ControlType) {
        $field = [Windows.Automation.ControlType].GetField($ControlType)
        if ($null -eq $field) { throw "知らない ControlType: $ControlType（Button・TabItem・MenuItem・ToolBar・ListItem・Edit など）" }
        $type = $field.GetValue($null)
        $conditions.Add((New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty, $type)))
    }
    $condition = [Windows.Automation.Condition]::TrueCondition
    if ($conditions.Count -eq 1) { $condition = $conditions[0] }
    if ($conditions.Count -gt 1) { $condition = [Windows.Automation.AndCondition]::new($conditions.ToArray()) }
    if ($All) { return @($element.FindAll([Windows.Automation.TreeScope]::Descendants, $condition)) }
    return $element.FindFirst([Windows.Automation.TreeScope]::Descendants, $condition)
}

function Get-UiaCenter {
    <# .SYNOPSIS UIA の要素の中央の画面座標。 #>
    param([Parameter(Mandatory)]$Element)
    $r = $Element.Current.BoundingRectangle
    if ($r.IsEmpty) { throw "要素が画面に出ていない: $($Element.Current.Name)" }
    return @([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2))
}

function Select-UiaTab {
    <#
    .SYNOPSIS
        TabControl のページを UIA（SelectionItemPattern）で選ぶ。TCM_GETITEMRECT などをほかのプロセスへ送るとアプリが落ちる。
    #>
    param([Parameter(Mandatory)]$Root, [Parameter(Mandatory)][string]$Name)
    $tab = Find-UiaElement -Root $Root -Name $Name -ControlType TabItem
    if ($null -eq $tab) { throw "タブ '$Name' がない" }
    $tab.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
}

function Get-UiaSelectedNames {
    <# .SYNOPSIS リストで選んでいる項目の名前（UIA。仮想モードの一覧〔エクスプローラの一覧〕は項目が出ないので Get-ListViewInfo を使う。LVM_GETITEMTEXT はポインタを渡すので、ほかのプロセスからは使わない）。 #>
    param([Parameter(Mandatory)]$Handle)
    $items = Find-UiaElement -Root $Handle -ControlType ListItem -All
    foreach ($item in $items) {
        $pattern = $null
        if ($item.TryGetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern, [ref]$pattern) -and $pattern.Current.IsSelected) {
            $item.Current.Name
        }
    }
}

#endregion

#region ログ・保存データ・偽の外部エディタ

function Get-AppLog {
    <#
    .SYNOPSIS
        確認用の保存先のログ（logs\yyyy-MM-dd.log）の行。-Pattern は部分一致（「表示した」はフォルダとプレビューの両方に当たるので、
        「プレビュー: 表示した」のように具体的に書く）。
    #>
    param([Parameter(Mandatory)]$Session, [string]$Pattern)
    if (-not (Test-Path -LiteralPath $Session.LogsDir)) { return @() }
    $lines = foreach ($file in (Get-ChildItem -LiteralPath $Session.LogsDir -Filter '????-??-??.log' | Sort-Object Name)) {
        $stream = [IO.File]::Open($file.FullName, 'Open', 'Read', 'ReadWrite, Delete')
        try {
            $reader = New-Object IO.StreamReader($stream, [Text.Encoding]::UTF8)
            while ($null -ne ($line = $reader.ReadLine())) { $line }
        } finally { $stream.Dispose() }
    }
    if ($Pattern) { return @($lines | Where-Object { $_.Contains($Pattern) }) }
    return @($lines)
}

function Wait-AppLog {
    <# .SYNOPSIS ログに Pattern を含む行が、Skip 行目より後に出るまで待つ（Skip は前に数えた行の数）。 #>
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)][string]$Pattern, [int]$Skip = 0, [int]$TimeoutSec = 15)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        $found = @(Get-AppLog -Session $Session -Pattern $Pattern)
        if ($found.Count -gt $Skip) { return $found[$Skip..($found.Count - 1)] }
        Start-Sleep -Milliseconds 200
    }
    throw "ログに '$Pattern' が $TimeoutSec 秒で出なかった"
}

$script:SqliteReader = @'
import json, pathlib, sqlite3, sys
con = sqlite3.connect(pathlib.Path(sys.argv[1]).as_uri() + '?mode=ro', uri=True)
con.row_factory = sqlite3.Row
print(json.dumps([dict(r) for r in con.execute(sys.argv[2])], ensure_ascii=False, default=str))
'@

function Invoke-AppDbQuery {
    <#
    .SYNOPSIS
        確認用の保存先の SQLite（既定は app.db）を読み取り専用で引く（Python の sqlite3）。
        主な表: pin（alias）、pin_group（name）、recent（path, used_at）、usage（path, use_count）。
    #>
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)][string]$Query, [string]$Database = 'app.db')
    $db = Join-Path $Session.DataDir $Database
    if (-not (Test-Path -LiteralPath $db)) { throw "データベースがない: $db" }
    $saved = [Console]::OutputEncoding
    try {
        [Console]::OutputEncoding = New-Object Text.UTF8Encoding($false)
        $json = & python -I -X utf8 -c $script:SqliteReader $db $Query
        if ($LASTEXITCODE -ne 0) { throw "python が失敗した（終了コード $LASTEXITCODE）" }
    } finally { [Console]::OutputEncoding = $saved }
    # Windows PowerShell 5.1 の ConvertFrom-Json は JSON の配列を展開しないので、変数に受けてから 1 行ずつ出す
    # 受けるときは @(Invoke-AppDbQuery ...) で包む（0 行・1 行でも配列になる）
    $parsed = ConvertFrom-Json -InputObject ($json -join "`n")
    foreach ($row in $parsed) { $row }
}

function New-FakeEditor {
    <#
    .SYNOPSIS
        渡された引数をログに足すだけの exe を作る（外部エディタ・VS Code の代わり。ユーザーのアプリを開かない）。
        設定に入れるには: Set-WorkspaceSetting -Workspace $ws -Name ExternalApps -Value @{ EditorPath = $editor.Exe }
    #>
    param([Parameter(Mandatory)]$Workspace, [string]$Name = 'fake-editor')
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe がない: $csc" }
    $dir = Join-Path $Workspace.WorkDir 'tools'
    [void][IO.Directory]::CreateDirectory($dir)
    $source = Join-Path $dir "$Name.cs"
    $exe = Join-Path $dir "$Name.exe"
    $code = @'
using System;
using System.IO;
static class FakeEditor
{
    static void Main(string[] args)
    {
        string log = Path.ChangeExtension(typeof(FakeEditor).Assembly.Location, ".log");
        File.AppendAllText(log, DateTime.Now.ToString("HH:mm:ss.fff") + "\t" + string.Join("\t", args) + Environment.NewLine);
    }
}
'@
    [IO.File]::WriteAllText($source, $code, (New-Object Text.UTF8Encoding($false)))
    $result = & $csc /nologo /target:winexe "/out:$exe" $source 2>&1
    if ($LASTEXITCODE -ne 0) { throw "偽の外部エディタを作れなかった: $result" }
    return [pscustomobject]@{ Exe = $exe; Log = [IO.Path]::ChangeExtension($exe, '.log') }
}

#endregion

Export-ModuleMember -Function @(
    'New-AppCheckWorkspace', 'Set-WorkspaceSetting', 'Start-AppCheck', 'Stop-AppCheck', 'Invoke-AppCheck', 'Invoke-SecondLaunch', 'Assert-SafeToOpen', 'Get-CheckScreen',
    'Get-AppWindow', 'Wait-AppWindow', 'Find-ChildWindow', 'Get-FocusedHandle',
    'Save-WindowImage', 'Save-ScreenImage',
    'Send-PostedClick', 'Send-PostedClickAtScreen', 'Send-RealClick', 'Send-RealDrag', 'Test-RealInputReady',
    'Set-AppForeground', 'Send-Keys', 'Send-PostedKey', 'Send-PostedChars', 'Send-WebViewChars',
    'Set-ControlText', 'Get-ControlText', 'Invoke-ButtonClick', 'Send-DriveChange', 'Get-ComboItems', 'Get-MsaaInfo', 'Get-MsaaChildren', 'Invoke-MsaaChild', 'Get-PopupMenuItems',
    'Get-WindowDpi', 'Set-WindowSize', 'Get-WindowPixel', 'Get-TreeViewInfo', 'Get-TreeRowPoint', 'Get-ListViewInfo',
    'Get-MessageBox', 'Close-MessageBox', 'Set-FileDialogPath', 'Test-UserClipboardRestorable', 'Set-CheckClipboardText',
    'Get-UiaElement', 'Find-UiaElement', 'Get-UiaCenter', 'Select-UiaTab', 'Get-UiaSelectedNames',
    'Get-AppLog', 'Wait-AppLog', 'Invoke-AppDbQuery', 'New-FakeEditor',
    'Remove-StaleAppCheckWorkspace'
)
