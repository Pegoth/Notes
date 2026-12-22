namespace Notes.API.Models.Configs;

/// <summary>
///     Logging in with a passkey instead of the password. Read once at startup.
/// </summary>
public class PasskeysConfig
{
    /// <summary>
    ///     The Android app that may use the passkeys of this server's address, besides the browsers.
    /// </summary>
    public const string AndroidPackage = "link.pegoth.notes";

    // The certificate that signs the released APKs. It isn't secret: every APK contains it
    private const string ReleaseCertificate = "31:D1:BC:23:6F:BC:DA:C3:39:FB:56:A6:20:92:D5:53:F8:7C:10:28:C3:C9:0F:63:F6:AD:5D:B0:0F:56:2F:EC";

    private const int FingerprintBytes = 32;

    /// <summary>
    ///     Off when the environment variable <c>DISABLE_PASSKEYS</c> says so (<see cref="ReadDisabled" />). It isn't read from this section.
    /// </summary>
    public bool Enabled { get; private set; } = true;

    /// <summary>
    ///     The SHA-256 fingerprints of the certificates that sign other builds of the app (<c>AB:CD:…</c>, the colons are optional).
    /// </summary>
    public string[]? AndroidCertificates { get; set; }

    /// <summary>
    ///     Applies the value of <c>DISABLE_PASSKEYS</c>. An unknown value stops the start, because someone who set it wants them off.
    /// </summary>
    public void ReadDisabled(string? value)
        => Enabled = value?.Trim().ToLowerInvariant() switch
        {
            null or "" or "false" or "0" => true,
            "true" or "1"                => false,
            _                            => throw new InvalidOperationException("DISABLE_PASSKEYS must be true or false.")
        };

    public void Validate()
    {
        foreach (var certificate in AndroidCertificates ?? [])
            if (Parse(certificate) is null)
                throw new InvalidOperationException($"Passkeys:AndroidCertificates contains an invalid SHA-256 fingerprint: '{certificate}'. It must be {FingerprintBytes} bytes, such as {ReleaseCertificate}.");
    }

    /// <summary>
    ///     The fingerprints of every accepted certificate.
    /// </summary>
    public byte[][] GetAndroidCertificates()
        => new[] { ReleaseCertificate }.Concat(AndroidCertificates ?? [])
                                       .Select(c => Parse(c) ?? throw new InvalidOperationException("Passkeys:AndroidCertificates is invalid."))
                                       .DistinctBy(Convert.ToHexString)
                                       .ToArray();

    private static byte[]? Parse(string? certificate)
    {
        var hex = (certificate ?? "").Trim().Replace(":", "");
        return hex.Length == FingerprintBytes * 2 && hex.All(char.IsAsciiHexDigit)
                   ? Convert.FromHexString(hex)
                   : null;
    }
}