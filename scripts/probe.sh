#!/usr/bin/env bash
# Prueba los dos proveedores de pago para saber lo que el swagger no dice:
# respuestas reales del create, códigos de error, transiciones repetidas, Quote vs
# tabla de comisiones, latencia y rate limiting.
#
# Uso:
#   scripts/probe.sh            necesita PROVIDER_API_KEY en el entorno
#   scripts/probe.sh --no-key   solo revisa conectividad, error de auth y cold start
#
# La key le llega a curl por process substitution, así que nunca aparece en la
# línea de comandos, en la lista de procesos ni en la salida del script.
# Ojo: con key, esto crea y modifica órdenes reales en ambos proveedores.

set -uo pipefail

PAGA="https://app-paga-chg-aviva.azurewebsites.net"
CAZA="https://app-caza-chg-aviva.azurewebsites.net"
NO_KEY=false
[[ "${1:-}" == "--no-key" ]] && NO_KEY=true

if ! $NO_KEY && [[ -z "${PROVIDER_API_KEY:-}" ]]; then
  echo "PROVIDER_API_KEY is not set. Export it, or run with --no-key." >&2
  exit 1
fi

LAST_BODY=""

# call METHOD URL [JSON_BODY]
# Imprime el código de estado, el tiempo total y el body de la respuesta (formateado si es JSON).
call() {
  local method="$1" url="$2" body="${3:-}"
  local out code time
  local args=(-sS -X "$method" -o - -w $'\n%{http_code} %{time_total}' --max-time 60)
  [[ -n "$body" ]] && args+=(-H "Content-Type: application/json" --data "$body")
  if $NO_KEY; then
    out=$(curl "${args[@]}" "$url" 2>&1)
  else
    out=$(curl "${args[@]}" -H @<(printf 'x-api-key: %s\n' "$PROVIDER_API_KEY") "$url" 2>&1)
  fi
  read -r code time <<<"$(tail -n 1 <<<"$out")"
  LAST_BODY=$(sed '$d' <<<"$out")
  # Los proveedores devuelven la key en "createdBy" al crear una orden: se tapa antes de imprimir.
  if [[ -n "${PROVIDER_API_KEY:-}" ]]; then
    LAST_BODY=${LAST_BODY//"$PROVIDER_API_KEY"/<redacted>}
  fi
  echo "--> $method ${url#https://} => $code (${time}s)"
  if [[ -n "$LAST_BODY" ]]; then
    jq . <<<"$LAST_BODY" 2>/dev/null || echo "$LAST_BODY"
  fi
  echo
}

section() { echo; echo "===== $1 ====="; }

order_body() { # method unitPrice
  printf '{"method":"%s","products":[{"name":"Probe item","unitPrice":%s}]}' "$1" "$2"
}

UNKNOWN_UUID="00000000-0000-0000-0000-000000000000"

if $NO_KEY; then
  section "No key: reachability, auth error, cold start"
  call GET "$PAGA/Order"
  call GET "$CAZA/Order"
  section "Second call (warm)"
  call GET "$PAGA/Order"
  call GET "$CAZA/Order"
  exit 0
fi

# ---------------------------------------------------------------- PagaFacil
section "PagaFacil: list (first call, cold start)"
call GET "$PAGA/Order"

section "PagaFacil: create Cash and Card"
call POST "$PAGA/Order" "$(order_body Cash 2221)"
PAGA_A=$(jq -r '.orderId // empty' <<<"$LAST_BODY" 2>/dev/null)
call POST "$PAGA/Order" "$(order_body Card 1200)"
PAGA_B=$(jq -r '.orderId // empty' <<<"$LAST_BODY" 2>/dev/null)

section "PagaFacil: unsupported method (Transfer) and bad payloads"
call POST "$PAGA/Order" "$(order_body Transfer 100)"
call POST "$PAGA/Order" '{"method":"Cash","products":[]}'
call POST "$PAGA/Order" "$(order_body Cash 0)"

section "PagaFacil: get by id, unknown id, malformed id"
call GET "$PAGA/Order/$PAGA_A"
call GET "$PAGA/Order/$UNKNOWN_UUID"
call GET "$PAGA/Order/not-a-uuid"

section "PagaFacil: pay, pay again, cancel after pay"
call PUT "$PAGA/pay?id=$PAGA_A"
call PUT "$PAGA/pay?id=$PAGA_A"
call PUT "$PAGA/cancel?id=$PAGA_A"
call GET "$PAGA/Order/$PAGA_A"

section "PagaFacil: cancel, cancel again, pay after cancel"
call PUT "$PAGA/cancel?id=$PAGA_B"
call PUT "$PAGA/cancel?id=$PAGA_B"
call PUT "$PAGA/pay?id=$PAGA_B"
call GET "$PAGA/Order/$PAGA_B"

section "PagaFacil: pay and cancel on unknown id"
call PUT "$PAGA/pay?id=$UNKNOWN_UUID"
call PUT "$PAGA/cancel?id=$UNKNOWN_UUID"

section "PagaFacil: do the new orders show up in the list? (needed for reconciliation)"
call GET "$PAGA/Order"

# ---------------------------------------------------------------- CazaPagos
section "CazaPagos: list (first call, cold start)"
call GET "$CAZA/Order"

section "Own reference: is an extra field accepted and echoed back? (would replace the reconciliation heuristic)"
call POST "$PAGA/Order" '{"method":"Cash","reference":"probe-ref-1","externalId":"probe-ref-1","products":[{"name":"Probe item","unitPrice":10}]}'
call POST "$CAZA/Order" '{"method":"Transfer","reference":"probe-ref-1","externalId":"probe-ref-1","products":[{"name":"Probe item","unitPrice":10}]}'

section "CazaPagos: create CreditCard and Transfer"
call POST "$CAZA/Order" "$(order_body CreditCard 1200)"
CAZA_A=$(jq -r '.orderId // empty' <<<"$LAST_BODY" 2>/dev/null)
call POST "$CAZA/Order" "$(order_body Transfer 700)"
CAZA_B=$(jq -r '.orderId // empty' <<<"$LAST_BODY" 2>/dev/null)

section "CazaPagos: unsupported methods (Cash, Card)"
call POST "$CAZA/Order" "$(order_body Cash 100)"
call POST "$CAZA/Order" "$(order_body Card 100)"

section "CazaPagos: get by id, unknown id"
call GET "$CAZA/Order/$CAZA_A"
call GET "$CAZA/Order/does-not-exist"

section "CazaPagos: pay, pay again, cancel after pay"
call PUT "$CAZA/payment?id=$CAZA_A"
call PUT "$CAZA/payment?id=$CAZA_A"
call PUT "$CAZA/cancellation?id=$CAZA_A"
call GET "$CAZA/Order/$CAZA_A"

section "CazaPagos: cancel, cancel again, pay after cancel"
call PUT "$CAZA/cancellation?id=$CAZA_B"
call PUT "$CAZA/cancellation?id=$CAZA_B"
call PUT "$CAZA/payment?id=$CAZA_B"
call GET "$CAZA/Order/$CAZA_B"

section "CazaPagos: pay and cancel on unknown id"
call PUT "$CAZA/payment?id=does-not-exist"
call PUT "$CAZA/cancellation?id=does-not-exist"

section "CazaPagos: Quote at tier edges (compare with the fee table)"
for amount in 0.01 1500 1500.01 5000 5000.01; do
  call POST "$CAZA/Order/Quote" "$(order_body CreditCard "$amount")"
done
for amount in 0.01 500 500.01 1000 1000.01; do
  call POST "$CAZA/Order/Quote" "$(order_body Transfer "$amount")"
done

section "CazaPagos: do the new orders show up in the list?"
call GET "$CAZA/Order"

# ---------------------------------------------------------------- Rate limit
section "Rate limit: 20 quick GETs per provider (status codes only)"
for base in "$PAGA" "$CAZA"; do
  codes=""
  for _ in $(seq 1 20); do
    codes+="$(curl -sS -o /dev/null -w '%{http_code} ' --max-time 30 \
      -H @<(printf 'x-api-key: %s\n' "$PROVIDER_API_KEY") "$base/Order") "
  done
  echo "${base#https://}: $codes"
done
