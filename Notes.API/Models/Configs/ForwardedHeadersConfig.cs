using System.Net;

namespace Notes.API.Models.Configs;

/// <summary>
///     The reverse proxies whose X-Forwarded-For and X-Forwarded-Proto headers are trusted.
/// </summary>
public class ForwardedHeadersConfig
{
    public string[]? KnownProxies { get; set; }

    public string[]? KnownIPNetworks { get; set; }

    public void Validate()
    {
        foreach (var proxy in KnownProxies ?? [])
            if (!IPAddress.TryParse(proxy, out _))
                throw new InvalidOperationException($"ForwardedHeaders:KnownProxies contains an invalid IP address: '{proxy}'.");

        foreach (var network in KnownIPNetworks ?? [])
            if (!IPNetwork.TryParse(network, out _))
                throw new InvalidOperationException($"ForwardedHeaders:KnownIPNetworks contains an invalid network: '{network}'.");
    }
}