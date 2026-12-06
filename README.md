<p align="center">
  <img src="assets/logo.svg" alt="Dashi logo: a steaming bowl of dashi whose steam is a gauge, with a chopstick for a needle" width="160">
</p>

<h1 align="center">Dashi</h1>

<p align="center"><b>A developer portal for your package mirrors, internal services and tools.</b></p>

Dashi is a single page that tells developers what works on your network and
how to use it. It answers "does this work here?": which package ecosystems and
host names are served by internal services (mirrors, caches, proxies), which
service answers each, whether it is healthy right now, how to set up a machine
for your internal CA, and where the other tools are. It suits any organisation
that runs its own registries, including networks without internet access:
Dashi never needs the internet itself. Everything it shows comes from **one
YAML file**, so deployment tooling can generate it, and any number of
instances can run behind a load balancer.

<p align="center">
  <img src="assets/screenshot.png" alt="Dashi's home page: the address check showing that registry.npmjs.org is answered by the npm registry mirror, and the ecosystems by category" width="820">
</p>

* **Ecosystems and domains**: npm, NuGet, container images, Helm, git, Maven,
  JetBrains plugins, file downloads, … with the host names clients use and the
  internal service that answers each (`registry.npmjs.org → npm registry`
  when your DNS points the public name at a mirror), the clients that work
  with stock configuration, setup snippets and known limitations.
* **Address check**: paste `https://registry.npmjs.org/express`,
  `github.com/org/repo/releases/download/…`, `ghcr.io/org/app:1.2` or just
  `nginx`, and Dashi says which service answers it, or that it isn't mirrored
  and where to ask for it.
* **Live health**: every service, tool and domain, checked from Dashi's own
  position in the network.
* **Machine setup**: the internal CA certificates with fingerprints and
  expiry, install steps per OS and tool, and a "check my machine" button that
  tests the domains from the developer's browser.
* **Tools and links**: CyberChef, draw.io, the wiki, CI, … by category,
  searchable, with health where wanted.
* **Self-contained**: every script, stylesheet, font and icon is served by
  Dashi, so it works without internet access. A strict
  Content-Security-Policy proves it.
* **No state**: no database, no login. Reloads the file when it changes.

Search everything with <kbd>Ctrl</kbd>/<kbd>⌘</kbd>+<kbd>K</kbd> or <kbd>/</kbd>.

## Contents

