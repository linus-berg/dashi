using Dashi.Api.Catalog;
using Dashi.Api.Resolving;

namespace Dashi.Tests;

public sealed class ResolverTests : IDisposable {
  private const string C_CONFIG_ = """
                                   services:
                                     noodle: { title: Noodle, url: "https://npm.corp.example" }
                                     bento: { title: Bento, url: "https://bento.corp.example" }
                                     git: { title: Git mirror, url: "https://git.corp.example" }
                                     files: { title: Files, url: "https://files.corp.example" }
                                     charts: { title: Charts, url: "https://charts.corp.example" }
                                   ecosystems:
                                     npm:
                                       title: npm
                                       service: noodle
                                       domains: [registry.npmjs.org]
                                     containers:
                                       title: Containers
                                       service: bento
                                       domains: [registry-1.docker.io, ghcr.io, localhost.example.org]
                                     git:
                                       title: Git
                                       service: git
                                       domains: [github.com, raw.githubusercontent.com]
                                     downloads:
                                       title: Downloads
                                       service: files
                                       domains:
                                         - "*.githubusercontent.com"
                                         - "*.cdn.example.org"
                                         - "*.example.org"
                                         - github.com/org/repo/releases
                                     helm:
                                       title: Helm
                                       service: charts
                                       domains:
                                         - charts.example.net/stable
                                         - charts.example.net/stable/special
                                   """;

  private readonly PortalCatalog catalog_;
  private readonly TestFiles files_ = new();

  public ResolverTests() {
    catalog_ = files_.ReadValid(C_CONFIG_);
  }

  public void Dispose() {
    files_.Dispose();
  }

  [Theory]
  // Hosts, any scheme, case and the standard ports.
  [InlineData("https://registry.npmjs.org/express", "registry.npmjs.org")]
  [InlineData("registry.npmjs.org", "registry.npmjs.org")]
  [InlineData("REGISTRY.NPMJS.ORG/Express", "registry.npmjs.org")]
  [InlineData("registry.npmjs.org:443", "registry.npmjs.org")]
  [InlineData("https://registry.npmjs.org:443/-/ping", "registry.npmjs.org")]
  [InlineData("http://registry.npmjs.org/", "registry.npmjs.org")]
  [InlineData("git+https://github.com/org/repo.git", "github.com")]
  [InlineData("git@github.com:org/repo.git", "github.com")]
  [InlineData("oci://ghcr.io/org/charts/app", "ghcr.io")]
  [InlineData("github.com/org/repo", "github.com")]
  // Longer path prefixes beat shorter ones, segment-wise.
  [InlineData(
    "github.com/org/repo/releases/download/v1/app.tgz",
    "github.com/org/repo/releases"
  )]
  [InlineData("github.com/org/repo/releases-notes", "github.com")]
  [InlineData(
    "https://charts.example.net/stable/index.yaml",
    "charts.example.net/stable"
  )]
  [InlineData(
    "https://charts.example.net/stable/special/x.tgz",
    "charts.example.net/stable/special"
  )]
  [InlineData("https://charts.example.org/incubator", "*.example.org")]
  // Exact hosts beat wildcards; longer wildcards beat shorter ones.
  [InlineData(
    "raw.githubusercontent.com/org/repo/main/README.md",
    "raw.githubusercontent.com"
  )]
  [InlineData(
    "objects.githubusercontent.com/github-production-release-asset/1",
    "*.githubusercontent.com"
  )]
  [InlineData("a.cdn.example.org", "*.cdn.example.org")]
  [InlineData("cdn.example.org", "*.example.org")]
  // Image references, normalised the way Docker does.
  [InlineData("nginx", "registry-1.docker.io")]
  [InlineData("nginx:1.27", "registry-1.docker.io")]
  [InlineData(
    "library/nginx@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
    "registry-1.docker.io"
  )]
  [InlineData("org/app:1", "registry-1.docker.io")]
  [InlineData("docker.io/org/app", "registry-1.docker.io")]
  [InlineData("index.docker.io/library/nginx", "registry-1.docker.io")]
  [InlineData("docker://nginx:latest", "registry-1.docker.io")]
  [InlineData("ghcr.io/org/app:1.2", "ghcr.io")]
  public void FindsTheMostSpecificDomain(string query, string domain) {
    Assert.True(
      AddressResolver.TryParse(
        query,
        out ParsedAddress? address,
        out string error
      ),
      error
    );
    Resolution resolution = AddressResolver.Resolve(catalog_, address!);
    Assert.Equal(domain, resolution.Domain?.Id);
  }

  [Theory]
  [InlineData("nginx", "docker.io/library/nginx", AddressKind.IMAGE)]
  [InlineData("nginx:1.27", "docker.io/library/nginx:1.27", AddressKind.IMAGE)]
  [InlineData("org/app:1", "docker.io/org/app:1", AddressKind.IMAGE)]
  [InlineData(
    "registry-1.docker.io/org/app:1",
    "docker.io/org/app:1",
    AddressKind.IMAGE
  )]
  [InlineData("ghcr.io/org/app:1.2", "ghcr.io/org/app:1.2", AddressKind.IMAGE)]
  [InlineData(
    "localhost:5000/app:dev",
    "localhost:5000/app:dev",
    AddressKind.IMAGE
  )]
  [InlineData(
    "registry.npmjs.org/express",
    "registry.npmjs.org/express",
    AddressKind.HOST
  )]
  [InlineData(
    "https://registry.npmjs.org/express",
    "https://registry.npmjs.org/express",
    AddressKind.URL
  )]
  public void NormalisesAddresses(string query, string normalized,
                                  AddressKind kind) {
    Assert.True(
      AddressResolver.TryParse(query, out ParsedAddress? address, out _)
    );
    Assert.Equal(normalized, address!.Normalized);
    Assert.Equal(kind, address.Kind);
  }

  [Theory]
  [InlineData("pypi.org/simple/requests", "pypi.org is not mirrored")]
  [InlineData("githubusercontent.com", "githubusercontent.com is not mirrored")]
  [InlineData("a.b.githubusercontent.com", "is not mirrored")]
  [InlineData("quay.io/org/app:1", "quay.io is not mirrored")]
  [InlineData("registry.npmjs.org:8080/express", "port 8080")]
  [InlineData(
    "https://charts.example.net/incubator",
    "charts.example.net is not mirrored"
  )]
  [InlineData(
    "https://charts.example.net/stablex",
    "charts.example.net is not mirrored"
  )]
  public void ReportsWhatIsNotMirrored(string query, string message) {
    Assert.True(
      AddressResolver.TryParse(
        query,
        out ParsedAddress? address,
        out string error
      ),
      error
    );
    Resolution resolution = AddressResolver.Resolve(catalog_, address!);
    Assert.Null(resolution.Domain);
    Assert.Contains(message, resolution.Message);
  }

  [Theory]
  [InlineData("")]
  [InlineData("   ")]
  [InlineData("not a url")]
  [InlineData("!!!")]
  [InlineData("https://")]
  [InlineData("https://bad_host.example.org/")]
  [InlineData("registry.npmjs.org:99999")]
  [InlineData("nginx@sha256:short")]
  [InlineData("Nginx:Latest:x")]
  [InlineData("*.githubusercontent.com")]
  public void RejectsGarbage(string query) {
    Assert.False(AddressResolver.TryParse(query, out _, out string error));
    Assert.NotEmpty(error);
  }

  [Fact]
  public void RejectsVeryLongInput() {
    Assert.False(
      AddressResolver.TryParse(new string('a', 3000), out _, out string error)
    );
    Assert.Contains("longer than", error);
  }
}