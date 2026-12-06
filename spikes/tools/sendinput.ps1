# Send a sequence of keyboard / mouse actions to a process's main WinForms window (for UI checks).
# Coordinates are window-relative physical pixels. The window is moved to (100,100) first.
# Usage:
#   -ProcessId 123 -Actions "click:600,400;keys:Ctrl+P;keys:F5;xbutton:1@600,400;wheel:1@600,400;wait:500"
#   rclick:600,400 right-clicks. vk:19 sends one virtual key by its hex code (e.g. 19 = VK_KANJI, the IME on/off key).
# Safety: aborts unless the target window is foreground and is the window under the cursor.
param(
    [Parameter(Mandatory = $true)][int]$ProcessId,
    [Parameter(Mandatory = $true)][string]$Actions,
    [int]$DelayMs = 400
)
$ErrorActionPreference = "Stop"
if (-not ("SendIn" -as [type])) {
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class SendIn {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Explicit)] public struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public INPUTUNION u; }
    [DllImport("user32.dll", SetLastError=true)] public static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int n);
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
    public static IntPtr FindFormWindow(uint pid) {
        IntPtr best = IntPtr.Zero; long bestArea = 0;
        EnumWindows((h, l) => {
            uint p; GetWindowThreadProcessId(h, out p);
            if (p != pid || !IsWindowVisible(h)) return true;
            var sb = new System.Text.StringBuilder(256); GetClassName(h, sb, 256);
            if (!sb.ToString().StartsWith("WindowsForms10.Window")) return true;
            RECT r; GetWindowRect(h, out r);
            long area = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
            if (area > bestArea) { bestArea = area; best = h; }
            return true;
        }, IntPtr.Zero);
        return best;
    }
    public static void Key(ushort vk, bool up) {
        INPUT[] a = new INPUT[1]; a[0].type = 1; a[0].u.ki.wVk = vk; a[0].u.ki.dwFlags = up ? 2u : 0u;
        SendInput(1, a, Marshal.SizeOf(typeof(INPUT)));
    }
    public static void Mouse(uint flags, uint data) {
        INPUT[] a = new INPUT[1]; a[0].type = 0; a[0].u.mi.dwFlags = flags; a[0].u.mi.mouseData = data;
        SendInput(1, a, Marshal.SizeOf(typeof(INPUT)));
    }
}
"@
}
[void][SendIn]::SetThreadDpiAwarenessContext([IntPtr]::new(-4))
$h = [SendIn]::FindFormWindow([uint32]$ProcessId)
if ($h -eq [IntPtr]::Zero) { throw "no visible form window for pid $ProcessId" }
# The default position cascades on each launch and may leave the screen; move it (size unchanged).
[void][SendIn]::SetWindowPos($h, [IntPtr]::Zero, 100, 100, 0, 0, 0x0001 -bor 0x0004)
if ([SendIn]::GetForegroundWindow() -ne $h) {
    # Pressing Alt lets a background process call SetForegroundWindow. Only when needed:
    # if our own form is already foreground, Alt would put it into menu mode and swallow the next input.
    [SendIn]::keybd_event(0x12, 0, 0, [UIntPtr]::Zero); [SendIn]::keybd_event(0x12, 0, 2, [UIntPtr]::Zero)
    [void][SendIn]::SetForegroundWindow($h)
    Start-Sleep -Milliseconds 300
}
if ([SendIn]::GetForegroundWindow() -ne $h) { throw "target window is not foreground; input aborted" }
$r = New-Object SendIn+RECT
[void][SendIn]::GetWindowRect($h, [ref]$r)
$saved = New-Object SendIn+POINT
[void][SendIn]::GetCursorPos([ref]$saved)

function Move-To([string]$at) {
    $xy = $at -split ','
    [void][SendIn]::SetCursorPos($r.Left + [int]$xy[0], $r.Top + [int]$xy[1]); Start-Sleep -Milliseconds 100
    # The WebView2 child window belongs to msedgewebview2.exe, so compare the top-level ancestor.
    $cp = New-Object SendIn+POINT; [void][SendIn]::GetCursorPos([ref]$cp)
    $root = [SendIn]::GetAncestor([SendIn]::WindowFromPoint($cp), 2)
    if ($root -ne $h) { throw "window under cursor is not the target window at $($cp.X),$($cp.Y); input aborted" }
}

$vk = @{ Ctrl = 0x11; Alt = 0x12; Shift = 0x10; Left = 0x25; Right = 0x27; Up = 0x26; Down = 0x28; F5 = 0x74; F3 = 0x72; F10 = 0x79; Escape = 0x1B; Enter = 0x0D; Tab = 0x09; Back = 0x08; Delete = 0x2E; Home = 0x24; End = 0x23; Plus = 0xBB; Minus = 0xBD }
try {
    foreach ($action in ($Actions -split ';' | Where-Object { $_ })) {
        $kind, $arg = $action -split ':', 2
        switch ($kind) {
            "click" { Move-To $arg; [SendIn]::Mouse(0x0002, 0); [SendIn]::Mouse(0x0004, 0) }
            "rclick" { Move-To $arg; [SendIn]::Mouse(0x0008, 0); [SendIn]::Mouse(0x0010, 0) }
            "keys" {
                $codes = foreach ($k in ($arg -split '\+')) { if ($vk.ContainsKey($k)) { [uint16]$vk[$k] } elseif ($k.Length -eq 1) { [uint16][char]$k.ToUpperInvariant() } else { throw "unknown key $k" } }
                foreach ($c in $codes) { [SendIn]::Key($c, $false) }
                [array]::Reverse($codes)
                foreach ($c in $codes) { [SendIn]::Key($c, $true) }
            }
            "xbutton" {
                $n, $at = $arg -split '@'; Move-To $at
                [SendIn]::Mouse(0x0080, [uint32]$n); [SendIn]::Mouse(0x0100, [uint32]$n)
            }
            "wheel" {
                $n, $at = $arg -split '@'; Move-To $at
                [SendIn]::Key(0x11, $false)
                [SendIn]::Mouse(0x0800, [BitConverter]::ToUInt32([BitConverter]::GetBytes([int](120 * [int]$n)), 0))
                [SendIn]::Key(0x11, $true)
            }
            "vk" { $c = [uint16][Convert]::ToInt32($arg, 16); [SendIn]::Key($c, $false); [SendIn]::Key($c, $true) }
            "wait" { Start-Sleep -Milliseconds ([int]$arg) }
            default { throw "unknown action $kind" }
        }
        Start-Sleep -Milliseconds $DelayMs
    }
} finally {
    [void][SendIn]::SetCursorPos($saved.X, $saved.Y)
}
"sent"
