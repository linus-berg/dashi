using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dashi.Api.Json;

/// <summary>Source generated serializers for the HTTP API.</summary>
[JsonSourceGenerationOptions(
  PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase
)]
[JsonSerializable(typeof(CatalogResponse))]
[JsonSerializable(typeof(StatusResponse))]
[JsonSerializable(typeof(ResolveResponse))]
[JsonSerializable(typeof(ErrorResponse))]
[JsonSerializable(typeof(HealthResponse))]
public sealed partial class DashiJsonContext : JsonSerializerContext;

public static class DashiJson {
  public static readonly DashiJsonContext S_CONTEXT = new(
    // Options given here replace the attribute's, so repeat them.
    new JsonSerializerOptions {
      PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
      // Nulls are kept: scripts can rely on every field being present.
      DefaultIgnoreCondition = JsonIgnoreCondition.Never,
      // Responses are never embedded in HTML, so text such as "can't" or
      // "–" stays readable.
      Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    }
  );
}

public static class DashiVersion {
  /// <summary>The release version (<c>/p:Version</c>), without build metadata.</summary>
  public static readonly string S_CURRENT =
    (typeof(DashiVersion).Assembly
                         .GetCustomAttribute<
                           AssemblyInformationalVersionAttribute>()
                         ?.InformationalVersion ??
     "0.0.0").Split('+')[0];
}