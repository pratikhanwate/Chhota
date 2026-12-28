#!/usr/bin/env bash
# End-to-end check of the full stack: web app, SQL Server and Redis in Docker.
# Usage, from the repository root: bash tests/smoke.sh
set -euo pipefail

base=http://localhost:5080
name="smoke-$RANDOM"
target=https://example.com/smoke

pass() { echo "PASS  $1"; }
fail() { echo "FAIL  $1"; docker compose logs --tail 80; exit 1; }

wait_for_app() {
  for _ in $(seq 60); do
    curl -fsS -m 5 "$base/health" >/dev/null 2>&1 && return
    sleep 2
  done
  fail "app did not start"
}

redirects() {
  [ "$(curl -s -m 60 -o /dev/null -w '%{http_code} %{redirect_url}' "$base/$name")" = "302 $target" ]
}

docker compose up -d --build
wait_for_app
pass "app starts and creates its database"

status=$(curl -s -m 30 -o /dev/null -w '%{http_code}' "$base/api/urls" \
  -H 'Content-Type: application/json' -d "{\"longUrl\":\"$target\",\"alias\":\"$name\"}")
[ "$status" = 201 ] || fail "create link returned $status"
pass "link is created"

[ "$(docker compose exec -T redis redis-cli EXISTS "link:$name" | tr -d '\r')" = 1 ] || fail "link is not in Redis"
pass "link is cached in Redis"

redirects || fail "redirect"
pass "link redirects"

sleep 4
curl -s -m 30 "$base/api/urls/$name/stats" | grep -q '"total":1' || fail "click was not saved"
pass "click is saved in SQL Server"

# With Redis stopped and the app restarted, only SQL Server can know the link.
docker compose stop redis
docker compose restart web
wait_for_app
redirects || fail "redirect without Redis"
pass "link survives a restart and works with Redis down"

docker compose start redis
echo "All checks passed"
