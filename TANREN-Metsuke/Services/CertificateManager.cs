using System;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace TANREN_Metsuke.Services;

// makes the TLS certificate for one sync server. No need to keep it around, the phone gets the fingerprint
// from the QR code. This way the private key never gets saved in the app folder
public static class CertificateManager
{
    private const string CertSubject = "CN=TANREN Metsuke Sync";
    private const string ServerAuthOid = "1.3.6.1.5.5.7.3.1";
    private static readonly string LegacyCertPath = Path.Combine(AppPaths.BaseDir, "sync_cert.pfx");

    public static X509Certificate2 Create()
    {
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest(CertSubject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, critical: false));
        req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(ServerAuthOid)], critical: false));

        using var ephemeral = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        // Windows TLS can't use a key that is only in memory. Loading it again like this puts it in a protected Windows
        // key container, and it goes away when we dispose the certificate (because there is no PersistKeySet flag)
        return X509CertificateLoader.LoadPkcs12(ephemeral.Export(X509ContentType.Pfx), password: null);
    }

    public static string Fingerprint(X509Certificate2 cert) => Convert.ToHexStringLower(SHA256.HashData(cert.RawData));

    // older versions saved the private key in this file with no password, get rid of it
    public static void DeleteLegacyFile()
    {
        try { File.Delete(LegacyCertPath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
