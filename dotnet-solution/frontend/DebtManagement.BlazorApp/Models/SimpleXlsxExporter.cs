using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace DebtManagement.BlazorApp.Models;

public enum XlsxStyle
{
    Default = 0,
    TitleBannerGreen = 1,
    TitleBannerBlue = 2,
    TitleBannerSlate = 3,
    Subtitle = 4,
    MetaLabel = 5,
    MetaValue = 6,
    SectionBanner = 7,
    HeaderGreen = 8,
    HeaderBlue = 9,
    HeaderSlate = 10,
    TextLeft = 11,
    TextCenter = 12,
    IntRight = 13,
    PctRight = 14,
    ZebraTextLeft = 15,
    ZebraTextCenter = 16,
    ZebraIntRight = 17,
    ZebraPctRight = 18,
    ForcedTextLeft = 19,
    ForcedTextCenter = 20,
    ZebraForcedTextLeft = 21,
    ZebraForcedTextCenter = 22,
    BadgeRed = 23,
    BadgeBlue = 24,
    BadgeGreen = 25,
    BadgeAmber = 26,
    KpiLabel = 27,
    KpiNeutralInt = 28,
    KpiDangerInt = 29,
    KpiBlueInt = 30,
    KpiSuccessInt = 31,
    KpiNeutralPct = 32,
    TotalLabel = 33,
    TotalInt = 34,
    TotalPct = 35,
    RowRedTextLeft = 36,
    RowRedTextCenter = 37,
    RowRedIntRight = 38,
    RowBlueTextLeft = 39,
    RowBlueTextCenter = 40,
    RowBlueIntRight = 41,
    RowGreenTextLeft = 42,
    RowGreenTextCenter = 43,
    RowGreenIntRight = 44,
    RowRedForcedTextLeft = 45,
    RowBlueForcedTextLeft = 46,
    RowGreenForcedTextLeft = 47,
    KpiNeutralText = 48,
    DateCenter = 49,
    ZebraDateCenter = 50,
    RowRedDateCenter = 51,
    RowBlueDateCenter = 52,
    RowGreenDateCenter = 53,
    DateTimeCenter = 54,
    ZebraDateTimeCenter = 55,
    RowRedDateTimeCenter = 56,
    RowBlueDateTimeCenter = 57,
    RowGreenDateTimeCenter = 58,
    MetaDateTime = 59
}

public sealed class XlsxCell
{
    public int Col { get; init; }
    public XlsxStyle Style { get; init; }
    public string? TextValue { get; init; }
    public double? NumericValue { get; init; }
    public string? Formula { get; init; }
    public bool IsText { get; init; }
}

public sealed class XlsxRow
{
    public int RowIndex { get; init; }
    public double Height { get; set; } = 20;
    public List<XlsxCell> Cells { get; } = new();
}

public sealed class XlsxSheet
{
    public string Name { get; }
    public string TabColorRgb { get; set; } = "FF0A7A42";
    public int FreezeRows { get; set; }
    public string? AutoFilterRef { get; set; }
    public List<double> ColumnWidths { get; } = new();
    public List<XlsxRow> Rows { get; } = new();
    public List<string> Merges { get; } = new();

    public int CurrentRow => Rows.Count;

    public XlsxSheet(string name, string tabColorRgb = "FF0A7A42")
    {
        Name = name;
        TabColorRgb = tabColorRgb;
    }

    public void SetWidths(params double[] widths)
    {
        ColumnWidths.Clear();
        ColumnWidths.AddRange(widths);
    }

    public XlsxRow NextRow(double height = 20)
    {
        var row = new XlsxRow { RowIndex = Rows.Count + 1, Height = height };
        Rows.Add(row);
        return row;
    }

    public void AddBlankRow(double height = 10) => NextRow(height);

    public void AddMergedBanner(string text, int colCount, XlsxStyle style, double height = 28)
    {
        var row = NextRow(height);
        row.Cells.Add(Text(1, text, style));
        for (var c = 2; c <= colCount; c++)
            row.Cells.Add(Text(c, string.Empty, style));
        if (colCount > 1)
            Merges.Add($"A{row.RowIndex}:{ColLetter(colCount)}{row.RowIndex}");
    }

