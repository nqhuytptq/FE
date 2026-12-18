using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace DebtManagement.Application.Services;

public enum XlsxCellStyle
{
    Normal = 0,       // Calibri 11 thường
    Header = 1,       // Calibri 11 đậm, nền #EAF5EE, viền mảnh #D1D5DB
    Section = 2,      // Calibri 11 đậm, nền #F1F5F9
    Integer = 3,      // Calibri 11 thường, định dạng số #,##0
    MetaValue = 4     // Calibri 11 thường, nền #F1F5F9
}

public readonly record struct XlsxCell(string Value, bool IsNumber, XlsxCellStyle Style)
{
    public static XlsxCell Text(string? value, XlsxCellStyle style = XlsxCellStyle.Normal)
        => new(value ?? string.Empty, false, style);

    public static XlsxCell Int(int value, XlsxCellStyle style = XlsxCellStyle.Integer)
        => new(value.ToString(CultureInfo.InvariantCulture), true, style);

    public static XlsxCell Blank(XlsxCellStyle style = XlsxCellStyle.Normal)
        => new(string.Empty, false, style);
}

public sealed record XlsxSheetSpec(
    string SheetName,
    List<XlsxCell[]> Rows,
    int FreezeRows = 0,
    bool EnableAutoFilter = false,
    double[]? ColumnWidths = null);

public static class SimpleXlsxExporter
{
    // Giữ tương thích ngược cho KpiCalculationService.cs
    public static byte[] BuildWorkbook(IEnumerable<(string SheetName, List<string[]> Rows)> sheets)
    {
        var specs = sheets.Select(sh =>
        {
            var styledRows = new List<XlsxCell[]>(sh.Rows.Count);
            for (var r = 0; r < sh.Rows.Count; r++)
            {
                var src = sh.Rows[r];
                var style = r <= 1 ? XlsxCellStyle.Header : XlsxCellStyle.Normal;
                var row = new XlsxCell[src.Length];
                for (var c = 0; c < src.Length; c++)
                    row[c] = XlsxCell.Text(src[c], style);
                styledRows.Add(row);
            }
            return new XlsxSheetSpec(sh.SheetName, styledRows);
        });

        return BuildStyledWorkbook(specs);
    }

