#!/usr/bin/env bash
# Runs the setup page's built-in install steps (dashi-web/src/setup/
# installSteps.ts) in containers, against a TLS server whose certificate is
# signed by a throwaway CA, and checks that each tool trusts it afterwards
# (and not before).
#
#   e2e/install-steps.sh            # needs podman, node, openssl, python3
#
# Steps for Windows and macOS can't run in a container and are not checked.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
work="$(mktemp -d)"
net=dashi-steps-net
server=dashi-steps-tls
cn="Dashi Steps Test CA"
results=()

cleanup() {
  podman rm -f "$server" >/dev/null 2>&1 || true
  podman network rm -f "$net" >/dev/null 2>&1 || true
  rm -rf "$work"
}
trap cleanup EXIT

echo "== Throwaway CA and a certificate for tls.test"
openssl req -x509 -newkey rsa:2048 -sha256 -days 2 -nodes -keyout "$work/ca.key" \
  -out "$work/corp-root-ca.crt" -subj "/CN=$cn" \
  -addext "basicConstraints=critical,CA:TRUE" \
  -addext "keyUsage=critical,keyCertSign,cRLSign" >/dev/null 2>&1
openssl req -newkey rsa:2048 -sha256 -nodes -keyout "$work/tls.key" \
  -out "$work/tls.csr" -subj "/CN=tls.test" >/dev/null 2>&1
printf 'subjectAltName=DNS:tls.test\nextendedKeyUsage=serverAuth\n' > "$work/tls.ext"
openssl x509 -req -in "$work/tls.csr" -CA "$work/corp-root-ca.crt" -CAkey "$work/ca.key" \
  -CAcreateserial -days 2 -sha256 -extfile "$work/tls.ext" -out "$work/tls.crt" >/dev/null 2>&1