1. [Quick start](#quick-start)
2. [Configuration file](#configuration-file)
3. [Server settings](#server-settings)
4. [What "check my machine" proves](#what-check-my-machine-proves)
5. [HTTP API](#http-api)
6. [Operations](#operations)
7. [Limitations](#limitations)
8. [Development](#development)

## Quick start

```bash
deploy/demo-ca.sh                                   # a throwaway CA for the example
docker compose -f deploy/docker-compose.yml up -d
curl http://localhost:8080/health/ready
```

Open <http://localhost:8080>. The compose file mounts `examples/` at
`/etc/dashi`: a complete example for an organisation with mirrors for npm,
NuGet, JetBrains plugins, container registries, Helm charts, git and file
downloads, all on placeholder `corp.example` names.

For your own deployment, put your `dashi.yaml`, its icons and your CA
certificate in a directory and mount that:

```bash
docker run -d -p 8080:8080 --read-only --tmpfs /tmp \
  -v /srv/dashi:/etc/dashi:ro ghcr.io/linus-berg/dashi/api:latest
```

Check a config before deploying it (exit code 0: valid, 1: problems, each
printed with its line):

```bash
docker run --rm -v "$PWD/examples:/etc/dashi:ro" \
  ghcr.io/linus-berg/dashi/api --validate /etc/dashi/dashi.yaml
```

```
/etc/dashi/dashi.yaml:36:10: services.npm-registry.url: not an absolute http(s) URL: 'npm.corp.example'
/etc/dashi/dashi.yaml:87:14: ecosystems.npm.service: unknown service 'npm-regsitry' (did you mean 'npm-registry'?)
/etc/dashi/dashi.yaml: 2 problems
```

## Configuration file

The file is `/etc/dashi/dashi.yaml` (or `DASHI_CONFIG`). It describes
everything Dashi shows, and nothing in it is secret: `/api/catalog` serves all
of it. Snippets are literal text; Dashi doesn't template them.

```yaml
title: Developer services
notice:
  level: warning
  text: "Scheduled maintenance on **Saturday 08:00–09:00 UTC**."
categories: [Package registries, Containers and charts, Source code, Files]
request: https://wiki.corp.example/request-a-package

services:
  npm-registry:
    title: npm registry
    url: https://npm.corp.example
    health: https://npm.corp.example/health/ready   # the default; false disables
    docs: https://wiki.corp.example/npm
    icon: mirror.svg                                # a file in the icons directory

ecosystems:
  npm:
    title: npm
    category: Package registries
    icon: cube                                      # or a Blueprint icon
    service: npm-registry
    description: npm, npx, Yarn, pnpm and bun with stock configuration.
    clients: [npm, npx, Yarn classic, Yarn berry, pnpm, bun]
    domains:
      - registry.npmjs.org
      - host: registry.yarnpkg.com
        note: Yarn's default registry.
        probe: /-/ping
    setup:
      - label: Node uses its own CA bundle
        code: export NODE_EXTRA_CA_CERTS=/path/to/corp-root-ca.crt
    notes: |
      Only packages that have been mirrored can be installed.
    limitations:
      - Publishing is not possible.

links:
  - title: CyberChef
    url: https://cyberchef.corp.example
    category: Developer tools
    description: Encode, decode and analyse data.
    icon: lab-test
    health: true

ca:
  - name: corp-root-ca
    file: ca/corp-root-ca.crt
```

`examples/dashi.yaml` is a complete example.

### Top level

| Field        | Default                | Meaning |
|--------------|------------------------|---------|
| `title`      | `Developer services`   | Shown in the header and the browser tab. |
| `notice`     | *(none)*               | A banner on the home page: `{level, text}` or just a text (level `info`). |
| `categories` | *(order of appearance)* | Order of the category headings (ecosystems and links). Categories not listed follow in order of appearance. |
| `request`    | *(none)*               | Where to ask for anything that isn't mirrored. Ecosystems can override it. |
| `services`   | *(none)*               | Mapping of service IDs to [services](#services). |
| `ecosystems` | *(none)*               | Mapping of ecosystem IDs to [ecosystems](#ecosystems). |
| `links`      | *(none)*               | List of [links](#links). |
| `ca`         | *(none)*               | List of [CA certificates](#ca-certificates). |

IDs use lower-case letters, digits, `-` and `_` (up to 64 characters).

### Notice

| Field   | Default | Meaning |
|---------|---------|---------|
| `level` | `info`  | `info`, `warning` or `danger`. |
| `text`  | *(required)* | Markdown. |

### Services

Something deployed that answers requests.

| Field         | Default | Meaning |
|---------------|---------|---------|
| `title`       | *(required)* | Name shown everywhere. |
| `url`         | *(required)* | The service's own (internal) address; "Open" links to it. |
| `health`      | `true`  | What Dashi checks: `true` is `/health/ready` on the service's host, a `/path` is on that host, or an absolute URL. `false` disables the check. Up means a 2xx answer. |
| `docs`        | *(none)* | Documentation link. |
| `icon`        | *(none)* | See [icons](#icons). |
| `description` | *(none)* | One sentence. |
| `protocol`    | *(none)* | The public protocol it speaks: `npm`, `nuget`, `jetbrains` or `oci`. Reserved for package lookup (not available yet); the ecosystem page shows a placeholder for services that have it. |

### Ecosystems

What developers think in: npm, NuGet, container images, …

| Field         | Default | Meaning |
|---------------|---------|---------|
| `title`       | *(required)* | Name. |
| `category`    | `Other` | Heading it is shown under. |
| `icon`        | *(none)* | See [icons](#icons). |
| `service`     | *(none)* | The service that answers its domains (each domain can name its own instead). |
| `description` | *(none)* | One sentence, shown on the home page. |
| `clients`     | `[]`    | Clients that work with stock configuration. |
| `domains`     | `[]`    | List of [domains](#domains). |
| `setup`       | `[]`    | Snippets: `{label, code, note}`; `label` and `code` required, `note` is markdown. |
| `notes`       | *(none)* | Markdown. |
| `limitations` | `[]`    | List of markdown items. |
| `request`     | top-level `request` | Where to ask for missing artifacts. |
| `docs`        | *(none)* | Documentation link. |

### Domains

A host name clients use, optionally with a path prefix, and the service that
answers it: usually a public name (`registry.npmjs.org`) that your DNS points
at an internal service, so clients work with their stock configuration. Write
it as a plain string or as a mapping:

```yaml
domains:
  - registry.npmjs.org                              # a host
  - prometheus-community.github.io/helm-charts      # a host and a path prefix
  - host: "*.githubusercontent.com"                 # a leading-label wildcard
    probe: https://objects.githubusercontent.com/   # wildcards need a probe URL to be checked
    note: GitHub release downloads redirect here.
    service: file-archive                           # another service than the ecosystem's
```

| Field     | Default | Meaning |
|-----------|---------|---------|
| `host`    | *(required)* | Host name, optionally with `/path`. No scheme, no port. `*.` matches exactly one label, like a certificate: `*.example.org` covers `a.example.org`, not `example.org` or `a.b.example.org`. |
| `note`    | *(none)* | Shown next to the domain. |
| `probe`   | the domain itself | What Dashi and "check my machine" request: a `/path` on the host, an absolute `https` URL on it (the only way to check a wildcard), or `false`. Any HTTP answer counts as reachable. |
| `service` | the ecosystem's | The service that answers it. |

A host and path can be claimed only once in the whole file.

### Links

| Field         | Default | Meaning |
|---------------|---------|---------|
| `title`       | *(required)* | Name. |
| `url`         | *(required)* | Address. |
| `id`          | from the title | Stable ID (used by `/api/status`); needed only when two titles give the same ID. |
| `category`    | `Links` | Heading. |
| `description` | *(none)* | One sentence. |
| `icon`        | *(none)* | See [icons](#icons). |
| `health`      | `false` | `true` checks the link's URL, a `/path` or an absolute URL checks that. Up means any answer below 500 (a login page counts). |
| `featured`    | `false` | Shown under "Most-used links" on the home page (the first links when none is featured). |
| `keywords`    | `[]`    | Extra words search finds it by. |

### CA certificates

| Field         | Default | Meaning |
|---------------|---------|---------|
| `name`        | *(required)* | ID; the file is served as `/ca/<name>.crt`. |
| `file`        | *(required)* | PEM file, absolute or relative to the config file. May contain several certificates; must not contain a private key. |
| `title`       | the name | Shown on the setup page. |
| `description` | *(none)* | One sentence. |

### Icons

`icon` is either a [Blueprint icon](https://blueprintjs.com/docs/#icons) name
(`box`, `cube`, `git-branch`, …), all of which are bundled, or the name of a
file (`.svg`, `.png`, `.webp`, `.jpg`, `.gif`, `.ico`) in the icons directory:
`DASHI_ICONS`, by default `icons` next to the config file. Files are served at
`/icons/<name>`.

### Validation

When the file is loaded, Dashi checks all of it and reports every problem at
once, with its path and line: unknown keys (with suggestions), missing
required fields, duplicate IDs and keys, references to unknown services, a
host and path claimed twice, invalid URLs and hosts, unknown Blueprint icons,
missing icon and CA files, CA files that aren't PEM certificates or contain a
private key, and anything that looks like a credential (keys such as
`password` or `token`, and values such as tokens, private keys and URLs with
passwords). Problems never repeat a secret's value.

## Server settings

From environment variables or `appsettings.json` (`__` separates levels).

| Environment variable                         | Default                 | Meaning |
|----------------------------------------------|-------------------------|---------|
| `DASHI_CONFIG` (or `Dashi__ConfigPath`)      | `/etc/dashi/dashi.yaml` | The config file. |
| `DASHI_ICONS` (or `Dashi__IconsPath`)        | `icons` next to the config | The icons directory. |
| `Dashi__Probe__IntervalSeconds`              | `20`                    | Seconds between rounds of checks; the UI refreshes as often. |
| `Dashi__Probe__TimeoutSeconds`               | `5`                     | Seconds a check may take. |
| `Dashi__Probe__Concurrency`                  | `8`                     | Checks at the same time. |
| `Dashi__Probe__Domains`                      | `true`                  | Also check every domain from the server. |
| `Dashi__Reload__Watch`                       | `true`                  | Watch the config's directory for changes. |
| `Dashi__Reload__PollSeconds`                 | `5`                     | Also compare the files' content this often (`0`: never). |
| `Dashi__WebRoot`                             | `wwwroot`               | The built web UI. |
| `ASPNETCORE_HTTP_PORTS`                      | `8080`                  | HTTP port(s). |
| `ASPNETCORE_HTTPS_PORTS`                     |                         | HTTPS port(s), e.g. `8443`. |
| `ASPNETCORE_Kestrel__Certificates__Default__Path` / `__KeyPath` | | TLS certificate and key (PEM). |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED`        | `true` (in the image)   | Honour `X-Forwarded-*` from a reverse proxy. |
| `SSL_CERT_DIR`                               | `/etc/ssl/certs`        | Extra trusted CA directories for the checks, e.g. `/etc/ssl/certs:/etc/dashi/ca`. |
| `Logging__Console__FormatterName`            | `simple` (one line)     | `json` for JSON lines. |

**Internal CA for the checks**: Dashi checks services over TLS against the OS
trust store. Either bake the CA into the image (see the comment in
`Dockerfile`) or mount it and add its directory to `SSL_CERT_DIR`, as
`deploy/docker-compose.yml` does.

## What "check my machine" proves

The setup page's button makes the browser request every domain's probe URL
itself, with `fetch(url, {mode: 'no-cors'})` and a timeout. When the machine
can't reach the public internet (an air-gapped network, or one that only lets
traffic through to its own mirrors), any answer means two things at once: this
machine's DNS points the name at an internal service, **and** the browser
trusts that service's certificate. Where the public internet is reachable, an
answer may come from the public service instead, so it only shows that the
name resolves and its certificate is trusted. Dashi's own checks run
alongside, from the server's position.

What it doesn't prove:

* **Which of the two failed.** `no-cors` answers are opaque, and browsers hide
  DNS and certificate errors from pages. "Unreachable" means one or the other.
* **Other programs.** Node.js, Java, Python and Firefox can keep their own trust
  stores, so "reachable in the browser" doesn't yet mean "works for npm". The
  setup page has the steps for each and a `curl` line to test from a terminal.

The Content-Security-Policy's `connect-src` lists exactly these probe origins
(generated from the config), and nothing else. The browser's console shows a
"failed to load resource" line for every probe that answers with an error
status (a registry's `401`) or doesn't answer; that is expected.

## HTTP API

Everything is anonymous and read-only.

| Method | Path                          | Purpose |
|--------|-------------------------------|---------|
| GET    | `/api/catalog`                | The whole public model: title, notice, categories, services, ecosystems, domains, links, CA metadata, Dashi's version. |
| GET    | `/api/status`                 | Health of services, links and domains (state, latency, last error, last change), and the last config load with its problems. |
| GET    | `/api/resolve?q=`             | Which domain, ecosystem and service answer an address, or `mirrored: false` with the request link. `400` for garbage. |
| GET    | `/api/domains.txt`            | Every domain's host, one per line (for DNS and certificate tooling). |
| GET    | `/ca/{name}.crt`              | A CA certificate (PEM, `application/x-x509-ca-cert`). |
| GET    | `/icons/{file}`               | An icon from the icons directory. |
| GET    | `/health/live`, `/health/ready` | Liveness; readiness (a valid config is loaded). |

```bash
curl -s "http://dashi.corp.example/api/resolve?q=nginx:1.27"
```

```json
{"query":"nginx:1.27","kind":"image","host":"docker.io","port":null,"path":"/library/nginx",
 "normalized":"docker.io/library/nginx:1.27","mirrored":true,
 "message":"docker.io is answered by Container registry.","domain":"docker.io",
 "wildcard":false,"ecosystem":"containers","service":"container-registry","note":null,
 "request":"https://requests.corp.example/"}
```

The resolver accepts URLs with any scheme, `host`, `host:port`, `host/path`,
`git@host:org/repo.git`, and container image references, normalised the way
Docker does (`nginx` is `docker.io/library/nginx`; `docker.io`,
`index.docker.io` and `registry-1.docker.io` are the same registry). Hosts are
case-insensitive and port 443 is ignored. Of the matching domains the most
specific wins: an exact host beats a wildcard, and a longer path prefix beats a
shorter one (segment-wise).

```bash
curl -s http://dashi.corp.example/api/domains.txt | head -3
curl -s http://dashi.corp.example/api/status | jq '.services | map_values(.state)'
```

Unknown paths under `/api`, `/ca`, `/icons`, `/health` and `/assets` are `404`,
never the web UI.

## Operations

* **Behind a reverse proxy** (the usual case): terminate TLS at the proxy and
  forward to port 8080 with the `Host` header and `X-Forwarded-For` /
  `X-Forwarded-Proto` (`ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` is set in the
  image). Serve Dashi at the root of its own host name (e.g.
  `dashi.corp.example`); it doesn't support a path prefix. Don't let the proxy
  replace Dashi's `Content-Security-Policy`.
* **TLS in Dashi itself**: set `ASPNETCORE_HTTPS_PORTS=8443` and the Kestrel
  certificate variables (PEM).
* **Reload**: Dashi watches the config's directory and also compares the
  config and CA files by content every few seconds, so edits, files replaced by
  editors or tooling, and Kubernetes ConfigMap updates (a swap of the `..data`
  symlink) are all picked up. **Mount the directory, not the file**: a bind
  mount of a single file keeps showing the old file once it is replaced. A
  change with problems is logged and shown on the status page; the last valid
  config stays live. At startup, an invalid config stops Dashi with exit code 1
  and the list of problems.
* **Multiple instances**: nothing is shared. Each instance reads the file and
  checks on its own; run as many as you like behind a load balancer.
* **Container**: runs as an unprivileged user and works with a read-only root
  filesystem (`--read-only --tmpfs /tmp`). The image's health check can use
  `/health/ready` (see `deploy/docker-compose.yml`).
* **Content-Security-Policy**: `default-src 'self'`, `script-src 'self'`,
  `style-src 'self'`, `img-src 'self' data:`, `font-src 'self'`,
  `connect-src 'self'` plus the probe origins, `object-src 'none'`,
  `base-uri 'none'`, `frame-ancestors 'none'`; no `unsafe-*`. Icons and CA
  files get `default-src 'none'; sandbox`. Every response also has
  `X-Content-Type-Options: nosniff`, `Referrer-Policy: same-origin` and
  `X-Frame-Options: DENY`, and over HTTPS `Cross-Origin-Opener-Policy:
  same-origin` (browsers reject it on plain http).
* **Caching**: `/assets/*` (file names carry a content hash) is
  `public, max-age=31536000, immutable`; everything else (`index.html`,
  `/api/*`, `/ca/*`, `/icons/*`) is `no-cache`.
* **Logs**: one line per config load and per state change (a service going
  down or coming back), not per check or request.
* **Checks**: each check opens a new connection (so DNS and TLS are really
  checked again) and doesn't follow redirects. Services are up for a 2xx
  answer, links for anything below 500, domains for any HTTP answer at all
  (a registry's `401` included); DNS, TLS and connection errors and timeouts
  are down, with the reason.

## Limitations

* No package lookup yet ("is `lodash@4.17.21` here?"); the ecosystem page has a
  placeholder for services with a `protocol`.
* "Check my machine" can't tell DNS failures from certificate failures, and
  only tests the browser (see [above](#what-check-my-machine-proves)).
* Wildcard domains are checked only through an explicit `probe` URL.
* Dashi must be served at the root of a host name.
* The install steps for Windows and macOS are the standard commands; they are
  not tested by `e2e/install-steps.sh`, which runs the Linux ones in containers.

## Development

```bash
dotnet test                                    # the API; needs no services
cd dashi-web && yarn install && yarn test      # the web UI (Vitest)
yarn lint                                      # strict tsc, ESLint, Prettier
```

Run the API and the Vite dev server together; Vite proxies `/api`, `/ca`,
`/icons` and `/health` to the API:

```bash
deploy/demo-ca.sh                              # the example config needs a CA file
dotnet run --project Dashi.Api                 # http://localhost:5070, serves examples/dashi.yaml
cd dashi-web && yarn dev                       # http://localhost:5173
```

`appsettings.Development.json` points at `examples/dashi.yaml`. Run the API
with `dotnet run --project …` (or from its output directory), so that the
settings files and `wwwroot` are found.

* **Blueprint icons**: the server validates `icon:` names against
  `Dashi.Api/Catalog/BlueprintIcons.txt`. After upgrading `@blueprintjs/icons`,
  run `yarn icons` in `dashi-web` (a test fails until you do).
* **Browser tests** (`e2e/`, Playwright, Chromium and Firefox): every page in
  light and dark, at desktop and phone width, with screenshots; no console
  errors, no CSP violations, no requests anywhere but Dashi; the omnibar,
  keyboard navigation and themed overlays.

  ```bash
  cd e2e && yarn install
  podman run --rm --network host --ipc host -v "$PWD:/e2e:z" -w /e2e \
    -e DASHI_URL=http://127.0.0.1:8080 mcr.microsoft.com/playwright:v1.65.2-noble \
    npx playwright test
  ```
* **Offline simulation**: `e2e/offline.sh` runs Dashi with the example
  config, real npm, NuGet and JetBrains plugin registries (the open-source
  Noodle, Nugget and Jetpack images), nginx stand-ins for the other services
  and a browser that trusts only a throwaway CA, all on a podman `--internal`
  network without internet access. It checks health, outages, removed DNS
  names, "check my machine", reloads and invalid edits.
* **Install steps**: `e2e/install-steps.sh` runs the setup page's Linux steps
  (Fedora, Debian, Firefox/NSS, Node.js, Java, Python, git, containers) in
  containers against a server with a throwaway CA.
* **Logo**: `python3 assets/make-logo.py` writes `assets/logo.svg`; the
  favicons in `dashi-web/public` are rendered from it.

Build the image with `docker build .` (both test suites run during the build;
`--build-arg SKIP_TESTS=true` skips them).

### Releases

Publishing a GitHub release with a tag like `v0.1.0` runs
`.github/workflows/release.yml`: it runs the tests, builds the image for
`linux/amd64` and `linux/arm64` and pushes it to
`ghcr.io/linus-berg/dashi/api` as `0.1.0`, `0.1` and `latest` (prereleases
such as `v0.2.0-rc.1` only get their own tag; `X` tags start at `v1.0.0`). The
version is stamped into the build and reported by `/api/catalog` and
`/health/live`. Pull requests run `.github/workflows/ci.yml`.

Code style follows `Dashi.sln.DotSettings` (Rider / ReSharper) and
`dashi-web/.prettierrc`.
