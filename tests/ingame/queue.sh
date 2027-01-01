#!/bin/bash
# Runs next to play.sh: plays a list of runs one after the other and keeps what each one wrote.
# queue.sh <list>: one run per line, "name | mini | tests | LAB_X=1 LAB_Y=2". Results in ~/ror2-test/results/<name>/.
cd ~/ror2-test || exit 1
finished() { ! systemctl --user is-active -q ror2-host || grep -qs 'DONE\|TIMEOUT' bus/host.txt; }
until finished; do sleep 2; done
mkdir -p results; rm -rf results/before; cp -r bus results/before 2>/dev/null
while IFS='|' read -r -u 3 name set_name tests vars; do
  name=$(xargs <<<"$name"); set_name=$(xargs <<<"$set_name"); tests=$(xargs <<<"$tests")
  [ -z "$name" ] || [ "${name:0:1}" = "#" ] && continue
  out=results/$name; rm -rf "$out"; mkdir -p "$out"; started=$(date +%s)
  eval "env $vars bash ./play.sh $set_name $tests" > "$out/play.txt" 2>&1
  sleep 5
  until finished; do sleep 2; done
  sleep 3
  for unit in ror2-host ror2-client ror2-lag; do systemctl --user stop $unit; done 2>/dev/null
  cp bus/* "$out/" 2>/dev/null
  for role in host client; do cp "$role/$set_name/BepInEx/LogOutput.log" "$out/$role.log" 2>/dev/null; done
  end=$(grep -hoE 'DONE|TIMEOUT' "$out/host.txt" | head -1)
  echo "$(date +%T) $name: ${end:-STOPPED} in $(($(date +%s) - started)) s, $(cat "$out"/host.txt "$out"/client.txt 2>/dev/null | grep -c ' PASS ') pass, $(cat "$out"/host.txt "$out"/client.txt 2>/dev/null | grep -c ' FAIL ') fail, $(cat "$out"/host.txt "$out"/client.txt 2>/dev/null | grep -c 'OUR EXCEPTION') errors of the mod" | tee -a results/summary.txt
done 3< "$1"
echo "$(date +%T) queue finished" | tee -a results/summary.txt
