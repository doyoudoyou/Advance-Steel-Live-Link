param([int]$AsPid, [int]$Seconds = 30)
# Press "Load Once" on any AS "Security - Unsigned Executable File" dialog (e.g. another autoloaded plug-in, which
# blocks the AS main thread before NETLOAD of the server). Win32 only: a UIAutomation Descendants search of the whole
# AS window can hang. ASCII only (PowerShell 5 reads BOM-less files as ANSI). Set ASLL_LO_DEBUG=1 to list windows.
Add-Type @"
using System; using System.Text; using System.Runtime.InteropServices; using System.Collections.Generic;
public static class LO {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p, EnumProc f, IntPtr l);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
  static string T(IntPtr h) { var s = new StringBuilder(256); GetWindowText(h, s, 256); return s.ToString(); }
  public static string List(uint pid) {
    var sb = new StringBuilder();
    EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h)) sb.Append("[" + T(h) + "] "); return true; }, IntPtr.Zero);
    return sb.ToString();
  }
  public static int Click(uint pid) {
    int n = 0; var dlgs = new List<IntPtr>();
    EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h) && T(h).StartsWith("Security")) dlgs.Add(h); return true; }, IntPtr.Zero);
    foreach (var d in dlgs) {
      IntPtr btn = IntPtr.Zero;
      EnumChildWindows(d, (h, l) => { if (T(h).Replace("&", "") == "Load Once") { btn = h; return false; } return true; }, IntPtr.Zero);
      if (btn != IntPtr.Zero) { SendMessage(btn, 0x00F5, IntPtr.Zero, IntPtr.Zero); n++; }
    }
    return n;
  }
}
"@
for ($i = 0; $i -lt $Seconds; $i++) {
  if (-not (Get-Process -Id $AsPid -EA SilentlyContinue)) { exit 0 }
  $n = [LO]::Click([uint32]$AsPid); if ($n -gt 0) { "clicked $n after $i s" }
  if ($env:ASLL_LO_DEBUG) { "windows: " + [LO]::List([uint32]$AsPid) }
  Start-Sleep 1
}
