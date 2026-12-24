using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;

namespace TunnelMeter.Core.Tests;

public class TrafficTests
{
    private static readonly IPAddress Wifi = IPAddress.Parse("192.168.0.10"), Tun = IPAddress.Parse("172.18.0.1"),
        Overlay = IPAddress.Parse("100.64.0.5"), Web = IPAddress.Parse("93.184.216.34");

    private static readonly TrafficClassifier Classifier = new(new Dictionary<IPAddress, AdapterKind>
    {
        [Wifi] = AdapterKind.Physical, [Tun] = AdapterKind.Tunnel, [Overlay] = AdapterKind.Private,
    });

    private static TrafficScope? Scope(IPAddress a, IPAddress b, bool carrier = false)
    {
        var forward = Classifier.Classify(a, b, carrier)?.Scope;
        Assert.Equal(forward, Classifier.Classify(b, a, carrier)?.Scope); // order must not matter
        return forward;
    }

    [Fact] public void App_in_tunnel_uses_the_vpn() => Assert.Equal(TrafficScope.Vpn, Scope(Tun, Web));
    [Fact] public void App_on_wifi_is_direct() => Assert.Equal(TrafficScope.Direct, Scope(Wifi, Web));
    [Fact] public void Vpn_client_on_wifi_is_the_plan_total() => Assert.Equal(TrafficScope.Carrier, Scope(Wifi, Web, carrier: true));
    [Fact] public void Vpn_client_looping_in_the_tunnel_is_dropped() => Assert.Null(Scope(Tun, Web, carrier: true));
    [Fact] public void Loopback_is_dropped() => Assert.Null(Scope(IPAddress.Loopback, IPAddress.Loopback));
    [Fact] public void Own_addresses_are_dropped() => Assert.Null(Scope(Wifi, Tun));
    [Fact] public void Router_is_local() => Assert.Equal(TrafficScope.Local, Scope(Wifi, IPAddress.Parse("192.168.0.1")));
    [Fact] public void Multicast_is_local() => Assert.Equal(TrafficScope.Local, Scope(Wifi, IPAddress.Parse("239.255.255.250")));
    [Fact] public void Overlay_network_is_local() => Assert.Equal(TrafficScope.Local, Scope(Overlay, IPAddress.Parse("100.64.0.9")));
    [Fact] public void Mapped_addresses_match() => Assert.Equal(TrafficScope.Vpn, Scope(Tun.MapToIPv6(), Web.MapToIPv6()));

    [Theory]
    [InlineData("happ-tun", "sing-tun Tunnel", 53, AdapterKind.Tunnel)]
    [InlineData("Tailscale", "Tailscale Tunnel", 53, AdapterKind.Private)]
    [InlineData("Wi-Fi", "Intel(R) Wi-Fi 6 AX200 160MHz", 71, AdapterKind.Physical)]
    [InlineData("vEthernet (WSL)", "Hyper-V Virtual Ethernet Adapter", 6, AdapterKind.Private)]
    [InlineData("Local Area Connection", "TAP-Windows Adapter V9", 6, AdapterKind.Tunnel)]
    public void Adapters_are_recognised(string name, string description, int type, AdapterKind expected) =>
        Assert.Equal(expected, TrafficClassifier.KindOf(name, description, (NetworkInterfaceType)type));

    [Theory]
    [InlineData(@"\device\harddiskvolume3\program files\happ\tun\sing-box.exe", true)]
    [InlineData("xray.exe", true)]
    [InlineData("brave.exe", false)]
    [InlineData(null, false)]
    public void Carriers_are_recognised(string? app, bool expected) => Assert.Equal(expected, VpnCarriers.IsCarrier(app));

    [Theory]
    [InlineData(10, true), InlineData(11, false), InlineData(42, true), InlineData(43, false)]
    public void Ipv4_events_decode(int id, bool send)
    {
        var data = new byte[36];
        BinaryPrimitives.WriteUInt32LittleEndian(data, 4242);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), 1500);
        Web.TryWriteBytes(data.AsSpan(8), out _);
        Tun.TryWriteBytes(data.AsSpan(12), out _);
        Assert.True(KernelNetworkEvent.TryParse(id, data, out var e));
        Assert.Equal(new KernelNetworkEvent(4242, 1500, send, Web, Tun), e);
    }

    [Theory]
    [InlineData(26, true), InlineData(27, false), InlineData(58, true), InlineData(59, false)]
    public void Ipv6_events_decode(int id, bool send)
    {
        IPAddress remote = IPAddress.Parse("2606:4700::1111"), local = IPAddress.Parse("fd00::2");
        var data = new byte[60];
        BinaryPrimitives.WriteUInt32LittleEndian(data, 7);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), 99);
        remote.TryWriteBytes(data.AsSpan(8), out _);
        local.TryWriteBytes(data.AsSpan(24), out _);
        Assert.True(KernelNetworkEvent.TryParse(id, data, out var e));
        Assert.Equal(new KernelNetworkEvent(7, 99, send, remote, local), e);
    }

    [Theory]
    [InlineData(10, 15), InlineData(26, 39)] // truncated
    [InlineData(14, 60), InlineData(18, 60), InlineData(12, 60)] // retransmit, protocol copy, connect
    public void Other_events_are_ignored(int id, int length) => Assert.False(KernelNetworkEvent.TryParse(id, new byte[length], out _));

    [Fact]
    public void Site_names_come_from_dns_results()
    {
        var names = new SiteNames();
        names.Learn("video.cdn.example.com", "type:  5 edge.example.net;::ffff:93.184.216.34;2606:4700::1111;");
        Assert.Equal("example.com", names.For(Web));
        Assert.Equal("example.com", names.For(IPAddress.Parse("2606:4700::1111")));
        Assert.Equal("1.1.1.1", names.For(IPAddress.Parse("1.1.1.1")));
    }

    [Theory]
    [InlineData("a.b.example.co.uk", "example.co.uk"), InlineData("www.net.com", "net.com"), InlineData("x.org.io", "x.org.io")]
    [InlineData("api.example.com.", "example.com"), InlineData("localhost", "localhost"), InlineData("a.com.example.dev", "example.dev")]
    public void Hosts_shorten(string host, string expected) => Assert.Equal(expected, SiteNames.Shorten(host));

    [Fact]
    public void Aggregator_sums_and_resets()
    {
        var agg = new UsageAggregator(TimeProvider.System);
        agg.Add("a", null, TrafficScope.Vpn, "s", 10, 1);
        agg.Add("a", null, TrafficScope.Vpn, "s", 5, 2);
        agg.Add("a", null, TrafficScope.Direct, "s", 7, 0);
        var frame = PipeProtocol.Read(PipeProtocol.Write(agg.Drain()))!; // also checks the pipe format
        Assert.Contains(new SensorEntry("a", null, TrafficScope.Vpn, "s", 15, 3), frame.Entries);
        Assert.Equal(2, frame.Entries.Count);
        Assert.Empty(agg.Drain().Entries);
        Assert.Null(PipeProtocol.Read("{broken"));
    }
}
