# Captures the Unity Editor's windows to PNG WITHOUT giving Unity focus: works while it sits behind other windows.
# (It cannot capture a minimised window; it restores one without activating it.)
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools/devloop/unity_capture.ps1 -OutFolder <folder> [-Prefix name] [-TitleLike "DOTS*"]
# Writes <Prefix>_<n>.png per visible top-level Unity window (the main window first, floating windows after) and prints one line each.
# Pair with BackgroundEditorPump.KeepAwakeForMinutes(n) so the windows have repainted before the capture.
param(
    [Parameter(Mandatory = $true)][string]$OutFolder,
    [string]$Prefix = "unity_window",
    [string]$TitleLike = "*"
)
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public static class UnityWindowCapture
{
    public delegate bool EnumWindowsCallback(IntPtr windowHandle, IntPtr lParam);
    [StructLayout(LayoutKind.Sequential)] public struct WindowRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr windowHandle, out uint processId);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr windowHandle);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr windowHandle);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr windowHandle, int showCommand);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr windowHandle, out WindowRect rect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr windowHandle, StringBuilder text, int maxCount);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr windowHandle, IntPtr deviceContext, uint flags);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    public static List<IntPtr> VisibleWindowsOfProcess(uint wantedProcessId)
    {
        List<IntPtr> handles = new List<IntPtr>();
        EnumWindows(delegate (IntPtr windowHandle, IntPtr lParam)
        {
            uint processId;
            GetWindowThreadProcessId(windowHandle, out processId);
            if (processId == wantedProcessId && IsWindowVisible(windowHandle)) handles.Add(windowHandle);
            return true;
        }, IntPtr.Zero);
        return handles;
    }
}
"@
[void][UnityWindowCapture]::SetProcessDPIAware()
$unityProcess = Get-Process -Name Unity -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
if (-not $unityProcess) { "NO UNITY"; exit 2 }
New-Item -ItemType Directory -Force $OutFolder | Out-Null

$windowHandles = [UnityWindowCapture]::VisibleWindowsOfProcess([uint32]$unityProcess.Id)
$orderedHandles = @($unityProcess.MainWindowHandle) + @($windowHandles | Where-Object { $_ -ne $unityProcess.MainWindowHandle })
$captureIndex = 0
foreach ($windowHandle in $orderedHandles) {
    $titleBuilder = New-Object System.Text.StringBuilder 512
    [void][UnityWindowCapture]::GetWindowText($windowHandle, $titleBuilder, 512)
    $title = $titleBuilder.ToString()
    if ($title -notlike $TitleLike) { continue }
    # 4 = SW_SHOWNOACTIVATE: restores a minimised window behind whatever the owner is using.
    if ([UnityWindowCapture]::IsIconic($windowHandle)) { [void][UnityWindowCapture]::ShowWindow($windowHandle, 4); Start-Sleep -Milliseconds 500 }
    $rect = New-Object UnityWindowCapture+WindowRect
    [void][UnityWindowCapture]::GetWindowRect($windowHandle, [ref]$rect)
    $width = $rect.Right - $rect.Left
    $height = $rect.Bottom - $rect.Top
    if ($width -lt 50 -or $height -lt 50) { continue }
    $bitmap = New-Object System.Drawing.Bitmap $width, $height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $deviceContext = $graphics.GetHdc()
    # 2 = PW_RENDERFULLCONTENT: asks the compositor for the window's own pixels, so what covers it does not matter.
    $printed = [UnityWindowCapture]::PrintWindow($windowHandle, $deviceContext, 2)
    $graphics.ReleaseHdc($deviceContext)
    $graphics.Dispose()
    $path = Join-Path $OutFolder ($Prefix + "_" + $captureIndex + ".png")
    $bitmap.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
    "$path  ${width}x${height}  printed=$printed  '$title'"
    $captureIndex++
}
if ($captureIndex -eq 0) { "NO WINDOW MATCHED '$TitleLike'"; exit 1 }
