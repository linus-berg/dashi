using System.Text.RegularExpressions;
using Dashi.Api.Catalog;

namespace Dashi.Api.Resolving;

public enum AddressKind {
  /// <summary>Written with a scheme (<c>https://</c>, <c>oci://</c>, ...) or as <c>user@host:path</c>.</summary>
  URL,

  /// <summary>A host, <c>host:port</c> or <c>host/path</c>.</summary>
  HOST,

  /// <summary>A container image reference such as <c>nginx:1.27</c>.</summary>
  IMAGE
}

/// <summary>An address, taken apart.</summary>
/// <param name="Kind">How it was written.</param>
/// <param name="Host">Lower-case host.</param>
/// <param name="Port">An explicit port other than the scheme's default and 443, else null.</param>
/// <param name="Path">The path, starting with '/' (may be just "/").</param>
/// <param name="Normalized">The address in canonical form, e.g. <c>docker.io/library/nginx:1.27</c>.</param>
public sealed record ParsedAddress(
  AddressKind Kind,
  string Host,
  int? Port,
  string Path,
  string Normalized
);

/// <summary>Which domain entry (if any) answers an address.</summary>
public sealed record Resolution(DomainEntry? Domain, string Message);

/// <summary>
///   Answers "which internal service answers this address?" for URLs, hosts
///   and container image references.
/// </summary>
public static partial class AddressResolver {
  public const int C_MAX_LENGTH = 2048;

  /// <summary>Docker Hub's names: they are all the same registry.</summary>
  private static readonly string[] S_DOCKER_HUB_ = [
    "docker.io",
    "index.docker.io",
    "registry-1.docker.io"
  ];

