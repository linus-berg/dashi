using System.Net;

namespace Dashi.Api.Catalog;

/// <summary>Host name and domain (<c>host[/path]</c>) syntax.</summary>
internal static class HostNames {
  private const int C_MAX_HOST_LENGTH_ = 253;
  private const int C_MAX_LABEL_LENGTH_ = 63;

  /// <summary>
  ///   Parses a domain entry of the config: a host name (optionally a
  ///   leading-label wildcard such as <c>*.example.org</c>) and an optional
  ///   path prefix.
  /// </summary>
  public static bool TryParseDomain(string text,
                                    out string host,
                                    out string path,
                                    out string error) {
    host = "";
    path = "";
    string value = text.Trim();
    if (value.Contains("://", StringComparison.Ordinal)) {
      error = "write the host without a scheme, e.g. registry.npmjs.org";
      return false;
    }

    int slash = value.IndexOf('/');
    string host_part = slash < 0 ? value : value[..slash];
    string path_part = slash < 0 ? "" : value[slash..];
    if (host_part.Contains(':')) {
      error =
        "ports are not supported: domains are answered on the standard HTTPS port";
      return false;
    }

    if (!TryNormalizePath(path_part, out path, out error)) {
      return false;
    }

    string lower = host_part.ToLowerInvariant();
    bool wildcard = lower.StartsWith("*.", StringComparison.Ordinal);
    string name = wildcard ? lower[2..] : lower;
    if (wildcard && !name.Contains('.')) {
      error = "a wildcard needs at least two labels after '*.'";
      return false;
    }

    if (!IsValidHost(name, out error)) {
      return false;
    }

    host = lower;
    return true;
  }

  /// <summary>A DNS host name: letters, digits and hyphens, at least two labels.</summary>
  public static bool IsValidHost(string host, out string error) {
    if (host.Length == 0) {
      error = "the host is empty";
      return false;
    }

    if (host.Contains('*')) {
      error = "only a leading '*.' wildcard is allowed";
      return false;
    }

    if (IPAddress.TryParse(host, out _)) {
      error = "IP addresses are not domains; use a host name";
      return false;
    }

    if (host.Length > C_MAX_HOST_LENGTH_) {
      error = "the host name is longer than 253 characters";
      return false;
    }

    string[] labels = host.Split('.');
    if (labels.Length < 2) {
      error = "a public host name has at least two labels, e.g. example.org";
      return false;
    }

    foreach (string label in labels) {
      if (label.Length == 0 || label.Length > C_MAX_LABEL_LENGTH_) {
        error = "every label must have 1 to 63 characters";
        return false;
      }

      if (!label.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-')) {
        error =
          "use letters, digits and hyphens only (punycode for international names)";
        return false;
      }

      if (label.StartsWith('-') || label.EndsWith('-')) {
        error = "labels can't start or end with a hyphen";
        return false;
      }
    }

    if (labels[^1].All(char.IsAsciiDigit)) {
      error = "the last label can't be numeric";
      return false;
    }

    error = "";
    return true;
  }

  /// <summary>
  ///   True when <paramref name="pattern" /> (an exact host or a wildcard)
  ///   matches <paramref name="host" />. A wildcard matches exactly one
  ///   label, like a certificate's: <c>*.example.org</c> matches
  ///   <c>a.example.org</c> but neither <c>example.org</c> nor
  ///   <c>a.b.example.org</c>.
  /// </summary>
  public static bool Matches(string pattern, string host) {
    if (!pattern.StartsWith("*.", StringComparison.Ordinal)) {
      return string.Equals(pattern, host, StringComparison.Ordinal);
    }

    string suffix = pattern[1..];
    if (!host.EndsWith(suffix, StringComparison.Ordinal)) {
      return false;
    }

    string label = host[..^suffix.Length];
    return label.Length > 0 && !label.Contains('.');
  }

  /// <summary>
  ///   True when <paramref name="path" /> is <paramref name="prefix" /> or
  ///   below it (segment-wise: <c>/a</c> covers <c>/a/b</c>, not <c>/ab</c>).
  /// </summary>
  public static bool PathMatches(string prefix, string path) {
    if (prefix.Length == 0) {
      return true;
    }

    if (!path.StartsWith(prefix, StringComparison.Ordinal)) {
      return false;
    }

    return path.Length == prefix.Length || path[prefix.Length] == '/';
  }

  private static bool TryNormalizePath(string path,
                                       out string normalized,
                                       out string error) {
    normalized = "";
    error = "";
    if (path.Length == 0) {
      return true;
    }

    if (path.IndexOfAny(['?', '#', ' ', '\t', '\\']) >= 0) {
      error =
        "the path prefix can't contain a query, fragment, spaces or backslashes";
      return false;
    }

    if (path.Contains("//", StringComparison.Ordinal) ||
        path.Split('/').Any(segment => segment is "." or "..")) {
      error = "the path prefix can't contain empty, '.' or '..' segments";
      return false;
    }

    normalized = path.TrimEnd('/');
    return true;
  }
}