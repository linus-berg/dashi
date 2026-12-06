using System.Security.Cryptography;
using System.Text;

namespace Dashi.Api.Catalog;

/// <summary>The result of one attempt to load the config file.</summary>
public sealed class CatalogLoadResult {
  public PortalCatalog? Catalog { get; init; }
  public required IReadOnlyList<ConfigProblem> Problems { get; init; }
  public required IReadOnlyList<string> ReferencedFiles { get; init; }

  /// <summary>Hash of the config and CA files as read, to notice changes.</summary>
  public required string Fingerprint { get; init; }

  public required DateTimeOffset AttemptedAt { get; init; }

  public bool Success => Catalog != null;
}

/// <summary>Reads the config file from disk and checks it.</summary>
public sealed class CatalogLoader {
  public const int C_MAX_CONFIG_BYTES = 4 * 1024 * 1024;

  private readonly TimeProvider time_;

  public CatalogLoader(string config_path,
                       string icons_path,
                       TimeProvider time) {
    ConfigPath = Path.GetFullPath(config_path);
    IconsPath = Path.GetFullPath(icons_path);
    time_ = time;
  }

  public string ConfigPath { get; }

  public string IconsPath { get; }

  public CatalogLoadResult Load() {
    DateTimeOffset now = time_.GetUtcNow();
    byte[]? bytes = ReadConfig(out string? error);
    if (bytes == null) {
      return new CatalogLoadResult {
        Problems = [new ConfigProblem("", 0, 0, error!)],
        ReferencedFiles = [],
        Fingerprint = Fingerprint([]),
        AttemptedAt = now
      };
    }

    string text;
    try {
      // Strict decoding: a binary or Latin-1 file is reported, not mangled.
      text = new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
    } catch (DecoderFallbackException) {
      return new CatalogLoadResult {
        Problems = [new ConfigProblem("", 0, 0, "the file is not UTF-8 text")],
        ReferencedFiles = [],
        Fingerprint = Fingerprint([]),
        AttemptedAt = now
      };
    }

    CatalogReadResult result = CatalogReader.Read(
      text,
      ConfigPath,
      IconsPath,
      now
    );
    return new CatalogLoadResult {
      Catalog = result.Catalog,
      Problems = result.Problems,
      ReferencedFiles = result.ReferencedFiles,
      Fingerprint = Fingerprint(result.ReferencedFiles, bytes),
      AttemptedAt = now
    };
  }

  /// <summary>
  ///   Hashes the config file and <paramref name="referenced" /> files as they
  ///   are now. Missing files hash differently from empty ones.
  /// </summary>
  public string Fingerprint(IReadOnlyList<string> referenced,
                            byte[]? config = null) {
    using IncrementalHash hash = IncrementalHash.CreateHash(
      HashAlgorithmName.SHA256
    );
    Append(hash, config ?? ReadConfig(out _));
    foreach (string file in referenced) {
      Append(hash, TryRead(file));
    }

    return Convert.ToHexStringLower(hash.GetHashAndReset());
  }

  private byte[]? ReadConfig(out string? error) {
    error = null;
    try {
      FileInfo info = new(ConfigPath);
      if (!info.Exists) {
        error = $"config file {ConfigPath} not found";
        return null;
      }

      if (info.Length > C_MAX_CONFIG_BYTES) {
        error = $"config file {ConfigPath} is larger than 4 MiB";
        return null;
      }

      return File.ReadAllBytes(ConfigPath);
    } catch (Exception e) when
      (e is IOException or UnauthorizedAccessException) {
      error = $"config file {ConfigPath} can't be read: {e.Message}";
      return null;
    }
  }

  private static byte[]? TryRead(string path) {
    try {
      FileInfo info = new(path);
      return info is {
        Exists: true, Length: <= CertificateInspector.C_MAX_FILE_BYTES
      }
        ? File.ReadAllBytes(path)
        : null;
    } catch (Exception e) when
      (e is IOException or UnauthorizedAccessException) {
      return null;
    }
  }

  private static void Append(IncrementalHash hash, byte[]? content) {
    if (content == null) {
      hash.AppendData("missing"u8);
      return;
    }

    hash.AppendData(BitConverter.GetBytes(content.LongLength));
    hash.AppendData(content);
  }
}