using Dashi.Api.Configuration;
using Dashi.Api.Json;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;

namespace Dashi.Api.Web;

/// <summary>Serves the built web UI (a single page application) from the web root.</summary>
public static class WebUi {
  /// <summary>Path prefixes that belong to the server and never fall back to the UI.</summary>
  private static readonly string[] S_SERVER_PREFIXES_ = [
    "/api",
    "/ca",
    "/icons",
    "/health"
  ];

  // Not an endpoint like the prefixes above: a matched endpoint would stop
  // the static file middleware from serving the real assets.
  private const string C_ASSETS_ = "/assets";

  public static void UseWebUi(this WebApplication app) {
    IFileProvider files = Files(app);
    app.UseStaticFiles(
      new StaticFileOptions {
        FileProvider = files,
        // Unknown types (e.g. .map) are not served rather than guessed.
        ServeUnknownFileTypes = false
      }
    );
  }

  public static void MapWebUi(this WebApplication app) {
    IFileProvider files = Files(app);
    foreach (string prefix in S_SERVER_PREFIXES_) {
      app.Map($"{prefix}/{{**rest}}", NotFound);
    }

    app.MapFallback(context => ServeIndexAsync(context, files));
  }

  private static Task NotFound(HttpContext context) {
    context.Response.StatusCode = StatusCodes.Status404NotFound;
    return context.Response.WriteAsJsonAsync(
      new ErrorResponse("not found"),
      DashiJson.S_CONTEXT.ErrorResponse
    );
  }

  /// <summary>
  ///   UI routes (/, /ecosystems/npm, ...) get index.html; the UI's router
  ///   takes it from there. Paths that look like files get a 404, so a
  ///   missing script never turns into HTML.
  /// </summary>
  private static async Task ServeIndexAsync(HttpContext context,
                                            IFileProvider files) {
    string path = context.Request.Path.Value ?? "/";
    if (!HttpMethods.IsGet(context.Request.Method) &&
        !HttpMethods.IsHead(context.Request.Method)) {
      context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
      return;
    }

    IFileInfo index = files.GetFileInfo("index.html");
    if (Path.HasExtension(path) ||
        context.Request.Path.StartsWithSegments(C_ASSETS_) ||
        !index.Exists) {
      context.Response.StatusCode = StatusCodes.Status404NotFound;
      context.Response.ContentType = "text/plain; charset=utf-8";
      await context.Response.WriteAsync(
        index.Exists ? "Not found" : "The web UI has not been built"
      );
      return;
    }

    context.Response.ContentType = "text/html; charset=utf-8";
    context.Response.Headers.CacheControl = SecurityHeaders.C_NO_CACHE;
    context.Response.ContentLength = index.Length;
    if (HttpMethods.IsHead(context.Request.Method)) {
      return;
    }

    await context.Response.SendFileAsync(index);
  }

  private static IFileProvider Files(WebApplication app) {
    string? configured = app.Services
                            .GetRequiredService<IOptions<DashiOptions>>()
                            .Value
                            .WebRoot;
    string web_root = app.Environment.WebRootPath;
    string root = !string.IsNullOrWhiteSpace(configured)
                    ? Path.GetFullPath(configured)
                    : string.IsNullOrEmpty(web_root)
                      ? Path.Combine(app.Environment.ContentRootPath, "wwwroot")
                      : web_root;
    return Directory.Exists(root)
             ? new PhysicalFileProvider(root)
             : new NullFileProvider();
  }
}