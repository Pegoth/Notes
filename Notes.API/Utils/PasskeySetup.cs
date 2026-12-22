using System.Buffers.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Net.Http.Headers;
using Notes.API.Models.Configs;
using Notes.API.Services;
using Notes.Persistence.Models;

namespace Notes.API.Utils;

/// <summary>
///     Sets up what passkeys need: the rules of .NET's passkey handler, and the file that lets the Android app use them.
/// </summary>
public static class PasskeySetup
{
    /// <summary>
    ///     Where Google reads which apps may use the passkeys of this address (Digital Asset Links).
    /// </summary>
    public const string AssetLinksPath = "/.well-known/assetlinks.json";

    private const string AppOriginPrefix = "android:apk-key-hash:";

    /// <summary>
    ///     Registers the passkey handler. Also while passkeys are turned off, because the controllers need <see cref="PasskeyService" />: the endpoints answer 404 then.
    /// </summary>
    public static void AddPasskeys(this IServiceCollection services, PasskeysConfig config)
    {
        // An app names its certificate as the origin instead of a site
        var appOrigins = config.GetAndroidCertificates()
                               .Select(c => AppOriginPrefix + Base64Url.EncodeToString(c))
                               .ToHashSet(StringComparer.Ordinal);

        services.AddSingleton(config);
        services.AddIdentityCore<UserDbo>().AddUserStore<PasskeyStore>();
        services.AddScoped<IPasskeyHandler<UserDbo>, PasskeyHandler<UserDbo>>()
                .AddScoped<PasskeyService>()
                .Configure<IdentityPasskeyOptions>(options =>
                 {
                     // The screen lock: having the device isn't enough
                     options.UserVerificationRequirement = "required";

                     // A passkey that knows its user, so no user name has to be typed
                     options.ResidentKeyRequirement = "required";

                     options.ValidateOrigin = context => ValueTask.FromResult(!context.CrossOrigin
                                                                           && (appOrigins.Contains(context.Origin) || IsOwnSite(context.Origin, context.HttpContext.Request.Host.Host)));
                 });
    }

    /// <summary>
    ///     Whether the answer comes from a page on this server's host name, on any port. Plain http only on this computer, where browsers allow it.
    /// </summary>
    private static bool IsOwnSite(string origin, string host)
        => Uri.TryCreate(origin, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)
        && string.Equals(uri.Host, host, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     Serves the file that names the Android app and the certificates that sign it.
    /// </summary>
    public static void MapAssetLinks(this IEndpointRouteBuilder endpoints, PasskeysConfig config)
    {
        var file = JsonSerializer.SerializeToUtf8Bytes(new[]
        {
            new
            {
                // Both are needed: Google checks the first one for apps, and the second one for passkeys
                relation = new[] { "delegate_permission/common.handle_all_urls", "delegate_permission/common.get_login_creds" },
                target = new
                {
                    @namespace               = "android_app",
                    package_name             = PasskeysConfig.AndroidPackage,
                    sha256_cert_fingerprints = config.GetAndroidCertificates().Select(c => string.Join(':', c.Select(b => b.ToString("X2"))))
                }
            }
        });

        endpoints.MapGet(AssetLinksPath,
                         (HttpContext context) =>
                         {
                             context.Response.Headers[HeaderNames.CacheControl] = "no-cache";
                             return Results.Bytes(file, "application/json");
                         })
                 .ExcludeFromDescription();
    }
}