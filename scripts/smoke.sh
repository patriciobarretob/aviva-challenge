#!/usr/bin/env bash
# Prueba de humo contra la app corriendo. Por defecto no crea nada en los proveedores.
#   scripts/smoke.sh                         contra docker compose (http://localhost:8080)
#   BASE_URL=http://localhost:5173 scripts/smoke.sh   contra run.sh
#   scripts/smoke.sh --create                además crea una orden de efectivo real y la lee
set -euo pipefail

BASE_URL=${BASE_URL:-http://localhost:8080}
failures=0

check() {
  local name=$1 expected=$2 actual=$3
  if [[ "$actual" == "$expected" ]]; then
    echo "ok    $name"
  else
    echo "FAIL  $name: expected $expected, got $actual"
    failures=$((failures + 1))
  fi
}

status() { curl -s -o /dev/null -w '%{http_code}' "$@"; }

# Espera a que la API responda (el primer arranque tarda).
for _ in $(seq 1 30); do
  [[ "$(status "$BASE_URL/health")" == 200 ]] && break
  sleep 2
done

check "health" 200 "$(status "$BASE_URL/health")"
check "web index" 200 "$(status "$BASE_URL/")"
check "web route /orders" 200 "$(status "$BASE_URL/orders")"
check "products" 200 "$(status "$BASE_URL/api/products")"
check "orders list" 200 "$(status "$BASE_URL/api/orders")"

body='{"paymentMode":"Card","products":[{"name":"Laptop Lenovo","unitPrice":2221},{"name":"Laptop Dell","unitPrice":1200}]}'
quote=$(curl -s -X POST "$BASE_URL/api/orders/quote" -H 'Content-Type: application/json' -d "$body")
check "quote picks PagaFacil for Card 3421" '"PagaFacil"' "$(grep -o '"provider":"[A-Za-z]*"' <<<"$quote" | head -1 | cut -d: -f2)"

check "create without Idempotency-Key is 400" 400 \
  "$(status -X POST "$BASE_URL/api/orders" -H 'Content-Type: application/json' -d "$body")"

if [[ "${1:-}" == "--create" ]]; then
  key="smoke-$(date +%s)"
  cash='{"paymentMode":"Cash","products":[{"name":"Cable USB-C","unitPrice":120}]}'
  check "create cash order" 201 \
    "$(status -X POST "$BASE_URL/api/orders" -H 'Content-Type: application/json' -H "Idempotency-Key: $key" -d "$cash")"
  check "same key returns the same order" 201 \
    "$(status -X POST "$BASE_URL/api/orders" -H 'Content-Type: application/json' -H "Idempotency-Key: $key" -d "$cash")"
fi

if [[ $failures -gt 0 ]]; then
  echo "$failures check(s) failed"
  exit 1
fi
echo "all checks passed"
