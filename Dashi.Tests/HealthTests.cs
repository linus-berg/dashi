using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using Dashi.Api.Catalog;
using Dashi.Api.Health;
using Polly;

namespace Dashi.Tests;

/// <summary>Single checks against fake handlers, and rounds of checks.</summary>
public sealed class HealthTests {
  private static readonly ResiliencePipeline S_TIMEOUT_ =
    Prober.CreateTimeout(TimeSpan.FromMilliseconds(300));

  private static async Task<ProbeResult> ProbeAsync(FakeHandler handler,
                                                    TargetKind kind) {
    using HttpClient client = new(handler);
    return await Prober.ProbeAsync(
             client,
             new ProbeTarget(
               kind,
               "x",
               new Uri("https://registry-1.docker.io/v2/")
             ),
             S_TIMEOUT_,
             TimeProvider.System,
             CancellationToken.None
           );
  }

  private static FakeHandler Answering(HttpStatusCode status) {
    return new FakeHandler(
      (_, _) => Task.FromResult(FakeHandler.Status(status))
    );
  }

  private static FakeHandler Throwing(Exception exception) {
    return new FakeHandler(
      (_, _) => Task.FromException<HttpResponseMessage>(exception)
    );
  }

  [Fact]
  public async Task AServiceIsUpForASuccessStatus() {
    ProbeResult result = await ProbeAsync(
                           Answering(HttpStatusCode.OK),
                           TargetKind.SERVICE
                         );
    Assert.Equal(HealthState.UP, result.State);
    Assert.Equal(200, result.StatusCode);
    Assert.Null(result.Error);
  }

  [Fact]
  public async Task AServiceIsDownForA503() {
    ProbeResult result = await ProbeAsync(
                           Answering(HttpStatusCode.ServiceUnavailable),
                           TargetKind.SERVICE
                         );
    Assert.Equal(HealthState.DOWN, result.State);
    Assert.Equal("HTTP 503 Service Unavailable", result.Error);
  }

  [Fact]
  public async Task A401CountsAsReachableForADomain() {
    // registry-1.docker.io/v2/ answers 401 without a token.
    ProbeResult result = await ProbeAsync(
                           Answering(HttpStatusCode.Unauthorized),
                           TargetKind.DOMAIN
                         );
    Assert.Equal(HealthState.UP, result.State);
    Assert.Equal(401, result.StatusCode);
  }

  [Fact]
  public async Task AnyHttpAnswerCountsAsReachableForADomain() {
    ProbeResult result = await ProbeAsync(
                           Answering(HttpStatusCode.BadGateway),
                           TargetKind.DOMAIN
                         );
    Assert.Equal(HealthState.UP, result.State);
  }

  [Theory]
  [InlineData(HttpStatusCode.Unauthorized, HealthState.UP)]
  [InlineData(HttpStatusCode.Found, HealthState.UP)]
  [InlineData(HttpStatusCode.InternalServerError, HealthState.DOWN)]
  public async Task ALinkIsUpBelow500(HttpStatusCode status,
                                      HealthState expected) {
    ProbeResult result = await ProbeAsync(Answering(status), TargetKind.LINK);
    Assert.Equal(expected, result.State);
  }

  [Fact]
  public async Task ATimeoutIsDown() {
    FakeHandler handler = new(
      async (_, token) => {
        await Task.Delay(TimeSpan.FromSeconds(10), token);
        return FakeHandler.Status(HttpStatusCode.OK);
      }
    );
    ProbeResult result = await ProbeAsync(handler, TargetKind.DOMAIN);
    Assert.Equal(HealthState.DOWN, result.State);
    Assert.Equal("timeout: no answer within 0.3 s", result.Error);
    Assert.InRange(result.LatencyMs, 250, 5000);
  }

  [Fact]
  public async Task ASlowAnswerIsUpWithItsLatency() {
    FakeHandler handler = new(
      async (_, token) => {
        await Task.Delay(TimeSpan.FromMilliseconds(150), token);
        return FakeHandler.Status(HttpStatusCode.OK);
      }
    );
    ProbeResult result = await ProbeAsync(handler, TargetKind.SERVICE);
    Assert.Equal(HealthState.UP, result.State);
    Assert.InRange(result.LatencyMs, 140, 3000);
  }

  [Fact]
  public async Task ATlsFailureIsDown() {
    ProbeResult result = await ProbeAsync(
                           Throwing(
                             new HttpRequestException(
                               HttpRequestError.SecureConnectionError,
                               "The SSL connection could not be established, see inner exception.",
                               new AuthenticationException(
                                 "The remote certificate is invalid because of errors in the certificate chain: UntrustedRoot"
                               )
                             )
                           ),
                           TargetKind.DOMAIN
                         );
    Assert.Equal(HealthState.DOWN, result.State);
    Assert.Equal(
      "TLS: The remote certificate is invalid because of errors in the certificate chain: UntrustedRoot",
      result.Error
    );
  }

