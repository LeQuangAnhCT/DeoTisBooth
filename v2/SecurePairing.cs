using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;

namespace DeoTis;

public static class LanIdentity
{
    public static bool ValidFingerprint(string? value) =>
        value != null && Regex.IsMatch(value, @"\A[0-9a-fA-F]{64}\z");
    public static bool ValidCode(string? value) =>
        value != null && Regex.IsMatch(value, @"\A[0-9]{6}\z");

    public static bool TryAddress(string? value, string scheme, out Uri uri)
    {
        uri = null!;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var parsed) ||
            parsed.Scheme != scheme || parsed.UserInfo != "" ||
            parsed.AbsolutePath != "/" || parsed.Query != "" || parsed.Fragment != "" ||
            !IPAddress.TryParse(parsed.Host, out var ip) ||
            ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            return false;
        var b = ip.GetAddressBytes();
        if (!(b[0] == 10 || b[0] == 172 && b[1] >= 16 && b[1] <= 31 ||
              b[0] == 192 && b[1] == 168 || b[0] == 127))
            return false;
        uri = parsed;
        return true;
    }

    // The fingerprint must be copied from the local Admin console, not learned
    // from an unauthenticated network response. No TOFU or accept-all callback.
    public static HttpClient PinnedClient(string fingerprint)
    {
        if (!ValidFingerprint(fingerprint)) throw new ArgumentException("Invalid fingerprint");
        return new HttpClient(new HttpClientHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback = (_, cert, _, _) =>
                cert != null &&
                DateTime.UtcNow >= cert.NotBefore.ToUniversalTime() &&
                DateTime.UtcNow < cert.NotAfter.ToUniversalTime() &&
                Rules.Same(cert.GetCertHashString(HashAlgorithmName.SHA256), fingerprint.ToUpperInvariant())
        }) { Timeout = TimeSpan.FromSeconds(4) };
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static X509Certificate2 LoadOrCreate(string root)
    {
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "lan-identity.dpapi");
        using var guard = new FileStream(path + ".lock", FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        byte[] pfx;
        if (File.Exists(path))
        {
            pfx = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
        }
        else
        {
            using var key = RSA.Create(3072);
            var request = new CertificateRequest("CN=DeoTisBooth LAN Master", key,
                HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
            request.CertificateExtensions.Add(new X509KeyUsageExtension(
                X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
                new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, false));
            var san = new SubjectAlternativeNameBuilder();
            san.AddDnsName("localhost");
            san.AddIpAddress(IPAddress.Loopback);
            request.CertificateExtensions.Add(san.Build());
            using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5),
                DateTimeOffset.UtcNow.AddYears(5));
            pfx = created.Export(X509ContentType.Pkcs12, "");
            var encrypted = ProtectedData.Protect(pfx, null, DataProtectionScope.CurrentUser);
            var tmp = path + ".tmp";
            using (var file = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(encrypted);
                file.Flush(true);
            }
            File.Move(tmp, path, false);
        }
        try
        {
            // Use a user key container rather than EphemeralKeySet for Windows
            // Schannel/Kestrel compatibility.
            var cert = X509CertificateLoader.LoadPkcs12(pfx, "", X509KeyStorageFlags.UserKeySet);
            if (!cert.HasPrivateKey || cert.NotAfter.ToUniversalTime() <= DateTime.UtcNow)
            {
                cert.Dispose();
                throw new InvalidDataException("LAN identity expired or missing private key; operator recovery required");
            }
            return cert;
        }
        finally { CryptographicOperations.ZeroMemory(pfx); }
    }
}

public sealed class PairingCodes
{
    private sealed record Challenge(string Code, DateTimeOffset Expires, int Failed = 0);
    private readonly object gate = new();
    private readonly Dictionary<string, Challenge> challenges = new();
    private readonly Queue<DateTimeOffset> attempts = new();

    private void Prune(DateTimeOffset now)
    {
        foreach (var id in challenges.Where(x => x.Value.Expires <= now).Select(x => x.Key).ToArray())
            challenges.Remove(id);
        while (attempts.TryPeek(out var t) && now - t >= TimeSpan.FromMinutes(5))
            attempts.Dequeue();
    }

    public (string Code, DateTimeOffset Expires) Issue(string room)
    {
        lock (gate)
        {
            var now = DateTimeOffset.UtcNow;
            Prune(now);
            var c = new Challenge(RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6",
                System.Globalization.CultureInfo.InvariantCulture), now.AddMinutes(5));
            challenges[room] = c;
            return (c.Code, c.Expires);
        }
    }

    // Global rate limit + per-challenge failed-attempt cap. Consume before
    // credential rotation; if the response is lost, Admin issues a new code.
    public int Consume(string room, string code)
    {
        lock (gate)
        {
            var now = DateTimeOffset.UtcNow;
            Prune(now);
            if (attempts.Count >= 120) return 429;
            attempts.Enqueue(now);
            if (!challenges.TryGetValue(room, out var c)) return 403;
            if (!Rules.Same(c.Code, code))
            {
                if (c.Failed >= 4) challenges.Remove(room);
                else challenges[room] = c with { Failed = c.Failed + 1 };
                return 403;
            }
            challenges.Remove(room);
            return 200;
        }
    }
}
