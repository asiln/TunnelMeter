using System.Text.Json;

namespace TunnelMeter.Core;

/// <summary>Sensor to app: one JSON frame per line, one direction only.</summary>
public static class PipeProtocol
{
    public const string PipeName = "TunnelMeter.Sensor";
    public static string Write(SensorFrame frame) => JsonSerializer.Serialize(frame);

    public static SensorFrame? Read(string line)
    {
        try { return JsonSerializer.Deserialize<SensorFrame>(line) is { Entries: not null } f ? f : null; }
        catch (JsonException) { return null; }
    }
}
