using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Dashi.Api;
using Dashi.Api.Health;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Dashi.Tests;

/// <summary>The HTTP surface: API documents, files, headers and 404s.</summary>
public sealed class HttpTests : IAsyncLifetime {
  private const string C_CONFIG_ = """
                                   title: Test services
                                   notice:
                                     level: warning
                                     text: "Maintenance **today**."
                                   request: https://wiki.corp.example/request
                                   services:
                                     noodle:
                                       title: npm registry (Noodle)
                                       url: https://npm.corp.example
                                       icon: noodle.svg
                                       protocol: npm
                                     files:
                                       title: Files
                                       url: https://files.corp.example
                                       health: false
                                   ecosystems:
                                     npm:
                                       title: npm
                                       service: noodle
                                       icon: box
                                       domains:
                                         - host: registry.npmjs.org
                                           probe: /-/ping
                                         - registry.yarnpkg.com
                                     downloads:
                                       title: Downloads
                                       service: files
                                       request: https://wiki.corp.example/request-files
                                       domains:
                                         - host: "*.githubusercontent.com"
                                           probe: https://objects.githubusercontent.com/
                                         - host: "*.example.org"
                                         - dl.k8s.io
                                   links:
                                     - title: CyberChef
                                       url: https://cyberchef.corp.example
                                       health: true
                                   ca:
                                     - name: test-ca
                                       title: Test Root CA
                                       file: ca/test-ca.crt
                                   """;

  private readonly TestFiles files_ = new();
  private HttpClient client_ = null!;
  private DashiFactory factory_ = null!;

  public Task InitializeAsync() {
    files_.WithConfig(C_CONFIG_);
    factory_ = new DashiFactory(files_);
    client_ = factory_.CreateClient();
    return Task.CompletedTask;
  }

  public async Task DisposeAsync() {
    client_.Dispose();
    await factory_.DisposeAsync();
    files_.Dispose();
  }

  private async Task<JsonElement> GetJsonAsync(string path) {
    HttpResponseMessage response = await client_.GetAsync(path);
    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    Assert.Equal(
      "application/json",
      response.Content.Headers.ContentType?.MediaType
    );
    return JsonDocument.Parse(await response.Content.ReadAsStringAsync())
                       .RootElement;
  }

  private static string Policy(HttpResponseMessage response) {
    return string.Join(
      ";",
      response.Headers.GetValues("Content-Security-Policy")
    );
  }

  [Fact]
  public async Task TheCatalogDescribesEverything() {
    JsonElement catalog = await GetJsonAsync("/api/catalog");
    Assert.Equal("Test services", catalog.GetProperty("title").GetString());
    Assert.Equal("0.0.0-dev", catalog.GetProperty("version").GetString());
    Assert.Equal(
      "warning",
      catalog.GetProperty("notice").GetProperty("level").GetString()
    );
    // DashiFactory slows the checks down; tests run rounds themselves.
    Assert.Equal(
      3600,
      catalog.GetProperty("probe").GetProperty("intervalSeconds").GetDouble(),
      1
    );

    JsonElement noodle = catalog.GetProperty("services")[0];
    Assert.Equal("noodle", noodle.GetProperty("id").GetString());
    Assert.Equal(
      "https://npm.corp.example/health/ready",
      noodle.GetProperty("health").GetString()
    );
    Assert.Equal(
      "/icons/noodle.svg",
      noodle.GetProperty("icon").GetProperty("url").GetString()
    );
    Assert.Equal("npm", noodle.GetProperty("protocol").GetString());
    Assert.Equal(
      JsonValueKind.Null,
      catalog.GetProperty("services")[1].GetProperty("health").ValueKind
    );

    JsonElement npm = catalog.GetProperty("ecosystems")[0];
    Assert.Equal(
      "box",
      npm.GetProperty("icon").GetProperty("blueprint").GetString()
    );
    Assert.Equal(
      "https://wiki.corp.example/request",
      npm.GetProperty("request").GetString()
    );
    Assert.Equal(
      "https://wiki.corp.example/request-files",
      catalog.GetProperty("ecosystems")[1].GetProperty("request").GetString()
    );

    JsonElement[] domains =
      catalog.GetProperty("domains").EnumerateArray().ToArray();
    Assert.Equal(5, domains.Length);
    Assert.Equal(
      "https://registry.npmjs.org/-/ping",
      domains[0].GetProperty("probe").GetString()
    );
    Assert.True(domains[2].GetProperty("wildcard").GetBoolean());
    Assert.Equal(JsonValueKind.Null, domains[3].GetProperty("probe").ValueKind);

    JsonElement link = catalog.GetProperty("links")[0];
    Assert.True(link.GetProperty("health").GetBoolean());
    Assert.Equal("cyberchef", link.GetProperty("id").GetString());

    JsonElement ca = catalog.GetProperty("ca")[0];
    Assert.Equal("/ca/test-ca.crt", ca.GetProperty("url").GetString());
    Assert.Contains(
      "CN=Test Root CA",
      ca.GetProperty("certificates")[0].GetProperty("subject").GetString()
    );
  }

