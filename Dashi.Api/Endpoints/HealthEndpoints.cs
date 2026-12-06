using Dashi.Api.Catalog;
using Dashi.Api.Json;

namespace Dashi.Api.Endpoints;

public static class HealthEndpoints {
  public static void MapHealthEndpoints(this IEndpointRouteBuilder app) {
    app.MapGet(
      "/health/live",
      (CatalogStore store) => Results.Json(
        new HealthResponse(
          "ok",
          DashiVersion.S_CURRENT,
          store.IsLoaded ? store.Current.Revision : null
        ),
        DashiJson.S_CONTEXT.HealthResponse
      )
    );
    app.MapGet(
      "/health/ready",
      (CatalogStore store) => Results.Json(
        new HealthResponse(
          store.IsLoaded ? "ok" : "loading",
          DashiVersion.S_CURRENT,
          store.IsLoaded ? store.Current.Revision : null
        ),
        DashiJson.S_CONTEXT.HealthResponse,
        statusCode: store.IsLoaded
                      ? StatusCodes.Status200OK
                      : StatusCodes.Status503ServiceUnavailable
      )
    );
  }
}