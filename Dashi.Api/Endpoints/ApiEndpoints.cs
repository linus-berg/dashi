using System.Text;
using Dashi.Api.Catalog;
using Dashi.Api.Configuration;
using Dashi.Api.Health;
using Dashi.Api.Json;
using Dashi.Api.Resolving;
using Microsoft.Extensions.Options;

namespace Dashi.Api.Endpoints;

public static class ApiEndpoints {
  public static void MapApiEndpoints(this IEndpointRouteBuilder app) {
    app.MapGet("/api/catalog", GetCatalog);
    app.MapGet("/api/status", GetStatus);
    app.MapGet("/api/resolve", Resolve);
    app.MapGet("/api/domains.txt", GetDomains);
  }

  private static IResult GetCatalog(CatalogStore store,
                                    IOptions<DashiOptions> options) {
    return Results.Json(
      CatalogMapper.ToResponse(store.Current, options.Value.Probe),
      DashiJson.S_CONTEXT.CatalogResponse
    );
  }

  private static IResult GetStatus(CatalogStore store,
                                   HealthMonitor monitor,
                                   TimeProvider time) {
    return Results.Json(
      CatalogMapper.ToStatus(store, monitor, time.GetUtcNow()),
      DashiJson.S_CONTEXT.StatusResponse
    );
  }

  private static IResult Resolve(string? q, CatalogStore store) {
    if (!AddressResolver.TryParse(
          q,
          out ParsedAddress? address,
          out string error
        )) {
      return Results.Json(
        new ErrorResponse(error),
        DashiJson.S_CONTEXT.ErrorResponse,
        statusCode: StatusCodes.Status400BadRequest
      );
    }

    PortalCatalog catalog = store.Current;
    Resolution resolution = AddressResolver.Resolve(catalog, address!);
    DomainEntry? domain = resolution.Domain;
    EcosystemEntry? ecosystem = domain == null
                                  ? null
                                  : catalog.Ecosystems.FirstOrDefault(
                                    e => e.Id == domain.EcosystemId
                                  );
    Uri? request = ecosystem?.Request ?? catalog.Request;
    return Results.Json(
      new ResolveResponse {
        Query = q!.Trim(),
        Kind = address!.Kind.ToString().ToLowerInvariant(),
        Host = address.Host,
        Port = address.Port,
        Path = address.Path,
        Normalized = address.Normalized,
        Mirrored = domain != null,
        Message = resolution.Message,
        Domain = domain?.Id,
        Wildcard = domain?.IsWildcard,
        Ecosystem = domain?.EcosystemId,
        Service = domain?.ServiceId,
        Note = domain?.Note,
        Request = request?.AbsoluteUri
      },
      DashiJson.S_CONTEXT.ResolveResponse
    );
  }

  /// <summary>Every spoofed host, one per line: input for DNS and certificate tooling.</summary>
  private static IResult GetDomains(CatalogStore store) {
    StringBuilder text = new();
    foreach (string host in store.Current.Domains.Select(d => d.Host)
                                 .Distinct(StringComparer.Ordinal)
                                 .Order(StringComparer.Ordinal)) {
      text.Append(host).Append('\n');
    }

    return Results.Text(text.ToString(), "text/plain; charset=utf-8");
  }
}