    public void AddMetaRow(string label, string value, int totalCols, int labelSpan = 2)
    {
        var row = NextRow(20);
        row.Cells.Add(Text(1, label, XlsxStyle.MetaLabel));
        for (var c = 2; c <= labelSpan; c++)
            row.Cells.Add(Text(c, string.Empty, XlsxStyle.MetaLabel));
        if (labelSpan > 1)
            Merges.Add($"A{row.RowIndex}:{ColLetter(labelSpan)}{row.RowIndex}");

        var valStart = labelSpan + 1;
        row.Cells.Add(Text(valStart, value, XlsxStyle.MetaValue));
        for (var c = valStart + 1; c <= totalCols; c++)
            row.Cells.Add(Text(c, string.Empty, XlsxStyle.MetaValue));
        if (totalCols > valStart)
            Merges.Add($"{ColLetter(valStart)}{row.RowIndex}:{ColLetter(totalCols)}{row.RowIndex}");
    }

    public void AddMetaDateTimeRow(string label, DateTime value, int totalCols, int labelSpan = 2, bool convertUtcToVn = false)
    {
        var row = NextRow(20);
        row.Cells.Add(Text(1, label, XlsxStyle.MetaLabel));
        for (var c = 2; c <= labelSpan; c++)
            row.Cells.Add(Text(c, string.Empty, XlsxStyle.MetaLabel));
        if (labelSpan > 1)
            Merges.Add($"A{row.RowIndex}:{ColLetter(labelSpan)}{row.RowIndex}");

        var valStart = labelSpan + 1;
        row.Cells.Add(DateTimeCell(valStart, value, XlsxStyle.MetaDateTime, XlsxStyle.MetaValue, convertUtcToVn: convertUtcToVn));
        for (var c = valStart + 1; c <= totalCols; c++)
            row.Cells.Add(Text(c, string.Empty, XlsxStyle.MetaDateTime));
        if (totalCols > valStart)
            Merges.Add($"{ColLetter(valStart)}{row.RowIndex}:{ColLetter(totalCols)}{row.RowIndex}");
    }

    public static DateTime ToVnDateTime(DateTime utc)
    {
        var vn = utc.Kind == DateTimeKind.Local
            ? utc.ToUniversalTime().AddHours(7)
            : utc.AddHours(7);
        return DateTime.SpecifyKind(vn, DateTimeKind.Unspecified);
    }

    static bool TryToExcelSerial(DateTime dt, out double serial)
    {
        // Hệ ngày 1900 của Excel khớp DateTime.ToOADate() với mọi mốc >= 01/03/1900
        var clean = DateTime.SpecifyKind(dt, DateTimeKind.Unspecified);
        if (clean < new DateTime(1900, 3, 1))
        {
            serial = 0;
            return false;
        }
        serial = clean.ToOADate();
        return true;
    }

    public static XlsxCell Date(int col, string? rawDate, XlsxStyle dateStyle, XlsxStyle fallbackTextStyle, string fallbackText = "")
    {
        if (string.IsNullOrWhiteSpace(rawDate))
            return Text(col, fallbackText, fallbackTextStyle);

        var trimmed = rawDate.Trim();
        if (DateOnly.TryParseExact(
                trimmed,
                ["yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "yyyy/MM/dd"],
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var dOnly))
        {
            var dt = dOnly.ToDateTime(TimeOnly.MinValue);
            return TryToExcelSerial(dt, out var serial)
                ? Number(col, serial, dateStyle)
                : Text(col, dOnly.ToString("dd/MM/yyyy"), fallbackTextStyle);
        }

        if (DateTime.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsedDt))
        {
            var vnDt = parsedDt.Kind == DateTimeKind.Unspecified ? parsedDt : ToVnDateTime(parsedDt);
            return TryToExcelSerial(vnDt.Date, out var serial)
                ? Number(col, serial, dateStyle)
                : Text(col, vnDt.ToString("dd/MM/yyyy"), fallbackTextStyle);
        }

        return Text(col, trimmed, fallbackTextStyle);
    }

