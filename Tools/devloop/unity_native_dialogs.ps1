# Lists (and optionally answers) Unity's native Win32 dialogs (class #32770, e.g. "Scene(s) Have Been Modified"),
# which UI Automation in unity_dialogs.ps1 does not always see.
#   powershell -NoProfile -File Tools/devloop/unity_native_dialogs.ps1                -> list dialogs and their buttons
#   powershell -NoProfile -File Tools/devloop/unity_native_dialogs.ps1 -Click "Save"  -> press the button whose text is exactly "Save" (ignoring the & accelerator)
param([string]$Click = "")

Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
using System.Collections.Generic;
public static class UnityNativeDialogs
{
    public delegate bool WindowCallback(IntPtr handle, IntPtr parameter);
    [DllImport("user32.dll")] static extern bool EnumWindows(WindowCallback callback, IntPtr parameter);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, WindowCallback callback, IntPtr parameter);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr handle, StringBuilder text, int capacity);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr handle, StringBuilder text, int capacity);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr handle);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern int GetDlgCtrlID(IntPtr handle);
    const uint CommandMessage = 0x0111;

    static string TextOf(IntPtr handle) { StringBuilder text = new StringBuilder(512); GetWindowText(handle, text, 512); return text.ToString(); }
    static string ClassOf(IntPtr handle) { StringBuilder text = new StringBuilder(256); GetClassName(handle, text, 256); return text.ToString(); }

    public static List<string> ListAndClick(uint processId, string buttonToClick)
    {
        List<string> report = new List<string>();
        EnumWindows(delegate(IntPtr handle, IntPtr parameter)
        {
            uint ownerProcessId;
            GetWindowThreadProcessId(handle, out ownerProcessId);
            if (ownerProcessId != processId || !IsWindowVisible(handle) || ClassOf(handle) != "#32770") return true;
            report.Add("DIALOG: " + TextOf(handle));
            EnumChildWindows(handle, delegate(IntPtr child, IntPtr childParameter)
            {
                string childClass = ClassOf(child);
                string childText = TextOf(child);
                if (childClass == "Button")
                {
                    report.Add("  button: " + childText);
                    if (buttonToClick.Length > 0 && childText.Replace("&", "") == buttonToClick)
                    {
                        // WM_COMMAND to the dialog itself: BM_CLICK is ignored while the dialog is not the active window.
                        PostMessage(handle, CommandMessage, (IntPtr)GetDlgCtrlID(child), child);
                        report.Add("  CLICKED: " + childText);
                    }
                }
                else if (childText.Length > 0) report.Add("  text: " + childText);
                return true;
            }, IntPtr.Zero);
            return true;
        }, IntPtr.Zero);
        return report;
    }
}
"@

$unityProcesses = Get-Process -Name Unity -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 }
if (-not $unityProcesses) { "NO UNITY"; exit 2 }
$found = $false
foreach ($unityProcess in $unityProcesses) {
    foreach ($line in [UnityNativeDialogs]::ListAndClick([uint32]$unityProcess.Id, $Click)) { $found = $true; $line }
}
if (-not $found) { "NO DIALOG" }
exit 0
