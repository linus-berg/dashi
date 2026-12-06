namespace Dashi.Api.Catalog;

public enum NoticeLevel {
  INFO,
  WARNING,
  DANGER
}

public sealed record Notice(NoticeLevel Level, string Text);

/// <summary>
///   An icon from the config: a Blueprint icon name, or a file in the icons
///   directory.
/// </summary>
public sealed record IconRef(string? Blueprint, string? File);

/// <summary>Something deployed that answers requests (Noodle, a file archive, ...).</summary>
public sealed class ServiceEntry {
  public required string Id { get; init; }
  public required string Title { get; init; }
  public required Uri Url { get; init; }

  /// <summary>What Dashi checks; null when checks are disabled.</summary>
  public Uri? HealthUrl { get; init; }

  public Uri? Docs { get; init; }
  public IconRef? Icon { get; init; }
  public string? Description { get; init; }

  /// <summary>
  ///   The public protocol the service speaks (<c>npm</c>, <c>nuget</c>, ...).
  ///   Reserved for package lookup; shown, not used yet.
  /// </summary>
  public string? Protocol { get; init; }
}

public sealed record SetupSnippet(string Label, string Code, string? Note);

/// <summary>What a developer thinks in: npm, NuGet, container images, ...</summary>
public sealed class EcosystemEntry {
  public required string Id { get; init; }
  public required string Title { get; init; }
  public required string Category { get; init; }
  public IconRef? Icon { get; init; }

  /// <summary>Default service of the ecosystem's domains (may be null when every domain names its own).</summary>
  public string? ServiceId { get; init; }

  public string? Description { get; init; }
  public IReadOnlyList<string> Clients { get; init; } = [];
  public IReadOnlyList<SetupSnippet> Setup { get; init; } = [];
  public string? Notes { get; init; }
  public IReadOnlyList<string> Limitations { get; init; } = [];

  /// <summary>Where to ask for missing artifacts (falls back to the top-level link).</summary>
  public Uri? Request { get; init; }

  public Uri? Docs { get; init; }
}

/// <summary>
///   A public host, optionally with a path prefix, that internal DNS points
///   at a service.
/// </summary>
public sealed class DomainEntry {
  /// <summary>Host and path as written (normalised), e.g. <c>charts.example.org/stable</c>.</summary>
  public required string Id { get; init; }

  /// <summary>Lower-case host; starts with <c>*.</c> for a wildcard.</summary>
  public required string Host { get; init; }

  /// <summary>Path prefix without a trailing slash, or empty.</summary>
  public required string Path { get; init; }

  public bool IsWildcard => Host.StartsWith("*.", StringComparison.Ordinal);

  public required string EcosystemId { get; init; }
  public required string ServiceId { get; init; }
  public string? Note { get; init; }

  /// <summary>What Dashi and the browser request to check the domain; null: not checked.</summary>
  public Uri? ProbeUrl { get; init; }
}

/// <summary>A developer tool or internal system.</summary>
public sealed class LinkEntry {
  public required string Id { get; init; }
  public required string Title { get; init; }
  public required Uri Url { get; init; }
  public required string Category { get; init; }
  public string? Description { get; init; }
  public IconRef? Icon { get; init; }
  public Uri? HealthUrl { get; init; }
  public bool Featured { get; init; }
  public IReadOnlyList<string> Keywords { get; init; } = [];
}

/// <summary>One certificate of a CA file.</summary>
public sealed record CertificateInfo(
  string Subject,
  string Issuer,
  string Sha256,
  string SerialNumber,
  DateTimeOffset NotBefore,
  DateTimeOffset NotAfter,
  bool IsCertificateAuthority,
  bool IsSelfSigned
);

/// <summary>A CA certificate file served for download.</summary>
public sealed class CaEntry {
  public required string Name { get; init; }
  public required string Title { get; init; }
  public string? Description { get; init; }
  public required string FilePath { get; init; }

  /// <summary>The file as read when the config was loaded.</summary>
  public required byte[] Pem { get; init; }

  public required IReadOnlyList<CertificateInfo> Certificates { get; init; }
}

/// <summary>
///   A complete, validated config. Immutable: a reload builds a new one and
///   swaps it in.
/// </summary>
public sealed class PortalCatalog {
  public required string Title { get; init; }
  public Notice? Notice { get; init; }

  /// <summary>Category headings in display order (listed ones first).</summary>
  public required IReadOnlyList<string> Categories { get; init; }

  /// <summary>Where to ask for something that isn't mirrored.</summary>
  public Uri? Request { get; init; }

  public required IReadOnlyList<ServiceEntry> Services { get; init; }
  public required IReadOnlyList<EcosystemEntry> Ecosystems { get; init; }
  public required IReadOnlyList<DomainEntry> Domains { get; init; }
  public required IReadOnlyList<LinkEntry> Links { get; init; }
  public required IReadOnlyList<CaEntry> Cas { get; init; }

  /// <summary>Content hash of the config and CA files.</summary>
  public required string Revision { get; init; }

  public required DateTimeOffset LoadedAt { get; init; }

  public ServiceEntry? FindService(string id) {
    return Services.FirstOrDefault(s => s.Id == id);
  }

  public CaEntry? FindCa(string name) {
    return Cas.FirstOrDefault(c => c.Name == name);
  }

  /// <summary>The origins the browser's machine check may connect to.</summary>
  public IReadOnlyList<string> ProbeOrigins() {
    return Domains.Where(d => d.ProbeUrl != null)
                  .Select(d => d.ProbeUrl!.GetLeftPart(UriPartial.Authority))
                  .Distinct(StringComparer.Ordinal)
                  .Order(StringComparer.Ordinal)
                  .ToList();
  }
}