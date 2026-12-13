using System.Globalization;
using System.Text;

namespace BoundaRizz.Core.Export;

/// <summary>Minimal PDF writer: a paginated A4 landscape table using the built-in Courier/Helvetica fonts.</summary>
public static class PdfWriter
{
    private static readonly int[] Widths = [14, 11, 36, 16, 12, 12, 12, 10, 12, 12];
    private const int RowsPerPage = 36;

    public static byte[] Write(Report report)
    {
        var rows = ReportTable.Rows(report).Select(r => Line(r)).ToList();
        var total = rows[^1];
        rows.RemoveAt(rows.Count - 1);
        var pages = rows.Chunk(RowsPerPage).Select(c => c.ToList()).ToList();
        if (pages.Count == 0) pages.Add([]);

        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "", // page tree, filled in below
            "<< /Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Courier-Bold /Encoding /WinAnsiEncoding >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"
        };
        var kids = new List<int>();
        for (var i = 0; i < pages.Count; i++)
        {
            var c = new StringBuilder();
            void Text(string font, double size, int x, int y, string s) =>
                c.Append(CultureInfo.InvariantCulture, $"BT /{font} {size} Tf {x} {y} Td ({Escape(s)}) Tj ET\n");

            Text("F3", 15, 36, 555, ReportTable.Title(report));
            Text("F1", 8, 36, 540, $"Amounts in PHP. Figures as of {report.AsOf:yyyy-MM-dd}. Net income = collected - maintenance.");
            Text("F2", 7.5, 36, 515, Line(ReportTable.Headers.Cast<object>().ToArray()));
            c.Append("36 510 m 806 510 l S\n");
            var y = 498;
            foreach (var row in pages[i]) { Text("F1", 7.5, 36, y, row); y -= 12; }
            if (i == pages.Count - 1)
            {
                c.Append(CultureInfo.InvariantCulture, $"36 {y + 8} m 806 {y + 8} l S\n");
                Text("F2", 7.5, 36, y - 4, total);
            }
            Text("F1", 7, 740, 24, $"Page {i + 1} of {pages.Count}");

            var pageId = objects.Count + 1;
            kids.Add(pageId);
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 842 595] /Resources << /Font << /F1 3 0 R /F2 4 0 R /F3 5 0 R >> >> /Contents {pageId + 1} 0 R >>");
            objects.Add($"<< /Length {Encoding.Latin1.GetByteCount(c.ToString())} >>\nstream\n{c}\nendstream");
        }
        objects[1] = $"<< /Type /Pages /Count {kids.Count} /Kids [{string.Join(" ", kids.Select(k => $"{k} 0 R"))}] >>";

        using var ms = new MemoryStream();
        void Put(string s) => ms.Write(Encoding.Latin1.GetBytes(s));
        Put("%PDF-1.4\n");
        var offsets = new List<long>();
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(ms.Position);
            Put($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var xref = ms.Position;
        Put($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets) Put($"{o:D10} 00000 n \n");
        Put($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return ms.ToArray();
    }

    private static string Line(object[] cells)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < cells.Length; i++)
        {
            var money = i >= 3;
            var text = cells[i] is decimal m ? m.ToString("N2", CultureInfo.InvariantCulture) : cells[i].ToString() ?? "";
            var w = Widths[i];
            // Never cut digits off money; only long text is shortened.
            if (!money && text.Length > w - 1) text = text[..(w - 2)] + ".";
            sb.Append(money ? " " + text.PadLeft(w - 1) : text.PadRight(w));
        }
        return sb.ToString();
    }

    private static string Escape(string s) => new string(s.Select(ch => ch is >= ' ' and <= 'ÿ' ? ch : '?').ToArray())
        .Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
}
