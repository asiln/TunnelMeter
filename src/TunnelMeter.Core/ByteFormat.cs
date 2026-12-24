namespace TunnelMeter.Core;

public static class ByteFormat
{
    public const long GB = 1L << 30;
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB"];

    public static string Size(double bytes)
    {
        var unit = 0;
        while (bytes >= 1000 && unit < Units.Length - 1) { bytes /= 1024; unit++; }
        var format = unit == 0 || bytes >= 100 ? "0" : bytes >= 10 ? "0.0" : "0.00";
        return $"{bytes.ToString(format)} {Units[unit]}";
    }

    public static string Rate(double bytesPerSecond) => Size(bytesPerSecond) + "/s";
}