  [Fact]
  public async Task CaMetadataMatchesTheCertificate() {
    JsonElement certificate = (await GetJsonAsync("/api/catalog"))
                              .GetProperty("ca")[0]
                              .GetProperty("certificates")[0];
    using X509Certificate2 expected =
      X509Certificate2.CreateFromPem(files_.CaPem);
    string fingerprint = string.Join(
      ":",
      Convert.ToHexString(SHA256.HashData(expected.RawData))
             .Chunk(2)
             .Select(c => new string(c))
    );
    Assert.Equal(fingerprint, certificate.GetProperty("sha256").GetString());
    Assert.Equal(
      expected.NotAfter.ToUniversalTime(),
      certificate.GetProperty("notAfter").GetDateTimeOffset().UtcDateTime
    );
    Assert.True(certificate.GetProperty("isCa").GetBoolean());
    Assert.True(certificate.GetProperty("selfSigned").GetBoolean());
  }

  [Fact]
  public async Task ServesCaFilesAsPem() {
    HttpResponseMessage response = await client_.GetAsync("/ca/test-ca.crt");
    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    Assert.Equal(
      "application/x-x509-ca-cert",
      response.Content.Headers.ContentType?.MediaType
    );
    Assert.Equal(
      "test-ca.crt",
      response.Content.Headers.ContentDisposition?.FileNameStar ??
      response.Content.Headers.ContentDisposition?.FileName
    );
    Assert.Equal(files_.CaPem, await response.Content.ReadAsStringAsync());
    Assert.Equal("no-cache", response.Headers.CacheControl?.ToString());
  }

  [Fact]
  public async Task ServesIconsAndRejectsOtherPaths() {
    HttpResponseMessage icon = await client_.GetAsync("/icons/noodle.svg");
    Assert.Equal(HttpStatusCode.OK, icon.StatusCode);
    Assert.Equal("image/svg+xml", icon.Content.Headers.ContentType?.MediaType);
    Assert.Contains("sandbox", Policy(icon));
    await File.WriteAllTextAsync(
      Path.Combine(files_.Root, "secret.svg"),
      "<svg/>"
    );
    foreach (string path in new[] {
               "/icons/..%2Fsecret.svg",
               "/icons/%2E%2E%2Fdashi.yaml",
               "/icons/../dashi.yaml",
               "/icons/missing.svg",
               "/icons/dashi.yaml",
               "/icons/.hidden.svg"
             }) {
      HttpResponseMessage response = await client_.GetAsync(path);
      Assert.True(
        response.StatusCode == HttpStatusCode.NotFound,
        $"{path}: {response.StatusCode}"
      );
      Assert.DoesNotContain(
        "<div id=\"root\">",
        await response.Content.ReadAsStringAsync()
      );
    }
  }

  [Theory]
  [InlineData("/api/nope")]
  [InlineData("/api/catalog/extra")]
  [InlineData("/api")]
  [InlineData("/ca/nope.crt")]
  [InlineData("/ca/test-ca.pem")]
  [InlineData("/ca/a/b")]
  [InlineData("/icons/a/b.svg")]
  [InlineData("/health/nope")]
  [InlineData("/assets/missing-123.js")]
  [InlineData("/assets/")]
  [InlineData("/assets/no-extension")]
  [InlineData("/favicon.ico")]
  public async Task UnknownServerPathsAre404NotTheUi(string path) {
    HttpResponseMessage response = await client_.GetAsync(path);
    Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    Assert.DoesNotContain(
      "<div id=\"root\">",
      await response.Content.ReadAsStringAsync()
    );
  }

