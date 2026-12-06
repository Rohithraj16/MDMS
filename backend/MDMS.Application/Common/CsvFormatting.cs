using System.Globalization;
using System.Text;

namespace MDMS.Application.Common;

public static class CsvFormatting
{
    private static readonly char[] FormulaTriggerChars = ['=', '+', '-', '@', '\t', '\r'];

    /// <summary>
    /// Neutralizes spreadsheet formula injection for text cells and formats as RFC 4180 CSV.
    /// </summary>
    public static string EscapeText(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var normalized = value;
        var trimmedStart = normalized.TrimStart();
        if (FormulaTriggerChars.Contains(normalized[0]) ||
            (trimmedStart.Length > 0 && FormulaTriggerChars.Contains(trimmedStart[0])))
        {
            normalized = "'" + normalized;
        }

        return QuoteIfNeeded(normalized);
    }

    public static string FormatDecimal(decimal value) =>
        value.ToString("0.###", CultureInfo.InvariantCulture);

    public static string FormatInt(int value) =>
        value.ToString(CultureInfo.InvariantCulture);

    public static string FormatTimestamp(DateTimeOffset value) =>
        QuoteIfNeeded(value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));

    public static byte[] BuildCsvBytes(
        IReadOnlyList<string> headers,
        IEnumerable<IReadOnlyList<string>> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", headers.Select(EscapeText)));
        foreach (var row in rows)
        {
            sb.AppendLine(string.Join(",", row));
        }

        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    private static string QuoteIfNeeded(string value)
    {
        if (value.IndexOfAny([',', '"', '\r', '\n']) >= 0)
        {
            return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        }

        return value;
    }
}
