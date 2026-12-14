#!/usr/bin/env bash
# Respaldo sin Docker: API en http://localhost:5080 y frontend en http://localhost:5173.
# Necesita el SDK de .NET 10 (o más nuevo) y Node 20+. Ctrl+C detiene los dos.
set -euo pipefail
cd "$(dirname "$0")"

if [[ ! -f .env ]]; then
  echo "Missing .env. Run: cp .env.example .env and set PROVIDER_API_KEY." >&2
  exit 1
fi
set -a
# shellcheck disable=SC1091
. ./.env
set +a
if [[ -z "${PROVIDER_API_KEY:-}" ]]; then
  echo "PROVIDER_API_KEY is empty in .env." >&2
  exit 1
fi

# Con un SDK más nuevo que .NET 10 instalado, la app corre sobre ese runtime.
export DOTNET_ROLL_FORWARD=Major

[[ -d web/node_modules ]] || npm --prefix web ci

dotnet run --project src/Payments.Api --urls http://localhost:5080 &
api=$!
npm --prefix web run dev -- --port 5173 --strictPort &
web=$!

# Al salir (Ctrl+C o error), se detienen los dos procesos.
trap 'kill $api $web 2>/dev/null || true' EXIT INT TERM
echo "API: http://localhost:5080  Web: http://localhost:5173"
wait
