/**
 * How to trust the internal CA, per operating system and tool. Built in:
 * they don't depend on the config, only on the certificate's file name and
 * download URL.
 */

export interface InstallStep {
  label: string;
  code?: string;
  /** Markdown. */
  note?: string;
}

export interface InstallGuide {
  id: string;
  title: string;
  intro?: string;
  steps: InstallStep[];
}

export interface CaFileRef {
  fileName: string;
  url: string;
  /** The certificate's common name, as trust stores list it. */
  commonName?: string;
}

const download = (ca: CaFileRef): InstallStep => ({
  label: 'Download the certificate',
  code: `curl -fsSLo ${ca.fileName} ${ca.url}`,
  note: ca.url.startsWith('https:')
    ? `If curl refuses because it doesn't trust the certificate yet, add \`-k\` once and compare the fingerprint with the one above: \`openssl x509 -noout -fingerprint -sha256 -in ${ca.fileName}\``
    : undefined,
});

export function installGuides(ca: CaFileRef): InstallGuide[] {
  const file = ca.fileName;
  const name = file.replace(/\.crt$/, '');
  return [
    {
      id: 'fedora',
      title: 'Fedora / RHEL',
      intro:
        "Also CentOS Stream, Rocky and Alma Linux. Most programs then trust it, including the distribution's own Java and Python.",
      steps: [
        download(ca),
        {
          label: 'Add it to the system trust store',
          code: `sudo cp ${file} /etc/pki/ca-trust/source/anchors/\nsudo update-ca-trust`,
        },
        {
          label: 'Check',
          code: `trust list --filter=ca-anchors | grep -A2 '${ca.commonName ?? name}'`,
          note: 'Shows the certificate once it is installed.',
        },
      ],
    },
    {
      id: 'debian',
      title: 'Debian / Ubuntu',
      intro: 'The file must end in `.crt`.',
      steps: [
        download(ca),
        {
          label: 'Add it to the system trust store',
          code: `sudo cp ${file} /usr/local/share/ca-certificates/${file}\nsudo update-ca-certificates`,
          note: 'Prints `1 added`. The certificate is then part of `/etc/ssl/certs/ca-certificates.crt`.',
        },
      ],
    },
    {
      id: 'windows',
      title: 'Windows',
      intro:
        'In PowerShell as administrator. Group Policy can do the same for the whole fleet.',
      steps: [
        {
          label: 'Download the certificate',
          code: `curl.exe -fsSLo ${file} ${ca.url}`,
        },
        {
          label: 'Add it to the trusted root CAs of the machine',
          code: `certutil -addstore -f Root ${file}`,
        },
        {
          label: 'Or, without administrator rights, for your user only',
          code: `certutil -user -addstore Root ${file}`,
          note: 'Windows asks you to confirm.',
        },
      ],
    },
    {
      id: 'macos',
      title: 'macOS',
      steps: [
        download(ca),
        {
          label: 'Add it to the System keychain as a trusted root',
          code: `sudo security add-trusted-cert -d -r trustRoot -k /Library/Keychains/System.keychain ${file}`,
        },
      ],
    },
    {
      id: 'firefox',
      title: 'Firefox',
      intro:
        "Firefox has its own certificate store and doesn't always use the system's.",
      steps: [
        {
          label: 'By hand',
          note: `Settings → Privacy & Security → Certificates → **View Certificates…** → Authorities → **Import…**, choose \`${file}\` and tick *Trust this CA to identify websites*.`,
        },
        {
          label: 'Windows and macOS: use the system store',
          note: 'In `about:config`, set `security.enterprise_roots.enabled` to `true`. Firefox then trusts what the steps for your OS installed.',
        },
        {
          label: 'Linux, for every profile (administrators)',
          code: `sudo mkdir -p /etc/firefox/policies\nsudo tee /etc/firefox/policies/policies.json <<'EOF'\n{"policies": {"Certificates": {"Install": ["/usr/local/share/ca-certificates/${file}"]}}}\nEOF`,
          note: 'Point `Install` at wherever the certificate is installed. Restart Firefox; `about:policies` shows the policy.',
        },
        {
          label: 'Or add it to a profile with NSS tools (Firefox closed)',
          code: `certutil -A -n ${name} -t "C,," -i ${file} -d sql:$HOME/.mozilla/firefox/<profile>`,
          note: '`certutil` comes with `nss-tools` (Fedora) or `libnss3-tools` (Debian/Ubuntu).',
        },
      ],
    },
    {
      id: 'node',
      title: 'Node.js',
      intro:
        "Node.js doesn't use the system store by default, so npm, Yarn, pnpm and bun need one of these.",
      steps: [
        {
          label: 'Trust the certificate in addition to the built-in CAs',
          code: `export NODE_EXTRA_CA_CERTS=$HOME/${file}`,
          note:
            'Put it in your shell profile. In images: `ENV NODE_EXTRA_CA_CERTS=/usr/local/share/ca-certificates/' +
            file +
            '`.',
        },
        {
          label: 'Or, with Node.js 22.15+ / 23.8+, use the system store',
          code: 'export NODE_OPTIONS=--use-system-ca',
          note: 'After installing the certificate system wide (see your OS).',
        },
      ],
    },
    {
      id: 'java',
      title: 'Java',
      intro:
        'JDKs bring their own trust store (`cacerts`). Distribution JDKs on Fedora/RHEL and Debian/Ubuntu follow the system store; others need this.',
      steps: [
        {
          label: "Import it into the JDK's trust store",
          code: `sudo keytool -importcert -noprompt -cacerts -storepass changeit -alias ${name} -file ${file}`,
          note: '`-cacerts` needs Java 9 or later. Repeat for every JDK you use (e.g. after an upgrade).',
        },
        {
          label: 'Check',
          code: `keytool -list -cacerts -storepass changeit -alias ${name}`,
        },
      ],
    },
    {
      id: 'python',
      title: 'Python',
      intro:
        "Install the certificate system wide first. Python's own `ssl` module (urllib) and current pip versions then trust it. `requests` brings its own CA bundle (certifi), so point it at the system one.",
      steps: [
        {
          label: 'requests (and libraries built on it)',
          code: 'export REQUESTS_CA_BUNDLE=/etc/ssl/certs/ca-certificates.crt',
          note: 'On Fedora/RHEL: `/etc/pki/tls/certs/ca-bundle.crt`.',
        },
        {
          label: 'Older pip versions',
          code: 'pip config set global.cert /etc/ssl/certs/ca-certificates.crt',
          note: 'Recent pip uses the system store by itself. Or `export PIP_CERT=...` for one shell.',
        },
      ],
    },
    {
      id: 'git',
      title: 'git',
      intro:
        'On Linux, git uses the system store: installing it there is enough.',
      steps: [
        {
          label: 'Windows: use the Windows certificate store',
          code: 'git config --global http.sslBackend schannel',
        },
        {
          label: 'Or trust this certificate for git only',
          code: `git config --global http.sslCAInfo $HOME/${file}`,
          note: "This replaces git's CA bundle: only the internal CA is trusted for https remotes.",
        },
      ],
    },
    {
      id: 'containers',
      title: 'Docker / Podman',
      intro: 'Docker and Podman on Linux use the system store for registries.',
      steps: [
        {
          label: 'Docker: restart the daemon after installing system wide',
          code: 'sudo systemctl restart docker',
        },
        {
          label: 'Or trust it for one registry only',
          code: `sudo mkdir -p /etc/docker/certs.d/<registry>\nsudo cp ${file} /etc/docker/certs.d/<registry>/ca.crt`,
          note: 'Podman reads `/etc/containers/certs.d/<registry>/` the same way. Replace `<registry>` with the host, e.g. `ghcr.io`.',
        },
        {
          label:
            'Images that download things at build time (Debian, Ubuntu, Alpine)',
          code: `COPY ${file} /usr/local/share/ca-certificates/${file}\nRUN update-ca-certificates`,
          note:
            'On Fedora/UBI images: `COPY ' +
            file +
            ' /etc/pki/ca-trust/source/anchors/` and `RUN update-ca-trust`. Alpine needs the `ca-certificates` package.',
        },
      ],
    },
  ];
}
