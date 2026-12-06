using Dashi.Api.Catalog;

namespace Dashi.Tests;

/// <summary>Parsing the config file and every validation problem.</summary>
public sealed class ConfigTests : IDisposable {
  private readonly TestFiles files_ = new();

  public void Dispose() {
    files_.Dispose();
  }

  private ConfigProblem Single(string yaml) {
    CatalogReadResult result = files_.Read(yaml);
    Assert.Null(result.Catalog);
    return Assert.Single(result.Problems);
  }

  private static void AssertProblem(ConfigProblem problem,
                                    string path,
                                    int line,
                                    string message) {
    Assert.Equal(path, problem.Path);
    Assert.Equal(line, problem.Line);
    Assert.Contains(message, problem.Message);
  }

  [Fact]
  public void ReadsAFullConfig() {
    files_.Write("ca/second.crt", TestCertificates.CreateCaPem("Second CA"));
    PortalCatalog catalog = files_.ReadValid(
      """
      title: Developer services
      notice:
        level: warning
        text: "Maintenance on **Thursday**."
      categories: [Package registries, Files]
      request: https://wiki.corp.example/request
      services:
        noodle:
          title: npm registry (Noodle)
          url: https://npm.corp.example
          docs: https://github.com/linus-berg/noodle
          icon: noodle.svg
          protocol: npm
        files:
          title: File archive
          url: https://files.corp.example/archive/
          health: /status
        quiet:
          title: Unchecked
          url: https://quiet.corp.example
          health: false
      ecosystems:
        npm:
          title: npm
          category: Package registries
          icon: box
          service: noodle
          description: npm with stock configuration.
          clients: [npm, Yarn classic]
          domains:
            - registry.npmjs.org
            - host: Registry.Yarnpkg.com
              note: Yarn's default registry.
              probe: /-/ping
          setup:
            - label: Node uses its own CA bundle
              code: export NODE_EXTRA_CA_CERTS=/path/to/ca.crt
          notes: |
            `npm audit` works once advisory data has been imported.
          limitations:
            - No accounts.
          request: https://wiki.corp.example/request-a-package
        helm:
          title: Helm
          service: files
          domains:
            - prometheus-community.github.io/helm-charts/
            - host: "*.githubusercontent.com"
              probe: https://objects.githubusercontent.com/
            - host: other.example.org
              service: noodle
              probe: false
      links:
        - title: CyberChef
          url: https://cyberchef.corp.example
          category: Developer tools
          icon: wrench
          health: true
          featured: true
          keywords: [base64]
        - id: wiki
          title: Team wiki
          url: https://wiki.corp.example
      ca:
        - name: test-ca
          file: ca/test-ca.crt
        - name: second
          title: Second CA
          file: ca/second.crt
      """
    );

    Assert.Equal("Developer services", catalog.Title);
    Assert.Equal(NoticeLevel.WARNING, catalog.Notice!.Level);
    Assert.Equal(
      ["Package registries", "Files", "Other", "Developer tools", "Links"],
      catalog.Categories
    );
    Assert.Equal(
      "https://npm.corp.example/health/ready",
      catalog.FindService("noodle")!.HealthUrl!.AbsoluteUri
    );
    Assert.Equal(
      "https://files.corp.example/status",
      catalog.FindService("files")!.HealthUrl!.AbsoluteUri
    );
    Assert.Null(catalog.FindService("quiet")!.HealthUrl);
    Assert.Equal("noodle.svg", catalog.FindService("noodle")!.Icon!.File);

    EcosystemEntry npm = catalog.Ecosystems.Single(e => e.Id == "npm");
    Assert.Equal("box", npm.Icon!.Blueprint);
    Assert.Equal(["npm", "Yarn classic"], npm.Clients);
    Assert.Equal("Node uses its own CA bundle", Assert.Single(npm.Setup).Label);
    Assert.Equal(["No accounts."], npm.Limitations);

    DomainEntry yarn =
      catalog.Domains.Single(d => d.Id == "registry.yarnpkg.com");
    Assert.Equal(
      "https://registry.yarnpkg.com/-/ping",
      yarn.ProbeUrl!.AbsoluteUri
    );
    Assert.Equal("noodle", yarn.ServiceId);
    DomainEntry charts = catalog.Domains.Single(d => d.Path == "/helm-charts");
    Assert.Equal("prometheus-community.github.io", charts.Host);
    Assert.Equal(
      "https://prometheus-community.github.io/helm-charts",
      charts.ProbeUrl!.AbsoluteUri
    );
    DomainEntry wildcard = catalog.Domains.Single(d => d.IsWildcard);
    Assert.Equal(
      "https://objects.githubusercontent.com/",
      wildcard.ProbeUrl!.AbsoluteUri
    );
    DomainEntry other =
      catalog.Domains.Single(d => d.Host == "other.example.org");
    Assert.Equal("noodle", other.ServiceId);
    Assert.Equal("helm", other.EcosystemId);
    Assert.Null(other.ProbeUrl);

    Assert.Equal(["cyberchef", "wiki"], catalog.Links.Select(l => l.Id));
    Assert.Equal(
      "https://cyberchef.corp.example/",
      catalog.Links[0].HealthUrl!.AbsoluteUri
    );
    Assert.Null(catalog.Links[1].HealthUrl);
    Assert.Equal("Links", catalog.Links[1].Category);

    Assert.Equal(["test-ca", "second"], catalog.Cas.Select(c => c.Name));
    Assert.Equal("Second CA", catalog.Cas[1].Title);
    Assert.Equal(
      // Only domains: links are checked by the server, not the browser.
      "https://objects.githubusercontent.com https://prometheus-community.github.io https://registry.npmjs.org https://registry.yarnpkg.com",
      string.Join(" ", catalog.ProbeOrigins())
    );
  }

