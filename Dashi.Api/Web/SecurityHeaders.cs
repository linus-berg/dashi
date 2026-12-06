using Dashi.Api.Catalog;
using Microsoft.Net.Http.Headers;

namespace Dashi.Api.Web;

/// <summary>
///   Security and caching headers for every response.
/// </summary>
/// <remarks>
///   The Content-Security-Policy allows nothing but Dashi itself, which also
///   proves that the UI works offline: no CDN, no inline script or style, no
///   eval. The one exception is <c>connect-src</c>, which lists exactly the
///   origins "check my machine" requests, generated from the config.
/// </remarks>
public static class SecurityHeaders {
  /// <summary>For files served as they are (icons, certificates): no active content at all.</summary>
  public const string C_FILE_POLICY =
    "default-src 'none'; frame-ancestors 'none'; sandbox";

  public const string C_IMMUTABLE = "public, max-age=31536000, immutable";

  public const string C_NO_CACHE = "no-cache";

  public static string BuildPolicy(IEnumerable<string> connect_origins) {
    string connect = string.Join(
      " ",
      new[] {
        "'self'"
      }.Concat(connect_origins)
    );
    return "default-src 'self'; " +
           "script-src 'self'; " +
           "style-src 'self'; " +
           "img-src 'self' data:; " +
           "font-src 'self'; " +
           $"connect-src {connect}; " +
           "object-src 'none'; " +
           "base-uri 'none'; " +
           "form-action 'self'; " +
           "frame-ancestors 'none'";
  }

  public static Task ApplyAsync(HttpContext context, RequestDelegate next) {
    context.Response.OnStarting(
      () => {
        Apply(context);
        return Task.CompletedTask;
      }
    );
    return next(context);
  }

  private static void Apply(HttpContext context) {
    HttpResponse response = context.Response;
    PathString path = context.Request.Path;
    IHeaderDictionary headers = response.Headers;
    bool file = path.StartsWithSegments("/icons") ||
                path.StartsWithSegments("/ca");
    headers.ContentSecurityPolicy = file ? C_FILE_POLICY : PagePolicy(context);
    headers.XContentTypeOptions = "nosniff";
    headers.XFrameOptions = "DENY";
    headers["Referrer-Policy"] = "same-origin";
    // Browsers ignore this header on plain http (other than localhost) and
    // log a console error for it; Dashi is often reached over http inside
    // the network. IsHttps honours X-Forwarded-Proto behind a proxy.
    if (context.Request.IsHttps) {
      headers["Cross-Origin-Opener-Policy"] = "same-origin";
    }

    if (!headers.ContainsKey(HeaderNames.CacheControl)) {
      // Asset file names carry a content hash, so they never change; all
      // else is revalidated (ETag / Last-Modified) on every use.
      headers.CacheControl =
        path.StartsWithSegments("/assets") &&
        response.StatusCode == StatusCodes.Status200OK
          ? C_IMMUTABLE
          : C_NO_CACHE;
    }
  }

  private static string PagePolicy(HttpContext context) {
    CatalogStore store = context.RequestServices
                                .GetRequiredService<CatalogStore>();
    return BuildPolicy(store.IsLoaded ? store.Current.ProbeOrigins() : []);
  }
}