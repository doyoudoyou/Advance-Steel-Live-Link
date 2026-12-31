# Start Rhino 8 (or -Rhino 9) with Grasshopper showing the given canvas, so the user checks the right file. Prints the Rhino PID.
# -Model opens a .3dm first (e.g. a canvas that reads Rhino blocks).
param([Parameter(Mandatory)][string]$Canvas, [ValidateSet(8, 9)][int]$Rhino = 8, [string]$Model = '')
if (-not (Test-Path $Canvas)) { throw "canvas not found: $Canvas" }
$env:ASLL_CANVAS = (Resolve-Path $Canvas).Path
$res = Join-Path $env:LOCALAPPDATA 'asll_tests\open_canvas.txt'; Remove-Item $res -EA SilentlyContinue
$py = Join-Path $PSScriptRoot 'open_canvas.py'
$p = Start-Process "C:\Program Files\Rhino $Rhino\System\Rhino.exe" -ArgumentList (@('/nosplash', "/runscript=`"-_RunPythonScript $py`"") + $(if ($Model) { @("`"$((Resolve-Path $Model).Path)`"") } else { @() })) -PassThru
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$ignore = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, 'Ignore Recovery File')
for ($i = 0; $i -lt 90; $i++) {
    Start-Sleep 2; if (Test-Path $res) { break }
    # Rhino's "Last Chance Recovery" prompt (left by killed test sessions) blocks the startup script: dismiss it.
    $b = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Children, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $p.Id)))
    if ($b) { $btn = $b.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $ignore); if ($btn) { $btn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); 'dismissed Rhino recovery prompt' } }
}
"pid $($p.Id)"; if (Test-Path $res) { Get-Content $res } else { 'open_canvas: no result (timeout)' }