  [Fact]
  public void AppliesDefaults() {
    PortalCatalog catalog = files_.ReadValid(TestFiles.C_MINIMAL_CONFIG);
    Assert.Equal("Test portal", catalog.Title);
    Assert.Null(catalog.Notice);
    Assert.Equal("Other", catalog.Ecosystems[0].Category);
    Assert.Equal(
      "https://registry.npmjs.org/",
      catalog.Domains[0].ProbeUrl!.AbsoluteUri
    );
    Assert.Equal(16, catalog.Revision.Length);
  }

  [Fact]
  public void APlainTextNoticeIsInfo() {
    PortalCatalog catalog = files_.ReadValid(
      TestFiles.C_MINIMAL_CONFIG + "\nnotice: Hello **there**"
    );
    Assert.Equal(
      new Notice(NoticeLevel.INFO, "Hello **there**"),
      catalog.Notice
    );
  }

  [Fact]
  public void ReportsUnknownKeysWithSuggestions() {
    ConfigProblem problem = Single(
      """
      title: x
      services:
        noodle:
          titel: Noodle
          title: Noodle
          url: https://npm.corp.example
      """
    );
    AssertProblem(
      problem,
      "services.noodle.titel",
      4,
      "unknown key 'titel' (did you mean 'title'?)"
    );
  }

  [Fact]
  public void ReportsMissingRequiredFields() {
    CatalogReadResult result = files_.Read(
      """
      services:
        noodle:
          title: Noodle
      ecosystems:
        npm:
          service: noodle
      links:
        - url: https://x.corp.example
      ca:
        - name: corp
      """
    );
    Assert.Equal(
      [
        "services.noodle.url: missing required field 'url' (line 3)",
        "ecosystems.npm.title: missing required field 'title' (line 6)",
        "links[0].title: missing required field 'title' (line 8)",
        "ca[0].file: missing required field 'file' (line 10)"
      ],
      result.Problems.Select(p => $"{p.Path}: {p.Message} (line {p.Line})")
    );
  }