  [Theory]
  [InlineData("/")]
  [InlineData("/ecosystems/npm")]
  [InlineData("/domains")]
  [InlineData("/setup")]
  [InlineData("/a/deep/ui/route")]
  public async Task UiRoutesGetTheIndexPage(string path) {
    HttpResponseMessage response = await client_.GetAsync(path);
    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
    Assert.Equal(
      DashiFactory.C_INDEX_HTML,
      await response.Content.ReadAsStringAsync()
    );
    Assert.Equal("no-cache", response.Headers.CacheControl?.ToString());
  }

  [Fact]
  public async Task HashedAssetsAreImmutableAndTheRestIsRevalidated() {
    HttpResponseMessage asset =
      await client_.GetAsync("/assets/index-abc123.js");
    Assert.Equal(HttpStatusCode.OK, asset.StatusCode);
    Assert.Equal(
      "public, max-age=31536000, immutable",
      asset.Headers.CacheControl?.ToString()
    );

    foreach (string path in new[] {
               "/favicon.svg",
               "/api/catalog",
               "/api/status",
               "/ca/test-ca.crt",
               "/icons/noodle.svg",
               "/"
             }) {
      HttpResponseMessage response = await client_.GetAsync(path);
      Assert.True(response.IsSuccessStatusCode, path);
      Assert.Equal("no-cache", response.Headers.CacheControl?.ToString());
    }
  }

  [Fact]
  public async Task TheCspAllowsOnlyDashiAndTheDomainProbes() {
    HttpResponseMessage response = await client_.GetAsync("/");
    Assert.Equal(
      "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; " +
      "font-src 'self'; " +
      "connect-src 'self' https://dl.k8s.io https://objects.githubusercontent.com https://registry.npmjs.org https://registry.yarnpkg.com; " +
      "object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'",
      Policy(response)
    );
    Assert.Equal(
      "nosniff",
      response.Headers.GetValues("X-Content-Type-Options").Single()
    );
    Assert.Equal(
      "same-origin",
      response.Headers.GetValues("Referrer-Policy").Single()
    );
    Assert.Equal(
      "DENY",
      response.Headers.GetValues("X-Frame-Options").Single()
    );
    Assert.DoesNotContain("unsafe", Policy(response));
  }

  [Fact]
  public async Task EveryResponseCarriesAPolicy() {
    foreach (string path in new[] {
               "/api/catalog",
               "/api/nope",
               "/health/live",
               "/assets/index-abc123.js",
               "/assets/missing.js"
             }) {
      HttpResponseMessage response = await client_.GetAsync(path);
      Assert.Contains("default-src", Policy(response));
      Assert.Equal(
        "nosniff",
        response.Headers.GetValues("X-Content-Type-Options").Single()
      );
    }
  }

  [Fact]
  public async Task TheOpenerPolicyIsSentOnlyOverHttps() {
    // Browsers log an error for it on plain http.
    HttpResponseMessage http = await client_.GetAsync("/");
    Assert.False(http.Headers.Contains("Cross-Origin-Opener-Policy"));

    using HttpClient https = factory_.CreateClient(
      new WebApplicationFactoryClientOptions {
        BaseAddress = new Uri("https://dashi.corp.example")
      }
    );
    HttpResponseMessage secure = await https.GetAsync("/");
    Assert.Equal(
      "same-origin",
      secure.Headers.GetValues("Cross-Origin-Opener-Policy").Single()
    );
  }

  [Fact]
  public async Task TheCspFollowsAReload() {
    _ = await client_.GetAsync("/");
    files_.WithConfig(
      C_CONFIG_.Replace("- dl.k8s.io", "- dl.k8s.io\n      - nodejs.org")
    );
    Assert.True(factory_.Store.Reload().Success);
    HttpResponseMessage response = await client_.GetAsync("/");
    Assert.Contains("https://nodejs.org", Policy(response));
  }