    public static XlsxCell DateTimeCell(
        int col,
        DateTime? value,
        XlsxStyle dateTimeStyle,
        XlsxStyle fallbackTextStyle,
        string fallbackText = "",
        bool convertUtcToVn = true)
    {
        if (!value.HasValue)
            return Text(col, fallbackText, fallbackTextStyle);

        var dt = convertUtcToVn ? ToVnDateTime(value.Value) : value.Value;
        return TryToExcelSerial(dt, out var serial)
            ? Number(col, serial, dateTimeStyle)
            : Text(col, dt.ToString("dd/MM/yyyy HH:mm"), fallbackTextStyle);
    }

    public void AddHeaderRow(XlsxStyle style, double height, params string[] headers)
    {
        var row = NextRow(height);
        for (var i = 0; i < headers.Length; i++)
            row.Cells.Add(Text(i + 1, headers[i], style));
    }

    public void SetAutoFilter(int headerRow, int lastDataRow, int colCount)
    {
        if (headerRow >= 1 && colCount >= 1 && lastDataRow >= headerRow)
            AutoFilterRef = $"A{headerRow}:{ColLetter(colCount)}{lastDataRow}";
    }

    public static XlsxCell Text(int col, string? value, XlsxStyle style)
        => new() { Col = col, Style = style, TextValue = value ?? string.Empty, IsText = true };

    public static XlsxCell Number(int col, double value, XlsxStyle style)
        => new() { Col = col, Style = style, NumericValue = value, IsText = false };

    public static XlsxCell Formula(int col, string formulaWithoutEquals, double cachedValue, XlsxStyle style)
        => new() { Col = col, Style = style, Formula = formulaWithoutEquals, NumericValue = cachedValue, IsText = false };

    public static string ColLetter(int colIndex1Based)
    {
        var s = string.Empty;
        var n = colIndex1Based;
        while (n > 0)
        {
            n--;
            s = (char)('A' + (n % 26)) + s;
            n /= 26;
        }
        return s;
    }
}

public static class SimpleXlsxExporter
{
    public static byte[] BuildWorkbook(params XlsxSheet[] sheets)
    {
        if (sheets == null || sheets.Length == 0)
            throw new ArgumentException("Workbook phải có ít nhất 1 sheet.", nameof(sheets));

        var safeNames = BuildUniqueSheetNames(sheets);

        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(zip, "[Content_Types].xml", BuildContentTypes(sheets.Length));
            WriteEntry(zip, "_rels/.rels", BuildRootRels());
            WriteEntry(zip, "xl/workbook.xml", BuildWorkbookXml(safeNames));
            WriteEntry(zip, "xl/_rels/workbook.xml.rels", BuildWorkbookRels(sheets.Length));
            WriteEntry(zip, "xl/styles.xml", BuildStylesXml());

            for (var i = 0; i < sheets.Length; i++)
                WriteEntry(zip, $"xl/worksheets/sheet{i + 1}.xml", BuildWorksheetXml(sheets[i]));
        }

