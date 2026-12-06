using System.IO.Compression;
using Dashi.Api.Catalog;
using Dashi.Api.Configuration;
using Dashi.Api.Endpoints;
using Dashi.Api.Health;
using Dashi.Api.Json;
using Dashi.Api.Web;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.Options;

namespace Dashi.Api;

/// <summary>
///   Dashi: a developer portal for package mirrors, internal services and
///   tools. Shows which ecosystems and host names work, which internal
///   service answers each and whether it is healthy, all described by one
///   YAML file.
/// </summary>
public class Program {
  public static async Task<int> Main(string[] args) {
    if (args.Length > 0 && args[0] == "--validate") {
      return ValidateCommand.Run(args[1..], Console.Out, Console.Error);
    }

    WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
    builder.Services.Configure<DashiOptions>(
      builder.Configuration.GetSection(DashiOptions.C_SECTION)
    );
    builder.Services.AddSingleton(TimeProvider.System);
    builder.Services.AddSingleton(
      services => {
        DashiOptions options = services
                               .GetRequiredService<IOptions<DashiOptions>>()
                               .Value;
        return new CatalogLoader(
          options.GetConfigPath(),
          options.GetIconsPath(),
          services.GetRequiredService<TimeProvider>()
        );
      }
    );
    builder.Services.AddSingleton<CatalogStore>();
    builder.Services.AddSingleton<HealthMonitor>();
    // Order matters: the config is watched before checks start.
    builder.Services.AddHostedService<CatalogWatcher>();
    builder.Services.AddHostedService(
      services => services.GetRequiredService<HealthMonitor>()
    );
    builder.Services.AddHttpClient(
             HealthMonitor.C_HTTP_CLIENT,
             client => {
               // The timeout is the resilience pipeline's.
               client.Timeout = Timeout.InfiniteTimeSpan;
               client.DefaultRequestHeaders.UserAgent.ParseAdd(
                 $"Dashi/{DashiVersion.S_CURRENT}"
               );
             }
           )
           .ConfigurePrimaryHttpMessageHandler(
             () => new SocketsHttpHandler {
               // Any answer is an answer: a redirect to elsewhere is not
               // followed (it would leave the network).
               AllowAutoRedirect = false,
               UseCookies = false,
               // Every check opens a new connection, so DNS and TLS are
               // checked every time.
               PooledConnectionLifetime = TimeSpan.Zero,
               ConnectTimeout = TimeSpan.FromSeconds(10)
             }
           )
           // Checks are logged as state changes, not one line per request.
           .RemoveAllLoggers();
    builder.Services.AddResponseCompression(
      options => {
        options.EnableForHttps = true;
        options.Providers.Add<BrotliCompressionProvider>();
        options.Providers.Add<GzipCompressionProvider>();
        options.MimeTypes = [
          "application/json",
          "application/javascript",
          "text/javascript",
          "text/css",
          "text/html",
          "text/plain",
          "image/svg+xml"
        ];
      }
    );
    builder.Services.Configure<BrotliCompressionProviderOptions>(
      options => options.Level = CompressionLevel.Fastest
    );
    builder.Services.Configure<GzipCompressionProviderOptions>(
      options => options.Level = CompressionLevel.Fastest
    );

    WebApplication app = builder.Build();
    CatalogStore store = app.Services.GetRequiredService<CatalogStore>();
    ILogger logger = app.Services.GetRequiredService<ILoggerFactory>()
                        .CreateLogger("Dashi");
    logger.LogInformation(
      "Dashi {Version}: config {Config}, icons {Icons}",
      DashiVersion.S_CURRENT,
      store.Loader.ConfigPath,
      store.Loader.IconsPath
    );
    LoadState state = store.Reload();
    if (!state.Success) {
      // Without a valid config there is nothing to serve.
      ValidateCommand.WriteProblems(
        Console.Error,
        state.ConfigPath,
        state.Problems
      );
      return 1;
    }

    app.Use(SecurityHeaders.ApplyAsync);
    app.UseResponseCompression();
    app.UseWebUi();
    app.MapApiEndpoints();
    app.MapFileEndpoints();
    app.MapHealthEndpoints();
    app.MapWebUi();

    await app.RunAsync();
    return 0;
  }
}