#!/bin/bash
# Repeats the proposal journey on fresh sites until it fails or time is up.
n=$1; par=$2; shift 2
cd tests/CrestApps.OrchardCore.PlaywrightTests/bin/Release/net11.0
end=$((SECONDS + 1500)); i=0; ok=0; bad=0; mkdir -p /tmp/diag
while [ $SECONDS -lt $end ] && [ $bad -lt 2 ]; do
  pids=(); logs=()
  for p in $(seq 1 $par); do i=$((i+1)); f=/tmp/diag/$i.log; ./CrestApps.OrchardCore.PlaywrightTests "$@" > $f 2>&1 & pids+=($!); logs+=($f); done
  for k in "${!pids[@]}"; do if wait ${pids[$k]}; then ok=$((ok+1)); else bad=$((bad+1)); echo "=== FAILED ${logs[$k]}"; grep -v "Antiforgery\|Cache-Control" ${logs[$k]} | tail -80; fi; done
done
echo "=== TOTAL ok=$ok bad=$bad"
