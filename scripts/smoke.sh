#!/usr/bin/env bash
# HTTP smoke checks against a running API (docker compose up). Usage: scripts/smoke.sh [base-url]
set -uo pipefail
BASE="${1:-http://localhost:8080}"

for _ in $(seq 1 60); do curl -fs "$BASE/api/config" >/dev/null && break; sleep 2; done

fail=0
check() { # name, expected status, curl args...
  local name=$1 expected=$2; shift 2
  local status
  status=$(curl -s -o /dev/null -w '%{http_code}' "$@")
  if [[ "$status" == "$expected" ]]; then echo "ok    $name ($status)"; else echo "FAIL  $name: expected $expected, got $status"; fail=1; fi
}

check "GET /api/config" 200 "$BASE/api/config"
for b in 5000 12000; do
  for p in Gaming Work; do
    check "recommend $p $b" 200 -X POST "$BASE/api/algorithms/recommend" \
      -H 'Content-Type: application/json' -d "{\"budget\":$b,\"purpose\":\"$p\"}"
  done
done
check "unknown purpose" 400 -X POST "$BASE/api/algorithms/recommend" \
  -H 'Content-Type: application/json' -d '{"budget":12000,"purpose":"banana"}'
check "Office is not a purpose" 400 -X POST "$BASE/api/algorithms/recommend" \
  -H 'Content-Type: application/json' -d '{"budget":12000,"purpose":"Office"}'
check "budget below minimum" 400 -X POST "$BASE/api/algorithms/recommend" \
  -H 'Content-Type: application/json' -d '{"budget":1000,"purpose":"Gaming"}'

check "recommend with a game" 200 -X POST "$BASE/api/algorithms/recommend" \
  -H 'Content-Type: application/json' -d '{"budget":12000,"purpose":"Gaming","games":["counter-strike-2"]}'
check "unknown game" 400 -X POST "$BASE/api/algorithms/recommend" \
  -H 'Content-Type: application/json' -d '{"budget":12000,"purpose":"Gaming","games":["no-such-game"]}'
check "game with Work" 400 -X POST "$BASE/api/algorithms/recommend" \
  -H 'Content-Type: application/json' -d '{"budget":12000,"purpose":"Work","games":["counter-strike-2"]}'

check "recommend with a task" 200 -X POST "$BASE/api/algorithms/recommend" \
  -H 'Content-Type: application/json' -d '{"budget":12000,"purpose":"Work","tasks":["3d"]}'
check "recommend without a card" 200 -X POST "$BASE/api/algorithms/recommend" \
  -H 'Content-Type: application/json' -d '{"budget":5000,"purpose":"Work","tasks":["office"]}'
check "unknown task" 400 -X POST "$BASE/api/algorithms/recommend" \
  -H 'Content-Type: application/json' -d '{"budget":12000,"purpose":"Work","tasks":["no-such-task"]}'
check "task with Gaming" 400 -X POST "$BASE/api/algorithms/recommend" \
  -H 'Content-Type: application/json' -d '{"budget":12000,"purpose":"Gaming","tasks":["office"]}'

check "validate empty build" 400 -X POST "$BASE/api/algorithms/validate-build" \
  -H 'Content-Type: application/json' -d '[]'
ids=$(curl -fs -X POST "$BASE/api/algorithms/recommend" -H 'Content-Type: application/json' \
  -d '{"budget":12000,"purpose":"Gaming"}' | jq -c '[.slots[].recommendations[0].component.id]')
if curl -fs -X POST "$BASE/api/algorithms/validate-build" -H 'Content-Type: application/json' -d "$ids" \
  | grep -q '"isCompatible":true'; then echo "ok    recommended build validates"; else echo "FAIL  recommended build does not validate"; fail=1; fi

check "alternatives of the recommended build" 200 -X POST "$BASE/api/algorithms/alternatives" \
  -H 'Content-Type: application/json' -d "{\"componentIds\":$ids,\"purpose\":\"Gaming\"}"
check "alternatives of an unknown part" 400 -X POST "$BASE/api/algorithms/alternatives" \
  -H 'Content-Type: application/json' -d '{"componentIds":[999999],"purpose":"Gaming"}'

# The dearest card at the lowest budget: the answer says which budget buys a whole build around it.
card=$(curl -fs -X POST "$BASE/api/algorithms/alternatives" -H 'Content-Type: application/json' \
  -d "{\"componentIds\":$ids}" | jq '.[] | select(.category == "Gpu") | .parts[-1].componentId')
low=$(curl -fs "$BASE/api/config" | jq '.minBudget')
need=$(curl -s -X POST "$BASE/api/algorithms/recommend" -H 'Content-Type: application/json' \
  -d "{\"budget\":$low,\"pinnedComponentIds\":[$card]}" | jq '.minBudget')
check "recommend the dearest card at its minBudget ($need)" 200 -X POST "$BASE/api/algorithms/recommend" \
  -H 'Content-Type: application/json' -d "{\"budget\":$need,\"pinnedComponentIds\":[$card]}"

if curl -fs "$BASE/api/config" | grep -q '"minBudget"'; then echo "ok    config has minBudget"; else echo "FAIL  config has no minBudget"; fail=1; fi

exit $fail
