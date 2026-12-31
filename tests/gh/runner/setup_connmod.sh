HERE=$(cygpath -w "$(cd "$(dirname "$0")" && pwd)")
# Start AS on a throwaway DWG and create the baked bolts / anchor / weld used by make_canvas_connmod.py and connmod_canvas_test.py.
SC="$LOCALAPPDATA/asll_tests"; W="$SC/asll_run/fitc"; T=$(cygpath -u "$LOCALAPPDATA")/Temp; cd "$W"; rm -f "$T/asll_pipe.json" model.dwg; cp "/c/ProgramData/Autodesk/Advance Steel 2027/GBR/Shared/Support/Templates/ASTemplate.dwt" model.dwg
ASPID=$(powershell -NoProfile -ExecutionPolicy Bypass -File "$HERE\startas.ps1" -Scr "$(cygpath -w $W/run.scr)" -Dwg "$(cygpath -w $W/model.dwg)" | grep -o '[0-9]*'); echo "AS $ASPID"; echo $ASPID > "$SC/connmod_aspid.txt"
for i in $(seq 1 50); do [ -f "$T/asll_pipe.json" ] && break; sleep 3; done; sleep 30
R="$HERE\asrpc.ps1"; rp() { powershell -NoProfile -ExecutionPolicy Bypass -File "$R" "$@"; }
h1() { python -c "import sys,json;print(json.load(sys.stdin)['result']['items'][0]['handle'])"; }
pl() { rp plates.sync "{\"componentId\":\"00000000000000000000000000c0000$1\",\"items\":[{\"index\":0,\"points\":[[0,$3,$2],[600,$3,$2],[600,$(($3+400)),$2],[0,$(($3+400)),$2]],\"thickness\":$4}]}" | h1; }
PA=$(pl 1 0 0 20); PB=$(pl 2 20 0 20); PC=$(pl 3 0 1000 20); PD=$(pl 4 0 2000 30); PW1=$(pl 5 0 3000 20); PW2=$(pl 6 20 3000 20)
RB=$(rp boltrects.sync "{\"componentId\":\"00000000000000000000000000c00010\",\"items\":[{\"index\":0,\"origin\":[300,200,40],\"xDir\":[1,0,0],\"yDir\":[0,1,0],\"nx\":3,\"ny\":2,\"dx\":100,\"dy\":100,\"diameter\":20,\"connectTo\":[\"$PA\",\"$PB\"]}]}" | h1)
CB=$(rp circbolts.sync "{\"componentId\":\"00000000000000000000000000c00011\",\"items\":[{\"index\":0,\"origin\":[300,1200,20],\"xDir\":[1,0,0],\"yDir\":[0,1,0],\"count\":6,\"radius\":100,\"diameter\":20,\"connectTo\":[\"$PC\"]}]}" | h1)
AN=$(rp anchors.sync "{\"componentId\":\"00000000000000000000000000c00012\",\"items\":[{\"index\":0,\"origin\":[300,2200,30],\"xDir\":[1,0,0],\"yDir\":[0,1,0],\"nx\":2,\"ny\":2,\"dx\":200,\"dy\":200,\"location\":0,\"connectTo\":[\"$PD\"]}]}" | h1)
WL=$(rp welds.sync "{\"componentId\":\"00000000000000000000000000c00013\",\"items\":[{\"index\":0,\"kind\":\"line\",\"points\":[[0,3000,20],[600,3000,20]],\"connectTo\":[\"$PW1\",\"$PW2\"]}]}" | h1)
for i in 1 2 3 4 5 6 10 11 12 13; do rp component.bake "{\"componentId\":\"00000000000000000000000000c0$(printf %04d $i)\"}" >/dev/null; done
echo "{\"rect\":\"$RB\",\"circle\":\"$CB\",\"anchor\":\"$AN\",\"weld\":\"$WL\"}" | tee "$SC/connmod_handles.json"
