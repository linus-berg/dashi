using System.Text.RegularExpressions;
using Dashi.Api.Catalog;
using Dashi.Api.Json;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Net.Http.Headers;

namespace Dashi.Api.Endpoints;

/// <summary>CA certificates and icons.</summary>
public static partial class FileEndpoints {
  private static readonly FileExtensionContentTypeProvider S_TYPES_ = new();

  public static void MapFileEndpoints(this IEndpointRouteBuilder app) {
    app.MapGet("/ca/{file}", GetCertificate);
    app.MapGet("/icons/{file}", GetIcon);
  }

  private static IResult GetCertificate(string file, CatalogStore store) {
    if (!file.EndsWith(".crt", StringComparison.Ordinal)) {
      return NotFound();
    }

    CaEntry? ca = store.Current.FindCa(file[..^4]);
    if (ca == null) {
      return NotFound();
    }

    // Served as read at load time, so it always matches the fingerprint
    // shown on the setup page.
    return Results.File(
      ca.Pem,
      "application/x-x509-ca-cert",
      $"{ca.Name}.crt"
    );
  }

  private static IResult GetIcon(string file, CatalogStore store) {
    // Only plain names of files directly in the icons directory.
    if (!IconName().IsMatch(file) ||
        file.Contains("..", StringComparison.Ordinal) ||
        !S_TYPES_.TryGetContentType(file, out string? type) ||
        !type.StartsWith("image/", StringComparison.Ordinal)) {
      return NotFound();
    }

    string directory = store.Loader.IconsPath;
    string path = Path.GetFullPath(Path.Combine(directory, file));
    if (!path.StartsWith(
          Path.TrimEndingDirectorySeparator(directory) +
          Path.DirectorySeparatorChar,
          StringComparison.Ordinal
        ) ||
        !File.Exists(path)) {
      return NotFound();
    }

    FileInfo info = new(path);
    return Results.File(
      path,
      type,
      lastModified: info.LastWriteTimeUtc,
      entityTag: new EntityTagHeaderValue(
        $"\"{info.LastWriteTimeUtc.Ticks:x}-{info.Length:x}\""
      )
    );
  }

  private static IResult NotFound() {
    return Results.Json(
      new ErrorResponse("not found"),
      DashiJson.S_CONTEXT.ErrorResponse,
      statusCode: StatusCodes.Status404NotFound
    );
  }

  [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]*$")]
  private static partial Regex IconName();
}