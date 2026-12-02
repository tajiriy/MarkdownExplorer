# Capture the main window of a process to a PNG (for UI checks).
# Usage: pwsh -File capture-window.ps1 -ProcessId <pid> -OutFile <png> [-Foreground]
param(
    [Parameter(Mandatory = $true)][int]$ProcessId,
    [Parameter(Mandatory = $true)][string]$OutFile,
    [switch]$Foreground
)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
if (-not ("CapWin" -as [type])) {
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class CapWin {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);
}
"@
}
[void][CapWin]::SetThreadDpiAwarenessContext([IntPtr]::new(-4))  # per-monitor v2
$p = Get-Process -Id $ProcessId
$h = $p.MainWindowHandle
if ($h -eq [IntPtr]::Zero) { throw "process $ProcessId has no main window" }
if ($Foreground) { [void][CapWin]::ShowWindow($h, 9); [void][CapWin]::SetForegroundWindow($h); Start-Sleep -Milliseconds 400 }
$r = New-Object CapWin+RECT
[void][CapWin]::GetWindowRect($h, [ref]$r)
$w = $r.Right - $r.Left; $hh = $r.Bottom - $r.Top
$bmp = New-Object System.Drawing.Bitmap $w, $hh
$g = [System.Drawing.Graphics]::FromImage($bmp)
if ($Foreground) {
    $g.CopyFromScreen($r.Left, $r.Top, 0, 0, $bmp.Size)
} else {
    $hdc = $g.GetHdc()
    [void][CapWin]::PrintWindow($h, $hdc, 2)  # PW_RENDERFULLCONTENT
    $g.ReleaseHdc($hdc)
}
$g.Dispose()
$bmp.Save($OutFile, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
Write-Output "saved $OutFile ($w x $hh)"
