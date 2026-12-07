using System.Globalization;
using System.Text;

namespace MDMS.Application.Common;

/// <summary>
/// Generates standards-compliant PDF 1.4 documents using standard Type1 Helvetica fonts
/// with automatic pagination and no external dependencies.
/// </summary>
public sealed class SimplePdfDocument
{
    private const double PageWidth = 595;
    private const double PageHeight = 842;
    private const double MarginLeft = 42;
    private const double MarginRight = 42;
    private const double TopY = 795;
    private const double BottomY = 48;

    private readonly List<StringBuilder> _pages = [];
    private StringBuilder _currentPage = new();
    private double _y = TopY;

    public SimplePdfDocument(
        string title,
        string subtitle,
        string periodLabel,
        DateTimeOffset generatedAtUtc)
    {
        StartNewPage();
        AddTextLine(title, 16, bold: true, lineHeight: 22);
        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            AddTextLine(subtitle, 10, bold: false, lineHeight: 15);
        }

        AddTextLine($"Period: {periodLabel}", 9, bold: false, lineHeight: 14);
        AddTextLine(
            $"Generated: {generatedAtUtc.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture)}",
            9,
            bold: false,
            lineHeight: 16);
        AddHorizontalRule();
    }

    public void AddSectionHeading(string heading)
    {
        EnsureSpace(28);
        _y -= 6;
        AddTextLine(heading, 12, bold: true, lineHeight: 18);
    }

    public void AddKeyValue(string label, string value)
    {
        AddTextLine($"{label}: {value}", 10, bold: false, lineHeight: 15);
    }

    public void AddTable(IReadOnlyList<string> headers, IReadOnlyList<int> columnWidths, IEnumerable<IReadOnlyList<string>> rows)
    {
        EnsureSpace(32);
        AddRowLine(headers, columnWidths, bold: true);
        AddHorizontalRule();

        var hasRows = false;
        foreach (var row in rows)
        {
            hasRows = true;
            EnsureSpace(16);
            AddRowLine(row, columnWidths, bold: false);
        }

        if (!hasRows)
        {
            AddTextLine("No records found for the selected criteria.", 9, bold: false, lineHeight: 15);
        }
    }

    public byte[] ToBytes()
    {
        // Object layout:
        // 1: Catalog, 2: Pages, 3: Font F1 (Helvetica), 4: Font F2 (Helvetica-Bold),
        // then pairs of (Page, ContentStream) starting at object 5.
        var pageCount = _pages.Count;
        var objectCount = 4 + pageCount * 2;
        var objects = new string[objectCount + 1];

        var pageObjectIds = new List<int>(pageCount);
        for (var i = 0; i < pageCount; i++)
        {
            var pageObjId = 5 + i * 2;
            var contentObjId = pageObjId + 1;
            pageObjectIds.Add(pageObjId);

            var streamContent = _pages[i].ToString();
            var streamByteCount = Encoding.ASCII.GetByteCount(streamContent);
            objects[pageObjId] =
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {PageWidth} {PageHeight}] " +
                $"/Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {contentObjId} 0 R >>";
            objects[contentObjId] =
                $"<< /Length {streamByteCount} >>\nstream\n{streamContent}endstream";
        }

        objects[1] = "<< /Type /Catalog /Pages 2 0 R >>";
        objects[2] = $"<< /Type /Pages /Kids [{string.Join(" ", pageObjectIds.Select(id => $"{id} 0 R"))}] /Count {pageCount} >>";
        objects[3] = "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>";
        objects[4] = "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold >>";

        using var ms = new MemoryStream();
        WriteAscii(ms, "%PDF-1.4\n");

        var offsets = new long[objectCount + 1];
        for (var id = 1; id <= objectCount; id++)
        {
            offsets[id] = ms.Position;
            WriteAscii(ms, $"{id} 0 obj\n{objects[id]}\nendobj\n");
        }

        var xrefPosition = ms.Position;
        WriteAscii(ms, $"xref\n0 {objectCount + 1}\n");
        WriteAscii(ms, "0000000000 65535 f \n");
        for (var id = 1; id <= objectCount; id++)
        {
            WriteAscii(ms, $"{offsets[id]:D10} 00000 n \n");
        }

        WriteAscii(ms, $"trailer\n<< /Size {objectCount + 1} /Root 1 0 R >>\nstartxref\n{xrefPosition}\n%%EOF\n");
        return ms.ToArray();
    }

    private void StartNewPage()
    {
        _currentPage = new StringBuilder();
        _pages.Add(_currentPage);
        _y = TopY;
    }

    private void EnsureSpace(double neededHeight)
    {
        if (_y - neededHeight < BottomY)
        {
            StartNewPage();
        }
    }

    private void AddTextLine(string text, int fontSize, bool bold, double lineHeight)
    {
        EnsureSpace(lineHeight);
        var font = bold ? "F2" : "F1";
        var escaped = EscapePdfString(SanitizeAscii(text));
        _currentPage.AppendFormat(
            CultureInfo.InvariantCulture,
            "BT /{0} {1} Tf {2:0.##} {3:0.##} Td ({4}) Tj ET\n",
            font,
            fontSize,
            MarginLeft,
            _y,
            escaped);
        _y -= lineHeight;
    }

    private void AddRowLine(IReadOnlyList<string> cells, IReadOnlyList<int> widths, bool bold)
    {
        var font = bold ? "F2" : "F1";
        var x = MarginLeft;
        for (var i = 0; i < cells.Count && i < widths.Count; i++)
        {
            var maxChars = Math.Max(4, widths[i] / 5);
            var cell = SanitizeAscii(cells[i]);
            if (cell.Length > maxChars)
            {
                cell = cell[..(maxChars - 1)] + ".";
            }

            _currentPage.AppendFormat(
                CultureInfo.InvariantCulture,
                "BT /{0} 9 Tf {1:0.##} {2:0.##} Td ({3}) Tj ET\n",
                font,
                x,
                _y,
                EscapePdfString(cell));
            x += widths[i];
        }

        _y -= 14;
    }

    private void AddHorizontalRule()
    {
        EnsureSpace(10);
        _currentPage.AppendFormat(
            CultureInfo.InvariantCulture,
            "0.5 w {0:0.##} {1:0.##} m {2:0.##} {1:0.##} l S\n",
            MarginLeft,
            _y + 4,
            PageWidth - MarginRight);
        _y -= 8;
    }

    private static string SanitizeAscii(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(input.Length);
        foreach (var ch in input)
        {
            if (ch == '₹')
            {
                sb.Append("INR ");
            }
            else if (ch >= 32 && ch <= 126)
            {
                sb.Append(ch);
            }
            else if (ch == '\t' || ch == '\r' || ch == '\n')
            {
                sb.Append(' ');
            }
            else
            {
                sb.Append('?');
            }
        }

        return sb.ToString();
    }

    private static string EscapePdfString(string input) =>
        input
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("(", "\\(", StringComparison.Ordinal)
            .Replace(")", "\\)", StringComparison.Ordinal);

    private static void WriteAscii(Stream stream, string text)
    {
        var bytes = Encoding.ASCII.GetBytes(text);
        stream.Write(bytes, 0, bytes.Length);
    }
}
