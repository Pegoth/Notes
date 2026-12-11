using System.Net;
using System.Net.Sockets;
using Android;
using Android.Content;
using Android.Content.PM;

namespace Notes.Droid;

/// <summary>
///     Android 17 blocks the connections of apps targeting API 37 to the local network until the user grants ACCESS_LOCAL_NETWORK, and a blocked
///     connection times out instead of failing. A self-hosted server often is on the local network, for example when the home router resolves its name
///     to its LAN address, so the activities ask before they connect to such an address.
/// </summary>
public static class LocalNetwork
{
    /// <summary>
    ///     Whether the app may reach the local network: always before Android 17.
    /// </summary>
    public static bool IsAllowed(Context context)
        => !OperatingSystem.IsAndroidVersionAtLeast(37) || context.CheckSelfPermission(Manifest.Permission.AccessLocalNetwork) == Permission.Granted;

    /// <summary>
    ///     Whether the app must ask for the local network before it connects to the server at <paramref name="url" />.
    /// </summary>
    public static async Task<bool> MustRequestAsync(Context context, string url)
    {
        if (IsAllowed(context) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;

        // An mDNS name can't even be resolved without the permission
        if (uri.DnsSafeHost.EndsWith(".local", StringComparison.OrdinalIgnoreCase))
            return true;

        try
        {
            return (await Dns.GetHostAddressesAsync(uri.DnsSafeHost)).Any(IsLocal);
        }

        // Offline or an unknown name: the connection fails anyway
        catch (Exception e) when (e is SocketException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    ///     Shows the system's permission dialog; the activity gets the answer in OnRequestPermissionsResult.
    /// </summary>
    public static void Request(Activity activity, int requestCode)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(37))
            activity.RequestPermissions([Manifest.Permission.AccessLocalNetwork], requestCode);
    }

    // Private, link-local and unique local addresses; loopback isn't blocked
    private static bool IsLocal(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
            return address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6UniqueLocal;

        var bytes = address.GetAddressBytes();
        return bytes[0] == 10
            || bytes[0] == 172 && (bytes[1] & 0xF0) == 16
            || bytes[0] == 192 && bytes[1] == 168
            || bytes[0] == 169 && bytes[1] == 254;
    }
}