  [Fact]
  public void ReportsDuplicateIds() {
    files_.Write("ca/other.crt", TestCertificates.CreateCaPem("Other"));
    CatalogReadResult result = files_.Read(
      """
      services:
        noodle:
          title: Noodle
          url: https://npm.corp.example
        noodle:
          title: Noodle again
          url: https://npm2.corp.example
      links:
        - title: Wiki
          url: https://wiki.corp.example
        - title: wiki
          url: https://wiki2.corp.example
      ca:
        - name: corp
          file: ca/test-ca.crt
        - name: corp
          file: ca/other.crt
      """
    );
    Assert.Equal(3, result.Problems.Count);
    AssertProblem(
      result.Problems[0],
      "services.noodle",
      5,
      "duplicate ID 'noodle' (first on line 2)"
    );
    AssertProblem(
      result.Problems[1],
      "links[1].title",
      11,
      "duplicate link ID 'wiki' (first on line 9)"
    );
    AssertProblem(
      result.Problems[2],
      "ca[1].name",
      16,
      "duplicate CA name 'corp' (first on line 14)"
    );
  }

  [Fact]
  public void ReportsDuplicateKeysInAnEntry() {
    ConfigProblem problem = Single(
      """
      title: One
      title: Two
      """
    );
    AssertProblem(
      problem,
      "title",
      2,
      "duplicate key 'title' (first on line 1)"
    );
  }

  [Fact]
  public void ReportsUnknownServices() {
    CatalogReadResult result = files_.Read(
      """
      services:
        noodle:
          title: Noodle
          url: https://npm.corp.example
      ecosystems:
        npm:
          title: npm
          service: nodle
          domains: [registry.npmjs.org]
        other:
          title: Other
          domains:
            - host: example.org
              service: nugget
            - example.net
      """
    );
    Assert.Equal(3, result.Problems.Count);
    AssertProblem(
      result.Problems[0],
      "ecosystems.npm.service",
      8,
      "unknown service 'nodle' (did you mean 'noodle'?)"
    );
    AssertProblem(
      result.Problems[1],
      "ecosystems.other.domains[0].service",
      14,
      "unknown service 'nugget'"
    );
    AssertProblem(
      result.Problems[2],
      "ecosystems.other.domains[1]",
      15,
      "no service answers example.net"
    );
  }

  [Fact]
  public void ReportsDomainsClaimedTwice() {
    CatalogReadResult result = files_.Read(
      """
      services:
        noodle:
          title: Noodle
          url: https://npm.corp.example
      ecosystems:
        npm:
          title: npm
          service: noodle
          domains:
            - registry.npmjs.org
            - REGISTRY.npmjs.org/
            - charts.example.org/stable
        yarn:
          title: Yarn
          service: noodle
          domains:
            - host: registry.npmjs.org
            - charts.example.org/stable/
            - charts.example.org/incubator
      """
    );
    Assert.Equal(3, result.Problems.Count);
    AssertProblem(
      result.Problems[0],
      "ecosystems.npm.domains[1]",
      11,
      "registry.npmjs.org is listed twice (also on line 10)"
    );
    AssertProblem(
      result.Problems[1],
      "ecosystems.yarn.domains[0].host",
      17,
      "already claimed by ecosystem 'npm' (line 10)"
    );
    AssertProblem(
      result.Problems[2],
      "ecosystems.yarn.domains[1]",
      18,
      "charts.example.org/stable is already claimed"
    );
  }