  public static bool TryParse(string? input,
                              out ParsedAddress? address,
                              out string error) {
    address = null;
    string text = (input ?? "").Trim();
    if (text.Length == 0) {
      error = "Enter a URL, a host or a container image.";
      return false;
    }

    if (text.Length > C_MAX_LENGTH) {
      error = $"That is longer than {C_MAX_LENGTH} characters.";
      return false;
    }

    if (text.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))) {
      error = "An address can't contain spaces.";
      return false;
    }

    Match scheme = Scheme().Match(text);
    if (scheme.Success) {
      string name = scheme.Groups[1].Value.ToLowerInvariant();
      string rest = text[scheme.Length..];
      // skopeo and friends write images as docker://nginx.
      if (name is "docker" or "docker-image" or "container") {
        return TryParseImage(rest, out address, out error);
      }

      return TryParseUrl(text, out address, out error);
    }

    Match scp = ScpLike().Match(text);
    if (scp.Success && scp.Groups[1].Value.Contains('.')) {
      return Finish(
        AddressKind.URL,
        scp.Groups[1].Value,
        null,
        $"/{scp.Groups[2].Value}",
        text,
        out address,
        out error
      );
    }

    int slash = text.IndexOf('/');
    string first = slash < 0 ? text : text[..slash];
    if (slash < 0) {
      return TryParseSingle(text, out address, out error);
    }

    if (first.Contains('.') ||
        first.Contains(':') ||
        first.Equals("localhost", StringComparison.OrdinalIgnoreCase)) {
      string path = text[slash..];
      if (!SplitPort(first, out string host, out int? port, out error)) {
        return false;
      }

      bool image = LooksLikeImagePath(path);
      if (image) {
        return TryParseImage(text, out address, out error);
      }

      return Finish(
        AddressKind.HOST,
        host,
        port,
        path,
        text,
        out address,
        out error
      );
    }

    // org/app:1 is a Docker Hub image.
    return TryParseImage(text, out address, out error);
  }

  /// <summary>Finds the most specific domain entry that answers <paramref name="address" />.</summary>
  public static Resolution Resolve(PortalCatalog catalog,
                                   ParsedAddress address) {
    if (address.Port != null) {
      return new Resolution(
        null,
        $"Only the standard HTTPS port is mirrored; this address uses port {address.Port}."
      );
    }

    bool docker_hub = S_DOCKER_HUB_.Contains(address.Host);
    DomainEntry? best = null;
    (int, int, int) best_rank = (-1, -1, -1);
    foreach (DomainEntry domain in catalog.Domains) {
      int host_rank;
      if (domain.Host == address.Host) {
        host_rank = 3;
      } else if (docker_hub && S_DOCKER_HUB_.Contains(domain.Host)) {
        host_rank = 2;
      } else if (domain.IsWildcard &&
                 HostNames.Matches(domain.Host, address.Host)) {
        host_rank = 1;
      } else {
        continue;
      }

      if (!HostNames.PathMatches(domain.Path, address.Path)) {
        continue;
      }

      (int, int, int) rank = (host_rank, domain.Host.Length,
                              domain.Path.Length);
      if (rank.CompareTo(best_rank) > 0) {
        best = domain;
        best_rank = rank;
      }
    }

    if (best == null) {
      return new Resolution(
        null,
        $"{address.Host} is not mirrored here."
      );
    }

    ServiceEntry? service = catalog.FindService(best.ServiceId);
    return new Resolution(
      best,
      $"{best.Id} is answered by {service?.Title ?? best.ServiceId}."
    );
  }

  private static bool TryParseUrl(string text,
                                  out ParsedAddress? address,
                                  out string error) {
    address = null;
    if (!Uri.TryCreate(text, UriKind.Absolute, out Uri? uri) ||
        uri.Host.Length == 0) {
      error = "That URL can't be read.";
      return false;
    }

    int? port = uri.IsDefaultPort || uri.Port is 443 or -1 ? null : uri.Port;
    string path = uri.AbsolutePath.Length == 0 ? "/" : uri.AbsolutePath;
    return Finish(
      AddressKind.URL,
      uri.Host,
      port,
      path,
      text,
      out address,
      out error
    );
  }

  /// <summary>Text without a slash: a host, host:port, or a Docker Hub image.</summary>
  private static bool TryParseSingle(string text,
                                     out ParsedAddress? address,
                                     out string error) {
    address = null;
    if (text.Contains('@')) {
      return TryParseImage(text, out address, out error);
    }

    int colon = text.LastIndexOf(':');
    if (colon > 0) {
      string after = text[(colon + 1)..];
      string before = text[..colon];
      bool port = after.Length > 0 && after.All(char.IsAsciiDigit);
      if (port &&
          (before.Contains('.') ||
           before.Equals("localhost", StringComparison.OrdinalIgnoreCase))) {
        if (!SplitPort(
              text,
              out string host,
              out int? port_number,
              out error
            )) {
          return false;
        }

        return Finish(
          AddressKind.HOST,
          host,
          port_number,
          "/",
          text,
          out address,
          out error
        );
      }

      // nginx:1.27, python:3.13-slim
      return TryParseImage(text, out address, out error);
    }

    if (text.Contains('.')) {
      return Finish(
        AddressKind.HOST,
        text,
        null,
        "/",
        text,
        out address,
        out error
      );
    }

    return TryParseImage(text, out address, out error);
  }

  /// <summary>
  ///   Parses an image reference the way Docker does: a first component with
  ///   a dot or colon (or <c>localhost</c>) is the registry, otherwise the
  ///   registry is Docker Hub, where one-part names are in <c>library/</c>.
  /// </summary>
  private static bool TryParseImage(string text,
                                    out ParsedAddress? address,
                                    out string error) {
    address = null;
    string reference = text;
    string digest = "";
    int at = reference.IndexOf('@');
    if (at >= 0) {
      digest = reference[at..];
      reference = reference[..at];
      if (!Digest().IsMatch(digest)) {
        error = "That digest isn't valid (expected @sha256:<64 hex digits>).";
        return false;
      }
    }

    string tag = "";
    int last_slash = reference.LastIndexOf('/');
    int tag_colon = reference.LastIndexOf(':');
    if (tag_colon > last_slash) {
      tag = reference[tag_colon..];
      reference = reference[..tag_colon];
      if (!Tag().IsMatch(tag[1..])) {
        error = "That tag isn't valid.";
        return false;
      }
    }

    int slash = reference.IndexOf('/');
    string registry = "docker.io";
    string repository = reference;
    if (slash > 0) {
      string first = reference[..slash];
      if (first.Contains('.') ||
          first.Contains(':') ||
          first.Equals("localhost", StringComparison.OrdinalIgnoreCase)) {
        registry = first.ToLowerInvariant();
        repository = reference[(slash + 1)..];
      }
    }

    if (!SplitPort(registry, out string host, out int? port, out error)) {
      return false;
    }

    if (S_DOCKER_HUB_.Contains(host)) {
      host = "docker.io";
      if (!repository.Contains('/')) {
        repository = $"library/{repository}";
      }
    }

    if (repository.Length == 0 || !Repository().IsMatch(repository)) {
      error =
        "That isn't a valid image name (lower-case letters, digits, '.', '_', '-' and '/').";
      return false;
    }

    string registry_text = port == null ? host : $"{host}:{port}";
    return Finish(
      AddressKind.IMAGE,
      host,
      port,
      $"/{repository}",
      $"{registry_text}/{repository}{tag}{digest}",
      out address,
      out error
    );
  }

  private static bool LooksLikeImagePath(string path) {
    string last = path[(path.LastIndexOf('/') + 1)..];
    return path.Contains("@sha256:", StringComparison.Ordinal) ||
           last.Contains(':') && !path.Contains('?') && !path.Contains('#');
  }

  private static bool SplitPort(string text,
                                out string host,
                                out int? port,
                                out string error) {
    host = text;
    port = null;
    error = "";
    int colon = text.LastIndexOf(':');
    if (colon < 0) {
      return true;
    }

    string digits = text[(colon + 1)..];
    if (!int.TryParse(digits, out int number) ||
        number is < 1 or > 65535 ||
        !digits.All(char.IsAsciiDigit)) {
      error = $"'{digits}' is not a port number.";
      return false;
    }

    host = text[..colon];
    port = number == 443 ? null : number;
    return true;
  }

  private static bool Finish(AddressKind kind,
                             string host,
                             int? port,
                             string path,
                             string normalized,
                             out ParsedAddress? address,
                             out string error) {
    address = null;
    string lower = host.ToLowerInvariant().TrimEnd('.');
    bool valid_host = lower == "localhost" ||
                      HostNames.IsValidHost(lower, out _) ||
                      System.Net.IPAddress.TryParse(
                        lower.Trim('[', ']'),
                        out _
                      );
    if (!valid_host) {
      error = $"'{MapReader.Shorten(host)}' is not a valid host name.";
      return false;
    }

    error = "";
    address = new ParsedAddress(
      kind,
      lower,
      port,
      path.Length == 0 ? "/" : path,
      normalized
    );
    return true;
  }

  [GeneratedRegex("^([a-zA-Z][a-zA-Z0-9+.-]*)://")]
  private static partial Regex Scheme();

  // git@github.com:org/repo.git (but not host:port).
  [GeneratedRegex(@"^[^@/:]+@([^@/:]+):(?!\d+(?:/|$))(.+)$")]
  private static partial Regex ScpLike();

  [GeneratedRegex("^@sha256:[a-f0-9]{64}$")]
  private static partial Regex Digest();

  [GeneratedRegex("^[A-Za-z0-9_][A-Za-z0-9_.-]{0,127}$")]
  private static partial Regex Tag();

  [GeneratedRegex(
    "^[a-z0-9]+(?:(?:[._]|__|-+)[a-z0-9]+)*(?:/[a-z0-9]+(?:(?:[._]|__|-+)[a-z0-9]+)*)*$"
  )]
  private static partial Regex Repository();
}