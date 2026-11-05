using System.Globalization;

namespace GpoBenchmark.Core.Reports;

/// <summary>Display timestamps in the host's local time with an explicit UTC offset (not raw Z).</summary>
public static class ReportTime
{
    /// <summary>
    /// Formats for reports. If <paramref name="dt"/> already carries a non-UTC offset, keeps it;
    /// otherwise converts UTC/unspecified to <see cref="TimeZoneInfo.Local"/> (scan/render host).
    /// Example: 2026-11-04 18:23:16 UTC-06:00
    /// </summary>
    public static string Format(DateTimeOffset dt)
    {
        var local = dt.Offset == TimeSpan.Zero
            ? TimeZoneInfo.ConvertTime(dt, TimeZoneInfo.Local)
            : dt;
        var off = local.Offset;
        var sign = off < TimeSpan.Zero ? "-" : "+";
        var abs = off.Duration();
        return string.Create(CultureInfo.InvariantCulture,
            $"{local:yyyy-MM-dd HH:mm:ss} UTC{sign}{abs.Hours:00}:{abs.Minutes:00}");
    }
}
