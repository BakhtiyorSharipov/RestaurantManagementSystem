#!/usr/bin/env bash
set -euo pipefail
source scripts/docker-download.sh
dir=$(mktemp -d)
trap 'rm -rf "$dir"' EXIT
docker() {
  echo "$*" >> "$dir/calls"
  if [[ $(wc -l < "$dir/calls") -ge $success ]]; then return 0; fi
  echo "$message" >&2
  return 17
}
sleep() { echo "$1" >> "$dir/delays"; }
check() {
  local message=$1 success=$2 expected=$3 count=$4 result=0
  shift 4
  : > "$dir/calls"
  : > "$dir/delays"
  docker_download "$@" || result=$?
  [[ $result == "$expected" && $(wc -l < "$dir/calls") == "$count" ]]
  if [[ $count == 3 ]]; then [[ $(cat "$dir/delays") == $'5\n10' ]]; fi
}
check "connection reset by peer" 3 0 3 pull postgres:16-alpine
check "unexpected EOF" 9 17 3 pull postgres:16-alpine
check "unauthorized: connection reset" 9 17 1 pull private
check "failed to resolve source metadata: 503 Service Unavailable" 2 0 2 build --pull .
check "RUN failed: i/o timeout" 9 17 1 build --pull .
check "unexpected EOF" 9 2 0 push image
