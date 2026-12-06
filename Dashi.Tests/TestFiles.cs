using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Dashi.Api.Catalog;

namespace Dashi.Tests;

/// <summary>
///   A temporary directory laid out like <c>/etc/dashi</c>: the config, an
///   <c>icons</c> directory and a <c>ca</c> directory with a test CA.
/// </summary>
public sealed class TestFiles : IDisposable {
  public const string C_MINIMAL_CONFIG = """
                                         title: Test portal
                                         services:
                                           noodle:
                                             title: Noodle
                                             url: https://npm.corp.example
                                         ecosystems:
                                           npm:
                                             title: npm
                                             service: noodle
                                             domains:
                                               - registry.npmjs.org
                                         """;

  public TestFiles() {
    Root = Path.Combine(
      Path.GetTempPath(),
      $"dashi-test-{Guid.NewGuid():N}"
    );
    Directory.CreateDirectory(Root);
    Directory.CreateDirectory(IconsDirectory);
    Directory.CreateDirectory(Path.Combine(Root, "ca"));
    File.WriteAllText(
      Path.Combine(IconsDirectory, "noodle.svg"),
      "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 16 16\"/>"
    );
    CaPem = TestCertificates.CreateCaPem("Test Root CA");
    File.WriteAllText(Path.Combine(Root, "ca", "test-ca.crt"), CaPem);
  }

  public string Root { get; }

  public string ConfigPath => Path.Combine(Root, "dashi.yaml");

  public string IconsDirectory => Path.Combine(Root, "icons");

  public string CaPem { get; }

  public void Dispose() {
    try {
      Directory.Delete(Root, true);
    } catch (IOException) {
      // A watcher may still hold the directory for a moment.
    }
  }

  public TestFiles WithConfig(string yaml) {
    File.WriteAllText(ConfigPath, yaml);
    return this;
  }

  /// <summary>Writes the file under <paramref name="relative" />, creating directories.</summary>
  public string Write(string relative, string content) {
    string path = Path.Combine(Root, relative);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, content);
    return path;
  }

  public CatalogReadResult Read(string yaml) {
    return CatalogReader.Read(
      yaml,
      ConfigPath,
      IconsDirectory,
      DateTimeOffset.UnixEpoch
    );
  }

  public PortalCatalog ReadValid(string yaml) {
    CatalogReadResult result = Read(yaml);
    Assert.True(
      result.Catalog != null,
      string.Join(Environment.NewLine, result.Problems)
    );
    return result.Catalog!;
  }
}

public static class TestCertificates {
  public static string CreateCaPem(string common_name,
                                   DateTimeOffset? not_after = null,
                                   bool certificate_authority = true) {
    using X509Certificate2 certificate = CreateCa(
      common_name,
      not_after,
      certificate_authority
    );
    return certificate.ExportCertificatePem();
  }

  public static X509Certificate2 CreateCa(string common_name,
                                          DateTimeOffset? not_after = null,
                                          bool certificate_authority = true) {
    using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    CertificateRequest request = new(
      $"CN={common_name}, O=Dashi Tests",
      key,
      HashAlgorithmName.SHA256
    );
    request.CertificateExtensions.Add(
      new X509BasicConstraintsExtension(certificate_authority, false, 0, true)
    );
    DateTimeOffset now = DateTimeOffset.UtcNow;
    return request.CreateSelfSigned(
      now.AddDays(-1),
      not_after ?? now.AddYears(5)
    );
  }
}