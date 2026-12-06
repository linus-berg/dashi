using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Dashi.Api.Catalog;

/// <summary>Reads CA certificate files (PEM) and describes their certificates.</summary>
internal static class CertificateInspector {
  public const int C_MAX_FILE_BYTES = 1024 * 1024;

  /// <summary>
  ///   Parses every <c>CERTIFICATE</c> block of a PEM file. Fails for files
  ///   without one, for DER files and for files that contain a private key.
  /// </summary>
  public static bool TryInspect(byte[] file,
                                out List<CertificateInfo> certificates,
                                out string error) {
    certificates = [];
    if (file.Length > C_MAX_FILE_BYTES) {
      error = "the file is larger than 1 MiB; is it really a CA certificate?";
      return false;
    }

    if (file.Length > 0 && file[0] == 0x30) {
      error =
        "the file is DER, not PEM; convert it with " +
        "'openssl x509 -inform der -in ca.cer -out ca.crt'";
      return false;
    }

    string text;
    try {
      text = new UTF8Encoding(false, true).GetString(file);
    } catch (DecoderFallbackException) {
      error = "not a PEM file (it is binary)";
      return false;
    }

    // Checked on the text as a whole, so that even a damaged key block is
    // never served.
    if (text.Contains("PRIVATE KEY-----", StringComparison.Ordinal)) {
      error =
        "the file contains a private key; mount only the CA's certificate";
      return false;
    }

    ReadOnlySpan<char> remaining = text;
    while (PemEncoding.TryFind(remaining, out PemFields fields)) {
      string label = remaining[fields.Label].ToString();
      if (label.Contains("PRIVATE KEY", StringComparison.Ordinal)) {
        error =
          "the file contains a private key; mount only the CA's certificate";
        certificates.Clear();
        return false;
      }

      if (label != "CERTIFICATE") {
        error = $"unexpected PEM block '{label}' (expected CERTIFICATE)";
        certificates.Clear();
        return false;
      }

      byte[] der = Convert.FromBase64String(
        remaining[fields.Base64Data].ToString()
      );
      try {
        using X509Certificate2 certificate =
          X509CertificateLoader.LoadCertificate(der);
        certificates.Add(Describe(certificate));
      } catch (CryptographicException e) {
        error = $"a CERTIFICATE block can't be read: {e.Message}";
        certificates.Clear();
        return false;
      }

      remaining = remaining[fields.Location.End..];
    }

    if (certificates.Count == 0) {
      error =
        "not a PEM certificate (expected '-----BEGIN CERTIFICATE-----')";
      return false;
    }

    error = "";
    return true;
  }

  public static CertificateInfo Describe(X509Certificate2 certificate) {
    X509BasicConstraintsExtension? constraints = certificate.Extensions
      .OfType<X509BasicConstraintsExtension>()
      .FirstOrDefault();
    byte[] hash = SHA256.HashData(certificate.RawData);
    return new CertificateInfo(
      certificate.Subject,
      certificate.Issuer,
      Convert.ToHexString(hash)
             .Chunk(2)
             .Select(pair => new string(pair))
             .Aggregate((a, b) => $"{a}:{b}"),
      certificate.SerialNumber,
      new DateTimeOffset(certificate.NotBefore.ToUniversalTime()),
      new DateTimeOffset(certificate.NotAfter.ToUniversalTime()),
      constraints?.CertificateAuthority ?? false,
      certificate.SubjectName.RawData.AsSpan()
                 .SequenceEqual(certificate.IssuerName.RawData)
    );
  }
}