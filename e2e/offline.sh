#!/usr/bin/env bash
# Offline simulation: Dashi, the services it describes and a browser on a
# podman --internal network (no internet at all), with a throwaway CA.
#
#   e2e/offline.sh                         # DASHI_IMAGE=localhost/dashi:test by default
#
# The npm, NuGet and JetBrains plugin registries are real (the open-source
# Noodle, Nugget on RustFS, and Jetpack images) and answer under their public
# names; the container registry, the chart repository, the git mirror, the file
# archive and the tools are nginx stand-ins that answer /health/ready. The
# browser trusts only the throwaway CA. Phases (tests/offline.spec.ts):
#
#   up        every service is up; the UI loads with no internet
#   pages     every page in Chromium and Firefox: no errors, no outside requests
#   machine   "check my machine": mirrored domains green, dl.k8s.io (not served) red
#   stopped   a stopped service turns down within one interval
#   started   ... and up again
#   alias     a domain whose network alias is removed turns down
#   edit      an edited config shows in the open UI without a restart
#   invalid   an invalid edit shows on the status page, the old config stays live
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
image="${DASHI_IMAGE:-localhost/dashi:test}"
browser_image=localhost/dashi-e2e-browser:latest
net=dashi-offline
prefix=dashi-offline
interval=5
work="$(mktemp -d)"
chmod 755 "$work"

cleanup() {
  podman ps -a --filter "label=$prefix" --format '{{.Names}}' |
    xargs -r podman rm -f >/dev/null 2>&1 || true
  podman network rm -f "$net" >/dev/null 2>&1 || true
  rm -rf "$work"
}
trap cleanup EXIT

log() { printf '\n== %s\n' "$*"; }

# --- the browser image: Playwright plus NSS tools to trust the CA ---------
if ! podman image exists "$browser_image"; then
  log "Building $browser_image"
  podman build -q -t "$browser_image" - >/dev/null <<'EOF'
