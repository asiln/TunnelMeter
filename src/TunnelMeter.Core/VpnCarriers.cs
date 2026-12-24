namespace TunnelMeter.Core;

/// <summary>Recognises VPN client processes: they re-send other apps' traffic, so they are not usage of their own.</summary>
public static class VpnCarriers
{
    private static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        "sing-box", "xray", "v2ray", "happ", "happd", "v2rayn", "nekoray", "nekobox", "nekobox_core", "hiddify", "hiddifycli",
        "clash", "clash-verge", "mihomo", "verge-mihomo", "tun2socks", "hysteria", "amneziavpn", "amneziawg",
        "openvpn", "openvpn-gui", "wireguard", "wireguard-go", "vpnsvc", "outline", "outlineservice", "warp-svc",
        "nordvpn", "nordvpn-service", "nordlynx", "expressvpn", "expressvpnd", "protonvpn", "protonvpnservice",
        "protonvpn.wireguardservice", "surfshark", "surfshark.service", "mullvad-daemon", "psiphon3", "psiphon-tunnel-core",
        "windscribe", "windscribeservice", "tunnelbear.maintenance", "vpnagent",
    };

    /// <param name="app">Executable name or path, with or without extension.</param>
    public static bool IsCarrier(string? app)
    {
        if (string.IsNullOrEmpty(app)) return false;
        var name = app[(app.LastIndexOfAny(['\\', '/']) + 1)..];
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        return Names.Contains(name);
    }
}
