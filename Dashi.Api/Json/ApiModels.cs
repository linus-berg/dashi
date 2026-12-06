using System.Text.Json.Serialization;
using Dashi.Api.Health;

namespace Dashi.Api.Json;

// The public shapes of /api/*. Everything in them comes from the config,
// which must not contain secrets, or from Dashi's own checks.

public sealed class CatalogResponse {
  public required string Title { get; init; }
  public required string Version { get; init; }
  public required string Revision { get; init; }
  public required DateTimeOffset LoadedAt { get; init; }
  public NoticeModel? Notice { get; init; }
  public required IReadOnlyList<string> Categories { get; init; }
  public string? Request { get; init; }
  public required ProbeModel Probe { get; init; }
  public required IReadOnlyList<ServiceModel> Services { get; init; }
  public required IReadOnlyList<EcosystemModel> Ecosystems { get; init; }
  public required IReadOnlyList<DomainModel> Domains { get; init; }
  public required IReadOnlyList<LinkModel> Links { get; init; }
  public required IReadOnlyList<CaModel> Ca { get; init; }
}

[JsonConverter(typeof(JsonStringEnumConverter<NoticeLevelModel>))]
public enum NoticeLevelModel {
  [JsonStringEnumMemberName("info")]
  INFO,

  [JsonStringEnumMemberName("warning")]
  WARNING,

  [JsonStringEnumMemberName("danger")]
  DANGER
}

public sealed record NoticeModel(NoticeLevelModel Level, string Text);

public sealed record ProbeModel(double IntervalSeconds, double TimeoutSeconds);

/// <summary>A Blueprint icon (<c>blueprint</c>) or an image served by Dashi (<c>url</c>).</summary>
public sealed record IconModel(string? Blueprint, string? Url);

public sealed class ServiceModel {
  public required string Id { get; init; }
  public required string Title { get; init; }
  public required string Url { get; init; }
  public string? Health { get; init; }
  public string? Docs { get; init; }
  public IconModel? Icon { get; init; }
  public string? Description { get; init; }
  public string? Protocol { get; init; }
}

public sealed record SetupModel(string Label, string Code, string? Note);

public sealed class EcosystemModel {
  public required string Id { get; init; }
  public required string Title { get; init; }
  public required string Category { get; init; }
  public IconModel? Icon { get; init; }
  public string? Service { get; init; }
  public string? Description { get; init; }
  public required IReadOnlyList<string> Clients { get; init; }
  public required IReadOnlyList<SetupModel> Setup { get; init; }
  public string? Notes { get; init; }
  public required IReadOnlyList<string> Limitations { get; init; }

  /// <summary>Where to ask for missing artifacts (the ecosystem's or the top-level link).</summary>
  public string? Request { get; init; }

  public string? Docs { get; init; }
}

public sealed class DomainModel {
  public required string Id { get; init; }
  public required string Host { get; init; }
  public required string Path { get; init; }
  public required bool Wildcard { get; init; }
  public required string Ecosystem { get; init; }
  public required string Service { get; init; }
  public string? Note { get; init; }

  /// <summary>The URL "check my machine" requests, or null when it isn't checked.</summary>
  public string? Probe { get; init; }
}

public sealed class LinkModel {
  public required string Id { get; init; }
  public required string Title { get; init; }
  public required string Url { get; init; }
  public required string Category { get; init; }
  public string? Description { get; init; }
  public IconModel? Icon { get; init; }
  public required bool Health { get; init; }
  public required bool Featured { get; init; }
  public required IReadOnlyList<string> Keywords { get; init; }
}

public sealed class CertificateModel {
  public required string Subject { get; init; }
  public required string Issuer { get; init; }
  public required string Sha256 { get; init; }
  public required string SerialNumber { get; init; }
  public required DateTimeOffset NotBefore { get; init; }
  public required DateTimeOffset NotAfter { get; init; }
  public required bool IsCa { get; init; }
  public required bool SelfSigned { get; init; }
}

public sealed class CaModel {
  public required string Name { get; init; }
  public required string Title { get; init; }
  public string? Description { get; init; }

  /// <summary>Download path, e.g. <c>/ca/corp-root-ca.crt</c>.</summary>
  public required string Url { get; init; }

  public required string FileName { get; init; }
  public required IReadOnlyList<CertificateModel> Certificates { get; init; }
}

public sealed class StatusResponse {
  public required DateTimeOffset GeneratedAt { get; init; }
  public required double IntervalSeconds { get; init; }
  public DateTimeOffset? LastRound { get; init; }
  public required ConfigStatus Config { get; init; }

  public required IReadOnlyDictionary<string, TargetStatus> Services {
    get;
    init;
  }

  public required IReadOnlyDictionary<string, TargetStatus> Links { get; init; }

  public required IReadOnlyDictionary<string, TargetStatus> Domains {
    get;
    init;
  }
}

public sealed class ConfigStatus {
  public required string Path { get; init; }

  /// <summary>Whether the last attempt to load the file succeeded.</summary>
  public required bool Valid { get; init; }

  public required DateTimeOffset AttemptedAt { get; init; }

  /// <summary>The revision being served (the last valid one).</summary>
  public required string Revision { get; init; }

  public required DateTimeOffset LoadedAt { get; init; }

  /// <summary>Problems of the last attempt; empty when it succeeded.</summary>
  public required IReadOnlyList<ProblemModel> Problems { get; init; }
}

public sealed record ProblemModel(
  string Path,
  int Line,
  int Column,
  string Message
);

public sealed class TargetStatus {
  public required HealthState State { get; init; }
  public required string Url { get; init; }
  public double? LatencyMs { get; init; }
  public string? Error { get; init; }
  public int? StatusCode { get; init; }
  public required DateTimeOffset CheckedAt { get; init; }
  public required DateTimeOffset ChangedAt { get; init; }
}

public sealed class ResolveResponse {
  public required string Query { get; init; }
  public required string Kind { get; init; }
  public required string Host { get; init; }
  public int? Port { get; init; }
  public required string Path { get; init; }
  public required string Normalized { get; init; }
  public required bool Mirrored { get; init; }
  public required string Message { get; init; }
  public string? Domain { get; init; }
  public bool? Wildcard { get; init; }
  public string? Ecosystem { get; init; }
  public string? Service { get; init; }
  public string? Note { get; init; }

  /// <summary>Where to ask for it (not mirrored) or for missing artifacts (mirrored).</summary>
  public string? Request { get; init; }
}

public sealed record ErrorResponse(string Error);

public sealed record HealthResponse(
  string Status,
  string Version,
  string? Revision
);