chmod 644 "$work"/*
chmod 755 "$work"

echo "== The steps as the setup page shows them"
(cd "$root/dashi-web" && node -e "
  import('./src/setup/installSteps.ts').then(m => console.log(JSON.stringify(
    m.installGuides({fileName: 'corp-root-ca.crt', url: 'http://ca.test/corp-root-ca.crt', commonName: '$cn'}))))
") > "$work/guides.json"
# step GUIDE INDEX: the command of a step, ready to run as root in a container.
python3 - "$work" <<'PY'
import json, sys, pathlib
work = pathlib.Path(sys.argv[1])
for guide in json.loads((work / "guides.json").read_text()):
    for i, step in enumerate(s for s in guide["steps"] if s.get("code")):
        code = (step["code"].replace("sudo ", "")
                .replace("<profile>", "test")
                .replace("<registry>", "tls.test"))
        (work / f"step-{guide['id']}-{i}.sh").write_text(code + "\n")
PY

cat > "$work/nginx.conf" <<'EOF'
server {
  listen 443 ssl;
  server_name tls.test;
  ssl_certificate /work/tls.crt;
  ssl_certificate_key /work/tls.key;
  location / { return 200 "ok\n"; }
  location /v2/ { return 404; }
  location /simple/ { return 404; }
  location ~ \.git { return 404; }
}
server {
  listen 80;
  server_name ca.test;
  location = /corp-root-ca.crt { alias /work/corp-root-ca.crt; }
}
EOF

podman network create "$net" >/dev/null
podman run -d --name "$server" --network "$net" --network-alias tls.test \
  --network-alias ca.test -v "$work:/work:ro,z" \
  -v "$work/nginx.conf:/etc/nginx/conf.d/default.conf:ro,z" \
  docker.io/library/nginx:alpine >/dev/null
sleep 2

# run NAME IMAGE SCRIPT: runs a check script in a fresh container.
run() {
  local name="$1" image="$2" script="$3"
  echo "== $name ($image)"
  printf '%s\n' "$script" > "$work/check-$name.sh"
  # Some images have their own entrypoint, and Alpine has no bash.
  if podman run --rm --network "$net" -v "$work:/work:ro,z" -w /root \
       --entrypoint /bin/sh "$image" -c \
       "command -v bash >/dev/null || apk add -q bash >/dev/null; exec bash -euo pipefail /work/check-$name.sh"; then
    results+=("PASS  $name")
  else
    results+=("FAIL  $name")
  fi
}

# Every check first shows that the tool does NOT trust the server yet.
run fedora docker.io/library/fedora:43 '
source /work/step-fedora-0.sh
! curl -fsS https://tls.test/ 2>/dev/null
source /work/step-fedora-1.sh
source /work/step-fedora-2.sh | grep -q "Dashi Steps Test CA"
curl -fsS https://tls.test/ | grep -qx ok
echo "fedora: system store, check command and curl OK"'

run debian docker.io/library/debian:trixie-slim '
apt-get update -qq && apt-get install -y -qq --no-install-recommends ca-certificates curl >/dev/null
source /work/step-debian-0.sh
! curl -fsS https://tls.test/ 2>/dev/null
source /work/step-debian-1.sh | tee /tmp/out
grep -q "1 added" /tmp/out
curl -fsS https://tls.test/ | grep -qx ok
echo "debian: system store and curl OK"'

run firefox-nss docker.io/library/fedora:43 '
dnf install -y -q nss-tools python3 >/dev/null
cp /work/corp-root-ca.crt .
mkdir -p "$HOME/.mozilla/firefox/test"
certutil -N --empty-password -d "sql:$HOME/.mozilla/firefox/test"
source /work/step-firefox-1.sh
certutil -L -d "sql:$HOME/.mozilla/firefox/test" | grep -E "corp-root-ca +C,,"
source /work/step-firefox-0.sh
python3 -m json.tool /etc/firefox/policies/policies.json >/dev/null
echo "firefox: certutil adds the CA as trusted for websites; policies.json is valid JSON"'

run node docker.io/library/node:26-alpine '
apk add -q bash curl ca-certificates >/dev/null 2>&1 || true
cp /work/corp-root-ca.crt "$HOME/corp-root-ca.crt"
fetch_ok() { node -e "fetch(\"https://tls.test/\").then(r => process.exit(r.status === 200 ? 0 : 1), () => process.exit(1))"; }
! fetch_ok
( source /work/step-node-0.sh; fetch_ok )
cp corp-root-ca.crt /usr/local/share/ca-certificates/corp-root-ca.crt && update-ca-certificates >/dev/null 2>&1
! fetch_ok
( source /work/step-node-1.sh; fetch_ok )
echo "node: NODE_EXTRA_CA_CERTS and --use-system-ca OK"'

cat > "$work/Fetch.java" <<'EOF'
import java.net.URI;
import java.net.http.HttpClient;
import java.net.http.HttpRequest;
import java.net.http.HttpResponse;

public class Fetch {
  public static void main(String[] args) throws Exception {
    HttpResponse<String> response = HttpClient.newHttpClient().send(
      HttpRequest.newBuilder(URI.create("https://tls.test/")).build(),
      HttpResponse.BodyHandlers.ofString());
    System.exit(response.statusCode() == 200 ? 0 : 1);
  }
}
EOF
run java docker.io/library/eclipse-temurin:25-jdk '
cp /work/corp-root-ca.crt /work/Fetch.java .
! java Fetch.java 2>/dev/null
source /work/step-java-0.sh
source /work/step-java-1.sh | grep -q trustedCertEntry
java Fetch.java
echo "java: keytool import into cacerts OK"'

run python docker.io/library/python:3.13-slim '
pip install -q requests 2>/dev/null
cp /work/corp-root-ca.crt .
requests_ok() { python -c "import requests; requests.get(\"https://tls.test/\")" 2>/dev/null; }
pip_tls_ok() { out=$(pip download -q --no-deps -d /tmp/p --index-url https://tls.test/simple/ nothing 2>&1 || true); ! grep -qiE "ssl|certificate" <<< "$out"; }
cp corp-root-ca.crt /usr/local/share/ca-certificates/corp-root-ca.crt && update-ca-certificates >/dev/null
python -c "import urllib.request; urllib.request.urlopen(\"https://tls.test/\")"
echo "python: urllib uses the system store"
! requests_ok
( source /work/step-python-0.sh; requests_ok )
if pip_tls_ok; then echo "python: NOTE pip trusts the system store without configuration"; fi
source /work/step-python-1.sh >/dev/null
pip_tls_ok
echo "python: REQUESTS_CA_BUNDLE and pip global.cert OK"'

run git docker.io/library/debian:trixie-slim '
apt-get update -qq && apt-get install -y -qq --no-install-recommends ca-certificates git >/dev/null
cp /work/corp-root-ca.crt "$HOME/corp-root-ca.crt"
tls_ok() { out=$(git ls-remote https://tls.test/repo.git 2>&1 || true); ! grep -qiE "ssl|certificate" <<< "$out"; }
! tls_ok
source /work/step-git-1.sh
tls_ok
git config --global --unset http.sslCAInfo
! tls_ok
cp corp-root-ca.crt /usr/local/share/ca-certificates/ && update-ca-certificates >/dev/null
tls_ok
echo "git: http.sslCAInfo and the system store OK"'

run containers quay.io/skopeo/stable:latest '
cp /work/corp-root-ca.crt .
tls_ok() { out=$(skopeo inspect docker://tls.test/org/app:1 2>&1 || true); echo "  skopeo: ${out:0:160}"; ! grep -qiE "x509|certificate" <<< "$out"; }
! tls_ok
source /work/step-containers-1.sh
tls_ok
rm -rf /etc/docker/certs.d/tls.test
! tls_ok
cp corp-root-ca.crt /etc/pki/ca-trust/source/anchors/ && update-ca-trust
tls_ok
echo "containers: /etc/docker/certs.d/<registry>/ca.crt and the system store OK (skopeo, i.e. containers/image as in Podman)"'

echo
printf '%s\n' "${results[@]}"
[[ "${results[*]}" != *FAIL* ]]
