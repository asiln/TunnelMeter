using System.Collections.Concurrent;
using System.Net;

namespace TunnelMeter.Core;

/// <summary>Remembers which site name each address was looked up for.</summary>
public sealed class SiteNames
{
    private const int MaxEntries = 20_000;
    private readonly ConcurrentDictionary<IPAddress, string> _names = new();

    /// <param name="results">Format used by the DNS client event: <c>type: 5 cname;::ffff:1.2.3.4;</c></param>
    public void Learn(string query, string results)
    {
        if (string.IsNullOrWhiteSpace(query) || string.IsNullOrEmpty(results)) return;
        if (_names.Count > MaxEntries) _names.Clear();
        var site = Shorten(query);
        foreach (var part in results.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (part.StartsWith("type:", StringComparison.Ordinal) || !IPAddress.TryParse(part, out var ip)) continue;
            _names[ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip] = site;
        }
    }

    public string For(IPAddress address) => _names.TryGetValue(address, out var name) ? name : address.ToString();

    /// <summary>Keeps the owner's domain: <c>r4.cdn.example.co.uk</c> becomes <c>example.co.uk</c>.</summary>
    public static string Shorten(string host)
    {
        host = host.Trim().TrimEnd('.').ToLowerInvariant();
        if (IPAddress.TryParse(host, out _)) return host;
        var parts = host.Split('.');
        if (parts.Length <= 2) return host;
        var twoPartSuffix = parts[^1].Length == 2 && parts[^2] is "co" or "com" or "net" or "org" or "gov" or "ac" or "edu";
        return string.Join('.', parts[^(twoPartSuffix ? 3 : 2)..]);
    }
}
