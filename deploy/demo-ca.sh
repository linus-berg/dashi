#!/usr/bin/env bash
# Creates a throwaway CA certificate so that examples/dashi.yaml validates and
# the demo (deploy/docker-compose.yml) runs:
#
#   deploy/demo-ca.sh                 # writes examples/ca/corp-root-ca.crt
#
# The private key is deleted straight away: Dashi only ever serves the CA's
# certificate. In production, put your organisation's CA certificate there
# instead (and never its key).
set -euo pipefail

out="${1:-$(dirname "$0")/../examples/ca/corp-root-ca.crt}"
mkdir -p "$(dirname "$out")"
key="$(mktemp)"
trap 'rm -f "$key"' EXIT

openssl req -x509 -newkey rsa:3072 -sha256 -days 3650 -nodes \
  -keyout "$key" -out "$out" \
  -subj "/O=Corp Example/CN=Corp Example Root CA" \
  -addext "basicConstraints=critical,CA:TRUE" \
  -addext "keyUsage=critical,keyCertSign,cRLSign" >/dev/null 2>&1
chmod 644 "$out"
echo "Wrote $out"
openssl x509 -in "$out" -noout -subject -enddate -fingerprint -sha256