FROM mcr.microsoft.com/playwright:v1.65.2-noble
RUN apt-get update && apt-get install -y --no-install-recommends libnss3-tools \
 && rm -rf /var/lib/apt/lists/*
EOF
fi

# --- a throwaway CA, and Dashi's config dir (a copy of examples/) ---------
log "Throwaway CA"
mkdir -p "$work/certs" "$work/etc"
cp -r "$root/examples/." "$work/etc/"
openssl req -x509 -newkey rsa:2048 -sha256 -days 2 -nodes \
  -keyout "$work/certs/ca.key" -out "$work/certs/ca.crt" \
  -subj "/O=Dashi offline test/CN=Dashi Offline Test CA" \
  -addext "basicConstraints=critical,CA:TRUE" \
  -addext "keyUsage=critical,keyCertSign,cRLSign" >/dev/null 2>&1
mkdir -p "$work/etc/ca"
cp "$work/certs/ca.crt" "$work/etc/ca/corp-root-ca.crt"

podman network create --internal "$net" >/dev/null

# --- Dashi ----------------------------------------------------------------
log "Dashi ($image)"
podman run -d --name "$prefix-dashi" --label "$prefix" --network "$net" \
  --network-alias dashi.corp.example \
  --read-only --tmpfs /tmp \
  -v "$work/etc:/etc/dashi:ro,z" \
  -e SSL_CERT_DIR=/etc/ssl/certs:/etc/dashi/ca \
  -e Dashi__Probe__IntervalSeconds=$interval \
  -e Dashi__Probe__TimeoutSeconds=3 \
  "$image" >/dev/null

# get PATH: an HTTP GET through Dashi's own container (the runtime has bash).
get() {
  podman exec "$prefix-dashi" bash -c \
    "exec 3<>/dev/tcp/127.0.0.1/8080 && printf 'GET $1 HTTP/1.0\r\nHost: localhost\r\n\r\n' >&3 && cat <&3" |
    sed '1,/^\r$/d'
}
for _ in $(seq 60); do
  get /health/ready 2>/dev/null | grep -q '"ok"' && break
  sleep 1
done
get /health/ready

# One certificate for every spoofed name (from Dashi itself) and the
# internal names.
hosts="$(get /api/domains.txt)"
san="DNS:*.corp.example"
for host in $hosts; do san+=",DNS:$host"; done
openssl req -newkey rsa:2048 -sha256 -nodes -keyout "$work/certs/server.key" \
  -out "$work/certs/server.csr" -subj "/CN=dashi offline stand-ins" >/dev/null 2>&1
printf 'subjectAltName=%s\nextendedKeyUsage=serverAuth\n' "$san" > "$work/certs/ext"
openssl x509 -req -in "$work/certs/server.csr" -CA "$work/certs/ca.crt" \
  -CAkey "$work/certs/ca.key" -CAcreateserial -days 2 -sha256 \
  -extfile "$work/certs/ext" -out "$work/certs/server.crt" >/dev/null 2>&1
chmod 644 "$work/certs"/*

# --- the services ---------------------------------------------------------
aliases() { local a; for a in "$@"; do printf -- '--network-alias %s ' "$a"; done; }

log "RustFS and the npm, NuGet and JetBrains plugin registries (real images)"
podman run -d --name "$prefix-s3" --label "$prefix" --network "$net" \
  --network-alias s3.corp.example \
  -e RUSTFS_ACCESS_KEY=dashi -e RUSTFS_SECRET_KEY=dashi-offline-test \
  docker.io/rustfs/rustfs:latest >/dev/null
tls_env=(
  -e ASPNETCORE_HTTP_PORTS=8080 -e ASPNETCORE_HTTPS_PORTS=443
  -e ASPNETCORE_Kestrel__Certificates__Default__Path=/certs/server.crt
  -e ASPNETCORE_Kestrel__Certificates__Default__KeyPath=/certs/server.key
  --sysctl net.ipv4.ip_unprivileged_port_start=0
  -v "$work/certs:/certs:ro,z"
)
s3_env=(
  -e Storage__ServiceUrl=http://s3.corp.example:9000
  -e Storage__AccessKey=dashi -e Storage__SecretKey=dashi-offline-test
)
# shellcheck disable=SC2046
podman run -d --name "$prefix-noodle" --label "$prefix" --network "$net" \
  $(aliases npm.corp.example registry.npmjs.org registry.yarnpkg.com) \
  "${tls_env[@]}" "${s3_env[@]}" -e Noodle__ApiKey=offline \
  ghcr.io/linus-berg/noodle/api:latest >/dev/null
# shellcheck disable=SC2046
podman run -d --name "$prefix-nugget" --label "$prefix" --network "$net" \
  $(aliases nuget.corp.example api.nuget.org) \
  "${tls_env[@]}" "${s3_env[@]}" -e Nugget__ApiKey=offline \
  ghcr.io/linus-berg/nugget/api:latest >/dev/null
# shellcheck disable=SC2046
podman run -d --name "$prefix-jetpack" --label "$prefix" --network "$net" \
  $(aliases plugins.corp.example plugins.jetbrains.com downloads.marketplace.jetbrains.com) \
  "${tls_env[@]}" -e Jetpack__ApiKey=offline \
  ghcr.io/linus-berg/jetpack/api:latest >/dev/null

log "nginx stand-ins"
cat > "$work/stand-in.conf" <<'EOF'
server {
  listen 443 ssl default_server;
  ssl_certificate /certs/server.crt;
  ssl_certificate_key /certs/server.key;
  location = /health/ready { default_type application/json; return 200 '{"status":"ok"}'; }
  location = /health { default_type application/json; return 200 '{"status":"ok"}'; }
  location /v2/ { return 401; }
  location / { return 200 "stand-in\n"; }
}
EOF
stand_in() {
  local name="$1"
  shift
  # shellcheck disable=SC2046
  podman run -d --name "$prefix-$name" --label "$prefix" --network "$net" \
    $(aliases "$@") -v "$work/certs:/certs:ro,z" \
    -v "$work/stand-in.conf:/etc/nginx/conf.d/default.conf:ro,z" \
    docker.io/library/nginx:alpine >/dev/null
}
stand_in registry registry.corp.example registry-1.docker.io index.docker.io docker.io \
  ghcr.io quay.io gcr.io registry.k8s.io mcr.microsoft.com public.ecr.aws
stand_in charts charts.corp.example prometheus-community.github.io \
  grafana.github.io kubernetes.github.io charts.jetstack.io
stand_in git git.corp.example github.com gitlab.com raw.githubusercontent.com
# No dl.k8s.io / cdn.dl.k8s.io: the domains that aren't served.
files_aliases=(files.corp.example repo.maven.apache.org repo1.maven.org
  services.gradle.org plugins.gradle.org nodejs.org objects.githubusercontent.com)
stand_in files "${files_aliases[@]}"
stand_in tools cyberchef.corp.example drawio.corp.example \
  excalidraw.corp.example it-tools.corp.example

# wait_for_state KIND ID STATE: polls /api/status right after a change and
# reports how long Dashi took to notice; fails beyond one interval plus the
# check timeout (and a second of slack).
wait_for_state() {
  local kind="$1" id="$2" want="$3" start elapsed state
  local limit=$(( (interval + 3 + 1) * 1000 ))
  start=$(date +%s%N)
  while :; do
    state="$(get /api/status | python3 -c "import json, sys
print(((json.load(sys.stdin).get('$kind') or {}).get('$id') or {}).get('state'))")"
    elapsed=$(( ($(date +%s%N) - start) / 1000000 ))
    if [[ "$state" == "$want" ]]; then
      printf '%s %s is %s after %d ms (limit %d ms)\n' "$kind" "$id" "$want" "$elapsed" "$limit"
      (( elapsed <= limit ))
      return
    fi
    if (( elapsed > limit )); then
      echo "$kind $id is still $state after $elapsed ms" >&2
      return 1
    fi
    sleep 0.25
  done
}

# --- the browser ----------------------------------------------------------
# phase NAME [ARGS...]: runs Playwright on the internal network, trusting
# only the throwaway CA (in Chromium's NSS database).
phase() {
  local name="$1"
  shift
  log "Phase: $name"
  podman run --rm --label "$prefix" --network "$net" --ipc host \
    -v "$root/e2e:/e2e:z" -v "$work/certs/ca.crt:/ca.crt:ro,z" -w /e2e \
    -e DASHI_URL=http://dashi.corp.example:8080 -e DASHI_OFFLINE=1 \
    -e DASHI_INTERVAL=$interval -e NPM_CONFIG_UPDATE_NOTIFIER=false \
    "$browser_image" bash -c '
      mkdir -p "$HOME/.pki/nssdb"
      certutil -d "sql:$HOME/.pki/nssdb" -N --empty-password
      certutil -d "sql:$HOME/.pki/nssdb" -A -t "C,," -n dashi-offline -i /ca.crt
      exec npx playwright test --workers 1 "$@"' _ "$@"
}

phase up --project chromium -g "phase up"
# (Files first: --project takes several values.)
phase pages tests/pages.spec.ts tests/interaction.spec.ts --project chromium --project firefox
phase machine --project chromium -g "phase machine"

podman stop -t 1 "$prefix-charts" >/dev/null
wait_for_state services chart-repository down
phase stopped --project chromium -g "phase stopped"
podman start "$prefix-charts" >/dev/null
wait_for_state services chart-repository up
phase started --project chromium -g "phase started"

podman network disconnect "$net" "$prefix-files"
connect_aliases=()
for alias in "${files_aliases[@]}"; do
  [[ "$alias" == nodejs.org ]] || connect_aliases+=(--alias "$alias")
done
podman network connect "${connect_aliases[@]}" "$net" "$prefix-files"
wait_for_state domains nodejs.org down
phase alias --project chromium -g "phase alias"

(sleep 8 && sed -i 's/^title: Developer services$/title: Developer services (edited)/' \
  "$work/etc/dashi.yaml") &
phase edit --project chromium -g "phase edit"
wait

printf '\nbogus_key: 1\n' >> "$work/etc/dashi.yaml"
phase invalid --project chromium -g "phase invalid"

log "Dashi's log (one line per config load and per state change)"
podman logs "$prefix-dashi" 2>&1 | tail -40
log "All phases passed"
