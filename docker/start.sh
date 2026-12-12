#!/bin/bash
set -euo pipefail

dotnet /app/Dpax.dll &
api_pid=$!

caddy run --config /etc/caddy/Caddyfile --adapter caddyfile &
proxy_pid=$!

shutdown() {
    kill -TERM "$api_pid" "$proxy_pid" 2>/dev/null || true
    wait "$api_pid" "$proxy_pid" 2>/dev/null || true
}

trap shutdown EXIT
trap 'exit 143' TERM
trap 'exit 130' INT

wait -n "$api_pid" "$proxy_pid"