    public static byte[] BuildStyledWorkbook(IEnumerable<XlsxSheetSpec> sheets)
    {
        var sheetList = sheets.ToList();
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            WriteEntry(zip, "[Content_Types].xml", BuildContentTypes(sheetList.Count));
            WriteEntry(zip, "_rels/.rels", RootRels);
            WriteEntry(zip, "xl/workbook.xml", BuildWorkbookXml(sheetList));
            WriteEntry(zip, "xl/_rels/workbook.xml.rels", BuildWorkbookRels(sheetList.Count));
            WriteEntry(zip, "xl/styles.xml", StylesXml);

            for (var i = 0; i < sheetList.Count; i++)
                WriteEntry(zip, $"xl/worksheets/sheet{i + 1}.xml", BuildSheetXml(sheetList[i]));
        }
        return ms.ToArray();
    }

    private static void WriteEntry(ZipArchive zip, string path, string content)
    {
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using var stream = entry.Open();
        using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        writer.Write(content);
    }

    private static string BuildContentTypes(int sheetCount)
    {
        var sb = new StringBuilder();
        sb.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.Append("""<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">""");
        sb.Append("""<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        sb.Append("""<Default Extension="xml" ContentType="application/xml"/>""");
        sb.Append("""<Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>""");
        sb.Append("""<Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>""");
        for (var i = 1; i <= sheetCount; i++)
            sb.Append($"""<Override PartName="/xl/worksheets/sheet{i}.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>""");
        sb.Append("</Types>");
        return sb.ToString();
    }

    private const string RootRels =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""";

    private static string BuildWorkbookXml(List<XlsxSheetSpec> sheets)
    {
        var sb = new StringBuilder();
        sb.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.Append("""<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets>""");
        for (var i = 0; i < sheets.Count; i++)
        {
            var safeName = SanitizeSheetName(sheets[i].SheetName, $"Sheet{i + 1}");
            sb.Append($"""<sheet name="{EscapeXml(safeName)}" sheetId="{i + 1}" r:id="rId{i + 1}"/>""");
        }
        sb.Append("</sheets></workbook>");
        return sb.ToString();
    }

    private static string BuildWorkbookRels(int sheetCount)
    {
        var sb = new StringBuilder();
        sb.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.Append("""<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
        for (var i = 1; i <= sheetCount; i++)
            sb.Append($"""<Relationship Id="rId{i}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet{i}.xml"/>""");
        sb.Append($"""<Relationship Id="rId{sheetCount + 1}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>""");
        sb.Append("</Relationships>");
        return sb.ToString();
    }

    private const string StylesXml =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><name val="Calibri"/></font></fonts><fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FFEAF5EE"/></patternFill></fill><fill><patternFill patternType="solid"><fgColor rgb="FFF1F5F9"/></patternFill></fill></fills><borders count="2"><border><left/><right/><top/><bottom/><diagonal/></border><border><left style="thin"><color rgb="FFD1D5DB"/></left><right style="thin"><color rgb="FFD1D5DB"/></right><top style="thin"><color rgb="FFD1D5DB"/></top><bottom style="thin"><color rgb="FFD1D5DB"/></bottom><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="5"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="1" fillId="1" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1"/><xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1"/><xf numFmtId="3" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="0" fontId="0" fillId="2" borderId="0" xfId="0" applyFill="1"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>""";

    // Thứ tự thẻ ECMA-376 bắt buộc: sheetViews -> cols -> sheetData -> autoFilter
    private static string BuildSheetXml(XlsxSheetSpec sheet)
    {
        var sb = new StringBuilder();
        sb.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.Append("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");

        if (sheet.FreezeRows > 0)
        {
            sb.Append(
                $"""<sheetViews><sheetView workbookViewId="0"><pane ySplit="{sheet.FreezeRows}" topLeftCell="A{sheet.FreezeRows + 1}" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews>""");
        }

        if (sheet.ColumnWidths is { Length: > 0 })
        {
            sb.Append("<cols>");
            for (var i = 0; i < sheet.ColumnWidths.Length; i++)
            {
                var w = sheet.ColumnWidths[i].ToString("0.##", CultureInfo.InvariantCulture);
                sb.Append($"""<col min="{i + 1}" max="{i + 1}" width="{w}" customWidth="1"/>""");
            }
            sb.Append("</cols>");
        }

        sb.Append("<sheetData>");
        for (var r = 0; r < sheet.Rows.Count; r++)
        {
            var rowNum = r + 1;
            var cells = sheet.Rows[r];
            if (cells.Length == 0)
            {
                sb.Append($"""<row r="{rowNum}"/>""");
                continue;
            }

            sb.Append($"""<row r="{rowNum}">""");
            for (var c = 0; c < cells.Length; c++)
            {
                var cell = cells[c];
                var cellRef = $"{ColName(c)}{rowNum}";
                var styleIndex = (int)cell.Style;
                var styleAttr = styleIndex > 0 ? $""" s="{styleIndex}" """ : " ";

                if (cell.IsNumber)
                {
                    sb.Append($"""<c r="{cellRef}"{styleAttr}><v>{EscapeXml(cell.Value)}</v></c>""");
                }
                else
                {
                    sb.Append($"""<c r="{cellRef}" t="inlineStr"{styleAttr}><is><t xml:space="preserve">{EscapeXml(cell.Value)}</t></is></c>""");
                }
            }
            sb.Append("</row>");
        }
        sb.Append("</sheetData>");

        if (sheet.EnableAutoFilter && sheet.Rows.Count > 0 && sheet.Rows[0].Length > 0)
        {
            var lastCol = ColName(sheet.Rows[0].Length - 1);
            sb.Append($"""<autoFilter ref="A1:{lastCol}{sheet.Rows.Count}"/>""");
        }

        sb.Append("</worksheet>");
        return sb.ToString();
    }

    private static string SanitizeSheetName(string? name, string fallback)
    {
        if (string.IsNullOrWhiteSpace(name)) return fallback;
        var invalid = new[] { ':', '\\', '/', '?', '*', '[', ']' };
        var cleaned = new string(name.Trim().Where(ch => !invalid.Contains(ch)).ToArray());
        if (string.IsNullOrWhiteSpace(cleaned)) return fallback;
        return cleaned.Length > 31 ? cleaned[..31] : cleaned;
    }

    private static string EscapeXml(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            if (ch is '\t' or '\n' or '\r' || ch >= 0x20)
                sb.Append(ch);
        }
        return SecurityElement.Escape(sb.ToString()) ?? string.Empty;
    }

    private static string ColName(int index)
    {
        var dividend = index + 1;
        var name = string.Empty;
        while (dividend > 0)
        {
            var mod = (dividend - 1) % 26;
            name = (char)('A' + mod) + name;
            dividend = (dividend - mod) / 26;
        }
        return name;
    }
}