  [Theory]
  [InlineData("https://registry.npmjs.org", "without a scheme")]
  [InlineData("registry.npmjs.org:8443", "ports are not supported")]
  [InlineData("localhost", "at least two labels")]
  [InlineData("10.1.2.3", "IP addresses are not domains")]
  [InlineData("bad_host.example.org", "letters, digits and hyphens")]
  [InlineData("-bad.example.org", "can't start or end with a hyphen")]
  [InlineData("a.*.example.org", "only a leading '*.' wildcard")]
  [InlineData("*.org", "at least two labels after '*.'")]
  [InlineData("example.org/a/../b", "'..' segments")]
  [InlineData("example.org/a?b=c", "can't contain a query")]
  public void ReportsInvalidHosts(string host, string message) {
    ConfigProblem problem = Single(
      $"""
       services:
         noodle:
           title: Noodle
           url: https://npm.corp.example
       ecosystems:
         npm:
           title: npm
           service: noodle
           domains:
             - "{host}"
       """
    );
    AssertProblem(problem, "ecosystems.npm.domains[0]", 10, message);
  }

  [Theory]
  [InlineData(
    "url: npm.corp.example",
    "services.noodle.url",
    "not an absolute http(s) URL"
  )]
  [InlineData(
    "url: ftp://npm.corp.example",
    "services.noodle.url",
    "not an absolute http(s) URL"
  )]
  [InlineData(
    "url: https://npm.corp.example\n    docs: not a url",
    "services.noodle.docs",
    "not an absolute http(s) URL"
  )]
  [InlineData(
    "url: https://npm.corp.example\n    health: health/ready",
    "services.noodle.health",
    "or use true, false or a /path"
  )]
  public void ReportsInvalidUrls(string fields, string path, string message) {
    ConfigProblem problem = Single(
      $"""
       services:
         noodle:
           title: Noodle
           {fields}
       """
    );
    Assert.Equal(path, problem.Path);
    Assert.Contains(message, problem.Message);
  }

  [Fact]
  public void ReportsInvalidProbes() {
    CatalogReadResult result = files_.Read(
      """
      services:
        files:
          title: Files
          url: https://files.corp.example
      ecosystems:
        downloads:
          title: Downloads
          service: files
          domains:
            - host: "*.githubusercontent.com"
              probe: /
            - host: nodejs.org
              probe: https://example.org/
            - host: dl.k8s.io
              probe: http://dl.k8s.io/
            - host: "*.example.org"
              probe: true
      """
    );
    Assert.Equal(4, result.Problems.Count);
    Assert.Contains("needs an absolute https URL", result.Problems[0].Message);
    Assert.Contains("must be on nodejs.org", result.Problems[1].Message);
    Assert.Contains("must use https", result.Problems[2].Message);
    Assert.Contains("can't be checked as such", result.Problems[3].Message);
  }

  [Fact]
  public void ReportsUnknownBlueprintIcons() {
    ConfigProblem problem = Single(
      """
      services:
        noodle:
          title: Noodle
          url: https://npm.corp.example
          icon: boxx
      """
    );
    AssertProblem(
      problem,
      "services.noodle.icon",
      5,
      "unknown Blueprint icon 'boxx' (did you mean 'box'?)"
    );
  }

  [Theory]
  [InlineData("missing.svg", "icon file 'missing.svg' not found")]
  [InlineData("../noodle.svg", "is not a plain file name")]
  [InlineData("noodle.exe", "icon files must be")]
  public void ReportsBadIconFiles(string icon, string message) {
    ConfigProblem problem = Single(
      $"""
       links:
         - title: Tool
           url: https://tool.corp.example
           icon: "{icon}"
       """
    );
    AssertProblem(problem, "links[0].icon", 4, message);
  }