  [Fact]
  public async Task ResolvesAddresses() {
    JsonElement result = await GetJsonAsync(
                           "/api/resolve?q=https://registry.npmjs.org/express"
                         );
    Assert.True(result.GetProperty("mirrored").GetBoolean());
    Assert.Equal("npm", result.GetProperty("ecosystem").GetString());
    Assert.Equal("noodle", result.GetProperty("service").GetString());
    Assert.Equal(
      "registry.npmjs.org is answered by npm registry (Noodle).",
      result.GetProperty("message").GetString()
    );

    JsonElement missing =
      await GetJsonAsync("/api/resolve?q=pypi.org/simple/requests");
    Assert.False(missing.GetProperty("mirrored").GetBoolean());
    Assert.Equal(
      "https://wiki.corp.example/request",
      missing.GetProperty("request").GetString()
    );

    JsonElement image = await GetJsonAsync("/api/resolve?q=nginx");
    Assert.Equal("image", image.GetProperty("kind").GetString());
    Assert.Equal(
      "docker.io/library/nginx",
      image.GetProperty("normalized").GetString()
    );
  }

  [Theory]
  [InlineData("/api/resolve")]
  [InlineData("/api/resolve?q=")]
  [InlineData("/api/resolve?q=not%20a%20url")]
  [InlineData("/api/resolve?q=%21%21%21")]
  public async Task GarbageGetsA400(string path) {
    HttpResponseMessage response = await client_.GetAsync(path);
    Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    JsonElement body = JsonDocument
                       .Parse(await response.Content.ReadAsStringAsync())
                       .RootElement;
    Assert.NotEmpty(body.GetProperty("error").GetString()!);
  }

  [Fact]
  public async Task ListsDomainsAsText() {
    HttpResponseMessage response = await client_.GetAsync("/api/domains.txt");
    Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
    Assert.Equal(
      "*.example.org\n*.githubusercontent.com\ndl.k8s.io\nregistry.npmjs.org\nregistry.yarnpkg.com\n",
      await response.Content.ReadAsStringAsync()
    );
  }

  [Fact]
  public async Task StatusShowsChecksAndTheConfigLoad() {
    factory_.Handler.Respond(
      url => FakeHandler.Status(
        url.Host == "registry.yarnpkg.com"
          ? HttpStatusCode.Unauthorized
          : HttpStatusCode.OK
      )
    );
    factory_.Handler.Respond(
      (request, _) => request.RequestUri!.Host == "dl.k8s.io"
                        ? Task.FromException<HttpResponseMessage>(
                          new HttpRequestException(
                            HttpRequestError.NameResolutionError,
                            "no such host"
                          )
                        )
                        : Task.FromResult(FakeHandler.Status(HttpStatusCode.OK))
    );
    await factory_.Monitor.RunRoundAsync(CancellationToken.None);
    JsonElement status = await GetJsonAsync("/api/status");
    Assert.Equal(
      "up",
      status.GetProperty("services")
            .GetProperty("noodle")
            .GetProperty("state")
            .GetString()
    );
    Assert.False(status.GetProperty("services").TryGetProperty("files", out _));
    Assert.Equal(
      "up",
      status.GetProperty("links")
            .GetProperty("cyberchef")
            .GetProperty("state")
            .GetString()
    );
    JsonElement dl = status.GetProperty("domains").GetProperty("dl.k8s.io");
    Assert.Equal("down", dl.GetProperty("state").GetString());
    Assert.StartsWith(
      "DNS: dl.k8s.io does not resolve",
      dl.GetProperty("error").GetString()
    );
    Assert.False(
      status.GetProperty("domains").TryGetProperty("*.example.org", out _)
    );
    JsonElement config = status.GetProperty("config");
    Assert.True(config.GetProperty("valid").GetBoolean());
    Assert.Equal(0, config.GetProperty("problems").GetArrayLength());

    files_.WithConfig("title: [broken");
    Assert.False(factory_.Store.Reload().Success);
    JsonElement after = await GetJsonAsync("/api/status");
    Assert.False(after.GetProperty("config").GetProperty("valid").GetBoolean());
    JsonElement problem =
      after.GetProperty("config").GetProperty("problems")[0];
    Assert.InRange(problem.GetProperty("line").GetInt32(), 1, 2);
    Assert.Equal(
      config.GetProperty("revision").GetString(),
      after.GetProperty("config").GetProperty("revision").GetString()
    );
    // Still serving the last good catalog.
    Assert.Equal(
      "Test services",
      (await GetJsonAsync("/api/catalog")).GetProperty("title").GetString()
    );
  }

