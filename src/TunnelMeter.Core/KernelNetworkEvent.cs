using System.Buffers.Binary;
using System.Net;

namespace TunnelMeter.Core;

/// <summary>A send or receive event from the Microsoft-Windows-Kernel-Network ETW provider.</summary>
public readonly record struct KernelNetworkEvent(int Pid, long Size, bool IsSend, IPAddress First, IPAddress Second)
{
    public static readonly Guid Provider = new("7dd42a49-5329-4832-8dfd-43d979153a88");
    /// <summary>KERNEL_NETWORK_KEYWORD_IPV4 | KERNEL_NETWORK_KEYWORD_IPV6.</summary>
    public const ulong Keywords = 0x10 | 0x20;

    /// <summary>
    /// Layout: PID u32, size u32, daddr, saddr (4 or 16 bytes each), then ports we do not need.
    /// Retransmits and "copied on behalf of user" events are skipped: they repeat bytes already seen.
    /// </summary>
    public static bool TryParse(int eventId, ReadOnlySpan<byte> data, out KernelNetworkEvent result)
    {
        result = default;
        bool isSend, isV6;
        switch (eventId)
        {
            case 10 or 42: (isSend, isV6) = (true, false); break;   // TCP, UDP over IPv4
            case 11 or 43: (isSend, isV6) = (false, false); break;
            case 26 or 58: (isSend, isV6) = (true, true); break;    // TCP, UDP over IPv6
            case 27 or 59: (isSend, isV6) = (false, true); break;
            default: return false;
        }
        var length = isV6 ? 16 : 4;
        if (data.Length < 8 + 2 * length) return false;
        result = new KernelNetworkEvent(
            (int)BinaryPrimitives.ReadUInt32LittleEndian(data),
            BinaryPrimitives.ReadUInt32LittleEndian(data[4..]),
            isSend,
            new IPAddress(data.Slice(8, length)),
            new IPAddress(data.Slice(8 + length, length)));
        return true;
    }
}
