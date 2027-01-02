#!/usr/bin/env bash
#
# Plants each defect of this folder, one after the other, and shows that the simulator finds it. Every defect is a patch
# with a small, realistic mistake, and says on its second line which rule should break.
#
#   ./run.sh [name of a patch ...]
#
# It changes files of the working tree and puts them back, so it refuses to start when one of them has changes.

set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="$(git -C "$here" rev-parse --show-toplevel)"
project="$root/tests/CrestApps.OrchardCore.ContactCenter.Simulation"
seed="${SIMULATION_SEED:-v1:0000000000001738}"
runs="${SIMULATION_RUNS:-40}"
workers="${SIMULATION_WORKERS:-3}"
results="${SIMULATION_RESULTS:-${TMPDIR:-/tmp}/planted-defects}"

cd "$root" || exit 2
mkdir -p "$results"

build() {
  dotnet build "$1" -c Release --no-dependencies -v q -clp:ErrorsOnly /p:RunAnalyzers=false /p:NuGetAudit=false
}

simulate() {
  "$project/bin/Release/net11.0/CrestApps.OrchardCore.ContactCenter.Simulation" "$@"
}

patches=()

if [ $# -gt 0 ]; then
  for name in "$@"; do patches+=("$here/${name%.patch}.patch"); done
else
  patches=("$here"/*.patch)
fi

found=0
missed=()

for patch in "${patches[@]}"; do
  name="$(basename "$patch" .patch)"
  expected="$(sed -n 's/^Found by: //p' "$patch")"
  file="$(sed -n 's/^+++ b\///p' "$patch")"
  changed="$(dirname "$file")"

  while [ -z "$(ls "$changed"/*.csproj 2>/dev/null)" ]; do changed="$(dirname "$changed")"; done

  if ! git diff --quiet HEAD -- "$file"; then
    echo "$file has changes. Commit or stash them first."
    exit 2
  fi

  if ! git apply "$patch"; then
    echo "$name: the patch doesn't fit any more. Write it again."
    missed+=("$name")
    continue
  fi

  log="$results/$name.log"

  if build "$changed" > "$log" && build "$project" >> "$log"; then
    # The rules alone take a few seconds, and need no calls.
    simulate rules --contacts 200000 --seed "$seed" --results "$results/$name.rules.json" >> "$log" 2>&1

    if [ $? -eq 1 ]; then
      broken="I2 "
    else
      simulate run --runs "$runs" --calls 30 --agents 5 --workers "$workers" --seed "$seed" --until "$expected" \
        --results "$results/$name.json" >> "$log" 2>&1
      broken="$(sed -n 's/^v1:[0-9a-f]* breaks \(.*\): .*/\1/p' "$log" | tr ',' '\n' | grep -o 'I[0-9]*' | sort -u | tr '\n' ' ')"
    fi

    if [[ " $broken" == *" $expected "* ]]; then
      echo "$name: found by $broken"
      found=$((found + 1))
    else
      echo "$name: NOT found by $expected. Broken: ${broken:-nothing}"
      missed+=("$name")
    fi
  else
    echo "$name: doesn't build. See $log"
    missed+=("$name")
  fi

  git apply -R "$patch"
  build "$changed" > /dev/null
done

build "$project" > /dev/null

echo "$found of ${#patches[@]} planted defects found."
[ "${#missed[@]}" -eq 0 ]
