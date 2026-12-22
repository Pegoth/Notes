using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Constants;
using OpenIddict.Server;

namespace Notes.API.Services;

/// <summary>
///     The keys that encrypt and sign the OAuth tokens. They are created once and kept in the database, so the tokens outlive a restart or a new container.
///     OpenIddict asks for its options at the first request, which is after <see cref="LoadAsync" />.
/// </summary>
public sealed class ConnectorKeys : IConfigureOptions<OpenIddictServerOptions>
{
    private const int EncryptionKeySize = 32;

    private SymmetricSecurityKey? _encryptionKey;
    private ECDsaSecurityKey?     _signingKey;

    public void Configure(OpenIddictServerOptions options)
    {
        if (_encryptionKey is null || _signingKey is null)
            throw new InvalidOperationException("The OAuth keys aren't loaded yet.");

        options.EncryptionCredentials.Add(new(_encryptionKey, SecurityAlgorithms.Aes256KW, SecurityAlgorithms.Aes256CbcHmacSha512));
        options.SigningCredentials.Add(new(_signingKey, SecurityAlgorithms.EcdsaSha256));
    }

    /// <summary>
    ///     Reads the keys, creating the missing ones.
    /// </summary>
    public async Task LoadAsync(NotesDbContext db, CancellationToken cancellationToken = default)
    {
        var encryptionKey = await db.GetOrCreateKey(StateKeys.OAuthEncryptionKey, () => RandomNumberGenerator.GetBytes(EncryptionKeySize), cancellationToken);
        var signingKey = await db.GetOrCreateKey(StateKeys.OAuthSigningKey,
                                                 () =>
                                                 {
                                                     using var created = ECDsa.Create(ECCurve.NamedCurves.nistP256);
                                                     return created.ExportPkcs8PrivateKey();
                                                 },
                                                 cancellationToken);

        await db.SaveChangesAsync(cancellationToken);

        var ecdsa = ECDsa.Create();
        ecdsa.ImportPkcs8PrivateKey(signingKey, out _);

        _encryptionKey = new(encryptionKey);
        _signingKey    = new(ecdsa);
    }
}