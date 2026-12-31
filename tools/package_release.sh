#!/bin/bash
# Build ASLL-LiveLink-<version>.zip from the Release builds (see docs/INSTALL.md "Build from source").
# Usage (Git Bash): bash tools/package_release.sh <version> <outdir>
set -e
V=$1; OUT=$2; [ -n "$V" ] && [ -n "$OUT" ] || { echo "usage: package_release.sh <version> <outdir>"; exit 1; }
R=$(cd "$(dirname "$0")/.." && pwd); PY=$(command -v python3 || command -v python)
ST="$OUT/stage/ASLL-LiveLink"; rm -rf "$OUT/stage"; mkdir -p "$ST"/{advance-steel,example,grasshopper,launcher,docs/zh-TW}
cp "$R/LICENSE" "$R/README.md" "$R/README.zh-TW.md" "$ST/"
cp "$R"/docs/*.md "$ST/docs/"; cp "$R"/docs/*.png "$ST/docs/"; cp "$R"/docs/zh-TW/*.md "$ST/docs/zh-TW/"
S="$R/src/AsLiveLink.Server/bin/Release/net10.0-windows"; cp "$S/AsLiveLink.Server.dll" "$S/AsLiveLink.Server.deps.json" "$S/AsLiveLink.Contracts.dll" "$ST/advance-steel/"
G="$R/src/AsLiveLink.Gh/bin/Release/net8.0-windows"; cp "$G/ASLL.LiveLink.gha" "$G/ASLL.LiveLink.deps.json" "$G/AsLiveLink.Contracts.dll" "$ST/grasshopper/"
cp "$R"/tests/gh/canvas/make_canvas_*.py "$ST/example/"
cp "$R"/installer/*.cmd "$R"/installer/*.ps1 "$ST/launcher/"
mkdir -p "$ST/launcher/AsLiveLink.Launcher.bundle/Contents/Windows"
cp "$R/installer/AsLiveLink.Launcher.bundle/PackageContents.xml" "$ST/launcher/AsLiveLink.Launcher.bundle/"
cp "$R/src/AsLiveLink.Launcher/bin/Release/AsLiveLink.Launcher.dll" "$ST/launcher/AsLiveLink.Launcher.bundle/Contents/Windows/"
for f in "$ST/grasshopper/ASLL.LiveLink.gha" "$ST/advance-steel/AsLiveLink.Server.dll"; do
  pv=$(powershell -NoProfile -Command "(Get-Item '$(cygpath -w "$f")').VersionInfo.ProductVersion" | tr -d '\r')
  [ "$pv" = "$V" ] || { echo "version mismatch: $f is $pv, want $V"; exit 1; }
done
Z="$OUT/ASLL-LiveLink-$V.zip"; rm -f "$Z"
"$PY" -c "import sys,os,zipfile;st,z=sys.argv[1],sys.argv[2];zf=zipfile.ZipFile(z,'w',zipfile.ZIP_DEFLATED);[zf.write(os.path.join(d,f),os.path.relpath(os.path.join(d,f),os.path.dirname(st)).replace(os.sep,'/')) for d,_,fs in os.walk(st) for f in sorted(fs)];zf.close()" "$(cygpath -w "$ST")" "$(cygpath -w "$Z")"
echo "$Z"; unzip -l "$Z" | tail -1
