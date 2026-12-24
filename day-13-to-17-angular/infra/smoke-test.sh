#!/usr/bin/env bash
# Checks a deployed QuoteHub: the site and list load, and nobody gets in without signing in.
# usage: smoke-test.sh <site url> <proxy url> <backend url>
set -uo pipefail
site=$1 proxy=$2 backend=$3 failed=0

# What Static Web Apps would send for a signed-in user. Coming from us, it is a forgery.
forged="x-ms-client-principal: $(printf '{"userId":"demo-owner","userRoles":["anonymous","authenticated"]}' | base64 | tr -d '\n')"

check() { # name, expected status, curl args...
  local name=$1 want=$2 got; shift 2
  got=$(curl -s -o /dev/null -m 45 -w '%{http_code}' "$@")
  if [ "$got" = "$want" ]; then echo "PASS  $name ($got)"; else echo "FAIL  $name: want $want, got $got"; failed=1; fi
}

# The apps and the database may be asleep: give the first request up to three tries.
for _ in 1 2 3; do curl -sf -o /dev/null -m 45 "$site/api/quotes?page=1&size=1" && break; done

check "site loads"                          200 "$site/"
check "deep link loads the app"             200 "$site/quotes/1"
check "list is public"                      200 "$site/api/quotes?page=1&size=1"
check "one quote, signed out"               401 "$site/api/quotes/1"
check "one quote, forged user"              401 -H "$forged" "$site/api/quotes/1"
check "delete, forged user"                 401 -X DELETE -H "$forged" "$site/api/quotes/1"
check "proxy called directly, forged user"  401 -H "$forged" "$proxy/api/quotes/1"
check "backend called without a token"      401 "$backend/api/quotes"
exit $failed
