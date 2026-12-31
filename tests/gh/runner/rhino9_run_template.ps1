$p = Start-Process -FilePath 'C:\Program Files\Rhino 9\System\Rhino.exe' -ArgumentList '/nosplash',"/runscript=`"-_RunPythonScript $env:LOCALAPPDATA\asll_tests\plate_mod_test.py`"" -PassThru
"rhino pid $($p.Id)"
$res = "$env:LOCALAPPDATA\asll_tests\gh_pmod_result.txt"
for ($i=0; $i -lt 90; $i++) { Start-Sleep -Seconds 2; if ((Test-Path $res) -and ((Get-Content $res -Raw) -cmatch '(?m)^(DONE|EXCEPTION)')) { break } }
if (Test-Path $res) { Get-Content $res } else { 'NO RESULT FILE' }
Stop-Process -Id $p.Id -Force -EA SilentlyContinue
