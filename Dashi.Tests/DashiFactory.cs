using Dashi.Api;
using Dashi.Api.Catalog;
using Dashi.Api.Health;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Dashi.Tests;

/// <summary>
///   Runs Dashi in-process against a <see cref="TestFiles" /> directory, with
///   health checks answered by a <see cref="FakeHandler" /> and a small fake
///   web UI build in its web root.
/// </summary>
public sealed class DashiFactory : WebApplicationFactory<Program> {
  public const string C_INDEX_HTML =
    "<!doctype html><html><head><script type=\"module\" src=\"/assets/index-abc123.js\"></script></head><body><div id=\"root\"></div></body></html>";

  public DashiFactory(TestFiles files) {
    Files = files;
    WebRoot = Path.Combine(files.Root, "wwwroot");
    Directory.CreateDirectory(Path.Combine(WebRoot, "assets"));
    File.WriteAllText(Path.Combine(WebRoot, "index.html"), C_INDEX_HTML);
    File.WriteAllText(
      Path.Combine(WebRoot, "assets", "index-abc123.js"),
      "console.log('dashi');"
    );
    File.WriteAllText(
      Path.Combine(WebRoot, "favicon.svg"),
      "<svg xmlns=\"http://www.w3.org/2000/svg\"/>"
    );
  }

  public TestFiles Files { get; }

  public string WebRoot { get; }

  public FakeHandler Handler { get; } = new();

  public CatalogStore Store => Services.GetRequiredService<CatalogStore>();

  public HealthMonitor Monitor => Services.GetRequiredService<HealthMonitor>();

  protected override void ConfigureWebHost(IWebHostBuilder builder) {
    builder.UseEnvironment("Testing");
    builder.UseSetting("Dashi:ConfigPath", Files.ConfigPath);
    builder.UseSetting("Dashi:IconsPath", Files.IconsDirectory);
    builder.UseSetting("Dashi:WebRoot", WebRoot);
    // Tests run rounds of checks themselves.
    builder.UseSetting("Dashi:Probe:IntervalSeconds", "3600");
    builder.UseSetting("Dashi:Reload:Watch", "false");
    builder.UseSetting("Dashi:Reload:PollSeconds", "0");
    builder.ConfigureTestServices(
      services => services.AddHttpClient(HealthMonitor.C_HTTP_CLIENT)
                          .ConfigurePrimaryHttpMessageHandler(() => Handler)
    );
  }
}