        return ms.ToArray();
    }

    static void WriteEntry(ZipArchive zip, string path, string xml)
    {
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using var stream = entry.Open();
        using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(xml);
    }

    static string[] BuildUniqueSheetNames(XlsxSheet[] sheets)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new string[sheets.Length];
        char[] invalid = ['\\', '/', '?', '*', '[', ']', ':'];

        for (var i = 0; i < sheets.Length; i++)
        {
            var raw = string.IsNullOrWhiteSpace(sheets[i].Name) ? $"Sheet{i + 1}" : sheets[i].Name.Trim();
            foreach (var ch in invalid)
                raw = raw.Replace(ch, '-');
            raw = raw.Trim('\'').Trim();
            if (raw.Length > 31) raw = raw[..31].TrimEnd('\'').Trim();
            if (string.IsNullOrWhiteSpace(raw)) raw = $"Sheet{i + 1}";

            var candidate = raw;
            var suffix = 2;
            while (!used.Add(candidate))
            {
                var tag = $" ({suffix++})";
                var maxBase = Math.Max(1, 31 - tag.Length);
                var trimmed = raw.Length > maxBase ? raw[..maxBase].TrimEnd('\'').Trim() : raw;
                if (string.IsNullOrWhiteSpace(trimmed)) trimmed = "Sheet";
                candidate = trimmed + tag;
            }
            result[i] = candidate;
        }
        return result;
    }

    static string NormalizeTabColor(string? rgb)
    {
        var cleaned = (rgb ?? string.Empty).Trim().TrimStart('#').ToUpperInvariant();
        if (cleaned.Length == 6 && cleaned.All(Uri.IsHexDigit))
            return "FF" + cleaned;
        if (cleaned.Length == 8 && cleaned.All(Uri.IsHexDigit))
            return cleaned;
        return "FF0A7A42";
    }

    static string FormatFiniteNumber(double? value, CultureInfo inv)
    {
        var raw = value ?? 0;
        if (!double.IsFinite(raw) || raw == 0)
            return "0";
        return raw.ToString("G17", inv);
    }

    static string BuildContentTypes(int sheetCount)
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

    static string BuildRootRels() =>
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""";

    static string BuildWorkbookXml(string[] sheetNames)
    {
        var sb = new StringBuilder();
        sb.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.Append("""<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets>""");
        for (var i = 0; i < sheetNames.Length; i++)
            sb.Append($"""<sheet name="{XmlEsc(sheetNames[i])}" sheetId="{i + 1}" r:id="rId{i + 1}"/>""");
        sb.Append("</sheets></workbook>");
        return sb.ToString();
    }

    static string BuildWorkbookRels(int sheetCount)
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

    static string BuildWorksheetXml(XlsxSheet sheet)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder(16384);
        sb.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.Append("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");

        // 1. sheetPr
        sb.Append($"""<sheetPr><tabColor rgb="{NormalizeTabColor(sheet.TabColorRgb)}"/><pageSetUpPr fitToPage="1"/></sheetPr>""");

        // 2. sheetViews (Freeze Panes)
        if (sheet.FreezeRows > 0)
        {
            var topLeft = $"A{sheet.FreezeRows + 1}";
            sb.Append($"""<sheetViews><sheetView workbookViewId="0"><pane ySplit="{sheet.FreezeRows}" topLeftCell="{topLeft}" activePane="bottomLeft" state="frozen"/><selection pane="bottomLeft" activeCell="{topLeft}" sqref="{topLeft}"/></sheetView></sheetViews>""");
        }
        else
        {
            sb.Append("""<sheetViews><sheetView workbookViewId="0"/></sheetViews>""");
        }

        // 3. cols
        if (sheet.ColumnWidths.Count > 0)
        {
            sb.Append("<cols>");
            for (var i = 0; i < sheet.ColumnWidths.Count; i++)
                sb.Append($"""<col min="{i + 1}" max="{i + 1}" width="{sheet.ColumnWidths[i].ToString("0.##", inv)}" customWidth="1"/>""");
            sb.Append("</cols>");
        }

        // 4. sheetData
        sb.Append("<sheetData>");
        foreach (var row in sheet.Rows)
        {
            sb.Append($"""<row r="{row.RowIndex}" ht="{row.Height.ToString("0.##", inv)}" customHeight="1">""");
            foreach (var c in row.Cells.OrderBy(x => x.Col))
            {
                var cellRef = $"{XlsxSheet.ColLetter(c.Col)}{row.RowIndex}";
                var styleId = (int)c.Style;

                if (!string.IsNullOrEmpty(c.Formula))
                {
                    var formula = c.Formula.TrimStart('=');
                    var cached = FormatFiniteNumber(c.NumericValue, inv);
                    sb.Append($"""<c r="{cellRef}" s="{styleId}"><f>{XmlEsc(formula)}</f><v>{cached}</v></c>""");
                }
                else if (c.IsText)
                {
                    var text = SanitizeXmlText(c.TextValue);
                    if (text.Length == 0)
                        sb.Append($"""<c r="{cellRef}" s="{styleId}" t="inlineStr"><is><t/></is></c>""");
                    else
                        sb.Append($"""<c r="{cellRef}" s="{styleId}" t="inlineStr"><is><t xml:space="preserve">{XmlEsc(text)}</t></is></c>""");
                }
                else
                {
                    var num = FormatFiniteNumber(c.NumericValue, inv);
                    sb.Append($"""<c r="{cellRef}" s="{styleId}"><v>{num}</v></c>""");
                }
            }
            sb.Append("</row>");
        }
        sb.Append("</sheetData>");

        // 5. autoFilter (must precede mergeCells)
        if (!string.IsNullOrEmpty(sheet.AutoFilterRef))
            sb.Append($"""<autoFilter ref="{XmlEsc(sheet.AutoFilterRef)}"/>""");

        // 6. mergeCells
        if (sheet.Merges.Count > 0)
        {
            sb.Append($"""<mergeCells count="{sheet.Merges.Count}">""");
            foreach (var m in sheet.Merges)
                sb.Append($"""<mergeCell ref="{XmlEsc(m)}"/>""");
            sb.Append("</mergeCells>");
        }

        // 7. pageMargins & pageSetup (A4 Landscape fit 1 page wide)
        sb.Append("""<pageMargins left="0.3" right="0.3" top="0.45" bottom="0.45" header="0.2" footer="0.2"/>""");
        sb.Append("""<pageSetup orientation="landscape" paperSize="9" fitToWidth="1" fitToHeight="0"/>""");
        sb.Append("</worksheet>");
        return sb.ToString();
    }

    static string SanitizeXmlText(string? s)
    {
        if (string.IsNullOrEmpty(s)) return string.Empty;
        var normalized = s.Replace("\r\n", "\n").Replace('\r', '\n');
        var sb = new StringBuilder(normalized.Length);
        for (var i = 0; i < normalized.Length; i++)
        {
            var ch = normalized[i];
            if (char.IsHighSurrogate(ch))
            {
                if (i + 1 < normalized.Length && char.IsLowSurrogate(normalized[i + 1]))
                {
                    sb.Append(ch);
                    sb.Append(normalized[++i]);
                }
                continue;
            }
            if (char.IsLowSurrogate(ch))
                continue;

            if (ch is '\t' or '\n' || (ch >= 0x20 && ch <= 0xD7FF) || (ch >= 0xE000 && ch <= 0xFFFD))
                sb.Append(ch);
        }
        return sb.ToString();
    }

    static string XmlEsc(string s)
    {
        return s
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;")
            .Replace("'", "&apos;");
    }

    static string BuildStylesXml() => """
<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
  <numFmts count="5">
    <numFmt numFmtId="164" formatCode="#,##0"/>
    <numFmt numFmtId="165" formatCode="0.0%"/>
    <numFmt numFmtId="166" formatCode="@"/>
    <numFmt numFmtId="167" formatCode="dd/mm/yyyy"/>
    <numFmt numFmtId="168" formatCode="dd/mm/yyyy hh:mm"/>
  </numFmts>
  <fonts count="15">
    <font><sz val="10"/><color rgb="FF111827"/><name val="Calibri"/></font>
    <font><b/><sz val="14"/><color rgb="FFFFFFFF"/><name val="Calibri"/></font>
    <font><i/><sz val="9.5"/><color rgb="FF475569"/><name val="Calibri"/></font>
    <font><b/><sz val="11"/><color rgb="FF065F46"/><name val="Calibri"/></font>
    <font><b/><sz val="10"/><color rgb="FFFFFFFF"/><name val="Calibri"/></font>
    <font><b/><sz val="10"/><color rgb="FF111827"/><name val="Calibri"/></font>
    <font><b/><sz val="10"/><color rgb="FF991B1B"/><name val="Calibri"/></font>
    <font><b/><sz val="10"/><color rgb="FF1E40AF"/><name val="Calibri"/></font>
    <font><b/><sz val="10"/><color rgb="FF065F46"/><name val="Calibri"/></font>
    <font><b/><sz val="10"/><color rgb="FF92400E"/><name val="Calibri"/></font>
    <font><b/><sz val="9.5"/><color rgb="FF374151"/><name val="Calibri"/></font>
    <font><b/><sz val="15"/><color rgb="FF0A7A42"/><name val="Calibri"/></font>
    <font><b/><sz val="15"/><color rgb="FFDC2626"/><name val="Calibri"/></font>
    <font><b/><sz val="15"/><color rgb="FF1D63D0"/><name val="Calibri"/></font>
    <font><b/><sz val="15"/><color rgb="FF0E8A4A"/><name val="Calibri"/></font>
  </fonts>
  <fills count="20">
    <fill><patternFill patternType="none"/></fill>
    <fill><patternFill patternType="gray125"/></fill>
    <fill><patternFill patternType="solid"><fgColor rgb="FF0A7A42"/><bgColor indexed="64"/></patternFill></fill>
    <fill><patternFill patternType="solid"><fgColor rgb="FFF8FAFC"/><bgColor indexed="64"/></patternFill></fill>
    <fill><patternFill patternType="solid"><fgColor rgb="FFF1F5F9"/><bgColor indexed="64"/></patternFill></fill>
    <fill><patternFill patternType="solid"><fgColor rgb="FFFFFFFF"/><bgColor indexed="64"/></patternFill></fill>
    <fill><patternFill patternType="solid"><fgColor rgb="FFD1FAE5"/><bgColor indexed="64"/></patternFill></fill>
    <fill><patternFill patternType="solid"><fgColor rgb="FF0F5132"/><bgColor indexed="64"/></patternFill></fill>
    <fill><patternFill patternType="solid"><fgColor rgb="FF1D63D0"/><bgColor indexed="64"/></patternFill></fill>
    <fill><patternFill patternType="solid"><fgColor rgb="FFE2E8F0"/><bgColor indexed="64"/></patternFill></fill>
    <fill><patternFill patternType="solid"><fgColor rgb="FFFEE2E2"/><bgColor indexed="64"/></patternFill></fill>
    <fill><patternFill patternType="solid"><fgColor rgb="FFDBEAFE"/><bgColor indexed="64"/></patternFill></fill>
    <fill><patternFill patternType="solid"><fgColor rgb="FFDCFCE7"/><bgColor indexed="64"/></patternFill></fill>
    <fill><patternFill patternType="solid"><fgColor rgb="FFFEF3C7"/><bgColor indexed="64"/></patternFill></fill>
    <fill><patternFill patternType="solid"><fgColor rgb="FFEAF5EE"/><bgColor indexed="64"/></patternFill></fill>
    <fill><patternFill patternType="solid"><fgColor rgb="FFFEF2F2"/><bgColor indexed="64"/></patternFill></fill>
    <fill><patternFill patternType="solid"><fgColor rgb="FFEFF6FF"/><bgColor indexed="64"/></patternFill></fill>
    <fill><patternFill patternType="solid"><fgColor rgb="FFE6F7ED"/><bgColor indexed="64"/></patternFill></fill>
    <fill><patternFill patternType="solid"><fgColor rgb="FFF0FDF4"/><bgColor indexed="64"/></patternFill></fill>
    <fill><patternFill patternType="solid"><fgColor rgb="FF334155"/><bgColor indexed="64"/></patternFill></fill>
  </fills>
  <borders count="4">
    <border><left/><right/><top/><bottom/><diagonal/></border>
    <border>
      <left style="thin"><color rgb="FFCBD5E1"/></left>
      <right style="thin"><color rgb="FFCBD5E1"/></right>
      <top style="thin"><color rgb="FFCBD5E1"/></top>
      <bottom style="thin"><color rgb="FFCBD5E1"/></bottom>
      <diagonal/>
    </border>
    <border>
      <left style="thin"><color rgb="FF0A7A42"/></left>
      <right style="thin"><color rgb="FF0A7A42"/></right>
      <top style="thin"><color rgb="FF0A7A42"/></top>
      <bottom style="medium"><color rgb="FF0A7A42"/></bottom>
      <diagonal/>
    </border>
    <border>
      <left style="thin"><color rgb="FFCBD5E1"/></left>
      <right style="thin"><color rgb="FFCBD5E1"/></right>
      <top style="thin"><color rgb="FF334155"/></top>
      <bottom style="double"><color rgb="FF334155"/></bottom>
      <diagonal/>
    </border>
  </borders>
  <cellStyleXfs count="1">
    <xf numFmtId="0" fontId="0" fillId="0" borderId="0"/>
  </cellStyleXfs>
  <cellXfs count="60">
    <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
    <xf numFmtId="0" fontId="1" fillId="2" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="0" fontId="1" fillId="8" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="0" fontId="1" fillId="19" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="0" fontId="2" fillId="3" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="0" fontId="5" fillId="4" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="166" fontId="0" fillId="5" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="0" fontId="3" fillId="6" borderId="2" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="0" fontId="4" fillId="7" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="0" fontId="4" fillId="8" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="0" fontId="4" fillId="19" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="0" fontId="0" fillId="5" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="0" fontId="0" fillId="5" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="164" fontId="0" fillId="5" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="right" vertical="center"/></xf>
    <xf numFmtId="165" fontId="0" fillId="5" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="right" vertical="center"/></xf>
    <xf numFmtId="0" fontId="0" fillId="3" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="0" fontId="0" fillId="3" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="164" fontId="0" fillId="3" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="right" vertical="center"/></xf>
    <xf numFmtId="165" fontId="0" fillId="3" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="right" vertical="center"/></xf>
    <xf numFmtId="166" fontId="0" fillId="5" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="166" fontId="0" fillId="5" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="166" fontId="0" fillId="3" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="166" fontId="0" fillId="3" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="0" fontId="6" fillId="10" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="0" fontId="7" fillId="11" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="0" fontId="8" fillId="12" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="0" fontId="9" fillId="13" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="0" fontId="10" fillId="4" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="164" fontId="11" fillId="14" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
    <xf numFmtId="164" fontId="12" fillId="15" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
    <xf numFmtId="164" fontId="13" fillId="16" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
    <xf numFmtId="164" fontId="14" fillId="17" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
    <xf numFmtId="165" fontId="11" fillId="14" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
    <xf numFmtId="0" fontId="5" fillId="9" borderId="3" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center"/></xf>
    <xf numFmtId="164" fontId="5" fillId="9" borderId="3" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="right" vertical="center"/></xf>
    <xf numFmtId="165" fontId="5" fillId="9" borderId="3" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="right" vertical="center"/></xf>
    <xf numFmtId="0" fontId="0" fillId="15" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="166" fontId="0" fillId="15" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="164" fontId="0" fillId="15" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="right" vertical="center"/></xf>
    <xf numFmtId="0" fontId="0" fillId="16" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="166" fontId="0" fillId="16" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="164" fontId="0" fillId="16" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="right" vertical="center"/></xf>
    <xf numFmtId="0" fontId="0" fillId="18" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="166" fontId="0" fillId="18" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="164" fontId="0" fillId="18" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="right" vertical="center"/></xf>
    <xf numFmtId="166" fontId="0" fillId="15" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="166" fontId="0" fillId="16" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="166" fontId="0" fillId="18" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center" wrapText="1"/></xf>
    <xf numFmtId="166" fontId="11" fillId="14" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
    <xf numFmtId="167" fontId="0" fillId="5" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
    <xf numFmtId="167" fontId="0" fillId="3" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
    <xf numFmtId="167" fontId="0" fillId="15" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
    <xf numFmtId="167" fontId="0" fillId="16" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
    <xf numFmtId="167" fontId="0" fillId="18" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
    <xf numFmtId="168" fontId="0" fillId="5" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
    <xf numFmtId="168" fontId="0" fillId="3" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
    <xf numFmtId="168" fontId="0" fillId="15" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
    <xf numFmtId="168" fontId="0" fillId="16" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
    <xf numFmtId="168" fontId="0" fillId="18" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
    <xf numFmtId="168" fontId="0" fillId="5" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center" wrapText="1"/></xf>
  </cellXfs>
  <cellStyles count="1">
    <cellStyle name="Normal" xfId="0" builtinId="0"/>
  </cellStyles>
</styleSheet>
""";
}
