#!/usr/bin/env bash
# Usage: ROUNDS="1 2 3" benchmark/run.sh [options] <task ids>
# Options: --human --browser=Edge --size=900,700 --zoom=2 --lang=pt-BR --busy --model=haiku
# Uses the real mouse and keyboard, one task at a time. Press a key to stop.
here="$(cd "$(dirname "$0")" && pwd)"
cd "$here/bin/Release/net10.0-windows" || { echo "Build benchmark/Sites.csproj first."; exit 1; }
opts=(); ids=(); for a in "$@"; do case "$a" in --*) opts+=("$a");; *) ids+=("$a");; esac; done
[ ${#ids[@]} -gt 0 ] || { echo "Name at least one task from sites.json or lab.json."; exit 1; }
out="$here/results/$(date +%Y%m%d-%H%M%S)"; mkdir -p "$out/logs"
python "$here/server.py" 8765 & server=$!; trap 'kill $server' EXIT; sleep 1
for n in ${ROUNDS:-1}; do for s in "${ids[@]}"; do
  curl -s http://127.0.0.1:8765/clear >/dev/null
  log="$out/logs/$s-$n.log"
  timeout 180 ./DeskPilot.Tests.exe "$s" "${opts[@]}" > "$log" 2>&1; code=$?
  echo "$n $s exit $code blank $(grep -ac '^BLANK' "$log") $(grep -a '^RESULT' "$log")" >> "$out/runs.txt"
  curl -s http://127.0.0.1:8765/log > "$out/logs/$s-$n.server.json"
  if grep -aqE '"stopCause":"(operator input|escape)"' "$log"; then echo "Stopped by the operator during $s"; exit 3; fi
done; done
cd "$out" && python "$here/check.py"
