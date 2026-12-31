#!/bin/bash
# Run Grasshopper tests, each against a fresh Advance Steel (Debug server, ASLL_DEBUG=1).
# Usage (Git Bash):  TESTS="version_test.py plate_test.py" bash tests/gh/runner/run_tests.sh
#   RHINO=9            run in Rhino 9 instead of Rhino 8
#   GHA_DIR / SRV_DIR  other plug-in / server folders (default: this repo's Release gha + Debug server)
#   AS_TEMPLATE        other start drawing (default: the GBR ASTemplate.dwt)
#   x_test.py@B        phase B of a two-phase test, on the DWG that phase A saved
# Work folder: %LOCALAPPDATA%\asll_tests. One line per test in run_tests_summary.txt.
# It REPLACES the plug-in in Grasshopper\Libraries\ASLL.LiveLink, and refuses to start while Advance Steel or Rhino is open.
R=$(cd "$(dirname "$0")/../../.." && pwd)
SC="$(cygpath -u "$LOCALAPPDATA")/asll_tests"; W="$SC/asll_run"; SUM="$SC/run_tests_summary.txt"; mkdir -p "$W"
if powershell -NoProfile -Command "if (Get-Process acad,Rhino -EA SilentlyContinue) { exit 0 } else { exit 1 }"; then
  echo "Close every Advance Steel / AutoCAD and Rhino window first."; exit 1; fi
TPL=${AS_TEMPLATE:-/c/ProgramData/Autodesk/Advance Steel 2027/GBR/Shared/Support/Templates/ASTemplate.dwt}
[ -f "$W/base_GBR.dwg" ] || cp "$TPL" "$W/base_GBR.dwg" || exit 1
cp "$R/tests/gh/runner/startas.ps1" "$R/tests/gh/runner/click_any_loadonce.ps1" "$W/"
D="$(cygpath -u "$APPDATA")/Grasshopper/Libraries/ASLL.LiveLink"; B=${GHA_DIR:-$R/src/AsLiveLink.Gh/bin/Release/net8.0-windows}
mkdir -p "$D"; cp "$B/ASLL.LiveLink.gha" "$B/AsLiveLink.Contracts.dll" "$B/ASLL.LiveLink.deps.json" "$D/" || exit 1
S=${SRV_DIR:-$R/src/AsLiveLink.Server/bin/Debug/net10.0-windows}
TR="$W/server"; mkdir -p "$TR"; cp "$S/AsLiveLink.Server.dll" "$S/AsLiveLink.Contracts.dll" "$TR/" || exit 1
printf 'FILEDIA\n0\nNETLOAD\n%s\nASLL_PIPE_START\n' "$(cygpath -m "$TR/AsLiveLink.Server.dll")" > "$W/run8t.scr"
T="$R/tests/gh"; RT="$T/runner/rhino_run_template.ps1"; [ "${RHINO:-8}" = 9 ] && RT="$T/runner/rhino9_run_template.ps1"
: > "$SUM"
for f in $TESTS; do
  ph=A; case "$f" in *@B) ph=B; f=${f%@B};; esac
  t=${f%.py}; sed "s/^PHASE = \"A\"/PHASE = \"$ph\"/" "$T/$f" > "$SC/$f"
  r=$(grep -m1 '^OUT = ' "$T/$f" | grep -o '/[A-Za-z0-9_%]*\.txt' | tail -1); r=${r#/}; r=${r/\%s/$ph}; [ $ph = B ] && t="$t@B"
  sed -e "s/\r$//" -e "s/plate_mod_test.py/$f/" -e "s/gh_pmod_result.txt/$r/" -e "s/-lt 90/-lt 280/" "$RT" > "$SC/rr_$t.ps1"
  cd "$W"; [ $ph = B ] || { rm -f gh_GBR.dwg; cp base_GBR.dwg gh_GBR.dwg; }; rm -f "$TEMP/asll_pipe.json" "$TEMP/asll_spike.log"; export ASLL_DEBUG=1
  ASPID=$(powershell -NoProfile -ExecutionPolicy Bypass -File "$(cygpath -w "$W/startas.ps1")" -Scr "$(cygpath -w "$W/run8t.scr")" -Dwg "$(cygpath -w "$W/gh_GBR.dwg")" | grep -o '[0-9]*')
  # answers the "Unsigned Executable File" prompt (Load Once) of the AS started here
  powershell -NoProfile -ExecutionPolicy Bypass -File "$(cygpath -w "$W/click_any_loadonce.ps1")" -AsPid $ASPID -Seconds 200 >/dev/null 2>&1 &
  CL=$!
  for i in $(seq 1 70); do [ -f "$TEMP/asll_pipe.json" ] && break; sleep 3; done; sleep 30
  cd "$SC"; rm -f "$r"; timeout 620 powershell -NoProfile -ExecutionPolicy Bypass -File "rr_$t.ps1" >/dev/null 2>&1
  p=$(tr -d '\000' < "$r" 2>/dev/null | grep -c ^PASS); fl=$(tr -d '\000' < "$r" 2>/dev/null | grep -c ^FAIL)
  res=$(tr -d '\000' < "$r" 2>/dev/null | grep -m1 -E "^RESULT|^EXCEPTION" | cut -c1-80); dn=$(tr -d '\000' < "$r" 2>/dev/null | grep -c '^DONE')
  echo "$t PASS=$p FAIL=$fl DONE=$dn ${res:-NO-RESULT}" | tee -a "$SUM"
  powershell -NoProfile -Command "Stop-Process -Id $ASPID -Force -EA SilentlyContinue; Get-Process Rhino -EA SilentlyContinue | Stop-Process -Force"; kill $CL 2>/dev/null; sleep 3
done
echo "ALLDONE" >> "$SUM"
