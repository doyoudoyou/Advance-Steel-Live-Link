param([string]$Scr,[string]$Dwg)
# Start-Process joins -ArgumentList with spaces without quoting, so a path with a space ("My Model.dwg")
# was split and AS reported the drawing missing. Quote both paths.
$p = Start-Process 'C:\Program Files\Autodesk\AutoCAD 2027\acad.exe' -ArgumentList @("`"$Dwg`"",'/language','en-US','/product','ADVS','/p','<<ADVS>>','/b',"`"$Scr`"") -PassThru
"pid $($p.Id)"
