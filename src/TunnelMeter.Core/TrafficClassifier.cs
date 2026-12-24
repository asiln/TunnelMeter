using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace TunnelMeter.Core;

public enum AdapterKind { Physical, Tunnel, Private }

/// <summary>Decides where a transfer went, from its two addresses and whether a VPN client made it.</summary>
public sealed class TrafficClassifier(IReadOnlyDictionary<IPAddress, AdapterKind> localAddresses)
{
    /// <summary>Overlay and virtual-machine adapters: their traffic is not internet traffic.</summary>
    private static readonly string[] PrivateHints =
        ["tailscale", "zerotier", "hyper-v", "vethernet", "virtualbox", "vmware", "bluetooth"];

    private static readonly string[] TunnelHints =
        ["tun", "tap-", "wireguard", "vpn", "wan miniport", "ovpn", "openvpn", "warp"];

    public static AdapterKind KindOf(string name, string description, NetworkInterfaceType type)
    {
        var text = $"{name} {description}".ToLowerInvariant();
        if (PrivateHints.Any(text.Contains)) return AdapterKind.Private;
        if (type is NetworkInterfaceType.Ppp or NetworkInterfaceType.Tunnel || TunnelHints.Any(text.Contains))
            return AdapterKind.Tunnel;
        return AdapterKind.Physical;
    }

    public static TrafficClassifier FromSystem()
    {
        var map = new Dictionary<IPAddress, AdapterKind>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            var kind = KindOf(nic.Name, nic.Description, nic.NetworkInterfaceType);
            foreach (var ip in nic.GetIPProperties().UnicastAddresses) map[Normalize(ip.Address)] = kind;
        }
        return new TrafficClassifier(map);
    }

    /// <returns>The scope and the remote address, or null when the transfer must not be counted.</returns>
    public (TrafficScope Scope, IPAddress Remote)? Classify(IPAddress first, IPAddress second, bool isCarrier)
    {
        first = Normalize(first);
        second = Normalize(second);
        if (IPAddress.IsLoopback(first) || IPAddress.IsLoopback(second)) return null;

        // Send and receive events do not agree on address order, so find our side instead of assuming it.
        var firstIsLocal = localAddresses.TryGetValue(first, out var kind);
        var secondIsLocal = localAddresses.TryGetValue(second, out var otherKind);
        if (firstIsLocal && secondIsLocal) return null;
        var remote = firstIsLocal ? second : first;
        if (secondIsLocal) kind = otherKind;
        // Neither side known (an adapter just appeared, or a wildcard UDP socket): treat as physical.

        if (IsMulticast(remote)) return (TrafficScope.Local, remote);

        switch (kind)
        {
            case AdapterKind.Tunnel:
                // sing-box loops connections through its own tunnel address; those bytes are already counted for the app.
                return isCarrier ? null : (TrafficScope.Vpn, remote);
            case AdapterKind.Private:
                return (TrafficScope.Local, remote);
            default:
                if (IsPrivate(remote)) return (TrafficScope.Local, remote);
                return (isCarrier ? TrafficScope.Carrier : TrafficScope.Direct, remote);
        }
    }

    private static IPAddress Normalize(IPAddress a)
    {
        if (a.IsIPv4MappedToIPv6) return a.MapToIPv4();
        return a.AddressFamily == AddressFamily.InterNetworkV6 && a.ScopeId != 0 ? new IPAddress(a.GetAddressBytes()) : a;
    }

    private static bool IsMulticast(IPAddress a)
    {
        if (a.AddressFamily == AddressFamily.InterNetworkV6) return a.IsIPv6Multicast;
        Span<byte> b = stackalloc byte[4];
        a.TryWriteBytes(b, out _);
        return b[0] >= 224; // multicast and broadcast
    }

    private static bool IsPrivate(IPAddress a)
    {
        if (a.AddressFamily == AddressFamily.InterNetworkV6) return a.IsIPv6LinkLocal || a.IsIPv6UniqueLocal;
        Span<byte> b = stackalloc byte[4];
        a.TryWriteBytes(b, out _);
        return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and < 32) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
    }
}
