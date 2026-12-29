#!/usr/bin/env bash
# Usage: check-budgets.sh <budgets.json> <BenchmarkDotNet report json>
# Fails when a benchmark exceeds its allocation or mean-time budget, or has no result.
# A budget key is the method name, or Method(Parameters) for a parameterized case (for example QueryPage(ItemCount=100)).
# maxMeanNanoseconds is optional: a case without it is checked for allocation only.
set -euo pipefail
budgets=$1
report=$2
status=0
for name in $(jq -r 'keys[]' "$budgets"); do
  read -r mean bytes < <(jq -r --arg n "$name" '.Benchmarks[] | select((if (.Parameters // "") == "" then .Method else "\(.Method)(\(.Parameters))" end) == $n) | "\(.Statistics.Mean) \(.Memory.BytesAllocatedPerOperation)"' "$report")
  if [ -z "${mean:-}" ]; then echo "FAIL $name: no result in report"; status=1; continue; fi
  maxBytes=$(jq -r --arg n "$name" '.[$n].maxAllocatedBytes' "$budgets")
  maxMean=$(jq -r --arg n "$name" '.[$n].maxMeanNanoseconds // empty' "$budgets")
  echo "$name: ${bytes} B (max ${maxBytes}), mean ${mean} ns (max ${maxMean:-none})"
  if [ "$bytes" -gt "$maxBytes" ]; then echo "FAIL $name: allocated bytes over budget"; status=1; fi
  if [ -n "$maxMean" ] && awk -v m="$mean" -v x="$maxMean" 'BEGIN { exit !(m > x) }'; then echo "FAIL $name: mean time over budget"; status=1; fi
done
exit $status
