using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace BoundaRizz.Core.Export;

/// <summary>Minimal .xlsx writer (one sheet). Strings are written as text, so they are never run as formulas.</summary>
public static class XlsxWriter
{
    public static byte[] Write(Report report)
    {
        var sheet = new StringBuilder("""<?xml version="1.0" encoding="UTF-8"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><cols><col min="1" max="2" width="14" customWidth="1"/><col min="3" max="3" width="30" customWidth="1"/><col min="4" max="10" width="17" customWidth="1"/></cols><sheetData>""");
        var n = 0;
        void Row(IEnumerable<object> cells, bool bold = false)
        {
            sheet.Append($"<row r=\"{++n}\">");
            var col = 0;
            foreach (var cell in cells)
            {
                var at = $"{(char)('A' + col++)}{n}";
                if (cell is decimal m)
                    sheet.Append($"<c r=\"{at}\" s=\"{(bold ? 3 : 2)}\"><v>{m.ToString(CultureInfo.InvariantCulture)}</v></c>");
                else
                    sheet.Append($"<c r=\"{at}\" t=\"inlineStr\" s=\"{(bold ? 1 : 0)}\"><is><t>{Clean(cell.ToString() ?? "")}</t></is></c>");
            }
            sheet.Append("</row>");
        }

        Row([ReportTable.Title(report)], true);
        Row([$"Amounts in PHP. Figures as of {report.AsOf:yyyy-MM-dd}."]);
        Row(ReportTable.Headers, true);
        var rows = ReportTable.Rows(report);
        for (var i = 0; i < rows.Count; i++) Row(rows[i], i == rows.Count - 1);
        sheet.Append("</sheetData></worksheet>");

        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            void Add(string name, string xml)
            {
                using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
                w.Write(xml);
            }
            Add("[Content_Types].xml", """<?xml version="1.0" encoding="UTF-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/></Types>""");
            Add("_rels/.rels", """<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            Add("xl/workbook.xml", """<?xml version="1.0" encoding="UTF-8"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Report" sheetId="1" r:id="rId1"/></sheets></workbook>""");
            Add("xl/_rels/workbook.xml.rels", """<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>""");
            Add("xl/styles.xml", """<?xml version="1.0" encoding="UTF-8"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><name val="Calibri"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border/></borders><cellStyleXfs count="1"><xf/></cellStyleXfs><cellXfs count="4"><xf fontId="0"/><xf fontId="1" applyFont="1"/><xf fontId="0" numFmtId="4" applyNumberFormat="1"/><xf fontId="1" numFmtId="4" applyFont="1" applyNumberFormat="1"/></cellXfs></styleSheet>""");
            Add("xl/worksheets/sheet1.xml", sheet.ToString());
        }
        return ms.ToArray();
    }

    private static string Clean(string s) =>
        SecurityElement.Escape(new string(s.Where(c => c >= ' ' && !char.IsSurrogate(c) && c < '￾').ToArray())) ?? "";
}
