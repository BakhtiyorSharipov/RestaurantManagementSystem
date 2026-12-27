#!/usr/bin/env bash
# CI only. Never retry pushes, migrations, seeding or service operations.
docker_download() (
  set -uo pipefail
  case "$1 $2" in
    "pull "*|"build --pull") ;;
    *) return 2 ;;
  esac
  local log attempt status
  log=$(mktemp) || return 1
  trap 'rm -f "$log"' EXIT
  for attempt in 1 2 3; do
    if docker "$@" 2>&1 | tee "$log"; then return 0; else status=$?; fi
    if [[ $attempt == 3 ]] ||
       grep -Eiq 'unauthorized|forbidden|denied|manifest unknown|not found|digest mismatch|x509|toomanyrequests|rate limit' "$log" ||
       ! grep -Eiq 'connection reset|unexpected EOF|i/o timeout|TLS handshake timeout|temporary failure in name resolution|context deadline exceeded|[[:space:]](500|502|503|504)([[:space:]]|$)' "$log"; then
      return "$status"
    fi
    if [[ $1 == build ]] && ! grep -Eiq 'failed to (resolve source metadata|copy:|fetch anonymous token|do request)|error pulling image' "$log"; then
      return "$status"
    fi
    echo "::notice::Transient Docker download failure. Retrying in $((5 * attempt)) seconds."
    sleep "$((5 * attempt))" || return 1
  done
)
