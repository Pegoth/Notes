using System.Buffers.Binary;
using System.Buffers.Text;
using System.Formats.Cbor;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Notes.API.Models.Responses.Auth;

namespace Notes.API.Tests.Infrastructure;

/// <summary>
///     A passkey, with what a phone or password manager does with it. By default it answers like a browser on https://localhost; the properties make wrong answers.
/// </summary>
public sealed class TestPasskey
{
    public const string OwnOrigin = "https://localhost";

    public byte[] CredentialId { get; init; } = RandomNumberGenerator.GetBytes(16);

    /// <summary>
    ///     The id of the user, taken from the options that it was made with.
    /// </summary>
    public string UserHandle { get; set; } = "";

    /// <summary>
    ///     0 for a synced passkey, which doesn't count. Otherwise raise it before every answer.
    /// </summary>
    public uint SignCount { get; set; }

    public string Origin { get; set; } = OwnOrigin;

    /// <summary>
    ///     The host name of the site that it belongs to.
    /// </summary>
    public string Site { get; set; } = "localhost";

    public bool IsCrossOrigin { get; set; }

    /// <summary>
    ///     False for an answer without the screen lock.
    /// </summary>
    public bool IsUserVerified { get; set; } = true;

    /// <summary>
    ///     True for an answer signed with another key.
    /// </summary>
    public bool IsForged { get; set; }

    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    /// <summary>
    ///     Makes the passkey for the options of the server.
    /// </summary>
    /// <returns>The browser's <c>PublicKeyCredential</c> as JSON.</returns>
    public string Create(PasskeyOptionsResponse response)
    {
        using var options = JsonDocument.Parse(response.Options);
        UserHandle = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(options.RootElement.GetProperty("user").GetProperty("id").GetString()));

        var length = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(length, (ushort) CredentialId.Length);
        byte[] authenticatorData = [.. GetAuthenticatorData(Flags.HasCredential), .. new byte[16], .. length, .. CredentialId, .. GetPublicKey()];

        var writer = new CborWriter();
        writer.WriteStartMap(3);
        writer.WriteTextString("fmt");
        writer.WriteTextString("none");
        writer.WriteTextString("attStmt");
        writer.WriteStartMap(0);
        writer.WriteEndMap();
        writer.WriteTextString("authData");
        writer.WriteByteString(authenticatorData);
        writer.WriteEndMap();

        return ToJson(new
        {
            clientDataJSON    = Base64Url.EncodeToString(GetClientData("webauthn.create", options)),
            attestationObject = Base64Url.EncodeToString(writer.Encode()),
            transports        = new[] { "internal", "made-up" }
        });
    }

    /// <summary>
    ///     Answers the options of the server.
    /// </summary>
    /// <returns>The browser's <c>PublicKeyCredential</c> as JSON.</returns>
    public string Answer(PasskeyOptionsResponse response)
    {
        using var options           = JsonDocument.Parse(response.Options);
        using var otherKey          = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var       clientData        = GetClientData("webauthn.get", options);
        var       authenticatorData = GetAuthenticatorData(default);
        var signature = (IsForged
                             ? otherKey
                             : _key).SignData([.. authenticatorData, .. SHA256.HashData(clientData)], HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);

        return ToJson(new
        {
            clientDataJSON    = Base64Url.EncodeToString(clientData),
            authenticatorData = Base64Url.EncodeToString(authenticatorData),
            signature         = Base64Url.EncodeToString(signature),
            userHandle        = Base64Url.EncodeToString(Encoding.UTF8.GetBytes(UserHandle))
        });
    }

    private string ToJson(object response)
        => JsonSerializer.Serialize(new
        {
            id                      = Base64Url.EncodeToString(CredentialId),
            rawId                   = Base64Url.EncodeToString(CredentialId),
            type                    = "public-key",
            authenticatorAttachment = "platform",
            clientExtensionResults  = new {},
            response
        });

    private byte[] GetClientData(string type, JsonDocument options)
        => JsonSerializer.SerializeToUtf8Bytes(new
        {
            type,
            challenge   = options.RootElement.GetProperty("challenge").GetString(),
            origin      = Origin,
            crossOrigin = IsCrossOrigin
        });

    private byte[] GetAuthenticatorData(Flags flags)
    {
        flags |= Flags.UserPresent | Flags.BackupEligible | Flags.BackedUp;
        if (IsUserVerified)
            flags |= Flags.UserVerified;

        var count = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(count, SignCount);
        return [.. SHA256.HashData(Encoding.UTF8.GetBytes(Site)), (byte) flags, .. count];
    }

    /// <summary>
    ///     The public key in the COSE format, for ES256.
    /// </summary>
    private byte[] GetPublicKey()
    {
        var key    = _key.ExportParameters(false);
        var writer = new CborWriter(CborConformanceMode.Ctap2Canonical);
        writer.WriteStartMap(5);
        writer.WriteInt32(1);
        writer.WriteInt32(2);
        writer.WriteInt32(3);
        writer.WriteInt32(-7);
        writer.WriteInt32(-1);
        writer.WriteInt32(1);
        writer.WriteInt32(-2);
        writer.WriteByteString(key.Q.X!);
        writer.WriteInt32(-3);
        writer.WriteByteString(key.Q.Y!);
        writer.WriteEndMap();
        return writer.Encode();
    }

    [Flags]
    private enum Flags : byte
    {
        UserPresent    = 0x01,
        UserVerified   = 0x04,
        BackupEligible = 0x08,
        BackedUp       = 0x10,
        HasCredential  = 0x40
    }
}