  [Fact]
  public async Task ADnsFailureIsDown() {
    ProbeResult result = await ProbeAsync(
                           Throwing(
                             new HttpRequestException(
                               HttpRequestError.NameResolutionError,
                               "Name or service not known (registry-1.docker.io:443)",
                               new SocketException(
                                 (int)SocketError.HostNotFound,
                                 "Name or service not known"
                               )
                             )
                           ),
                           TargetKind.DOMAIN
                         );
    Assert.Equal(HealthState.DOWN, result.State);
    Assert.Equal(
      "DNS: registry-1.docker.io does not resolve (Name or service not known)",
      result.Error
    );
  }

  [Fact]
  public async Task ARefusedConnectionIsDown() {
    ProbeResult result = await ProbeAsync(
                           Throwing(
                             new HttpRequestException(
                               HttpRequestError.ConnectionError,
                               "Connection refused (registry-1.docker.io:443)",
                               new SocketException(
                                 (int)SocketError.ConnectionRefused,
                                 "Connection refused"
                               )
                             )
                           ),
                           TargetKind.SERVICE
                         );
    Assert.Equal("connection failed: Connection refused", result.Error);
  }

  [Fact]
  public async Task RoundsTrackChangesAndFollowReloads() {
    using TestFiles files = new();
    files.WithConfig(
      """
      services:
        noodle: { title: Noodle, url: "https://npm.corp.example" }
      ecosystems:
        npm:
          title: npm
          service: noodle
          domains: [registry.npmjs.org]
      links:
        - { title: Wiki, url: "https://wiki.corp.example", health: true }
        - { title: Quiet, url: "https://quiet.corp.example" }
      """
    );
    await using DashiFactory factory = new(files);
    _ = factory.Server;
    FakeHandler handler = factory.Handler;
    handler.Respond(_ => FakeHandler.Status(HttpStatusCode.OK));
    HealthMonitor monitor = factory.Monitor;

    await monitor.RunRoundAsync(CancellationToken.None);
    Assert.Equal(
      ["DOMAIN:registry.npmjs.org", "LINK:wiki", "SERVICE:noodle"],
      monitor.States.Keys.Order()
    );
    Assert.Contains(
      new Uri("https://npm.corp.example/health/ready"),
      handler.Requests
    );
    Assert.Contains(new Uri("https://registry.npmjs.org/"), handler.Requests);
    Assert.DoesNotContain(
      new Uri("https://quiet.corp.example/"),
      handler.Requests
    );
    TargetHealth first = monitor.States["SERVICE:noodle"];
    Assert.Equal(HealthState.UP, first.State);

    // No change: the time of the last change stays.
    await Task.Delay(20);
    await monitor.RunRoundAsync(CancellationToken.None);
    TargetHealth same = monitor.States["SERVICE:noodle"];
    Assert.Equal(first.ChangedAt, same.ChangedAt);
    Assert.True(same.CheckedAt > first.CheckedAt);

    // Down: the change is recorded.
    handler.Respond(
      url => FakeHandler.Status(
        url.Host == "npm.corp.example"
          ? HttpStatusCode.ServiceUnavailable
          : HttpStatusCode.OK
      )
    );
    await monitor.RunRoundAsync(CancellationToken.None);
    TargetHealth down = monitor.States["SERVICE:noodle"];
    Assert.Equal(HealthState.DOWN, down.State);
    Assert.True(down.ChangedAt > first.ChangedAt);

    // A reload adds new entries and forgets removed ones.
    files.WithConfig(
      """
      services:
        nugget: { title: Nugget, url: "https://nuget.corp.example" }
      ecosystems:
        nuget:
          title: NuGet
          service: nugget
          domains: [api.nuget.org]
      """
    );
    Assert.True(factory.Store.Reload().Success);
    await monitor.RunRoundAsync(CancellationToken.None);
    Assert.Equal(
      ["DOMAIN:api.nuget.org", "SERVICE:nugget"],
      monitor.States.Keys.Order()
    );
  }

  [Fact]
  public void DomainChecksCanBeTurnedOff() {
    using TestFiles files = new();
    PortalCatalog catalog = files.ReadValid(TestFiles.C_MINIMAL_CONFIG);
    Assert.Equal(2, HealthMonitor.Targets(catalog, true).Count);
    Assert.Equal(
      TargetKind.SERVICE,
      Assert.Single(HealthMonitor.Targets(catalog, false)).Kind
    );
  }
}