param([string]$Method, [string]$Params = '{}')
$i = Get-Content (Join-Path $env:TEMP 'asll_pipe.json') | ConvertFrom-Json
$c = New-Object System.IO.Pipes.NamedPipeClientStream('.', $i.pipe, [System.IO.Pipes.PipeDirection]::InOut)
$c.Connect(3000)
$r = New-Object System.IO.StreamReader($c); $w = New-Object System.IO.StreamWriter($c); $w.AutoFlush = $true
$w.WriteLine('{"jsonrpc":"2.0","id":1,"method":"' + $Method + '","params":' + $Params + '}')
$r.ReadLine()
$c.Dispose()
