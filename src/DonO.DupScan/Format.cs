// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;

namespace DonO.DupScan;

public static class Format
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB"];

    public static string Bytes(long bytes)
    {
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return string.Create(CultureInfo.InvariantCulture, $"{value:0.##} {Units[unit]}");
    }

    /// <summary>Parses "500KB", "1MB", "2G" or a plain number of bytes.</summary>
    public static bool TryParseBytes(string text, out long bytes)
    {
        bytes = 0;
        var trimmed = text.Trim().ToUpperInvariant().TrimEnd('B');
        var multiplier = trimmed.Length > 0 ? "KMGT".IndexOf(trimmed[^1]) : -1;
        var number = multiplier >= 0 ? trimmed[..^1] : trimmed;
        if (!double.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
        {
            return false;
        }

        bytes = (long)(value * Math.Pow(1024, multiplier + 1));
        return true;
    }
}
