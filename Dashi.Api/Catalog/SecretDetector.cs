using System.Text.RegularExpressions;

namespace Dashi.Api.Catalog;

/// <summary>
///   Recognises values and keys that look like credentials. Dashi's config
///   is public (it is what the API serves), so it must never contain one.
///   The patterns are specific enough not to fire on placeholders such as
///   <c>${NPM_TOKEN}</c>.
/// </summary>
internal static partial class SecretDetector {
  private static readonly (Regex Pattern, string What)[] S_VALUE_PATTERNS_ = [
    (PrivateKey(), "a private key"),
    (GitHubToken(), "a GitHub token"),
    (GitLabToken(), "a GitLab token"),
    (AwsKey(), "an AWS access key"),
    (SlackToken(), "a Slack token"),
    (NpmToken(), "an npm token"),
    (NuGetKey(), "a NuGet API key"),
    (Jwt(), "a JSON web token"),
    (UrlPassword(), "a URL with a password"),
    (QueryCredential(), "a URL with a credential in its query"),
    (AuthorizationValue(), "an Authorization header value"),
    (NpmAuthToken(), "an npm auth token")
  ];

  private static readonly string[] S_SECRET_KEYS_ = [
    "password",
    "passwd",
    "secret",
    "token",
    "apikey",
    "privatekey",
    "credential",
    "accesskey",
    "secretkey",
    "authtoken",
    "bearer"
  ];

  /// <summary>Describes what <paramref name="value" /> looks like, or null.</summary>
  public static string? ValueLooksLikeSecret(string value) {
    foreach ((Regex pattern, string what) in S_VALUE_PATTERNS_) {
      if (pattern.IsMatch(value)) {
        return what;
      }
    }

    return null;
  }

  /// <summary>True for keys such as <c>password</c>, <c>api_key</c> or <c>clientSecret</c>.</summary>
  public static bool KeyLooksLikeSecret(string key) {
    string normalized = new(
      key.Where(char.IsAsciiLetterOrDigit)
         .Select(char.ToLowerInvariant)
         .ToArray()
    );
    return normalized is "auth" or "pass" or "pwd" ||
           S_SECRET_KEYS_.Any(
             secret => normalized.Contains(secret, StringComparison.Ordinal)
           );
  }

  [GeneratedRegex("-----BEGIN [A-Z0-9 ]*PRIVATE KEY-----")]
  private static partial Regex PrivateKey();

  [GeneratedRegex(
    @"\b(gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{30,})"
  )]
  private static partial Regex GitHubToken();

  [GeneratedRegex(@"\bglpat-[A-Za-z0-9_-]{20,}")]
  private static partial Regex GitLabToken();

  [GeneratedRegex(@"\b(AKIA|ASIA)[0-9A-Z]{16}\b")]
  private static partial Regex AwsKey();

  [GeneratedRegex(@"\bxox[abprs]-[A-Za-z0-9-]{10,}")]
  private static partial Regex SlackToken();

  [GeneratedRegex(@"\bnpm_[A-Za-z0-9]{36}\b")]
  private static partial Regex NpmToken();

  [GeneratedRegex(@"\boy2[a-z0-9]{43}\b")]
  private static partial Regex NuGetKey();

  [GeneratedRegex(
    @"\beyJ[A-Za-z0-9_-]{8,}\.eyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}"
  )]
  private static partial Regex Jwt();

  // scheme://user:password@host, but not placeholders like ${PASSWORD}.
  [GeneratedRegex(
    @"[A-Za-z][A-Za-z0-9+.-]*://[^/\s:@]+:(?!\$\{|<|\{\{)[^/\s@]+@"
  )]
  private static partial Regex UrlPassword();

  [GeneratedRegex(
    @"[?&](access_token|token|api[_-]?key|apikey|password|passwd|secret|sig|signature|X-Amz-Signature|X-Amz-Credential)=(?!\$\{|<|\{\{)[^&\s]+",
    RegexOptions.IgnoreCase
  )]
  private static partial Regex QueryCredential();

  [GeneratedRegex(
    @"\b(Bearer|Basic)\s+(?!\$\{|<|\{\{)[A-Za-z0-9+/=._-]{16,}",
    RegexOptions.IgnoreCase
  )]
  private static partial Regex AuthorizationValue();

  [GeneratedRegex(
    @"_auth(Token)?\s*=\s*(?!\$\{|<|\{\{)[^\s""']{8,}",
    RegexOptions.IgnoreCase
  )]
  private static partial Regex NpmAuthToken();
}