  [Fact]
  public void ReportsMissingAndInvalidCaFiles() {
    files_.Write("ca/garbage.crt", "this is not a certificate");
    files_.Write(
      "ca/with-key.crt",
      files_.CaPem +
      "-----BEGIN PRIVATE KEY-----\nMIIB\n-----END PRIVATE KEY-----\n"
    );
    File.WriteAllBytes(
      Path.Combine(files_.Root, "ca", "der.cer"),
      [0x30, 0x82, 0x01, 0x0a]
    );
    CatalogReadResult result = files_.Read(
      """
      ca:
        - name: missing
          file: ca/missing.crt
        - name: garbage
          file: ca/garbage.crt
        - name: with-key
          file: ca/with-key.crt
        - name: der
          file: ca/der.cer
      """
    );
    Assert.Equal(4, result.Problems.Count);
    AssertProblem(result.Problems[0], "ca[0].file", 3, "file not found");
    AssertProblem(result.Problems[1], "ca[1].file", 5, "not a PEM certificate");
    AssertProblem(
      result.Problems[2],
      "ca[2].file",
      7,
      "contains a private key"
    );
    AssertProblem(result.Problems[3], "ca[3].file", 9, "the file is DER");
    Assert.Contains(
      Path.Combine(files_.Root, "ca", "missing.crt"),
      result.ReferencedFiles
    );
  }

  [Theory]
  [InlineData(
    "password: hunter2",
    "notice.password",
    "looks like a credential"
  )]
  [InlineData("api_key: abc", "notice.api_key", "looks like a credential")]
  [InlineData(
    "text: \"use ghp_abcdefghijklmnopqrstuvwxyz0123456789\"",
    "notice.text",
    "looks like a GitHub token"
  )]
  [InlineData(
    "text: https://user:s3cret@wiki.corp.example/",
    "notice.text",
    "a URL with a password"
  )]
  [InlineData(
    "text: https://wiki.corp.example/?token=abcdef123",
    "notice.text",
    "a credential in its query"
  )]
  [InlineData(
    "text: \"Authorization: Bearer abcdefghijklmnopqrstu\"",
    "notice.text",
    "Authorization header"
  )]
  [InlineData(
    "text: \"-----BEGIN RSA PRIVATE KEY-----\"",
    "notice.text",
    "a private key"
  )]
  [InlineData("text: AKIAABCDEFGHIJKLMNOP", "notice.text", "an AWS access key")]
  public void RejectsSecrets(string field, string path, string message) {
    CatalogReadResult result = files_.Read(
      $"""
       notice:
         level: info
         {field}
       """
    );
    ConfigProblem problem = Assert.Single(
      result.Problems,
      p => p.Message.Contains(message)
    );
    Assert.Equal(path, problem.Path);
    Assert.Equal(3, problem.Line);
    // Never echo the secret itself.
    Assert.DoesNotContain("hunter2", problem.Message);
    Assert.DoesNotContain("s3cret", problem.Message);
    Assert.DoesNotContain("ghp_", problem.Message);
  }

  [Fact]
  public void AcceptsPlaceholdersThatAreNotSecrets() {
    files_.ReadValid(
      TestFiles.C_MINIMAL_CONFIG.Replace(
        "        title: npm",
        """
                title: npm
                setup:
                  - label: Token for publishing (from your profile)
                    code: npm config set //registry.npmjs.org/:_authToken=${NPM_TOKEN}
                  - label: Proxy with credentials
                    code: export HTTPS_PROXY=http://user:${PASSWORD}@proxy.corp.example:3128
        """
      )
    );
  }

  [Fact]
  public void ReportsYamlSyntaxErrors() {
    ConfigProblem problem = Single(
      """
      title: x
      services:
        noodle:
          title: [unclosed
      """
    );
    // Reported where the parser notices: the end of the unclosed list.
    Assert.InRange(problem.Line, 4, 5);
    Assert.StartsWith("YAML syntax error", problem.Message);
  }

  [Fact]
  public void ReportsTypeMismatches() {
    CatalogReadResult result = files_.Read(
      """
      title: [a, b]
      services: [noodle]
      links:
        title: Wiki
      categories:
        - a: b
      """
    );
    Assert.Equal(
      [
        "title: expected text, found a list",
        "services: expected a mapping of IDs to entries, found a list",
        "links: expected a list, found a mapping",
        "categories[0]: expected text, found a mapping"
      ],
      result.Problems.Select(p => $"{p.Path}: {p.Message}")
    );
  }

