#!/usr/bin/env bash
# The MVP in one run: sign up, find a scooter, ride it, end the ride and see the charge.
# Start the system first:  docker compose -f deploy/docker-compose.yml --profile demo up -d --build
# Needs curl and jq.
set -euo pipefail

API="${API_URL:-http://localhost:8080}"
RIDE_SECONDS="${RIDE_SECONDS:-10}"
# Kadıköy, where the simulator parks its scooters.
LAT=40.9903
LON=29.0290

command -v jq >/dev/null || { echo "jq is required" >&2; exit 1; }

say() { printf '\n==> %s\n' "$*"; }
fail() { echo "error: $*" >&2; exit 1; }

# call METHOD PATH [JSON] [extra curl args...]: sets $status and $body.
call() {
  local method=$1 path=$2 data=${3:-}
  shift; shift; [ $# -gt 0 ] && shift
  local args=(-sS -X "$method" -w '\n%{http_code}' -H 'Content-Type: application/json')
  [ -n "${token:-}" ] && args+=(-H "Authorization: Bearer $token")
  [ -n "$data" ] && args+=(-d "$data")
  local response
  response=$(curl "${args[@]}" "$@" "$API$path")
  status=${response##*$'\n'}
  body=${response%$'\n'*}
}

expect() { [ "$status" = "$1" ] || fail "$2: HTTP $status $body"; }

# wait_for DESCRIPTION PATH JQ_CONDITION: polls for up to two minutes.
wait_for() {
  for _ in $(seq 1 120); do
    call GET "$2"
    if [ "$status" = 200 ] && jq -e "$3" >/dev/null <<<"$body"; then
      return 0
    fi
    sleep 1
  done
  fail "gave up waiting until $1: HTTP $status $body"
}

say "Waiting for the API at $API"
for _ in $(seq 1 120); do
  curl -sf "$API/health" >/dev/null 2>&1 && break
  sleep 1
done
curl -sf "$API/health" >/dev/null || fail "the API is not healthy"

email="demo-$(date +%s)-$RANDOM@example.com"
password="correct horse battery"
say "Signing up $email"
call POST /auth/register "{\"email\":\"$email\",\"password\":\"$password\",\"displayName\":\"Demo rider\"}"
expect 201 "register"
call POST /auth/login "{\"email\":\"$email\",\"password\":\"$password\"}"
expect 200 "login"
token=$(jq -r .accessToken <<<"$body")

say "Adding a test card"
call POST /payment-methods '{"token":"tok_visa"}'
expect 201 "add card"

say "Looking for scooters nearby"
wait_for "a scooter is offered" "/vehicles/nearby?lat=$LAT&lon=$LON&radiusM=2000" '.vehicles | length > 0'
vehicles=$(jq -r '.vehicles[].id' <<<"$body")
echo "$(wc -l <<<"$vehicles") scooters found"

# Some scooters are parked where no ride may start; take the closest one that may be rented.
rental=
for vehicle in $vehicles; do
  call POST /rentals "{\"vehicleId\":\"$vehicle\"}" -H "Idempotency-Key: demo-$RANDOM-$RANDOM"
  if [ "$status" = 202 ]; then
    rental=$(jq -r .id <<<"$body")
    break
  fi
  echo "scooter $vehicle: $(jq -r .type <<<"$body")"
done
[ -n "$rental" ] || fail "no scooter could be rented"

say "Rental $rental requested; waiting for the scooter to unlock"
wait_for "the ride starts" "/rentals/$rental" '.status == "active"'

say "Riding for $RIDE_SECONDS seconds"
sleep "$RIDE_SECONDS"

say "Ending the ride"
for _ in $(seq 1 30); do
  call POST "/rentals/$rental/end"
  [ "$status" = 202 ] && break
  # The simulated rider wanders; where parking is not allowed, ride on and try again.
  echo "not here: $(jq -r .type <<<"$body")"
  sleep 5
done
expect 202 "end the ride"

wait_for "the ride completes" "/rentals/$rental" '.status == "completed"'
jq '{status, durationSeconds, estimatedFeeMinor, currency, locationVerified, lockConfirmed}' <<<"$body"

say "Charge"
wait_for "the ride is charged" "/payments/$rental" '.status == "captured"'
jq '{status, amountMinor, taxMinor, capturedMinor, debtMinor, currency}' <<<"$body"

say "Done: one ride, locked and paid. Amounts are in kuruş."
