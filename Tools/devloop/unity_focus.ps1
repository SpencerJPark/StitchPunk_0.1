# DO NOT USE IN NORMAL WORK. Pulling Unity to the front interrupts the owner (it also taps Alt into whatever they are typing).
# Since 2026-12-07 nothing needs focus: run BackgroundEditorPump.KeepAwakeForMinutes(n) through execute_code and the Editor
# ticks, repaints and runs delayCall in the background; Tools/devloop/unity_capture.ps1 captures its windows from behind.
# This script now does nothing unless -Force is given, and -Force is only for a case the owner has agreed to.
#   powershell -NoProfile -File Tools/devloop/unity_focus.ps1 -Force
param([switch]$Force)
if (-not $Force) {
    "NOT FOCUSED: focusing Unity interrupts the owner. Use BackgroundEditorPump.KeepAwakeForMinutes(30) (execute_code) and Tools/devloop/unity_capture.ps1 instead."
    exit 3
}
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class UnityWindowFocus
{
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr windowHandle);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr windowHandle, int showCommand);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr windowHandle);
    [DllImport("user32.dll")] public static extern void keybd_event(byte virtualKey, byte scanCode, uint flags, UIntPtr extraInfo);
}
"@
$unityProcess = Get-Process -Name Unity -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
if (-not $unityProcess) { "NO UNITY"; exit 2 }
$windowHandle = $unityProcess.MainWindowHandle
if ([UnityWindowFocus]::IsIconic($windowHandle)) { [void][UnityWindowFocus]::ShowWindow($windowHandle, 9) }
# Windows refuses SetForegroundWindow from a background process unless a key event came first; a lone Alt tap satisfies it.
[UnityWindowFocus]::keybd_event(0x12, 0, 0, [UIntPtr]::Zero)
[UnityWindowFocus]::keybd_event(0x12, 0, 2, [UIntPtr]::Zero)
if ([UnityWindowFocus]::SetForegroundWindow($windowHandle)) { "FOCUSED" } else { "FOCUS REFUSED" }