  [Fact]
  public void ReportsEveryProblemAtOnce() {
    CatalogReadResult result = files_.Read(
      """
      titel: x
      notice:
        level: urgent
        text: Hi
      services:
        Bad_Id:
          title: x
          url: https://x.corp.example
        noodle:
          url: nope
          protocol: pypi
      ecosystems:
        npm:
          title: npm
          service: missing
          icon: no-such-icon
          domains: [registry.npmjs.org, "bad host"]
      links:
        - title: x
          url: https://x.corp.example
          featured: maybe
      ca:
        - name: corp
          file: nope.crt
      """
    );
    Assert.Equal(
      [
        "titel", "notice.level", "services.Bad_Id", "services.noodle.title",
        "services.noodle.url", "services.noodle.protocol",
        "ecosystems.npm.service", "ecosystems.npm.icon",
        "ecosystems.npm.domains[1]", "links[0].featured", "ca[0].file"
      ],
      result.Problems.Select(p => p.Path)
    );
    Assert.All(result.Problems, p => Assert.True(p.Line > 0));
  }

  [Theory]
  [InlineData("")]
  [InlineData("# only a comment\n")]
  public void ReportsAnEmptyFile(string yaml) {
    ConfigProblem problem = Single(yaml);
    Assert.Equal("the file is empty", problem.Message);
  }

  [Fact]
  public void ReportsASecondDocument() {
    ConfigProblem problem = Single("title: a\n---\ntitle: b\n");
    Assert.Contains("only one YAML document", problem.Message);
    Assert.Equal(2, problem.Line);
  }

  [Fact]
  public void ResolvesAliases() {
    PortalCatalog catalog = files_.ReadValid(
      """
      services:
        noodle:
          title: Noodle
          url: &npm https://npm.corp.example
      links:
        - title: npm registry
          url: *npm
      """
    );
    Assert.Equal("https://npm.corp.example/", catalog.Links[0].Url.AbsoluteUri);
  }

  [Fact]
  public void FormatsProblemsLikeACompiler() {
    ConfigProblem problem = new("services.noodle.url", 12, 10, "not a URL");
    Assert.Equal(
      "dashi.yaml:12:10: services.noodle.url: not a URL",
      problem.Format("dashi.yaml")
    );
    Assert.Equal(
      "services.noodle.url (line 12): not a URL",
      problem.ToString()
    );
  }

  [Fact]
  public void TheExampleConfigIsValid() {
    // examples/dashi.yaml, with a freshly generated CA file in place of the
    // one deploy/demo-ca.sh writes.
    string examples = Path.Combine(RepositoryRoot(), "examples");
    string yaml = File.ReadAllText(Path.Combine(examples, "dashi.yaml"));
    files_.Write("ca/corp-root-ca.crt", files_.CaPem);
    foreach (string icon in
             Directory.GetFiles(Path.Combine(examples, "icons"))) {
      File.Copy(
        icon,
        Path.Combine(files_.IconsDirectory, Path.GetFileName(icon)),
        true
      );
    }

    PortalCatalog catalog = files_.ReadValid(yaml);
    Assert.Contains(catalog.Domains, d => d.Id == "registry.npmjs.org");
    Assert.Contains(
      catalog.Domains,
      d => d.Id == "prometheus-community.github.io/helm-charts"
    );
    Assert.Contains(catalog.Domains, d => d.Id == "*.githubusercontent.com");
  }

  public static string RepositoryRoot() {
    DirectoryInfo? directory = new(AppContext.BaseDirectory);
    while (directory != null &&
           !File.Exists(Path.Combine(directory.FullName, "Dashi.sln"))) {
      directory = directory.Parent;
    }

    return directory?.FullName ??
           throw new InvalidOperationException("Dashi.sln not found");
  }
}