  [Fact]
  public async Task HealthEndpointsReportReadiness() {
    JsonElement live = await GetJsonAsync("/health/live");
    Assert.Equal("ok", live.GetProperty("status").GetString());
    JsonElement ready = await GetJsonAsync("/health/ready");
    Assert.Equal(
      factory_.Store.Current.Revision,
      ready.GetProperty("revision").GetString()
    );
  }

  [Fact]
  public async Task CompressesJson() {
    using HttpRequestMessage request = new(HttpMethod.Get, "/api/catalog");
    request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("br"));
    HttpResponseMessage response = await client_.SendAsync(request);
    Assert.Contains("br", response.Content.Headers.ContentEncoding);
  }

  [Fact]
  public void HealthStatesSerialiseInLowerCase() {
    Assert.Equal(
      "\"down\"",
      JsonSerializer.Serialize(
        HealthState.DOWN,
        Api.Json.DashiJson.S_CONTEXT.Options
      )
    );
  }
}

public sealed class ValidateCommandTests : IDisposable {
  private readonly TestFiles files_ = new();

  public void Dispose() {
    files_.Dispose();
  }

  [Fact]
  public void AcceptsAValidFile() {
    files_.WithConfig(TestFiles.C_MINIMAL_CONFIG);
    StringWriter output = new();
    StringWriter errors = new();
    int exit = ValidateCommand.Run([files_.ConfigPath], output, errors);
    Assert.Equal(ValidateCommand.C_OK, exit);
    Assert.Contains(
      "OK (1 service, 1 ecosystem, 1 domain, 0 links, 0 CA files)",
      output.ToString()
    );
    Assert.Empty(errors.ToString());
  }

  [Fact]
  public void ListsEveryProblem() {
    files_.WithConfig("titel: x\nservices:\n  a:\n    url: nope\n");
    StringWriter errors = new();
    int exit = ValidateCommand.Run(
      [files_.ConfigPath],
      new StringWriter(),
      errors
    );
    Assert.Equal(ValidateCommand.C_INVALID, exit);
    string[] lines = errors.ToString()
                           .Split(
                             Environment.NewLine,
                             StringSplitOptions.RemoveEmptyEntries
                           );
    Assert.Equal(4, lines.Length);
    Assert.StartsWith($"{files_.ConfigPath}:1:1: titel: unknown key", lines[0]);
    Assert.Equal($"{files_.ConfigPath}: 3 problems", lines[3]);
  }

  [Fact]
  public void UsesTheGivenIconsDirectory() {
    files_.WithConfig(
      TestFiles.C_MINIMAL_CONFIG +
      "\nlinks:\n  - { title: x, url: \"https://x.corp.example\", icon: other.svg }\n"
    );
    string icons = Path.Combine(files_.Root, "other-icons");
    Directory.CreateDirectory(icons);
    File.WriteAllText(Path.Combine(icons, "other.svg"), "<svg/>");
    Assert.Equal(
      ValidateCommand.C_INVALID,
      ValidateCommand.Run(
        [files_.ConfigPath],
        new StringWriter(),
        new StringWriter()
      )
    );
    Assert.Equal(
      ValidateCommand.C_OK,
      ValidateCommand.Run(
        [files_.ConfigPath, "--icons", icons],
        new StringWriter(),
        new StringWriter()
      )
    );
  }

  [Fact]
  public void ExplainsUsage() {
    StringWriter errors = new();
    Assert.Equal(
      ValidateCommand.C_USAGE,
      ValidateCommand.Run([], new StringWriter(), errors)
    );
    Assert.Contains("Usage", errors.ToString());
  }
}